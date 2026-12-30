using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

namespace SilkGoddess;

internal static class AndroidAssetHelper
{
	private static GameObject? _prefabContainer;

	private static readonly Dictionary<string, RuntimeAnimatorController> CachedAnimators = new Dictionary<string, RuntimeAnimatorController>(StringComparer.OrdinalIgnoreCase);

	private static readonly List<AsyncOperationHandle<IAssetBundleResource>> PinnedBundleHandles = new List<AsyncOperationHandle<IAssetBundleResource>>();

	private static readonly HashSet<string> PinnedBundleKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static tk2dSpriteAnimation? _cachedWraithAnim;

	private static tk2dSpriteCollectionData? _cachedWraithCollection;

	private static AudioClip? _cachedStormSound;

	public static bool IsExtractingAnyScene;

	public static string CurrentExtractingSceneName = string.Empty;

	public static bool ShouldSkipLifecycle(Component? instance)
	{
		if (!IsExtractingAnyScene || (UnityEngine.Object)instance == (UnityEngine.Object)null)
		{
			return false;
		}
		try
		{
			Scene scene = instance.gameObject.scene;
			string name = scene.name;
			if (!string.IsNullOrEmpty(name) && string.Equals(name, CurrentExtractingSceneName, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		catch
		{
		}
		return false;
	}

	internal static IEnumerator PinTargetBundlesInAddressables(IEnumerable<string> sceneNames, IEnumerable<string> bundleFragments)
	{
		List<IResourceLocator> list;
		try
		{
			list = Addressables.ResourceLocators.ToList();
		}
		catch
		{
			yield break;
		}
		List<IResourceLocation> list2 = new List<IResourceLocation>();
		List<string> keysToPin = new List<string>();
		IList<IResourceLocation>? list4 = null;
		foreach (IResourceLocator item in list)
		{
			if (item == null)
			{
				continue;
			}
			List<string> list3;
			try
			{
				list3 = item.Keys.OfType<string>().ToList();
			}
			catch
			{
				continue;
			}
			foreach (string sceneName in sceneNames)
			{
				string text = "Scenes/" + sceneName;
				try
				{
					if (!item.Locate((object)text, typeof(SceneInstance), out list4) || list4 == null)
					{
						continue;
					}
					foreach (IResourceLocation item2 in list4)
					{
						if (((item2 != null) ? item2.Dependencies : null) == null)
						{
							continue;
						}
						foreach (IResourceLocation dependency in item2.Dependencies)
						{
							if (dependency == null || list2.Contains(dependency))
							{
								continue;
							}
							string depId = dependency.PrimaryKey ?? dependency.InternalId ?? string.Empty;
							string depFile = System.IO.Path.GetFileName(depId);
							bool matchDep = false;
							foreach (string bf in bundleFragments)
							{
								if (depFile.IndexOf(bf, StringComparison.OrdinalIgnoreCase) >= 0 || depId.IndexOf(bf, StringComparison.OrdinalIgnoreCase) >= 0)
								{
									matchDep = true;
									break;
								}
							}
							if (matchDep)
							{
								list2.Add(dependency);
							}
						}
					}
				}
				catch
				{
				}
			}
			foreach (string item3 in list3)
			{
				if (string.IsNullOrEmpty(item3) || item3.StartsWith("Scenes/", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				foreach (string bundleFragment in bundleFragments)
				{
					if (item3.IndexOf(bundleFragment, StringComparison.OrdinalIgnoreCase) >= 0 && PinnedBundleKeys.Add(item3))
					{
						keysToPin.Add(item3);
					}
				}
			}
		}
		foreach (IResourceLocation item4 in list2)
		{
			string text2 = item4.PrimaryKey ?? item4.InternalId ?? string.Empty;
			if (string.IsNullOrEmpty(text2) || PinnedBundleKeys.Add(text2))
			{
				AsyncOperationHandle<IAssetBundleResource> val = default;
				bool flag = false;
				try
				{
					val = Addressables.LoadAssetAsync<IAssetBundleResource>(item4);
					flag = true;
				}
				catch
				{
				}
				if (flag)
				{
					PinnedBundleHandles.Add(val);
					yield return val;
				}
			}
		}
		foreach (string item5 in keysToPin)
		{
			AsyncOperationHandle<IAssetBundleResource> val2 = default;
			bool flag2 = false;
			try
			{
				val2 = Addressables.LoadAssetAsync<IAssetBundleResource>((object)item5);
				flag2 = true;
			}
			catch
			{
			}
			if (flag2)
			{
				PinnedBundleHandles.Add(val2);
				yield return val2;
			}
		}
	}

	internal static IEnumerator ExtractScenePrefabs(Dictionary<string, string[]> scenePrefabs, Action<GameObject> registerPrefab, Func<IEnumerator>? onSceneLoadedCallback = null)
	{
		EnsureContainer();
		AudioManager.BlockAudioChange = true;
		string[] bundleFragments = new string[9]
		{
			"tk2danimations_assets_areadustmaze",
			"tk2dcollections_assets_areadustmaze",
			"animations_assets_areahangareasong",
			"localpoolprefabs_assets_areahangareasong",
			"sfx_assets_areahangareasong",
			"areadustmaze",
			"song_25",
			"dust_maze_01",
			"song_tower_01"
		};
		yield return PinTargetBundlesInAddressables(scenePrefabs.Keys, bundleFragments);
		foreach (KeyValuePair<string, string[]> scenePrefab in scenePrefabs)
		{
			string sceneName = scenePrefab.Key;
			string[] prefabNames = scenePrefab.Value;
			string text = "Scenes/" + sceneName;
			IsExtractingAnyScene = true;
			CurrentExtractingSceneName = sceneName;
			AsyncOperationHandle<SceneInstance> loadSceneHandle = Addressables.LoadSceneAsync((object)text, (LoadSceneMode)1, false, 100, (SceneReleaseMode)0);
			yield return loadSceneHandle;
			if ((int)loadSceneHandle.Status == 1)
			{
				SceneInstance sceneInstance = loadSceneHandle.Result;
				AsyncOperation val = sceneInstance.ActivateAsync();
				if (val != null)
				{
					yield return val;
				}
				Scene scene = sceneInstance.Scene;
				GameObject[] rootGameObjects = scene.GetRootGameObjects();
				string[] array = prefabNames;
				foreach (string text2 in array)
				{
					GameObject? val2 = FindInRoots(rootGameObjects, text2);
					if ((UnityEngine.Object)val2 != (UnityEngine.Object)null)
					{
						bool activeSelf = val2!.activeSelf;
						GameObject val3 = UnityEngine.Object.Instantiate<GameObject>(val2, _prefabContainer!.transform);
						((UnityEngine.Object)val3).name = text2;
						val3.SetActive(text2 == "Cross Slash" && activeSelf);
						registerPrefab(val3);
						InternalLogger.Log("[absg] Scene '" + sceneName + "' loaded -> cloned '" + text2 + "'");
						CacheLiveComponents(text2, val2, val3);
						val2.SetActive(false);
					}
					else
					{
						InternalLogger.LogError("[absg] ERROR: Prefab '" + text2 + "' not found in scene '" + sceneName + "'!");
					}
				}
				// Hide all root objects in the additive scene before yielding on bundle extraction
				// so nothing in the additive scene renders or runs physics while bundles are inspected!
				foreach (GameObject rootGo in rootGameObjects)
				{
					if ((UnityEngine.Object)rootGo != (UnityEngine.Object)null && rootGo.activeSelf)
					{
						rootGo.SetActive(false);
					}
				}
				if (onSceneLoadedCallback != null)
				{
					yield return onSceneLoadedCallback();
				}
				foreach (GameObject val4 in rootGameObjects)
				{
					if ((UnityEngine.Object)val4 != (UnityEngine.Object)null)
					{
						val4.SetActive(false);
						UnityEngine.Object.Destroy((UnityEngine.Object)val4);
					}
				}
				CurrentExtractingSceneName = string.Empty;
				IsExtractingAnyScene = false;
				if (scene.IsValid() && scene.isLoaded)
				{
					AsyncOperation val5 = SceneManager.UnloadSceneAsync(scene);
					if (val5 != null)
					{
						yield return val5;
					}
				}
				sceneInstance = default;
			}
			else
			{
				CurrentExtractingSceneName = string.Empty;
				IsExtractingAnyScene = false;
				InternalLogger.LogError($"[absg] ERROR: Failed to load scene '{sceneName}': {loadSceneHandle.OperationException}");
			}
		}
		AudioManager.BlockAudioChange = false;
	}

	private static void EnsureContainer()
	{
		if ((UnityEngine.Object)_prefabContainer == (UnityEngine.Object)null)
		{
			_prefabContainer = new GameObject("SilkGoddess_PrefabContainer");
			_prefabContainer.SetActive(false);
			UnityEngine.Object.DontDestroyOnLoad((UnityEngine.Object)_prefabContainer);
		}
	}

	internal static Transform GetContainerTransform()
	{
		EnsureContainer();
		return _prefabContainer!.transform;
	}

	private static GameObject? FindInRoots(GameObject[] roots, string prefabName)
	{
		foreach (GameObject val in roots)
		{
			if ((UnityEngine.Object)val == (UnityEngine.Object)null)
			{
				continue;
			}
			Transform[] componentsInChildren = val.GetComponentsInChildren<Transform>(true);
			foreach (Transform val2 in componentsInChildren)
			{
				if ((UnityEngine.Object)val2 != (UnityEngine.Object)null && ((UnityEngine.Object)val2).name == prefabName)
				{
					return ((Component)val2).gameObject;
				}
			}
		}
		foreach (GameObject val3 in roots)
		{
			if ((UnityEngine.Object)val3 == (UnityEngine.Object)null)
			{
				continue;
			}
			Transform[] componentsInChildren2 = val3.GetComponentsInChildren<Transform>(true);
			foreach (Transform val4 in componentsInChildren2)
			{
				if ((UnityEngine.Object)val4 != (UnityEngine.Object)null && ((UnityEngine.Object)val4).name.StartsWith(prefabName, StringComparison.OrdinalIgnoreCase))
				{
					return ((Component)val4).gameObject;
				}
			}
		}
		return null;
	}

	internal static void PinAsset(UnityEngine.Object? obj)
	{
		if (obj == (UnityEngine.Object)null)
		{
			return;
		}
		try
		{
			obj.hideFlags = (obj.hideFlags | HideFlags.DontUnloadUnusedAsset);
			UnityEngine.Object.DontDestroyOnLoad(obj);
		}
		catch
		{
		}
	}

	private static void CacheLiveComponents(string prefabName, GameObject prefab, GameObject prefabCopy)
	{
		try
		{
			if (prefabName == "Song Reed Grand SK")
			{
				Transform val = prefab.transform.Find("grand_reed_spell_sphere") ?? prefab.GetComponentsInChildren<Transform>(true).FirstOrDefault((Transform t) => ((UnityEngine.Object)t).name == "grand_reed_spell_sphere");
				if ((UnityEngine.Object)val != (UnityEngine.Object)null)
				{
					Animator component = ((Component)val).GetComponent<Animator>();
					if ((UnityEngine.Object)component != (UnityEngine.Object)null && (UnityEngine.Object)component.runtimeAnimatorController != (UnityEngine.Object)null)
					{
						RuntimeAnimatorController runtimeAnimatorController = component.runtimeAnimatorController;
						PinAsset((UnityEngine.Object)runtimeAnimatorController);
						CachedAnimators["spell_sphere"] = runtimeAnimatorController;
						InternalLogger.Log("[absg] Cached & pinned spell_sphere animator: " + ((UnityEngine.Object)runtimeAnimatorController).name);
					}
				}
				Transform val2 = prefab.transform.Find("Focus Blast") ?? prefab.GetComponentsInChildren<Transform>(true).FirstOrDefault((Transform t) => ((UnityEngine.Object)t).name == "Focus Blast");
				if ((UnityEngine.Object)val2 != (UnityEngine.Object)null)
				{
					Animator component2 = ((Component)val2).GetComponent<Animator>();
					if ((UnityEngine.Object)component2 != (UnityEngine.Object)null && (UnityEngine.Object)component2.runtimeAnimatorController != (UnityEngine.Object)null)
					{
						RuntimeAnimatorController runtimeAnimatorController2 = component2.runtimeAnimatorController;
						PinAsset((UnityEngine.Object)runtimeAnimatorController2);
						CachedAnimators["focus_blast_grand_reed"] = runtimeAnimatorController2;
						InternalLogger.Log("[absg] Cached & pinned focus_blast animator: " + ((UnityEngine.Object)runtimeAnimatorController2).name);
					}
				}
				bool isExtractingAnyScene = IsExtractingAnyScene;
				IsExtractingAnyScene = false;
				try
				{
					PlayMakerFSM val3 = FSMUtility.LocateMyFSM(prefab, "Control");
					if (!((UnityEngine.Object)val3 != (UnityEngine.Object)null))
					{
						return;
					}
					val3.EnsureFsmLoaded();
					FsmState? state = val3.GetState("Cast");
					if (state != null)
					{
						state.EnsureStateLoaded();
						AudioPlayerOneShotSingle? val4 = state.GetAction<AudioPlayerOneShotSingle>(3) ?? state.GetFirstActionOfType<AudioPlayerOneShotSingle>();
						object? obj;
						if (val4 == null)
						{
							obj = null;
						}
						else
						{
							FsmObject audioClip = val4.audioClip;
							obj = ((audioClip != null) ? audioClip.Value : null);
						}
						AudioClip? val5 = (AudioClip?)((obj is AudioClip) ? obj : null);
						if (val5 != null && (UnityEngine.Object)val5 != (UnityEngine.Object)null)
						{
							PinAsset((UnityEngine.Object)val5);
							_cachedStormSound = val5;
							InternalLogger.Log("[absg] Cached & pinned stormsound: " + ((UnityEngine.Object)val5).name);
						}
					}
					return;
				}
				finally
				{
					IsExtractingAnyScene = isExtractingAnyScene;
				}
			}
			if (prefabName == "Wraith")
			{
				tk2dSpriteAnimator component3 = prefab.GetComponent<tk2dSpriteAnimator>();
				if ((UnityEngine.Object)component3 != (UnityEngine.Object)null && (UnityEngine.Object)component3.Library != (UnityEngine.Object)null)
				{
					PinAsset((UnityEngine.Object)component3.Library);
					_cachedWraithAnim = component3.Library;
				}
				tk2dSprite component4 = prefab.GetComponent<tk2dSprite>();
				if ((UnityEngine.Object)component4 != (UnityEngine.Object)null && (UnityEngine.Object)((tk2dBaseSprite)component4).collection != (UnityEngine.Object)null)
				{
					PinAsset((UnityEngine.Object)((tk2dBaseSprite)component4).collection);
					_cachedWraithCollection = ((tk2dBaseSprite)component4).collection;
				}
			}
		}
		catch (Exception ex)
		{
			InternalLogger.LogWarn("[absg] CacheLiveComponents warning on '" + prefabName + "': " + ex.Message);
		}
	}

	internal static void CacheAnimator(string name, RuntimeAnimatorController? ctrl)
	{
		if ((UnityEngine.Object)ctrl != (UnityEngine.Object)null)
		{
			PinAsset((UnityEngine.Object)ctrl);
			CachedAnimators[name] = ctrl!;
		}
	}

	internal static RuntimeAnimatorController? GetCachedAnimator(string name)
	{
		if (CachedAnimators.TryGetValue(name, out var value) && (UnityEngine.Object)value != (UnityEngine.Object)null)
		{
			return value;
		}
		return null;
	}

	internal static tk2dSpriteAnimation? GetCachedWraithAnim()
	{
		if (!((UnityEngine.Object)_cachedWraithAnim != (UnityEngine.Object)null))
		{
			return null;
		}
		return _cachedWraithAnim;
	}

	internal static tk2dSpriteCollectionData? GetCachedWraithCollection()
	{
		if (!((UnityEngine.Object)_cachedWraithCollection != (UnityEngine.Object)null))
		{
			return null;
		}
		return _cachedWraithCollection;
	}

	internal static AudioClip? GetCachedStormSound()
	{
		if (!((UnityEngine.Object)_cachedStormSound != (UnityEngine.Object)null))
		{
			return null;
		}
		return _cachedStormSound;
	}
}
