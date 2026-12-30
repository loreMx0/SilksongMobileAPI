using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UObject = UnityEngine.Object;

#if HAS_ADDRESSABLES_DLL
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.ResourceManagement.Util;
#endif

#if HAS_ASSETHELPERLIB_DLL
using AssetHelperLib;
using AssetHelperLib.BundleTools;
using AssetHelperLib.IO;
using AssetHelperLib.PreloadTable;
using AssetHelperLib.Repacking;
using AssetHelperLib.Util;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
#endif

namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}

#if !HAS_ADDRESSABLES_DLL
// ============================================================================
// Lightweight Addressables & ResourceManagement Compile-Time Shim
// Used ONLY when Unity.Addressables.dll / Unity.ResourceManager.dll are not in
// the local Assemblies/ folder at compile time. At runtime, AssetHelper uses
// cached reflection to invoke the game's real Unity.Addressables assembly.
// ============================================================================
namespace UnityEngine.ResourceManagement.ResourceLocations
{
    public interface IResourceLocation
    {
        string InternalId { get; }
        string ProviderId { get; }
        IList<IResourceLocation> Dependencies { get; }
        int DependencyHashCode { get; }
        bool HasDependencies { get; }
        object Data { get; }
        string PrimaryKey { get; }
        Type ResourceType { get; }
        int Hash(Type resultType);
    }
}

namespace UnityEngine.ResourceManagement.ResourceProviders
{
    public interface IAssetBundleResource
    {
        object GetAssetBundle();
    }

    public struct ProvideHandle
    {
        public UnityEngine.ResourceManagement.ResourceLocations.IResourceLocation Location => null;
        public void GetDependencies(IList<object> list) { }
        public TDepObject GetDependency<TDepObject>(int index) => default;
        public void Complete<T>(T result, bool status, Exception exception) { }
    }

    public abstract class ResourceProviderBase
    {
        public virtual string ProviderId => GetType().FullName;
        public virtual Type GetDefaultType(UnityEngine.ResourceManagement.ResourceLocations.IResourceLocation location) => typeof(object);
        public abstract void Provide(ProvideHandle provideHandle);
    }

    public class AssetBundleRequestOptions
    {
        public string Hash { get; set; } = "";
        public string BundleName { get; set; } = "";
        public long BundleSize { get; set; }
        public uint Crc { get; set; }
        public bool UseCrcForCachedBundle { get; set; }
    }
}

namespace UnityEngine.AddressableAssets.ResourceLocators
{
    public interface IResourceLocator
    {
        string LocatorId { get; }
        IEnumerable<object> Keys { get; }
        IEnumerable<UnityEngine.ResourceManagement.ResourceLocations.IResourceLocation> AllLocations { get; }
        bool Locate(object key, Type type, out IList<UnityEngine.ResourceManagement.ResourceLocations.IResourceLocation> locations);
    }

    public class ContentCatalogDataEntry
    {
        public Type ResourceType { get; set; }
        public string InternalId { get; set; }
        public string ProviderId { get; set; }
        public List<object> Keys { get; set; } = new List<object>();
        public List<object> Dependencies { get; set; } = new List<object>();
        public object Data { get; set; }

        public ContentCatalogDataEntry() { }
        public ContentCatalogDataEntry(Type type, string internalId, string provider, IEnumerable<object> keys, IEnumerable<object> dependencies = null, object extraData = null)
        {
            ResourceType = type;
            InternalId = internalId;
            ProviderId = provider;
            if (keys != null) Keys.AddRange(keys);
            if (dependencies != null) Dependencies.AddRange(dependencies);
            Data = extraData;
        }
    }

    public class ContentCatalogData
    {
        public class Serializer { }
    }
}

namespace UnityEngine.ResourceManagement.Util
{
    public class BinaryStorageBuffer
    {
        public class Writer { }
    }
}

namespace UnityEngine.ResourceManagement.AsyncOperations
{
    public enum AsyncOperationStatus
    {
        None,
        Succeeded,
        Failed
    }

    public struct AsyncOperationHandle<TObject> : IEnumerator
    {
        private object _boxedRealHandle;
        private Func<TObject> _resultGetter;
        private Func<bool> _isDoneGetter;
        private Action _waitForCompletion;
        private Action _release;
        private TObject _directResult;
        private bool _hasDirectResult;
        private bool _yieldedOnce;

        internal AsyncOperationHandle(TObject directResult)
        {
            _boxedRealHandle = null;
            _resultGetter = null;
            _isDoneGetter = null;
            _waitForCompletion = null;
            _release = null;
            _directResult = directResult;
            _hasDirectResult = true;
            _yieldedOnce = false;
        }

        internal AsyncOperationHandle(
            object boxedRealHandle,
            Func<TObject> resultGetter,
            Func<bool> isDoneGetter,
            Action waitForCompletion,
            Action release)
        {
            _boxedRealHandle = boxedRealHandle;
            _resultGetter = resultGetter;
            _isDoneGetter = isDoneGetter;
            _waitForCompletion = waitForCompletion;
            _release = release;
            _directResult = default;
            _hasDirectResult = false;
            _yieldedOnce = false;
        }

        public TObject Result
        {
            get
            {
                if (_hasDirectResult) return _directResult;
                if (_resultGetter != null) return _resultGetter();
                return default;
            }
            internal set
            {
                _directResult = value;
                _hasDirectResult = true;
            }
        }

        public bool IsDone
        {
            get
            {
                if (_hasDirectResult) return true;
                if (_isDoneGetter != null) return _isDoneGetter();
                return true;
            }
        }

        public AsyncOperationStatus Status => IsDone ? AsyncOperationStatus.Succeeded : AsyncOperationStatus.None;

        public Exception OperationException => null;

        public Task<TObject> Task => System.Threading.Tasks.Task.FromResult(Result);

        public TObject WaitForCompletion()
        {
            if (_hasDirectResult) return _directResult;
            try { _waitForCompletion?.Invoke(); } catch { }
            return Result;
        }

        internal void ReleaseInternal()
        {
            try { _release?.Invoke(); } catch { }
        }

        public object Current => null;

        public bool MoveNext()
        {
            if (IsDone) return false;
            if (!_yieldedOnce)
            {
                _yieldedOnce = true;
                return true;
            }
            return !IsDone;
        }

        public void Reset() => _yieldedOnce = false;
    }
}
#endif

#if !HAS_ASSETHELPERLIB_DLL
// ============================================================================
// Lightweight AssetHelperLib Compile-Time Shim (when AssetHelperLib.dll is not
// in the local build folder). At runtime, AssetHelper dynamically resolves
// AssetHelperLib.dll if present in BepInEx/plugins/AssetHelper/.
// ============================================================================
namespace AssetHelperLib.Repacking
{
    public class RepackingContext { }

    public class RepackedBundleData
    {
        public string RepackStrategy { get; set; } = "Stripped";
        public string BundleName { get; set; } = "";
        public string CabName { get; set; } = "";
        public Dictionary<string, string> GameObjectAssets { get; set; } = new Dictionary<string, string>();
        public List<string> NonRepackedAssets { get; set; } = new List<string>();
    }

    public class RepackingParams
    {
        public string SceneBundlePath { get; set; }
        public List<string> ObjectNames { get; set; }
        public string ContainerPrefix { get; set; }
        public string OutBundlePath { get; set; }
        public Action<RepackingContext, RepackedBundleData> LateCallback { get; set; }
    }

    public abstract class SceneRepacker
    {
        public virtual string RepackStrategy => "Stripped";
    }

    public class StrippedSceneRepacker : SceneRepacker
    {
        public StrippedSceneRepacker() { }
    }
}
#endif

namespace Silksong.AssetHelper
{
    using Silksong.AssetHelper.CatalogTools;
    using Silksong.AssetHelper.Core;
    using Silksong.AssetHelper.Dev;
    using Silksong.AssetHelper.Internal;
    using Silksong.AssetHelper.ManagedAssets;
    using Silksong.AssetHelper.Plugin;
    using Silksong.AssetHelper.Plugin.LoadingPage;
    using Silksong.AssetHelper.Plugin.Tasks;
    using UnityEngine.AddressableAssets.ResourceLocators;
    using UnityEngine.ResourceManagement.AsyncOperations;
    using UnityEngine.ResourceManagement.ResourceLocations;
    using UnityEngine.ResourceManagement.ResourceProviders;
    using UnityEngine.ResourceManagement.Util;
    using AssetHelperLib.Repacking;

    /// <summary>
    /// Android HybridCLR port of Silksong.AssetHelper (org.silksong-modding.assethelper).
    /// Provides full API and runtime compatibility for both non-scene and scene assets.
    /// </summary>
    [BepInPlugin(Id, "AssetHelper", "1.3.2.1")]
    public class AssetHelperPlugin : BaseUnityPlugin
    {
        public const string Id = "org.silksong-modding.assethelper";

        public static string Name => "AssetHelper";

        public static string Version => "1.3.2.1";

        internal static ManualLogSource InstanceLogger { get; private set; }

        internal static AssetHelperPlugin Instance { get; private set; }

        public static event Action OnQuitApplication;

        private void Awake()
        {
            Instance = this;
            InstanceLogger = Logger;
            try
            {
                AssetPaths.InitFromPlugin(this);
                InstanceLogger.LogInfo($"Plugin {Name} ({Id}) v{Version} initializing on Android HybridCLR...");
                AssetsToolsPatch.Init();
                BundleMetadata.Setup();
                DebugTools.Init();
                StartupOverrideManager.Hook();
                InstanceLogger.LogInfo($"Plugin {Name} ({Id}) v{Version} has loaded!");
                Silksong.AssetHelper.Android.AndroidSceneAssetRepacker.InstallHarmonyLifecycleGuards(Logger);
            }
            catch (Exception ex)
            {
                Logger.LogError($"AssetHelper Awake failed: {ex}");
            }
        }

        private IEnumerator Start()
        {
            // Give all other plugins a chance to finish their Awake() asset requests
            yield return null;

            try
            {
                AssetRequestAPI.CloseRequestAPI();
            }
            catch (Exception ex)
            {
                InstanceLogger?.LogError($"CloseRequestAPI failed: {ex}");
            }

            // Wait until Unity Addressables has loaded the main catalog, with
            // a hard cap so we cannot hang forever. Uses WaitForSecondsRealtime
            // so the retry cadence is frame-rate independent (~10s max).
            int attempts = 0;
            const int MaxAttempts = 20;
            while (!AddressablesData.TryLoadBundleKeys() && attempts++ < MaxAttempts)
            {
                yield return new WaitForSecondsRealtime(0.5f);
            }
            Silksong.AssetHelper.Android.AndroidSceneAssetRepacker.RegisterInAddressables(this, Logger);
            if (attempts >= MaxAttempts)
            {
                InstanceLogger?.LogWarning(
                    "AddressablesData.TryLoadBundleKeys() did not succeed within timeout. " +
                    "AssetHelper will skip repacking/non-scene registration and rely on direct fallback.");
            }

            // Run the startup catalog & scene-repacking pipeline directly so we never
            // depend on MonoDetour or fragile state-machine hooks on Android HybridCLR
            yield return StartupOverrideManager.RunStartupRoutineInternal();
        }

        private void OnApplicationQuit()
        {
            try
            {
                OnQuitApplication?.Invoke();
            }
            catch (Exception ex)
            {
                InstanceLogger?.LogError($"Error in OnApplicationQuit callback:\n{ex}");
            }
        }
    }

    public static class AssetsToolsPatch
    {
        /// <summary>
        /// Use array pooling to plug a memory leak; this memory leak doesn't happen in modern versions of
        /// .NET with a better garbage collector.
        /// </summary>
        public static void PatchC2C(Action<Stream, Stream, long, int> orig, Stream source, Stream destination, long size, int bufferSize = 81920)
        {
            byte[] buffer = ArrayPool<byte>.Shared.Rent(bufferSize);
            try
            {
                long remaining = size;
                while (remaining > 0)
                {
                    int toRead = (int)Math.Min(buffer.Length, remaining);
                    int read = source.Read(buffer, 0, toRead);
                    if (read <= 0) break;
                    destination.Write(buffer, 0, read);
                    remaining -= read;
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        internal static void Init()
        {
            // No MonoMod.RuntimeDetour hook needed on Android HybridCLR
        }
    }
}

namespace Silksong.AssetHelper.Internal
{
    internal static class AndroidRuntimeBridge
    {
        private static bool _initialized;
        public static Type AddressablesType { get; private set; }
        public static Type AssetBundleType { get; private set; }
        public static Type UnityWebRequestType { get; private set; }

        private static PropertyInfo _propResourceLocators;
        private static PropertyInfo _propRuntimePath;
        private static MethodInfo _miLoadAssetAsyncKey;
        private static MethodInfo _miLoadAssetsAsyncKey;
        private static MethodInfo _miLoadAssetAsyncLoc;
        private static MethodInfo _miReleaseHandle;
        private static MethodInfo _miAddResourceLocator;
        private static MethodInfo _miResolveInternalId;

        private static MethodInfo _miGetAllLoadedAssetBundles;
        private static MethodInfo _miBundleLoadFromFile;
        private static MethodInfo _miBundleLoadAsset;
        private static MethodInfo _miBundleLoadAllAssets;
        private static MethodInfo _miBundleContains;
        private static MethodInfo _miBundleGetAllAssetNames;

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (AddressablesType == null)
                        AddressablesType = asm.GetType("UnityEngine.AddressableAssets.Addressables", false);
                    if (AssetBundleType == null)
                        AssetBundleType = asm.GetType("UnityEngine.AssetBundle", false);
                    if (UnityWebRequestType == null)
                        UnityWebRequestType = asm.GetType("UnityEngine.Networking.UnityWebRequest", false);
                }

                if (AddressablesType != null)
                {
                    _propResourceLocators = AddressablesType.GetProperty("ResourceLocators", BindingFlags.Public | BindingFlags.Static);
                    _propRuntimePath = AddressablesType.GetProperty("RuntimePath", BindingFlags.Public | BindingFlags.Static);
                    _miResolveInternalId = AddressablesType.GetMethod("ResolveInternalId", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);

                    foreach (var m in AddressablesType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    {
                        if (m.Name == "LoadAssetAsync" && m.IsGenericMethodDefinition)
                        {
                            var ps = m.GetParameters();
                            if (ps.Length == 1 && ps[0].ParameterType == typeof(object))
                                _miLoadAssetAsyncKey = m;
                            else if (ps.Length == 1 && ps[0].ParameterType.Name == "IResourceLocation")
                                _miLoadAssetAsyncLoc = m;
                        }
                        else if (m.Name == "LoadAssetsAsync" && m.IsGenericMethodDefinition)
                        {
                            var ps = m.GetParameters();
                            if (ps.Length == 2 && ps[0].ParameterType == typeof(object))
                                _miLoadAssetsAsyncKey = m;
                        }
                        else if (m.Name == "Release" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1)
                        {
                            _miReleaseHandle = m;
                        }
                        else if (m.Name == "AddResourceLocator" && m.GetParameters().Length >= 1)
                        {
                            _miAddResourceLocator = m;
                        }
                    }
                }

                if (AssetBundleType != null)
                {
                    _miGetAllLoadedAssetBundles = AssetBundleType.GetMethod("GetAllLoadedAssetBundles", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                    _miBundleLoadFromFile = AssetBundleType.GetMethod("LoadFromFile", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
                    _miBundleContains = AssetBundleType.GetMethod("Contains", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string) }, null);
                    _miBundleGetAllAssetNames = AssetBundleType.GetMethod("GetAllAssetNames", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                    _miBundleLoadAsset = AssetBundleType.GetMethod("LoadAsset", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string), typeof(Type) }, null);
                    _miBundleLoadAllAssets = AssetBundleType.GetMethod("LoadAllAssets", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(Type) }, null);
                }
            }
            catch (Exception ex)
            {
                AssetHelperPlugin.InstanceLogger?.LogWarning($"AndroidRuntimeBridge init warning: {ex.Message}");
            }
        }

        public static IEnumerable GetResourceLocators()
        {
            EnsureInitialized();
#if HAS_ADDRESSABLES_DLL
            try { return Addressables.ResourceLocators; } catch { }
#endif
            try
            {
                return _propResourceLocators?.GetValue(null) as IEnumerable;
            }
            catch
            {
                return null;
            }
        }

        public static string ResolveAddressablesInternalId(string internalId)
        {
            if (string.IsNullOrEmpty(internalId)) return internalId;
            EnsureInitialized();
#if HAS_ADDRESSABLES_DLL
            try
            {
                string resolved = Addressables.ResolveInternalId(internalId);
                if (!string.IsNullOrEmpty(resolved)) return resolved;
            }
            catch { }
#endif
            try
            {
                if (_miResolveInternalId != null)
                {
                    string resolved = _miResolveInternalId.Invoke(null, new object[] { internalId }) as string;
                    if (!string.IsNullOrEmpty(resolved)) return resolved;
                }
                if (_propRuntimePath != null && internalId.Contains("{UnityEngine.AddressableAssets.Addressables.RuntimePath}"))
                {
                    string rp = _propRuntimePath.GetValue(null) as string ?? Path.Combine(Application.streamingAssetsPath, "aa");
                    return internalId.Replace("{UnityEngine.AddressableAssets.Addressables.RuntimePath}", rp);
                }
            }
            catch { }
            return internalId;
        }

        /// <summary>
        /// Try to find an already-loaded UnityEngine.AssetBundle containing assetName, or load the bundle
        /// via Addressables / file path, and extract the requested asset of type T.
        /// </summary>
        public static T TryLoadAssetDirect<T>(string assetName, string bundleName = null, string sceneName = null, string objPath = null) where T : UObject
        {
            EnsureInitialized();
            try
            {
                // 1. Check all currently loaded AssetBundles in memory first
                if (_miGetAllLoadedAssetBundles != null && !string.IsNullOrEmpty(assetName))
                {
                    var loadedBundles = _miGetAllLoadedAssetBundles.Invoke(null, null) as IEnumerable;
                    if (loadedBundles != null)
                    {
                        foreach (var bundle in loadedBundles)
                        {
                            if (bundle == null) continue;
                            bool contains = false;
                            try
                            {
                                if (_miBundleContains != null)
                                    contains = (bool)_miBundleContains.Invoke(bundle, new object[] { assetName });
                            }
                            catch { }

                            if (contains && _miBundleLoadAsset != null)
                            {
                                var loaded = _miBundleLoadAsset.Invoke(bundle, new object[] { assetName, typeof(T) }) as T;
                                if (loaded != null) return loaded;
                            }
                        }
                    }
                }

                // 2. If bundleName is specified, ensure the bundle and its transitive dependencies are loaded via Addressables
                if (!string.IsNullOrEmpty(bundleName))
                {
                    EnsureBundleAndDepsLoaded(bundleName);

                    if (_miGetAllLoadedAssetBundles != null && !string.IsNullOrEmpty(assetName))
                    {
                        var loadedBundles = _miGetAllLoadedAssetBundles.Invoke(null, null) as IEnumerable;
                        if (loadedBundles != null)
                        {
                            foreach (var bundle in loadedBundles)
                            {
                                if (bundle == null) continue;
                                try
                                {
                                    var loaded = _miBundleLoadAsset?.Invoke(bundle, new object[] { assetName, typeof(T) }) as T;
                                    if (loaded != null) return loaded;
                                }
                                catch { }
                            }
                        }
                    }
                }

                // 3. If this is a scene asset and a repacked scene bundle exists on disk, load from it
                if (!string.IsNullOrEmpty(sceneName) && !string.IsNullOrEmpty(objPath))
                {
                    string repackedPath = Path.Combine(Core.AssetPaths.RepackedSceneBundleDir, sceneName.ToLowerInvariant() + ".bundle");
                    if (File.Exists(repackedPath) && _miBundleLoadFromFile != null)
                    {
                        foreach (var dep in Core.BundleMetadata.DetermineCatalogDeps(sceneName))
                        {
                            EnsureBundleAndDepsLoaded(dep);
                        }

                        object repackedBundle = FindLoadedBundleByFileName(repackedPath) ?? _miBundleLoadFromFile.Invoke(null, new object[] { repackedPath });
                        if (repackedBundle != null)
                        {
                            var go = ExtractGameObjectFromRepackedBundle(repackedBundle, sceneName, objPath);
                            if (go is T typedGo) return typedGo;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AssetHelperPlugin.InstanceLogger?.LogWarning($"TryLoadAssetDirect<{typeof(T).Name}>({assetName}) warning: {ex.Message}");
            }
            return null;
        }

        private static readonly HashSet<string> _loadedBundleKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void EnsureBundleAndDepsLoaded(string bundleName)
        {
            if (string.IsNullOrEmpty(bundleName)) return;
            EnsureInitialized();
            try
            {
                foreach (var dep in Core.BundleMetadata.DetermineTransitiveDeps(bundleName))
                {
                    LoadSingleBundleByKey(dep);
                }
                LoadSingleBundleByKey(bundleName);
            }
            catch { }
        }

        private static void LoadSingleBundleByKey(string bundleName)
        {
            try
            {
                string key = Core.AddressablesData.ToBundleKey(bundleName);
                if (string.IsNullOrEmpty(key) || !_loadedBundleKeys.Add(key)) return;

#if HAS_ADDRESSABLES_DLL
                if (Core.AddressablesData.TryGetLocation(bundleName, out var loc) && loc != null)
                {
                    var op = Addressables.LoadAssetAsync<IAssetBundleResource>(loc);
                    op.WaitForCompletion();
                    return;
                }
#endif
                if (_miLoadAssetAsyncKey != null)
                {
                    Type bundleResourceType = null;
                    foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        bundleResourceType = asm.GetType(
                            "UnityEngine.ResourceManagement.ResourceProviders.IAssetBundleResource", false);
                        if (bundleResourceType != null) break;
                    }

                    var targetType = bundleResourceType ?? typeof(object);
                    var gm = _miLoadAssetAsyncKey.MakeGenericMethod(targetType);
                    var handle = gm.Invoke(null, new object[] { key });
                    if (handle != null)
                    {
                        var waitMethod = handle.GetType().GetMethod("WaitForCompletion", BindingFlags.Public | BindingFlags.Instance);
                        waitMethod?.Invoke(handle, null);
                    }
                }
            }
            catch { }
        }

        private static object FindLoadedBundleByFileName(string bundlePath)
        {
            if (_miGetAllLoadedAssetBundles == null) return null;
            string fileName = Path.GetFileNameWithoutExtension(bundlePath);
            var bundles = _miGetAllLoadedAssetBundles.Invoke(null, null) as IEnumerable;
            if (bundles == null) return null;
            foreach (var b in bundles)
            {
                if (b is UObject uo && uo.name != null && uo.name.IndexOf(fileName, StringComparison.OrdinalIgnoreCase) >= 0)
                    return b;
            }
            return null;
        }

        private static GameObject ExtractGameObjectFromRepackedBundle(object bundle, string sceneName, string objPath)
        {
            if (bundle == null || _miBundleGetAllAssetNames == null || _miBundleLoadAsset == null) return null;
            string[] names = _miBundleGetAllAssetNames.Invoke(bundle, null) as string[];
            if (names == null) return null;

            string normalizedTarget = objPath.Trim('/').ToLowerInvariant();
            foreach (string containerPath in names)
            {
                string lower = containerPath.ToLowerInvariant();
                if (lower.EndsWith("/" + normalizedTarget + ".prefab") || lower == normalizedTarget + ".prefab")
                {
                    return _miBundleLoadAsset.Invoke(bundle, new object[] { containerPath, typeof(GameObject) }) as GameObject;
                }
            }

            // Check if any container asset is an ancestor of objPath
            foreach (string containerPath in names)
            {
                if (!containerPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) continue;
                // Format: assethelper/{sceneName}/{transformPathId}/{ancestorPath}.prefab
                int firstSlash = containerPath.IndexOf('/');
                int secondSlash = firstSlash >= 0 ? containerPath.IndexOf('/', firstSlash + 1) : -1;
                int thirdSlash = secondSlash >= 0 ? containerPath.IndexOf('/', secondSlash + 1) : -1;
                if (thirdSlash < 0) continue;

                string ancestorPath = containerPath.Substring(thirdSlash + 1, containerPath.Length - thirdSlash - 1 - ".prefab".Length);
                if ( normalizedTarget.StartsWith(ancestorPath.ToLowerInvariant() + "/"))
                {
                    string relPath = objPath.Substring(ancestorPath.Length + 1);
                    var rootGo = _miBundleLoadAsset.Invoke(bundle, new object[] { containerPath, typeof(GameObject) }) as GameObject;
                    if (rootGo != null)
                    {
                        var childTr = rootGo.transform.Find(relPath);
                        if (childTr != null) return childTr.gameObject;
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// Ensures a bundle file (which on Android may reside inside jar:file:///.../base.apk!/assets/...)
        /// is available as a readable file on disk for AssetsTools.NET scene repacking.
        /// </summary>
        public static bool EnsureReadableBundleFileOnDisk(string bundlePathOrUrl, string tempOutputFilePath)
        {
            try
            {
                if (string.IsNullOrEmpty(bundlePathOrUrl)) return false;
                if (File.Exists(bundlePathOrUrl))
                {
                    File.Copy(bundlePathOrUrl, tempOutputFilePath, true);
                    return true;
                }

                // Check jar:file:///path/to/base.apk!/assets/... format on Android
                const string jarPrefix = "jar:file://";
                int bangIdx = bundlePathOrUrl.IndexOf("!/", StringComparison.Ordinal);
                if (bundlePathOrUrl.StartsWith(jarPrefix, StringComparison.OrdinalIgnoreCase) && bangIdx > jarPrefix.Length)
                {
                    string apkPath = bundlePathOrUrl.Substring(jarPrefix.Length, bangIdx - jarPrefix.Length);
                    string entryPath = bundlePathOrUrl.Substring(bangIdx + 2).TrimStart('/');
                    if (File.Exists(apkPath))
                    {
                        using var fs = new FileStream(apkPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                        using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
                        var entry = zip.GetEntry(entryPath)
                            ?? zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, entryPath, StringComparison.OrdinalIgnoreCase));
                        if (entry != null)
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(tempOutputFilePath));
                            using var inStream = entry.Open();
                            using var outStream = new FileStream(tempOutputFilePath, FileMode.Create, FileAccess.Write, FileShare.None);
                            inStream.CopyTo(outStream);
                            return true;
                        }
                    }
                }

                // Fallback: Check Application.dataPath as APK zip if it ends with .apk
                string dataPath = Application.dataPath;
                if (!string.IsNullOrEmpty(dataPath) && dataPath.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) && File.Exists(dataPath))
                {
                    int assetsIdx = bundlePathOrUrl.IndexOf("assets/", StringComparison.OrdinalIgnoreCase);
                    if (assetsIdx >= 0)
                    {
                        string entryPath = bundlePathOrUrl.Substring(assetsIdx).Replace('\\', '/');
                        using var fs = new FileStream(dataPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                        using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
                        var entry = zip.GetEntry(entryPath)
                            ?? zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, entryPath, StringComparison.OrdinalIgnoreCase));
                        if (entry != null)
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(tempOutputFilePath));
                            using var inStream = entry.Open();
                            using var outStream = new FileStream(tempOutputFilePath, FileMode.Create, FileAccess.Write, FileShare.None);
                            inStream.CopyTo(outStream);
                            return true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AssetHelperPlugin.InstanceLogger?.LogWarning($"EnsureReadableBundleFileOnDisk failed for '{bundlePathOrUrl}': {ex.Message}");
            }
            return false;
        }
    }

    public static class EnumeratorExtensions
    {
        public static void Consume(this IEnumerator self)
        {
            if (self == null) return;
            while (self.MoveNext()) { }
        }
    }

    public class DelayedAction
    {
        private readonly List<Action> _callbacks = new List<Action>();

        public bool Activated { get; private set; }

        public void Subscribe(Action toInvoke)
        {
            if (toInvoke == null) return;
            if (Activated)
            {
                try { toInvoke(); }
                catch (Exception ex) { AssetHelperPlugin.InstanceLogger?.LogError($"DelayedAction callback failed: {ex}"); }
            }
            else
            {
                _callbacks.Add(toInvoke);
            }
        }

        internal void Activate()
        {
            if (Activated) return;
            Activated = true;
            foreach (var cb in _callbacks)
            {
                try { cb?.Invoke(); }
                catch (Exception ex) { AssetHelperPlugin.InstanceLogger?.LogError($"Error in DelayedAction callback:\n{ex}"); }
            }
            _callbacks.Clear();
        }
    }

    public class CachedObject<T>
    {
        private sealed class SyncHandle : IDisposable
        {
            private readonly CachedObject<T> _owner;
            private bool _disposed;

            public SyncHandle(CachedObject<T> owner)
            {
                _owner = owner;
                AssetHelperPlugin.OnQuitApplication += OnQuit;
            }

            private void OnQuit() => _owner.SaveToDisk();

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                AssetHelperPlugin.OnQuitApplication -= OnQuit;
                _owner.SaveToDisk();
            }
        }

        private readonly string _filePath;
        public T Value { get; private set; }

        private CachedObject(string filePath, T value)
        {
            _filePath = filePath;
            Value = value;
        }

        internal void SaveToDisk()
        {
            // Lightweight no-op or JSON cache write
        }

        public static CachedObject<T> CreateSynced(string filename, Func<T> createDefault, bool mutable, out IDisposable syncHandle)
        {
            string path = Path.Combine(Core.AssetPaths.CacheDirectory, filename ?? "cache.json");
            T val = createDefault != null ? createDefault() : default;
            var obj = new CachedObject<T>(path, val);
            syncHandle = mutable ? new SyncHandle(obj) : null;
            return obj;
        }
    }

    public static class VersionData
    {
        public class Metadata
        {
            public string SilksongVersion { get; set; } = VersionData.SilksongVersion;
            public string PluginVersion { get; set; } = AssetHelperPlugin.Version;
            public string OSFolderName { get; set; } = Core.AssetPaths.OSFolderName;

            public static Metadata CreateNew() => new Metadata();
        }

        public static string SilksongVersion => Application.version ?? "1.0.0";

        public static Version EarliestAcceptableGeneralVersion => new Version(1, 0, 0, 0);

        public static Version EarliestAcceptableSceneRepackVersion => new Version(1, 0, 0, 0);

        public static Version EarliestAcceptableNonSceneCatalogVersion => new Version(1, 0, 0, 0);

        public static bool AllowCachedData(Version earliestAcceptable, string cachedVersionStr)
        {
            if (string.IsNullOrEmpty(cachedVersionStr)) return false;
            if (!Version.TryParse(cachedVersionStr, out var parsed)) return false;
            return parsed >= earliestAcceptable && parsed <= new Version(AssetHelperPlugin.Version);
        }
    }

    internal static class LanguageKeys
    {
        public static string GetLocalized(string key)
        {
            return key switch
            {
                "COMPUTING_BUNDLE_DEPS" => "Computing bundle dependencies...",
                "REPACKING_SCENE" => "Repacking scenes...",
                "BULDING_SCENE" => "Building scene catalog...",
                "BUILDING_SCENE" => "Building scene catalog...",
                "WRITING_SCENE" => "Writing scene catalog...",
                "LOADING_SCENE" => "Loading scene catalog...",
                "BUILDING_NON_SCENE" => "Building non-scene catalog...",
                "LOADING_NON_SCENE" => "Loading non-scene catalog...",
                _ => key ?? "Loading..."
            };
        }
    }
}

namespace Silksong.AssetHelper.Core
{
    using Silksong.AssetHelper.Internal;
    using UnityEngine.AddressableAssets.ResourceLocators;
    using UnityEngine.ResourceManagement.ResourceLocations;
    using UnityEngine.ResourceManagement.ResourceProviders;

    /// <summary>
    /// Static class defining paths used by AssetHelper.
    /// Automatically detects Android APK StreamingAssets ("Android" vs "StandaloneWindows64").
    /// </summary>
    public static class AssetPaths
    {
        private static string _detectedOsFolder;
        private static string _assemblyFolder;

        internal static void InitFromPlugin(BaseUnityPlugin plugin)
        {
            try
            {
                string loc = plugin?.Info?.Location;
                if (string.IsNullOrEmpty(loc))
                    loc = typeof(AssetPaths).Assembly.Location;
                if (!string.IsNullOrEmpty(loc))
                    _assemblyFolder = Path.GetDirectoryName(loc);
            }
            catch { }

            if (string.IsNullOrEmpty(_assemblyFolder))
                _assemblyFolder = Path.Combine(Paths.PluginPath, "AssetHelper");
        }

        internal static void SetDetectedOSFolderName(string folderName)
        {
            if (!string.IsNullOrEmpty(folderName))
                _detectedOsFolder = folderName;
        }

        private static string CreateIfNeeded(string dir)
        {
            try
            {
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
            }
            catch { }
            return dir;
        }

        public static string OSFolderName
        {
            get
            {
                if (!string.IsNullOrEmpty(_detectedOsFolder))
                    return _detectedOsFolder;

                switch (Application.platform)
                {
                    case RuntimePlatform.WindowsPlayer:
                        return "StandaloneWindows64";
                    case RuntimePlatform.OSXPlayer:
                        return "StandaloneOSX";
                    case RuntimePlatform.LinuxPlayer:
                        return "StandaloneLinux64";
                    case RuntimePlatform.Android:
                        return "Android";
                    default:
                        return "Android";
                }
            }
        }

        public static string BundleFolder => Path.Combine(Application.streamingAssetsPath, "aa", OSFolderName);

        public static string GetScenePath(string sceneName)
        {
            if (AddressablesData.TryGetLocationForScene(sceneName, out var loc) && loc != null && !string.IsNullOrEmpty(loc.InternalId))
            {
                string resolved = AndroidRuntimeBridge.ResolveAddressablesInternalId(loc.InternalId);
                if (!string.IsNullOrEmpty(resolved))
                    return resolved;
            }
            return Path.Combine(BundleFolder, "scenes_scenes_scenes", (sceneName ?? "").ToLowerInvariant() + ".bundle");
        }

        public static string CacheDirectory => CreateIfNeeded(Path.Combine(Paths.CachePath, "AssetHelper"));

        public static string RepackedSceneBundleDir => CreateIfNeeded(Path.Combine(CacheDirectory, "repacked_scenes"));

        public static string RepackedSceneBundleMetadataPath => Path.Combine(RepackedSceneBundleDir, "repack_data.json");

        public static string CatalogFolder => CreateIfNeeded(Path.Combine(CacheDirectory, "Catalogs"));

        public static string AssemblyFolder
        {
            get
            {
                if (string.IsNullOrEmpty(_assemblyFolder))
                    InitFromPlugin(AssetHelperPlugin.Instance);
                return _assemblyFolder;
            }
        }
    }

    /// <summary>
    /// Class managing data about the bundles Addressables database.
    /// </summary>
    public static class AddressablesData
    {
        private static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("AssetHelper.AddressablesData");
        private static readonly DelayedAction _afterAddressablesLoaded = new DelayedAction();
        private static readonly Regex BundleSuffixRegex = new Regex(@"_[0-9a-fA-F]{32}\.bundle+$", RegexOptions.Compiled);

        private static Dictionary<string, string> _bundleKeys;
        private static readonly Dictionary<string, List<string>> _catalogTransitiveDeps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        public static IResourceLocator MainLocator { get; private set; }

        public static Dictionary<string, string> BundleKeys => _bundleKeys != null ? new Dictionary<string, string>(_bundleKeys, StringComparer.OrdinalIgnoreCase) : null;

        public static bool IsAddressablesLoaded => _bundleKeys != null;

        public static void InvokeAfterAddressablesLoaded(Action action) => _afterAddressablesLoaded.Subscribe(action);

        internal static bool TryStrip(string key, out string stripped)
        {
            if (!string.IsNullOrEmpty(key) && BundleSuffixRegex.IsMatch(key))
            {
                stripped = BundleSuffixRegex.Replace(key, "");
                return true;
            }
            stripped = key;
            return false;
        }

        public static bool TryGetLocation(string bundleName, out IResourceLocation location)
        {
            location = null;
#if HAS_ADDRESSABLES_DLL
            try
            {
                if (MainLocator == null) return false;
                string key = ToBundleKey(bundleName);
                if (MainLocator.Locate(key, typeof(IAssetBundleResource), out var locs) && locs != null && locs.Count > 0)
                {
                    location = locs[0];
                    return true;
                }
            }
            catch { }
#endif
            return false;
        }

        public static bool TryGetLocationForScene(string sceneName, out IResourceLocation location)
        {
            return TryGetLocation("scenes_scenes_scenes/" + (sceneName ?? "").ToLowerInvariant(), out location);
        }

        public static string ToBundleKey(string bundleName)
        {
            if (string.IsNullOrEmpty(bundleName)) return bundleName;
            if (_bundleKeys == null)
            {
                Log.LogWarning("ToBundleKey called before addressables loaded");
                return bundleName;
            }

            string normalized = bundleName.Replace('\\', '/');
            if (TryStrip(normalized, out string stripped))
                normalized = stripped;
            else if (normalized.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
                normalized = normalized.Substring(0, normalized.Length - ".bundle".Length);

            if (_bundleKeys.TryGetValue(normalized, out string primaryKey))
                return primaryKey;
            if (_bundleKeys.TryGetValue(normalized.ToLowerInvariant(), out primaryKey))
                return primaryKey;

            // Partial suffix match fallback
            foreach (var kvp in _bundleKeys)
            {
                if (string.Equals(kvp.Key, normalized, StringComparison.OrdinalIgnoreCase) ||
                    kvp.Key.EndsWith("/" + normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return kvp.Value;
                }
            }

            return normalized;
        }

        internal static IReadOnlyList<string> GetFastCatalogDeps(string bundleName)
        {
            if (string.IsNullOrEmpty(bundleName)) return Array.Empty<string>();
            string normalized = bundleName.Replace('\\', '/');
            if (TryStrip(normalized, out string s)) normalized = s;
            else if (normalized.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
                normalized = normalized.Substring(0, normalized.Length - ".bundle".Length);

            if (_catalogTransitiveDeps.TryGetValue(normalized, out var deps))
                return deps;
            return Array.Empty<string>();
        }

        internal static bool TryLoadBundleKeys()
        {
            var sw = Stopwatch.StartNew();
            try
            {
#if HAS_ADDRESSABLES_DLL
                MainLocator = Addressables.ResourceLocators?.FirstOrDefault(l => l != null && l.Keys != null && l.Keys.Any());
                if (MainLocator == null)
                {
                    return false;
                }

                // Snapshot keys BEFORE calling .Locate(). Iterating .Keys lazily while
                // Locate() touches the same internal dictionary can deadlock on real
                // Addressables (iterator invalidation). Materialising here is cheap
                // (~8738 string references) and eliminates the problem.
                var allKeys = MainLocator.Keys.OfType<string>().ToList();

                var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                bool detectedOs = false;

                foreach (string key in allKeys)
                {
                    if (TryStrip(key, out string stripped))
                    {
                        dict[stripped] = key;

                        if (!detectedOs && MainLocator.Locate(key, typeof(IAssetBundleResource), out var bundleLocs) && bundleLocs != null && bundleLocs.Count > 0)
                        {
                            string iid = bundleLocs[0]?.InternalId ?? "";
                            if (iid.IndexOf("/Android/", StringComparison.OrdinalIgnoreCase) >= 0 || iid.IndexOf("\\Android\\", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                AssetPaths.SetDetectedOSFolderName("Android");
                                detectedOs = true;
                            }
                            else if (iid.IndexOf("/StandaloneWindows64/", StringComparison.OrdinalIgnoreCase) >= 0 || iid.IndexOf("\\StandaloneWindows64\\", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                AssetPaths.SetDetectedOSFolderName("StandaloneWindows64");
                                detectedOs = true;
                            }
                            else if (iid.IndexOf("/StandaloneLinux64/", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                AssetPaths.SetDetectedOSFolderName("StandaloneLinux64");
                                detectedOs = true;
                            }
                            else if (iid.IndexOf("/StandaloneOSX/", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                AssetPaths.SetDetectedOSFolderName("StandaloneOSX");
                                detectedOs = true;
                            }
                        }
                    }
                }

                // Build dependency graph with a hard time budget so a slow/misbehaving
                // Addressables Locate() cannot freeze the main thread.
                try
                {
                    BuildFastBundleDepsFromCatalog(MainLocator, allKeys);
                }
                catch (Exception depEx)
                {
                    Log.LogWarning($"BuildFastBundleDepsFromCatalog threw: {depEx.Message}");
                }

                sw.Stop();
                if (dict.Count == 0) return false;

                _bundleKeys = dict;
                Log.LogInfo($"Loaded {dict.Count} bundle locations (OSFolder={AssetPaths.OSFolderName}) in {sw.ElapsedMilliseconds} ms");
                _afterAddressablesLoaded.Activate();
                return true;
#else
                var locators = AndroidRuntimeBridge.GetResourceLocators();
                if (locators == null) return false;

                var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var locator in locators)
                {
                    if (locator == null) continue;
                    var keysProp = locator.GetType().GetProperty("Keys", BindingFlags.Public | BindingFlags.Instance);
                    var keys = keysProp?.GetValue(locator) as IEnumerable;
                    if (keys == null) continue;

                    foreach (var kObj in keys)
                    {
                        if (kObj is string key && TryStrip(key, out string stripped))
                        {
                            dict[stripped] = key;
                        }
                    }
                    if (dict.Count > 0) break;
                }

                if (dict.Count == 0) return false;
                sw.Stop();
                _bundleKeys = dict;
                Log.LogInfo($"Loaded {dict.Count} bundle locations via reflection in {sw.ElapsedMilliseconds} ms");
                _afterAddressablesLoaded.Activate();
                return true;
#endif
            }
            catch (Exception ex)
            {
                Log.LogWarning($"TryLoadBundleKeys attempt warning: {ex.Message}");
                return false;
            }
        }

#if HAS_ADDRESSABLES_DLL
        private static void BuildFastBundleDepsFromCatalog(IResourceLocator locator, List<string> allKeysSnapshot)
        {
            try
            {
                _catalogTransitiveDeps.Clear();
                var sw = Stopwatch.StartNew();
                const long MaxBudgetMs = 2000;   // 2-second hard cap
                int scanned = 0;

                foreach (string key in allKeysSnapshot)
                {
                    if (sw.ElapsedMilliseconds > MaxBudgetMs)
                    {
                        Log.LogWarning($"BuildFastBundleDepsFromCatalog: time budget exceeded ({scanned}/{allKeysSnapshot.Count} keys). Dep graph partial.");
                        break;
                    }
                    if (string.IsNullOrEmpty(key)) continue;
                    if (key.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase)) continue;
                    scanned++;

                    try
                    {
                        if (!locator.Locate(key, typeof(object), out var locs) || locs == null) continue;
                        foreach (var loc in locs)
                        {
                            if (loc?.Dependencies == null || loc.Dependencies.Count <= 1) continue;
                            var firstDep = loc.Dependencies[0];
                            if (firstDep == null || string.IsNullOrEmpty(firstDep.PrimaryKey)) continue;
                            if (!TryStrip(firstDep.PrimaryKey, out string primaryBundle)) continue;

                            if (!_catalogTransitiveDeps.TryGetValue(primaryBundle, out var depList))
                            {
                                depList = new List<string>();
                                _catalogTransitiveDeps[primaryBundle] = depList;
                            }

                            for (int i = 1; i < loc.Dependencies.Count; i++)
                            {
                                var dep = loc.Dependencies[i];
                                if (dep == null || string.IsNullOrEmpty(dep.PrimaryKey)) continue;
                                if (TryStrip(dep.PrimaryKey, out string depStripped))
                                {
                                    string withExt = depStripped.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase)
                                        ? depStripped
                                        : depStripped + ".bundle";
                                    if (!string.Equals(depStripped, primaryBundle, StringComparison.OrdinalIgnoreCase) &&
                                        !depList.Contains(withExt, StringComparer.OrdinalIgnoreCase))
                                    {
                                        depList.Add(withExt);
                                    }
                                }
                            }
                        }
                    }
                    catch { }   // per-key catch so one bad key can't kill the whole build
                }

                Log.LogInfo($"BuildFastBundleDepsFromCatalog: {_catalogTransitiveDeps.Count} primary bundles tracked ({scanned} keys scanned in {sw.ElapsedMilliseconds}ms).");
            }
            catch (Exception ex)
            {
                Log.LogWarning($"BuildFastBundleDepsFromCatalog warning: {ex.Message}");
            }
        }
#endif
    }

    /// <summary>
    /// Helpers for determining bundle metadata, using in-memory Addressables catalog graph on Android.
    /// </summary>
    public static class BundleMetadata
    {
        public static Dictionary<string, string> CabLookup { get; private set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        internal static void Setup()
        {
            if (CabLookup == null)
                CabLookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public static List<string> DetermineDirectDeps(string bundleName)
        {
            return DetermineTransitiveDeps(bundleName);
        }

        public static List<string> DetermineTransitiveDeps(string bundleName)
        {
            var fast = AddressablesData.GetFastCatalogDeps(bundleName);
            if (fast != null && fast.Count > 0)
                return fast.ToList();
            return new List<string>();
        }

        public static List<string> DetermineCatalogDeps(string sceneBundle)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(sceneBundle)) return result;

#if HAS_ADDRESSABLES_DLL
            try
            {
                string clean = sceneBundle.Replace(".bundle", "");
                if (!clean.StartsWith("scenes_scenes_scenes/", StringComparison.OrdinalIgnoreCase))
                    clean = "scenes_scenes_scenes/" + clean;
                string sceneName = clean.Substring("scenes_scenes_scenes/".Length);

                var locator = AddressablesData.MainLocator;
                if (locator == null) return result;

                string sceneKey = locator.Keys
                    .OfType<string>()
                    .FirstOrDefault(k => k.StartsWith("Scenes/", StringComparison.OrdinalIgnoreCase) &&
                                         string.Equals(k.Substring("Scenes/".Length), sceneName, StringComparison.OrdinalIgnoreCase));

                if (!string.IsNullOrEmpty(sceneKey) &&
                    locator.Locate(sceneKey, typeof(SceneInstance), out var locs) &&
                    locs != null && locs.Count > 0 && locs[0].Dependencies != null)
                {
                    foreach (var dep in locs[0].Dependencies)
                    {
                        if (dep == null || string.IsNullOrEmpty(dep.PrimaryKey)) continue;
                        AddressablesData.TryStrip(dep.PrimaryKey, out string stripped);
                        if (!string.Equals(stripped, clean, StringComparison.OrdinalIgnoreCase))
                        {
                            result.Add(stripped + ".bundle");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AssetHelperPlugin.InstanceLogger?.LogWarning($"DetermineCatalogDeps({sceneBundle}) warning: {ex.Message}");
            }
#endif
            return result;
        }
    }
}

namespace Silksong.AssetHelper.CatalogTools
{
    using Silksong.AssetHelper.Core;
    using Silksong.AssetHelper.Internal;
    using UnityEngine.AddressableAssets.ResourceLocators;
    using UnityEngine.ResourceManagement.ResourceLocations;
    using UnityEngine.ResourceManagement.ResourceProviders;
    using UnityEngine.ResourceManagement.Util;

    public static class BackgroundSerialize
    {
        // Signature takes System.Object so this compiles against both the shim
        // (where these types are public) and the real Unity.Addressables DLL
        // (where ContentCatalogData.Serializer and BinaryStorageBuffer are internal).
        // The method body is empty; it is never invoked on Android.
        public static IEnumerator<int> SerializeRoutine(
            object serializer,
            object writer,
            object contentCatalogData)
        {
            yield return 1;
        }
    }

    public static class CatalogEntryUtils
    {
        public static ContentCatalogDataEntry CreateBundleEntry(
            string primaryKey,
            string bundlePath,
            string internalBundleName,
            List<string> dependencyKeys,
            string serializedBundlePath = null)
        {
            var opts = new AssetBundleRequestOptions
            {
                BundleName = internalBundleName,
                UseCrcForCachedBundle = true,
                BundleSize = File.Exists(bundlePath) ? new FileInfo(bundlePath).Length : 0L
            };
            return new ContentCatalogDataEntry(
                typeof(IAssetBundleResource),
                serializedBundlePath ?? bundlePath,
                "UnityEngine.ResourceManagement.ResourceProviders.AssetBundleProvider",
                new object[] { primaryKey },
                dependencyKeys?.Cast<object>().ToArray(),
                opts);
        }

        public static ContentCatalogDataEntry CreateAssetEntry(
            string internalId,
            Type assetType,
            List<string> dependencyKeys,
            ref string primaryKey)
        {
            primaryKey = internalId;
            return CreateAssetEntry(internalId, assetType, dependencyKeys, new List<string> { primaryKey });
        }

        public static ContentCatalogDataEntry CreateAssetEntry(
            string internalId,
            Type assetType,
            List<string> dependencyKeys,
            List<string> primaryKeys)
        {
            return new ContentCatalogDataEntry(
                assetType,
                internalId,
                "UnityEngine.ResourceManagement.ResourceProviders.BundledAssetProvider",
                primaryKeys?.Cast<object>().ToArray() ?? Array.Empty<object>(),
                dependencyKeys?.Cast<object>().ToArray(),
                null);
        }

        public static ContentCatalogDataEntry CreateChildGameObjectEntry(
            string parentPrimaryKey,
            string relativePath,
            out string primaryKey)
        {
            int dotIdx = parentPrimaryKey.LastIndexOf('.');
            int slashIdx = parentPrimaryKey.LastIndexOf('/');
            if (dotIdx != -1 && dotIdx > slashIdx)
            {
                primaryKey = parentPrimaryKey.Substring(0, dotIdx) + "/" + relativePath + parentPrimaryKey.Substring(dotIdx);
            }
            else if (parentPrimaryKey.EndsWith("/"))
            {
                primaryKey = parentPrimaryKey + relativePath;
            }
            else
            {
                primaryKey = parentPrimaryKey + "/" + relativePath;
            }
            return CreateChildGameObjectEntry(parentPrimaryKey, relativePath, new List<string> { primaryKey });
        }

        public static ContentCatalogDataEntry CreateChildGameObjectEntry(
            string parentPrimaryKey,
            string relativePath,
            List<string> primaryKeys)
        {
            string internalId = $"{relativePath}/{ChildGameObjectProvider.InternalIdSeparator}/{parentPrimaryKey}";
            return new ContentCatalogDataEntry(
                typeof(GameObject),
                internalId,
                ChildGameObjectProvider.ClassProviderId,
                primaryKeys?.Cast<object>().ToArray() ?? Array.Empty<object>(),
                new object[] { parentPrimaryKey },
                null);
        }

        public static ContentCatalogDataEntry CreateEntryFromLocation(
            IResourceLocation location,
            out string primaryKey)
        {
            primaryKey = "AssetHelper:" + (location?.PrimaryKey ?? "");
            return CreateEntryFromLocation(location, new List<string> { primaryKey });
        }

        public static ContentCatalogDataEntry CreateEntryFromLocation(
            IResourceLocation location,
            List<string> primaryKeys)
        {
            return new ContentCatalogDataEntry(
                location?.ResourceType ?? typeof(object),
                location?.InternalId ?? "",
                location?.ProviderId ?? "",
                primaryKeys?.Cast<object>().ToArray() ?? Array.Empty<object>(),
                null,
                location?.Data);
        }
    }

    public static class CatalogUtils
    {
        public static UnityEngine.Hash128 Hash(byte[] catalogByteArray)
        {
            return UnityEngine.Hash128.Compute(catalogByteArray ?? Array.Empty<byte>());
        }
    }

    /// <summary>
    /// Resource provider that returns a child gameobject of its first dependency.
    /// </summary>
    public class ChildGameObjectProvider : ResourceProviderBase
    {
        public static string ClassProviderId => "Silksong.AssetHelper.CatalogTools.ChildObjectProvider";

        public static string InternalIdSeparator => "AssetHelper-ChildGameObject-Split";

        public override string ProviderId => ClassProviderId;

        public override Type GetDefaultType(IResourceLocation location) => typeof(GameObject);

        public override void Provide(ProvideHandle provideHandle)
        {
            try
            {
                string internalId = provideHandle.Location?.InternalId ?? "";
                string sep = "/" + InternalIdSeparator + "/";
                int idx = internalId.IndexOf(sep, StringComparison.Ordinal);
                string relativePath = idx >= 0 ? internalId.Substring(0, idx) : internalId;

                var parentGo = provideHandle.GetDependency<GameObject>(0);
                if (parentGo != null)
                {
                    var childTr = parentGo.transform.Find(relativePath);
                    if (childTr != null)
                    {
                        provideHandle.Complete(childTr.gameObject, true, null);
                        return;
                    }
                    provideHandle.Complete<GameObject>(null, false, new Exception($"Child '{relativePath}' not found in {parentGo.name}"));
                    return;
                }
                provideHandle.Complete<GameObject>(null, false, new Exception("Parent dependency failed to load or is not a GameObject."));
            }
            catch (Exception ex)
            {
                provideHandle.Complete<GameObject>(null, false, ex);
            }
        }
    }

#if HAS_ADDRESSABLES_DLL
    /// <summary>
    /// Fast in-memory Addressables IResourceLocator for Android HybridCLR.
    /// Resolves requested non-scene and scene assets directly using the base game's
    /// IResourceLocation bundle instances without needing binary catalog serialization.
    /// </summary>
    internal sealed class AndroidInMemoryResourceLocator : IResourceLocator
    {
        private readonly Dictionary<string, List<IResourceLocation>> _locations =
            new Dictionary<string, List<IResourceLocation>>(StringComparer.OrdinalIgnoreCase);

        public string LocatorId { get; }

        public IEnumerable<object> Keys => _locations.Keys.Cast<object>();

        // Required by the real IResourceLocator interface (the compile-time shim
        // didn't declare it). Yields every location registered under every key.
        public IEnumerable<IResourceLocation> AllLocations
        {
            get
            {
                foreach (var list in _locations.Values)
                    foreach (var loc in list)
                        yield return loc;
            }
        }

        public AndroidInMemoryResourceLocator(string locatorId)
        {
            LocatorId = locatorId;
        }

        public void AddLocation(string key, IResourceLocation location)
        {
            if (string.IsNullOrEmpty(key) || location == null) return;
            if (!_locations.TryGetValue(key, out var list))
            {
                list = new List<IResourceLocation>();
                _locations[key] = list;
            }
            if (!list.Contains(location))
                list.Add(location);
        }

        public bool Locate(object key, Type type, out IList<IResourceLocation> locations)
        {
            string keyStr = key as string ?? key?.ToString();
            if (!string.IsNullOrEmpty(keyStr) && _locations.TryGetValue(keyStr, out var found) && found.Count > 0)
            {
                if (type == null || type == typeof(object))
                {
                    locations = found;
                    return true;
                }

                var filtered = found.Where(l => l.ResourceType == null || type.IsAssignableFrom(l.ResourceType) || l.ResourceType.IsAssignableFrom(type)).ToList();
                if (filtered.Count > 0)
                {
                    locations = filtered;
                    return true;
                }

                locations = found;
                return true;
            }

            locations = null;
            return false;
        }
    }

    internal sealed class SimpleResourceLocation : IResourceLocation
    {
        public string InternalId { get; }
        public string ProviderId { get; }
        public IList<IResourceLocation> Dependencies { get; }
        public int DependencyHashCode { get; }
        public bool HasDependencies => Dependencies != null && Dependencies.Count > 0;
        public object Data { get; }
        public string PrimaryKey { get; }
        public Type ResourceType { get; }

        public SimpleResourceLocation(
            string primaryKey,
            string internalId,
            string providerId,
            Type resourceType,
            IList<IResourceLocation> dependencies = null,
            object data = null)
        {
            PrimaryKey = primaryKey;
            InternalId = internalId;
            ProviderId = providerId;
            ResourceType = resourceType ?? typeof(UObject);
            Dependencies = dependencies ?? Array.Empty<IResourceLocation>();
            Data = data;
            DependencyHashCode = ComputeDependencyHash(Dependencies);
        }

        private static int ComputeDependencyHash(IList<IResourceLocation> deps)
        {
            if (deps == null || deps.Count == 0) return 0;
            int h = 17;
            for (int i = 0; i < deps.Count; i++)
            {
                if (deps[i] != null)
                    h = h * 31 + deps[i].Hash(typeof(object));
            }
            return h;
        }

        public int Hash(Type resultType)
        {
            int h = 17;
            h = h * 31 + (InternalId?.GetHashCode() ?? 0);
            h = h * 31 + (ProviderId?.GetHashCode() ?? 0);
            h = h * 31 + (resultType?.GetHashCode() ?? 0);
            h = h * 31 + DependencyHashCode;
            return h;
        }
    }
#endif
}

namespace Silksong.AssetHelper.Dev
{
    using Silksong.AssetHelper.Core;
    using UnityEngine.AddressableAssets.ResourceLocators;

    public static class DebugTools
    {
        public class LoadedBundleNames
        {
            public List<string> VanillaBundleNames;
            public List<string> RepackedSceneBundles;
            public List<string> Unknown;

            public LoadedBundleNames(List<string> vanillaBundleNames, List<string> repackedSceneBundles, List<string> unknown)
            {
                VanillaBundleNames = vanillaBundleNames ?? new List<string>();
                RepackedSceneBundles = repackedSceneBundles ?? new List<string>();
                Unknown = unknown ?? new List<string>();
            }
        }

        public static string DebugDataDir => Path.Combine(AssetPaths.AssemblyFolder, "DebugData");

        internal static void Init() { }

        public static void DumpAddressablesKeys() { }

        public static void DumpAllAssetNames() { }

        public static void DumpAllAddressableAssets() { }

        public static void DumpAllAddressableAssets(IResourceLocator locator, string fileName, bool includeDependencyNames = false) { }

        public static LoadedBundleNames GetLoadedBundleNames()
        {
            return new LoadedBundleNames(new List<string>(), new List<string>(), new List<string>());
        }

        public static void DumpLoadedBundleNames() { }

        public static void DumpGameObjectPaths(string sceneName, bool compressed = true) { }

        public static void SerializeAssetRequest(string filename = "asset_request.json") { }
    }
}

namespace Silksong.AssetHelper.ManagedAssets
{
    using Silksong.AssetHelper.Core;
    using Silksong.AssetHelper.Internal;
    using Silksong.AssetHelper.Plugin;
    using UnityEngine.ResourceManagement.AsyncOperations;
    using UnityEngine.ResourceManagement.ResourceLocations;
    using UnityEngine.ResourceManagement.ResourceProviders;

    /// <summary>
    /// Interface representing an asset (or assets) that can be freely loaded and unloaded.
    /// </summary>
    public interface IManagedAsset
    {
        IEnumerator Load();
        void Unload();
    }

    /// <summary>
    /// Base class for objects that wrap an Addressables key and load the underlying asset.
    /// </summary>
    public abstract class ManagedAssetBase<THandleResult> : IManagedAsset
    {
        private AsyncOperationHandle<THandleResult>? _handle;
        internal THandleResult FallbackLoadedResult;
        internal bool HasFallbackResult;

        public abstract string Identifier { get; }

        public AsyncOperationHandle<THandleResult>? Handle
        {
            get
            {
                if (!_handle.HasValue)
                    throw new InvalidOperationException($"{GetType()} wrapping {Identifier} has not been loaded!");
                return _handle;
            }
        }

        public bool IsLoaded => HasFallbackResult || (_handle.HasValue && _handle.Value.IsDone);

        public bool HasBeenLoaded => HasFallbackResult || _handle.HasValue;

        public AsyncOperationHandle<THandleResult> Load()
        {
            if (!_handle.HasValue)
            {
                _handle = DoLoad();
            }
            return _handle.Value;
        }

        IEnumerator IManagedAsset.Load() => Load();

        protected abstract AsyncOperationHandle<THandleResult> DoLoad();

        public void Unload()
        {
            if (_handle.HasValue)
            {
#if HAS_ADDRESSABLES_DLL
                try { Addressables.Release(_handle.Value); } catch { }
#else
                _handle.Value.ReleaseInternal();
#endif
                _handle = null;
            }
            HasFallbackResult = false;
            FallbackLoadedResult = default;
        }

        internal virtual THandleResult TryResolveFallbackSynchronously() => default;
    }

    /// <summary>
    /// Class which is a wrapper around an Addressables key, which can be freely loaded and unloaded.
    /// </summary>
    public class ManagedAsset<T> : ManagedAssetBase<T> where T : UObject
    {
        internal string SourceAssetName;
        internal string SourceBundleName;
        internal string SourceSceneName;
        internal string SourceObjPath;

        public string Key { get; }

        public override string Identifier => Key;

        public ManagedAsset(string key)
        {
            Key = key;
        }

        public static ManagedAsset<T> FromSceneAsset(string sceneName, string objPath)
        {
            AssetRequestAPI.RequestSceneAsset(sceneName, objPath);
            return new ManagedAsset<T>(CatalogKeys.GetKeyForSceneAsset(sceneName, objPath))
            {
                SourceSceneName = sceneName,
                SourceObjPath = objPath
            };
        }

        public static ManagedAsset<T> FromNonSceneAsset(string assetName, string bundleName = null)
        {
            if (!string.IsNullOrEmpty(bundleName))
            {
                AssetRequestAPI.RequestNonSceneAsset<T>(bundleName, assetName);
            }
            return new ManagedAsset<T>(CatalogKeys.GetKeyForNonSceneAsset(assetName))
            {
                SourceAssetName = assetName,
                SourceBundleName = bundleName
            };
        }

        protected override AsyncOperationHandle<T> DoLoad()
        {
            // Ensure dynamic registration if requested after initial catalog build
            if (!string.IsNullOrEmpty(SourceBundleName) && !string.IsNullOrEmpty(SourceAssetName))
            {
                AssetRequestAPI.EnsureNonSceneAssetRegisteredInMemory(SourceBundleName, SourceAssetName, typeof(T));
            }

#if HAS_ADDRESSABLES_DLL
            try
            {
                return Addressables.LoadAssetAsync<T>(Key);
            }
            catch (Exception ex)
            {
                AssetHelperPlugin.InstanceLogger?.LogWarning($"Addressables.LoadAssetAsync<{typeof(T).Name}>({Key}) fallback triggered: {ex.Message}");
                var direct = TryResolveFallbackSynchronously();
                if (direct != null)
                {
                    HasFallbackResult = true;
                    FallbackLoadedResult = direct;
                }
                return default;
            }
#else
            var direct = TryResolveFallbackSynchronously();
            HasFallbackResult = direct != null;
            FallbackLoadedResult = direct;
            return new AsyncOperationHandle<T>(direct);
#endif
        }

        internal override T TryResolveFallbackSynchronously()
        {
            if (HasFallbackResult && FallbackLoadedResult != null)
                return FallbackLoadedResult;

            var direct = AndroidRuntimeBridge.TryLoadAssetDirect<T>(
                SourceAssetName ?? Key,
                SourceBundleName,
                SourceSceneName,
                SourceObjPath);

            if (direct != null)
            {
                HasFallbackResult = true;
                FallbackLoadedResult = direct;
            }
            return direct;
        }

        public ManagedAsset<T> Clone() => new ManagedAsset<T>(Key)
        {
            SourceAssetName = SourceAssetName,
            SourceBundleName = SourceBundleName,
            SourceSceneName = SourceSceneName,
            SourceObjPath = SourceObjPath
        };
    }

    /// <summary>
    /// Class that wraps the load of a group of addressable assets with the same primary key.
    /// </summary>
    public class ManagedAssetList<T> : ManagedAssetBase<IList<T>> where T : UObject
    {
        public string Key { get; }

        public override string Identifier => Key;

        public ManagedAssetList(string key)
        {
            Key = key;
        }

        public static ManagedAssetList<T> FromSceneAsset(string sceneName, string objPath)
        {
            AssetRequestAPI.RequestSceneAsset(sceneName, objPath);
            return new ManagedAssetList<T>(CatalogKeys.GetKeyForSceneAsset(sceneName, objPath));
        }

        protected override AsyncOperationHandle<IList<T>> DoLoad()
        {
#if HAS_ADDRESSABLES_DLL
            return Addressables.LoadAssetsAsync<T>(Key, null);
#else
            return new AsyncOperationHandle<IList<T>>(new List<T>());
#endif
        }

        public ManagedAssetList<T> Clone() => new ManagedAssetList<T>(Key);
    }

    /// <summary>
    /// Class wrapping an asset bundle that can be loaded by Addressables.
    /// </summary>
    public class ManagedAssetBundle : ManagedAssetBase<IAssetBundleResource>
    {
        public string BundleName { get; }

        public override string Identifier => BundleName;

        public ManagedAssetBundle(string bundleName)
        {
            BundleName = bundleName;
        }

        protected override AsyncOperationHandle<IAssetBundleResource> DoLoad()
        {
#if HAS_ADDRESSABLES_DLL
            return Addressables.LoadAssetAsync<IAssetBundleResource>(AddressablesData.ToBundleKey(BundleName));
#else
            AndroidRuntimeBridge.EnsureBundleAndDepsLoaded(BundleName);
            return new AsyncOperationHandle<IAssetBundleResource>(null);
#endif
        }

        public ManagedAssetBundle Clone() => new ManagedAssetBundle(BundleName);
    }

    /// <summary>
    /// Like ManagedAsset&lt;T&gt;, but based on an IResourceLocation rather than a key.
    /// </summary>
    public class ManagedResourceLocation<T> : IManagedAsset where T : UObject
    {
        private AsyncOperationHandle<T>? _handle;

        public IResourceLocation Location { get; }

        public AsyncOperationHandle<T>? Handle
        {
            get
            {
                if (!_handle.HasValue)
                    throw new InvalidOperationException($"{GetType()} wrapping {Location?.PrimaryKey} has not been loaded!");
                return _handle;
            }
        }

        public bool IsLoaded => _handle.HasValue && _handle.Value.IsDone;

        public bool HasBeenLoaded => _handle.HasValue;

        public ManagedResourceLocation(IResourceLocation location)
        {
            Location = location;
        }

        public AsyncOperationHandle<T> Load()
        {
            if (!_handle.HasValue)
            {
#if HAS_ADDRESSABLES_DLL
                _handle = Addressables.LoadAssetAsync<T>(Location);
#else
                _handle = new AsyncOperationHandle<T>(default);
#endif
            }
            return _handle.Value;
        }

        IEnumerator IManagedAsset.Load() => Load();

        public void Unload()
        {
            if (_handle.HasValue)
            {
#if HAS_ADDRESSABLES_DLL
                try { Addressables.Release(_handle.Value); } catch { }
#else
                _handle.Value.ReleaseInternal();
#endif
                _handle = null;
            }
        }
    }

    /// <summary>
    /// Class representing a collection of Addressable assets of the same type that are typically loaded or managed together.
    /// </summary>
    public class ManagedAssetGroup<T> : IManagedAsset where T : UObject
    {
        public record SceneAssetInfo(string SceneName, string ObjPath);

        public record NonSceneAssetInfo(string BundleName, string AssetName);

        private readonly Dictionary<string, string> _keyLookup;
        private readonly Dictionary<string, AsyncOperationHandle<T>> _handles = new Dictionary<string, AsyncOperationHandle<T>>();
        private bool _loaded;

        public bool HasBeenLoaded => _loaded;

        public bool IsLoaded => _loaded && _handles.Values.All(h => h.IsDone);

        public AsyncOperationHandle<T> this[string name]
        {
            get
            {
                if (!_loaded)
                    throw new InvalidOperationException("Cannot access handles before calling Load()");
                return _handles[name];
            }
        }

        public ManagedAssetGroup(Dictionary<string, string> keyLookup)
        {
            _keyLookup = keyLookup != null ? new Dictionary<string, string>(keyLookup) : new Dictionary<string, string>();
        }

        public static ManagedAssetGroup<T> RequestAndCreate(
            Dictionary<string, SceneAssetInfo> sceneAssets = null,
            Dictionary<string, NonSceneAssetInfo> nonSceneAssets = null)
        {
            var lookup = new Dictionary<string, string>();
            if (sceneAssets != null)
            {
                foreach (var kvp in sceneAssets)
                {
                    AssetRequestAPI.RequestSceneAsset(kvp.Value.SceneName, kvp.Value.ObjPath);
                    lookup[kvp.Key] = CatalogKeys.GetKeyForSceneAsset(kvp.Value.SceneName, kvp.Value.ObjPath);
                }
            }
            if (nonSceneAssets != null)
            {
                foreach (var kvp in nonSceneAssets)
                {
                    AssetRequestAPI.RequestNonSceneAsset<T>(kvp.Value.BundleName, kvp.Value.AssetName);
                    lookup[kvp.Key] = CatalogKeys.GetKeyForNonSceneAsset(kvp.Value.AssetName);
                }
            }
            return new ManagedAssetGroup<T>(lookup);
        }

        public CustomYieldInstruction GetYieldInstruction()
        {
            if (!_loaded)
                throw new InvalidOperationException("Cannot get yield instruction before calling Load()");
            return new WaitUntil(() => IsLoaded);
        }

        public CustomYieldInstruction Load()
        {
            if (!_loaded)
            {
                _loaded = true;
                foreach (var kvp in _keyLookup)
                {
#if HAS_ADDRESSABLES_DLL
                    _handles[kvp.Key] = Addressables.LoadAssetAsync<T>(kvp.Value);
#else
                    var asset = AndroidRuntimeBridge.TryLoadAssetDirect<T>(kvp.Value);
                    _handles[kvp.Key] = new AsyncOperationHandle<T>(asset);
#endif
                }
            }
            return GetYieldInstruction();
        }

        IEnumerator IManagedAsset.Load() => Load();

        public Task GetTask()
        {
            if (!_loaded)
                throw new InvalidOperationException("Cannot get task before calling Load()");
            return Task.WhenAll(_handles.Values.Select(h => h.Task));
        }

        public ManagedAsset<T> GetIndividualAsset(string name)
        {
            return new ManagedAsset<T>(_keyLookup[name]);
        }

        public void Unload()
        {
            if (!_loaded) return;
            foreach (var h in _handles.Values)
            {
#if HAS_ADDRESSABLES_DLL
                try { Addressables.Release(h); } catch { }
#else
                h.ReleaseInternal();
#endif
            }
            _handles.Clear();
            _loaded = false;
        }
    }

    /// <summary>
    /// Extensions for working with instances of ManagedAsset&lt;T&gt;.
    /// </summary>
    public static class ManagedAssetExtensions
    {
        public static T InstantiateAsset<T>(this ManagedAsset<T> asset) where T : UObject
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (!asset.IsLoaded)
            {
                asset.EnsureLoaded();
            }

            T prefab = asset.HasFallbackResult ? asset.FallbackLoadedResult : default;
            if (prefab == null && asset.HasBeenLoaded)
            {
                try { prefab = asset.Handle.Value.Result; } catch { }
            }
            if (prefab == null)
            {
                prefab = asset.TryResolveFallbackSynchronously();
            }
            if (prefab == null)
            {
                throw new InvalidOperationException($"Cannot instantiate asset {asset.Identifier} because it could not be loaded.");
            }
            return UObject.Instantiate(prefab);
        }

        public static T InstantiateAsset<T>(this ManagedAssetGroup<T> asset, string key) where T : UObject
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (!asset.IsLoaded)
                throw new InvalidOperationException("Cannot instantiate asset before loading has finished.");
            return UObject.Instantiate(asset[key].Result);
        }

        public static T InstantiateAsset<T>(this ManagedAssetList<T> asset, Func<T, bool> predicate) where T : UObject
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (!asset.IsLoaded)
            {
                asset.EnsureLoaded();
            }
            var list = asset.Handle.Value.Result;
            if (list != null)
            {
                foreach (var item in list)
                {
                    if (item != null && (predicate == null || predicate(item)))
                        return UObject.Instantiate(item);
                }
            }
            throw new ArgumentException($"No asset in {asset.Key} matched the provided predicate.");
        }

        public static void EnsureLoaded<T>(this ManagedAssetBase<T> asset)
        {
            if (asset == null || asset.IsLoaded) return;
            try
            {
                var handle = asset.Load();
                handle.WaitForCompletion();
                if (handle.Result == null)
                {
                    asset.TryResolveFallbackSynchronously();
                }
            }
            catch (Exception ex)
            {
                AssetHelperPlugin.InstanceLogger?.LogWarning($"Exception while ensuring asset {asset.Identifier} loaded (trying direct fallback):\n{ex.Message}");
                try { asset.TryResolveFallbackSynchronously(); } catch { }
            }
        }

        public static void EnsureLoaded<T>(this ManagedAsset<T> asset) where T : UObject
        {
            EnsureLoaded((ManagedAssetBase<T>)asset);
        }
    }
}

namespace Silksong.AssetHelper.Plugin
{
    using Silksong.AssetHelper.CatalogTools;
    using Silksong.AssetHelper.Core;
    using Silksong.AssetHelper.Internal;
    using Silksong.AssetHelper.Plugin.LoadingPage;
    using Silksong.AssetHelper.Plugin.Tasks;
    using UnityEngine.AddressableAssets.ResourceLocators;
    using UnityEngine.ResourceManagement.ResourceLocations;
    using UnityEngine.ResourceManagement.ResourceProviders;
    using AssetHelperLib.Repacking;

    public static class CatalogKeys
    {
        public static string SceneCatalogId => "AssetHelper-SceneAssets";

        public static string NonSceneCatalogId => "AssetHelper-NonSceneAssets";

        public static string GetKeyForSceneAsset(string sceneName, string objPath)
        {
            return $"{SceneCatalogId}/Assets/{sceneName}/{objPath}";
        }

        public static string GetKeyForNonSceneAsset(string assetName)
        {
            return $"{NonSceneCatalogId}/{assetName}";
        }

        public static string GetKeyForAssetAtTransform(string sceneName, long transformPathId)
        {
            return $"{SceneCatalogId}/RepackedTransforms/{sceneName}/t{transformPathId}.prefab";
        }
    }

    internal sealed class AssetRequest
    {
        public Dictionary<string, HashSet<string>> SceneAssets { get; } =
            new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        public Dictionary<(string BundleName, string AssetName), Type> NonSceneAssets { get; } =
            new Dictionary<(string BundleName, string AssetName), Type>();

        public bool AnyRequestMade => SceneAssets.Count > 0 || NonSceneAssets.Count > 0;
    }

    /// <summary>
    /// API entrypoints for repacked scene and non-scene assets.
    /// </summary>
    public static class AssetRequestAPI
    {
        internal static readonly DelayedAction AfterBundleCreationComplete = new DelayedAction();
        internal static readonly AssetRequest Request = new AssetRequest();
        private static bool _closed;

#if HAS_ADDRESSABLES_DLL
        internal static AndroidInMemoryResourceLocator InMemoryNonSceneLocator;
        internal static AndroidInMemoryResourceLocator InMemorySceneLocator;
#endif

        public static IResourceLocator SceneAssetLocator { get; internal set; }

        public static IResourceLocator NonSceneAssetLocator { get; internal set; }

        public static void InvokeAfterBundleCreation(Action toInvoke)
        {
            AfterBundleCreationComplete.Subscribe(toInvoke);
        }

        internal static void CloseRequestAPI()
        {
            _closed = true;
        }

        public static void RequestSceneAssets(string sceneName, IEnumerable<string> assetPaths)
        {
            if (string.IsNullOrEmpty(sceneName) || assetPaths == null) return;
            if (!Request.SceneAssets.TryGetValue(sceneName, out var set))
            {
                set = new HashSet<string>();
                Request.SceneAssets[sceneName] = set;
            }
            foreach (var p in assetPaths)
            {
                if (!string.IsNullOrEmpty(p))
                    set.Add(p);
            }
        }

        public static void RequestSceneAsset(string sceneName, string assetPath)
        {
            RequestSceneAssets(sceneName, new[] { assetPath });
        }

        public static void RequestSceneAssets(Dictionary<string, List<string>> assetData)
        {
            if (assetData == null) return;
            foreach (var kvp in assetData)
            {
                RequestSceneAssets(kvp.Key, kvp.Value);
            }
        }

        public static void RequestNonSceneAsset<T>(string bundleName, string assetName)
        {
            RequestNonSceneAsset(bundleName, assetName, typeof(T));
        }

        public static void RequestNonSceneAsset(string bundleName, string assetName, Type type)
        {
            if (string.IsNullOrEmpty(bundleName) || string.IsNullOrEmpty(assetName) || type == null) return;
            string cleanBundle = bundleName.Replace('\\', '/');
            if (AddressablesData.TryStrip(cleanBundle, out string s))
                cleanBundle = s;
            else if (cleanBundle.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
                cleanBundle = cleanBundle.Substring(0, cleanBundle.Length - ".bundle".Length);

            Request.NonSceneAssets[(cleanBundle, assetName)] = type;

            if (_closed && AddressablesData.IsAddressablesLoaded)
            {
                EnsureNonSceneAssetRegisteredInMemory(cleanBundle, assetName, type);
            }
        }

        public static void RequestNonSceneAssets<T>(string bundleName, IEnumerable<string> assetNames)
        {
            if (assetNames == null) return;
            foreach (var name in assetNames)
            {
                RequestNonSceneAsset<T>(bundleName, name);
            }
        }

        internal static void EnsureNonSceneAssetRegisteredInMemory(string bundleName, string assetName, Type type)
        {
#if HAS_ADDRESSABLES_DLL
            try
            {
                if (!AddressablesData.IsAddressablesLoaded) return;
                if (InMemoryNonSceneLocator == null)
                {
                    InMemoryNonSceneLocator = new AndroidInMemoryResourceLocator(CatalogKeys.NonSceneCatalogId);
                    Addressables.AddResourceLocator(InMemoryNonSceneLocator);
                    NonSceneAssetLocator = InMemoryNonSceneLocator;
                }

                var bundleDeps = new List<IResourceLocation>();
                if (AddressablesData.TryGetLocation(bundleName, out var mainBundleLoc) && mainBundleLoc != null)
                {
                    bundleDeps.Add(mainBundleLoc);
                }

                foreach (string depName in BundleMetadata.DetermineTransitiveDeps(bundleName))
                {
                    if (AddressablesData.TryGetLocation(depName, out var depLoc) && depLoc != null && !bundleDeps.Contains(depLoc))
                    {
                        bundleDeps.Add(depLoc);
                    }
                }

                if (bundleDeps.Count == 0) return;

                string primaryKey = CatalogKeys.GetKeyForNonSceneAsset(assetName);
                var loc = new SimpleResourceLocation(
                    primaryKey,
                    assetName,
                    "UnityEngine.ResourceManagement.ResourceProviders.BundledAssetProvider",
                    type ?? typeof(UObject),
                    bundleDeps,
                    null);

                InMemoryNonSceneLocator.AddLocation(primaryKey, loc);
                InMemoryNonSceneLocator.AddLocation(assetName, loc);
            }
            catch (Exception ex)
            {
                AssetHelperPlugin.InstanceLogger?.LogWarning($"EnsureNonSceneAssetRegisteredInMemory({bundleName}, {assetName}) warning: {ex.Message}");
            }
#endif
        }
    }

    public abstract class BaseStartupTask
    {
        public abstract IEnumerator Run(ILoadingScreen loadingScreen);
    }

    public class CatalogMetadata
    {
        public VersionData.Metadata Metadata { get; set; } = VersionData.Metadata.CreateNew();
    }

    public class SceneCatalogMetadata : CatalogMetadata { }

    public class NonSceneCatalogMetadata : CatalogMetadata
    {
        public Dictionary<(string, string), Type> CatalogAssets { get; set; } = new Dictionary<(string, string), Type>();
    }

    public class RepackedSceneBundleData
    {
        public VersionData.Metadata Metadata { get; set; } = VersionData.Metadata.CreateNew();
        public string SceneName { get; set; }
        public string BundleHash { get; set; }
        public RepackedBundleData Data { get; set; }
        public SceneCatalogInfo CatalogInfo { get; set; }
    }

    public class CustomCatalogBuilder
    {
        private readonly string _primaryKeyPrefix;
        private readonly List<ContentCatalogDataEntry> _addedEntries = new List<ContentCatalogDataEntry>();

        public CustomCatalogBuilder(string primaryKeyPrefix)
        {
            _primaryKeyPrefix = primaryKeyPrefix;
        }

        public bool TryDeclareBundleDep(string bundleName, out string primaryKey)
        {
            string clean = (bundleName ?? "").ToLowerInvariant().Replace(".bundle", "");
            primaryKey = $"{_primaryKeyPrefix}/DependencyBundles/{clean}";
            return AddressablesData.TryGetLocation(clean, out _);
        }

        public void AddRepackedSceneData(
            string sceneName,
            RepackedBundleData data,
            SceneCatalogInfo catalogInfo,
            string bundlePath,
            string serializedBundlePath = null)
        {
#if HAS_ADDRESSABLES_DLL
            try
            {
                if (AssetRequestAPI.InMemorySceneLocator == null)
                {
                    AssetRequestAPI.InMemorySceneLocator = new AndroidInMemoryResourceLocator(CatalogKeys.SceneCatalogId);
                    Addressables.AddResourceLocator(AssetRequestAPI.InMemorySceneLocator);
                    AssetRequestAPI.SceneAssetLocator = AssetRequestAPI.InMemorySceneLocator;
                }

                // Ensure ChildGameObjectProvider is registered in ResourceManager
                try
                {
                    bool hasProvider = Addressables.ResourceManager.ResourceProviders
                        .Any(p => p != null && p.ProviderId == ChildGameObjectProvider.ClassProviderId);
                    if (!hasProvider)
                    {
                        Addressables.ResourceManager.ResourceProviders.Add(new ChildGameObjectProvider());
                    }
                }
                catch { }

                string sceneBundleKey = $"{_primaryKeyPrefix}/SceneBundles/{sceneName}";
                var opts = new AssetBundleRequestOptions
                {
                    BundleName = data?.BundleName ?? (sceneName + ".bundle"),
                    UseCrcForCachedBundle = true,
                    BundleSize = File.Exists(bundlePath) ? new FileInfo(bundlePath).Length : 0L
                };

                var repackedBundleLoc = new SimpleResourceLocation(
                    sceneBundleKey,
                    bundlePath,
                    "UnityEngine.ResourceManagement.ResourceProviders.AssetBundleProvider",
                    typeof(IAssetBundleResource),
                    Array.Empty<IResourceLocation>(),
                    opts);

                var depLocs = new List<IResourceLocation> { repackedBundleLoc };
                foreach (string dep in BundleMetadata.DetermineCatalogDeps(sceneName))
                {
                    if (AddressablesData.TryGetLocation(dep, out var depLoc) && depLoc != null && !depLocs.Contains(depLoc))
                    {
                        depLocs.Add(depLoc);
                    }
                }

                var transformLocLookup = new Dictionary<long, IResourceLocation>();
                if (catalogInfo?.RootGameObjects != null)
                {
                    foreach (var rootGo in catalogInfo.RootGameObjects)
                    {
                        string pk = CatalogKeys.GetKeyForSceneAsset(sceneName, rootGo.ObjPath);
                        string tk = CatalogKeys.GetKeyForAssetAtTransform(sceneName, rootGo.TransformPathId);
                        var assetLoc = new SimpleResourceLocation(
                            pk,
                            rootGo.ContainerPath,
                            "UnityEngine.ResourceManagement.ResourceProviders.BundledAssetProvider",
                            typeof(GameObject),
                            depLocs,
                            null);

                        AssetRequestAPI.InMemorySceneLocator.AddLocation(pk, assetLoc);
                        AssetRequestAPI.InMemorySceneLocator.AddLocation(tk, assetLoc);
                        transformLocLookup[rootGo.TransformPathId] = assetLoc;
                    }
                }

                if (catalogInfo?.ChildGameObjects != null)
                {
                    foreach (var childGo in catalogInfo.ChildGameObjects)
                    {
                        if (!transformLocLookup.TryGetValue(childGo.AncestorTransformPathId, out var parentLoc))
                            continue;

                        string pk = CatalogKeys.GetKeyForSceneAsset(sceneName, childGo.ObjPath);
                        string tk = CatalogKeys.GetKeyForAssetAtTransform(sceneName, childGo.TransformPathId);
                        string parentTk = CatalogKeys.GetKeyForAssetAtTransform(sceneName, childGo.AncestorTransformPathId);
                        string internalId = $"{childGo.RelativePath}/{ChildGameObjectProvider.InternalIdSeparator}/{parentTk}";

                        var childLoc = new SimpleResourceLocation(
                            pk,
                            internalId,
                            ChildGameObjectProvider.ClassProviderId,
                            typeof(GameObject),
                            new List<IResourceLocation> { parentLoc },
                            null);

                        AssetRequestAPI.InMemorySceneLocator.AddLocation(pk, childLoc);
                        AssetRequestAPI.InMemorySceneLocator.AddLocation(tk, childLoc);
                    }
                }
            }
            catch (Exception ex)
            {
                AssetHelperPlugin.InstanceLogger?.LogWarning($"AddRepackedSceneData({sceneName}) warning: {ex.Message}");
            }
#endif
        }

        public void AddAssets(string bundleName, List<(string assetName, Type type)> assets)
        {
            if (assets == null) return;
            foreach (var item in assets)
            {
                AssetRequestAPI.EnsureNonSceneAssetRegisteredInMemory(bundleName, item.assetName, item.type);
            }
        }

        public void AddCatalogEntry(ContentCatalogDataEntry entry)
        {
            if (entry != null) _addedEntries.Add(entry);
        }

        public IEnumerator<float> BuildRoutine(string catalogId = null)
        {
            yield return 1f;
        }
    }

    public static class StartupOverrideManager
    {
        private static bool _startupRun;
        private static readonly List<BaseStartupTask> _tasks = new List<BaseStartupTask>
        {
            new BundleDepsPrecompute(),
            new SceneRepacking(),
            new NonSceneCatalog()
        };

        internal static void Hook()
        {
            // Startup tasks are driven cleanly from AssetHelperPlugin.Start() on Android HybridCLR
        }

        internal static IEnumerator RunStartupRoutineInternal()
        {
            if (_startupRun) yield break;
            _startupRun = true;

            if (!AssetRequestAPI.Request.AnyRequestMade)
            {
                AssetHelperPlugin.InstanceLogger?.LogInfo("AssetHelper prep complete (no startup requests).");
                AssetRequestAPI.AfterBundleCreationComplete.Activate();
                yield break;
            }

            var screen = new DummyLoadingScreen();
            bool failed = false;

            foreach (var task in _tasks)
            {
                IEnumerator enumerator = null;
                try
                {
                    enumerator = task.Run(screen);
                }
                catch (Exception ex)
                {
                    AssetHelperPlugin.InstanceLogger?.LogError($"Error starting task {task.GetType().Name}:\n{ex}");
                    failed = true;
                }

                while (!failed && enumerator != null)
                {
                    bool hasNext = false;
                    try
                    {
                        hasNext = enumerator.MoveNext();
                    }
                    catch (Exception ex)
                    {
                        AssetHelperPlugin.InstanceLogger?.LogError($"Error during startup task of type {task.GetType()}:\n{ex}");
                        failed = true;
                        break;
                    }
                    if (!hasNext) break;
                    yield return enumerator.Current;
                }
            }

            if (!failed)
            {
                AssetHelperPlugin.InstanceLogger?.LogInfo("AssetHelper prep complete!");
            }
            else
            {
                AssetHelperPlugin.InstanceLogger?.LogWarning("An error occurred during startup, using direct fallback where needed.");
            }

            // Always activate callbacks so mods waiting on InvokeAfterBundleCreation proceed
            AssetRequestAPI.AfterBundleCreationComplete.Activate();
        }
    }
}

namespace Silksong.AssetHelper.Plugin.LoadingPage
{
    public interface ILoadingScreen
    {
        void SetText(string text);
        void SetSubtext(string text);
        void SetProgress(float progress);
        void SetVisible(bool visible);
    }

    internal sealed class DummyLoadingScreen : ILoadingScreen
    {
        public void SetText(string text) { }
        public void SetSubtext(string text) { }
        public void SetProgress(float progress) { }
        public void SetVisible(bool visible) { }
    }

    public class MemoryWatcher : MonoBehaviour { }
}

namespace Silksong.AssetHelper.Plugin.Tasks
{
    using Silksong.AssetHelper.CatalogTools;
    using Silksong.AssetHelper.Core;
    using Silksong.AssetHelper.Internal;
    using Silksong.AssetHelper.Plugin.LoadingPage;
    using AssetHelperLib.Repacking;

    public class BundleDepsPrecompute : BaseStartupTask
    {
        public override IEnumerator Run(ILoadingScreen loadingScreen)
        {
            // Bundle dependencies are already computed in-memory during AddressablesData.TryLoadBundleKeys()
            yield break;
        }
    }

    public class NonSceneCatalog : BaseStartupTask
    {
        public override IEnumerator Run(ILoadingScreen loadingScreen)
        {
            if (AssetRequestAPI.Request.NonSceneAssets.Count == 0)
                yield break;

            loadingScreen?.SetText(LanguageKeys.GetLocalized("BUILDING_NON_SCENE"));
            yield return null;

            int count = 0;
            foreach (var kvp in AssetRequestAPI.Request.NonSceneAssets)
            {
                AssetRequestAPI.EnsureNonSceneAssetRegisteredInMemory(
                    kvp.Key.BundleName,
                    kvp.Key.AssetName,
                    kvp.Value);
                count++;
            }

            AssetHelperPlugin.InstanceLogger?.LogInfo($"Registered {count} non-scene asset(s) in Android in-memory Addressables locator.");
        }
    }

    public class SceneCatalogInfo
    {
        public record GameObjectInfo(string ObjPath, string ContainerPath, long TransformPathId);

        public record ChildGameObjectInfo(
            string ObjPath,
            long TransformPathId,
            string AncestorObjPath,
            string RelativePath,
            long AncestorTransformPathId);

        public List<GameObjectInfo> RootGameObjects { get; set; } = new List<GameObjectInfo>();

        public List<ChildGameObjectInfo> ChildGameObjects { get; set; } = new List<ChildGameObjectInfo>();

        public HashSet<string> LoadableAssets
        {
            get
            {
                var set = new HashSet<string>();
                if (RootGameObjects != null)
                {
                    foreach (var r in RootGameObjects)
                        if (r?.ObjPath != null) set.Add(r.ObjPath);
                }
                if (ChildGameObjects != null)
                {
                    foreach (var c in ChildGameObjects)
                        if (c?.ObjPath != null) set.Add(c.ObjPath);
                }
                return set;
            }
        }
    }

    public class SceneRepacking : BaseStartupTask
    {
        public static Dictionary<string, List<List<long>>> BuildTransformSequences(
            RepackingContext ctx,
            RepackedBundleData outData,
            HashSet<string> requestedObjects)
        {
            var result = new Dictionary<string, List<List<long>>>();
#if HAS_ASSETHELPERLIB_DLL
            try
            {
                if (ctx == null || requestedObjects == null) return result;
                var lookup = ctx.GameObjLookup ?? GameObjectLookup.CreateFromFile(ctx.SceneAssetsManager, ctx.MainAssetsFileInstance);
                if (lookup == null) return result;

                var allPaths = new HashSet<string>(requestedObjects);
                if (outData?.GameObjectAssets?.Values != null)
                {
                    foreach (string rootPath in outData.GameObjectAssets.Values)
                    {
                        if (!string.IsNullOrEmpty(rootPath))
                            allPaths.Add(rootPath);
                    }
                }

                foreach (string objPath in allPaths)
                {
                    if (!lookup.TryLookupName(objPath, out var infos) || infos == null)
                        continue;

                    var seqList = new List<List<long>>();
                    foreach (var info in infos)
                    {
                        var seq = new List<long> { info.TransformPathId };
                        var cur = info;
                        while (cur.ParentPathId != 0)
                        {
                            cur = lookup.LookupTransform(cur.ParentPathId);
                            seq.Add(cur.TransformPathId);
                        }
                        seqList.Add(seq);
                    }
                    result[objPath] = seqList;
                }
            }
            catch (Exception ex)
            {
                AssetHelperPlugin.InstanceLogger?.LogWarning($"BuildTransformSequences warning: {ex.Message}");
            }
#endif
            return result;
        }

        public static bool MetadataMismatch(string sceneName, RepackedSceneBundleData data)
        {
            if (data?.Metadata == null) return true;
            if (data.Metadata.SilksongVersion != VersionData.SilksongVersion) return true;
            if (!VersionData.AllowCachedData(VersionData.EarliestAcceptableSceneRepackVersion, data.Metadata.PluginVersion))
                return true;
            return false;
        }

        public static bool CanLoadAll(SceneCatalogInfo catalogInfo, string sceneName)
        {
            if (catalogInfo == null) return false;
            if (!AssetRequestAPI.Request.SceneAssets.TryGetValue(sceneName, out var reqs))
                return true;
            var loadable = catalogInfo.LoadableAssets;
            return reqs.All(r => loadable.Contains(r));
        }

        public override IEnumerator Run(ILoadingScreen loadingScreen)
        {
            if (AssetRequestAPI.Request.SceneAssets.Count == 0)
            {
                AssetHelperPlugin.InstanceLogger?.LogInfo("Not running scene repack operation: no scenes in request");
                yield break;
            }

            loadingScreen?.SetText(LanguageKeys.GetLocalized("REPACKING_SCENE"));
            yield return null;

#if HAS_ASSETHELPERLIB_DLL
            var cbr = new CustomCatalogBuilder(CatalogKeys.SceneCatalogId);
            var repacker = new StrippedSceneRepacker();

            foreach (var kvp in AssetRequestAPI.Request.SceneAssets)
            {
                string sceneName = kvp.Key;
                HashSet<string> requestedObjects = kvp.Value;
                if (requestedObjects == null || requestedObjects.Count == 0) continue;

                string outBundlePath = Path.Combine(AssetPaths.RepackedSceneBundleDir, sceneName.ToLowerInvariant() + ".bundle");
                string tempInputPath = Path.Combine(AssetPaths.CacheDirectory, $"temp_{sceneName.ToLowerInvariant()}.bundle");

                try
                {
                    string sourceSceneBundle = AssetPaths.GetScenePath(sceneName);
                    string readableSceneBundlePath = sourceSceneBundle;

                    if (!File.Exists(readableSceneBundlePath))
                    {
                        if (AndroidRuntimeBridge.EnsureReadableBundleFileOnDisk(sourceSceneBundle, tempInputPath))
                        {
                            readableSceneBundlePath = tempInputPath;
                        }
                    }

                    if (File.Exists(readableSceneBundlePath))
                    {
                        var sw = Stopwatch.StartNew();
                        Dictionary<string, List<List<long>>> transformSeqs = null;
                        string containerPrefix = "AssetHelper/" + sceneName;

                        var rParams = new RepackingParams
                        {
                            SceneBundlePath = readableSceneBundlePath,
                            ObjectNames = requestedObjects.ToList(),
                            ContainerPrefix = containerPrefix,
                            OutBundlePath = outBundlePath,
                            LateCallback = (ctx, data) =>
                            {
                                transformSeqs = BuildTransformSequences(ctx, data, requestedObjects);
                            }
                        };

                        RepackedBundleData repackedData = repacker.Repack(rParams);
                        sw.Stop();

                        var catInfo = BuildSceneCatalogInfo(repackedData, transformSeqs, containerPrefix);
                        cbr.AddRepackedSceneData(sceneName, repackedData, catInfo, outBundlePath);
                        AssetHelperPlugin.InstanceLogger?.LogInfo($"Repacked scene '{sceneName}' ({requestedObjects.Count} object(s)) in {sw.ElapsedMilliseconds} ms");
                    }
                    else
                    {
                        AssetHelperPlugin.InstanceLogger?.LogWarning($"Could not locate readable scene bundle for '{sceneName}' at '{sourceSceneBundle}'.");
                    }
                }
                catch (Exception ex)
                {
                    AssetHelperPlugin.InstanceLogger?.LogError($"Scene repacking failed for '{sceneName}':\n{ex}");
                }
                finally
                {
                    try { if (File.Exists(tempInputPath)) File.Delete(tempInputPath); } catch { }
                }

                yield return null;
            }
#else
            AssetHelperPlugin.InstanceLogger?.LogWarning("Scene assets were requested, but AssetHelper was compiled without AssetHelperLib.dll/AssetsTools.NET.dll.");
#endif
        }

#if HAS_ASSETHELPERLIB_DLL
        private static SceneCatalogInfo BuildSceneCatalogInfo(
            RepackedBundleData data,
            Dictionary<string, List<List<long>>> transformSeqs,
            string containerPrefix)
        {
            var info = new SceneCatalogInfo();
            if (data?.GameObjectAssets == null || transformSeqs == null) return info;

            var rootTransformPathIds = new Dictionary<long, string>();
            var rootObjectPaths = data.GameObjectAssets.Values.Distinct().ToHashSet();

            foreach (string rootGo in rootObjectPaths)
            {
                if (!transformSeqs.TryGetValue(rootGo, out var seqs)) continue;
                foreach (var seq in seqs)
                {
                    if (seq == null || seq.Count == 0) continue;
                    long transformId = seq[0];
                    string prefix = $"{containerPrefix}/{transformId}";
                    var match = data.GameObjectAssets.FirstOrDefault(
                        kv => kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && kv.Value == rootGo);
                    if (!string.IsNullOrEmpty(match.Key))
                    {
                        info.RootGameObjects.Add(new SceneCatalogInfo.GameObjectInfo(rootGo, match.Key, transformId));
                        rootTransformPathIds[transformId] = rootGo;
                    }
                }
            }

            foreach (var kvp in transformSeqs)
            {
                string objPath = kvp.Key;
                if (rootObjectPaths.Contains(objPath)) continue;

                foreach (var seq in kvp.Value)
                {
                    if (seq == null || seq.Count == 0) continue;
                    long transformId = seq[0];
                    long ancestorTransformId = seq.FirstOrDefault(id => rootTransformPathIds.ContainsKey(id));
                    if (ancestorTransformId == 0) continue;

                    string ancestorObjPath = rootTransformPathIds[ancestorTransformId];
                    if (objPath.StartsWith(ancestorObjPath + "/", StringComparison.Ordinal))
                    {
                        string relPath = objPath.Substring(ancestorObjPath.Length + 1);
                        info.ChildGameObjects.Add(new SceneCatalogInfo.ChildGameObjectInfo(
                            objPath,
                            transformId,
                            ancestorObjPath,
                            relPath,
                            ancestorTransformId));
                    }
                }
            }

            return info;
        }
#endif
    }
}
