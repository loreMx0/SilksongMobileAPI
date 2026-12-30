using System;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using JetBrains.Annotations;
using On;
using UnityEngine;
using Vasi;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class FixFireballs : FauxMod
{
    public override void Initialize()
    {
        Unload();
        On.PlayMakerFSM.OnEnable += CheckFireball;
    }

    public override void Unload()
    {
        On.PlayMakerFSM.OnEnable -= CheckFireball;
    }

    private static void CheckFireball(On.PlayMakerFSM.orig_OnEnable orig, global::PlayMakerFSM self)
    {
        try
        {
            if (self != null &&
                self.FsmName == "Fireball Control" &&
                FsmUtil.GetState(self, "Wall Impact") != null &&
                FsmUtil.GetState(self, "Idle (No Collision)") == null)
            {
                var pauseAct = FsmUtil.GetAction<ActivateGameObject>(self, "Pause", 3);
                GameObject value = pauseAct?.gameObject?.GameObject?.Value;
                if (value != null)
                {
                    FsmUtil.RemoveAction(FsmUtil.GetState(self, "Pause"), 3);
                    FsmState val = FsmUtil.CopyState(self, "R", "Idle (No Collision)");
                    FsmUtil.RemoveAction(val, 0);
                    FsmUtil.ChangeTransition(FsmUtil.GetState(self, "L"), "FINISHED", "Idle (No Collision)");
                    FsmUtil.ChangeTransition(FsmUtil.GetState(self, "R"), "FINISHED", "Idle (No Collision)");
                    FsmUtil.AddTransition(val, "FINISHED", "Idle");
                    FsmUtil.AddAction(val, new SetVelocity2d
                    {
                        gameObject = new FsmOwnerDefault(),
                        vector = Vector2.zero,
                        x = self.FsmVariables.FindFsmFloat("Velocity"),
                        y = 0f,
                        everyFrame = false
                    });
                    FsmUtil.AddAction(val, new Wait
                    {
                        time = 0.05f,
                        finishEvent = FsmEvent.FindEvent("FINISHED"),
                        realTime = false
                    });
                    FsmState state = FsmUtil.GetState(self, "Idle");
                    FsmUtil.InsertAction(state, 0, new ActivateGameObject
                    {
                        gameObject = new FsmOwnerDefault
                        {
                            GameObject = value,
                            OwnerOption = OwnerDefaultOption.SpecifyGameObject
                        },
                        activate = true,
                        recursive = false,
                        resetOnExit = false,
                        everyFrame = false
                    });
                    var idleWait = FsmUtil.GetAction<Wait>(state, 8);
                    if (idleWait?.time != null)
                    {
                        idleWait.time.Value -= 0.05f;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Modding.Logger.LogWarn($"[SpeedrunMod:FixFireballs] CheckFireball error: {ex.Message}");
        }

        orig.Invoke(self);
    }
}
