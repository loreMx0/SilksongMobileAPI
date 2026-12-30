using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using HutongGames.PlayMaker;
using Silksong.AssetHelper.ManagedAssets;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

namespace PhantinelBoss;

[BepInPlugin(Id, Name, Version)]
public partial class PhantinelBossPlugin : BaseUnityPlugin
{
    public const string Id = "io.github.ccarchive878.phantinelboss";
    public const string Name = "Forsaken Sentinels";
    public const string Version = "0.1.0";

    internal static PhantinelBossPlugin Instance = null!;
    internal static ManualLogSource Log = null!;
    private static Harmony _harmony = null!;
    private static bool _patchesInstalled;

    internal static ConfigEntry<bool>? CfgRequireWokeSentinel;
    internal static ConfigEntry<bool>? CfgAllowReplayAfterDefeat;

    internal static ManagedAsset<GameObject>? SentinelSceneRootAsset;
    internal static ManagedAsset<GameObject>? SentinelAsset;
    internal static ManagedAsset<GameObject>? SilkflyAsset;
    internal static ManagedAsset<GameObject>? PerchflyAsset;

    private static GameObject? _templateContainer;
    private static readonly Dictionary<string, GameObject> _extractedTemplates = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, object> _pinnedSceneHandles = new(StringComparer.OrdinalIgnoreCase);
    private static bool _isExtractingHang17b;

    private sealed class PersistentRunner : MonoBehaviour { }
    private static GameObject? _runnerGo;
    private static PersistentRunner? _runner;

    private static void EnsureRunner()
    {
        if (_runnerGo != null && _runner != null) return;
        _runnerGo = new GameObject("ForsakenSentinels_PersistentRunner");
        UnityEngine.Object.DontDestroyOnLoad(_runnerGo);
        _runner = _runnerGo.AddComponent<PersistentRunner>();
    }

    public new Coroutine StartCoroutine(IEnumerator routine)
    {
        EnsureRunner();
        return ((MonoBehaviour)_runner!).StartCoroutine(routine);
    }

    private static GameObject EnsureTemplateContainer()
    {
        if (_templateContainer == null)
        {
            _templateContainer = new GameObject("ForsakenSentinels_Templates");
            UnityEngine.Object.DontDestroyOnLoad(_templateContainer);
            _templateContainer.SetActive(false);
        }
        return _templateContainer;
    }

    private void Awake()
    {
        Instance = this;
        Log = base.Logger;
        Log.LogInfo($"Plugin {Name} ({Id}) v{Version} has loaded on Android HybridCLR!");

        try
        {
            CfgRequireWokeSentinel = Config.Bind(
                "Encounter",
                "RequireWokeSentinel",
                false,
                "If true, only activates the Forsaken Sentinels duo fight when Second Sentinel has been woken (wokeSongChevalier). Default false so the duo fight always activates in Organ_01 and Pantheon of Pharloom.");

            CfgAllowReplayAfterDefeat = Config.Bind(
                "Encounter",
                "AllowReplayAfterDefeat",
                true,
                "If true, allows the Forsaken Sentinels duo fight even if Phantom was already defeated on this save (including Pantheon of Pharloom).");
        }
        catch { }

        EnsureManagedAssetsRegistered();
        EnsureRunner();
        InstallHarmonyPatches();
        SceneManager.activeSceneChanged += OnSceneChange;
        StartCoroutine(PreloadHang17bAssetsOnMenuRoutine());
    }

    internal static void EnsureManagedAssetsRegistered()
    {
        try
        {
            SentinelSceneRootAsset ??= ManagedAsset<GameObject>.FromSceneAsset(
                sceneName: "hang_17b",
                objPath: "Boss Scene - To Additive Load");
            SentinelAsset ??= ManagedAsset<GameObject>.FromSceneAsset(
                sceneName: "hang_17b",
                objPath: "Boss Scene - To Additive Load/Song Knight");
            SilkflyAsset ??= ManagedAsset<GameObject>.FromSceneAsset(
                sceneName: "hang_17b",
                objPath: "Boss Scene - To Additive Load/Silkfly Ambient");
            PerchflyAsset ??= ManagedAsset<GameObject>.FromSceneAsset(
                sceneName: "hang_17b",
                objPath: "Boss Scene - To Additive Load/Silkfly Ambient Perched");
        }
        catch (Exception ex)
        {
            Log?.LogError($"[ForsakenSentinels] EnsureManagedAssetsRegistered error: {ex}");
        }
    }

    private static IEnumerator PreloadHang17bAssetsOnMenuRoutine()
    {
        while (true)
        {
            Scene active = SceneManager.GetActiveScene();
            string scName = active.name ?? string.Empty;
            if (active.IsValid() && active.isLoaded && !string.IsNullOrEmpty(scName) &&
                !string.Equals(scName, "Pre_Menu_Intro", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(scName, "Pre_Menu_Loader", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(scName, "Initial_Scene", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }
            yield return null;
        }

        yield return new WaitForSecondsRealtime(0.5f);
        try
        {
            EnsureManagedAssetsRegistered();
            SentinelSceneRootAsset?.Load();
            SentinelAsset?.Load();
            SilkflyAsset?.Load();
            PerchflyAsset?.Load();
            Log?.LogInfo("[ForsakenSentinels] Preloading hang_17b assets (Song Knight & Silkflies) via AssetHelper...");
        }
        catch (Exception ex)
        {
            Log?.LogWarning($"[ForsakenSentinels] Preload warning: {ex.Message}");
        }
    }

    internal static IEnumerator EnsureHang17bTemplatesExtracted()
    {
        if (_extractedTemplates.ContainsKey("Song Knight") &&
            _extractedTemplates.ContainsKey("Silkfly Ambient") &&
            _extractedTemplates.ContainsKey("Silkfly Ambient Perched") &&
            _extractedTemplates["Song Knight"] != null &&
            _extractedTemplates["Silkfly Ambient"] != null &&
            _extractedTemplates["Silkfly Ambient Perched"] != null)
        {
            yield break;
        }

        int waitGuard = 0;
        while (_isExtractingHang17b && waitGuard++ < 600)
        {
            yield return null;
        }
        if (_extractedTemplates.TryGetValue("Song Knight", out var existingSk) && existingSk != null)
        {
            yield break;
        }

        _isExtractingHang17b = true;
        try
        {
            EnsureManagedAssetsRegistered();
            var container = EnsureTemplateContainer();

            try
            {
                SentinelAsset?.Load();
                SilkflyAsset?.Load();
                PerchflyAsset?.Load();
            }
            catch { }

            int attempts = 0;
            while (attempts++ < 60)
            {
                bool allDone = (SentinelAsset != null && SentinelAsset.IsLoaded) &&
                               (SilkflyAsset != null && SilkflyAsset.IsLoaded) &&
                               (PerchflyAsset != null && PerchflyAsset.IsLoaded);
                if (allDone) break;
                yield return new WaitForSecondsRealtime(0.05f);
            }

            if (SentinelAsset != null && SentinelAsset.IsLoaded)
            {
                try
                {
                    var go = SentinelAsset.InstantiateAsset();
                    if (go != null)
                    {
                        StripDeactivateComponents(go);
                        go.transform.SetParent(container.transform, false);
                        go.name = "Song Knight";
                        _extractedTemplates["Song Knight"] = go;
                    }
                }
                catch { }
            }
            if (SilkflyAsset != null && SilkflyAsset.IsLoaded)
            {
                try
                {
                    var go = SilkflyAsset.InstantiateAsset();
                    if (go != null)
                    {
                        StripDeactivateComponents(go);
                        go.transform.SetParent(container.transform, false);
                        go.name = "Silkfly Ambient";
                        _extractedTemplates["Silkfly Ambient"] = go;
                    }
                }
                catch { }
            }
            if (PerchflyAsset != null && PerchflyAsset.IsLoaded)
            {
                try
                {
                    var go = PerchflyAsset.InstantiateAsset();
                    if (go != null)
                    {
                        StripDeactivateComponents(go);
                        go.transform.SetParent(container.transform, false);
                        go.name = "Silkfly Ambient Perched";
                        _extractedTemplates["Silkfly Ambient Perched"] = go;
                    }
                }
                catch { }
            }

            if (!_extractedTemplates.ContainsKey("Song Knight") || _extractedTemplates["Song Knight"] == null ||
                !_extractedTemplates.ContainsKey("Silkfly Ambient") || _extractedTemplates["Silkfly Ambient"] == null ||
                !_extractedTemplates.ContainsKey("Silkfly Ambient Perched") || _extractedTemplates["Silkfly Ambient Perched"] == null)
            {
                Log?.LogInfo("[ForsakenSentinels] Extracting hang_17b templates via direct additive scene load (PaleAutomaton method)...");
                string[] candidateKeys = new[]
                {
                    "Scenes/Hang_17b",
                    "Scenes/hang_17b",
                    "Hang_17b",
                    "hang_17b",
                    "Assets/Scenes/Scenes_Scenes/hang_17b.unity"
                };

                foreach (string key in candidateKeys)
                {
                    AsyncOperationHandle<SceneInstance> scHandle = default;
                    bool started = false;
                    try
                    {
                        scHandle = Addressables.LoadSceneAsync((object)key, LoadSceneMode.Additive, false);
                        started = true;
                    }
                    catch { }
                    if (!started) continue;

                    int wait = 0;
                    while (!scHandle.IsDone && wait++ < 600) yield return null;
                    if (!scHandle.IsDone || scHandle.Status != AsyncOperationStatus.Succeeded) continue;

                    Scene scene = scHandle.Result.Scene;
                    if (!scene.IsValid()) continue;

                    GameObject[] roots = GetRootsSafe(scene);
                    if (roots.Length == 0)
                    {
                        AsyncOperation? actOp = null;
                        try { actOp = scHandle.Result.ActivateAsync(); } catch { }
                        if (actOp != null)
                        {
                            int actWait = 0;
                            while (!actOp.isDone && actWait++ < 600) yield return null;
                        }
                        scene = scHandle.Result.Scene;
                        roots = GetRootsSafe(scene);
                    }

                    if (roots.Length > 0)
                    {
                        _pinnedSceneHandles["hang_17b"] = scHandle;
                        ExtractTemplateFromRoots(roots, container.transform, "Boss Scene - To Additive Load/Song Knight", "Song Knight");
                        ExtractTemplateFromRoots(roots, container.transform, "Boss Scene - To Additive Load/Silkfly Ambient", "Silkfly Ambient");
                        ExtractTemplateFromRoots(roots, container.transform, "Boss Scene - To Additive Load/Silkfly Ambient Perched", "Silkfly Ambient Perched");

                        foreach (var r in roots)
                        {
                            if (r == null) continue;
                            try
                            {
                                r.SetActive(false);
                                UnityEngine.Object.Destroy(r);
                            }
                            catch { }
                        }
                        yield return null;
                        AsyncOperation? emptyUnload = null;
                        try { emptyUnload = SceneManager.UnloadSceneAsync(scene); } catch { }
                        if (emptyUnload != null)
                        {
                            int uWait = 0;
                            while (!emptyUnload.isDone && uWait++ < 300) yield return null;
                        }
                        break;
                    }
                }
            }
        }
        finally
        {
            _isExtractingHang17b = false;
        }
    }

    private static void ExtractTemplateFromRoots(GameObject[] roots, Transform container, string objPath, string keyName)
    {
        if (_extractedTemplates.TryGetValue(keyName, out var existing) && existing != null) return;
        GameObject? target = FindInRoots(roots, objPath);
        if (target != null)
        {
            bool origActive = target.activeSelf;
            GameObject clone = UnityEngine.Object.Instantiate(target, container, false);
            clone.name = keyName;
            StripDeactivateComponents(clone);
            clone.SetActive(origActive);
            _extractedTemplates[keyName] = clone;
            Log?.LogInfo($"[ForsakenSentinels] Extracted template '{keyName}' from hang_17b!");
        }
    }

    internal static GameObject? InstantiateExtractedTemplate(string keyName, Scene targetScene)
    {
        if (!_extractedTemplates.TryGetValue(keyName, out var template) || template == null)
            return null;

        GameObject inst = UnityEngine.Object.Instantiate(template);
        inst.name = keyName;
        inst.transform.SetParent(null, true);
        StripDeactivateComponents(inst);
        if (targetScene.IsValid() && targetScene.isLoaded && inst.scene != targetScene)
        {
            try { SceneManager.MoveGameObjectToScene(inst, targetScene); } catch { }
        }
        return inst;
    }

    internal static void StripDeactivateComponents(GameObject root)
    {
        if (root == null) return;
        try
        {
            foreach (var comp in root.GetComponentsInChildren<Component>(true))
            {
                if (comp == null) continue;
                string tName = comp.GetType().Name;
                if (tName == "DeactivateIfPlayerdataTrue" || tName == "DeactivateIfPlayerdataFalse")
                {
                    UnityEngine.Object.DestroyImmediate(comp);
                }
                else if (comp is PersistentBoolItem pbi)
                {
                    pbi.enabled = false;
                }
            }
        }
        catch { }
    }

    private static GameObject[] GetRootsSafe(Scene scene)
    {
        try { return scene.IsValid() ? scene.GetRootGameObjects() : Array.Empty<GameObject>(); }
        catch { return Array.Empty<GameObject>(); }
    }

    private static GameObject? FindInRoots(GameObject[] roots, string objPath)
    {
        string[] parts = objPath.Trim('/').Split('/');
        foreach (var root in roots)
        {
            if (root == null) continue;
            if (string.Equals(root.name, parts[0], StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length == 1) return root;
                Transform? cur = root.transform;
                for (int i = 1; i < parts.Length && cur != null; i++)
                {
                    cur = cur.Find(parts[i]);
                }
                if (cur != null) return cur.gameObject;
            }
        }
        string leaf = parts[parts.Length - 1];
        foreach (var root in roots)
        {
            if (root == null) continue;
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                if (tr != null && string.Equals(tr.name, leaf, StringComparison.OrdinalIgnoreCase))
                    return tr.gameObject;
            }
        }
        return null;
    }

    private static void InstallHarmonyPatches()
    {
        if (_patchesInstalled) return;
        _patchesInstalled = true;
        try
        {
            _harmony = new Harmony();

            MethodInfo? loadActions = AccessTools.Method(typeof(FsmState), nameof(FsmState.LoadActions), Type.EmptyTypes)
                                      ?? AccessTools.Method(typeof(FsmState), "LoadActions");
            MethodInfo? loadPrefix = AccessTools.Method(typeof(PhantomAndSentiPatches), nameof(PhantomAndSentiPatches.FsmState_LoadActions_Prefix));
            if (loadActions != null && loadPrefix != null)
            {
                _harmony.Patch(loadActions, prefix: loadPrefix, postfix: null);
                Log.LogInfo("[ForsakenSentinels] Patched FsmState.LoadActions (HybridCLR lock)");
            }

            MethodInfo? fsmStart = AccessTools.Method(typeof(PlayMakerFSM), "Start", Type.EmptyTypes);
            MethodInfo? modifyPrefix = AccessTools.Method(typeof(PhantomAndSentiPatches), nameof(PhantomAndSentiPatches.ModifyPhantom));
            if (fsmStart != null && modifyPrefix != null)
            {
                _harmony.Patch(fsmStart, prefix: modifyPrefix, postfix: null);
                Log.LogInfo("[ForsakenSentinels] Patched PlayMakerFSM.Start");
            }

            MethodInfo? langGet = AccessTools.Method(typeof(TeamCherry.Localization.Language), "Get", new Type[] { typeof(string), typeof(string) });
            MethodInfo? titlePostfix = AccessTools.Method(typeof(PhantomAndSentiPatches), nameof(PhantomAndSentiPatches.ChangePhantomTitle));
            if (langGet != null && titlePostfix != null)
            {
                _harmony.Patch(langGet, prefix: null, postfix: titlePostfix);
                Log.LogInfo("[ForsakenSentinels] Patched Language.Get(string, string)");
            }
        }
        catch (Exception ex)
        {
            Log.LogError($"[ForsakenSentinels] InstallHarmonyPatches error: {ex}");
        }
    }

    internal static bool ShouldActivateEncounterInCurrentScene()
    {
        Scene active = SceneManager.GetActiveScene();
        bool inOrgan01 = string.Equals(active.name, "Organ_01", StringComparison.OrdinalIgnoreCase);
        if (!inOrgan01)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s.IsValid() && s.isLoaded && string.Equals(s.name, "Organ_01", StringComparison.OrdinalIgnoreCase))
                {
                    inOrgan01 = true;
                    break;
                }
            }
        }
        if (!inOrgan01) return false;

        try
        {
            bool requireWoke = CfgRequireWokeSentinel != null && CfgRequireWokeSentinel.Value;
            bool allowReplay = CfgAllowReplayAfterDefeat == null || CfgAllowReplayAfterDefeat.Value;

            PlayerData? pd = PlayerData.instance;
            if (pd != null)
            {
                if (!allowReplay && pd.defeatedPhantom)
                {
                    Log?.LogMessage("Phantom has already been defeated in this save file!");
                    return false;
                }
                if (requireWoke && !pd.wokeSongChevalier)
                {
                    Log?.LogMessage("Phantom is not defeated, but the Sentinel remains asleep (RequireWokeSentinel=true).");
                    return false;
                }
            }
        }
        catch { }

        return true;
    }

    private void OnSceneChange(Scene oldScene, Scene newScene)
    {
        if (_isExtractingHang17b) return;
        if (string.Equals(newScene.name, "Organ_01", StringComparison.OrdinalIgnoreCase))
        {
            EnsureManagedAssetsRegistered();
            SentinelAsset?.Load();
            SilkflyAsset?.Load();
            PerchflyAsset?.Load();

            if (ShouldActivateEncounterInCurrentScene())
            {
                Log?.LogMessage("[ForsakenSentinels] Entered Organ_01 — Forsaken Sentinels duo encounter active!");
            }
        }
    }
}
