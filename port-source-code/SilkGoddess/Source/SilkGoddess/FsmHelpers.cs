using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HutongGames.PlayMaker;
using UnityEngine;

namespace SilkGoddess;

internal static class FsmHelpers
{
	private sealed class FsmStateReferenceComparer : IEqualityComparer<FsmState>
	{
		public static readonly FsmStateReferenceComparer Instance = new FsmStateReferenceComparer();

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public bool Equals(FsmState? x, FsmState? y)
		{
			return x == y;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public int GetHashCode(FsmState obj)
		{
			return RuntimeHelpers.GetHashCode(obj);
		}
	}

	private static readonly HashSet<int> PreprocessedFsms = new HashSet<int>();

	private static readonly HashSet<int> InitializedFsms = new HashSet<int>();

	private static readonly HashSet<FsmState> LoadedStates = new HashSet<FsmState>(FsmStateReferenceComparer.Instance);

	private static readonly HashSet<FsmState> LockedStates = new HashSet<FsmState>(FsmStateReferenceComparer.Instance);

	private static readonly List<GameObject> CustomRuntimeObjects = new List<GameObject>(32);

	public static int LockedStateCount
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get
		{
			return LockedStates.Count;
		}
	}

	public static void EnsureFsmLoaded(this PlayMakerFSM? fsm)
	{
		if ((UnityEngine.Object)fsm == (UnityEngine.Object)null)
		{
			return;
		}
		int instanceID = ((UnityEngine.Object)fsm).GetInstanceID();
		if (PreprocessedFsms.Add(instanceID))
		{
			try
			{
				fsm.Preprocess();
			}
			catch (Exception ex)
			{
				InternalLogger.LogWarn("[absg] Preprocess failed on FSM '" + fsm.FsmName + "': " + ex.Message);
			}
		}
		Fsm fsm2 = fsm.Fsm;
		if (fsm2 == null)
		{
			return;
		}
		if (InitializedFsms.Add(instanceID) && !fsm2.Initialized)
		{
			try
			{
				fsm2.Init((MonoBehaviour)fsm);
			}
			catch (Exception ex2)
			{
				InternalLogger.LogWarn("[absg] Fsm.Init failed on FSM '" + fsm.FsmName + "': " + ex2.Message);
			}
		}
		FsmState[] states = fsm2.States;
		if (states != null)
		{
			for (int i = 0; i < states.Length; i++)
			{
				states[i].EnsureStateLoaded();
			}
		}
	}

	public static void EnsureStateLoaded(this FsmState? state)
	{
		if (state == null)
		{
			return;
		}
		if (LockedStates.Contains(state))
		{
			if (state.Actions == null)
			{
				state.Actions = Array.Empty<FsmStateAction>();
			}
			if (state.Transitions == null)
			{
				state.Transitions = Array.Empty<FsmTransition>();
			}
			return;
		}
		if ((state.Actions == null || state.Actions.Length == 0) && LoadedStates.Add(state))
		{
			try
			{
				state.LoadActions();
			}
			catch (Exception ex)
			{
				InternalLogger.LogWarn("[absg] LoadActions failed on state '" + state.Name + "': " + ex.Message);
			}
		}
		if (state.Actions == null)
		{
			state.Actions = Array.Empty<FsmStateAction>();
		}
		if (state.Transitions == null)
		{
			state.Transitions = Array.Empty<FsmTransition>();
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void LockState(this FsmState? state)
	{
		if (state != null)
		{
			LockedStates.Add(state);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static bool IsStateLocked(FsmState? state)
	{
		if (state != null)
		{
			return LockedStates.Contains(state);
		}
		return false;
	}

	public static void InitDataSafe(this Fsm? fsm)
	{
		if (fsm == null)
		{
			return;
		}
		FsmState[] states = fsm.States;
		if (states != null)
		{
			for (int i = 0; i < states.Length; i++)
			{
				states[i].EnsureStateLoaded();
			}
		}
	}

	public static void RemapClonedFsmVariables(PlayMakerFSM? clonedFsm, GameObject sourceRoot, GameObject cloneRoot)
	{
		if ((UnityEngine.Object)clonedFsm == (UnityEngine.Object)null)
		{
			return;
		}
		Fsm fsm = clonedFsm.Fsm;
		if (((fsm != null) ? fsm.Variables : null) == null || (UnityEngine.Object)sourceRoot == (UnityEngine.Object)null || (UnityEngine.Object)cloneRoot == (UnityEngine.Object)null)
		{
			return;
		}
		FsmGameObject[] gameObjectVariables = clonedFsm.Fsm.Variables.GameObjectVariables;
		if (gameObjectVariables == null)
		{
			return;
		}
		foreach (FsmGameObject val in gameObjectVariables)
		{
			if (val == null || (UnityEngine.Object)val.Value == (UnityEngine.Object)null)
			{
				continue;
			}
			if ((UnityEngine.Object)val.Value == (UnityEngine.Object)sourceRoot)
			{
				val.Value = cloneRoot;
			}
			else if (val.Value.transform.IsChildOf(sourceRoot.transform))
			{
				string relativePath = GetRelativePath(sourceRoot.transform, val.Value.transform);
				Transform val2 = cloneRoot.transform.Find(relativePath);
				if ((UnityEngine.Object)val2 != (UnityEngine.Object)null)
				{
					val.Value = ((Component)val2).gameObject;
				}
			}
		}
	}

	private static string GetRelativePath(Transform root, Transform child)
	{
		List<string> list = new List<string>();
		Transform val = child;
		while ((UnityEngine.Object)val != (UnityEngine.Object)null && (UnityEngine.Object)val != (UnityEngine.Object)root)
		{
			list.Add(((UnityEngine.Object)val).name);
			val = val.parent;
		}
		list.Reverse();
		return string.Join("/", list);
	}

	public static void TrackCustomObject(GameObject? go)
	{
		if ((UnityEngine.Object)go != (UnityEngine.Object)null)
		{
			CustomRuntimeObjects.Add(go);
		}
	}

	public static void CleanupCustomObjects()
	{
		int num = 0;
		for (int num2 = CustomRuntimeObjects.Count - 1; num2 >= 0; num2--)
		{
			GameObject val = CustomRuntimeObjects[num2];
			if ((UnityEngine.Object)val != (UnityEngine.Object)null)
			{
				UnityEngine.Object.Destroy((UnityEngine.Object)val);
				num++;
			}
		}
		CustomRuntimeObjects.Clear();
		if (num > 0)
		{
			InternalLogger.Log($"[absg] Cleanup: destroyed {num} active custom runtime objects.");
		}
	}

	public static void ClearCaches()
	{
		CleanupCustomObjects();
		PreprocessedFsms.Clear();
		InitializedFsms.Clear();
		LoadedStates.Clear();
		LockedStates.Clear();
		InternalLogger.Log("[absg] Cleared FSM caches and locked states.");
	}
}
