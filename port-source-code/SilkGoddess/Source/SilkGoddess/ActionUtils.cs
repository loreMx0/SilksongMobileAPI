using System;
using System.Reflection;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace SilkGoddess;

internal static class ActionUtils
{
	private sealed class DirectFsmFloatCopyAction : FsmStateAction
	{
		private readonly FsmFloat _source;

		private readonly FsmFloat _destination;

		public DirectFsmFloatCopyAction(FsmFloat source, FsmFloat destination)
		{
			_source = source;
			_destination = destination;
		}

		public override void OnEnter()
		{
			_destination.Value = _source.Value;
			((FsmStateAction)this).Finish();
		}
	}

	private sealed class DirectFsmBoolCopyAction : FsmStateAction
	{
		private readonly FsmBool _source;

		private readonly FsmBool _destination;

		public DirectFsmBoolCopyAction(FsmBool source, FsmBool destination)
		{
			_source = source;
			_destination = destination;
		}

		public override void OnEnter()
		{
			_destination.Value = _source.Value;
			((FsmStateAction)this).Finish();
		}
	}

	private sealed class DirectFsmEventSendAction : FsmStateAction
	{
		private readonly PlayMakerFSM _targetFsm;

		private readonly FsmString _eventName;

		public DirectFsmEventSendAction(PlayMakerFSM targetFsm, FsmString eventName)
		{
			_targetFsm = targetFsm;
			_eventName = eventName;
		}

		public override void OnEnter()
		{
			_targetFsm.SendEvent(_eventName.Value);
			((FsmStateAction)this).Finish();
		}
	}

	public static void ClearActionsAfter(this FsmState source, int index)
	{
		source.EnsureStateLoaded();
		FsmStateAction[] array = source.Actions ?? Array.Empty<FsmStateAction>();
		if (index < 0 || index >= array.Length)
		{
			InternalLogger.LogWarn($"[absg] ClearActionsAfter({index}) out of range on state '{source.Name}' (len={array.Length})");
			return;
		}
		Array.Resize(ref array, index + 1);
		source.Actions = array;
		source.LockState();
	}

	public static void CloneActionsAndTransitions(FsmState source, FsmState target)
	{
		FsmStateAction[] actions = source.Actions;
		FsmTransition[] transitions = source.Transitions;
		target.Actions = new FsmStateAction[actions.Length];
		target.Transitions = new FsmTransition[transitions.Length];
		for (int i = 0; i < actions.Length; i++)
		{
			FsmStateAction originalActions = actions[i];
			target.Actions[i] = CloneAction(originalActions);
		}
		for (int j = 0; j < transitions.Length; j++)
		{
			FsmTransition originaltransitions = transitions[j];
			target.Transitions[j] = CloneTransition(originaltransitions);
		}
	}

	internal static FsmStateAction CloneAction(FsmStateAction originalActions)
	{
		Type type = ((object)originalActions).GetType();
		FsmStateAction val = (FsmStateAction)Activator.CreateInstance(type);
		FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		foreach (FieldInfo fieldInfo in fields)
		{
			fieldInfo.SetValue(val, fieldInfo.GetValue(originalActions));
		}
		return val;
	}

	private static FsmTransition CloneTransition(FsmTransition originaltransitions)
	{
		Type type = ((object)originaltransitions).GetType();
		FsmTransition val = (FsmTransition)Activator.CreateInstance(type);
		FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		foreach (FieldInfo fieldInfo in fields)
		{
			fieldInfo.SetValue(val, fieldInfo.GetValue(originaltransitions));
		}
		return val;
	}

	internal static FsmStateAction RandomFloatAdder(FsmFloat target, float min, float max)
	{
		return (FsmStateAction)new FloatAddRandom
		{
			floatVariable = target,
			addMin = min,
			addMax = max
		};
	}

	internal static FsmStateAction RandomFloatSetter(FsmFloat target, float min, float max)
	{
		return (FsmStateAction)new RandomFloat
		{
			min = min,
			max = max,
			storeResult = target
		};
	}

	internal static FsmStateAction FloatAdder(FsmFloat target, float value)
	{
		return (FsmStateAction)new FloatAdd
		{
			floatVariable = target,
			add = value
		};
	}

	internal static FsmStateAction FloatSetter(FsmFloat target, FsmFloat value)
	{
		return (FsmStateAction)new SetFloatValue
		{
			floatVariable = target,
			floatValue = value,
			everyFrame = false
		};
	}

	internal static FsmStateAction BoolSetter(FsmBool target, bool value)
	{
		return (FsmStateAction)new SetBoolValue
		{
			boolVariable = target,
			boolValue = value,
			everyFrame = false
		};
	}

	internal static FsmStateAction BoolSender(GameObject target, string name, FsmBool value)
	{
		if ((UnityEngine.Object)target != (UnityEngine.Object)null)
		{
			FsmBool val = FSMUtility.LocateMyFSM(target, "Control")?.FindBoolVariable(name);
			if (val != null)
			{
				return (FsmStateAction)(object)new DirectFsmBoolCopyAction(value, val);
			}
		}
		return (FsmStateAction)new SetFsmBool
		{
			gameObject = new FsmOwnerDefault
			{
				OwnerOption = (OwnerDefaultOption)1,
				GameObject = target
			},
			fsmName = "Control",
			variableName = name,
			setValue = value,
			everyFrame = false
		};
	}

	internal static FsmStateAction FloatSender(GameObject target, string name, FsmFloat num)
	{
		if ((UnityEngine.Object)target != (UnityEngine.Object)null)
		{
			FsmFloat val = FSMUtility.LocateMyFSM(target, "Control")?.FindFloatVariable(name);
			if (val != null)
			{
				return (FsmStateAction)(object)new DirectFsmFloatCopyAction(num, val);
			}
		}
		return (FsmStateAction)new SetFsmFloat
		{
			gameObject = new FsmOwnerDefault
			{
				OwnerOption = (OwnerDefaultOption)1,
				GameObject = target
			},
			fsmName = "Control",
			variableName = name,
			setValue = num,
			everyFrame = false
		};
	}

	internal static FsmStateAction DirectPinEventSender(GameObject target, FsmString pinevent)
	{
		if ((UnityEngine.Object)target != (UnityEngine.Object)null)
		{
			PlayMakerFSM val = FSMUtility.LocateMyFSM(target, "Control");
			if ((UnityEngine.Object)val != (UnityEngine.Object)null)
			{
				return (FsmStateAction)(object)new DirectFsmEventSendAction(val, pinevent);
			}
		}
		return EventSenderWithDelay(target, pinevent, 0f);
	}

	internal static FsmStateAction EventSender(FsmGameObject pintarget, FsmString pinevent)
	{
		return EventSenderWithDelay(pintarget, pinevent, 0f);
	}

	internal static FsmStateAction EventSenderWithDelay(FsmGameObject pintarget, FsmString pinevent, float delay)
	{
		return (FsmStateAction)new SendEventByName
		{
			eventTarget = new FsmEventTarget
			{
				target = (FsmEventTarget.EventTarget)1,
				gameObject = new FsmOwnerDefault
				{
					OwnerOption = (OwnerDefaultOption)1,
					GameObject = pintarget
				}
			},
			sendEvent = pinevent,
			delay = delay,
			everyFrame = false
		};
	}

	internal static FsmStateAction SelfEventSender(FsmString pinevent)
	{
		return (FsmStateAction)new SendEventByName
		{
			eventTarget = new FsmEventTarget
			{
				target = (FsmEventTarget.EventTarget)0
			},
			sendEvent = pinevent,
			delay = 0f,
			everyFrame = false
		};
	}

	internal static FsmStateAction SelfAnimatorPosition(FsmFloat x, FsmFloat y, FsmFloat z)
	{
		return (FsmStateAction)new AnimatePositionTo
		{
			gameObject = new FsmOwnerDefault
			{
				OwnerOption = (OwnerDefaultOption)0
			},
			toValue = new FsmVector3
			{
				UseVariable = true,
				Value = new Vector3(x.value, y.value, z.value)
			},
			objectTransform = null,
			localSpace = false,
			time = 2f,
			finishEvent = FsmEvent.Finished
		};
	}

	internal static FsmStateAction Waiter(float seconds)
	{
		return (FsmStateAction)new Wait
		{
			time = seconds,
			finishEvent = FsmEvent.Finished
		};
	}

	internal static FsmStateAction WaiterWithEvent(float seconds, FsmEvent waitevent)
	{
		return (FsmStateAction)new Wait
		{
			time = seconds,
			finishEvent = waitevent
		};
	}

	internal static FsmStateAction Passer(FsmEvent eventname)
	{
		return (FsmStateAction)new NextFrameEvent
		{
			sendEvent = eventname
		};
	}

	internal static FsmStateAction PositionGetter(FsmGameObject target, FsmFloat x, FsmFloat y)
	{
		return (FsmStateAction)new GetPosition
		{
			gameObject = new FsmOwnerDefault
			{
				OwnerOption = (OwnerDefaultOption)1,
				GameObject = target
			},
			vector = new Vector3(0f, 0f, 0f),
			x = x,
			y = y,
			z = 0f,
			everyFrame = false,
			space = (Space)0
		};
	}

	internal static FsmStateAction SimpleRandomEvent(FsmEvent[] events)
	{
		int num = events.Length;
		FsmFloat[] array = new FsmFloat[num];
		FsmInt[] array2 = new FsmInt[num];
		FsmInt[] array3 = new FsmInt[num];
		for (int i = 0; i < num; i++)
		{
			array[i] = 1f;
			array2[i] = 3;
			array3[i] = 5;
		}
		return (FsmStateAction)new SendRandomEventV4
		{
			events = events,
			weights = array,
			eventMax = array2,
			missedMax = array3,
			activeBool = false
		};
	}
}
