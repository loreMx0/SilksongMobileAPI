using System;
using System.Reflection;
using HarmonyLib;
using SilkGoddess.Behaviours;
using UnityEngine;

namespace SilkGoddess.Patches;

internal static class BossPatches
{
	internal static void ApplyPatches(Harmony harmony)
	{
		try
		{
			MethodBase original = AccessTools.Method(typeof(PlayMakerFSM), "Start", (Type[])null, (Type[])null);
			MethodInfo prefix = AccessTools.Method(typeof(BossPatches), "ModifySilk", (Type[])null, (Type[])null);
			PatchHelper.AddPatch(harmony, original, prefix);
		}
		catch (Exception ex)
		{
			InternalLogger.LogError("[absg] FSM Start patch failed: " + ex.Message);
		}
		try
		{
			MethodBase original2 = AccessTools.Method(typeof(AreaTitleController), "Start", (Type[])null, (Type[])null);
			MethodInfo prefix2 = AccessTools.Method(typeof(BossPatches), "RemoveAreaTitle", (Type[])null, (Type[])null);
			PatchHelper.AddPatch(harmony, original2, prefix2);
		}
		catch (Exception ex2)
		{
			InternalLogger.LogError("[absg] AreaTitle patch failed: " + ex2.Message);
		}
	}

	private static void ModifySilk(PlayMakerFSM __instance)
	{
		if (PatchHelper.SafeModeSkipMods || (UnityEngine.Object)__instance == (UnityEngine.Object)null)
		{
			return;
		}

		string fsmName = __instance.FsmName;
		if (fsmName == "Control")
		{
			string name = ((UnityEngine.Object)__instance).name;
			if (name == "Silk Boss" || name == "Silk Boss(Clone)")
			{
				GameObject gameObject = ((Component)__instance).gameObject;
				if ((UnityEngine.Object)gameObject.GetComponent<SilkGod>() == (UnityEngine.Object)null)
				{
					InternalLogger.Log("[absg] Attaching SilkGod to '" + name + "'");
					gameObject.AddComponent<SilkGod>();
				}
			}
		}
		else
		{
			if (!(fsmName == "Hand Control"))
			{
				return;
			}
			string name2 = ((UnityEngine.Object)__instance).name;
			if (name2.IndexOf("Hand", StringComparison.Ordinal) >= 0)
			{
				GameObject gameObject2 = ((Component)__instance).gameObject;
				if ((UnityEngine.Object)gameObject2.GetComponent<SilkHand>() == (UnityEngine.Object)null)
				{
					InternalLogger.Log("[absg] Attaching SilkHand to '" + name2 + "'");
					gameObject2.AddComponent<SilkHand>();
				}
			}
		}
	}

	private static bool RemoveAreaTitle(AreaTitleController __instance)
	{
		if ((UnityEngine.Object)__instance == (UnityEngine.Object)null)
		{
			return true;
		}
		if (((Component)__instance).gameObject.scene.name != "Cradle_03")
		{
			return true;
		}
		UnityEngine.Object.Destroy((UnityEngine.Object)((Component)__instance).gameObject);
		return false;
	}
}
