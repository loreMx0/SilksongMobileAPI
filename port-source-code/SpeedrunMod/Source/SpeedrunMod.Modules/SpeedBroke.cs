using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using JetBrains.Annotations;
using Modding;
using Modding.Delegates;
using On;
using SpeedrunMod.Components;
using UnityEngine;
using UnityEngine.SceneManagement;
using Vasi;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class SpeedBroke : FauxMod
{
    [SerializeToSetting]
    public static bool MenuDrop = true;

    [SerializeToSetting]
    public static bool Storage = true;

    [SerializeToSetting]
    public static bool Superslides = true;

    [SerializeToSetting]
    public static bool Televator = true;

    [SerializeToSetting]
    public static bool ExplosionPogo = true;

    [SerializeToSetting]
    public static bool GrubsThroughWalls = true;

    [SerializeToSetting]
    public static bool LeverSkips = true;

    [SerializeToSetting]
    public static bool ShadeSoulLeverSkip = true;

    [SerializeToSetting]
    public static bool CrystalisedMoundSpikes = true;

    public override void Initialize()
    {
        Unload();
        On.HeroController.CanOpenInventory += CanOpenInventory;
        On.HeroController.CanQuickMap += CanQuickMap;
        On.TutorialEntryPauser.Start += AllowPause;
        On.PlayMakerFSM.OnEnable += ModifyFsm;
        On.InputHandler.Update += EnableSuperslidesAndMenuDropFall;
        On.SpellFluke.DoDamage += FlukenestDamage;
        ModHooks.GetPlayerIntHook += FlukenestNotches;
        ModHooks.ObjectPoolSpawnHook += OnObjectPoolSpawn;
        SceneManager.activeSceneChanged += SceneChanged;
        On.DeactivateIfPlayerdataFalse.OnEnable += NkgWithoutGrimmchild;
    }

    public override void Unload()
    {
        On.HeroController.CanOpenInventory -= CanOpenInventory;
        On.HeroController.CanQuickMap -= CanQuickMap;
        On.TutorialEntryPauser.Start -= AllowPause;
        On.PlayMakerFSM.OnEnable -= ModifyFsm;
        On.InputHandler.Update -= EnableSuperslidesAndMenuDropFall;
        On.SpellFluke.DoDamage -= FlukenestDamage;
        ModHooks.GetPlayerIntHook -= FlukenestNotches;
        ModHooks.ObjectPoolSpawnHook -= OnObjectPoolSpawn;
        SceneManager.activeSceneChanged -= SceneChanged;
        On.DeactivateIfPlayerdataFalse.OnEnable -= NkgWithoutGrimmchild;
    }

    private static void AllowPause(On.TutorialEntryPauser.orig_Start orig, global::TutorialEntryPauser self)
    {
        try
        {
            orig.Invoke(self);
        }
        catch
        {
        }
        if (global::HeroController.instance != null)
        {
            global::HeroController.instance.isEnteringFirstLevel = false;
        }
    }

    private static bool CanQuickMap(On.HeroController.orig_CanQuickMap orig, global::HeroController self)
    {
        if (!Storage || self == null)
            return orig.Invoke(self);

        HeroControllerStates cState = self.cState;
        return !global::GameManager.instance.isPaused &&
               !cState.onConveyor &&
               !cState.dashing &&
               !cState.backDashing &&
               (!cState.attacking || Mirror.GetField<global::HeroController, float>(self, "attack_time") >= self.ATTACK_RECOVERY_TIME) &&
               !cState.recoiling &&
               !cState.hazardDeath &&
               !cState.hazardRespawning;
    }

    private static bool CanOpenInventory(On.HeroController.orig_CanOpenInventory orig, global::HeroController self)
    {
        if (!MenuDrop || self == null)
            return orig.Invoke(self);

        self.isEnteringFirstLevel = false;
        HeroControllerStates cState = self.cState;
        bool allowed = (!global::GameManager.instance.isPaused &&
                        !self.controlReqlinquished &&
                        !cState.recoiling &&
                        !cState.transitioning &&
                        !cState.hazardDeath &&
                        !cState.hazardRespawning &&
                        !self.playerData.disablePause &&
                        self.CanInput()) ||
                       self.playerData.atBench;
        return allowed;
    }

    private static void EnableSuperslidesAndMenuDropFall(On.InputHandler.orig_Update orig, global::InputHandler self)
    {
        global::GameManager gm = global::GameManager.instance;
        global::HeroController hc = global::HeroController.instance;

        if (Superslides && gm != null && gm.TimeSlowed && hc != null)
        {
            Mirror.SetField<global::HeroController, int>(hc, "recoilSteps", 0);
            int savedCount = Mirror.GetField<global::GameManager, int>(gm, "timeSlowedCount");
            Mirror.SetField<global::GameManager, int>(gm, "timeSlowedCount", 0);
            try
            {
                orig.Invoke(self);
            }
            finally
            {
                Mirror.SetField<global::GameManager, int>(gm, "timeSlowedCount", savedCount);
            }
        }
        else
        {
            try { orig.Invoke(self); } catch { }
        }

        try
        {
            if (MenuDrop && hc != null && hc.cState != null && hc.playerData != null && !hc.cState.onGround && !hc.cState.swimming)
            {
                bool invOpen = hc.playerData.GetBool("isInventoryOpen");
                if (!invOpen && gm != null)
                {
                    global::PlayMakerFSM invFsm = Mirror.GetField<global::GameManager, global::PlayMakerFSM>(gm, "inventoryFSM");
                    if (invFsm != null)
                    {
                        string st = invFsm.ActiveStateName;
                        if (!string.IsNullOrEmpty(st) && st != "Closed" && st != "Init")
                        {
                            invOpen = true;
                        }
                    }
                }

                if (invOpen)
                {
                    hc.cState.jumping = false;
                    hc.cState.doubleJumping = false;
                    hc.cState.dashing = false;
                    Mirror.SetField<global::HeroController, int>(hc, "jump_steps", 0);
                    Mirror.SetField<global::HeroController, int>(hc, "doubleJump_steps", 0);
                    Mirror.SetField<global::HeroController, float>(hc, "dash_timer", 0f);

                    Rigidbody2D rb2d = Mirror.GetField<global::HeroController, Rigidbody2D>(hc, "rb2d") ?? hc.GetComponent<Rigidbody2D>();
                    if (rb2d != null)
                    {
                        float maxFall = hc.MAX_FALL_VELOCITY > 0f ? hc.MAX_FALL_VELOCITY : 20f;
                        Vector2 v = rb2d.velocity;
                        float targetY = v.y > 0f ? -maxFall * 0.65f : Mathf.Min(v.y - 35f * Time.deltaTime, -maxFall);
                        rb2d.velocity = new Vector2(0f, Mathf.Clamp(targetY, -maxFall * 1.35f, 0f));
                    }
                }
            }
        }
        catch
        {
        }
    }

    private static void ModifyFsm(On.PlayMakerFSM.orig_OnEnable orig, global::PlayMakerFSM self)
    {
        try
        {
            if (self != null)
            {
                Scene scene;
                string objName = ((UnityEngine.Object)self).name;
                switch (self.FsmName)
                {
                case "Call Lever":
                    if (objName.StartsWith("Lift Call Lever") && Televator && FsmUtil.GetState(self, "Check Already Called") != null)
                    {
                        FsmUtil.ChangeTransition(self, "Left", "FINISHED", "Send Msg");
                        FsmUtil.ChangeTransition(self, "Right", "FINISHED", "Send Msg");
                    }
                    break;
                case "Bottle Control":
                {
                    FsmState state = FsmUtil.GetState(self, "Shatter");
                    if (state != null && GrubsThroughWalls)
                    {
                        FsmUtil.RemoveAllOfType<BoolTest>(state);
                    }
                    break;
                }
                case "Switch Control":
                    if (objName.Contains("Ruins Lever") && LeverSkips)
                    {
                        FsmUtil.RemoveAllOfType<BoolTest>(FsmUtil.GetState(self, "Range"));
                        FsmUtil.RemoveAllOfType<BoolTest>(FsmUtil.GetState(self, "Check If Nail"));
                    }
                    break;
                case "Dream Nail":
                    if (objName == "Knight" && Storage)
                    {
                        var c1 = FsmUtil.GetAction<ListenForDreamNail>(FsmUtil.GetState(self, "Cancelable"));
                        if (c1 != null) c1.activeBool = true;
                        var c2 = FsmUtil.GetAction<ListenForDreamNail>(FsmUtil.GetState(self, "Cancelable Dash"));
                        if (c2 != null) c2.activeBool = true;
                        var c3 = FsmUtil.GetAction<ListenForDreamNail>(FsmUtil.GetState(self, "Queuing"));
                        if (c3 != null) c3.activeBool = true;
                        FsmUtil.RemoveAllOfType<BoolTest>(FsmUtil.GetState(self, "Queuing"));
                    }
                    break;
                case "Stun Control":
                    if (objName == "Hornet Boss 1" || objName == "Hornet Boss 2")
                    {
                        FsmState stun = FsmUtil.GetState(self, "Stun");
                        if (stun?.Actions != null)
                        {
                            foreach (SetIntValue item in stun.Actions.OfType<SetIntValue>())
                            {
                                if (item.intValue != null) item.intValue.Value = 1;
                            }
                        }
                    }
                    else if (objName == "Infected Knight")
                    {
                        FsmUtil.GetOrCreateInt(self, "Stun Combo").Value = 7;
                        FsmState stun = FsmUtil.GetState(self, "Stun");
                        if (stun?.Actions != null)
                        {
                            foreach (SetIntValue item2 in stun.Actions.OfType<SetIntValue>())
                            {
                                if (item2.intValue != null) item2.intValue.Value = 1;
                            }
                        }
                    }
                    break;
                case "break_floor":
                    if (objName == "One Way Wall")
                    {
                        var trig = FsmUtil.GetAction<Trigger2dEvent>(FsmUtil.GetState(self, "Idle"));
                        if (trig != null) trig.trigger = PlayMakerUnity2d.Trigger2DType.OnTriggerStay2D;
                    }
                    break;
                case "Heavy Flyer":
                    if (objName.StartsWith("Mantis Heavy Flyer"))
                    {
                        HealthManager hm = ((Component)self).gameObject.GetComponent<HealthManager>();
                        if (hm != null) hm.hp = 40;
                    }
                    break;
                case "Spell Control":
                    if (objName == "Knight")
                    {
                        FsmUtil.RemoveAction(FsmUtil.GetState(self, "Quake Antic"), 1);
                    }
                    break;
                case "Zombie Miner":
                    if (objName == "Zombie Miner 1 (3)")
                    {
                        scene = ((Component)self).gameObject.scene;
                        if (scene.name == "Mines_03" && FsmUtil.GetState(self, "CheckFirstTrigger") == null)
                        {
                            FsmBool val = new FsmBool("FirstTrigger")
                            {
                                Value = true
                            };
                            self.FsmVariables.BoolVariables = self.FsmVariables.BoolVariables.Append(val).ToArray();
                            FsmState val2 = FsmUtil.CreateState(self, "CheckFirstTrigger");
                            FsmUtil.AddAction(val2, new BoolTest
                            {
                                boolVariable = val,
                                isTrue = null,
                                isFalse = FsmEvent.AddFsmEvent(new FsmEvent("NOTFIRSTTRIGGER")),
                                everyFrame = false
                            });
                            FsmState val3 = FsmUtil.CopyState(self, "Start Shift", "FirstShift");
                            FsmUtil.RemoveAction<RandomBool>(val3);
                            var swf = FsmUtil.GetAction<SetWalkerFacing>(val3);
                            if (swf != null)
                            {
                                swf.walkRight = false;
                                swf.randomStartDir = false;
                            }
                            FsmUtil.AddAction(val3, new SetBoolValue
                            {
                                boolVariable = val,
                                boolValue = false,
                                everyFrame = false
                            });
                            FsmEvent.AddFsmEvent(new FsmEvent("STARTATTACK"));
                            FsmState val4 = FsmUtil.CopyState(self, "Movestart", "FirstMove");
                            FsmUtil.RemoveAction<WaitRandom>(val4);
                            FsmUtil.AddAction(val4, new Wait
                            {
                                time = 0.5f,
                                finishEvent = FsmEvent.FindEvent("STARTATTACK"),
                                realTime = false
                            });
                            FsmUtil.RemoveAction<BoolTest>(FsmUtil.GetState(self, "Attack Antic"));
                            FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Startled?"), "FINISHED", "CheckFirstTrigger");
                            FsmUtil.AddTransition(val2, FsmEvent.Finished, "FirstShift");
                            FsmUtil.AddTransition(val2, FsmEvent.FindEvent("NOTFIRSTTRIGGER"), "Shift?");
                            FsmUtil.ChangeTransition(val3, "FINISHED", "FirstMove");
                            val4.Transitions = new FsmTransition[0];
                            FsmUtil.AddTransition(val4, FsmEvent.FindEvent("STARTATTACK"), "End Shift");
                        }
                    }
                    break;
                case "Bouncer Control":
                    if (objName.StartsWith("Fly"))
                    {
                        scene = ((Component)self).gameObject.scene;
                        if (scene.name == "Crossroads_04")
                        {
                            ((Component)self).gameObject.GetComponent<HealthManager>()?.SetGeoSmall(2);
                        }
                    }
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Modding.Logger.LogWarn($"[SpeedrunMod:SpeedBroke] ModifyFsm error on {self?.FsmName}: {ex.Message}");
        }

        orig.Invoke(self);
    }

    private static GameObject OnObjectPoolSpawn(GameObject go)
    {
        if (!ExplosionPogo || go == null)
        {
            return go;
        }
        if (!((UnityEngine.Object)go).name.StartsWith("Gas Explosion Recycle M"))
        {
            return go;
        }
        go.layer = 11;
        NonBouncer component = go.GetComponent<NonBouncer>();
        if (component != null)
        {
            component.active = false;
        }
        return go;
    }

    private static void SceneChanged(Scene from, Scene to)
    {
        if (global::HeroController.instance == null)
            return;

        switch (to.name)
        {
        case "Ruins1_31":
            if (ShadeSoulLeverSkip)
            {
                ((MonoBehaviour)global::HeroController.instance).StartCoroutine(EnableShadeSoulLeverSkip());
            }
            break;
        case "Mines_35":
            if (CrystalisedMoundSpikes)
            {
                ((MonoBehaviour)global::HeroController.instance).StartCoroutine(AddCrystalisedMoundSpikes());
            }
            break;
        case "Fungus3_05":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(QgThornRespawn());
            break;
        case "Fungus3_08":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(QgCdashFix());
            break;
        case "Ruins1_24":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(AllSkillsSoulVials());
            break;
        case "Crossroads_11_alt":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(GreenpathBaldurInstaKill());
            break;
        case "Grimm_Main_Tent":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(RemoveNkgShield());
            break;
        }
        if (global::GameManager.instance != null && global::GameManager.instance.IsGameplayScene())
        {
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(BreakableObjectPogos());
        }
    }

    private static IEnumerator EnableShadeSoulLeverSkip()
    {
        yield return null;
        GameObject chunk = GameObject.Find("Chunk 1 1");
        if (chunk == null) yield break;
        GameObject leverGo = new GameObject("Ruins Lever", typeof(Lever), typeof(BoxCollider2D));
        leverGo.transform.position = new Vector3(38f, 56.7f);
        leverGo.layer = 8;
        Lever lever = leverGo.GetComponent<Lever>();
        lever.OnHit = delegate
        {
            FSMUtility.LocateMyFSM(GameObject.Find("Ruins Gate"), "Toll Gate")?.SendEvent("OPEN");
        };
        BoxCollider2D bcol = leverGo.GetComponent<BoxCollider2D>();
        bcol.size = new Vector2(0.4f, 0.6f);
        ((Collider2D)bcol).isTrigger = true;
        Vector2[] points = new Vector2[3]
        {
            new Vector2(21.4f, 19f),
            new Vector2(21.5f, 16f),
            new Vector2(21.5f, 19f)
        };
        EdgeCollider2D col = chunk.GetComponents<EdgeCollider2D>().FirstOrDefault(x => x.points.Length > 0 && x.points[0] == new Vector2(0f, 12f));
        if (col != null)
        {
            List<Vector2> pts = col.points.ToList();
            pts.RemoveRange(6, 2);
            pts.InsertRange(6, points);
            col.points = pts.ToArray();
        }
    }

    private static IEnumerator GreenpathBaldurInstaKill()
    {
        yield return null;
        GameObject baldurTrigger = new GameObject("Baldur Instakill Trigger", typeof(VengefulSpiritTrigger), typeof(BoxCollider2D));
        baldurTrigger.transform.position = new Vector3(79f, 12.3f);
        baldurTrigger.layer = 8;
        BoxCollider2D baldurTriggerCollider = baldurTrigger.GetComponent<BoxCollider2D>();
        baldurTriggerCollider.size = new Vector2(2f, 3.2f);
        ((Collider2D)baldurTriggerCollider).offset = new Vector2(0f, -0.6f);
        ((Collider2D)baldurTriggerCollider).isTrigger = true;
        baldurTrigger.GetComponent<VengefulSpiritTrigger>().OnVengefulSpiritHit = delegate(GameObject fireball)
        {
            GameObject val = GameObject.Find("Blocker");
            if (val != null)
            {
                string activeStateName = FSMUtility.LocateMyFSM(val, "Blocker Control")?.ActiveStateName ?? "";
                if ((activeStateName.Equals("Idle") || activeStateName.Equals("Attack Choose") || activeStateName.Equals("Goop") || activeStateName.Equals("Can Roller?") || activeStateName.Equals("Roller") || activeStateName.Equals("Shot Antic") || activeStateName.Equals("Fire") || activeStateName.Equals("Roller Assign") || activeStateName.Equals("Shot Anim End")) && !(((Component)global::HeroController.instance).transform.position.x < 98.2f))
                {
                    val.GetComponent<HealthManager>()?.Hit(new HitInstance
                    {
                        Source = fireball,
                        AttackType = AttackTypes.Spell,
                        CircleDirection = false,
                        DamageDealt = 60,
                        Direction = 180f,
                        IgnoreInvulnerable = false,
                        MagnitudeMultiplier = 1.5f,
                        MoveAngle = 0f,
                        MoveDirection = false,
                        Multiplier = 1f,
                        SpecialType = SpecialTypes.None,
                        IsExtraDamage = false
                    });
                }
            }
        };
    }

    private static IEnumerator AddCrystalisedMoundSpikes()
    {
        yield return null;
        NonBouncer[] array = UnityEngine.Object.FindObjectsOfType<NonBouncer>();
        foreach (NonBouncer nonBounce in array)
        {
            if (nonBounce != null && ((UnityEngine.Object)((Component)nonBounce).gameObject).name.StartsWith("Spike Collider"))
            {
                nonBounce.active = false;
                AudioSource tinkAudio = new GameObject("tinkAudio").AddComponent<AudioSource>();
                GameObject mp = GameObject.Find("Mines Platform");
                if (mp != null && mp.GetComponent<FlipPlatform>() != null)
                    tinkAudio.clip = mp.GetComponent<FlipPlatform>().hitSound;
                tinkAudio.volume = FixVolume.Volume;
                ((Component)nonBounce).gameObject.AddComponent<TinkEffect>().blockEffect = ((Component)tinkAudio).gameObject;
            }
        }
    }

    private static IEnumerator QgThornRespawn()
    {
        yield return null;
        GameObject go = GameObject.Find("Hazard Respawn Trigger v2 (4)");
        if (go != null)
        {
            BoxCollider2D box = go.GetComponent<BoxCollider2D>();
            if (box != null)
            {
                box.size = new Vector2(1f, 13.7f);
                ((Collider2D)box).offset = new Vector2(0f, 2.4f);
            }
        }
    }

    private static IEnumerator QgCdashFix()
    {
        yield return null;
        GameObject rc = GameObject.Find("Roof Collider");
        if (rc != null)
        {
            PolygonCollider2D col = rc.GetComponent<PolygonCollider2D>();
            if (col != null && col.points.Length > 120)
            {
                List<Vector2> pts = col.points.ToList();
                pts[116] = new Vector2(117.2f, 2.2f);
                pts[120] = new Vector2(120f, 2.2f);
                col.points = pts.ToArray();
            }
        }
        GameObject mossfly = GameObject.Find("Moss Flyer (1)");
        if (mossfly != null)
            mossfly.transform.position = new Vector3(124.7f, 10f);
    }

    private static IEnumerator AllSkillsSoulVials()
    {
        yield return null;
        GameObject go = GameObject.Find("Ruins Vial Empty");
        if (go != null)
        {
            go.AddComponent<ShadeSoulTrigger>().OnShadeSoulHit = delegate
            {
                GameObject.Find("Ruins Vial Empty (1)")?.GetComponent<Breakable>()?.BreakSelf();
                GameObject.Find("Ruins Soul Vial")?.GetComponent<Breakable>()?.BreakSelf();
            };
        }
    }

    private static IEnumerator BreakableObjectPogos()
    {
        yield return null;
        NonBouncer[] array = UnityEngine.Object.FindObjectsOfType<NonBouncer>();
        foreach (NonBouncer nonBounce in array)
        {
            if (nonBounce != null && ((Component)nonBounce).gameObject.GetComponent<Breakable>() != null && !((UnityEngine.Object)((Component)nonBounce).gameObject).name.StartsWith("Plank Solid Terrain"))
            {
                nonBounce.active = false;
            }
        }
    }

    private static void NkgWithoutGrimmchild(On.DeactivateIfPlayerdataFalse.orig_OnEnable orig, global::DeactivateIfPlayerdataFalse self)
    {
        if (self != null && ((UnityEngine.Object)((Component)self).gameObject).name == "Dream Enter Grimm")
        {
            Scene scene = ((Component)self).gameObject.scene;
            if (scene.name == "Grimm_Main_Tent")
            {
                return;
            }
        }
        orig.Invoke(self);
    }

    private static IEnumerator RemoveNkgShield()
    {
        yield return null;
        GameObject shield = GameObject.Find("Grimm_sleep_shield");
        if (shield != null)
        {
            UnityEngine.Object.Destroy(shield);
        }
    }

    private static void FlukenestDamage(On.SpellFluke.orig_DoDamage orig, global::SpellFluke self, GameObject obj, int upwardrecursionamount, bool burst)
    {
        int num = (PlayerData.instance.GetBool("equippedCharm_19") ? 7 : 5);
        ((object)self).GetType().GetField("damage", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(self, num);
        orig.Invoke(self, obj, upwardrecursionamount, burst);
    }

    private static int FlukenestNotches(string intname, int orig)
    {
        return (intname == "charmCost_11") ? 2 : PlayerData.instance.GetIntInternal(intname);
    }
}
