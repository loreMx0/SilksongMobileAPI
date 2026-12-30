using System;
using HutongGames.PlayMaker;
using JetBrains.Annotations;
using Silksong.FsmUtil.Actions;
using UnityEngine;

namespace SilkGoddess;

public static class FsmUtil
{
	[PublicAPI]
	public static PlayMakerFSM? GetFsmPreprocessed(this GameObject go, string fsmName)
	{
		PlayMakerFSM[] components = go.GetComponents<PlayMakerFSM>();
		foreach (PlayMakerFSM val in components)
		{
			if (val.FsmName == fsmName)
			{
				val.EnsureFsmLoaded();
				return val;
			}
		}
		return null;
	}

	private static TVal? GetItemFromArray<TVal>(TVal[] origArray, Func<TVal, bool> isItemCheck) where TVal : class
	{
		foreach (TVal val in origArray)
		{
			if (isItemCheck(val))
			{
				return val;
			}
		}
		return null;
	}

	private static TVal[] GetItemsFromArray<TVal>(TVal[] origArray, Func<TVal, bool> isItemCheck) where TVal : class
	{
		int num = 0;
		TVal[] array = origArray;
		foreach (TVal arg in array)
		{
			if (isItemCheck(arg))
			{
				num++;
			}
		}
		if (num == origArray.Length)
		{
			return origArray;
		}
		if (num == 0)
		{
			return Array.Empty<TVal>();
		}
		TVal[] array2 = new TVal[num];
		int num2 = 0;
		array = origArray;
		foreach (TVal val in array)
		{
			if (isItemCheck(val))
			{
				array2[num2] = val;
				num2++;
			}
		}
		return array2;
	}

	[PublicAPI]
	public static FsmState? GetState(this PlayMakerFSM fsm, string stateName)
	{
		fsm.EnsureFsmLoaded();
		FsmState? itemFromArray = GetItemFromArray(fsm.FsmStates, (FsmState x) => x.Name == stateName);
		itemFromArray.EnsureStateLoaded();
		return itemFromArray;
	}

	[PublicAPI]
	public static FsmState? GetState(this Fsm fsm, string stateName)
	{
		FsmState? itemFromArray = GetItemFromArray(fsm.States, (FsmState x) => x.Name == stateName);
		itemFromArray.EnsureStateLoaded();
		return itemFromArray;
	}

	[PublicAPI]
	public static FsmTransition? GetTransition(this PlayMakerFSM fsm, string stateName, string eventName)
	{
		return fsm.GetState(stateName).GetTransition(eventName);
	}

	[PublicAPI]
	public static FsmTransition? GetTransition(this Fsm fsm, string stateName, string eventName)
	{
		return fsm.GetState(stateName).GetTransition(eventName);
	}

	[PublicAPI]
	public static FsmTransition? GetTransition(this FsmState state, string eventName)
	{
		return GetItemFromArray(state.Transitions, (FsmTransition x) => x.EventName == eventName);
	}

	[PublicAPI]
	public static FsmTransition? GetGlobalTransition(this PlayMakerFSM fsm, string globalEventName)
	{
		return fsm.Fsm.GetGlobalTransition(globalEventName);
	}

	[PublicAPI]
	public static FsmTransition? GetGlobalTransition(this Fsm fsm, string globalEventName)
	{
		return GetItemFromArray(fsm.GlobalTransitions, (FsmTransition x) => x.EventName == globalEventName);
	}

	[PublicAPI]
	public static TAction? GetAction<TAction>(this PlayMakerFSM fsm, string stateName, int index) where TAction : FsmStateAction
	{
		return fsm.GetState(stateName).GetAction<TAction>(index);
	}

	[PublicAPI]
	public static TAction? GetAction<TAction>(this Fsm fsm, string stateName, int index) where TAction : FsmStateAction
	{
		return fsm.GetState(stateName).GetAction<TAction>(index);
	}

	[PublicAPI]
	public static TAction? GetAction<TAction>(this FsmState state, int index) where TAction : FsmStateAction
	{
		state.EnsureStateLoaded();
		FsmStateAction[] array = state.Actions ?? Array.Empty<FsmStateAction>();
		if (index < 0 || index >= array.Length)
		{
			return default;
		}
		FsmStateAction val = array[index];
		return (TAction)(object)((val is TAction) ? val : null);
	}

	[PublicAPI]
	public static FsmStateAction? GetStateAction(this PlayMakerFSM fsm, string stateName, int index)
	{
		return fsm.GetState(stateName).GetStateAction(index);
	}

	[PublicAPI]
	public static FsmStateAction? GetStateAction(this Fsm fsm, string stateName, int index)
	{
		return fsm.GetState(stateName).GetStateAction(index);
	}

	[PublicAPI]
	public static FsmStateAction? GetStateAction(this FsmState state, int index)
	{
		state.EnsureStateLoaded();
		FsmStateAction[] array = state.Actions ?? Array.Empty<FsmStateAction>();
		if (index < 0 || index >= array.Length)
		{
			return null;
		}
		return array[index];
	}

	[PublicAPI]
	public static TAction[] GetActionsOfType<TAction>(this PlayMakerFSM fsm, string stateName) where TAction : FsmStateAction
	{
		return fsm.GetState(stateName).GetActionsOfType<TAction>();
	}

	[PublicAPI]
	public static TAction[] GetActionsOfType<TAction>(this Fsm fsm, string stateName) where TAction : FsmStateAction
	{
		return fsm.GetState(stateName).GetActionsOfType<TAction>();
	}

	[PublicAPI]
	public static TAction[] GetActionsOfType<TAction>(this FsmState state) where TAction : FsmStateAction
	{
		state.EnsureStateLoaded();
		return Array.ConvertAll(GetItemsFromArray(state.Actions ?? Array.Empty<FsmStateAction>(), (FsmStateAction x) => x is TAction), (FsmStateAction x) => (TAction)(object)x);
	}

	[PublicAPI]
	public static TAction? GetFirstActionOfType<TAction>(this PlayMakerFSM fsm, string stateName) where TAction : FsmStateAction
	{
		return fsm.GetState(stateName).GetFirstActionOfType<TAction>();
	}

	[PublicAPI]
	public static TAction? GetFirstActionOfType<TAction>(this Fsm fsm, string stateName) where TAction : FsmStateAction
	{
		return fsm.GetState(stateName).GetFirstActionOfType<TAction>();
	}

	[PublicAPI]
	public static TAction? GetFirstActionOfType<TAction>(this FsmState state) where TAction : FsmStateAction
	{
		state.EnsureStateLoaded();
		FsmStateAction[] array = state.Actions ?? Array.Empty<FsmStateAction>();
		int num = -1;
		for (int i = 0; i < array.Length; i++)
		{
			if (array[i] is TAction)
			{
				num = i;
				break;
			}
		}
		if (num == -1)
		{
			return default;
		}
		return state.GetAction<TAction>(num);
	}

	[PublicAPI]
	public static TAction? GetLastActionOfType<TAction>(this PlayMakerFSM fsm, string stateName) where TAction : FsmStateAction
	{
		return fsm.GetState(stateName).GetLastActionOfType<TAction>();
	}

	[PublicAPI]
	public static TAction? GetLastActionOfType<TAction>(this Fsm fsm, string stateName) where TAction : FsmStateAction
	{
		return fsm.GetState(stateName).GetLastActionOfType<TAction>();
	}

	[PublicAPI]
	public static TAction? GetLastActionOfType<TAction>(this FsmState state) where TAction : FsmStateAction
	{
		int num = -1;
		for (int num2 = state.Actions.Length - 1; num2 >= 0; num2--)
		{
			if (state.Actions[num2] is TAction)
			{
				num = num2;
				break;
			}
		}
		if (num == -1)
		{
			return default;
		}
		return state.GetAction<TAction>(num);
	}

	private static TVal[] AddItemToArray<TVal>(TVal[] origArray, TVal value)
	{
		TVal[] array = new TVal[origArray.Length + 1];
		origArray.CopyTo(array, 0);
		array[origArray.Length] = value;
		return array;
	}

	[PublicAPI]
	public static FsmState AddState(this PlayMakerFSM fsm, string stateName)
	{
		return fsm.Fsm.AddState(new FsmState(fsm.Fsm)
		{
			Name = stateName
		});
	}

	[PublicAPI]
	public static FsmState AddState(this Fsm fsm, string stateName)
	{
		return fsm.AddState(new FsmState(fsm)
		{
			Name = stateName
		});
	}

	[PublicAPI]
	public static FsmState AddState(this PlayMakerFSM fsm, FsmState state)
	{
		return fsm.Fsm.AddState(state);
	}

	[PublicAPI]
	public static FsmState AddState(this Fsm fsm, FsmState state)
	{
		FsmState[] states = fsm.States;
		FsmState[] array = (fsm.States = AddItemToArray(states, state));
		fsm.SaveActions();
		return array[states.Length];
	}

	[PublicAPI]
	public static FsmState CopyState(this PlayMakerFSM fsm, string fromState, string toState)
	{
		return fsm.Fsm.CopyState(fromState, toState);
	}

	[PublicAPI]
	public static FsmState CopyState(this Fsm fsm, string fromState, string toState)
	{
		FsmState state = fsm.GetState(fromState);
		if (state != null)
		{
			state.SaveActions();
		}
		FsmState val = new FsmState(state)
		{
			Name = toState
		};
		FsmTransition[] transitions = val.Transitions;
		foreach (FsmTransition val2 in transitions)
		{
			val2.ToFsmState = fsm.GetState(val2.ToState);
		}
		fsm.AddState(val);
		return val;
	}

	[PublicAPI]
	public static FsmEvent AddTransition(this PlayMakerFSM fsm, string stateName, string eventName, string toState)
	{
		return fsm.GetState(stateName).AddTransition(eventName, toState);
	}

	[PublicAPI]
	public static FsmEvent AddTransition(this Fsm fsm, string stateName, string eventName, string toState)
	{
		return fsm.GetState(stateName).AddTransition(eventName, toState);
	}

	[PublicAPI]
	public static FsmEvent AddTransition(this FsmState state, string eventName, string toState)
	{
		FsmEvent fsmEvent = FsmEvent.GetFsmEvent(eventName);
		FsmTransition[] transitions = AddItemToArray(state.Transitions, new FsmTransition
		{
			ToState = toState,
			ToFsmState = state.Fsm.GetState(toState),
			FsmEvent = fsmEvent
		});
		state.Transitions = transitions;
		return fsmEvent;
	}

	[PublicAPI]
	public static FsmEvent AddGlobalTransition(this PlayMakerFSM fsm, string globalEventName, string toState)
	{
		return fsm.Fsm.AddGlobalTransition(globalEventName, toState);
	}

	[PublicAPI]
	public static FsmEvent AddGlobalTransition(this Fsm fsm, string globalEventName, string toState)
	{
		FsmEvent val = new FsmEvent(globalEventName)
		{
			IsGlobal = true
		};
		FsmTransition[] globalTransitions = AddItemToArray(fsm.GlobalTransitions, new FsmTransition
		{
			ToState = toState,
			ToFsmState = fsm.GetState(toState),
			FsmEvent = val
		});
		fsm.GlobalTransitions = globalTransitions;
		return val;
	}

	[PublicAPI]
	public static void AddAction(this PlayMakerFSM fsm, string stateName, FsmStateAction action)
	{
		fsm.GetState(stateName).AddAction(action);
	}

	[PublicAPI]
	public static void AddAction(this Fsm fsm, string stateName, FsmStateAction action)
	{
		fsm.GetState(stateName).AddAction(action);
	}

	[PublicAPI]
	public static void AddAction(this FsmState state, FsmStateAction action)
	{
		state.EnsureStateLoaded();
		FsmStateAction[] actions = AddItemToArray(state.Actions ?? Array.Empty<FsmStateAction>(), action);
		state.Actions = actions;
		action.Init(state);
		state.LockState();
	}

	[PublicAPI]
	public static void AddActions(this PlayMakerFSM fsm, string stateName, params FsmStateAction[] actions)
	{
		fsm.GetState(stateName).AddActions(actions);
	}

	[PublicAPI]
	public static void AddActions(this Fsm fsm, string stateName, params FsmStateAction[] actions)
	{
		fsm.GetState(stateName).AddActions(actions);
	}

	[PublicAPI]
	public static void AddActions(this FsmState state, params FsmStateAction[] actions)
	{
		foreach (FsmStateAction action in actions)
		{
			state.AddAction(action);
		}
	}

	[PublicAPI]
	public static void AddMethod(this PlayMakerFSM fsm, string stateName, Action<FsmStateAction> method)
	{
		fsm.GetState(stateName).AddMethod(method);
	}

	[PublicAPI]
	public static void AddMethod(this Fsm fsm, string stateName, Action<FsmStateAction> method)
	{
		fsm.GetState(stateName).AddMethod(method);
	}

	[PublicAPI]
	public static void AddMethod(this FsmState state, Action<FsmStateAction> method)
	{
		DelegateAction<FsmStateAction> delegateAction = new DelegateAction<FsmStateAction>
		{
			Method = method
		};
		delegateAction.Arg = delegateAction;
		state.AddAction(delegateAction);
	}

	[PublicAPI]
	public static void AddLambdaMethod(this PlayMakerFSM fsm, string stateName, Action<Action> method)
	{
		fsm.GetState(stateName).AddLambdaMethod(method);
	}

	[PublicAPI]
	public static void AddLambdaMethod(this Fsm fsm, string stateName, Action<Action> method)
	{
		fsm.GetState(stateName).AddLambdaMethod(method);
	}

	[PublicAPI]
	public static void AddLambdaMethod(this FsmState state, Action<Action> method)
	{
		DelegateAction<Action> delegateAction = new DelegateAction<Action>
		{
			Method = method
		};
		delegateAction.Arg = ((FsmStateAction)delegateAction).Finish;
		state.AddAction(delegateAction);
	}

	private static TVal[] InsertItemIntoArray<TVal>(TVal[] origArray, TVal value, int index)
	{
		int num = origArray.Length;
		if (index < 0 || index > num + 1)
		{
			throw new ArgumentOutOfRangeException($"Index {index} was out of range for array with length {num}!");
		}
		TVal[] array = new TVal[num + 1];
		for (int i = 0; i < index; i++)
		{
			array[i] = origArray[i];
		}
		array[index] = value;
		for (int j = index; j < num; j++)
		{
			array[j + 1] = origArray[j];
		}
		return array;
	}

	[PublicAPI]
	public static void InsertAction(this PlayMakerFSM fsm, string stateName, FsmStateAction action, int index)
	{
		fsm.GetState(stateName).InsertAction(index, action);
	}

	[PublicAPI]
	public static void InsertAction(this PlayMakerFSM fsm, string stateName, int index, FsmStateAction action)
	{
		fsm.GetState(stateName).InsertAction(index, action);
	}

	[PublicAPI]
	public static void InsertAction(this Fsm fsm, string stateName, FsmStateAction action, int index)
	{
		fsm.GetState(stateName).InsertAction(index, action);
	}

	[PublicAPI]
	public static void InsertAction(this Fsm fsm, string stateName, int index, FsmStateAction action)
	{
		fsm.GetState(stateName).InsertAction(index, action);
	}

	[PublicAPI]
	public static void InsertAction(this FsmState state, FsmStateAction action, int index)
	{
		state.InsertAction(index, action);
	}

	[PublicAPI]
	public static void InsertAction(this FsmState state, int index, FsmStateAction action)
	{
		state.EnsureStateLoaded();
		FsmStateAction[] actions = InsertItemIntoArray(state.Actions ?? Array.Empty<FsmStateAction>(), action, index);
		state.Actions = actions;
		action.Init(state);
		state.LockState();
	}

	[PublicAPI]
	public static void InsertActions(this PlayMakerFSM fsm, string stateName, int index, params FsmStateAction[] actions)
	{
		fsm.GetState(stateName).InsertActions(index, actions);
	}

	[PublicAPI]
	public static void InsertActions(this Fsm fsm, string stateName, int index, params FsmStateAction[] actions)
	{
		fsm.GetState(stateName).InsertActions(index, actions);
	}

	[PublicAPI]
	public static void InsertActions(this FsmState state, int index, params FsmStateAction[] actions)
	{
		foreach (FsmStateAction action in actions)
		{
			state.InsertAction(action, index);
			index++;
		}
	}

	[PublicAPI]
	public static void InsertMethod(this PlayMakerFSM fsm, string stateName, Action<FsmStateAction> method, int index)
	{
		fsm.GetState(stateName).InsertMethod(index, method);
	}

	[PublicAPI]
	public static void InsertMethod(this PlayMakerFSM fsm, string stateName, int index, Action<FsmStateAction> method)
	{
		fsm.GetState(stateName).InsertMethod(index, method);
	}

	[PublicAPI]
	public static void InsertMethod(this Fsm fsm, string stateName, Action<FsmStateAction> method, int index)
	{
		fsm.GetState(stateName).InsertMethod(index, method);
	}

	[PublicAPI]
	public static void InsertMethod(this Fsm fsm, string stateName, int index, Action<FsmStateAction> method)
	{
		fsm.GetState(stateName).InsertMethod(index, method);
	}

	[PublicAPI]
	public static void InsertMethod(this FsmState state, Action<FsmStateAction> method, int index)
	{
		state.InsertMethod(index, method);
	}

	[PublicAPI]
	public static void InsertMethod(this FsmState state, int index, Action<FsmStateAction> method)
	{
		DelegateAction<FsmStateAction> delegateAction = new DelegateAction<FsmStateAction>
		{
			Method = method
		};
		delegateAction.Arg = delegateAction;
		state.InsertAction(delegateAction, index);
	}

	[PublicAPI]
	public static void InsertLambdaMethod(this PlayMakerFSM fsm, string stateName, Action<Action> method, int index)
	{
		fsm.GetState(stateName).InsertLambdaMethod(index, method);
	}

	[PublicAPI]
	public static void InsertLambdaMethod(this PlayMakerFSM fsm, string stateName, int index, Action<Action> method)
	{
		fsm.GetState(stateName).InsertLambdaMethod(index, method);
	}

	[PublicAPI]
	public static void InsertLambdaMethod(this Fsm fsm, string stateName, Action<Action> method, int index)
	{
		fsm.GetState(stateName).InsertLambdaMethod(index, method);
	}

	[PublicAPI]
	public static void InsertLambdaMethod(this Fsm fsm, string stateName, int index, Action<Action> method)
	{
		fsm.GetState(stateName).InsertLambdaMethod(index, method);
	}

	[PublicAPI]
	public static void InsertLambdaMethod(this FsmState state, Action<Action> method, int index)
	{
		state.InsertLambdaMethod(index, method);
	}

	[PublicAPI]
	public static void InsertLambdaMethod(this FsmState state, int index, Action<Action> method)
	{
		DelegateAction<Action> delegateAction = new DelegateAction<Action>
		{
			Method = method
		};
		delegateAction.Arg = ((FsmStateAction)delegateAction).Finish;
		state.InsertAction(delegateAction, index);
	}

	[PublicAPI]
	public static void ReplaceAction(this PlayMakerFSM fsm, string stateName, FsmStateAction action, int index)
	{
		fsm.GetState(stateName).ReplaceAction(index, action);
	}

	[PublicAPI]
	public static void ReplaceAction(this PlayMakerFSM fsm, string stateName, int index, FsmStateAction action)
	{
		fsm.GetState(stateName).ReplaceAction(index, action);
	}

	[PublicAPI]
	public static void ReplaceAction(this Fsm fsm, string stateName, FsmStateAction action, int index)
	{
		fsm.GetState(stateName).ReplaceAction(index, action);
	}

	[PublicAPI]
	public static void ReplaceAction(this Fsm fsm, string stateName, int index, FsmStateAction action)
	{
		fsm.GetState(stateName).ReplaceAction(index, action);
	}

	[PublicAPI]
	public static void ReplaceAction(this FsmState state, FsmStateAction action, int index)
	{
		state.ReplaceAction(index, action);
	}

	[PublicAPI]
	public static void ReplaceAction(this FsmState state, int index, FsmStateAction action)
	{
		state.EnsureStateLoaded();
		FsmStateAction[] array = state.Actions ?? Array.Empty<FsmStateAction>();
		if (index >= 0 && index < array.Length)
		{
			array[index] = action;
			state.Actions = array;
			action.Init(state);
			state.LockState();
		}
	}

	[PublicAPI]
	public static void ReplaceAllActions(this PlayMakerFSM fsm, string stateName, params FsmStateAction[] actions)
	{
		fsm.GetState(stateName).ReplaceAllActions(actions);
	}

	[PublicAPI]
	public static void ReplaceAllActions(this Fsm fsm, string stateName, params FsmStateAction[] actions)
	{
		fsm.GetState(stateName).ReplaceAllActions(actions);
	}

	[PublicAPI]
	public static void ReplaceAllActions(this FsmState state, params FsmStateAction[] actions)
	{
		state.EnsureStateLoaded();
		state.Actions = actions;
		for (int i = 0; i < actions.Length; i++)
		{
			actions[i].Init(state);
		}
		state.LockState();
	}

	[PublicAPI]
	public static bool ChangeTransition(this PlayMakerFSM fsm, string stateName, string eventName, string toState)
	{
		return fsm.GetState(stateName).ChangeTransition(eventName, toState);
	}

	[PublicAPI]
	public static bool ChangeTransition(this Fsm fsm, string stateName, string eventName, string toState)
	{
		return fsm.GetState(stateName).ChangeTransition(eventName, toState);
	}

	[PublicAPI]
	public static bool ChangeTransition(this FsmState state, string eventName, string toState)
	{
		FsmTransition transition = state.GetTransition(eventName);
		if (transition == null)
		{
			return false;
		}
		transition.ToState = toState;
		transition.ToFsmState = state.Fsm.GetState(toState);
		return true;
	}

	[PublicAPI]
	public static bool ChangeGlobalTransition(this PlayMakerFSM fsm, string globalEventName, string toState)
	{
		return fsm.Fsm.ChangeGlobalTransition(globalEventName, toState);
	}

	[PublicAPI]
	public static bool ChangeGlobalTransition(this Fsm fsm, string globalEventName, string toState)
	{
		FsmTransition globalTransition = fsm.GetGlobalTransition(globalEventName);
		if (globalTransition == null)
		{
			return false;
		}
		globalTransition.ToState = toState;
		globalTransition.ToFsmState = fsm.GetState(toState);
		return true;
	}

	private static TVal[] RemoveItemsFromArray<TVal>(TVal[] origArray, Func<TVal, bool> shouldBeRemovedCallback)
	{
		int num = 0;
		foreach (TVal arg in origArray)
		{
			if (shouldBeRemovedCallback(arg))
			{
				num++;
			}
		}
		if (num == 0)
		{
			return origArray;
		}
		TVal[] array = new TVal[origArray.Length - num];
		for (int num2 = origArray.Length - 1; num2 >= 0; num2--)
		{
			TVal val = origArray[num2];
			if (shouldBeRemovedCallback(val))
			{
				num--;
			}
			else
			{
				array[num2 - num] = val;
			}
		}
		return array;
	}

	[PublicAPI]
	public static void RemoveState(this PlayMakerFSM fsm, string stateName)
	{
		fsm.Fsm.RemoveState(stateName);
	}

	[PublicAPI]
	public static void RemoveState(this Fsm fsm, string stateName)
	{
		fsm.States = RemoveItemsFromArray(fsm.States, (FsmState x) => x.Name == stateName);
	}

	[PublicAPI]
	public static void RemoveTransition(this PlayMakerFSM fsm, string stateName, string eventName)
	{
		fsm.GetState(stateName).RemoveTransition(eventName);
	}

	[PublicAPI]
	public static void RemoveTransition(this Fsm fsm, string stateName, string eventName)
	{
		fsm.GetState(stateName).RemoveTransition(eventName);
	}

	[PublicAPI]
	public static void RemoveTransition(this FsmState state, string eventName)
	{
		state.Transitions = RemoveItemsFromArray(state.Transitions, (FsmTransition x) => x.EventName == eventName);
	}

	[PublicAPI]
	public static void RemoveGlobalTransition(this PlayMakerFSM fsm, string globalEventName)
	{
		fsm.Fsm.RemoveGlobalTransition(globalEventName);
	}

	[PublicAPI]
	public static void RemoveGlobalTransition(this Fsm fsm, string globalEventName)
	{
		fsm.GlobalTransitions = RemoveItemsFromArray(fsm.GlobalTransitions, (FsmTransition x) => x.EventName == globalEventName);
	}

	[PublicAPI]
	public static void RemoveTransitionsTo(this PlayMakerFSM fsm, string toState)
	{
		fsm.Fsm.RemoveTransitionsTo(toState);
	}

	[PublicAPI]
	public static void RemoveTransitionsTo(this Fsm fsm, string toState)
	{
		FsmState[] states = fsm.States;
		for (int i = 0; i < states.Length; i++)
		{
			states[i].RemoveTransitionsTo(toState);
		}
	}

	[PublicAPI]
	public static void RemoveTransitionsTo(this PlayMakerFSM fsm, string stateName, string toState)
	{
		fsm.GetState(stateName).RemoveTransitionsTo(toState);
	}

	[PublicAPI]
	public static void RemoveTransitionsTo(this Fsm fsm, string stateName, string toState)
	{
		fsm.GetState(stateName).RemoveTransitionsTo(toState);
	}

	[PublicAPI]
	public static void RemoveTransitionsTo(this FsmState state, string toState)
	{
		state.Transitions = RemoveItemsFromArray(state.Transitions, (FsmTransition x) => x.ToState == toState);
	}

	[PublicAPI]
	public static void RemoveTransitions(this PlayMakerFSM fsm, string stateName)
	{
		fsm.GetState(stateName).RemoveTransitions();
	}

	[PublicAPI]
	public static void RemoveTransitions(this Fsm fsm, string stateName)
	{
		fsm.GetState(stateName).RemoveTransitions();
	}

	[PublicAPI]
	public static void RemoveTransitions(this FsmState state)
	{
		state.Transitions = Array.Empty<FsmTransition>();
	}

	[PublicAPI]
	public static bool RemoveAction(this PlayMakerFSM fsm, string stateName, int index)
	{
		return fsm.GetState(stateName).RemoveAction(index);
	}

	[PublicAPI]
	public static bool RemoveAction(this Fsm fsm, string stateName, int index)
	{
		return fsm.GetState(stateName).RemoveAction(index);
	}

	[PublicAPI]
	public static bool RemoveAction(this FsmState state, int index)
	{
		state.EnsureStateLoaded();
		FsmStateAction[] array = state.Actions ?? Array.Empty<FsmStateAction>();
		if (index < 0 || index >= array.Length)
		{
			return false;
		}
		FsmStateAction[] array2 = new FsmStateAction[array.Length - 1];
		int num = array2.Length;
		for (int i = 0; i < index; i++)
		{
			array2[i] = array[i];
		}
		for (int j = index; j < num; j++)
		{
			array2[j] = array[j + 1];
		}
		state.Actions = array2;
		state.LockState();
		return true;
	}

	[PublicAPI]
	public static void RemoveActionsOfType<TAction>(this PlayMakerFSM fsm)
	{
		fsm.Fsm.RemoveActionsOfType<TAction>();
	}

	[PublicAPI]
	public static void RemoveActionsOfType<TAction>(this Fsm fsm)
	{
		FsmState[] states = fsm.States;
		for (int i = 0; i < states.Length; i++)
		{
			states[i].RemoveActionsOfType<TAction>();
		}
	}

	[PublicAPI]
	public static void RemoveActionsOfType<TAction>(this PlayMakerFSM fsm, string stateName)
	{
		fsm.GetState(stateName).RemoveActionsOfType<TAction>();
	}

	[PublicAPI]
	public static void RemoveActionsOfType<TAction>(this Fsm fsm, string stateName)
	{
		fsm.GetState(stateName).RemoveActionsOfType<TAction>();
	}

	[PublicAPI]
	public static void RemoveActionsOfType<TAction>(this FsmState state)
	{
		state.Actions = RemoveItemsFromArray(state.Actions, (FsmStateAction x) => x is TAction);
	}

	[PublicAPI]
	public static void RemoveFirstActionOfType<TAction>(this PlayMakerFSM fsm, string stateName)
	{
		fsm.GetState(stateName).RemoveFirstActionOfType<TAction>();
	}

	[PublicAPI]
	public static void RemoveFirstActionOfType<TAction>(this Fsm fsm, string stateName)
	{
		fsm.GetState(stateName).RemoveFirstActionOfType<TAction>();
	}

	[PublicAPI]
	public static void RemoveFirstActionOfType<TAction>(this FsmState state)
	{
		int num = -1;
		for (int i = 0; i < state.Actions.Length; i++)
		{
			if (state.Actions[i] is TAction)
			{
				num = i;
				break;
			}
		}
		if (num != -1)
		{
			state.RemoveAction(num);
		}
	}

	[PublicAPI]
	public static void RemoveLastActionOfType<TAction>(this PlayMakerFSM fsm, string stateName)
	{
		fsm.GetState(stateName).RemoveLastActionOfType<TAction>();
	}

	[PublicAPI]
	public static void RemoveLastActionOfType<TAction>(this Fsm fsm, string stateName)
	{
		fsm.GetState(stateName).RemoveLastActionOfType<TAction>();
	}

	[PublicAPI]
	public static void RemoveLastActionOfType<TAction>(this FsmState state)
	{
		int num = -1;
		for (int num2 = state.Actions.Length - 1; num2 >= 0; num2--)
		{
			if (state.Actions[num2] is TAction)
			{
				num = num2;
				break;
			}
		}
		if (num != -1)
		{
			state.RemoveAction(num);
		}
	}

	[PublicAPI]
	public static bool DisableAction(this PlayMakerFSM fsm, string stateName, int index)
	{
		return fsm.GetState(stateName).DisableAction(index);
	}

	[PublicAPI]
	public static bool DisableAction(this Fsm fsm, string stateName, int index)
	{
		return fsm.GetState(stateName).DisableAction(index);
	}

	[PublicAPI]
	public static bool DisableAction(this FsmState state, int index)
	{
		if (index < 0 || index >= state.Actions.Length)
		{
			return false;
		}
		state.Actions[index].Enabled = false;
		return true;
	}

	[PublicAPI]
	public static bool DisableActions(this PlayMakerFSM fsm, string stateName, params int[] indices)
	{
		return fsm.GetState(stateName).DisableActions(indices);
	}

	[PublicAPI]
	public static bool DisableActions(this Fsm fsm, string stateName, params int[] indices)
	{
		return fsm.GetState(stateName).DisableActions(indices);
	}

	[PublicAPI]
	public static bool DisableActions(this FsmState state, params int[] indices)
	{
		bool flag = true;
		foreach (int index in indices)
		{
			flag = flag && state.DisableAction(index);
		}
		return flag;
	}

	[PublicAPI]
	public static void DisableActionsOfType<TAction>(this PlayMakerFSM fsm)
	{
		fsm.Fsm.DisableActionsOfType<TAction>();
	}

	[PublicAPI]
	public static void DisableActionsOfType<TAction>(this Fsm fsm)
	{
		FsmState[] states = fsm.States;
		for (int i = 0; i < states.Length; i++)
		{
			states[i].DisableActionsOfType<TAction>();
		}
	}

	[PublicAPI]
	public static void DisableActionsOfType<TAction>(this PlayMakerFSM fsm, string stateName)
	{
		fsm.GetState(stateName).DisableActionsOfType<TAction>();
	}

	[PublicAPI]
	public static void DisableActionsOfType<TAction>(this Fsm fsm, string stateName)
	{
		fsm.GetState(stateName).DisableActionsOfType<TAction>();
	}

	[PublicAPI]
	public static void DisableActionsOfType<TAction>(this FsmState state)
	{
		FsmStateAction[] actions = state.Actions;
		foreach (FsmStateAction val in actions)
		{
			if (val is TAction)
			{
				val.Enabled = false;
			}
		}
	}

	private static TVar[] MakeNewVariableArray<TVar>(TVar[] orig, string name) where TVar : NamedVariable, new()
	{
		TVar[] array = new TVar[orig.Length + 1];
		orig.CopyTo(array, 0);
		int num = orig.Length;
		TVar val = new TVar();
		((NamedVariable)val).name = name;
		array[num] = val;
		return array;
	}

	[PublicAPI]
	public static FsmFloat AddFloatVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.AddFloatVariable(name);
	}

	[PublicAPI]
	public static FsmFloat AddFloatVariable(this Fsm fsm, string name)
	{
		FsmFloat[] array = MakeNewVariableArray<FsmFloat>(fsm.Variables.FloatVariables, name);
		fsm.Variables.FloatVariables = array;
		return array[^1];
	}

	[PublicAPI]
	public static FsmInt AddIntVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.AddIntVariable(name);
	}

	[PublicAPI]
	public static FsmInt AddIntVariable(this Fsm fsm, string name)
	{
		FsmInt[] array = MakeNewVariableArray<FsmInt>(fsm.Variables.IntVariables, name);
		fsm.Variables.IntVariables = array;
		return array[^1];
	}

	[PublicAPI]
	public static FsmBool AddBoolVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.AddBoolVariable(name);
	}

	[PublicAPI]
	public static FsmBool AddBoolVariable(this Fsm fsm, string name)
	{
		FsmBool[] array = MakeNewVariableArray<FsmBool>(fsm.Variables.BoolVariables, name);
		fsm.Variables.BoolVariables = array;
		return array[^1];
	}

	[PublicAPI]
	public static FsmString AddStringVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.AddStringVariable(name);
	}

	[PublicAPI]
	public static FsmString AddStringVariable(this Fsm fsm, string name)
	{
		FsmString[] array = MakeNewVariableArray<FsmString>(fsm.Variables.StringVariables, name);
		fsm.Variables.StringVariables = array;
		return array[^1];
	}

	[PublicAPI]
	public static FsmVector2 AddVector2Variable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.AddVector2Variable(name);
	}

	[PublicAPI]
	public static FsmVector2 AddVector2Variable(this Fsm fsm, string name)
	{
		FsmVector2[] array = MakeNewVariableArray<FsmVector2>(fsm.Variables.Vector2Variables, name);
		fsm.Variables.Vector2Variables = array;
		return array[^1];
	}

	[PublicAPI]
	public static FsmVector3 AddVector3Variable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.AddVector3Variable(name);
	}

	[PublicAPI]
	public static FsmVector3 AddVector3Variable(this Fsm fsm, string name)
	{
		FsmVector3[] array = MakeNewVariableArray<FsmVector3>(fsm.Variables.Vector3Variables, name);
		fsm.Variables.Vector3Variables = array;
		return array[^1];
	}

	[PublicAPI]
	public static FsmColor AddColorVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.AddColorVariable(name);
	}

	[PublicAPI]
	public static FsmColor AddColorVariable(this Fsm fsm, string name)
	{
		FsmColor[] array = MakeNewVariableArray<FsmColor>(fsm.Variables.ColorVariables, name);
		fsm.Variables.ColorVariables = array;
		return array[^1];
	}

	[PublicAPI]
	public static FsmRect AddRectVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.AddRectVariable(name);
	}

	[PublicAPI]
	public static FsmRect AddRectVariable(this Fsm fsm, string name)
	{
		FsmRect[] array = MakeNewVariableArray<FsmRect>(fsm.Variables.RectVariables, name);
		fsm.Variables.RectVariables = array;
		return array[^1];
	}

	[PublicAPI]
	public static FsmQuaternion AddQuaternionVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.AddQuaternionVariable(name);
	}

	[PublicAPI]
	public static FsmQuaternion AddQuaternionVariable(this Fsm fsm, string name)
	{
		FsmQuaternion[] array = MakeNewVariableArray<FsmQuaternion>(fsm.Variables.QuaternionVariables, name);
		fsm.Variables.QuaternionVariables = array;
		return array[^1];
	}

	[PublicAPI]
	public static FsmGameObject AddGameObjectVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.AddGameObjectVariable(name);
	}

	[PublicAPI]
	public static FsmGameObject AddGameObjectVariable(this Fsm fsm, string name)
	{
		FsmGameObject[] array = MakeNewVariableArray<FsmGameObject>(fsm.Variables.GameObjectVariables, name);
		fsm.Variables.GameObjectVariables = array;
		return array[^1];
	}

	private static TVar? FindInVariableArray<TVar>(TVar[] orig, string name) where TVar : NamedVariable, new()
	{
		foreach (TVar val in orig)
		{
			if (((NamedVariable)val).Name == name)
			{
				return val;
			}
		}
		return default;
	}

	[PublicAPI]
	public static FsmFloat? FindFloatVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.FindFloatVariable(name);
	}

	[PublicAPI]
	public static FsmFloat? FindFloatVariable(this Fsm fsm, string name)
	{
		return FindInVariableArray<FsmFloat>(fsm.Variables.FloatVariables, name);
	}

	[PublicAPI]
	public static FsmInt? FindIntVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.FindIntVariable(name);
	}

	[PublicAPI]
	public static FsmInt? FindIntVariable(this Fsm fsm, string name)
	{
		return FindInVariableArray<FsmInt>(fsm.Variables.IntVariables, name);
	}

	[PublicAPI]
	public static FsmBool? FindBoolVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.FindBoolVariable(name);
	}

	[PublicAPI]
	public static FsmBool? FindBoolVariable(this Fsm fsm, string name)
	{
		return FindInVariableArray<FsmBool>(fsm.Variables.BoolVariables, name);
	}

	[PublicAPI]
	public static FsmString? FindStringVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.FindStringVariable(name);
	}

	[PublicAPI]
	public static FsmString? FindStringVariable(this Fsm fsm, string name)
	{
		return FindInVariableArray<FsmString>(fsm.Variables.StringVariables, name);
	}

	[PublicAPI]
	public static FsmVector2? FindVector2Variable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.FindVector2Variable(name);
	}

	[PublicAPI]
	public static FsmVector2? FindVector2Variable(this Fsm fsm, string name)
	{
		return FindInVariableArray<FsmVector2>(fsm.Variables.Vector2Variables, name);
	}

	[PublicAPI]
	public static FsmVector3? FindVector3Variable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.FindVector3Variable(name);
	}

	[PublicAPI]
	public static FsmVector3? FindVector3Variable(this Fsm fsm, string name)
	{
		return FindInVariableArray<FsmVector3>(fsm.Variables.Vector3Variables, name);
	}

	[PublicAPI]
	public static FsmColor? FindColorVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.FindColorVariable(name);
	}

	[PublicAPI]
	public static FsmColor? FindColorVariable(this Fsm fsm, string name)
	{
		return FindInVariableArray<FsmColor>(fsm.Variables.ColorVariables, name);
	}

	[PublicAPI]
	public static FsmRect? FindRectVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.FindRectVariable(name);
	}

	[PublicAPI]
	public static FsmRect? FindRectVariable(this Fsm fsm, string name)
	{
		return FindInVariableArray<FsmRect>(fsm.Variables.RectVariables, name);
	}

	[PublicAPI]
	public static FsmQuaternion? FindQuaternionVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.FindQuaternionVariable(name);
	}

	[PublicAPI]
	public static FsmQuaternion? FindQuaternionVariable(this Fsm fsm, string name)
	{
		return FindInVariableArray<FsmQuaternion>(fsm.Variables.QuaternionVariables, name);
	}

	[PublicAPI]
	public static FsmGameObject? FindGameObjectVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.FindGameObjectVariable(name);
	}

	[PublicAPI]
	public static FsmGameObject? FindGameObjectVariable(this Fsm fsm, string name)
	{
		return FindInVariableArray<FsmGameObject>(fsm.Variables.GameObjectVariables, name);
	}

	[PublicAPI]
	public static FsmFloat GetFloatVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.GetFloatVariable(name);
	}

	[PublicAPI]
	public static FsmFloat GetFloatVariable(this Fsm fsm, string name)
	{
		FsmFloat val = fsm.FindFloatVariable(name);
		if (val != null)
		{
			return val;
		}
		return fsm.AddFloatVariable(name);
	}

	[PublicAPI]
	public static FsmInt GetIntVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.GetIntVariable(name);
	}

	[PublicAPI]
	public static FsmInt GetIntVariable(this Fsm fsm, string name)
	{
		FsmInt val = fsm.FindIntVariable(name);
		if (val != null)
		{
			return val;
		}
		return fsm.AddIntVariable(name);
	}

	[PublicAPI]
	public static FsmBool GetBoolVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.GetBoolVariable(name);
	}

	[PublicAPI]
	public static FsmBool GetBoolVariable(this Fsm fsm, string name)
	{
		FsmBool val = fsm.FindBoolVariable(name);
		if (val != null)
		{
			return val;
		}
		return fsm.AddBoolVariable(name);
	}

	[PublicAPI]
	public static FsmString GetStringVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.GetStringVariable(name);
	}

	[PublicAPI]
	public static FsmString GetStringVariable(this Fsm fsm, string name)
	{
		FsmString val = fsm.FindStringVariable(name);
		if (val != null)
		{
			return val;
		}
		return fsm.AddStringVariable(name);
	}

	[PublicAPI]
	public static FsmVector2 GetVector2Variable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.GetVector2Variable(name);
	}

	[PublicAPI]
	public static FsmVector2 GetVector2Variable(this Fsm fsm, string name)
	{
		FsmVector2 val = fsm.FindVector2Variable(name);
		if (val != null)
		{
			return val;
		}
		return fsm.AddVector2Variable(name);
	}

	[PublicAPI]
	public static FsmVector3 GetVector3Variable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.GetVector3Variable(name);
	}

	[PublicAPI]
	public static FsmVector3 GetVector3Variable(this Fsm fsm, string name)
	{
		FsmVector3 val = fsm.FindVector3Variable(name);
		if (val != null)
		{
			return val;
		}
		return fsm.AddVector3Variable(name);
	}

	[PublicAPI]
	public static FsmColor GetColorVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.GetColorVariable(name);
	}

	[PublicAPI]
	public static FsmColor GetColorVariable(this Fsm fsm, string name)
	{
		FsmColor val = fsm.FindColorVariable(name);
		if (val != null)
		{
			return val;
		}
		return fsm.AddColorVariable(name);
	}

	[PublicAPI]
	public static FsmRect GetRectVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.GetRectVariable(name);
	}

	[PublicAPI]
	public static FsmRect GetRectVariable(this Fsm fsm, string name)
	{
		FsmRect val = fsm.FindRectVariable(name);
		if (val != null)
		{
			return val;
		}
		return fsm.AddRectVariable(name);
	}

	[PublicAPI]
	public static FsmQuaternion GetQuaternionVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.GetQuaternionVariable(name);
	}

	[PublicAPI]
	public static FsmQuaternion GetQuaternionVariable(this Fsm fsm, string name)
	{
		FsmQuaternion val = fsm.FindQuaternionVariable(name);
		if (val != null)
		{
			return val;
		}
		return fsm.AddQuaternionVariable(name);
	}

	[PublicAPI]
	public static FsmGameObject GetGameObjectVariable(this PlayMakerFSM fsm, string name)
	{
		return fsm.Fsm.GetGameObjectVariable(name);
	}

	[PublicAPI]
	public static FsmGameObject GetGameObjectVariable(this Fsm fsm, string name)
	{
		FsmGameObject val = fsm.FindGameObjectVariable(name);
		if (val != null)
		{
			return val;
		}
		return fsm.AddGameObjectVariable(name);
	}
}
