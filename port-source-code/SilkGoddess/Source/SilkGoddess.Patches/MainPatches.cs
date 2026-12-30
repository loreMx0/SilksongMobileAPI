using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using SilkGoddess.Behaviours;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SilkGoddess.Patches;

internal static class MainPatches
{
	private static Harmony? _harmony;

	private static bool _initStarted;

	internal static void Initialize()
	{
		_harmony = PatchHelper.CreateHarmony("MainPatches");
		_initStarted = false;
	}

	internal static void ApplyPatches(Harmony harmony)
	{
		MethodBase original = AccessTools.Method(typeof(GameManager), "Awake", (Type[])null, (Type[])null);
		MethodInfo prefix = AccessTools.Method(typeof(MainPatches), "InitAssetManager", (Type[])null, (Type[])null);
		PatchHelper.AddPatch(harmony, original, prefix);
	}

	internal static void EnsureInitialized(GameManager gm)
	{
		if (!((UnityEngine.Object)gm == (UnityEngine.Object)null))
		{
			if ((UnityEngine.Object)((Component)gm).gameObject.GetComponent<ImportLoader>() == (UnityEngine.Object)null)
			{
				((Component)gm).gameObject.AddComponent<ImportLoader>();
			}
			if (!_initStarted && !AssetManager.IsReady)
			{
				_initStarted = true;
				((MonoBehaviour)gm).StartCoroutine(WaitForMenuTitleAndInitRoutine());
			}
		}
	}

	private static IEnumerator WaitForMenuTitleAndInitRoutine()
	{
		// Strictly wait until Pre_Menu_Intro and Pre_Menu_Loader have completely finished
		// and Menu_Title (or an actual gameplay scene) is loaded and active!
		while (true)
		{
			Scene active = SceneManager.GetActiveScene();
			string scName = active.name ?? string.Empty;
			if (active.IsValid() && active.isLoaded && !string.IsNullOrEmpty(scName) &&
			    !string.Equals(scName, "Pre_Menu_Intro", StringComparison.OrdinalIgnoreCase) &&
			    !string.Equals(scName, "Pre_Menu_Loader", StringComparison.OrdinalIgnoreCase))
			{
				break;
			}
			yield return null;
		}

		// Wait 0.5s after Menu_Title becomes active so Pre_Menu_Loader unload & AssetHelper setup are 100% settled
		float startWait = Time.realtimeSinceStartup;
		while (Time.realtimeSinceStartup - startWait < 0.5f)
		{
			yield return null;
		}

		InternalLogger.Log("[absg] Starting AssetManager.Init() on " + SceneManager.GetActiveScene().name + "...");
		yield return AssetManager.Init();
	}

	private static void InitAssetManager(GameManager __instance)
	{
		EnsureInitialized(__instance);
	}
}
