using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using JetBrains.Annotations;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using MonoMod.Utils;
using On;
using On.UnityEngine.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class FastMenus : FauxMod
{
    private readonly (Type, string, ILContext.Manipulator)[] ILHooks = new(Type, string, ILContext.Manipulator)[8]
    {
        (typeof(global::UIManager), "HideSaveProfileMenu", DecreaseWait),
        (typeof(global::UIManager), "HideCurrentMenu", DecreaseWait),
        (typeof(global::UIManager), "HideMenu", DecreaseWait),
        (typeof(global::UIManager), "ShowMenu", DecreaseWait),
        (typeof(global::UIManager), "GoToProfileMenu", DecreaseWait),
        (typeof(global::GameManager), "PauseGameToggle", PauseGameToggle),
        (typeof(global::GameManager), "RunContinueGame", RunContinueGame),
        (typeof(global::UnityEngine.UI.SaveSlotButton), "AnimateToSlotState", DecreaseWait)
    };

    private readonly List<ILHook> _hooked = new List<ILHook>();

    public override void Initialize()
    {
        Unload();
        (Type, string, ILContext.Manipulator)[] iLHooks = ILHooks;
        for (int i = 0; i < iLHooks.Length; i++)
        {
            try
            {
                var (type, name, val) = iLHooks[i];
                MethodInfo mi = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                MethodBase target = mi != null ? mi.GetStateMachineTarget() : null;
                if (target != null)
                {
                    _hooked.Add(new ILHook(target, val));
                }
            }
            catch (Exception ex)
            {
                Modding.Logger.LogWarn($"[SpeedrunMod:FastMenus] ILHook skipped: {ex.Message}");
            }
        }
        On.UIManager.FadeInCanvasGroupAlpha += FadeInCanvasGroupAlpha;
        On.UIManager.FadeOutCanvasGroup += FadeOutCanvasGroup;
        On.UIManager.FadeInCanvasGroup += FadeInCanvasGroup;
        On.UIManager.FadeInSprite += FadeInSprite;
        On.UIManager.FadeOutSprite += FadeOutSprite;
        On.UnityEngine.UI.SaveSlotButton.FadeInCanvasGroupAfterDelay += FadeInAfterDelay;
    }

    public override void Unload()
    {
        foreach (ILHook item in _hooked)
        {
            try { item?.Dispose(); } catch { }
        }
        _hooked.Clear();
        On.UIManager.FadeInCanvasGroupAlpha -= FadeInCanvasGroupAlpha;
        On.UIManager.FadeOutCanvasGroup -= FadeOutCanvasGroup;
        On.UIManager.FadeInCanvasGroup -= FadeInCanvasGroup;
        On.UIManager.FadeInSprite -= FadeInSprite;
        On.UIManager.FadeOutSprite -= FadeOutSprite;
        On.UnityEngine.UI.SaveSlotButton.FadeInCanvasGroupAfterDelay -= FadeInAfterDelay;
    }

    private static void RunContinueGame(ILContext il)
    {
        ILCursor val = new ILCursor(il).Goto(0, MoveType.Before, false);
        while (val.TryGotoNext(x => x.MatchLdcR4(2.6f)))
        {
            val.Next.Operand = 0.05f;
        }
    }

    private static void PauseGameToggle(ILContext il)
    {
        ILCursor val = new ILCursor(il).Goto(0, MoveType.Before, false);
        float num = default;
        while (val.TryGotoNext(x => x.MatchLdcR4(out num)))
        {
            if (!(Mathf.Abs((float)val.Next.Operand - 1f) < Mathf.Epsilon))
            {
                val.Next.Operand = 0f;
            }
        }
    }

    private static void DecreaseWait(ILContext il)
    {
        ILCursor val = new ILCursor(il).Goto(0, MoveType.Before, false);
        float num = default;
        while (val.TryGotoNext(x => x.MatchLdcR4(out num)))
        {
            val.Next.Operand = 0f;
        }
    }

    private static IEnumerator FadeOutSprite(On.UIManager.orig_FadeOutSprite orig, global::UIManager self, SpriteRenderer sprite)
    {
        if (sprite != null)
            sprite.color = new Color(sprite.color.r, sprite.color.g, sprite.color.b, 0f);
        yield break;
    }

    private static IEnumerator FadeInSprite(On.UIManager.orig_FadeInSprite orig, global::UIManager self, SpriteRenderer sprite)
    {
        if (sprite != null)
            sprite.color = new Color(sprite.color.r, sprite.color.g, sprite.color.b, 1f);
        yield break;
    }

    private static IEnumerator FadeInAfterDelay(On.UnityEngine.UI.SaveSlotButton.orig_FadeInCanvasGroupAfterDelay orig, global::UnityEngine.UI.SaveSlotButton self, float delay, CanvasGroup cg)
    {
        if (cg != null)
        {
            ((Component)cg).gameObject.SetActive(true);
            cg.alpha = 1f;
            cg.interactable = true;
        }
        yield break;
    }

    private static IEnumerator FadeOutCanvasGroup(On.UIManager.orig_FadeOutCanvasGroup orig, global::UIManager self, CanvasGroup cg)
    {
        if (cg != null)
        {
            cg.interactable = false;
            cg.alpha = 0f;
            ((Component)cg).gameObject.SetActive(false);
        }
        yield break;
    }

    private static IEnumerator FadeInCanvasGroup(On.UIManager.orig_FadeInCanvasGroup orig, global::UIManager self, CanvasGroup cg)
    {
        if (cg != null)
        {
            cg.interactable = true;
            cg.alpha = 1f;
            ((Component)cg).gameObject.SetActive(true);
        }
        yield break;
    }

    private static IEnumerator FadeInCanvasGroupAlpha(On.UIManager.orig_FadeInCanvasGroupAlpha orig, global::UIManager self, CanvasGroup cg, float end)
    {
        if (cg != null)
        {
            ((Component)cg).gameObject.SetActive(true);
            cg.alpha = end;
            cg.interactable = true;
        }
        yield break;
    }
}
