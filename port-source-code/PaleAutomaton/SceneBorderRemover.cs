using System;
using System.Reflection;
using HarmonyLib;
using PaleAutomaton;
using UnityEngine;

namespace Architect.Behaviour.Utility;

[HarmonyPatch]
public class SceneBorderRemover : MonoBehaviour
{
    private static int _count;
    private static bool _initialized;
    private static SavedBounds _lastSavedBounds;

    private readonly struct SavedBounds
    {
        public readonly bool Valid;
        public readonly float XLockMin;
        public readonly float XLockMax;
        public readonly float YLockMin;
        public readonly float YLockMax;
        public readonly float SceneWidth;
        public readonly float SceneHeight;

        public SavedBounds(CameraController cam, CameraTarget target)
        {
            Valid = true;
            XLockMin = target.xLockMin;
            XLockMax = target.xLockMax;
            YLockMin = target.yLockMin;
            YLockMax = target.yLockMax;
            SceneWidth = cam.sceneWidth;
            SceneHeight = cam.sceneHeight;
        }
    }

    public static void Init()
    {
        if (_initialized) return;
        _initialized = true;

        try
        {
            var harmony = Patches.CreateHarmony("io.github.astrum-nova.paleautomaton.sceneborderremover");

            var updateMethod = AccessTools.Method(typeof(CameraTarget), nameof(CameraTarget.Update), Type.EmptyTypes);
            var updatePrefix = AccessTools.Method(typeof(SceneBorderRemover), nameof(CameraTarget_Update_Prefix));
            var updatePostfix = AccessTools.Method(typeof(SceneBorderRemover), nameof(CameraTarget_Update_Postfix));
            if (updateMethod != null && updatePrefix != null && updatePostfix != null)
            {
                Patches.AddPatch(harmony, updateMethod, prefix: updatePrefix, postfix: updatePostfix);
            }
        }
        catch { }
    }

    [HarmonyPatch(typeof(CameraTarget), nameof(CameraTarget.Update))]
    [HarmonyPrefix]
    private static void CameraTarget_Update_Prefix(CameraTarget __instance)
    {
        _lastSavedBounds = default;
        if (__instance == null || __instance.cameraCtrl == null) return;
        if (_count <= 0 && !PaleAutomatonPlugin.bossScene) return;

        var cam = __instance.cameraCtrl;
        _lastSavedBounds = new SavedBounds(cam, __instance);

        if (__instance.xLockMin >= 0f && __instance.xLockMin < 15f)
            __instance.xLockMin = -9999f;
        if (__instance.yLockMin >= 0f && __instance.yLockMin < 15f)
            __instance.yLockMin = -9999f;
        if (__instance.xLockMax < 9999f)
            __instance.xLockMax = 9999f;
        if (__instance.yLockMax < 9999f)
            __instance.yLockMax = 9999f;

        if (cam.sceneWidth < 9999f)
            cam.sceneWidth = 9999f;
        if (cam.sceneHeight < 9999f)
            cam.sceneHeight = 9999f;
    }

    [HarmonyPatch(typeof(CameraTarget), nameof(CameraTarget.Update))]
    [HarmonyPostfix]
    private static void CameraTarget_Update_Postfix(CameraTarget __instance)
    {
        if (!_lastSavedBounds.Valid || __instance == null || __instance.cameraCtrl == null) return;

        var cam = __instance.cameraCtrl;
        __instance.xLockMin = _lastSavedBounds.XLockMin;
        __instance.xLockMax = _lastSavedBounds.XLockMax;
        __instance.yLockMin = _lastSavedBounds.YLockMin;
        __instance.yLockMax = _lastSavedBounds.YLockMax;
        cam.sceneWidth = _lastSavedBounds.SceneWidth;
        cam.sceneHeight = _lastSavedBounds.SceneHeight;
        _lastSavedBounds = default;
    }

    private void OnEnable() => _count++;

    private void OnDisable() => _count--;
}
