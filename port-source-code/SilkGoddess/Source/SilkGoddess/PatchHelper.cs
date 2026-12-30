using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace SilkGoddess;

internal static class PatchHelper
{
	public static bool SafeModeSkipMods;

	public static bool EnableHitDiagnostics;

	private static bool _corePatched;

	public static Harmony CreateHarmony(string id)
	{
		return new Harmony();
	}

	public static void UnpatchSelfSafe(Harmony? h)
	{
		if (h == null)
		{
			return;
		}
		try
		{
			MethodInfo method = typeof(Harmony).GetMethod("UnpatchSelf");
			if (method != null)
			{
				method.Invoke(h, null);
				return;
			}
			MethodInfo method2 = typeof(Harmony).GetMethod("UnpatchAll", new Type[1] { typeof(string) });
			if (method2 != null)
			{
				method2.Invoke(h, new object[1] { "1.0.0" });
			}
		}
		catch (Exception ex)
		{
			InternalLogger.LogWarn("[absg] Unpatch warning: " + ex.Message);
		}
	}

	public static void Initialize(Harmony harmony)
	{
		if (!_corePatched)
		{
			_corePatched = true;
			CheckAndFixLayerMatrix();
			AddPatch(harmony, AccessTools.Method(typeof(FsmState), "LoadActions", (Type[])null, (Type[])null), AccessTools.Method(typeof(PatchHelper), "ShouldBlockLoadActions", (Type[])null, (Type[])null));
			InstallSceneExtractionGuards(harmony);
		}
	}

	private static void InstallSceneExtractionGuards(Harmony harmony)
	{
		MethodInfo methodInfo = AccessTools.Method(typeof(PatchHelper), "SkipDuringSceneExtractionPrefix", (Type[])null, (Type[])null);
		if (methodInfo == null)
		{
			return;
		}
		string[] array = new string[8] { "PlayMakerFSM", "DeactivateAfterDelay", "PersistentBoolItem", "PersistentIntItem", "CameraLockArea", "CustomSceneManager", "SceneAdditiveLoadConditional", "BossSceneController" };
		for (int i = 0; i < array.Length; i++)
		{
			Type type = AccessTools.TypeByName(array[i]);
			if (type == null)
			{
				continue;
			}
			string[] array2 = new string[3] { "Awake", "OnEnable", "Start" };
			foreach (string text in array2)
			{
				MethodInfo methodInfo2 = AccessTools.DeclaredMethod(type, text, Type.EmptyTypes, (Type[])null);
				if (methodInfo2 != null)
				{
					AddPatch(harmony, methodInfo2, methodInfo);
				}
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static bool SkipDuringSceneExtractionPrefix(Component __instance)
	{
		if (!AndroidAssetHelper.IsExtractingAnyScene)
		{
			return true;
		}
		return !AndroidAssetHelper.ShouldSkipLifecycle(__instance);
	}

	public static void AddPatch(Harmony harmony, MethodBase? original, MethodInfo? prefix = null, MethodInfo? postfix = null)
	{
		if (original == null)
		{
			return;
		}
		try
		{
			if (original is MethodInfo methodInfo)
			{
				harmony.Patch(methodInfo, prefix, postfix);
				InternalLogger.Log("[absg] Patched " + methodInfo.DeclaringType?.Name + "." + methodInfo.Name);
			}
		}
		catch (Exception ex)
		{
			InternalLogger.LogError("[absg] AddPatch failed for " + original.DeclaringType?.Name + "." + original.Name + ": " + ex.Message);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static bool ShouldBlockLoadActions(FsmState __instance)
	{
		if (FsmHelpers.LockedStateCount == 0)
		{
			return true;
		}
		if (FsmHelpers.IsStateLocked(__instance) && __instance.Actions != null && __instance.Actions.Length != 0)
		{
			return false;
		}
		return true;
	}

	public static void CheckAndFixLayerMatrix()
	{
		try
		{
			// CRITICAL: Only "HeroBox" (Hornet's trigger damage receiver) should collide with Projectiles/Enemies/Attack!
			// Hornet's physical body layer ("Player") MUST ignore collision with "Enemies" so background bosses like Silk Boss
			// never physically push Hornet around when moving!
			string[] attackLayers = new string[3] { "Projectiles", "Enemies", "Attack" };
			int playerLayer = LayerMask.NameToLayer("Player");
			if (playerLayer >= 0)
			{
				for (int j = 0; j < attackLayers.Length; j++)
				{
					int num2 = LayerMask.NameToLayer(attackLayers[j]);
					if (num2 >= 0)
					{
						Physics2D.IgnoreLayerCollision(playerLayer, num2, true);
					}
				}
			}

			int heroBoxLayer = LayerMask.NameToLayer("HeroBox");
			if (heroBoxLayer >= 0)
			{
				for (int j = 0; j < attackLayers.Length; j++)
				{
					int num2 = LayerMask.NameToLayer(attackLayers[j]);
					if (num2 >= 0)
					{
						Physics2D.IgnoreLayerCollision(heroBoxLayer, num2, false);
					}
				}
			}
			InternalLogger.Log("[absg] LayerMatrix enforced (HeroBox trigger vs Projectiles/Enemies/Attack; Player body ignores Enemies push).");
		}
		catch (Exception ex)
		{
			InternalLogger.LogWarn("[absg] LayerMatrix check failed: " + ex.Message);
		}
	}
}
