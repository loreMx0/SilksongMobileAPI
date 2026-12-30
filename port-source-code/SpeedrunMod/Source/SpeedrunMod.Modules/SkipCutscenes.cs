using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GlobalEnums;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using JetBrains.Annotations;
using Modding;
using On;
using On.HutongGames.PlayMaker.Actions;
using UnityEngine;
using UnityEngine.SceneManagement;
using Vasi;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class SkipCutscenes : FauxMod
{
    private static readonly string[] DREAMERS = new string[3]
    {
        "Deepnest_Spider_Town",
        "Fungus3_archive_02",
        "Ruins2_Watcher_Room"
    };

    private static readonly string[] PD_BOOLS = new string[8]
    {
        "hasCharm",
        "unchainedHollowKnight",
        "encounteredMimicSpider",
        "infectedKnightEncountered",
        "mageLordEncountered",
        "mageLordEncountered_2",
        "encounteredHornet",
        "enteredGGAtrium"
    };

    private static readonly Dictionary<string, int> PD_INTS = new Dictionary<string, int>
    {
        { "hornetGreenpath", 4 }
    };

    public override void Initialize()
    {
        Unload();
        On.CinematicSequence.Begin += CinematicBegin;
        On.FadeSequence.Begin += FadeBegin;
        On.AnimatorSequence.Begin += AnimatorBegin;
        On.InputHandler.SetSkipMode += OnSetSkip;
        On.GameManager.BeginSceneTransitionRoutine += BeginSceneTransition;
        On.HutongGames.PlayMaker.Actions.EaseColor.OnEnter += FastEaseColor;
        On.GameManager.FadeSceneInWithDelay += NoFade;
        ModHooks.NewGameHook += OnNewGame;
        SceneManager.activeSceneChanged += SceneChanged;
        On.PlayMakerFSM.OnEnable += ModifyFsm;
    }

    public override void Unload()
    {
        On.CinematicSequence.Begin -= CinematicBegin;
        On.FadeSequence.Begin -= FadeBegin;
        On.AnimatorSequence.Begin -= AnimatorBegin;
        On.InputHandler.SetSkipMode -= OnSetSkip;
        On.GameManager.BeginSceneTransitionRoutine -= BeginSceneTransition;
        On.HutongGames.PlayMaker.Actions.EaseColor.OnEnter -= FastEaseColor;
        On.GameManager.FadeSceneInWithDelay -= NoFade;
        SceneManager.activeSceneChanged -= SceneChanged;
        ModHooks.NewGameHook -= OnNewGame;
        On.PlayMakerFSM.OnEnable -= ModifyFsm;
    }

    private static void ApplyNewSaveCutsceneFlags()
    {
        try
        {
            if (PlayerData.instance == null)
                return;

            foreach (string boolName in PD_BOOLS)
            {
                PlayerData.instance.SetBool(boolName, true);
            }
            foreach (KeyValuePair<string, int> kv in PD_INTS)
            {
                PlayerData.instance.SetInt(kv.Key, kv.Value);
            }
        }
        catch (Exception ex)
        {
            Modding.Logger.LogWarn($"[SpeedrunMod:SkipCutscenes] ApplyNewSaveCutsceneFlags error: {ex.Message}");
        }
    }

    private static void OnNewGame()
    {
        ApplyNewSaveCutsceneFlags();
        GameObject scenery = GameObject.Find("Hollow_Knight_scenery");
        if (scenery != null)
        {
            UnityEngine.Object.Destroy(scenery);
        }
        if (global::HeroController.instance != null)
        {
            global::HeroController.instance.isEnteringFirstLevel = false;
        }
        if (global::GameManager.instance != null)
        {
            ((MonoBehaviour)global::GameManager.instance).StartCoroutine(EnsureTutorial01FadeInAndControlRoutine());
        }
    }

    private static IEnumerator SkipOpeningSequencesRoutine()
    {
        for (int frame = 0; frame < 180; frame++)
        {
            string sceneName = SceneManager.GetActiveScene().name;
            if (sceneName == "Tutorial_01")
            {
                yield return EnsureTutorial01FadeInAndControlRoutine();
                yield break;
            }

            SkipAllActiveCutsceneObjectsInScene();
            yield return null;
        }
    }

    private static void SkipAllActiveCutsceneObjectsInScene()
    {
        try
        {
            global::InputHandler ih = global::InputHandler.Instance;
            if (ih != null)
            {
                ih.SetSkipMode(SkipPromptMode.SKIP_INSTANT);
            }

            SkippableSequence[] seqs = UnityEngine.Object.FindObjectsOfType<SkippableSequence>();
            if (seqs != null)
            {
                for (int i = 0; i < seqs.Length; i++)
                {
                    if (seqs[i] != null)
                    {
                        try { seqs[i].Skip(); } catch { }
                    }
                }
            }

            // Safely fast-forward OpeningSequence and CutsceneHelper without breaking asyncLoad.allowSceneActivation
            // or double-calling BeginSceneTransition!
            MonoBehaviour[] mbs = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>();
            if (mbs != null)
            {
                for (int i = 0; i < mbs.Length; i++)
                {
                    MonoBehaviour mb = mbs[i];
                    if (mb == null) continue;
                    Type t = mb.GetType();
                    string tn = t.Name;
                    if (tn == "OpeningSequence")
                    {
                        // Do NOT set isAsync = false! Instead, if asyncLoad has reached 0.9f, set allowSceneActivation = true!
                        FieldInfo fiAsyncLoad = t.GetField("asyncLoad", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        if (fiAsyncLoad != null)
                        {
                            try
                            {
                                AsyncOperation op = fiAsyncLoad.GetValue(mb) as AsyncOperation;
                                if (op != null && op.progress >= 0.89f)
                                {
                                    op.allowSceneActivation = true;
                                }
                            }
                            catch { }
                        }
                    }
                    else if (tn == "CutsceneHelper")
                    {
                        // Zero out waitBeforeFadeIn and startPause on CutsceneHelper so it calls DoSceneLoad() immediately once
                        foreach (string fName in new string[] { "waitBeforeFadeIn", "startPause" })
                        {
                            FieldInfo fi = t.GetField(fName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                            if (fi != null && fi.FieldType == typeof(float))
                            {
                                try { fi.SetValue(mb, 0f); } catch { }
                            }
                        }
                    }
                }
            }
        }
        catch
        {
        }
    }

    private static IEnumerator EnsureTutorial01FadeInAndControlRoutine()
    {
        for (int i = 0; i < 25; i++)
        {
            try
            {
                if (global::GameManager.instance != null)
                {
                    global::GameManager.instance.FadeSceneIn();
                }
                if (global::HeroController.instance != null)
                {
                    global::HeroController.instance.isEnteringFirstLevel = false;
                }
                foreach (string blankerName in new string[] { "Blanker Black", "Blanker White" })
                {
                    GameObject bl = GameObject.Find(blankerName);
                    if (bl != null)
                    {
                        SpriteRenderer sr = bl.GetComponent<SpriteRenderer>();
                        if (sr != null && sr.color.a > 0.01f)
                        {
                            Color c = sr.color;
                            sr.color = new Color(c.r, c.g, c.b, 0f);
                        }
                    }
                }
            }
            catch { }
            yield return null;
        }
    }

    private static IEnumerator NoFade(On.GameManager.orig_FadeSceneInWithDelay orig, global::GameManager self, float delay)
    {
        yield return orig.Invoke(self, 0f);
    }

    private static void FastEaseColor(On.HutongGames.PlayMaker.Actions.EaseColor.orig_OnEnter orig, global::HutongGames.PlayMaker.Actions.EaseColor self)
    {
        try
        {
            if (self != null && ((FsmStateAction)self).Owner != null &&
                ((UnityEngine.Object)((FsmStateAction)self).Owner).name == "Blanker White" &&
                ((EaseFsmAction)self).time != null &&
                Math.Abs((double)((EaseFsmAction)self).time.Value - 0.3) < 0.05)
            {
                ((EaseFsmAction)self).time.Value = 0.066f;
            }
        }
        catch
        {
        }
        orig.Invoke(self);
    }

    private static void ZeroAllWaits(FsmState state, float value = 0f)
    {
        if (state == null || state.Actions == null)
            return;

        float safeVal = value <= 0f ? 0.01f : value;
        foreach (FsmStateAction act in state.Actions)
        {
            if (act is Wait w && w.time != null)
            {
                w.time.Value = safeVal;
            }
        }
    }

    private static void ModifyFsm(On.PlayMakerFSM.orig_OnEnable orig, global::PlayMakerFSM self)
    {
        try
        {
            if (self != null)
            {
                string objName = ((UnityEngine.Object)self).name;
                switch (self.FsmName)
                {
                case "Get Fireball":
                    if (objName == "Knight Get Fireball")
                    {
                        ZeroAllWaits(FsmUtil.GetState(self, "Start"), 0f);
                        ZeroAllWaits(FsmUtil.GetState(self, "Rumble"), 0f);
                        FsmUtil.RemoveAllOfType<iTweenMoveBy>(FsmUtil.GetState(self, "Start"));
                        FsmUtil.RemoveAllOfType<iTweenMoveBy>(FsmUtil.GetState(self, "Rumble"));
                        FsmUtil.RemoveAllOfType<iTweenMoveBy>(FsmUtil.GetState(self, "Get"));
                    }
                    else if (objName == "Knight Get Fireball Lv2")
                    {
                        ZeroAllWaits(FsmUtil.GetState(self, "Start"), 0f);
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Start"), "FINISHED", "Get PlayerData");
                        FsmUtil.RemoveAllOfType<iTweenMoveBy>(FsmUtil.GetState(self, "Start"));
                        FsmUtil.RemoveAllOfType<iTweenMoveBy>(FsmUtil.GetState(self, "Rumble"));
                        FsmUtil.RemoveAllOfType<iTweenMoveBy>(FsmUtil.GetState(self, "Get"));
                    }
                    break;

                case "Check Fall":
                    if (objName == "Knight Cutscene Animator")
                    {
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Init"), "FALSE", "Stop Fall");
                        ZeroAllWaits(FsmUtil.GetState(self, "Black"), 0f);
                        FsmState stopFallState = FsmUtil.GetState(self, "Stop Fall");
                        if (stopFallState != null)
                        {
                            FsmUtil.AddMethod(stopFallState, () =>
                            {
                                if (global::HeroController.instance != null)
                                    global::HeroController.instance.isEnteringFirstLevel = false;
                                if (global::GameManager.instance != null)
                                    global::GameManager.instance.FadeSceneIn();
                            });
                        }
                    }
                    break;

                case "Get Scream":
                    if (objName == "Knight Get Scream")
                    {
                        ZeroAllWaits(FsmUtil.GetState(self, "Start"), 0.1f);
                        ZeroAllWaits(FsmUtil.GetState(self, "Fall"), 0.3f);
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Start"), "FINISHED", "Get");
                        FsmUtil.RemoveAction<AudioPlayerOneShotSingle>(FsmUtil.GetState(self, "Start"));
                        FsmUtil.RemoveAllOfType<iTweenMoveBy>(FsmUtil.GetState(self, "Start"));
                        FsmUtil.RemoveAllOfType<iTweenMoveBy>(FsmUtil.GetState(self, "Get"));
                        Transform orbs = ((Component)self).gameObject.GetComponentsInChildren<Transform>(true)
                            .FirstOrDefault(t => ((UnityEngine.Object)t).name == "Orbs");
                        if (orbs != null)
                            ((Component)orbs).gameObject.SetActive(false);
                    }
                    break;

                case "Get Shadow Dash":
                    if (objName == "Dish Plat")
                    {
                        ZeroAllWaits(FsmUtil.GetState(self, "Fall"), 1f);
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Fall"), "FINISHED", "UI Msg");
                    }
                    break;

                case "corpse":
                    if (objName == "Corpse Mage Lord 2(Clone)")
                    {
                        ZeroAllWaits(FsmUtil.GetState(self, "Steam"), 0f);
                        ZeroAllWaits(FsmUtil.GetState(self, "Ready"), 0f);
                        ZeroAllWaits(FsmUtil.GetState(self, "Pause"), 0f);
                        ZeroAllWaits(FsmUtil.GetState(self, "Land"), 0f);
                        (from transform in ((Component)self).gameObject.GetComponentsInChildren<Transform>(true)
                         where ((UnityEngine.Object)transform).name == "Soul Breath"
                         select transform).ToList().ForEach(transform => ((Component)transform).gameObject.SetActive(false));
                    }
                    else if (objName == "Corpse Big Fly 1(Clone)")
                    {
                        ZeroAllWaits(FsmUtil.GetState(self, "Init"), 0f);
                        ZeroAllWaits(FsmUtil.GetState(self, "Steam"), 0f);
                        ZeroAllWaits(FsmUtil.GetState(self, "Ready"), 0f);
                    }
                    break;

                case "Pickup":
                    if (objName == "Quake Pickup")
                    {
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Wait"), "FINISHED", "Appear");
                        ZeroAllWaits(FsmUtil.GetState(self, "Wait"), 0.5f);
                    }
                    break;

                case "Get Quake":
                    if (objName == "Knight Get Quake")
                    {
                        ZeroAllWaits(FsmUtil.GetState(self, "Start"), 0.1f);
                        ZeroAllWaits(FsmUtil.GetState(self, "Fall"), 0.3f);
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Start"), "FINISHED", "Get");
                        FsmUtil.RemoveAction<AudioPlayerOneShotSingle>(FsmUtil.GetState(self, "Start"));
                        FsmUtil.RemoveAllOfType<iTweenMoveBy>(FsmUtil.GetState(self, "Start"));
                        FsmUtil.RemoveAllOfType<iTweenMoveBy>(FsmUtil.GetState(self, "Get"));
                        Transform orbs = ((Component)self).gameObject.GetComponentsInChildren<Transform>(true)
                            .FirstOrDefault(t => ((UnityEngine.Object)t).name == "Orbs");
                        if (orbs != null)
                            ((Component)orbs).gameObject.SetActive(false);
                    }
                    break;

                case "Control":
                    if (objName == "Crystal Shaman")
                    {
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Land Hero"), "FINISHED", "Get PlayerData 2");
                    }
                    else if (objName == "Dreamer Scene 2")
                    {
                        ZeroAllWaits(FsmUtil.GetState(self, "Fade Out"), 1f);
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Take Control"), "FINISHED", "Fade Out");
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Fade Out"), "FINISHED", "Set Compass Point");
                    }
                    else if (objName == "Dreamer NPC")
                    {
                        FsmUtil.RemoveAction<FindGameObject>(FsmUtil.GetState(self, "Cinematic"));
                        FsmUtil.RemoveAction<SendMessage>(FsmUtil.GetState(self, "Cinematic"));
                        FsmUtil.RemoveAction<FadeAudio>(FsmUtil.GetState(self, "Cinematic"));
                        FsmUtil.AddAction(FsmUtil.GetState(self, "Cinematic"), new NextFrameEvent
                        {
                            sendEvent = FsmEvent.GetFsmEvent("CINEMATIC END")
                        });
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Set Hegemol"), "FINISHED", "Return");
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Set Lurien"), "FINISHED", "Return");
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Set Monomon"), "FINISHED", "Return");
                    }
                    else if (objName == "Blue Plinth")
                    {
                        ZeroAllWaits(FsmUtil.GetState(self, "Send Event"), 0.15f);
                        string[] states = new string[4] { "Start Pause", "Glow Start", "Complete Pause", "Final Glow" };
                        foreach (string stName in states)
                        {
                            ZeroAllWaits(FsmUtil.GetState(self, stName));
                        }
                    }
                    break;

                case "Conversation Control":
                    if (objName == "Dreamer Plaque Inspect")
                    {
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Hero Anim"), "FINISHED", "Map Msg?");
                    }
                    break;

                case "burster":
                    if (objName == "Corpse Big Fly Burster(Clone)")
                    {
                        ZeroAllWaits(FsmUtil.GetState(self, "Landed"));
                        ZeroAllWaits(FsmUtil.GetState(self, "Stop Emit"));
                        ZeroAllWaits(FsmUtil.GetState(self, "Stop"));
                        ZeroAllWaits(FsmUtil.GetState(self, "Gurg 1"));
                        ZeroAllWaits(FsmUtil.GetState(self, "Burst"));
                        ZeroAllWaits(FsmUtil.GetState(self, "State 1"));
                    }
                    break;

                case "Mage Lord":
                    if (objName == "Mage Lord")
                    {
                        FsmState state3 = FsmUtil.GetState(self, "Set Entry Point");
                        if (state3 != null && state3.Actions != null && state3.Actions.Length >= 6)
                        {
                            for (int k = 0; k < 4; k++)
                            {
                                FsmUtil.RemoveAction(state3, 2);
                            }
                        }
                    }
                    break;

                case "IK Control":
                    if (objName == "Infected Knight")
                    {
                        FsmState state = FsmUtil.GetState(self, "Roar Start");
                        FsmState state2 = FsmUtil.GetState(self, "Roar End");
                        FsmUtil.AddAction(state, FsmUtil.GetAction<SetInvincible>(state2));
                        FsmUtil.AddAction(state, FsmUtil.GetAction<SetCollider>(state2));
                        FsmUtil.AddAction(state, FsmUtil.GetAction<SetIsKinematic2d>(state2));
                        FsmUtil.RemoveAction<SetInvincible>(state2);
                        FsmUtil.RemoveAction<SetCollider>(state2);
                        FsmUtil.RemoveAction<SetIsKinematic2d>(state2);
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Waiting"), "BATTLE START", "GG Wait");
                    }
                    break;

                case "Toll Machine Bench":
                    if (objName == "Toll Machine Bench")
                    {
                        ZeroAllWaits(FsmUtil.GetState(self, "Pause Before Box Drop"), 0.1f);
                        ZeroAllWaits(FsmUtil.GetState(self, "Box Down"), 0.8f);
                        ZeroAllWaits(FsmUtil.GetState(self, "Bench Up"), 1.3f);
                        tk2dSpriteAnimator anim = ((Component)self).gameObject.GetComponent<tk2dSpriteAnimator>();
                        if (anim != null && anim.GetClipByName("Box_disappear") != null)
                            anim.GetClipByName("Box_disappear").fps = 45f;
                        FsmUtil.RemoveAction<AudioPlayerOneShotSingle>(FsmUtil.GetState(self, "Box Down"));
                        var playAnim = FsmUtil.GetAction<Tk2dPlayAnimationWithEvents>(FsmUtil.GetState(self, "Bench Up"));
                        if (playAnim?.gameObject?.GameObject?.Value != null)
                        {
                            var bAnim = playAnim.gameObject.GameObject.Value.GetComponent<tk2dSpriteAnimator>();
                            if (bAnim?.DefaultClip != null)
                                bAnim.DefaultClip.fps = 32f;
                        }
                        FsmState benchUp = FsmUtil.GetState(self, "Bench Up");
                        if (benchUp != null && benchUp.Actions != null && benchUp.Actions.Length > 7)
                        {
                            if (benchUp.Actions[6] is AudioPlayerOneShotSingle a6) a6.delay = 0.45f;
                            if (benchUp.Actions[7] is AudioPlayerOneShotSingle a7) a7.delay = 0.95f;
                            if (benchUp.Actions[5] is AudioPlayerOneShotSingle a5)
                            {
                                a5.delay = 0.7f;
                                FsmUtil.AddAction(FsmUtil.GetState(self, "Box Down"), a5);
                                FsmUtil.RemoveAction(benchUp, 5);
                            }
                        }
                    }
                    break;

                case "Fade":
                    if (objName == "RestBench Spider")
                    {
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Idle"), "FIRST STRUGGLE", "Start Fade");
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Finish Fade"), "FINISHED", "Capture End");
                        string[] states = new string[4] { "Start Fade", "Capture End", "Fade Up", "Land" };
                        foreach (string text in states)
                        {
                            ZeroAllWaits(FsmUtil.GetState(self, text), 0.5f);
                        }
                    }
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Modding.Logger.LogWarn($"[SpeedrunMod:SkipCutscenes] ModifyFsm error on {self?.FsmName}: {ex.Message}");
        }

        orig.Invoke(self);
    }

    private static void SceneChanged(Scene from, Scene to)
    {
        try
        {
            if (to.name == "Opening_Sequence" || to.name == "Prologue_Cutscene" || to.name == "Intro_Cutscene_Prologue")
            {
                SkipAllActiveCutsceneObjectsInScene();
                if (global::GameManager.instance != null)
                {
                    ((MonoBehaviour)global::GameManager.instance).StartCoroutine(SkipOpeningSequencesRoutine());
                }
            }

            global::HeroController instance = global::HeroController.instance;
            if (instance != null)
            {
                ((MonoBehaviour)instance).StartCoroutine(AbsRadSkip(to));
                ((MonoBehaviour)instance).StartCoroutine(PureVesselPrimeSkip(to));
                ((MonoBehaviour)instance).StartCoroutine(StatueWait(to));
                ((MonoBehaviour)instance).StartCoroutine(StagCutscene());
                ((MonoBehaviour)instance).StartCoroutine(AbyssShriekPickup(to));
                ((MonoBehaviour)instance).StartCoroutine(KingsBrandHornet(to));
                ((MonoBehaviour)instance).StartCoroutine(KingsBrandAvalanche(to));
                ((MonoBehaviour)instance).StartCoroutine(BlackEgg(to));
                ((MonoBehaviour)instance).StartCoroutine(DreamerReturn(to));
            }
        }
        catch (Exception ex)
        {
            Modding.Logger.LogWarn($"[SpeedrunMod:SkipCutscenes] SceneChanged error: {ex.Message}");
        }
    }

    private static IEnumerator StagCutscene()
    {
        yield return null;
        GameObject stag = GameObject.Find("Stag");
        if (stag != null)
        {
            global::PlayMakerFSM ctrl = FSMUtility.LocateMyFSM(stag, "Stag Control");
            if (ctrl != null)
            {
                ZeroAllWaits(FsmUtil.GetState(ctrl, "Arrive Pause"));
                ZeroAllWaits(FsmUtil.GetState(ctrl, "Activate"));
                var anim = stag.GetComponent<tk2dSpriteAnimator>();
                if (anim != null && anim.GetClipByName("Arrive") != null)
                    anim.GetClipByName("Arrive").fps = 24f;
                FsmUtil.RemoveAction<AudioPlayerOneShotSingle>(FsmUtil.GetState(ctrl, "Arrive Pause"));
            }
        }
    }

    private static IEnumerator StatueWait(Scene to)
    {
        if (to.name != "GG_Workshop")
            yield break;

        foreach (global::PlayMakerFSM fsm in from x in UnityEngine.Object.FindObjectsOfType<global::PlayMakerFSM>()
            where x != null && x.FsmName == "GG Boss UI"
            select x)
        {
            FsmUtil.ChangeTransition(FsmUtil.GetState(fsm, "On Left"), "FINISHED", "Dream Box Down");
            FsmUtil.ChangeTransition(FsmUtil.GetState(fsm, "On Right"), "FINISHED", "Dream Box Down");
            var act = FsmUtil.GetAction<SetPlayerDataString>(fsm, "Impact", 2);
            if (act != null)
                FsmUtil.InsertAction(FsmUtil.GetState(fsm, "Dream Box Down"), 0, act);
        }
    }

    private static IEnumerator PureVesselPrimeSkip(Scene to)
    {
        if (to.name == "GG_Hollow_Knight")
        {
            yield return null;
            GameObject hkPrime = GameObject.Find("HK Prime");
            if (hkPrime != null)
            {
                global::PlayMakerFSM control = FSMUtility.LocateMyFSM(hkPrime, "Control");
                if (control != null)
                {
                    FsmUtil.ChangeTransition(FsmUtil.GetState(control, "Init"), "FINISHED", "Intro Roar");
                    ZeroAllWaits(FsmUtil.GetState(control, "Intro 2"), 0.01f);
                    ZeroAllWaits(FsmUtil.GetState(control, "Intro 1"), 0.01f);
                    ZeroAllWaits(FsmUtil.GetState(control, "Intro Roar"), 1f);
                }
            }
        }
    }

    private static IEnumerator AbsRadSkip(Scene to)
    {
        if (to.name == "GG_Radiance")
        {
            yield return null;
            GameObject bc = GameObject.Find("Boss Control");
            if (bc != null)
            {
                global::PlayMakerFSM control = FSMUtility.LocateMyFSM(bc, "Control");
                GameObject sun = GameObject.Find("Sun");
                if (sun != null) UnityEngine.Object.Destroy(sun);
                GameObject feathers = GameObject.Find("feather_particles");
                if (feathers != null) UnityEngine.Object.Destroy(feathers);
                FsmState setup = FsmUtil.GetState(control, "Setup");
                if (setup != null)
                {
                    ZeroAllWaits(setup, 1.5f);
                    FsmUtil.RemoveAction(setup, 5);
                    FsmUtil.RemoveAction(setup, 4);
                    FsmUtil.ChangeTransition(setup, "FINISHED", "Eye Flash");
                }
                ZeroAllWaits(FsmUtil.GetState(control, "Title Up"), 1f);
            }
        }
    }

    private static IEnumerator AbyssShriekPickup(Scene to)
    {
        if (to.name == "Abyss_12")
        {
            yield return null;
            GameObject go = GameObject.Find("Scream 2 Get");
            if (go != null)
            {
                global::PlayMakerFSM shriek = FSMUtility.LocateMyFSM(go, "Scream Get");
                FsmUtil.ChangeTransition(FsmUtil.GetState(shriek, "Move To"), "FINISHED", "Get");
                ZeroAllWaits(FsmUtil.GetState(shriek, "Get Pause"));
                ZeroAllWaits(FsmUtil.GetState(shriek, "Land"));
            }
        }
    }

    private static IEnumerator KingsBrandHornet(Scene to)
    {
        if (to.name == "Deepnest_East_12")
        {
            yield return null;
            GameObject go = GameObject.Find("Hornet Blizzard Return Scene");
            if (go != null)
            {
                global::PlayMakerFSM hornet = FSMUtility.LocateMyFSM(go, "Control");
                ZeroAllWaits(FsmUtil.GetState(hornet, "Fade Pause"));
                ZeroAllWaits(FsmUtil.GetState(hornet, "Fade In"));
                ZeroAllWaits(FsmUtil.GetState(hornet, "Land"));
            }
        }
    }

    private static IEnumerator KingsBrandAvalanche(Scene to)
    {
        if (to.name == "Room_Wyrm")
        {
            yield return null;
            GameObject go = GameObject.Find("Avalanche End");
            if (go != null)
            {
                global::PlayMakerFSM avalanche = FSMUtility.LocateMyFSM(go, "Control");
                ZeroAllWaits(FsmUtil.GetState(avalanche, "Fade"), 1f);
            }
        }
    }

    private static IEnumerator BlackEgg(Scene to)
    {
        if (to.name == "Room_temple")
        {
            yield return null;
            GameObject go = GameObject.Find("Final Boss Door");
            if (go != null)
            {
                global::PlayMakerFSM door = FSMUtility.LocateMyFSM(go, "Control");
                ZeroAllWaits(FsmUtil.GetState(door, "Take Control"));
                ZeroAllWaits(FsmUtil.GetState(door, "Shake"), 1f);
                ZeroAllWaits(FsmUtil.GetState(door, "Barrier Flash"));
                ZeroAllWaits(FsmUtil.GetState(door, "Blow"));
                ZeroAllWaits(FsmUtil.GetState(door, "Door Off"));
                ZeroAllWaits(FsmUtil.GetState(door, "Roar"));
                ZeroAllWaits(FsmUtil.GetState(door, "Roar End"), 1f);
            }
        }
    }

    private static IEnumerator DreamerReturn(Scene to)
    {
        if (DREAMERS.Contains(to.name) && global::HeroController.instance != null && global::HeroController.instance.IsDreamReturning)
        {
            yield return null;
            GameObject knight = GameObject.Find("Knight");
            if (knight != null)
            {
                FSMUtility.LocateMyFSM(knight, "Spell Control")?.SendEvent("FSM CANCEL");
            }
        }
    }

    private static void OnSetSkip(On.InputHandler.orig_SetSkipMode orig, global::InputHandler self, SkipPromptMode newmode)
    {
        orig.Invoke(self, SkipPromptMode.SKIP_INSTANT);
    }

    private static void AnimatorBegin(On.AnimatorSequence.orig_Begin orig, global::AnimatorSequence self)
    {
        orig.Invoke(self);
        try { ((SkippableSequence)self).Skip(); } catch { }
    }

    private static void FadeBegin(On.FadeSequence.orig_Begin orig, global::FadeSequence self)
    {
        orig.Invoke(self);
        try { ((SkippableSequence)self).Skip(); } catch { }
    }

    private static void CinematicBegin(On.CinematicSequence.orig_Begin orig, global::CinematicSequence self)
    {
        orig.Invoke(self);
        try { ((SkippableSequence)self).Skip(); } catch { }
    }

    private static IEnumerator BeginSceneTransition(On.GameManager.orig_BeginSceneTransitionRoutine orig, global::GameManager self, global::GameManager.SceneLoadInfo info)
    {
        if (info != null)
        {
            info.EntryDelay = 0f;
        }
        yield return orig.Invoke(self, info);
    }
}
