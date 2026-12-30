using System;
using System.Collections;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using JetBrains.Annotations;
using On;
using UnityEngine;
using UnityEngine.SceneManagement;
using Vasi;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class FixRng : FauxMod
{
    public override void Initialize()
    {
        Unload();
        On.PlayMakerFSM.OnEnable += ModifyFsm;
        SceneManager.activeSceneChanged += SceneChanged;
    }

    public override void Unload()
    {
        On.PlayMakerFSM.OnEnable -= ModifyFsm;
        SceneManager.activeSceneChanged -= SceneChanged;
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
                case "Blocker Control":
                    if (objName == "Blocker")
                    {
                        FsmUtil.ChangeTransition(FsmUtil.GetState(self, "Idle"), "ATTACK", "Can Roller?");
                    }
                    break;
                case "Bouncer Control":
                    if (objName.StartsWith("Fly"))
                    {
                        Scene scene = ((Component)self).gameObject.scene;
                        if (scene.name == "Crossroads_07" && global::HeroController.instance != null)
                        {
                            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(FixGruzDrop(self));
                        }
                    }
                    break;
                case "Shade Control":
                    if (objName.StartsWith("Hollow Shade"))
                    {
                        FsmUtil.RemoveAction(FsmUtil.GetState(self, "Init"), 6);
                        FsmInt sp = self.FsmVariables?.FindFsmInt("SP");
                        if (sp != null) sp.Value = 0;
                    }
                    break;
                case "Control":
                    if (objName.StartsWith("Angry Buzzer"))
                    {
                        AlertRange ar = ((Component)self).gameObject.GetComponentInChildren<AlertRange>();
                        if (ar != null)
                        {
                            ((Component)ar).transform.localScale = new Vector3(10f, 10f, 1.3f);
                        }
                    }
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Modding.Logger.LogWarn($"[SpeedrunMod:FixRng] ModifyFsm error: {ex.Message}");
        }

        orig.Invoke(self);
    }

    private static IEnumerator FixGruzDrop(global::PlayMakerFSM fsm)
    {
        yield return null;
        if (fsm == null || fsm.FsmVariables == null) yield break;
        FsmFloat fsmFloat = fsm.FsmVariables.GetFsmFloat("Angle");
        if (fsmFloat != null)
        {
            fsmFloat.Value = ((UnityEngine.Object)fsm).name switch
            {
                "Fly" => 167,
                "Fly 1" => 117,
                "Fly 2" => 56,
                "Fly 3" => 256,
                "Fly 4" => 130,
                "Fly 5" => 158,
                "Fly 6" => 98,
                "Fly 7" => 334,
                "Fly 10" => 0,
                _ => 0,
            };
        }
    }

    private static void SceneChanged(Scene from, Scene to)
    {
        if (global::HeroController.instance == null)
            return;

        switch (to.name)
        {
        case "Abyss_02":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(Abyss_02());
            break;
        case "Tutorial_01":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(Tutorial_01());
            break;
        case "Fungus2_11":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(Fungus2_11());
            break;
        }
    }

    private static IEnumerator Abyss_02()
    {
        yield return null;
        string[] names = new string[3] { "Ruins Flying Sentry", "Ruins Flying Sentry Javelin", "Ruins Flying Sentry (1)" };
        foreach (string name in names)
        {
            GameObject go = GameObject.Find(name);
            if (go != null)
            {
                RemoveIdleBuzzSpeed(FsmUtil.GetAction<IdleBuzz>(FsmUtil.GetState(FSMUtility.LocateMyFSM(go, "Flying Sentry " + (name.EndsWith("Javelin") ? "Javelin" : "Nail")), "Idle Buzz")));
            }
        }
    }

    private static IEnumerator Tutorial_01()
    {
        yield return null;
        GameObject buzzer = GameObject.Find("Buzzer");
        if (buzzer != null)
        {
            RemoveIdleBuzzSpeed(FsmUtil.GetAction<IdleBuzz>(FsmUtil.GetState(FSMUtility.LocateMyFSM(buzzer, "chaser"), "Idle")));
            buzzer.transform.position = new Vector3(88f, 32.4f);
        }
        GameObject buzzer1 = GameObject.Find("Buzzer 1");
        if (buzzer1 != null)
        {
            RemoveIdleBuzzSpeed(FsmUtil.GetAction<IdleBuzz>(FsmUtil.GetState(FSMUtility.LocateMyFSM(buzzer1, "chaser"), "Idle")));
        }
    }

    private static IEnumerator Fungus2_11()
    {
        yield return null;
        GameObject flyer = GameObject.Find("Fungus Flyer");
        if (flyer != null)
        {
            flyer.transform.position = new Vector3(12.6f, 41f);
        }
    }

    private static void RemoveIdleBuzzSpeed(IdleBuzz idleBuzz)
    {
        if (idleBuzz != null)
        {
            idleBuzz.speedMax = 0f;
            idleBuzz.accelerationMax = 0f;
        }
    }
}
