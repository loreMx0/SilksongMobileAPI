using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using Silksong.FsmUtil;
using UnityEngine;

namespace PhantinelBoss;

public static class FsmMobileLockHelper
{
    private static readonly HashSet<PlayMakerFSM> PreprocessCache = new();
    private static readonly ConditionalWeakTable<FsmState, object> LockedStates = new();

    private static readonly MethodInfo? _fsmInitMethod =
        AccessTools.Method(typeof(Fsm), "Init", new[] { typeof(MonoBehaviour) });
    private static readonly PropertyInfo? _stateActionsLoadedProp =
        AccessTools.Property(typeof(FsmState), "ActionsLoaded");
    private static readonly FieldInfo? _stateActionsLoadedField =
        AccessTools.Field(typeof(FsmState), "actionsLoaded");
    private static readonly FieldInfo? _stateActionsField =
        AccessTools.Field(typeof(FsmState), "actions");

    /// <summary>
    /// Creates a fresh shallow-field clone of a PlayMaker FsmStateAction so that adding a borrowed
    /// action to a new state via FsmUtil.AddAction (which calls action.Init(newState)) NEVER overwrites
    /// action.State on the original state!
    /// </summary>
    public static FsmStateAction CloneAction(FsmStateAction? source)
    {
        if (source == null) return new Wait { time = 0f };
        try
        {
            Type t = source.GetType();
            var clone = (FsmStateAction)Activator.CreateInstance(t)!;
            Type? cur = t;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            while (cur != null && cur != typeof(object))
            {
                foreach (FieldInfo fi in cur.GetFields(flags))
                {
                    if (fi.IsStatic) continue;
                    try
                    {
                        fi.SetValue(clone, fi.GetValue(source));
                    }
                    catch { }
                }
                cur = cur.BaseType;
            }
            clone.State = null!;
            clone.Fsm = null!;
            clone.Owner = null!;
            clone.Finished = false;
            clone.Active = false;
            clone.IsOpen = false;
            clone.enabled = source.enabled;
            return clone;
        }
        catch
        {
            return source;
        }
    }

    public static void EnsureFsmLoadedAndLocked(this PlayMakerFSM? fsm)
    {
        if (fsm == null) return;
        // CRITICAL: Never call Preprocess() if fsm.Fsm.Initialized is already true!
        // Calling Preprocess() on an already-initialized FSM wipes states added by other mods
        // such as Pantheon of Pharloom's "Custom Boss Dead" state on Phantom!
        bool alreadyInit = false;
        try { alreadyInit = fsm.Fsm != null && fsm.Fsm.Initialized; } catch { }

        if (!alreadyInit && PreprocessCache.Add(fsm))
        {
            try { fsm.Preprocess(); } catch { }
        }
        try
        {
            if (fsm.Fsm != null && !fsm.Fsm.Initialized)
            {
                _fsmInitMethod?.Invoke(fsm.Fsm, new object[] { fsm });
            }
        }
        catch { }

        try
        {
            var states = fsm.Fsm?.States;
            if (states == null) return;
            foreach (var st in states)
            {
                if (st == null) continue;
                var current = st.Actions;
                if (current == null || current.Length == 0)
                {
                    try { st.LoadActions(); } catch { }
                }
            }
        }
        catch { }
    }

    public static void EnsureStateLoadedAndLocked(this FsmState? st)
    {
        if (st == null) return;
        try
        {
            if (!LockedStates.TryGetValue(st, out _))
            {
                var current = st.Actions;
                if (current == null || current.Length == 0)
                {
                    st.LoadActions();
                }
                LockedStates.Add(st, new object());
            }

            _stateActionsLoadedField?.SetValue(st, true);
            if (_stateActionsLoadedProp != null && _stateActionsLoadedProp.CanWrite)
            {
                _stateActionsLoadedProp.SetValue(st, true);
            }

            var actions = st.Actions;
            if (actions != null)
            {
                foreach (var act in actions)
                {
                    if (act == null) continue;
                    try { act.Init(st); } catch { }
                }
            }
        }
        catch { }
    }

    public static bool ShouldBlockLoadActions(FsmState? st)
    {
        if (st == null || !LockedStates.TryGetValue(st, out _)) return false;
        try
        {
            var existing = _stateActionsField != null
                ? _stateActionsField.GetValue(st) as FsmStateAction[]
                : st.Actions;
            if (existing == null) return false;

            _stateActionsLoadedField?.SetValue(st, true);
            if (_stateActionsLoadedProp != null && _stateActionsLoadedProp.CanWrite)
            {
                _stateActionsLoadedProp.SetValue(st, true);
            }

            foreach (var act in existing)
            {
                if (act == null) continue;
                try { act.Init(st); } catch { }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void TryForceStartFsm(PlayMakerFSM? fsm)
    {
        if (fsm == null || fsm.Fsm == null) return;
        try
        {
            var fsmData = fsm.Fsm;
            if (fsmData.ActiveState != null) return;

            if (!fsmData.Initialized)
            {
                try { _fsmInitMethod?.Invoke(fsmData, new object[] { fsm }); } catch { }
            }
            if (fsmData.ActiveState == null)
            {
                var startMethod = AccessTools.Method(typeof(Fsm), "Start", Type.EmptyTypes);
                try { startMethod?.Invoke(fsmData, null); } catch { }
            }
            if (fsmData.ActiveState == null)
            {
                fsm.enabled = false;
                fsm.enabled = true;
            }
            if (fsmData.ActiveState == null)
            {
                try { fsm.SetState("Enc Dormant"); } catch { }
            }
        }
        catch { }
    }
}

/// <summary>
/// Keeps Second Sentinel flush with the Organ_01 floor (y >= 105.85f) and inside
/// the arena walls (72.15 .. 96.85), preventing Second Sentinel from ever visually sinking
/// into the ground or sliding out of bounds.
/// </summary>
public class OrganArenaSafetyLeash : MonoBehaviour
{
    public PlayMakerFSM? ControlFsm;
    public Rigidbody2D? Body;
    public BoxCollider2D? BoxCol;
    public bool IsSentinel;

    public const float MinX = 72.15f;
    public const float MaxX = 96.85f;
    // Exact Organ_01 standing floor surface Y for Second Sentinel (104.0f was ~2 units underground!)
    public const float SentinelFloorY = 105.85f;
    public const float PhantomFloorY = 105.75f;
    public const float MaxY = 124.5f;

    private string _lastState = "";

    private void LateUpdate()
    {
        if (ControlFsm == null || !IsSentinel) return;
        string st = ControlFsm.ActiveStateName ?? "";

        // Zero horizontal sliding velocity when entering Idle / First Idle
        if ((st == "Idle" || st == "First Idle") && _lastState != st)
        {
            if (Body != null)
            {
                Body.velocity = new Vector2(0f, Mathf.Min(0f, Body.velocity.y));
            }
        }
        _lastState = st;

        // Do not clamp Y while Second Sentinel is jumping away or perched at (85, 132) waiting for Phase 2 Team Attack
        if (st == "Leave Antic" || st == "Leave Jump" || st == "Phase 2 Antic" ||
            st == "Enc End Pause" || st == "Death")
        {
            Vector3 pWait = transform.position;
            if (pWait.x < MinX || pWait.x > MaxX)
            {
                transform.position = new Vector3(Mathf.Clamp(pWait.x, MinX, MaxX), pWait.y, pWait.z);
            }
            if (st == "Phase 2 Antic" && Body != null)
            {
                Body.velocity = Vector2.zero;
            }
            return;
        }

        // Ensure Leave Jump / Dive never leaves Second Sentinel's BoxCollider2D disabled during combat
        if (BoxCol == null) BoxCol = GetComponent<BoxCollider2D>();
        if (BoxCol != null && !BoxCol.enabled && st != "Enc Dormant" && st != "Init")
        {
            BoxCol.enabled = true;
        }

        Vector3 pos = transform.position;
        float clampedX = Mathf.Clamp(pos.x, MinX, MaxX);
        float clampedY = Mathf.Clamp(pos.y, SentinelFloorY, MaxY);

        if (Mathf.Abs(pos.x - clampedX) > 0.005f || pos.y < SentinelFloorY || pos.y > MaxY)
        {
            transform.position = new Vector3(clampedX, clampedY, pos.z);
            if (Body != null)
            {
                float vx = (pos.x < MinX && Body.velocity.x < 0f) || (pos.x > MaxX && Body.velocity.x > 0f) ? 0f : Body.velocity.x;
                float vy = (pos.y < SentinelFloorY && Body.velocity.y < 0f) || (pos.y > MaxY && Body.velocity.y > 0f) ? 0f : Body.velocity.y;
                Body.velocity = new Vector2(vx, vy);
            }
        }

        // If Second Sentinel reaches floor height (<= 105.95f) during aerial descent states, fire LAND immediately
        // so it never tries to push below SentinelFloorY (105.85f) to touch a deeper collider!
        if (transform.position.y <= SentinelFloorY + 0.10f && (Body == null || Body.velocity.y <= 0.1f))
        {
            if (st == "Dive" || st == "Jump Fall" || st == "Rising Slash Followup")
            {
                ControlFsm.SendEvent("LAND");
            }
        }

        // Ensure rotation is never tilted weirdly
        if (transform.rotation != Quaternion.identity)
        {
            transform.rotation = Quaternion.identity;
        }
    }
}

public class RaisePhantom : FsmStateAction
{
    private readonly GameObject Phantom;

    public RaisePhantom(GameObject go)
    {
        Phantom = go;
    }

    private void DieLift()
    {
        if (Phantom == null) return;
        if (Phantom.transform.position.y >= 106f)
        {
            return;
        }
        Phantom.transform.SetPositionY(105.765f);
    }

    public override void OnEnter()
    {
        if (Phantom == null)
        {
            Finish();
            return;
        }
        DieLift();
        Finish();
    }
}

public class PrepP2 : FsmStateAction
{
    private readonly PlayMakerFSM Senti;

    public PrepP2(PlayMakerFSM control)
    {
        Senti = control;
    }

    private void Prep()
    {
        if (Senti == null) return;
        Senti.RemoveTransition("Idle", "WAKE");
        Senti.RemoveTransition("Do Move", "WAKE");
        Senti.RemoveTransition("Move Choice", "WAKE");
    }

    public override void OnEnter()
    {
        if (Senti == null)
        {
            Finish();
            return;
        }
        Prep();
        Finish();
    }
}

public class ScaleChange : FsmStateAction
{
    private readonly GameObject go;
    private readonly int x;
    private bool frame;

    public ScaleChange(GameObject thingToScale, int xScale)
    {
        go = thingToScale;
        x = xScale;
    }

    private void DoScaleChange()
    {
        if (go != null)
        {
            go.transform.SetScaleX(x);
        }
    }

    public override void OnEnter()
    {
        if (go == null)
        {
            Finish();
            return;
        }
        if (!frame)
        {
            DoScaleChange();
            Finish();
        }
    }
}

public class TeamBlastInst : FsmStateAction
{
    public GameObject blast;

    public TeamBlastInst(GameObject blastGo)
    {
        blast = blastGo;
    }

    public override void OnEnter()
    {
        SetUp();
        Finish();
    }

    private void SetUp()
    {
        if (blast == null) return;
        var clone = UnityEngine.Object.Instantiate(blast);
        GameObject? projPt = GameObject.Find("Projectile Point");
        float py = projPt != null ? projPt.transform.position.y : 107.85f;
        float pz = projPt != null ? projPt.transform.position.z : 0f;

        clone.transform.position = new Vector3(94.2f, py, pz);
        clone.transform.localScale = new Vector3(1.65f, 2f, 1f);
        clone.name = "TEAMATTACKNEW";

        var poly = clone.GetComponent<PolygonCollider2D>();
        if (poly != null) poly.enabled = true;
        clone.SetActive(true);

        var body = clone.GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.velocity = new Vector2(-50f, body.velocity.y);
        }
    }
}

public class ActivateSilkflies : FsmStateAction
{
    public GameObject[] Flies;

    public ActivateSilkflies(GameObject[] flies)
    {
        Flies = flies ?? Array.Empty<GameObject>();
    }

    public override void OnEnter()
    {
        if (Flies != null)
        {
            foreach (var f in Flies)
            {
                if (f == null) continue;
                if (f.transform.childCount > 0)
                {
                    f.transform.GetChild(0).gameObject.SetActive(true);
                }
                var fsm = f.GetComponent<PlayMakerFSM>();
                if (fsm != null)
                {
                    fsm.enabled = true;
                }
            }
        }
        Finish();
    }
}

public class WakeSentinelIfDormant : FsmStateAction
{
    private readonly PlayMakerFSM _sentiFsm;

    public WakeSentinelIfDormant(PlayMakerFSM sentiFsm)
    {
        _sentiFsm = sentiFsm;
    }

    public override void OnEnter()
    {
        try
        {
            if (_sentiFsm != null && _sentiFsm.gameObject != null)
            {
                if (!_sentiFsm.gameObject.activeSelf)
                {
                    _sentiFsm.gameObject.SetActive(true);
                }
                FsmMobileLockHelper.TryForceStartFsm(_sentiFsm);
                string st = _sentiFsm.ActiveStateName ?? "";
                if (st == "Enc Dormant" || st == "Encountered" || st == "Init")
                {
                    _sentiFsm.SendEvent("WAKE");
                    if ((_sentiFsm.ActiveStateName ?? "") == "Enc Dormant")
                    {
                        _sentiFsm.SetState("Enc Wake");
                    }
                }
            }
        }
        catch { }
        Finish();
    }
}

public class ZeroHorizontalVelocityAction : FsmStateAction
{
    private readonly Rigidbody2D? _body;

    public ZeroHorizontalVelocityAction(Rigidbody2D? body)
    {
        _body = body;
    }

    public override void OnEnter()
    {
        if (_body != null)
        {
            _body.velocity = new Vector2(0f, Mathf.Min(0f, _body.velocity.y));
        }
        Finish();
    }
}

public class MarkSentinelDefeatedAction : FsmStateAction
{
    private readonly PhantinelComponent _comp;

    public MarkSentinelDefeatedAction(PhantinelComponent comp)
    {
        _comp = comp;
    }

    public override void OnEnter()
    {
        _comp?.NotifySentinelDefeated();
        Finish();
    }
}

public class WaitForBothBossesDeadAction : FsmStateAction
{
    private readonly PhantinelComponent _comp;
    private float _enterTime;

    public WaitForBothBossesDeadAction(PhantinelComponent comp)
    {
        _comp = comp;
    }

    public override void OnEnter()
    {
        _enterTime = Time.unscaledTime;
        if (_comp != null)
        {
            _comp.NotifyPhantomWaitingInDeathState();
        }
    }

    public override void OnUpdate()
    {
        if (_comp == null)
        {
            Finish();
            return;
        }
        // Wait at least 0.6s after Phantom's death explosion so the visual effect finishes cleanly,
        // then as soon as Second Sentinel is also defeated, trigger Fade To Black & Bench Teleport!
        if (Time.unscaledTime - _enterTime >= 0.6f && _comp.IsSentinelDefeated())
        {
            _comp.CompleteDuoEncounterAndTeleport();
            Finish();
        }
    }
}

public class PhantomSingCute : FsmStateAction
{
    public RandomAudioClipTable.ProbabilityAudioClip[] allClips = Array.Empty<RandomAudioClipTable.ProbabilityAudioClip>();
    public AudioSource player;
    public RandomAudioClipTable table;
    public GameObject? hornet;

    private int clipTotal;
    private int cur;

    public PhantomSingCute(RandomAudioClipTable singClips, AudioSource toPlay)
    {
        allClips = singClips != null && singClips.clips != null ? singClips.clips : Array.Empty<RandomAudioClipTable.ProbabilityAudioClip>();
        player = toPlay;
        table = singClips!;
    }

    public PhantomSingCute(RandomAudioClipTable singClips, AudioSource toPlay, GameObject? hero)
    {
        allClips = singClips != null && singClips.clips != null ? singClips.clips : Array.Empty<RandomAudioClipTable.ProbabilityAudioClip>();
        player = toPlay;
        table = singClips!;
        hornet = hero;
    }

    public override void OnEnter()
    {
        cur = 0;
        clipTotal = allClips != null ? allClips.Length : 0;
        if (player != null)
        {
            player.enabled = true;
        }
    }

    public override void OnUpdate()
    {
        if (player == null || allClips == null || clipTotal <= 0) return;

        if (!player.isPlaying)
        {
            var clip = allClips[cur].Clip;
            player.clip = clip;
            player.PlayDelayed(0.85f);
            cur += 1;
            if (cur >= clipTotal)
            {
                cur = 0;
            }
        }

        if (hornet == null && HeroController.instance != null)
        {
            hornet = HeroController.instance.gameObject;
        }
        if (hornet != null)
        {
            float yDiff = Mathf.Abs(player.gameObject.transform.position.y - hornet.transform.position.y);
            yDiff /= 100f;
            if (yDiff > 1f)
            {
                yDiff = 1f;
            }
            player.volume = Mathf.Abs(0.9f - yDiff);
        }
    }

    public override void OnExit()
    {
        if (player != null)
        {
            player.enabled = false;
        }
        Finish();
    }
}
