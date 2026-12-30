using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using JetBrains.Annotations;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using MonoMod.Utils;
using On;
using UnityEngine;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class FasterLoads : FauxMod
{
    private static readonly float[] SKIP = new float[2] { 0.4f, 0.165f };
    private ILHook _hook;

    public override void Initialize()
    {
        Unload();
        try
        {
            MethodInfo mi = typeof(global::HeroController).GetMethod("EnterScene");
            MethodBase target = mi != null ? mi.GetStateMachineTarget() : null;
            if (target != null)
            {
                _hook = new ILHook(target, EnterScene);
            }
        }
        catch (Exception ex)
        {
            Modding.Logger.LogWarn($"[SpeedrunMod:FasterLoads] ILHook skipped: {ex.Message}");
        }
        On.HeroController.EnterScene += DelayForNailCharge;
    }

    private static void EnterScene(ILContext il)
    {
        ILCursor val = new ILCursor(il).Goto(0, MoveType.Before, false);
        while (val.TryGotoNext(
            i => i.OpCode == OpCodes.Ldc_R4,
            i => i.OpCode == OpCodes.Newobj && i.MatchNewobj<WaitForSeconds>()))
        {
            if (val.Instrs[val.Index].Operand is float value && SKIP.Contains(value))
            {
                // Modify the Ldc_R4 float operand in-place to 0f instead of calling val.Remove()!
                // Calling val.Remove() deletes the Ldc_R4 Instruction without updating conditional branches
                // targeting that instruction in <EnterScene>d__MoveNext(), causing certain room gates to
                // abort EnterScene before GameManager.instance.FadeSceneIn() is called (black screen).
                val.Instrs[val.Index].Operand = 0f;
                val.Index++;
            }
        }
    }

    private static IEnumerator DelayForNailCharge(On.HeroController.orig_EnterScene orig, global::HeroController self, global::TransitionPoint enterGate, float delayBeforeEnter)
    {
        if (self != null && self.playerData != null && self.playerData.hasNailArt && (self.GetCState("nailCharging") || self.GetCState("attacking")))
        {
            delayBeforeEnter += 0.7f;
        }
        yield return orig.Invoke(self, enterGate, delayBeforeEnter);
        try
        {
            if (global::GameManager.instance != null)
            {
                global::GameManager.instance.FadeSceneIn();
            }
        }
        catch { }
    }

    public override void Unload()
    {
        try { _hook?.Dispose(); } catch { }
        _hook = null;
        On.HeroController.EnterScene -= DelayForNailCharge;
    }
}
