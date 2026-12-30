using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SilkGoddess.Behaviours;
using UnityEngine;

namespace SilkGoddess;

internal static class AssetManager
{
	private static readonly Dictionary<string, string[]> ScenePrefabs = new Dictionary<string, string[]>
	{
		["Song_25"] = new string[1] { "Song Reed Grand SK" },
		["Dust_Maze_01"] = new string[1] { "Wraith" },
		["Song_Tower_01"] = new string[1] { "Cross Slash" }
	};

	private static readonly Dictionary<string, string[]> BundleAssets = new Dictionary<string, string[]>
	{
		["tk2danimations_assets_areadustmaze"] = new string[1] { "Wraith Anim" },
		["tk2dcollections_assets_areadustmaze"] = new string[1] { "Wraith Cln" },
		["animations_assets_areahangareasong"] = new string[2] { "spell_sphere", "focus_blast_grand_reed" }
	};

	private static List<AssetBundle> _manuallyLoadedBundles = new List<AssetBundle>();

	private static readonly Dictionary<Type, Dictionary<string, UnityEngine.Object>> Assets = new Dictionary<Type, Dictionary<string, UnityEngine.Object>>();

	private static bool _initializing = false;

	internal static bool IsReady { get; private set; } = false;

	internal static string GetAssetRoot(this string assetPath)
	{
		int num = assetPath.LastIndexOf('/');
		string text = ((num >= 0) ? assetPath.Substring(num + 1) : assetPath);
		int num2 = text.LastIndexOf('.');
		if (num2 < 0)
		{
			return text;
		}
		return text.Substring(0, num2);
	}

	internal static IEnumerator Init()
	{
		if (!IsReady && !_initializing)
		{
			_initializing = true;
			yield return AndroidAssetHelper.ExtractScenePrefabs(ScenePrefabs, TryAdd<GameObject>, LoadBundleAssetsFromLoadedBundles);
			ImportLoader.SetupTemplates();
			IsReady = true;
			_initializing = false;
			InternalLogger.Log("[absg] AssetManager.IsReady = true");
		}
	}

	internal static IEnumerator LoadBundleAssets()
	{
		yield return LoadBundleAssetsFromLoadedBundles();
	}

	internal static IEnumerator LoadBundleAssetsFromLoadedBundles()
	{
		List<AssetBundle> activeBundles;
		try
		{
			activeBundles = AssetBundle.GetAllLoadedAssetBundles().ToList();
		}
		catch
		{
			yield break;
		}
		foreach (KeyValuePair<string, string[]> bundleAsset in BundleAssets)
		{
			string[] value = bundleAsset.Value;
			foreach (string targetAssetName in value)
			{
				if (Has(targetAssetName))
				{
					continue;
				}
				foreach (AssetBundle loadedBundle in activeBundles)
				{
					if ((UnityEngine.Object)loadedBundle == (UnityEngine.Object)null)
					{
						continue;
					}
					string[] allAssetNames;
					try
					{
						allAssetNames = loadedBundle.GetAllAssetNames();
					}
					catch
					{
						continue;
					}
					if (allAssetNames == null)
					{
						continue;
					}
					foreach (string text in allAssetNames)
					{
						if (!string.Equals(text.GetAssetRoot(), targetAssetName, StringComparison.OrdinalIgnoreCase))
						{
							continue;
						}
						AssetBundleRequest? loadAssetRequest = null;
						try
						{
							loadAssetRequest = loadedBundle.LoadAssetAsync(text);
						}
						catch
						{
						}
						if (loadAssetRequest == null)
						{
							continue;
						}
						yield return loadAssetRequest;
						UnityEngine.Object asset = loadAssetRequest.asset;
						if (asset != (UnityEngine.Object)null)
						{
							AndroidAssetHelper.PinAsset(asset);
							TryAdd<UnityEngine.Object>(asset);
							RuntimeAnimatorController? val = (RuntimeAnimatorController?)(object)((asset is RuntimeAnimatorController) ? asset : null);
							if (val != null)
							{
								AndroidAssetHelper.CacheAnimator(targetAssetName, val);
							}
							InternalLogger.Log("[absg] Loaded & pinned bundle asset '" + asset.name + "' (as '" + targetAssetName + "') from bundle '" + ((UnityEngine.Object)loadedBundle).name + "'");
							break;
						}
					}
					if (Has(targetAssetName))
					{
						break;
					}
				}
			}
		}
	}

	private static bool Has(string assetName)
	{
		foreach (var (_, dictionary2) in Assets)
		{
			if (dictionary2 != null && dictionary2.TryGetValue(assetName, out var value) && value != (UnityEngine.Object)null)
			{
				return true;
			}
		}
		return false;
	}

	private static void TryAdd<T>(T asset) where T : UnityEngine.Object
	{
		if (!((UnityEngine.Object)asset == (UnityEngine.Object)null))
		{
			string name = ((UnityEngine.Object)asset).name;
			AndroidAssetHelper.PinAsset((UnityEngine.Object)asset);
			Type type = ((object)asset).GetType();
			if (!Assets.TryGetValue(type, out var value) || value == null)
			{
				value = new Dictionary<string, UnityEngine.Object>(StringComparer.OrdinalIgnoreCase);
				Assets[type] = value;
			}
			value[name] = (UnityEngine.Object)asset;
		}
	}

	internal static T? Get<T>(string assetName) where T : UnityEngine.Object
	{
		Type typeFromHandle = typeof(T);
		if (Assets.TryGetValue(typeFromHandle, out var value) && value != null && value.TryGetValue(assetName, out var value2) && value2 != (UnityEngine.Object)null)
		{
			T? val = (T?)(object)((value2 is T) ? value2 : null);
			if (val != null)
			{
				return val;
			}
		}
		foreach (var (c, dictionary2) in Assets)
		{
			if (dictionary2 != null && typeFromHandle.IsAssignableFrom(c) && dictionary2.TryGetValue(assetName, out var value3) && value3 != (UnityEngine.Object)null)
			{
				T? val2 = (T?)(object)((value3 is T) ? value3 : null);
				if (val2 != null)
				{
					return val2;
				}
			}
		}
		return default;
	}

	internal static void UnloadAll()
	{
		foreach (Dictionary<string, UnityEngine.Object> value in Assets.Values)
		{
			foreach (UnityEngine.Object value2 in value.Values)
			{
				if (value2 != (UnityEngine.Object)null)
				{
					UnityEngine.Object.DestroyImmediate(value2);
				}
			}
		}
		Assets.Clear();
		GC.Collect();
	}

	internal static void UnloadManualBundles()
	{
		foreach (AssetBundle manuallyLoadedBundle in _manuallyLoadedBundles)
		{
			if (!((UnityEngine.Object)manuallyLoadedBundle == (UnityEngine.Object)null))
			{
				manuallyLoadedBundle.Unload(true);
			}
		}
		_manuallyLoadedBundles.Clear();
	}
}
