using System;
using System.Reflection;
using JetBrains.Annotations;
using On;
using Vasi;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class FixDashmaster : FauxMod
{
    private static PropertyInfo _isPressedProp;
    private static PropertyInfo _enabledProp;

    public override void Initialize()
    {
        Unload();
        On.HeroController.HeroDash += KillDiagonals;
    }

    private static bool GetActionPressed(object actionObj)
    {
        if (actionObj == null) return false;
        if (_isPressedProp == null)
            _isPressedProp = actionObj.GetType().GetProperty("IsPressed", BindingFlags.Instance | BindingFlags.Public);
        return _isPressedProp != null && _isPressedProp.GetValue(actionObj, null) is bool b && b;
    }

    private static bool GetActionEnabled(object actionObj)
    {
        if (actionObj == null) return true;
        if (_enabledProp == null)
            _enabledProp = actionObj.GetType().GetProperty("Enabled", BindingFlags.Instance | BindingFlags.Public);
        return _enabledProp == null || !(_enabledProp.GetValue(actionObj, null) is bool b) || b;
    }

    private static void SetActionEnabled(object actionObj, bool val)
    {
        if (actionObj == null) return;
        if (_enabledProp == null)
            _enabledProp = actionObj.GetType().GetProperty("Enabled", BindingFlags.Instance | BindingFlags.Public);
        _enabledProp?.SetValue(actionObj, val, null);
    }

    private static void KillDiagonals(On.HeroController.orig_HeroDash orig, global::HeroController self)
    {
        try
        {
            global::InputHandler ih = Mirror.GetField<global::HeroController, global::InputHandler>(global::HeroController.instance, "inputHandler");
            object actions = ih?.inputActions;
            if (actions != null)
            {
                Type actType = actions.GetType();
                object leftObj = actType.GetField("left", BindingFlags.Instance | BindingFlags.Public)?.GetValue(actions);
                object rightObj = actType.GetField("right", BindingFlags.Instance | BindingFlags.Public)?.GetValue(actions);
                object downObj = actType.GetField("down", BindingFlags.Instance | BindingFlags.Public)?.GetValue(actions);

                if (downObj != null && (GetActionPressed(leftObj) || GetActionPressed(rightObj)))
                {
                    bool enabled = GetActionEnabled(downObj);
                    SetActionEnabled(downObj, false);
                    try
                    {
                        orig.Invoke(self);
                    }
                    finally
                    {
                        SetActionEnabled(downObj, enabled);
                    }
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            Modding.Logger.LogWarn($"[SpeedrunMod:FixDashmaster] {ex.Message}");
        }
        orig.Invoke(self);
    }

    public override void Unload()
    {
        On.HeroController.HeroDash -= KillDiagonals;
    }
}
