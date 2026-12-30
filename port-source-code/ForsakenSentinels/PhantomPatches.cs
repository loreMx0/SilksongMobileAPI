using System;
using System.Collections;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using Silksong.AssetHelper.ManagedAssets;
using Silksong.FsmUtil;
using TeamCherry.Localization;
using UnityEngine;
using UnityEngine.SceneManagement;
using Bounds = UnityEngine.Bounds;

namespace PhantinelBoss;

internal static class PhantomAndSentiPatches
{
    public static bool FsmState_LoadActions_Prefix(FsmState __instance)
    {
        return !FsmMobileLockHelper.ShouldBlockLoadActions(__instance);
    }

    public static void ModifyPhantom(PlayMakerFSM __instance)
    {
        try
        {
            if (__instance == null || __instance.gameObject == null) return;
            if (__instance.name == "Phantom" && __instance.FsmName == "Control" &&
                __instance.gameObject.layer == LayerMask.NameToLayer("Enemies"))
            {
                if (!PhantinelBossPlugin.ShouldActivateEncounterInCurrentScene())
                    return;

                if (__instance.gameObject.GetComponent<PhantinelComponent>() == null)
                {
                    PhantinelBossPlugin.Log?.LogInfo("[ForsakenSentinels] Attaching PhantinelComponent to Phantom in Organ_01!");
                    __instance.gameObject.AddComponent<PhantinelComponent>();
                }
            }
        }
        catch (Exception ex)
        {
            PhantinelBossPlugin.Log?.LogError($"[ForsakenSentinels] ModifyPhantom error: {ex}");
        }
    }

    // Android HybridCLR Rule: Postfix on Language.Get(string key, string sheetTitle) must declare both parameters!
    public static void ChangePhantomTitle(string key, string sheetTitle, ref string __result)
    {
        if (!PhantinelBossPlugin.ShouldActivateEncounterInCurrentScene())
            return;

        __result = key switch
        {
            "PHANTOM_SUPER" => Language.CurrentLanguage() switch
            {
                LanguageCode.EN => "Forsaken",
                _ => __result
            },
            "PHANTOM_MAIN" => Language.CurrentLanguage() switch
            {
                LanguageCode.EN => "Sentinels",
                _ => __result
            },
            _ => __result
        };
    }
}

public class PhantinelComponent : MonoBehaviour
{
    private GameObject? ambientFly;
    private GameObject? perchedFly;
    private GameObject[] arenaFlies = Array.Empty<GameObject>();

    private readonly ManualLogSource l = BepInEx.Logging.Logger.CreateLogSource("ForsakenSentinels");
    private PlayMakerFSM _phanControl = null!;
    private GameObject senti = null!;
    private GameObject TeamWind = null!;
    private PlayMakerFSM _senControl = null!;
    private HealthManager? _phanHm;
    private HealthManager? _sentiHm;
    private Rigidbody2D? _phanRb;

    private bool _setupFinished;
    private bool _sentinelDefeated;
    private bool _phantomWaitingInDeathState;
    private bool _duoEncounterCompleted;
    private float _bothDeadSinceTime = -1f;

    // Anti-float watchdog fields for Phantom
    private string _lastPhanState = "";
    private float _phanStateEnterTime;

    private void Awake()
    {
        StartCoroutine(SetupBoss());
    }

    private SendEventByName CreateSendToPhan()
    {
        FsmEventTarget targetPhantom = new FsmEventTarget
        {
            gameObject = new FsmOwnerDefault
            {
                gameObject = _phanControl.gameObject,
                ownerOption = OwnerDefaultOption.SpecifyGameObject
            },
            target = FsmEventTarget.EventTarget.GameObject
        };
        return new SendEventByName
        {
            eventTarget = targetPhantom,
            sendEvent = "TEAM NEXT",
            delay = 1f,
            everyFrame = true
        };
    }

    private SendEventByName CreateSendToSenti()
    {
        FsmEventTarget targetSenti = new FsmEventTarget
        {
            gameObject = new FsmOwnerDefault
            {
                gameObject = senti,
                ownerOption = OwnerDefaultOption.SpecifyGameObject
            },
            target = FsmEventTarget.EventTarget.GameObject
        };
        return new SendEventByName
        {
            eventTarget = targetSenti,
            sendEvent = "TEAM NEXT",
            delay = 1f,
            everyFrame = true
        };
    }

    public bool IsSentinelDefeated()
    {
        if (_sentinelDefeated) return true;
        if (senti == null || !senti.activeInHierarchy) return true;
        if (_sentiHm != null && (_sentiHm.hp <= 0 || _sentiHm.isDead)) return true;
        if (_senControl != null)
        {
            string st = _senControl.ActiveStateName ?? "";
            if (st == "Enc End Pause" || st == "Blow" || st == "Death")
            {
                return true;
            }
        }
        return false;
    }

    public void NotifySentinelDefeated()
    {
        if (_sentinelDefeated) return;
        _sentinelDefeated = true;
        l.LogInfo("[ForsakenSentinels] Second Sentinel defeated!");
        HideSentinelAndCorpseVisuals();
    }

    public void NotifyPhantomWaitingInDeathState()
    {
        _phantomWaitingInDeathState = true;
        l.LogInfo($"[ForsakenSentinels] Phantom entered 'Death Wait Phantom' (SentinelAlreadyDefeated={IsSentinelDefeated()})!");
    }

    private void HideSentinelAndCorpseVisuals()
    {
        try
        {
            if (senti != null)
            {
                var mr = senti.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = false;
                if (senti.transform.childCount > 40)
                {
                    var corpse = senti.transform.GetChild(40);
                    if (corpse != null)
                    {
                        corpse.position = new Vector3(80f, 200f, 0f);
                        var cmr = corpse.GetComponent<MeshRenderer>();
                        if (cmr != null) cmr.enabled = false;
                    }
                }
            }
        }
        catch { }
    }

    private void Update()
    {
        if (!_setupFinished || _duoEncounterCompleted) return;

        // Detect Second Sentinel defeat via HealthManager or FSM state
        if (!_sentinelDefeated && IsSentinelDefeated())
        {
            NotifySentinelDefeated();
        }

        if (_phanControl != null)
        {
            string pst = _phanControl.ActiveStateName ?? "";

            // Track Phantom state duration for anti-floating protection
            if (pst != _lastPhanState)
            {
                _lastPhanState = pst;
                _phanStateEnterTime = Time.unscaledTime;
            }
            else
            {
                float elapsed = Time.unscaledTime - _phanStateEnterTime;
                // 1) If Phantom ever stalls in "Evade Antic" or "Evade" in mid-air (> 1.25s), unstick her immediately
                if ((pst == "Evade Antic" || pst == "Evade") && elapsed > 1.25f)
                {
                    _phanControl.SendEvent("FINISHED");
                    if (elapsed > 1.6f)
                    {
                        if (_phanRb != null && _phanRb.gravityScale <= 0.01f)
                        {
                            _phanRb.gravityScale = 1f;
                        }
                        transform.SetPositionY(105.765f);
                        _phanControl.SetState("Idle");
                        _phanStateEnterTime = Time.unscaledTime;
                    }
                }
                // 2) If Phantom is in "Phantom Ally Wait" and Second Sentinel is already defeated (or already in Team Descend/combat), advance Phantom
                else if (pst == "Phantom Ally Wait" && elapsed > 2.5f && (_sentinelDefeated || (_senControl != null && _senControl.ActiveStateName == "Phase 2 Antic")))
                {
                    _phanControl.SendEvent(_sentinelDefeated ? "NEXT" : "TEAM NEXT");
                    _phanStateEnterTime = Time.unscaledTime;
                }
                // 3) If Phantom is in a grounded combat state ("Idle", "Walk", "Run", "Slash", "Parry") while floating in the air (y > 106.35f), snap to floor
                else if ((pst == "Idle" || pst == "Walk" || pst == "Run" || pst == "Slash Antic" || pst == "Parry Antic") &&
                         transform.position.y > 106.35f && elapsed > 0.25f)
                {
                    if (_phanRb != null)
                    {
                        if (_phanRb.gravityScale <= 0.01f) _phanRb.gravityScale = 1f;
                        _phanRb.velocity = new Vector2(_phanRb.velocity.x, Mathf.Min(0f, _phanRb.velocity.y));
                    }
                    transform.SetPositionY(105.765f);
                }
            }

            // Detect Phantom waiting in Death Wait Phantom (or already in Fade To Black)
            if (!_phantomWaitingInDeathState && pst == "Death Wait Phantom")
            {
                _phantomWaitingInDeathState = true;
            }
        }

        // As soon as BOTH Phantom is in Death Wait Phantom AND Second Sentinel is defeated, complete the encounter!
        if (_phantomWaitingInDeathState && _sentinelDefeated)
        {
            if (_bothDeadSinceTime < 0f)
            {
                _bothDeadSinceTime = Time.unscaledTime;
            }
            else if (Time.unscaledTime - _bothDeadSinceTime >= 0.65f)
            {
                CompleteDuoEncounterAndTeleport();
            }
        }
    }

    public void CompleteDuoEncounterAndTeleport()
    {
        if (_duoEncounterCompleted) return;
        _duoEncounterCompleted = true;

        l.LogInfo("[ForsakenSentinels] Both Phantom and Second Sentinel are defeated — triggering Fade To Black & Bench Teleport!");
        HideSentinelAndCorpseVisuals();

        try
        {
            if (_phanControl != null)
            {
                // Make sure Fade To Black transitions to Pantheon of Pharloom's "Custom Boss Dead" if that state exists
                var customBossDead = _phanControl.GetState("Custom Boss Dead");
                var fadeToBlack = _phanControl.GetState("Fade To Black");
                if (customBossDead != null && fadeToBlack != null)
                {
                    var waitAct = _phanControl.GetFirstActionOfType<Wait>("Fade To Black");
                    if (waitAct != null) waitAct.time = 0f;
                    bool hasTrans = false;
                    if (fadeToBlack.Transitions != null)
                    {
                        foreach (var tr in fadeToBlack.Transitions)
                        {
                            if (tr != null && tr.ToState == "Custom Boss Dead")
                            {
                                hasTrans = true;
                                break;
                            }
                        }
                    }
                    if (!hasTrans)
                    {
                        _phanControl.AddTransition("Fade To Black", "FINISHED", "Custom Boss Dead");
                    }
                }

                _phanControl.SendEvent("TEAM NEXT");
                if ((_phanControl.ActiveStateName ?? "") == "Death Wait Phantom")
                {
                    _phanControl.SetState("Fade To Black");
                }
            }
        }
        catch (Exception ex)
        {
            l.LogWarning($"[ForsakenSentinels] CompleteDuoEncounterAndTeleport FSM transition warning: {ex.Message}");
        }

        StartCoroutine(EnsurePantheonBenchTeleportFallbackRoutine());
    }

    private IEnumerator EnsurePantheonBenchTeleportFallbackRoutine()
    {
        // Give Fade To Black -> Custom Boss Dead 0.4s to fire naturally first
        yield return new WaitForSecondsRealtime(0.4f);

        try
        {
            // If Pantheon of Pharloom's PhantomDeadNotification is in the scene, ensure its BossDead() method is called
            // so BossRushController teleports the player back to the bench!
            MonoBehaviour[] allMbs = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            if (allMbs != null)
            {
                foreach (var mb in allMbs)
                {
                    if (mb == null) continue;
                    Type t = mb.GetType();
                    if (t.Name == "PhantomDeadNotification" || t.Name == "BossEncounterCompleteNotification")
                    {
                        // Check if BossRushController is still active (meaning BossDead hasn't fired yet)
                        bool rushStillActive = true;
                        Type? brcType = AccessTools.TypeByName("PantheonOfPharloom.BossRushController");
                        if (brcType != null)
                        {
                            object? inst = AccessTools.Field(brcType, "Instance")?.GetValue(null);
                            if (inst != null)
                            {
                                PropertyInfo? isActProp = AccessTools.Property(brcType, "IsActive");
                                if (isActProp != null && isActProp.GetValue(inst) is bool bVal)
                                {
                                    rushStillActive = bVal;
                                }
                            }
                        }

                        if (rushStillActive)
                        {
                            MethodInfo? bossDeadMi = AccessTools.Method(t, "BossDead");
                            if (bossDeadMi != null)
                            {
                                l.LogInfo("[ForsakenSentinels] Invoking PantheonOfPharloom PhantomDeadNotification.BossDead() to teleport player back to bench!");
                                bossDeadMi.Invoke(mb, null);
                            }
                        }
                        break;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            l.LogWarning($"[ForsakenSentinels] Pantheon bench teleport fallback warning: {ex.Message}");
        }
    }

    private static void SetSortingOrderAndBounds(GameObject root, int sortingOrder)
    {
        if (root == null) return;
        try
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var comp in root.GetComponentsInChildren<Component>(true))
            {
                if (comp == null || comp.GetType().Name != "tk2dSprite") continue;
                var prop = comp.GetType().GetProperty("SortingOrder", flags);
                if (prop != null && prop.CanWrite) prop.SetValue(comp, sortingOrder);
            }
            var mr = root.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.forceRenderingOff = false;
                mr.bounds = new UnityEngine.Bounds(Vector3.zero, new Vector3(1000f, 1000f, 1000f));
            }
        }
        catch { }
    }

    private IEnumerator SetupBoss()
    {
        yield return PhantinelBossPlugin.EnsureHang17bTemplatesExtracted();

        Scene organScene = gameObject.scene;
        GameObject? sentiObj = PhantinelBossPlugin.InstantiateExtractedTemplate("Song Knight", organScene);
        GameObject? ambObj = PhantinelBossPlugin.InstantiateExtractedTemplate("Silkfly Ambient", organScene);
        GameObject? perchObj = PhantinelBossPlugin.InstantiateExtractedTemplate("Silkfly Ambient Perched", organScene);

        if (sentiObj == null || ambObj == null || perchObj == null)
        {
            l.LogError($"[ForsakenSentinels] Failed to instantiate hang_17b templates (SongKnight={sentiObj != null}, Silkfly={ambObj != null}, Perchfly={perchObj != null}).");
            yield break;
        }

        if (PlayerData.instance != null)
        {
            PlayerData.instance.encounteredSongChevalierBoss = true;
        }

        senti = sentiObj;
        senti.name = "Second Sentinel";

        PhantinelBossPlugin.StripDeactivateComponents(senti);

        senti.transform.position = new Vector3(76.5f, 106f, 0f);
        senti.transform.localScale = new Vector3(-1f, 1f, 1f);
        senti.SetActive(true);
        if (!senti.activeInHierarchy)
        {
            senti.transform.SetParent(null, true);
            senti.SetActive(true);
        }
        SetSortingOrderAndBounds(senti, 500);

        ambientFly = ambObj;
        ambientFly.name = "Silkfly Normal";
        PhantinelBossPlugin.StripDeactivateComponents(ambientFly);

        perchedFly = perchObj;
        perchedFly.name = "Silkfly Perched";
        PhantinelBossPlugin.StripDeactivateComponents(perchedFly);

        // Wait 1 frame so Second Sentinel's PlayMakerFSM.Awake() and Start() finish before we lock and modify states
        yield return null;

        GetComponents();
        FixSenti();
        SetupSilkflies();
        CoordinateIntro();
        DeathManager();
        CoordinateHealth();
        PrepareTeamBlast();
        TeamAttack();

        _phanControl.EnsureFsmLoadedAndLocked();
        _senControl.EnsureFsmLoadedAndLocked();
        FsmMobileLockHelper.TryForceStartFsm(_senControl);

        // Attach OrganArenaSafetyLeash ONLY to Second Sentinel (Phantom uses her native Organ_01 physics + anti-float watchdog)
        var sentiLeash = senti.GetComponent<OrganArenaSafetyLeash>() ?? senti.AddComponent<OrganArenaSafetyLeash>();
        sentiLeash.ControlFsm = _senControl;
        sentiLeash.Body = senti.GetComponent<Rigidbody2D>();
        sentiLeash.BoxCol = senti.GetComponent<BoxCollider2D>();
        sentiLeash.IsSentinel = true;

        _setupFinished = true;
        l.LogInfo($"[ForsakenSentinels] Second Sentinel spawned at {senti.transform.position} (active={senti.activeInHierarchy}, state='{_senControl.ActiveStateName}')!");
    }

    private void GetComponents()
    {
        _phanControl = gameObject.LocateMyFSM("Control");
        _senControl = senti.LocateMyFSM("Control");
        _phanHm = gameObject.GetComponent<HealthManager>();
        _sentiHm = senti.GetComponent<HealthManager>();
        _phanRb = gameObject.GetComponent<Rigidbody2D>();
        if (_sentiHm != null)
        {
            _sentiHm.OnDeath += NotifySentinelDefeated;
        }
        _phanControl.EnsureFsmLoadedAndLocked();
        _senControl.EnsureFsmLoadedAndLocked();
    }

    private void FixSenti()
    {
        // Prevent pre-fight dialogue from occurring:
        FsmUtil.ChangeTransition(_senControl, "Init", "UNENCOUNTERED", "Encountered");

        // Prevent Senti's boss title from appearing:
        var battleStart = _senControl.GetState("Battle Start");
        if (battleStart?.Actions != null && battleStart.Actions.Length > 6)
        {
            battleStart.Actions[6].enabled = false;
        }
        battleStart?.RemoveActionsOfType<DisplayBossTitle>();

        // Change Senti's multi-hits to reflect the Exhaust Organ wall coordinates (72.15 .. 96.85):
        var multiHit = senti.LocateMyFSM("Save Hero");
        if (multiHit != null)
        {
            multiHit.EnsureFsmLoadedAndLocked();
            var st2 = FsmUtil.GetState(multiHit, "State 2");
            if (st2?.Actions != null)
            {
                foreach (var act in st2.Actions)
                {
                    if (act is FloatClamp clamp)
                    {
                        clamp.minValue = 72.15f;
                        clamp.maxValue = 96.85f;
                    }
                }
            }
        }

        var dashSlash3 = FsmUtil.GetState(_senControl, "Dash Slash 3");
        if (dashSlash3?.Actions != null)
        {
            foreach (var act in dashSlash3.Actions)
            {
                if (act is FloatClamp clamp)
                {
                    clamp.minValue = 72.15f;
                    clamp.maxValue = 96.85f;
                }
            }
        }

        // Clamp Dive L (205..265) and Dive R (275..335) strictly downward so Dive NEVER launches horizontally
        var diveL = _senControl.GetFirstActionOfType<FloatClamp>("Dive L");
        if (diveL != null) { diveL.minValue = 205f; diveL.maxValue = 265f; }

        var diveR = _senControl.GetFirstActionOfType<FloatClamp>("Dive R");
        if (diveR != null) { diveR.minValue = 275f; diveR.maxValue = 335f; }

        _senControl.GetState("Dive")?.AddAction(new Wait
        {
            time = 0.55f,
            finishEvent = FsmEvent.GetFsmEvent("LAND") ?? FsmEvent.Finished,
            realTime = false
        });

        var sentiRb = senti.GetComponent<Rigidbody2D>();
        _senControl.InsertAction("First Idle", new ZeroHorizontalVelocityAction(sentiRb), 0);
        _senControl.InsertAction("Idle", new ZeroHorizontalVelocityAction(sentiRb), 0);

        // Set ConstrainPosition yMin to 105.85f (the true Organ_01 floor height; 104f was ~2 units underground!)
        var c = senti.GetComponent<ConstrainPosition>() ?? senti.AddComponent<ConstrainPosition>();
        c.constrainX = true;
        c.xMin = 72.15f;
        c.xMax = 96.85f;
        c.constrainY = true;
        c.yMin = OrganArenaSafetyLeash.SentinelFloorY;
        c.yMax = 200f;
    }

    private void SetupSilkflies()
    {
        if (ambientFly == null || perchedFly == null) return;

        var pbiAmb = ambientFly.GetComponent<PersistentBoolItem>();
        if (pbiAmb != null) pbiAmb.enabled = false;
        var pbiPerch = perchedFly.GetComponent<PersistentBoolItem>();
        if (pbiPerch != null) pbiPerch.enabled = false;

        float[] xFly = new float[] { 103.234f, 105.489f, 127.9104f };
        float[] yFly = new float[] { 87f, 75.8677f, 91.0935f };
        float[] xSit = new float[] { 101.3855f, 104.6476f, 110f, 115f };

        for (int f = 0; f < 3; f++)
        {
            var flyer = Instantiate(ambientFly);
            flyer.name = "Silkfly Path Air " + f;
            flyer.transform.position = new Vector3(xFly[f], yFly[f], transform.position.z);
            flyer.SetActive(true);
        }
        for (int s = 0; s < 4; s++)
        {
            var pflyer = Instantiate(perchedFly);
            pflyer.name = "Silkfly Path Perched " + s;
            pflyer.transform.position = new Vector3(xSit[s], 104.5677f, transform.position.z);
            pflyer.SetActive(true);
        }

        ambientFly.GetComponent<PlayMakerFSM>().enabled = false;
        perchedFly.GetComponent<PlayMakerFSM>().enabled = false;
        ambientFly.transform.GetChild(0).gameObject.SetActive(false);
        ambientFly.transform.GetChild(1).gameObject.SetActive(false);
        perchedFly.transform.GetChild(0).gameObject.SetActive(false);
        perchedFly.transform.GetChild(1).gameObject.SetActive(false);

        var set1 = 0;
        float[] listenX = new float[] { 75f, 80f, 87.654f, 78f };
        for (int a = 0; a < 4; a++)
        {
            float listenY = UnityEngine.Random.Range(-1f, 1.5f);
            float z = (a == 0 && a == 3) ? 3.615f : 4f;

            var pFly = Instantiate(perchedFly);
            pFly.name = "Silkfly Arena Perched " + a;
            pFly.transform.position = new Vector3(82.6914f + set1, 107.7305f, z);
            pFly.SetActive(true);

            var aFly = Instantiate(ambientFly);
            aFly.name = "Silkfly Arena Air " + a;
            aFly.transform.position = new Vector3(listenX[a], 107f + listenY, ambientFly.transform.position.z);
            aFly.SetActive(true);

            arenaFlies = arenaFlies.AddToArray<GameObject>(aFly);
            arenaFlies = arenaFlies.AddToArray<GameObject>(pFly);
            set1 += 1;
        }

        ambientFly.SetActive(false);
        perchedFly.SetActive(false);
    }

    private void CoordinateIntro()
    {
        GameObject? bossSceneGo = GameObject.Find("Boss Scene");
        var _sceneCtrl = bossSceneGo != null ? bossSceneGo.LocateMyFSM("Control") : null;
        _sceneCtrl.EnsureFsmLoadedAndLocked();

        // Disable steam hazards:
        GameObject.Find("Exhaust Column New")?.SetActive(false);
        GameObject.Find("Exhaust Column New (1)")?.SetActive(false);
        GameObject.Find("Exhaust Column New (2)")?.SetActive(false);
        GameObject.Find("Exhaust Column New (3)")?.SetActive(false);
        GameObject.Find("Exhaust Column Timer (1)")?.SetActive(false);

        // Remove Senti's alert range to make activation dependent on external signal:
        var encDormant = _senControl.GetState("Enc Dormant");
        if (encDormant?.Actions != null && encDormant.Actions.Length > 2)
        {
            encDormant.Actions[2].enabled = false;
        }

        if (_sceneCtrl != null)
        {
            // Make Phantom sing in the Dormant state:
            if (_phanControl.GetState("Sing")?.Actions != null && _phanControl.GetState("Sing")!.Actions.Length > 3 &&
                _phanControl.GetState("Sing")!.Actions[3] is EnemySingControl aud)
            {
                RandomAudioClipTable? singPlay = aud.singAudioTable?.value as RandomAudioClipTable;
                GameObject? organPlayer = GameObject.Find("Organ Phantom");
                if (organPlayer != null && singPlay != null && singPlay.clips != null && singPlay.clips.Length > 0)
                {
                    AudioSource source = organPlayer.GetComponent<AudioSource>() ?? organPlayer.AddComponent<AudioSource>();
                    source.enabled = false;
                    source.clip = singPlay.clips[0].Clip;
                    source.volume = 0.85f;
                    source.pitch = 1f;
                    source.minDistance = 50f;
                    source.maxDistance = 175f;
                    source.loop = false;
                    source.playOnAwake = true;
                    source.mute = false;

                    GameObject? heroGo = HeroController.instance != null ? HeroController.instance.gameObject : null;
                    FsmState singInit = new FsmState(_sceneCtrl.fsm);
                    singInit.Name = "Sing Init";
                    singInit.Actions = new FsmStateAction[]
                    {
                        new PhantomSingCute(singPlay, source, heroGo),
                        FsmMobileLockHelper.CloneAction(_sceneCtrl.GetStateAction("Init", 11))
                    };
                    _sceneCtrl.AddState(singInit);
                    singInit.EnsureStateLoadedAndLocked();
                    _sceneCtrl.ChangeTransition("Init", "ENTER", "Sing Init");
                    _sceneCtrl.AddTransition("Sing Init", "ENTER", "Enter");
                    if (_sceneCtrl.ActiveStateName == "Init")
                    {
                        _sceneCtrl.SendEvent("ENTER");
                    }
                }
            }

            // Shorten Phantom's pause before organ hit:
            if (_sceneCtrl.GetState("Enter")?.Actions != null && _sceneCtrl.GetState("Enter")!.Actions.Length > 3 &&
                _sceneCtrl.GetState("Enter")!.Actions[3] is Wait enWait)
            {
                enWait.time = 0.8f;
            }

            // Send WAKE event to Senti partway through Phantom intro:
            SendEventByName start = new SendEventByName();
            start.sendEvent = "WAKE";
            start.delay = 0f;
            start.everyFrame = true;
            FsmEventTarget target_boss = new FsmEventTarget();
            target_boss.gameObject = new FsmOwnerDefault { gameObject = senti, ownerOption = OwnerDefaultOption.SpecifyGameObject };
            target_boss.target = FsmEventTarget.EventTarget.GameObject;
            start.eventTarget = target_boss;
            _sceneCtrl.AddAction("FG Column", start);

            if (_sceneCtrl.GetState("FG Column")?.Actions != null && _sceneCtrl.GetState("FG Column")!.Actions.Length > 2 &&
                _sceneCtrl.GetState("FG Column")!.Actions[2] is ActivateGameObject Dmg)
            {
                GameObject? fDmg = Dmg.gameObject?.gameObject?.value;
                if (fDmg != null)
                {
                    fDmg.transform.position = new Vector3(transform.position.x + 14.23f, transform.position.y, fDmg.transform.position.z);
                }
            }
            _sceneCtrl.EnsureFsmLoadedAndLocked();
        }

        // Make Phantom's arrival fog column appear on the right side of the arena:
        GameObject? fogFg = GameObject.Find("Fog Column FG");
        if (fogFg != null)
        {
            fogFg.transform.position = new Vector3(14.23f, 0f, 0f);
        }
        var col = GameObject.Find("Fog Column Antic");
        if (col != null)
        {
            col.transform.position = new Vector3(col.transform.position.x + 14.23f, col.transform.position.y, col.transform.position.z);
        }

        if (transform.position.x < 85f)
        {
            gameObject.transform.position = new Vector3(transform.position.x + 14.23f, transform.position.y, transform.position.z);
        }

        // CRITICAL FIX: Clone "Evade Antic" Actions[0] so FsmUtil.AddAction("Start Pause", ...)
        // does NOT overwrite .State on "Evade Antic"'s own action (which caused Phantom to freeze floating in mid-air)!
        var evadeAnticState = _phanControl.GetState("Evade Antic");
        if (evadeAnticState?.Actions != null && evadeAnticState.Actions.Length > 0)
        {
            _phanControl.AddAction("Start Pause", FsmMobileLockHelper.CloneAction(evadeAnticState.Actions[0]));
        }

        _phanControl.AddAction("Start Pause", new WakeSentinelIfDormant(_senControl));
        _phanControl.AddAction("Idle", new WakeSentinelIfDormant(_senControl));
    }

    private void DeathManager()
    {
        _senControl.AddAction("Enc End Pause", new SetMeshRenderer
        {
            gameObject = new FsmOwnerDefault { gameObject = senti, ownerOption = OwnerDefaultOption.SpecifyGameObject },
            active = false
        });
        _senControl.AddAction("Enc End Pause", new MarkSentinelDefeatedAction(this));
        _senControl.RemoveTransition("Enc End Pause", "FINISHED");

        if (senti.transform.childCount > 40)
        {
            var corpse = senti.transform.GetChild(40);
            var corpseControl = corpse.gameObject.LocateMyFSM("Death");
            if (corpseControl != null)
            {
                corpseControl.EnsureFsmLoadedAndLocked();
                corpseControl.RemoveTransition("Blow", "FINISHED");
                corpseControl.AddAction("Blow", new SetPosition2D
                {
                    GameObject = new FsmOwnerDefault { gameObject = corpse.gameObject, ownerOption = OwnerDefaultOption.SpecifyGameObject },
                    Vector = new Vector2(80f, 200f),
                    Space = Space.World,
                    EveryFrame = false
                });
                corpseControl.AddAction("Blow", new MarkSentinelDefeatedAction(this));
                corpseControl.AddAction("Blow", CreateSendToPhan());
                corpseControl.EnsureFsmLoadedAndLocked();
            }
        }

        // Make Phantom skip death/cross stitch cutscene:
        Tk2dPlayAnimationWithEvents d = (Tk2dPlayAnimationWithEvents)_phanControl.GetState("Final Parry")!.Actions[6];
        d.clipName = "Death Stagger";
        _phanControl.AddAction("Final Parry", new NextFrameEvent { sendEvent = FsmEvent.GetFsmEvent("NEXT") });
        _phanControl.ChangeTransition("Final Parry", "NEXT", "Death Steam");
        var f = _phanControl.GetState("Final Parry")!;
        f.Actions[16].enabled = false;
        f.Actions[13].enabled = false;
        f.Actions[12].enabled = false;
        _phanControl.AddAction("Death Explode", new SetMeshRenderer
        {
            gameObject = new FsmOwnerDefault { ownerOption = OwnerDefaultOption.UseOwner },
            active = false
        });
        _phanControl.AddAction("Death Steam", new RaisePhantom(gameObject));

        // Stop Cross Stitch fade-to-black until BOTH bosses are dead, then transition to Fade To Black & Bench Teleport:
        FsmState DeadWaitP = new FsmState(_phanControl.fsm);
        DeadWaitP.Name = "Death Wait Phantom";
        DeadWaitP.Actions = new FsmStateAction[]
        {
            new WaitForBothBossesDeadAction(this)
        };
        _phanControl.AddState(DeadWaitP);
        DeadWaitP.EnsureStateLoadedAndLocked();
        _phanControl.ChangeTransition("Death Explode", "FINISHED", "Death Wait Phantom");
        _phanControl.AddTransition("Death Wait Phantom", "TEAM NEXT", "Fade To Black");

        _senControl.AddAction("Enc End Pause", CreateSendToPhan());
    }

    private void CoordinateHealth()
    {
        SetHP halfPhantom = new SetHP
        {
            target = new FsmOwnerDefault { gameObject = _phanControl.gameObject, ownerOption = OwnerDefaultOption.SpecifyGameObject },
            hp = 325
        };
        SetHP halfSenti = new SetHP
        {
            target = new FsmOwnerDefault { gameObject = senti, ownerOption = OwnerDefaultOption.SpecifyGameObject },
            hp = 400
        };

        _phanControl.AddAction("Dragoon Rage", halfSenti);

        SubtractHP PhanDown = new SubtractHP
        {
            target = new FsmOwnerDefault { gameObject = senti, ownerOption = OwnerDefaultOption.SpecifyGameObject },
            amount = (int)senti.GetComponent<HealthManager>().hp / 2
        };
        SubtractHP SentiDown = new SubtractHP
        {
            target = new FsmOwnerDefault { ownerOption = OwnerDefaultOption.UseOwner },
            amount = (int)_phanControl.gameObject.GetComponent<HealthManager>().hp / 2
        };

        _phanControl.AddAction("Death Explode", PhanDown);
        _senControl.AddAction("Enc End Pause", SentiDown);

        FsmState P2Antic = new FsmState(_senControl.fsm);
        P2Antic.Name = "Phase 2 Antic";
        _senControl.AddState(P2Antic);

        _senControl.InsertAction("Idle", new BoolTest
        {
            boolVariable = _senControl.GetBoolVariable("P2"),
            isTrue = FsmEvent.GetFsmEvent("WAKE"),
            isFalse = FsmEvent.GetFsmEvent("WALL"),
            everyFrame = false
        }, 0);
        _senControl.InsertAction("Move Choice", new BoolTest
        {
            boolVariable = _senControl.GetBoolVariable("P2"),
            isTrue = FsmEvent.GetFsmEvent("WAKE"),
            isFalse = FsmEvent.GetFsmEvent("WALL"),
            everyFrame = false
        }, 0);
        _senControl.InsertAction("Do Move", new BoolTest
        {
            boolVariable = _senControl.GetBoolVariable("P2"),
            isTrue = FsmEvent.GetFsmEvent("WAKE"),
            isFalse = FsmEvent.GetFsmEvent("WALL"),
            everyFrame = false
        }, 0);

        _senControl.AddTransition("Idle", "WAKE", "Leave Antic");
        _senControl.AddTransition("Move Choice", "WAKE", "Leave Antic");
        _senControl.AddTransition("Do Move", "WAKE", "Leave Antic");
        _senControl.ChangeTransition("Leave Jump", "FINISHED", "Phase 2 Antic");

        P2Antic.Actions = new FsmStateAction[] { halfPhantom, CreateSendToPhan() };
        P2Antic.EnsureStateLoadedAndLocked();
    }

    private void PrepareTeamBlast()
    {
        if (_senControl.GetStateAction("WindSlash", 9) is SpawnObjectFromGlobalPool s)
        {
            var norm = s.gameObject?.value;
            if (norm != null)
            {
                var blast = Instantiate(norm);
                blast.SetActive(false);
                blast.name = "Team Wind Blast Base";
                TeamWind = blast;
            }
        }
    }

    private void TeamAttack()
    {
        FsmOwnerDefault OwnerS = new FsmOwnerDefault { gameObject = senti, ownerOption = OwnerDefaultOption.SpecifyGameObject };
        _senControl.AddIntVariable("Rage Blasts");

        FsmState PListen = new FsmState(_phanControl.fsm);
        PListen.Name = "Phantom Ally Wait";
        _phanControl.AddState(PListen);
        PListen.Actions = new FsmStateAction[]
        {
            new SetPosition2D
            {
                GameObject = new FsmOwnerDefault { gameObject = _phanControl.gameObject, ownerOption = OwnerDefaultOption.SpecifyGameObject },
                Vector = new Vector2(84.5f, 122.2f),
                Space = Space.World,
                EveryFrame = true
            },
            new BoolTest
            {
                boolVariable = _phanControl.GetBoolVariable("Did Rage"),
                isTrue = FsmEvent.GetFsmEvent("NEXT")
            }
        };
        PListen.EnsureStateLoadedAndLocked();

        _phanControl.AddTransition("Dragoon Away", "RAGE", "Phantom Ally Wait");

        _phanControl.AddAction("Dragoon Away", new BoolTest
        {
            boolVariable = _phanControl.GetBoolVariable("Raging"),
            isTrue = FsmEvent.GetFsmEvent("RAGE")
        });

        _senControl.AddAction("Phase 2 Antic", new SetPosition2D
        {
            GameObject = OwnerS,
            Vector = new Vector2(85f, 132f),
            Space = Space.World,
            EveryFrame = true
        });

        _senControl.AddAction("Phase 2 Antic", new SetVelocityByScale
        {
            gameObject = new FsmOwnerDefault { gameObject = senti, ownerOption = OwnerDefaultOption.SpecifyGameObject },
            speed = 0f,
            ySpeed = 0f,
            everyFrame = true
        });

        _senControl.AddAction("Phase 2 Antic", new SetIntValue
        {
            intVariable = _senControl.GetIntVariable("Rage Blasts"),
            intValue = 4,
            everyFrame = false
        });

        _senControl.AddAction("Phase 2 Antic", new ScaleChange(senti, -1));
        _senControl.AddAction("Phase 2 Antic", new PrepP2(_senControl));

        FsmState AirYell = new FsmState(_phanControl.fsm);
        AirYell.Name = "Air Roar";
        AirYell.Actions = new FsmStateAction[]
        {
            FsmMobileLockHelper.CloneAction(_phanControl.GetState("Dragoon Roar")!.Actions[1]),
            FsmMobileLockHelper.CloneAction(_phanControl.GetState("Dragoon Roar")!.Actions[2]),
            FsmMobileLockHelper.CloneAction(_phanControl.GetState("Dragoon Roar")!.Actions[4]),
            new Wait { time = 1.5f, finishEvent = FsmEvent.GetFsmEvent("NEXT") },
            new SetPosition2D
            {
                GameObject = new FsmOwnerDefault { gameObject = _phanControl.gameObject, ownerOption = OwnerDefaultOption.SpecifyGameObject },
                Vector = new Vector2(_phanControl.GetFloatVariable("Dragoon X").value, _phanControl.GetFloatVariable("Dragoon Y").value),
                Space = Space.World,
                EveryFrame = true
            },
            new ActivateSilkflies(arenaFlies)
        };
        _phanControl.AddState(AirYell);
        AirYell.EnsureStateLoadedAndLocked();

        FsmState StartTeam = new FsmState(_phanControl.fsm);
        StartTeam.Name = "Start Team Attack";
        StartTeam.Actions = new FsmStateAction[]
        {
            CreateSendToSenti(),
            new Wait { time = 1.91f, finishEvent = FsmEvent.GetFsmEvent("NEXT") }
        };
        _phanControl.AddState(StartTeam);
        StartTeam.EnsureStateLoadedAndLocked();

        var dropTime = (SetFloatValue)_phanControl.GetState("Dragoon Rage")!.Actions[3];
        dropTime.floatValue = 0.95f;

        FsmState Descend = new FsmState(_senControl.fsm);
        Descend.Name = "Team Descend";
        Descend.Actions = new FsmStateAction[]
        {
            new Tk2dPlayAnimation
            {
                gameObject = OwnerS,
                animLibName = "",
                clipName = "Dive Attack"
            },
            new AnimatePositionTo
            {
                gameObject = new FsmOwnerDefault { gameObject = senti, ownerOption = OwnerDefaultOption.UseOwner },
                toValue = new Vector3(95.2224f, 106f, 0f),
                localSpace = false,
                time = new FsmFloat(0.45f),
                speed = new FsmFloat(1f),
                delay = new FsmFloat(0f),
                easeType = EaseFsmAction.EaseType.linear,
                reverse = false,
                realTime = false
            },
            new SetIsKinematic2d
            {
                gameObject = OwnerS,
                isKinematic = false
            },
            FsmMobileLockHelper.CloneAction(_senControl.GetStateAction("Rapid Slash Connect", 5))
        };
        _senControl.AddState(Descend);
        Descend.EnsureStateLoadedAndLocked();

        FsmState WindUp = new FsmState(_senControl.fsm);
        WindUp.Name = "Team Pos";
        WindUp.Actions = new FsmStateAction[]
        {
            new Tk2dPlayAnimationWithEvents
            {
                gameObject = new FsmOwnerDefault { gameObject = senti, ownerOption = OwnerDefaultOption.UseOwner },
                clipName = "Wind Slash Antic",
                animationCompleteEvent = FsmEvent.GetFsmEvent("FINISHED")
            },
            new AnimatePositionTo
            {
                gameObject = new FsmOwnerDefault { gameObject = senti, ownerOption = OwnerDefaultOption.SpecifyGameObject },
                toValue = new Vector3(95.2224f, 107.85f, 0f),
                localSpace = false,
                time = new FsmFloat(0.15f),
                speed = new FsmFloat(1f),
                delay = new FsmFloat(0f),
                easeType = EaseFsmAction.EaseType.linear,
                reverse = false,
                realTime = false
            },
            new SetGravity2dScale
            {
                gameObject = OwnerS,
                gravityScale = 0f
            },
            new ScaleChange(senti, 1)
        };
        _senControl.AddState(WindUp);
        WindUp.EnsureStateLoadedAndLocked();

        var clone = Instantiate(_phanControl.transform.GetChild(12));
        clone.gameObject.name = "Senti Focus";
        clone.SetRotationZ(270f);

        FsmState ChargeUp = new FsmState(_senControl.fsm);
        ChargeUp.Name = "Team Charge";
        ChargeUp.Actions = new FsmStateAction[]
        {
            new Wait { time = 1f, finishEvent = FsmEvent.GetFsmEvent("FINISHED") },
            new ObjectJitter
            {
                gameObject = new FsmOwnerDefault { gameObject = senti, ownerOption = OwnerDefaultOption.SpecifyGameObject },
                x = 0.45f,
                y = 0.45f,
                z = 0f,
                allowMovement = false,
                limitFps = 0f
            },
            new ActivateGameObject
            {
                gameObject = new FsmOwnerDefault { gameObject = clone.gameObject, ownerOption = OwnerDefaultOption.SpecifyGameObject },
                activate = true,
                recursive = false,
                resetOnExit = false,
                everyFrame = false
            },
            new SetPosition2D
            {
                GameObject = new FsmOwnerDefault { gameObject = clone.gameObject, ownerOption = OwnerDefaultOption.SpecifyGameObject },
                Vector = new Vector2(72.75f, 107.5f),
                Space = Space.World,
                EveryFrame = false
            }
        };
        _senControl.AddState(ChargeUp);
        ChargeUp.EnsureStateLoadedAndLocked();

        FsmState TeamBlast = new FsmState(_senControl.fsm);
        TeamBlast.Name = "Team Blast";
        TeamBlast.Actions = new FsmStateAction[]
        {
            FsmMobileLockHelper.CloneAction(_senControl.GetState("WindSlash")!.Actions[2]),
            FsmMobileLockHelper.CloneAction(_senControl.GetState("WindSlash")!.Actions[3]),
            FsmMobileLockHelper.CloneAction(_senControl.GetState("WindSlash")!.Actions[5]),
            FsmMobileLockHelper.CloneAction(_senControl.GetState("WindSlash")!.Actions[6]),
            FsmMobileLockHelper.CloneAction(_senControl.GetState("WindSlash")!.Actions[10]),
            new TeamBlastInst(TeamWind)
        };
        _senControl.AddState(TeamBlast);
        TeamBlast.EnsureStateLoadedAndLocked();

        FsmState More = new FsmState(_senControl.fsm);
        More.Name = "Team Repeat?";
        More.Actions = new FsmStateAction[]
        {
            new IntAdd
            {
                intVariable = _senControl.GetIntVariable("Rage Blasts"),
                add = -1,
                everyFrame = false
            },
            new IntCompare
            {
                integer1 = _senControl.GetIntVariable("Rage Blasts"),
                integer2 = 0,
                lessThan = FsmEvent.GetFsmEvent("CANCEL"),
                equal = FsmEvent.GetFsmEvent("CANCEL")
            },
            new Wait
            {
                time = 1f,
                finishEvent = FsmEvent.GetFsmEvent("FINISHED")
            }
        };
        _senControl.AddState(More);
        More.EnsureStateLoadedAndLocked();

        // Transitions:
        _phanControl.AddTransition("Phantom Ally Wait", "NEXT", "Pos");
        _phanControl.AddTransition("Phantom Ally Wait", "TEAM NEXT", "Air Roar");
        _phanControl.AddTransition("Air Roar", "NEXT", "Start Team Attack");
        _phanControl.AddTransition("Start Team Attack", "NEXT", "Pos");

        _senControl.AddTransition("Phase 2 Antic", "TEAM NEXT", "Team Descend");
        _senControl.AddTransition("Team Descend", "FINISHED", "Team Pos");
        _senControl.AddTransition("Team Pos", "FINISHED", "Team Charge");
        _senControl.AddTransition("Team Charge", "FINISHED", "Team Blast");
        _senControl.AddTransition("Team Blast", "FINISHED", "Team Repeat?");
        _senControl.AddTransition("Team Repeat?", "FINISHED", "Team Pos");
        _senControl.AddTransition("Team Repeat?", "CANCEL", "Jump Fall");
        _senControl.AddAction("Jump Fall", new SetGravity2dScale
        {
            gameObject = OwnerS,
            gravityScale = _senControl.GetFloatVariable("Gravity")
        });
        _senControl.AddAction("Jump Fall", FsmMobileLockHelper.CloneAction(_senControl.GetStateAction("Dash Slash End 2", 2)));
    }
}
