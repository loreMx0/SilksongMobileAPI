using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Silksong.AssetHelper.Android;

/// <summary>
/// Drop-in Android HybridCLR Scene-Asset Repacker for Silksong.AssetHelper (and individual boss mods).
/// Replaces the PC-only AssetHelperLib.dll + AssetsTools.NET.dll binary bundle repacker with
/// an in-memory Addressables ResourceProviderBase + IResourceLocator that extracts requested
/// GameObjects from additively loaded scenes in their pre-Awake serialized state.
///
/// HOW TO USE IN ASSETHELPER.CS:
///   1. Call `AndroidSceneAssetRepacker.InstallHarmonyLifecycleGuards(Logger);` in `AssetHelperPlugin.Awake()`.
///   2. Call `AndroidSceneAssetRepacker.RegisterInAddressables(this, Logger);` in `AssetHelperPlugin.Start()`
///      after `AddressablesData.TryLoadBundleKeys()` succeeds (or inside `SceneRepacking.Run()`).
/// </summary>
public static class AndroidSceneAssetRepacker
{
    public const string KeyPrefix = "AssetHelper-RepackedScenes/Assets/";
    public const string ProviderIdString = "Silksong.AssetHelper.AndroidSceneAssetProvider";
    public const string LocatorIdString = "AssetHelper-AndroidSceneAssetLocator";

    public static bool IsExtractingAnyScene { get; private set; }
    public static string CurrentExtractingSceneName { get; private set; } = string.Empty;

    internal static MonoBehaviour? CoroutineRunner;
    internal static ManualLogSource? Log;

    private static bool _harmonyGuardsInstalled;
    private static bool _registeredInAddressables;
    private static bool _keysIndexed;
    private static GameObject? _templateContainer;

    private static readonly Dictionary<string, GameObject> ExtractedTemplates = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, object> PinnedSceneBundleHandles = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> CachedSceneBundleKeys = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> CachedSceneAddressableKeys = new(StringComparer.OrdinalIgnoreCase);

    private static MonoBehaviour EnsureRunner()
    {
        if (CoroutineRunner != null) return CoroutineRunner;
        var go = new GameObject("AssetHelper_AndroidSceneRepackerRunner");
        Object.DontDestroyOnLoad(go);
        CoroutineRunner = go.AddComponent<RepackerCoroutineRunner>();
        return CoroutineRunner;
    }

    private sealed class RepackerCoroutineRunner : MonoBehaviour { }

    private static GameObject EnsureTemplateContainer()
    {
        if (_templateContainer == null)
        {
            _templateContainer = new GameObject("AssetHelper_AndroidSceneTemplates");
            Object.DontDestroyOnLoad(_templateContainer);
            // Inactive parent keeps cloned scene templates inert (activeInHierarchy == false)
            // while preserving each template's own activeSelf state for InstantiateAsset().
            _templateContainer.SetActive(false);
        }
        return _templateContainer;
    }

    public static Harmony CreateHarmonyCompat(string id)
    {
        var paramless = typeof(Harmony).GetConstructor(Type.EmptyTypes);
        if (paramless != null)
            return (Harmony)paramless.Invoke(null);
        var withId = typeof(Harmony).GetConstructor(new[] { typeof(string) });
        if (withId != null)
            return (Harmony)withId.Invoke(new object[] { id });
        return (Harmony)Activator.CreateInstance(typeof(Harmony))!;
    }

    public static void AddPatchCompat(Harmony harmony, MethodBase? original, MethodInfo? prefix = null, MethodInfo? postfix = null)
    {
        if (original == null) return;
        foreach (var m in typeof(Harmony).GetMethods())
        {
            if (m.Name != "Patch") continue;
            var ps = m.GetParameters();
            if (ps.Length >= 3 && ps[0].ParameterType.IsAssignableFrom(typeof(MethodBase)))
            {
                if (ps[1].ParameterType == typeof(MethodInfo))
                {
                    var args = new object?[ps.Length];
                    args[0] = original;
                    args[1] = prefix;
                    args[2] = postfix;
                    m.Invoke(harmony, args);
                    return;
                }
                if (ps[1].ParameterType.Name == "HarmonyMethod")
                {
                    var hmType = ps[1].ParameterType;
                    var hmCtor = hmType.GetConstructor(new[] { typeof(MethodInfo) });
                    if (hmCtor != null)
                    {
                        var args = new object?[ps.Length];
                        args[0] = original;
                        args[1] = prefix != null ? hmCtor.Invoke(new object[] { prefix }) : null;
                        args[2] = postfix != null ? hmCtor.Invoke(new object[] { postfix }) : null;
                        m.Invoke(harmony, args);
                        return;
                    }
                }
            }
        }
    }

    public static void InstallHarmonyLifecycleGuards(ManualLogSource? logger = null)
    {
        if (logger != null) Log = logger;
        if (_harmonyGuardsInstalled) return;
        _harmonyGuardsInstalled = true;

        try
        {
            var harmony = CreateHarmonyCompat("org.silksong-modding.assethelper.scenerepacker");
            var skipPrefix = AccessTools.Method(typeof(AndroidSceneAssetRepacker), nameof(SkipDuringSceneExtraction_Prefix));
            if (skipPrefix == null) return;

            string[] guardedTypeNames =
            [
                "PlayMakerFSM",
                "PersistentBoolItem",
                "PersistentIntItem",
                "CameraLockArea",
                "CustomSceneManager",
                "SceneAdditiveLoadConditional",
                "BossSceneController"
            ];

            foreach (var typeName in guardedTypeNames)
            {
                var t = AccessTools.TypeByName(typeName);
                if (t == null) continue;
                foreach (var methodName in new[] { "Awake", "OnEnable", "Start" })
                {
                    var m = AccessTools.DeclaredMethod(t, methodName, Type.EmptyTypes);
                    if (m != null)
                    {
                        AddPatchCompat(harmony, m, prefix: skipPrefix);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log?.LogWarning($"[AndroidSceneAssetRepacker] InstallHarmonyLifecycleGuards warning: {ex.Message}");
        }
    }

    private static bool SkipDuringSceneExtraction_Prefix(Component __instance)
    {
        if (!IsExtractingAnyScene || __instance == null) return true;
        try
        {
            var scName = __instance.gameObject.scene.name;
            if (!string.IsNullOrEmpty(scName) &&
                string.Equals(scName, CurrentExtractingSceneName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        catch { /* ignored */ }
        return true;
    }

    public static void RegisterInAddressables(MonoBehaviour? runner = null, ManualLogSource? logger = null)
    {
        if (runner != null) CoroutineRunner = runner;
        if (logger != null) Log = logger;
        InstallHarmonyLifecycleGuards(logger);
        if (_registeredInAddressables) return;

        try
        {
            if (!Addressables.ResourceLocators.Any()) return;

            var providers = Addressables.ResourceManager.ResourceProviders;
            var hasProvider = false;
            for (var i = 0; i < providers.Count; i++)
            {
                if (providers[i] != null && providers[i].ProviderId == ProviderIdString)
                {
                    hasProvider = true;
                    break;
                }
            }
            if (!hasProvider)
            {
                providers.Add(new AndroidSceneResourceProvider());
            }

            // Snapshot before modifying (Pattern P4)
            var existingLocators = Addressables.ResourceLocators.ToList();
            var hasLocator = false;
            foreach (var loc in existingLocators)
            {
                if (loc == null) continue;
                if (loc.LocatorId == LocatorIdString)
                {
                    hasLocator = true;
                }
                else if (loc.LocatorId == "AssetHelper-RepackedScenes")
                {
                    Addressables.RemoveResourceLocator(loc);
                }
            }

            if (!hasLocator)
            {
                Addressables.AddResourceLocator(new AndroidSceneResourceLocator());
            }

            _registeredInAddressables = true;
            Log?.LogInfo("[AndroidSceneAssetRepacker] Registered AndroidSceneResourceProvider & AndroidSceneResourceLocator.");
        }
        catch (Exception ex)
        {
            Log?.LogWarning($"[AndroidSceneAssetRepacker] RegisterInAddressables warning: {ex.Message}");
        }
    }

    private static void EnsureAddressableKeysIndexed()
    {
        if (_keysIndexed) return;
        try
        {
            var locatorsSnapshot = Addressables.ResourceLocators.ToList();
            if (locatorsSnapshot.Count == 0) return;

            foreach (var locator in locatorsSnapshot)
            {
                if (locator == null || locator.LocatorId == LocatorIdString) continue;
                List<string> keysSnapshot;
                try
                {
                    keysSnapshot = locator.Keys.OfType<string>().ToList();
                }
                catch
                {
                    continue;
                }

                foreach (var key in keysSnapshot)
                {
                    if (string.IsNullOrEmpty(key)) continue;

                    if (key.StartsWith("scenes_scenes_scenes/", StringComparison.OrdinalIgnoreCase) &&
                        key.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
                    {
                        var filePart = key.Substring("scenes_scenes_scenes/".Length);
                        var withoutExt = filePart.Substring(0, filePart.Length - ".bundle".Length);
                        if (withoutExt.Length > 33 && withoutExt[withoutExt.Length - 33] == '_')
                        {
                            var baseScene = withoutExt.Substring(0, withoutExt.Length - 33);
                            CachedSceneBundleKeys[baseScene] = key;
                        }
                        else
                        {
                            CachedSceneBundleKeys[withoutExt] = key;
                        }
                    }
                    else if (!key.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
                    {
                        if (key.StartsWith("Scenes/", StringComparison.OrdinalIgnoreCase))
                        {
                            var shortName = key.Substring("Scenes/".Length);
                            CachedSceneAddressableKeys[shortName] = key;
                        }
                        else if (key.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                        {
                            var slash = key.LastIndexOf('/');
                            var file = slash >= 0 ? key.Substring(slash + 1) : key;
                            var shortName = file.Substring(0, file.Length - ".unity".Length);
                            if (!CachedSceneAddressableKeys.ContainsKey(shortName))
                            {
                                CachedSceneAddressableKeys[shortName] = key;
                            }
                        }
                    }
                }
            }

            _keysIndexed = CachedSceneBundleKeys.Count > 0 || CachedSceneAddressableKeys.Count > 0;
        }
        catch (Exception ex)
        {
            Log?.LogWarning($"[AndroidSceneAssetRepacker] EnsureAddressableKeysIndexed warning: {ex.Message}");
        }
    }

    public static bool TryParseSceneAssetKey(string key, out string sceneName, out string objPath)
    {
        sceneName = string.Empty;
        objPath = string.Empty;
        if (string.IsNullOrEmpty(key) || !key.StartsWith(KeyPrefix, StringComparison.OrdinalIgnoreCase))
            return false;

        var remainder = key.Substring(KeyPrefix.Length);
        var slashIdx = remainder.IndexOf('/');
        if (slashIdx <= 0 || slashIdx >= remainder.Length - 1)
            return false;

        sceneName = remainder.Substring(0, slashIdx).ToLowerInvariant();
        objPath = remainder.Substring(slashIdx + 1);
        return true;
    }

    public static string BuildCacheKey(string sceneName, string objPath) =>
        $"{sceneName.ToLowerInvariant()}::{objPath.Trim('/')}";

    public static void StartExtract(string sceneName, string objPath, Action<GameObject?> onComplete)
    {
        var runner = EnsureRunner();
        runner.StartCoroutine(ExtractSceneAssetCoroutine(sceneName, objPath, onComplete));
    }

    public static IEnumerator ExtractSceneAssetCoroutine(string sceneName, string objPath, Action<GameObject?> onComplete)
    {
        var cacheKey = BuildCacheKey(sceneName, objPath);
        if (ExtractedTemplates.TryGetValue(cacheKey, out var cached) && cached != null)
        {
            onComplete(cached);
            yield break;
        }

        var waitCycles = 0;
        while (IsExtractingAnyScene && waitCycles++ < 300)
        {
            yield return null;
        }

        if (ExtractedTemplates.TryGetValue(cacheKey, out cached) && cached != null)
        {
            onComplete(cached);
            yield break;
        }

        IsExtractingAnyScene = true;
        CurrentExtractingSceneName = sceneName;

        try
        {
            EnsureAddressableKeysIndexed();
        }
        catch { /* ignored */ }

        AssetBundle? loadedSceneBundle = null;
        string? resolvedScenePath = null;
        var lowerScene = sceneName.ToLowerInvariant();

        if (!PinnedSceneBundleHandles.ContainsKey(lowerScene) &&
            CachedSceneBundleKeys.TryGetValue(lowerScene, out var bundleKey))
        {
            AsyncOperationHandle<IAssetBundleResource> bundleHandle = default;
            var startedBundleLoad = false;
            try
            {
                bundleHandle = Addressables.LoadAssetAsync<IAssetBundleResource>(bundleKey);
                startedBundleLoad = true;
            }
            catch (Exception ex)
            {
                Log?.LogWarning($"[AndroidSceneAssetRepacker] LoadAssetAsync<IAssetBundleResource>({bundleKey}) failed: {ex.Message}");
            }

            if (startedBundleLoad)
            {
                var attempts = 0;
                const int MaxBundleAttempts = 200;
                while (!bundleHandle.IsDone && attempts++ < MaxBundleAttempts)
                {
                    yield return null;
                }

                if (bundleHandle.IsDone && bundleHandle.Result != null)
                {
                    PinnedSceneBundleHandles[lowerScene] = bundleHandle;
                    try
                    {
                        loadedSceneBundle = bundleHandle.Result.GetAssetBundle();
                    }
                    catch { /* ignored */ }
                }
            }
        }

        if (loadedSceneBundle == null)
        {
            try
            {
                foreach (var b in AssetBundle.GetAllLoadedAssetBundles().ToList())
                {
                    if (b != null && !string.IsNullOrEmpty(b.name) &&
                        b.name.IndexOf(lowerScene, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        loadedSceneBundle = b;
                        break;
                    }
                }
            }
            catch { /* ignored */ }
        }

        if (loadedSceneBundle != null)
        {
            try
            {
                var paths = loadedSceneBundle.GetAllScenePaths();
                if (paths != null && paths.Length > 0)
                {
                    resolvedScenePath = paths[0];
                }
            }
            catch { /* ignored */ }
        }

        Scene extractedScene = default;
        var loadedViaSceneManager = false;

        if (!string.IsNullOrEmpty(resolvedScenePath))
        {
            AsyncOperation? asyncOp = null;
            try
            {
                asyncOp = SceneManager.LoadSceneAsync(resolvedScenePath, LoadSceneMode.Additive);
            }
            catch (Exception ex)
            {
                Log?.LogWarning($"[AndroidSceneAssetRepacker] SceneManager.LoadSceneAsync({resolvedScenePath}) threw: {ex.Message}");
            }

            if (asyncOp != null)
            {
                var attempts = 0;
                while (!asyncOp.isDone && attempts++ < 300)
                {
                    yield return null;
                }
                extractedScene = FindLoadedScene(sceneName, resolvedScenePath);
                loadedViaSceneManager = extractedScene.IsValid();
            }
        }

        if (!extractedScene.IsValid())
        {
            var candidateKeys = new List<string>();
            if (CachedSceneAddressableKeys.TryGetValue(sceneName, out var indexedKey))
                candidateKeys.Add(indexedKey);
            candidateKeys.Add("Scenes/" + sceneName);
            candidateKeys.Add(sceneName);

            foreach (var candKey in candidateKeys.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                AsyncOperationHandle<SceneInstance> scHandle = default;
                var started = false;
                try
                {
                    scHandle = Addressables.LoadSceneAsync(candKey, LoadSceneMode.Additive, true);
                    started = true;
                }
                catch
                {
                    started = false;
                }

                if (!started) continue;

                var attempts = 0;
                while (!scHandle.IsDone && attempts++ < 200)
                {
                    yield return null;
                }

                if (scHandle.IsDone && scHandle.Status == AsyncOperationStatus.Succeeded)
                {
                    extractedScene = scHandle.Result.Scene;
                    if (extractedScene.IsValid())
                    {
                        PinnedSceneBundleHandles[lowerScene + "_sceneHandle"] = scHandle;
                        break;
                    }
                }
            }
        }

        GameObject? foundTemplate = null;
        if (extractedScene.IsValid())
        {
            try
            {
                var container = EnsureTemplateContainer();
                var targetGo = FindGameObjectInScene(extractedScene, objPath);
                if (targetGo != null)
                {
                    var origActive = targetGo.activeSelf;
                    var origName = targetGo.name;
                    var clone = Object.Instantiate(targetGo, container.transform, false);
                    clone.name = origName;
                    clone.SetActive(origActive);
                    ExtractedTemplates[cacheKey] = clone;
                    foundTemplate = clone;
                    Log?.LogInfo($"[AndroidSceneAssetRepacker] Extracted '{objPath}' from scene '{sceneName}'.");
                }
                else
                {
                    Log?.LogError($"[AndroidSceneAssetRepacker] Could not find '{objPath}' inside scene '{sceneName}'.");
                }

                foreach (var root in extractedScene.GetRootGameObjects())
                {
                    if (root == null) continue;
                    root.SetActive(false);
                    Object.Destroy(root);
                }
            }
            catch (Exception ex)
            {
                Log?.LogError($"[AndroidSceneAssetRepacker] Exception extracting '{objPath}' from '{sceneName}': {ex}");
            }

            if (loadedViaSceneManager)
            {
                AsyncOperation? unloadOp = null;
                try
                {
                    unloadOp = SceneManager.UnloadSceneAsync(extractedScene);
                }
                catch { /* ignored */ }

                if (unloadOp != null)
                {
                    var attempts = 0;
                    while (!unloadOp.isDone && attempts++ < 100)
                    {
                        yield return null;
                    }
                }
            }
        }

        CurrentExtractingSceneName = string.Empty;
        IsExtractingAnyScene = false;
        onComplete(foundTemplate);
    }

    private static Scene FindLoadedScene(string sceneName, string? scenePath)
    {
        if (!string.IsNullOrEmpty(scenePath))
        {
            var byPath = SceneManager.GetSceneByPath(scenePath);
            if (byPath.IsValid()) return byPath;
        }
        for (var i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            var s = SceneManager.GetSceneAt(i);
            if (s.IsValid() &&
                (string.Equals(s.name, sceneName, StringComparison.OrdinalIgnoreCase) ||
                 (!string.IsNullOrEmpty(s.path) && s.path.IndexOf(sceneName, StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                return s;
            }
        }
        return default;
    }

    private static GameObject? FindGameObjectInScene(Scene scene, string objPath)
    {
        var cleanPath = objPath.Trim('/');
        var parts = cleanPath.Split('/');
        var roots = scene.GetRootGameObjects();

        foreach (var root in roots)
        {
            if (root == null) continue;
            if (string.Equals(root.name, parts[0], StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length == 1) return root;
                var found = FindRelativeChild(root.transform, parts, 1);
                if (found != null) return found.gameObject;
            }
        }

        foreach (var root in roots)
        {
            if (root == null) continue;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && string.Equals(t.name, parts[0], StringComparison.OrdinalIgnoreCase))
                {
                    if (parts.Length == 1) return t.gameObject;
                    var found = FindRelativeChild(t, parts, 1);
                    if (found != null) return found.gameObject;
                }
            }
        }

        return null;
    }

    private static Transform? FindRelativeChild(Transform parent, string[] parts, int startIndex)
    {
        var current = parent;
        for (var i = startIndex; i < parts.Length; i++)
        {
            var exact = current.Find(parts[i]);
            if (exact != null)
            {
                current = exact;
                continue;
            }

            Transform? matchedChild = null;
            for (var c = 0; c < current.childCount; c++)
            {
                var child = current.GetChild(c);
                if (child != null && string.Equals(child.name, parts[i], StringComparison.OrdinalIgnoreCase))
                {
                    matchedChild = child;
                    break;
                }
            }
            if (matchedChild == null) return null;
            current = matchedChild;
        }
        return current;
    }
}

public sealed class AndroidSceneResourceProvider : ResourceProviderBase
{
    public override string ProviderId => AndroidSceneAssetRepacker.ProviderIdString;

    public override Type GetDefaultType(IResourceLocation location) => typeof(GameObject);

    public override void Provide(ProvideHandle provideHandle)
    {
        var internalId = provideHandle.Location?.InternalId ?? string.Empty;
        if (!AndroidSceneAssetRepacker.TryParseSceneAssetKey(internalId, out var sceneName, out var objPath))
        {
            provideHandle.Complete<GameObject>(null!, false,
                new ArgumentException($"[AndroidSceneAssetRepacker] Invalid scene asset key: '{internalId}'"));
            return;
        }

        AndroidSceneAssetRepacker.StartExtract(sceneName, objPath, template =>
        {
            if (template != null)
            {
                provideHandle.Complete(template, true, null);
            }
            else
            {
                provideHandle.Complete<GameObject>(null!, false,
                    new Exception($"[AndroidSceneAssetRepacker] Failed to extract '{objPath}' from scene '{sceneName}'."));
            }
        });
    }

    public override void Release(IResourceLocation location, object asset) { }
}

public sealed class AndroidSceneResourceLocator : IResourceLocator
{
    private static readonly Dictionary<string, IList<IResourceLocation>> CachedLocations = new(StringComparer.OrdinalIgnoreCase);

    public string LocatorId => AndroidSceneAssetRepacker.LocatorIdString;

    public IEnumerable<object> Keys => CachedLocations.Keys;

    public IEnumerable<IResourceLocation> AllLocations => CachedLocations.Values.SelectMany(x => x);

    public bool Locate(object key, Type type, out IList<IResourceLocation> locations)
    {
        if (key is string keyStr &&
            keyStr.StartsWith(AndroidSceneAssetRepacker.KeyPrefix, StringComparison.OrdinalIgnoreCase) &&
            (type == null || type == typeof(GameObject) || type == typeof(Object) || type == typeof(object)))
        {
            if (!CachedLocations.TryGetValue(keyStr, out locations!))
            {
                var loc = new ResourceLocationBase(
                    keyStr,
                    keyStr,
                    AndroidSceneAssetRepacker.ProviderIdString,
                    typeof(GameObject));
                locations = new List<IResourceLocation> { loc };
                CachedLocations[keyStr] = locations;
            }
            return true;
        }

        locations = Array.Empty<IResourceLocation>();
        return false;
    }
}
