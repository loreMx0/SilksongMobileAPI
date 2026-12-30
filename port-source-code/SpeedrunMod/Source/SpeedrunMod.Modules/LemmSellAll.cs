using System;
using HutongGames.PlayMaker;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.SceneManagement;
using Vasi;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class LemmSellAll : FauxMod
{
    private static readonly int[] RELIC_COST = new int[4] { 200, 450, 800, 1200 };

    public override void Initialize()
    {
        Unload();
        On.PlayMakerFSM.OnEnable += OnFsmEnable;
        SceneManager.activeSceneChanged += LemmSell;
    }

    public override void Unload()
    {
        On.PlayMakerFSM.OnEnable -= OnFsmEnable;
        SceneManager.activeSceneChanged -= LemmSell;
    }

    private static void AttachSellRelicsToFsm(global::PlayMakerFSM fsm)
    {
        if (fsm == null) return;
        FsmState convoEnd = FsmUtil.GetState(fsm, "Convo End");
        if (convoEnd == null) return;
        if (convoEnd.Actions != null)
        {
            for (int i = 0; i < convoEnd.Actions.Length; i++)
            {
                if (convoEnd.Actions[i] is InvokeMethodAction)
                    return;
            }
        }
        FsmUtil.AddMethod(convoEnd, SellRelics);
    }

    private static void OnFsmEnable(On.PlayMakerFSM.orig_OnEnable orig, global::PlayMakerFSM self)
    {
        orig.Invoke(self);
        try
        {
            if (self != null && self.FsmName == "npc_control" && ((UnityEngine.Object)self).name == "Relic Dealer")
            {
                AttachSellRelicsToFsm(self);
            }
        }
        catch (Exception ex)
        {
            Modding.Logger.LogWarn($"[SpeedrunMod:LemmSellAll] OnFsmEnable: {ex.Message}");
        }
    }

    private static void LemmSell(Scene from, Scene to)
    {
        try
        {
            if (to.name == "Ruins1_05b")
            {
                GameObject dealer = GameObject.Find("Relic Dealer");
                if (dealer != null)
                {
                    AttachSellRelicsToFsm(FSMUtility.LocateMyFSM(dealer, "npc_control"));
                }
            }
        }
        catch (Exception ex)
        {
            Modding.Logger.LogWarn($"[SpeedrunMod:LemmSellAll] {ex.Message}");
        }
    }

    private static void SellRelics()
    {
        PlayerData instance = PlayerData.instance;
        if (instance == null || instance.GetBool("equippedCharm_10"))
        {
            return;
        }
        for (int i = 1; i <= 4; i++)
        {
            int count = instance.GetInt($"trinket{i}");
            if (count != 0)
            {
                int geo = count * RELIC_COST[i - 1];
                instance.SetInt($"soldTrinket{i}", instance.GetInt($"soldTrinket{i}") + count);
                global::HeroController.instance.AddGeo(geo);
                instance.SetInt($"trinket{i}", 0);
            }
        }
    }
}
