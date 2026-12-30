using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using GlobalEnums;
using GlobalSettings;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using Silksong.AssetHelper.ManagedAssets;
using Silksong.FsmUtil;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace AeternalEverwatcher;

public static class CustomBehaviour
{
    private static readonly WaitForSeconds _waitForSeconds2 = new(2f);
    private static readonly WaitForSeconds _waitForSeconds9 = new(9f);
    private static readonly WaitForSeconds _waitForSeconds1_3 = new(1.3f);
    private static readonly WaitForSeconds _waitForSeconds0_4 = new(0.4f);
    private static readonly WaitForSeconds _waitForSeconds0_425 = new(0.425f);
    private static readonly WaitForSeconds _waitForSeconds0_375 = new(0.375f);
    private static readonly WaitForSeconds _waitForSeconds0_65 = new(0.65f);
    private static readonly WaitForSeconds _waitForSeconds0_7 = new(0.7f);
    private static readonly WaitForSeconds _waitForSeconds0_8 = new(0.8f);
    private static readonly WaitForSeconds _waitForSeconds0_1 = new(0.1f);
    private static readonly WaitForSeconds _waitForSeconds0_3 = new(0.3f);
    private static readonly WaitForSeconds _waitForSeconds0_2 = new(0.2f);
    private static readonly WaitForSeconds _waitForSeconds0_5 = new(0.5f);
    private static readonly WaitForSeconds _waitForSeconds0_05 = new(0.05f);
    private static readonly WaitForSeconds _waitForSeconds1 = new(1f);
    private static readonly WaitForSeconds _waitForSeconds0_15 = new(0.15f);

    private const float SANDBURST_DEFAULT_Y = 6.552498f;
    private const float WINDSLASH_DEFAULT_Y = 7.327499f;

    public static GameObject skProjectileSetup = null!;
    public static GameObject khannUcSpearSetup = null!;
    public static GameObject groundWave = null!;
    public static GameObject pcrBurst = null!;
    public static GameObject sandburst = null!;
    public static GameObject sandburstSmall = null!;
    public static GameObject sandTelegraph = null!;
    private static Transform originObject = null!;

    // Stored as object? and accessed only inside [MethodImpl(MethodImplOptions.NoInlining)] helpers
    // so BepInEx.PluginLoader's Assembly.GetTypes() and JIT compilation succeed even when AeternalEverwatcher (#1 alphabetically)
    // is loaded before AssetHelper (#2).
    private static object? _skProjectileManagedAsset;
    private static object? _khannUcSpearManagedAsset;

    private static GameObject? _templateContainer;
    private static GameObject? _cachedSkProjectilePrefab;
    private static GameObject? _cachedKhannSpearPrefab;
    private static bool _warmingAssets;
    private static readonly List<AssetBundle> _pinnedBundles = new();
    private static readonly List<AsyncOperationHandle<SceneInstance>> _pinnedSceneHandles = new();
    private static readonly List<AsyncOperationHandle<IAssetBundleResource>> _pinnedSingleBundleHandles = new();
    private static readonly List<AsyncOperationHandle<IList<IAssetBundleResource>>> _pinnedBundleListHandles = new();
    private static readonly HashSet<string> _heldAddresses = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> _pinnedBundleKeys = new(StringComparer.OrdinalIgnoreCase);
    internal static bool IsExtractingAnyScene;
    internal static string CurrentExtractingSceneName = string.Empty;

    internal static void PinAsset(UnityEngine.Object? obj)
    {
        if (obj == null) return;
        try
        {
            obj.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            Object.DontDestroyOnLoad(obj);
        }
        catch { }
    }

    private static readonly Dictionary<string, RuntimeAnimatorController> _pinnedControllers = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Sprite> _pinnedSprites = new(StringComparer.Ordinal);

    internal static void RestorePinnedAssetsOnHierarchy(GameObject? root)
    {
        if (root == null) return;
        try
        {
            foreach (var anim in root.GetComponentsInChildren<Animator>(true))
            {
                if (anim == null) continue;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (anim.runtimeAnimatorController == null &&
                    _pinnedControllers.TryGetValue(anim.gameObject.name, out var ctrl) && ctrl != null)
                {
                    anim.runtimeAnimatorController = ctrl;
                }
            }
            foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr == null) continue;
                if (sr.sprite == null &&
                    _pinnedSprites.TryGetValue(sr.gameObject.name, out var sp) && sp != null)
                {
                    sr.sprite = sp;
                }
            }
        }
        catch { }
    }

    internal static bool IsKhannSpearTemplateHealthy(GameObject? root)
    {
        if (root == null) return false;
        RestorePinnedAssetsOnHierarchy(root);
        try
        {
            bool hasValidAnim = false;
            foreach (var anim in root.GetComponentsInChildren<Animator>(true))
            {
                if (anim != null && anim.runtimeAnimatorController != null)
                {
                    hasValidAnim = true;
                    break;
                }
            }
            bool hasValidSprite = false;
            foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr != null && sr.sprite != null)
                {
                    hasValidSprite = true;
                    break;
                }
            }
            return hasValidAnim && hasValidSprite;
        }
        catch
        {
            return false;
        }
    }

    private static void PinAllAssetsOnHierarchy(GameObject? root)
    {
        if (root == null) return;
        try
        {
            foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr == null) continue;
                if (sr.sprite != null)
                {
                    _pinnedSprites[sr.gameObject.name] = sr.sprite;
                    PinAsset(sr.sprite);
                    PinAsset(sr.sprite.texture);
                }
                PinAsset(sr.sharedMaterial);
            }
            foreach (var tk in root.GetComponentsInChildren<tk2dBaseSprite>(true))
            {
                if (tk == null || tk.Collection == null) continue;
                PinAsset(tk.Collection);
                if (tk.Collection.materials != null)
                {
                    foreach (var m in tk.Collection.materials)
                    {
                        if (m == null) continue;
                        PinAsset(m);
                        PinAsset(m.mainTexture);
                    }
                }
                if (tk.Collection.materialInsts != null)
                {
                    foreach (var mi in tk.Collection.materialInsts)
                    {
                        if (mi == null) continue;
                        PinAsset(mi);
                        PinAsset(mi.mainTexture);
                    }
                }
                if (tk.Collection.textures != null)
                {
                    foreach (var t in tk.Collection.textures)
                    {
                        PinAsset(t);
                    }
                }
            }
            foreach (var tkAnim in root.GetComponentsInChildren<tk2dSpriteAnimator>(true))
            {
                if (tkAnim == null || tkAnim.Library == null) continue;
                PinAsset(tkAnim.Library);
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                PinAsset(r.sharedMaterial);
                if (r.sharedMaterial != null) PinAsset(r.sharedMaterial.mainTexture);
            }
            foreach (var anim in root.GetComponentsInChildren<Animator>(true))
            {
                if (anim == null) continue;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (anim.runtimeAnimatorController == null) continue;
                _pinnedControllers[anim.gameObject.name] = anim.runtimeAnimatorController;
                PinAsset(anim.runtimeAnimatorController);
                try
                {
                    foreach (var clip in anim.runtimeAnimatorController.animationClips)
                    {
                        PinAsset(clip);
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    internal static IEnumerator HoldAddressablesDependencies(string address)
    {
        if (string.IsNullOrEmpty(address) || !_heldAddresses.Add(address))
        {
            yield break;
        }
        AsyncOperationHandle<IList<IResourceLocation>> find = default;
        bool findOk = false;
        try
        {
            find = Addressables.LoadResourceLocationsAsync((object)address, (Type?)null);
            findOk = true;
        }
        catch { }
        if (!findOk)
        {
            _heldAddresses.Remove(address);
            yield break;
        }
        yield return find;
        if (find.Status != AsyncOperationStatus.Succeeded || find.Result == null || find.Result.Count == 0)
        {
            _heldAddresses.Remove(address);
            yield break;
        }
        string[] relevantFragments = new string[]
        {
            "a0e7806818fea0b1f495752893569c02",
            "hang_17b",
            "memory_coral_tower",
            "areahang",
            "areasong",
            "areaaqueduct",
            "areacoral",
            "areamemory",
            "song_knight",
            "coral_king",
            "coral_tower",
            "sharedeffects"
        };
        List<IResourceLocation> deps = new();
        foreach (IResourceLocation loc in find.Result)
        {
            if (loc == null || !loc.HasDependencies || loc.Dependencies == null) continue;
            foreach (IResourceLocation dep in loc.Dependencies)
            {
                if (dep == null || deps.Contains(dep)) continue;
                string rawId = (dep.InternalId ?? dep.PrimaryKey ?? string.Empty).Replace('\\', '/');
                string depFile = System.IO.Path.GetFileName(rawId);
                string depKey = System.IO.Path.GetFileName((dep.PrimaryKey ?? string.Empty).Replace('\\', '/'));
                bool match = false;
                for (int fIdx = 0; fIdx < relevantFragments.Length; fIdx++)
                {
                    string frag = relevantFragments[fIdx];
                    if (depFile.IndexOf(frag, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        depKey.IndexOf(frag, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        match = true;
                        break;
                    }
                }
                if (match)
                {
                    deps.Add(dep);
                }
            }
        }
        if (deps.Count == 0)
        {
            yield break;
        }
        AsyncOperationHandle<IList<IAssetBundleResource>> files = default;
        bool filesOk = false;
        try
        {
            files = Addressables.ResourceManager.ProvideResources<IAssetBundleResource>(deps, null);
            filesOk = true;
        }
        catch { }
        if (!filesOk)
        {
            _heldAddresses.Remove(address);
            yield break;
        }
        _pinnedBundleListHandles.Add(files);
        yield return files;
        if (files.Status == AsyncOperationStatus.Succeeded && files.Result != null)
        {
            foreach (var res in files.Result)
            {
                try
                {
                    AssetBundle? b = res?.GetAssetBundle();
                    if (b != null && !_pinnedBundles.Contains(b))
                    {
                        _pinnedBundles.Add(b);
                    }
                }
                catch { }
            }
            AeternalEverwatcherPlugin.Log?.LogInfo($"[AeternalEverwatcher][DIAG] Holding open {files.Result.Count} dependency bundle(s) for '{address}'.");
        }
    }

    private static IEnumerator PinAddressablesBundlesByKeyFragments(params string[] bundleFragments)
    {
        List<IResourceLocator> locators;
        try
        {
            locators = Addressables.ResourceLocators.ToList();
        }
        catch
        {
            yield break;
        }
        List<string> keysToPin = new();
        foreach (IResourceLocator locator in locators)
        {
            if (locator == null) continue;
            List<string> allKeys;
            try
            {
                allKeys = locator.Keys.OfType<string>().ToList();
            }
            catch
            {
                continue;
            }
            foreach (string key in allKeys)
            {
                if (string.IsNullOrEmpty(key) || key.StartsWith("Scenes/", StringComparison.OrdinalIgnoreCase))
                    continue;
                for (int i = 0; i < bundleFragments.Length; i++)
                {
                    if (key.IndexOf(bundleFragments[i], StringComparison.OrdinalIgnoreCase) >= 0 && _pinnedBundleKeys.Add(key))
                    {
                        keysToPin.Add(key);
                        break;
                    }
                }
            }
        }

        foreach (string key in keysToPin)
        {
            AsyncOperationHandle<IAssetBundleResource> handle = default;
            bool started = false;
            try
            {
                handle = Addressables.LoadAssetAsync<IAssetBundleResource>((object)key);
                started = true;
            }
            catch { }
            if (started)
            {
                _pinnedSingleBundleHandles.Add(handle);
                yield return handle;
                try
                {
                    if (handle.Status == AsyncOperationStatus.Succeeded && handle.Result != null)
                    {
                        AssetBundle? b = handle.Result.GetAssetBundle();
                        if (b != null && !_pinnedBundles.Contains(b))
                        {
                            _pinnedBundles.Add(b);
                        }
                    }
                }
                catch { }
            }
        }
    }

    internal static void InitManagedAssets()
    {
        try
        {
            InitManagedAssetsCore();
        }
        catch (Exception ex)
        {
            AeternalEverwatcherPlugin.Log?.LogWarning($"[AeternalEverwatcher][DIAG] InitManagedAssets warning: {ex.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void InitManagedAssetsCore()
    {
        if (_skProjectileManagedAsset == null)
        {
            _skProjectileManagedAsset = ManagedAsset<GameObject>.FromNonSceneAsset(
                "Assets/Prefabs/Hornet Enemies/Song Knight Projectile.prefab",
                "localpoolprefabs_assets_areahangareasong");
        }
        if (_khannUcSpearManagedAsset == null)
        {
            _khannUcSpearManagedAsset = ManagedAsset<GameObject>.FromSceneAsset(
                "memory_coral_tower",
                "Boss Scene/Uppercut Spear");
        }
        AeternalEverwatcherPlugin.Log?.LogInfo("[AeternalEverwatcher][DIAG] Initialized ManagedAsset<GameObject> handles via AssetHelper.");
    }

    private static IEnumerator? LoadSkProjectileManaged()
    {
        try
        {
            return LoadSkProjectileManagedCore();
        }
        catch { return null; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IEnumerator? LoadSkProjectileManagedCore()
    {
        return (_skProjectileManagedAsset as ManagedAsset<GameObject>)?.Load();
    }

    private static GameObject? GetLoadedSkProjectilePrefabManaged()
    {
        try
        {
            return GetLoadedSkProjectilePrefabManagedCore();
        }
        catch { return null; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static GameObject? GetLoadedSkProjectilePrefabManagedCore()
    {
        var ma = _skProjectileManagedAsset as ManagedAsset<GameObject>;
        if (ma == null) return null;
        try
        {
            if (ma.Handle.HasValue && ma.Handle.Value.IsValid() && ma.Handle.Value.Result != null)
            {
                return ma.Handle.Value.Result;
            }
        }
        catch { }
        try
        {
            var fbField = AccessTools.Field(ma.GetType(), "FallbackLoadedResult");
            if (fbField?.GetValue(ma) is GameObject fbGo && fbGo != null)
            {
                return fbGo;
            }
        }
        catch { }
        try
        {
            var resolveMethod = AccessTools.Method(ma.GetType(), "TryResolveFallbackSynchronously");
            if (resolveMethod?.Invoke(ma, null) is GameObject resolvedGo && resolvedGo != null)
            {
                return resolvedGo;
            }
        }
        catch { }
        return null;
    }

    private static Transform GetTemplateContainer()
    {
        if (_templateContainer == null)
        {
            _templateContainer = new GameObject("AeternalEverwatcher_Templates");
            _templateContainer.SetActive(false);
            Object.DontDestroyOnLoad(_templateContainer);
        }
        return _templateContainer.transform;
    }

    private static bool TryLoadSkProjectileFromLoadedBundles()
    {
        if (_cachedSkProjectilePrefab != null) return true;
        try
        {
            List<AssetBundle> bundles = new(_pinnedBundles);
            foreach (AssetBundle b in AssetBundle.GetAllLoadedAssetBundles())
            {
                if (b != null && !bundles.Contains(b))
                {
                    bundles.Add(b);
                }
            }
            // IMPORTANT: Never filter by b.name on Android! On Android, Unity Addressable AssetBundles have 32-char MD5 hex names
            // (e.g. '28d9245357a91b557513eae535a2e201.bundle'), not 'localpoolprefabs_assets_areahangareasong.bundle'!
            foreach (AssetBundle b in bundles)
            {
                if (b == null || b.isStreamedSceneAssetBundle) continue;
                GameObject? prefab = null;
                try
                {
                    if (b.Contains("Assets/Prefabs/Hornet Enemies/Song Knight Projectile.prefab"))
                    {
                        prefab = b.LoadAsset<GameObject>("Assets/Prefabs/Hornet Enemies/Song Knight Projectile.prefab");
                    }
                }
                catch { }
                if (prefab == null)
                {
                    try
                    {
                        string[] names = b.GetAllAssetNames();
                        if (names != null)
                        {
                            for (int i = 0; i < names.Length; i++)
                            {
                                string n = names[i];
                                if (!string.IsNullOrEmpty(n) &&
                                    (n.EndsWith("/song knight projectile.prefab", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(n, "song knight projectile.prefab", StringComparison.OrdinalIgnoreCase)))
                                {
                                    prefab = b.LoadAsset<GameObject>(n);
                                    if (prefab != null) break;
                                }
                            }
                        }
                    }
                    catch { }
                }
                if (prefab != null)
                {
                    CacheSkProjectileTemplate(prefab, $"AssetBundle '{b.name}'");
                    return true;
                }
            }
        }
        catch { }
        return _cachedSkProjectilePrefab != null;
    }

    private static void CacheSkProjectileTemplate(GameObject rawPrefab, string sourceDesc)
    {
        if (rawPrefab == null || _cachedSkProjectilePrefab != null) return;
        PinAllAssetsOnHierarchy(rawPrefab);
        GameObject inst = Object.Instantiate(rawPrefab, GetTemplateContainer());
        inst.SetActive(false);
        inst.name = "SongKnightProjectile_Template";
        PinAllAssetsOnHierarchy(inst);
        _cachedSkProjectilePrefab = inst;
        AeternalEverwatcherPlugin.Log?.LogInfo($"[AeternalEverwatcher][DIAG] Preloaded pristine inactive 'Song Knight Projectile' from {sourceDesc}!");
    }

    internal static IEnumerator WarmupExternalAssetsRoutine()
    {
        if (_warmingAssets)
        {
            while (_warmingAssets)
            {
                yield return null;
            }
            yield break;
        }
        _warmingAssets = true;
        try
        {
            AeternalEverwatcherPlugin.Log?.LogInfo("[AeternalEverwatcher][DIAG] Starting WarmupExternalAssetsRoutine...");
            InitManagedAssets();

            // 1. Pin the Song Knight & Coral Tower prefab/animation/collection bundles by Addressables key fragment
            yield return PinAddressablesBundlesByKeyFragments(
                "a0e7806818fea0b1f495752893569c02",
                "localpoolprefabs_assets_areahangareasong",
                "animations_assets_areahangareasong",
                "tk2danimations_assets_areaaqueduct",
                "tk2dcollections_assets_areasong",
                "sfxstatic_assets_areahangareasong",
                "memory_coral_tower",
                "areacoralareamemory",
                "areacoral",
                "areamemory");
            yield return HoldAddressablesDependencies("Scenes/Memory_Coral_Tower");

            // 2. Warm up skProjectile ("Assets/Prefabs/Hornet Enemies/Song Knight Projectile.prefab")
            // Check loaded/pinned AssetBundles first (without filtering by b.name since Android uses MD5 hash bundle names!)
            TryLoadSkProjectileFromLoadedBundles();

            if (_cachedSkProjectilePrefab == null)
            {
                IEnumerator? maSkLoad = LoadSkProjectileManaged();
                if (maSkLoad != null)
                {
                    yield return maSkLoad;
                    GameObject? rawPrefab = GetLoadedSkProjectilePrefabManaged();
                    if (rawPrefab != null)
                    {
                        CacheSkProjectileTemplate(rawPrefab, "ManagedAsset");
                    }
                }
            }
            if (_cachedSkProjectilePrefab == null)
            {
                TryLoadSkProjectileFromLoadedBundles();
            }
            if (_cachedSkProjectilePrefab == null)
            {
                AsyncOperationHandle<GameObject> h = default;
                bool hOk = false;
                try
                {
                    h = Addressables.LoadAssetAsync<GameObject>((object)"Assets/Prefabs/Hornet Enemies/Song Knight Projectile.prefab");
                    hOk = true;
                }
                catch { }
                if (hOk)
                {
                    yield return h;
                    if (h.Status == AsyncOperationStatus.Succeeded && h.Result != null)
                    {
                        CacheSkProjectileTemplate(h.Result, "Addressables");
                    }
                }
            }
            if (_cachedSkProjectilePrefab == null)
            {
                // Fallback: Check if PaleAutomaton or Resources already loaded Song Knight Projectile in memory
                try
                {
                    foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
                    {
                        if (go != null && !string.IsNullOrEmpty(go.name) &&
                            !go.name.EndsWith("_POOLED", StringComparison.Ordinal) &&
                            go.name.StartsWith("Song Knight Projectile", StringComparison.OrdinalIgnoreCase))
                        {
                            CacheSkProjectileTemplate(go, "Resources.FindObjectsOfTypeAll");
                            break;
                        }
                    }
                }
                catch { }
            }

            // 3. Warm up khannUcSpear ("Scenes/Memory_Coral_Tower" -> "Boss Scene/Uppercut Spear")
            if (!IsKhannSpearTemplateHealthy(_cachedKhannSpearPrefab))
            {
                _cachedKhannSpearPrefab = null;
                yield return HoldAddressablesDependencies("Scenes/Memory_Coral_Tower");
                string[] sceneCandidates = new[]
                {
                    "Scenes/Memory_Coral_Tower",
                    "Scenes/memory_coral_tower"
                };
                foreach (string scAddr in sceneCandidates)
                {
                    IsExtractingAnyScene = true;
                    CurrentExtractingSceneName = "Memory_Coral_Tower";
                    AsyncOperationHandle<SceneInstance> scHandle = default;
                    bool scOk = false;
                    try
                    {
                        // CRITICAL: Use SceneReleaseMode.OnlyReleaseSceneOnHandleRelease so AddressablesImpl.OnSceneUnloaded
                        // does NOT release Memory_Coral_Tower's dependency AssetBundles when SceneManager.UnloadSceneAsync runs!
                        scHandle = Addressables.LoadSceneAsync((object)scAddr, LoadSceneMode.Additive, false, 100, SceneReleaseMode.OnlyReleaseSceneOnHandleRelease);
                        scOk = true;
                    }
                    catch
                    {
                        IsExtractingAnyScene = false;
                        CurrentExtractingSceneName = string.Empty;
                    }
                    if (!scOk) continue;

                    yield return scHandle;
                    if (scHandle.IsValid() && scHandle.Status == AsyncOperationStatus.Succeeded)
                    {
                        SceneInstance si = scHandle.Result;
                        AsyncOperation actOp = si.ActivateAsync();
                        if (actOp != null)
                        {
                            yield return actOp;
                        }
                        // Pin scHandle so Memory_Coral_Tower's AssetBundles stay loaded in memory permanently
                        if (!_pinnedSceneHandles.Contains(scHandle))
                        {
                            _pinnedSceneHandles.Add(scHandle);
                        }
                        Scene loadedSc = si.Scene;
                        if (loadedSc.IsValid())
                        {
                            ExtractUppercutSpearFromLoadedScene(loadedSc, scAddr);
                            try
                            {
                                foreach (GameObject r in loadedSc.GetRootGameObjects())
                                {
                                    if (r != null)
                                    {
                                        r.SetActive(false);
                                        Object.Destroy(r);
                                    }
                                }
                            }
                            catch { }
                            AsyncOperation? unloadOp = null;
                            try
                            {
                                unloadOp = SceneManager.UnloadSceneAsync(loadedSc);
                            }
                            catch { }
                            if (unloadOp != null)
                            {
                                yield return unloadOp;
                            }
                        }
                        CurrentExtractingSceneName = string.Empty;
                        IsExtractingAnyScene = false;
                        if (_cachedKhannSpearPrefab != null) break;
                    }
                    else
                    {
                        CurrentExtractingSceneName = string.Empty;
                        IsExtractingAnyScene = false;
                    }
                }
            }
        }
        finally
        {
            CurrentExtractingSceneName = string.Empty;
            IsExtractingAnyScene = false;
            _warmingAssets = false;
        }
    }

    private static void ExtractUppercutSpearFromLoadedScene(Scene loadedSc, string sourceLabel)
    {
        if (!loadedSc.IsValid()) return;
        GameObject[] roots = loadedSc.GetRootGameObjects();
        foreach (GameObject r in roots)
        {
            if (r != null) r.SetActive(false);
        }

        GameObject? foundSpear = null;
        foreach (GameObject r in roots)
        {
            if (r == null) continue;
            Transform? t = r.transform.Find("Boss Scene/Uppercut Spear") ?? r.transform.Find("Uppercut Spear");
            if (t == null)
            {
                foreach (Transform child in r.GetComponentsInChildren<Transform>(true))
                {
                    if (child != null && child.name == "Uppercut Spear")
                    {
                        t = child;
                        break;
                    }
                }
            }
            if (t != null)
            {
                foundSpear = t.gameObject;
                break;
            }
        }

        if (foundSpear != null)
        {
            PinAllAssetsOnHierarchy(foundSpear);
            Vector3 origWorldPos = foundSpear.transform.position;
            Vector3 origLocalPos = foundSpear.transform.localPosition;
            Quaternion origLocalRot = foundSpear.transform.localRotation;
            Vector3 origLocalScale = foundSpear.transform.localScale;
            GameObject clone = Object.Instantiate(foundSpear, GetTemplateContainer(), false);
            clone.transform.localPosition = origLocalPos;
            clone.transform.localRotation = origLocalRot;
            clone.transform.localScale = origLocalScale;
            clone.SetActive(false);
            if (clone.transform.childCount > 0)
            {
                clone.transform.GetChild(0).gameObject.SetActive(false);
            }
            clone.name = "KhannUcSpear_Template";
            PinAllAssetsOnHierarchy(clone);

            _cachedKhannSpearPrefab = clone;
            AeternalEverwatcherPlugin.Log?.LogInfo($"[AeternalEverwatcher][DIAG] Extracted 'Uppercut Spear' from '{sourceLabel}' (origWorld={origWorldPos}, origLocal={origLocalPos}, scale={origLocalScale}, children={clone.transform.childCount})!");
        }
    }

    internal static IEnumerator EnsureCombatAssetsAndBordersReadyRoutine()
    {
        yield return EnsureCombatAssetsReadyRoutine();
        yield return ArenaBorders(true);
    }

    internal static IEnumerator EnsureCombatAssetsReadyRoutine()
    {
        if (_cachedSkProjectilePrefab == null || !IsKhannSpearTemplateHealthy(_cachedKhannSpearPrefab))
        {
            if (!IsKhannSpearTemplateHealthy(_cachedKhannSpearPrefab))
            {
                _cachedKhannSpearPrefab = null;
                khannUcSpearSetup = null;
            }
            yield return WarmupExternalAssetsRoutine();
        }
        EnsureSkProjectileSetupCreated();
        EnsureKhannSpearSetupReady();
        if (khannUcSpearSetup != null)
        {
            Pools.PrewarmSpears();
        }
    }

    private static void EnsureSkProjectileSetupCreated()
    {
        if (skProjectileSetup != null) return;
        if (_cachedSkProjectilePrefab == null)
        {
            TryLoadSkProjectileFromLoadedBundles();
        }
        GameObject? raw = null;
        if (_cachedSkProjectilePrefab != null)
        {
            raw = Object.Instantiate(_cachedSkProjectilePrefab, GetTemplateContainer(), true);
        }
        if (raw == null) return;

        skProjectileSetup = raw;
        Collider2D? col = skProjectileSetup.GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
        Helpers.MakeProjectileIgnoreEnvironment(skProjectileSetup);
        Helpers.RemoveProjectileWallEvents(skProjectileSetup);
        Helpers.MakeProjectileRenderAboveWalls(skProjectileSetup);
        if (skProjectileSetup.GetComponent<ProjectileMover>() == null)
        {
            skProjectileSetup.AddComponent<ProjectileMover>();
        }
        skProjectileSetup.SetActive(false);
        skProjectileSetup.transform.position = new Vector3(0f, 500f, 0f);
        skProjectileSetup.name = "windSlash";
        AeternalEverwatcherPlugin.Log?.LogInfo("[AeternalEverwatcher][DIAG] Created skProjectileSetup ('windSlash') template!");
    }

    public static IEnumerator SpawnSkProjectile()
    {
        if (AeternalEverwatcherPlugin.fiveSLash || AeternalEverwatcherPlugin.eigongAirDashing) yield break;
        if (skProjectileSetup == null)
        {
            EnsureSkProjectileSetupCreated();
            if (skProjectileSetup == null)
            {
                yield return WarmupExternalAssetsRoutine();
                EnsureSkProjectileSetupCreated();
                if (skProjectileSetup == null) yield break;
            }
        }
        var instance = Pools.GetWindSlash();
        if (instance == null || AeternalEverwatcherPlugin.transform == null || HeroController.instance == null) yield break;

        // Lock and strip WALL/Floor?/Recycle actions on this pooled clone BEFORE SetActive(true)
        // so PlayMaker's FsmState.LoadActions() on the clone never recycles the projectile at floor height!
        Helpers.MakeProjectileIgnoreEnvironment(instance);
        Helpers.RemoveProjectileWallEvents(instance);
        Helpers.MakeProjectileRenderAboveWalls(instance);
        if (instance.GetComponent<ProjectileMover>() == null)
        {
            instance.AddComponent<ProjectileMover>();
        }

        instance.transform.position = AeternalEverwatcherPlugin.transform.position;
        instance.transform.SetPosition2D(new Vector3(
            HeroController.instance.transform.position.x + (Helpers.ObjLeftOfHornet(instance) ? 15f : -15f) * (AeternalEverwatcherPlugin.quadSlashing ? -1f : 1f),
            WINDSLASH_DEFAULT_Y,
            AeternalEverwatcherPlugin.transform.position.z
        ));
        foreach (var dh in instance.GetComponentsInChildren<DamageHero>(true))
        {
            if (dh != null) dh.enabled = true;
        }
        foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
        {
            if (r != null) r.enabled = true;
        }
        var fsm = instance.GetComponent<PlayMakerFSM>();
        instance.SetActive(true);
        yield return _waitForSeconds1;
        if (instance != null)
        {
            instance.SetActive(false);
            try { fsm?.Reset(); } catch { }
        }
    }

    public static IEnumerator Teleport(float x, float y, string? nextState = null, bool flipX = false)
    {
        Helpers.EnsureSandEffectsInitialized();
        try { Effects.EnemyCoalHurtSound.SpawnAndPlayOneShot(AeternalEverwatcherPlugin.transform.position); } catch { }
        float z = sandburst != null ? sandburst.transform.position.z : AeternalEverwatcherPlugin.transform.position.z;
        CreateWave("sandburstSmall", new Vector3(AeternalEverwatcherPlugin.transform.position.x, AeternalEverwatcherPlugin.transform.position.y - 1.5f, z), rotation: false);
        yield return _waitForSeconds0_05;
        AeternalEverwatcherPlugin.transform.position = new Vector3(x, y, AeternalEverwatcherPlugin.transform.position.z);
        CreateWave("sandburstSmall", new Vector3(AeternalEverwatcherPlugin.transform.position.x, AeternalEverwatcherPlugin.transform.position.y - 1.5f, z), rotation: false);
        var vel9 = AeternalEverwatcherPlugin.controlFsm.GetFirstActionOfType<SetVelocityByScale>("Slash Combo 9");
        if (vel9 != null) vel9.speed = 0f;
        if (nextState != null) AeternalEverwatcherPlugin.controlFsm.SetState(nextState);
        if (flipX) AeternalEverwatcherPlugin.transform.FlipLocalScale(x: true);
    }

    public static IEnumerator SpawnGroundWave()
    {
        Helpers.EnsureSandEffectsInitialized();
        AeternalEverwatcherPlugin.ResetFlags();
        AeternalEverwatcherPlugin.eigongAirDashing = AeternalEverwatcherPlugin.PHASE_3;
        AeternalEverwatcherPlugin.controlFsm.SetState("Wake Roar 2");
        AeternalEverwatcherPlugin.Instance.StartCoroutine(SandTelegraph("ground"));
        try { Effects.EnemyCoalHurtSound.SpawnAndPlayOneShot(AeternalEverwatcherPlugin.transform.position); } catch { }
        yield return _waitForSeconds0_5;
        float z = sandburst != null ? sandburst.transform.position.z : 0f;
        CreateWave("groundWave", new Vector3(HeroController.instance.transform.position.x, SANDBURST_DEFAULT_Y, z), delayToDestruction: 3f, rotation: false);
        if (!AeternalEverwatcherPlugin.PHASE_3)
        {
            AeternalEverwatcherPlugin.controlFsm.SetState("Dig In 1");
        }
        else if (!AeternalEverwatcherPlugin.pcrSlamming)
        {
            yield return _waitForSeconds0_2;
            if (HeroController.instance.transform.position.y < 11.5f && !AeternalEverwatcherPlugin.HasRecentParryProtection(0.65f))
                HeroController.instance.TakeDamage(null, CollisionSide.top, 2, HazardType.NON_HAZARD);
            var xOffset = Random.Range(0, 2) == 0 ? -9f : 9f;
            var fSlashVel = AeternalEverwatcherPlugin.controlFsm.GetFirstActionOfType<SetVelocity2d>("F Slash Antic");
            if (fSlashVel != null) fSlashVel.y = 30f;
            AeternalEverwatcherPlugin.Instance.StartCoroutine(Teleport(HeroController.instance.transform.position.x + xOffset, HeroController.instance.transform.position.y, "F Slash Antic"));
            AeternalEverwatcherPlugin.Instance.StartCoroutine(Helpers.FinishStateEarly("FINISHED", 0.3f));
            yield return _waitForSeconds0_5;
            if (fSlashVel != null) fSlashVel.y = 0f;
            if (HeroController.instance.transform.position.y < 11.5f && !AeternalEverwatcherPlugin.HasRecentParryProtection(0.65f))
                HeroController.instance.TakeDamage(null, CollisionSide.top, 2, HazardType.NON_HAZARD);
            CreateWave("groundWave", new Vector3(HeroController.instance.transform.position.x, SANDBURST_DEFAULT_Y, z), delayToDestruction: 3f, rotation: false);
            AeternalEverwatcherPlugin.Instance.StartCoroutine(Teleport(HeroController.instance.transform.position.x - xOffset, HeroController.instance.transform.position.y + 3f, "F Slash Antic"));
            AeternalEverwatcherPlugin.Instance.StartCoroutine(Helpers.FinishStateEarly("FINISHED", 0.1f));
            yield return _waitForSeconds0_3;
            if (HeroController.instance.transform.position.y < 11.5f && !AeternalEverwatcherPlugin.HasRecentParryProtection(0.65f))
                HeroController.instance.TakeDamage(null, CollisionSide.top, 2, HazardType.NON_HAZARD);
            CreateWave("groundWave", new Vector3(HeroController.instance.transform.position.x, SANDBURST_DEFAULT_Y, z), delayToDestruction: 3f, rotation: false);
            if (fSlashVel != null) fSlashVel.y = 30f;
            AeternalEverwatcherPlugin.Instance.StartCoroutine(Teleport(HeroController.instance.transform.position.x + xOffset, HeroController.instance.transform.position.y + 1f, "F Slash Antic"));
            AeternalEverwatcherPlugin.Instance.StartCoroutine(Helpers.FinishStateEarly("FINISHED", 0.3f));
            yield return _waitForSeconds0_5;
            if (fSlashVel != null) fSlashVel.y = 0f;
            AeternalEverwatcherPlugin.Instance.StartCoroutine(Teleport(HeroController.instance.transform.position.x + (Random.Range(0, 2) == 0 ? -7f : 7f), HeroController.instance.transform.position.y + 4f, "Uppercut End"));
        }
        yield return _waitForSeconds0_2;
        AeternalEverwatcherPlugin.eigongAirDashing = false;
    }

    private static GameObject? CreateWave(string waveType, Vector3 position, float delayToDestruction = 1f, bool rotation = true)
    {
        Helpers.EnsureSandEffectsInitialized();
        var wave = waveType switch
        {
            "groundWave" => Pools.GetGroundWave(),
            "sandburst" => Pools.GetSandWave(),
            "sandburstSmall" => Pools.GetSandBurstSmall(),
            "pcrBurst" => Pools.GetPcrBurst(),
            "sandTelegraph" => Pools.GetSandTelegraph(),
            _ => null
        };
        if (wave == null) return null;
        wave.transform.position = position;
        if (rotation) wave.transform.SetRotation2D(Random.Range(-5, 5));
        wave.SetActive(false);
        wave.SetActive(true);
        // If Hornet just parried the boss's sword (e.g. Uppercut 1 or Slash Combo),
        // suppress the sand wave's DamageHero collider so the erupting sand never punishes a successful parry!
        if (waveType != "sandTelegraph" && waveType != "sandburstSmall")
        {
            bool suppressNow = AeternalEverwatcherPlugin.HasRecentParryProtection(0.65f);
            foreach (var dh in wave.GetComponentsInChildren<DamageHero>(true))
            {
                if (dh != null) dh.enabled = !suppressNow;
            }
            foreach (var col in wave.GetComponentsInChildren<Collider2D>(true))
            {
                if (col != null) col.enabled = !suppressNow;
            }
        }
        if (waveType == "sandburstSmall")
            AeternalEverwatcherPlugin.Instance.StartCoroutine(Helpers.DestroyLater(wave, delayToDestruction));
        return wave;
    }

    public static IEnumerator SpawnSandWave(bool left = true, bool right = true)
    {
        Helpers.EnsureSandEffectsInitialized();
        if (originObject == null && AeternalEverwatcherPlugin.transform != null)
        {
            originObject = AeternalEverwatcherPlugin.transform.FindRelativeTransformWithPath("sand_burst_effect_uppercut_origin", false)!;
        }
        yield return _waitForSeconds0_2;
        float pos1 = 0f;
        float pos2 = 0f;
        float pos3 = 0f;
        float baseX = originObject != null ? originObject.position.x : AeternalEverwatcherPlugin.transform.position.x;
        if (left && right)
        {
            var scaleOffset = AeternalEverwatcherPlugin.transform.localScale.x * -1f;
            pos1 = baseX + 6f * scaleOffset;
            pos2 = baseX + 10f * scaleOffset;
            pos3 = baseX + 14f * scaleOffset;
        }
        else if (left)
        {
            pos1 = AeternalEverwatcherPlugin.transform.position.x - 5f;
            pos2 = AeternalEverwatcherPlugin.transform.position.x - 10f;
            pos3 = AeternalEverwatcherPlugin.transform.position.x - 15f;
        }
        else if (right)
        {
            pos1 = AeternalEverwatcherPlugin.transform.position.x + 5f;
            pos2 = AeternalEverwatcherPlugin.transform.position.x + 10f;
            pos3 = AeternalEverwatcherPlugin.transform.position.x + 15f;
        }

        float z = sandburst != null ? sandburst.transform.position.z : 0f;
        if (!pcrSlamsEndWave)
        {
            CreateWave("sandburst", new Vector3(pos1, SANDBURST_DEFAULT_Y, z));
            yield return _waitForSeconds0_1;
            CreateWave("sandburst", new Vector3(pos2, SANDBURST_DEFAULT_Y, z));
            yield return _waitForSeconds0_1;
            CreateWave("sandburst", new Vector3(pos3, SANDBURST_DEFAULT_Y, z));
        }
        else
        {
            var burst = CreateWave("pcrBurst", new Vector3(HeroController.instance.transform.position.x, SANDBURST_DEFAULT_Y, z), delayToDestruction: 3f, rotation: false);
            if (burst != null) Helpers.SandSpeedSetup(burst, velLimit: 10f);
            pcrSlamsEndWave = false;
        }
    }

    private static bool pcrSlamsEndWave;

    public static IEnumerator PCRSlams()
    {
        AeternalEverwatcherPlugin.pcrSlamming = true;
        yield return _waitForSeconds0_8;
        AeternalEverwatcherPlugin.Instance.StartCoroutine(Teleport(
            HeroController.instance.transform.position.x + (Random.Range(0, 2) == 0 ? -7f : 7f),
            HeroController.instance.transform.position.y + 7f,
            "Uppercut End"));
        // Fix struct value-copy mutation bug from PC source: assign new Vector3 directly to transform.localScale
        AeternalEverwatcherPlugin.transform.localScale = new Vector3(
            Helpers.ObjLeftOfHornet(AeternalEverwatcherPlugin.transform.gameObject) ? -1f : 1f, 1f, 1f);
        yield return _waitForSeconds0_7;
        AeternalEverwatcherPlugin.Instance.StartCoroutine(Teleport(
            HeroController.instance.transform.position.x + (Random.Range(0, 2) == 0 ? -7f : 7f),
            HeroController.instance.transform.position.y + 7f,
            "Uppercut End"));
        AeternalEverwatcherPlugin.transform.localScale = new Vector3(
            Helpers.ObjLeftOfHornet(AeternalEverwatcherPlugin.transform.gameObject) ? -1f : 1f, 1f, 1f);
        yield return _waitForSeconds0_7;
        pcrSlamsEndWave = true;
        AeternalEverwatcherPlugin.controlFsm.SetState("Uppercut Antic Q");
        yield return _waitForSeconds0_65;
        AeternalEverwatcherPlugin.controlFsm.SetState("Jump Away Air");
        AeternalEverwatcherPlugin.pcrSlamming = false;
    }

    private static void EnsureKhannSpearSetupReady()
    {
        if (!IsKhannSpearTemplateHealthy(khannUcSpearSetup))
        {
            if (khannUcSpearSetup != null) Object.Destroy(khannUcSpearSetup);
            khannUcSpearSetup = null;
        }
        if (khannUcSpearSetup == null && _cachedKhannSpearPrefab != null)
        {
            RestorePinnedAssetsOnHierarchy(_cachedKhannSpearPrefab);
            khannUcSpearSetup = Object.Instantiate(_cachedKhannSpearPrefab);
            Object.DontDestroyOnLoad(khannUcSpearSetup);
            RestorePinnedAssetsOnHierarchy(khannUcSpearSetup);
            khannUcSpearSetup.transform.position = new Vector3(0f, 1.74f, 0f);
            khannUcSpearSetup.transform.rotation = Quaternion.identity;
            khannUcSpearSetup.transform.localScale = _cachedKhannSpearPrefab.transform.localScale;
            foreach (var sr in khannUcSpearSetup.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr == null) continue;
                bool isBlurred = sr.gameObject.transform.parent != null && sr.gameObject.transform.parent.name == "blurred";
                sr.color = isBlurred ? new Color(0.4f, 1f, 1f, 1f) : new Color(0.5f, 1f, 1f, 1f);
            }
            foreach (var psr in khannUcSpearSetup.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                if (psr == null || psr.material == null) continue;
                psr.material.SetColor(Helpers.Color1, psr.name.StartsWith("coral_spear_shatter_particles") ? new Color(0.5f, 1f, 1f, 1f) : new Color(0.6f, 0.8f, 0.8f, 1f));
            }
            khannUcSpearSetup.SetActive(false);
            if (khannUcSpearSetup.transform.childCount > 0)
            {
                var c0 = khannUcSpearSetup.transform.GetChild(0).gameObject;
                var dad = c0.GetComponent<DeactivateAfterDelay>();
                if (dad != null) dad.enabled = true;
                c0.SetActive(false);
            }
            khannUcSpearSetup.name = "spear";
        }

        if (khannUcSpearSetup != null && AeternalEverwatcherPlugin.transform != null &&
            (left1 == null || left2 == null || right1 == null || right2 == null || left1.transform.parent != AeternalEverwatcherPlugin.transform))
        {
            if (left1 != null) Object.Destroy(left1);
            if (left2 != null) Object.Destroy(left2);
            if (right1 != null) Object.Destroy(right1);
            if (right2 != null) Object.Destroy(right2);

            left1 = Object.Instantiate(khannUcSpearSetup, AeternalEverwatcherPlugin.transform);
            left2 = Object.Instantiate(khannUcSpearSetup, AeternalEverwatcherPlugin.transform);
            right1 = Object.Instantiate(khannUcSpearSetup, AeternalEverwatcherPlugin.transform);
            right2 = Object.Instantiate(khannUcSpearSetup, AeternalEverwatcherPlugin.transform);
            left1.transform.localPosition = new Vector3(0f, 1.74f, 0f);
            left2.transform.localPosition = new Vector3(0f, 1.74f, 0f);
            right1.transform.localPosition = new Vector3(0f, 1.74f, 0f);
            right2.transform.localPosition = new Vector3(0f, 1.74f, 0f);
            right1.transform.localScale = right1.transform.localScale with { x = right1.transform.localScale.x * -1f };
            right2.transform.localScale = right2.transform.localScale with { x = right2.transform.localScale.x * -1f };
            left1.SetActive(false);
            left2.SetActive(false);
            right1.SetActive(false);
            right2.SetActive(false);
            left1.name = "StunLeft1";
            left2.name = "StunLeft2";
            right1.name = "StunRight1";
            right2.name = "StunRight2";
        }
    }

    private static IEnumerator QuadSlashSpears()
    {
        if (khannUcSpearSetup == null)
        {
            yield return WarmupExternalAssetsRoutine();
            EnsureKhannSpearSetupReady();
            if (khannUcSpearSetup == null) yield break;
        }
        var spear1 = Pools.GetSpear();
        if (spear1 == null || AeternalEverwatcherPlugin.transform == null) yield break;
        spear1.transform.SetRotation2D(0f);
        spear1.transform.position = new Vector3(
            AeternalEverwatcherPlugin.transform.position.x - 18f * AeternalEverwatcherPlugin.transform.localScale.x,
            AeternalEverwatcherPlugin.transform.position.y + 1.74f,
            AeternalEverwatcherPlugin.transform.position.z);
        spear1.transform.localScale = spear1.transform.localScale with
        {
            x = AeternalEverwatcherPlugin.transform.localScale.x * 2f
        };
        TriggerSpearEruption(spear1);
        yield return _waitForSeconds1;
        if (spear1 != null)
        {
            if (spear1.transform.childCount > 0)
                spear1.transform.GetChild(0).gameObject.SetActive(false);
            spear1.SetActive(false);
            if (khannUcSpearSetup != null)
                spear1.transform.localScale = khannUcSpearSetup.transform.localScale;
        }
    }

    public static IEnumerator QuadWindSlash()
    {
        if (!AeternalEverwatcherPlugin.quadSlashing && !AeternalEverwatcherPlugin.eigongAirDashing)
        {
            AeternalEverwatcherPlugin.quadSlashing = true;
            var fSlash2Vel = AeternalEverwatcherPlugin.controlFsm.GetFirstActionOfType<SetVelocityByScale>("F Slash 2");
            if (fSlash2Vel != null)
            {
                fSlash2Vel.speed = 0f;
                fSlash2Vel.ySpeed = 0f;
            }
            var bossRb = AeternalEverwatcherPlugin.transform != null
                ? AeternalEverwatcherPlugin.transform.GetComponent<Rigidbody2D>()
                : null;
            if (bossRb != null) bossRb.velocity = Vector2.zero;

            AeternalEverwatcherPlugin.Instance.StartCoroutine(QuadSlashSpears());
            AeternalEverwatcherPlugin.controlFsm.SetState("F Slash Antic");
            AeternalEverwatcherPlugin.controlFsm.Fsm.ManualUpdate = true;
            if (bossRb != null) bossRb.velocity = Vector2.zero;
            yield return _waitForSeconds0_375;
            if (bossRb != null) bossRb.velocity = Vector2.zero;
            AeternalEverwatcherPlugin.Instance.StartCoroutine(SpawnSkProjectile());
            yield return _waitForSeconds0_425;
            var vel1 = AeternalEverwatcherPlugin.controlFsm.GetFirstActionOfType<SetVelocityByScale>("Slash Combo 1");
            if (vel1 != null) vel1.speed = 0f;
            AeternalEverwatcherPlugin.controlFsm.SetState("Slash Combo 1");
            AeternalEverwatcherPlugin.controlFsm.Fsm.ManualUpdate = true;
            if (bossRb != null) bossRb.velocity = Vector2.zero;
            AeternalEverwatcherPlugin.Instance.StartCoroutine(SpawnSkProjectile());
            yield return _waitForSeconds0_2;
            if (bossRb != null) bossRb.velocity = Vector2.zero;
            AeternalEverwatcherPlugin.Instance.StartCoroutine(SpawnSkProjectile());
            yield return _waitForSeconds0_05;
            if (fSlash2Vel != null)
            {
                fSlash2Vel.speed = 0f;
                fSlash2Vel.ySpeed = 0f;
            }
            AeternalEverwatcherPlugin.controlFsm.SetState("F Slash 2");
            AeternalEverwatcherPlugin.controlFsm.Fsm.ManualUpdate = true;
            if (bossRb != null) bossRb.velocity = Vector2.zero;
            yield return _waitForSeconds0_4;
            AeternalEverwatcherPlugin.controlFsm.SetState("Jump Slash New");
            AeternalEverwatcherPlugin.controlFsm.Fsm.ManualUpdate = true;
            if (bossRb != null) bossRb.velocity = Vector2.zero;
            AeternalEverwatcherPlugin.Instance.StartCoroutine(SpawnSkProjectile());
            yield return _waitForSeconds0_2;
            AeternalEverwatcherPlugin.quadSlashing = false;
            AeternalEverwatcherPlugin.controlFsm.Fsm.ManualUpdate = false;
            AeternalEverwatcherPlugin.controlFsm.SetState("Range Check");
        }
    }

    private static IEnumerator PauseCorpseFsm()
    {
        GameObject? corpseGo = null;
        for (int attempt = 0; attempt < 30 && corpseGo == null; attempt++)
        {
            corpseGo = GameObject.Find("Corpse Coral Warrior Grey(Clone)") ?? Helpers.FindSceneObject("Corpse Coral Warrior Grey(Clone)");
            if (corpseGo == null) yield return null;
        }
        if (corpseGo == null) yield break;
        var corpseFsm = corpseGo.GetComponent<PlayMakerFSM>();
        if (corpseFsm == null) yield break;
        corpseFsm.EnsureFsmLoaded();
        var roarAct = corpseFsm.GetFirstActionOfType<StartRoarEmitter>("Roar");
        if (roarAct != null) roarAct.noVisualEffect = true;
        yield return _waitForSeconds1_3;
        if (corpseFsm != null && corpseFsm.Fsm != null) corpseFsm.Fsm.ManualUpdate = true;
        while (AeternalEverwatcherPlugin.inDesperationPhase)
        {
            yield return null;
        }
        if (corpseFsm != null && corpseFsm.Fsm != null) corpseFsm.Fsm.ManualUpdate = false;
    }

    public static IEnumerator DesperationSpears()
    {
        AeternalEverwatcherPlugin.inDesperationPhase = true;
        AeternalEverwatcherPlugin.Log?.LogInfo($"[AeternalEverwatcher] Starting DesperationSpears (length={Settings.DESPERATION_PHASE_LENGTH})...");
        yield return _waitForSeconds2;

        if (khannUcSpearSetup == null)
        {
            yield return WarmupExternalAssetsRoutine();
            EnsureKhannSpearSetupReady();
        }

        var borderLeftHitbox = GameObject.Find("BorderLeftHitbox");
        var borderRightHitbox = GameObject.Find("BorderRightHitbox");
        if (borderLeftHitbox != null && HeroController.instance != null)
            borderLeftHitbox.transform.position = borderLeftHitbox.transform.position with { x = HeroController.instance.transform.position.x - 55.4f };
        if (borderRightHitbox != null && HeroController.instance != null)
            borderRightHitbox.transform.position = borderRightHitbox.transform.position with { x = HeroController.instance.transform.position.x + 35f };

        if (khannUcSpearSetup != null)
        {
            Pools.PrewarmSpears();
        }
        AeternalEverwatcherPlugin.Instance.StartCoroutine(PauseCorpseFsm());
        if (arenaBorderLeft != null && HeroController.instance != null)
            arenaBorderLeft.transform.position = arenaBorderLeft.transform.position with { x = HeroController.instance.transform.position.x + 30f };
        if (arenaBorderRight != null && HeroController.instance != null)
            arenaBorderRight.transform.position = arenaBorderRight.transform.position with { x = HeroController.instance.transform.position.x - 30f };

        for (var i = 0; i < Settings.DESPERATION_PHASE_LENGTH; i++)
        {
            if (khannUcSpearSetup == null || HeroController.instance == null || HeroController.instance.cState.dead) break;
            var spear = Pools.GetSpear();
            var spearLeft = Pools.GetSpear();
            if (spear == null || spearLeft == null) break;
            spear.transform.SetRotation2D(Random.Range(-30, 30));
            spearLeft.transform.SetRotation2D(Random.Range(-30, 30));
            Helpers.SetSpearX(spear, HeroController.instance.transform.position.x + Random.Range(-10, 10) + 11f);
            Helpers.SetSpearX(spearLeft, HeroController.instance.transform.position.x + Random.Range(-10, 10) + 11f);
            spear.transform.position = spear.transform.position with { y = HeroController.instance.transform.position.y };
            spearLeft.transform.position = spearLeft.transform.position with { y = 5f };
            yield return _waitForSeconds0_15;
            if (HeroController.instance == null || HeroController.instance.cState.dead) break;
            TriggerSpearEruption(spear);
            yield return _waitForSeconds0_15;
            if (HeroController.instance == null || HeroController.instance.cState.dead) break;
            TriggerSpearEruption(spearLeft);
        }
        yield return _waitForSeconds1;
        AeternalEverwatcherPlugin.Instance.StartCoroutine(ArenaBorders(false));
        AeternalEverwatcherPlugin.inDesperationPhase = false;

        bool heroAlive = HeroController.instance != null && !HeroController.instance.cState.dead;
        if (heroAlive)
        {
            var savedDel = AeternalEverwatcherPlugin.savedOnDeathDelegate;
            AeternalEverwatcherPlugin.savedOnDeathDelegate = null;
            if (savedDel != null)
            {
                AeternalEverwatcherPlugin.Log?.LogInfo("[AeternalEverwatcher] DesperationSpears survived! Invoking deferred OnDeath listeners now.");
                foreach (var d in savedDel.GetInvocationList())
                {
                    try { d.DynamicInvoke(); }
                    catch (Exception ex) { AeternalEverwatcherPlugin.Log?.LogWarning($"[AeternalEverwatcher] Deferred OnDeath listener warning: {ex.Message}"); }
                }
            }
            else if (AeternalEverwatcherPlugin.deferredTransitionInfo != null && GameManager.instance != null)
            {
                var info = AeternalEverwatcherPlugin.deferredTransitionInfo;
                AeternalEverwatcherPlugin.deferredTransitionInfo = null;
                AeternalEverwatcherPlugin.Log?.LogInfo($"[AeternalEverwatcher] DesperationSpears survived! Executing deferred transition to '{info.SceneName}'.");
                GameManager.instance.BeginSceneTransition(info);
            }
        }
        else
        {
            AeternalEverwatcherPlugin.savedOnDeathDelegate = null;
            AeternalEverwatcherPlugin.deferredTransitionInfo = null;
        }
    }

    private static GameObject arenaBorderLeft = null!;
    private static GameObject arenaBorderRight = null!;
    private static bool _arenaBordersActive;

    internal static void ResetArenaBordersState()
    {
        _arenaBordersActive = false;
    }

    public static IEnumerator ArenaBorders(bool createOrDestroy)
    {
        if (createOrDestroy && _arenaBordersActive && arenaBorderLeft != null && arenaBorderRight != null &&
            left1 != null && left2 != null && right1 != null && right2 != null)
        {
            yield break;
        }
        if (createOrDestroy)
        {
            _arenaBordersActive = true;
        }
        else
        {
            _arenaBordersActive = false;
        }
        if (khannUcSpearSetup == null)
        {
            yield return WarmupExternalAssetsRoutine();
        }
        EnsureKhannSpearSetupReady();
        if (khannUcSpearSetup == null)
        {
            AeternalEverwatcherPlugin.Log?.LogWarning("[AeternalEverwatcher] ArenaBorders: khannUcSpearSetup could not be loaded.");
            yield break;
        }

        if (arenaBorderLeft == null || arenaBorderRight == null)
        {
            if (arenaBorderLeft != null) Object.Destroy(arenaBorderLeft);
            if (arenaBorderRight != null) Object.Destroy(arenaBorderRight);
            arenaBorderLeft = Object.Instantiate(khannUcSpearSetup);
            arenaBorderRight = Object.Instantiate(khannUcSpearSetup);
            arenaBorderLeft.transform.localScale = new Vector3(2f, 3f, -1f);
            arenaBorderRight.transform.localScale = new Vector3(2f, 3f, 1f);
            arenaBorderLeft.name = "ArenaBorderLeft";
            arenaBorderRight.name = "ArenaBorderRight";
        }

        if (createOrDestroy)
        {
            if (arenaBorderLeft == null || arenaBorderRight == null || arenaBorderLeft.transform.childCount == 0 || arenaBorderRight.transform.childCount == 0) yield break;
            arenaBorderLeft.transform.position = new Vector3(23f, 559.29f, 0f);
            arenaBorderRight.transform.position = new Vector3(168.9436f, 559.29f, 2f);
            var spearObjLeft = arenaBorderLeft.transform.GetChild(0);
            var spearObjRight = arenaBorderRight.transform.GetChild(0);
            // Disable DeactivateAfterDelay BEFORE the 1-second wait so the border spears do not auto-deactivate at 0.75s!
            if (spearObjLeft.GetComponent<DeactivateAfterDelay>() != null) spearObjLeft.GetComponent<DeactivateAfterDelay>().enabled = false;
            if (spearObjRight.GetComponent<DeactivateAfterDelay>() != null) spearObjRight.GetComponent<DeactivateAfterDelay>().enabled = false;
            if (spearObjLeft.GetComponent<Animator>() != null)
            {
                spearObjLeft.GetComponent<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
                spearObjLeft.GetComponent<Animator>().enabled = true;
            }
            if (spearObjRight.GetComponent<Animator>() != null)
            {
                spearObjRight.GetComponent<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
                spearObjRight.GetComponent<Animator>().enabled = true;
            }
            arenaBorderLeft.SetActive(true);
            arenaBorderRight.SetActive(true);
            spearObjLeft.gameObject.SetActive(true);
            spearObjRight.gameObject.SetActive(true);
            yield return _waitForSeconds1;
            if (arenaBorderLeft == null || arenaBorderRight == null || arenaBorderLeft.transform.childCount == 0 || arenaBorderRight.transform.childCount == 0) yield break;
            arenaBorderLeft.transform.position = new Vector3(23f, 140f, 0f);
            arenaBorderRight.transform.position = new Vector3(168.9436f, 140f, 2f);
            spearObjLeft = arenaBorderLeft.transform.GetChild(0);
            spearObjRight = arenaBorderRight.transform.GetChild(0);
            if (spearObjLeft.GetComponent<Animator>() != null) spearObjLeft.GetComponent<Animator>().enabled = false;
            if (spearObjLeft.GetComponent<DeactivateAfterDelay>() != null) spearObjLeft.GetComponent<DeactivateAfterDelay>().enabled = false;
            if (spearObjRight.GetComponent<Animator>() != null) spearObjRight.GetComponent<Animator>().enabled = false;
            if (spearObjRight.GetComponent<DeactivateAfterDelay>() != null) spearObjRight.GetComponent<DeactivateAfterDelay>().enabled = false;
            if (spearObjLeft.childCount > 1 && spearObjRight.childCount > 1)
            {
                var l1 = spearObjLeft.GetChild(1);
                var r1 = spearObjRight.GetChild(1);
                if (l1.childCount > 0) l1.GetChild(0).gameObject.SetActive(false);
                if (r1.childCount > 0) r1.GetChild(0).gameObject.SetActive(false);
                if (l1.childCount > 1) l1.GetChild(1).gameObject.SetActive(true);
                if (r1.childCount > 1) r1.GetChild(1).gameObject.SetActive(true);
                if (l1.gameObject.GetComponent<NonBouncer>() == null)
                    l1.gameObject.AddComponent<NonBouncer>();
                if (r1.childCount > 3 && r1.GetChild(3).gameObject.GetComponent<NonBouncer>() == null)
                    r1.GetChild(3).gameObject.AddComponent<NonBouncer>();
                if (l1.childCount > 3 && l1.GetChild(3).gameObject.GetComponent<NonBouncer>() == null)
                    l1.GetChild(3).gameObject.AddComponent<NonBouncer>();
            }
        }
        else
        {
            if (arenaBorderLeft != null && arenaBorderLeft.transform.childCount > 0 && arenaBorderLeft.transform.GetChild(0).GetComponent<Animator>() != null)
                arenaBorderLeft.transform.GetChild(0).GetComponent<Animator>().enabled = true;
            if (arenaBorderRight != null && arenaBorderRight.transform.childCount > 0 && arenaBorderRight.transform.GetChild(0).GetComponent<Animator>() != null)
                arenaBorderRight.transform.GetChild(0).GetComponent<Animator>().enabled = true;
            GameObject.Find("BorderLeftHitbox")?.SetActive(false);
            GameObject.Find("BorderRightHitbox")?.SetActive(false);
        }
    }

    private static GameObject left1 = null!;
    private static GameObject left2 = null!;
    private static GameObject right1 = null!;
    private static GameObject right2 = null!;

    private static float _lastStunSpearsTime = -10f;

    private static void TriggerSpearEruption(GameObject? spearRoot)
    {
        if (spearRoot == null) return;
        RestorePinnedAssetsOnHierarchy(spearRoot);
        if (spearRoot.transform.childCount > 0)
        {
            var c = spearRoot.transform.GetChild(0).gameObject;
            if (c.activeSelf) c.SetActive(false);
            spearRoot.SetActive(true);
            var dad = c.GetComponent<DeactivateAfterDelay>();
            if (dad != null) dad.enabled = true;
            var anim = c.GetComponent<Animator>();
            if (anim != null)
            {
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.enabled = true;
            }
            c.SetActive(true);
            if (anim != null)
            {
                try { anim.Play(0, -1, 0f); anim.Update(0f); } catch { }
            }
        }
        else
        {
            spearRoot.SetActive(true);
        }
    }

    public static IEnumerator StunSpears()
    {
        if (Time.unscaledTime - _lastStunSpearsTime < 0.5f)
        {
            yield break;
        }
        _lastStunSpearsTime = Time.unscaledTime;

        if (khannUcSpearSetup == null)
        {
            yield return WarmupExternalAssetsRoutine();
        }
        EnsureKhannSpearSetupReady();
        if (left1 == null || left2 == null || right1 == null || right2 == null || AeternalEverwatcherPlugin.transform == null)
        {
            AeternalEverwatcherPlugin.Log?.LogWarning("[AeternalEverwatcher] StunSpears: spear instances not ready.");
            yield break;
        }
        left1.transform.localPosition = new Vector3(0f, 1.74f, 0f);
        right1.transform.localPosition = new Vector3(0f, 1.74f, 0f);
        left2.transform.localPosition = new Vector3(0f, 1.74f, 0f);
        right2.transform.localPosition = new Vector3(0f, 1.74f, 0f);
        Helpers.SetSpearX(left2, AeternalEverwatcherPlugin.transform.position.x - 6f * AeternalEverwatcherPlugin.transform.localScale.x);
        Helpers.SetSpearX(right2, AeternalEverwatcherPlugin.transform.position.x + 6f * AeternalEverwatcherPlugin.transform.localScale.x);
        TriggerSpearEruption(left1);
        TriggerSpearEruption(right1);
        AeternalEverwatcherPlugin.Log?.LogInfo($"[AeternalEverwatcher] StunSpears erupted at bossPos={AeternalEverwatcherPlugin.transform.position}, left1World={left1.transform.position}!");
        yield return _waitForSeconds0_15;
        TriggerSpearEruption(left2);
        TriggerSpearEruption(right2);
    }

    public static IEnumerator SandTelegraph(string type)
    {
        if (!Settings.SAND_WAVE_TELEGRAPH) yield break;
        Helpers.EnsureSandEffectsInitialized();
        float z = sandTelegraph != null ? sandTelegraph.transform.position.z : 0f;
        switch (type)
        {
            case "uppercut":
                CreateWave("sandTelegraph", new Vector3(AeternalEverwatcherPlugin.transform.position.x - 15f * AeternalEverwatcherPlugin.transform.localScale.x, SANDBURST_DEFAULT_Y - 4f, z), rotation: false);
                break;
            case "ground":
                yield return _waitForSeconds0_15;
                CreateWave("sandTelegraph", new Vector3(HeroController.instance.transform.position.x, SANDBURST_DEFAULT_Y - 4f, z), rotation: false);
                break;
            case "slam":
                var pos = new Vector3(AeternalEverwatcherPlugin.transform.position.x + 21f * AeternalEverwatcherPlugin.transform.localScale.x, SANDBURST_DEFAULT_Y - 4f, z);
                yield return _waitForSeconds0_3;
                CreateWave("sandTelegraph", pos, rotation: false);
                break;
        }
    }
}
