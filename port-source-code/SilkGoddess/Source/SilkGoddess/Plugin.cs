using System;
using BepInEx;
using HarmonyLib;
using SilkGoddess.Patches;
using UnityEngine;

namespace SilkGoddess;

[BepInPlugin("SilkGoddess", "SilkGoddess", "1.1.3")]
public class Plugin : BaseUnityPlugin
{
	private static Harmony? _harmony;

	private void Awake()
	{
		InternalLogger.Logger = this.Logger;
		InternalLogger.Log("Plugin SilkGoddess (1.1.3) has loaded!");
		try
		{
			_harmony = PatchHelper.CreateHarmony("1.1.3");
			PatchHelper.Initialize(_harmony);
			MainPatches.Initialize();
			MainPatches.ApplyPatches(_harmony);
			BossPatches.ApplyPatches(_harmony);
			InternalLogger.Log("[absg] BossPatches applied in Awake");
		}
		catch (Exception arg)
		{
			InternalLogger.LogError($"[absg] Plugin Awake patching failed: {arg}");
		}
	}

	private void Start()
	{
		if (!AssetManager.IsReady && (UnityEngine.Object)GameManager.instance != (UnityEngine.Object)null)
		{
			MainPatches.EnsureInitialized(GameManager.instance);
		}
	}

	private void OnDestroy()
	{
		// Do NOT unpatch or unload assets here: BepInEx's temporary Chainloader Manager GameObject is destroyed after Awake on Android.
	}
}
