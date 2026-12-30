using JetBrains.Annotations;
using Modding;
using Modding.Delegates;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class InfinitePoP : FauxMod
{
    public override void Initialize()
    {
        Unload();
        ModHooks.GetPlayerBoolHook += GetBool;
        ModHooks.SetPlayerBoolHook += SetBool;
        SceneManager.activeSceneChanged += OnSceneChanged;
    }

    private static void OnSceneChanged(Scene arg0, Scene arg1)
    {
        if (arg1.name == "White_Palace_06")
        {
            GameObject val = GameObject.Find("Path of Pain Blocker");
            if (val != null)
            {
                UnityEngine.Object.Destroy(val);
            }
        }
    }

    private static bool SetBool(string originalset, bool value)
    {
        if (originalset != "newDataBindingSeal" || !value)
        {
            return value;
        }
        SceneData sceneData = global::GameManager.instance.sceneData;
        sceneData.SaveMyState(new PersistentBoolData
        {
            sceneName = "White_Palace_17",
            id = "WP Lever",
            activated = false
        });
        sceneData.SaveMyState(new PersistentBoolData
        {
            sceneName = "White_Palace_17",
            id = "Collapser Small",
            activated = false
        });
        sceneData.SaveMyState(new PersistentBoolData
        {
            sceneName = "White_Palace_06",
            id = "Breakable Wall Ruin Lift",
            activated = false
        });
        return value;
    }

    private static bool GetBool(string originalset, bool orig)
    {
        return originalset == "newDataBindingSeal" || orig;
    }

    public override void Unload()
    {
        ModHooks.GetPlayerBoolHook -= GetBool;
        ModHooks.SetPlayerBoolHook -= SetBool;
        SceneManager.activeSceneChanged -= OnSceneChanged;
    }
}
