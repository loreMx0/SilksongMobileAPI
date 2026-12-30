using System;
using System.Runtime.CompilerServices;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace SilkGoddess.Behaviours;

internal class SilkHand : MonoBehaviour
{
	private static GameObject? _cachedHandObjA;

	private static PlayMakerFSM? _cachedHandFsmA;

	private static GameObject? _cachedHandObjB;

	private static PlayMakerFSM? _cachedHandFsmB;

	private GameObject Silk = null!;

	private GameObject PinL1 = null!;

	private GameObject PinR1 = null!;

	private GameObject PinM1 = null!;

	private GameObject PinL2 = null!;

	private GameObject PinR2 = null!;

	private GameObject PinM2 = null!;

	private GameObject PinL3 = null!;

	private GameObject PinR3 = null!;

	private GameObject PinM3 = null!;

	private GameObject[] newPins = null!;

	private GameObject[] Pins = null!;

	private PlayMakerFSM?[] _pinFsms = null!;

	private PlayMakerFSM _control = null!;

	private FsmFloat rotation = new FsmFloat("Rotation")
	{
		value = 0f
	};

	private FsmFloat silkX = new FsmFloat("Silk X")
	{
		value = 40f
	};

	private FsmFloat silkY = new FsmFloat("Silk Y")
	{
		value = 140f
	};

	private FsmString attack = new FsmString("ATTACK")
	{
		value = "ATTACK"
	};

	private static void RegisterHandFsm(GameObject handObj, PlayMakerFSM fsm)
	{
		if ((UnityEngine.Object)_cachedHandObjA == (UnityEngine.Object)null || (UnityEngine.Object)_cachedHandObjA == (UnityEngine.Object)handObj)
		{
			_cachedHandObjA = handObj;
			_cachedHandFsmA = fsm;
		}
		else
		{
			_cachedHandObjB = handObj;
			_cachedHandFsmB = fsm;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static PlayMakerFSM? GetHandControlFsm(GameObject? handObj)
	{
		if ((UnityEngine.Object)handObj == (UnityEngine.Object)null)
		{
			return null;
		}
		if (handObj == _cachedHandObjA && (UnityEngine.Object)_cachedHandFsmA != (UnityEngine.Object)null)
		{
			return _cachedHandFsmA;
		}
		if (handObj == _cachedHandObjB && (UnityEngine.Object)_cachedHandFsmB != (UnityEngine.Object)null)
		{
			return _cachedHandFsmB;
		}
		return FSMUtility.LocateMyFSM(handObj, "Hand Control");
	}

	private void Awake()
	{
		_control = FSMUtility.LocateMyFSM(((Component)this).gameObject, "Hand Control");
		_control.EnsureFsmLoaded();
		RegisterHandFsm(((Component)this).gameObject, _control);
		Silk = ((Component)((Component)this).gameObject.transform.parent).gameObject;
		PinL1 = ((Component)((Component)this).gameObject.transform.Find("Finger Blade L")).gameObject;
		PinR1 = ((Component)((Component)this).gameObject.transform.Find("Finger Blade R")).gameObject;
		PinM1 = ((Component)((Component)this).gameObject.transform.Find("Finger Blade M")).gameObject;
		PinL2 = UnityEngine.Object.Instantiate<GameObject>(PinL1, ((Component)this).gameObject.transform);
		PinR2 = UnityEngine.Object.Instantiate<GameObject>(PinR1, ((Component)this).gameObject.transform);
		PinM2 = UnityEngine.Object.Instantiate<GameObject>(PinM1, ((Component)this).gameObject.transform);
		PinL3 = UnityEngine.Object.Instantiate<GameObject>(PinL1, ((Component)this).gameObject.transform);
		PinR3 = UnityEngine.Object.Instantiate<GameObject>(PinR1, ((Component)this).gameObject.transform);
		PinM3 = UnityEngine.Object.Instantiate<GameObject>(PinM1, ((Component)this).gameObject.transform);
		newPins = new GameObject[6] { PinL2, PinR2, PinM2, PinL3, PinR3, PinM3 };
		GameObject[] array = new GameObject[6] { PinL1, PinR1, PinM1, PinL1, PinR1, PinM1 };
		Pins = new GameObject[9] { PinL1, PinM1, PinR1, PinL2, PinM2, PinR2, PinL3, PinM3, PinR3 };

		for (int i = 0; i < newPins.Length; i++)
		{
			GameObject val = newPins[i];
			GameObject sourceRoot = array[i];
			Transform transform = val.transform;
			transform.position += new Vector3(UnityEngine.Random.Range(-3f, 3f), UnityEngine.Random.Range(-3f, 3f), 0f);
			PlayMakerFSM val2 = FSMUtility.LocateMyFSM(val, "Control");
			val2.EnsureFsmLoaded();
			FsmHelpers.RemapClonedFsmVariables(val2, sourceRoot, val);
			val2.GetState("Init")?.RemoveAction(1);
			val2.GetState("Init")?.LockState();
			val2.fsm.GetFsmGameObject("Silk Boss").value = Silk;
			val2.SetState("Pause");
		}

		PlayMakerFSM?[] pinFsms = new PlayMakerFSM?[Pins.Length];
		for (int j = 0; j < Pins.Length; j++)
		{
			GameObject val3 = Pins[j];
			pinFsms[j] = FSMUtility.LocateMyFSM(val3, "Control");
			pinFsms[j]?.EnsureFsmLoaded();
			Rigidbody2D[] componentsInChildren = val3.GetComponentsInChildren<Rigidbody2D>(true);
			foreach (Rigidbody2D val4 in componentsInChildren)
			{
				if ((UnityEngine.Object)val4 != (UnityEngine.Object)null)
				{
					val4.collisionDetectionMode = (CollisionDetectionMode2D)1;
				}
			}
			val3.AddComponent<SilkPin>();
		}
		_pinFsms = pinFsms;
		ActionEdit();
	}

	private PlayMakerFSM? EnsurePinReadyForAttack(int pinIdx, bool forcePause = false)
	{
		if (pinIdx < 0 || pinIdx >= Pins.Length)
		{
			return null;
		}
		GameObject pin = Pins[pinIdx];
		if ((UnityEngine.Object)pin == (UnityEngine.Object)null)
		{
			return null;
		}
		if (!pin.activeSelf)
		{
			pin.SetActive(true);
		}
		PlayMakerFSM? pinFsm = (_pinFsms != null && pinIdx < _pinFsms.Length) ? _pinFsms[pinIdx] : null;
		if ((UnityEngine.Object?)(object?)pinFsm == (UnityEngine.Object)null)
		{
			pinFsm = FSMUtility.LocateMyFSM(pin, "Control");
			if (_pinFsms != null && pinIdx < _pinFsms.Length)
			{
				_pinFsms[pinIdx] = pinFsm;
			}
		}
		if ((UnityEngine.Object?)(object?)pinFsm == (UnityEngine.Object)null)
		{
			return null;
		}
		pinFsm.EnsureFsmLoaded();
		string activeState = pinFsm.ActiveStateName ?? string.Empty;
		if (forcePause)
		{
			if (activeState != "Pause")
			{
				pinFsm.SetState("Pause");
			}
		}
		else if (activeState != "Pause" && activeState != "Prepare")
		{
			pinFsm.SetState("Pause");
		}
		return pinFsm;
	}

	private void ForceAllPinsReady()
	{
		for (int i = 0; i < Pins.Length; i++)
		{
			PlayMakerFSM? fsm = EnsurePinReadyForAttack(i, forcePause: true);
			if ((UnityEngine.Object?)(object?)fsm != (UnityEngine.Object)null)
			{
				FsmFloat? rotVar = fsm!.Fsm?.GetFsmFloat("Attack Rotation");
				if (rotVar != null)
				{
					rotVar.Value = 0f;
				}
			}
		}
	}

	private void DispatchRadialSwipe()
	{
		GameObject? bossObj = _control.Fsm.GetFsmGameObject("Silk Boss")?.Value ?? Silk;
		Vector3 bossPos = ((UnityEngine.Object?)bossObj != (UnityEngine.Object)null)
			? bossObj!.transform.position
			: new Vector3(40f, 138f, 0f);
		float cx = bossPos.x;
		float cy = Mathf.Clamp(bossPos.y + 2f, 130f, 152f);
		silkX.Value = cx;
		silkY.Value = cy;

		// Deterministic starting angle offset and strict [0, 360) wrap so every single needle in the 9-pin 360-degree ring
		// starts from Pause, receives its exact angle & coordinates, and never triggers the > 400f Thread Storm check!
		float baseAngle = UnityEngine.Random.Range(0f, 40f);
		for (int rIdx = 0; rIdx < Pins.Length; rIdx++)
		{
			PlayMakerFSM? pinFsm = EnsurePinReadyForAttack(rIdx, forcePause: true);
			if ((UnityEngine.Object?)(object?)pinFsm == (UnityEngine.Object)null)
			{
				continue;
			}

			float pinAngle = Mathf.Repeat(baseAngle + (float)rIdx * 40f, 360f);
			float rad = pinAngle * (MathF.PI / 180f);
			float px = cx - 6f * Mathf.Cos(rad);
			float py = cy - 6f * Mathf.Sin(rad);

			FsmFloat? rotVar = pinFsm!.Fsm.GetFsmFloat("Attack Rotation");
			if (rotVar != null)
			{
				rotVar.Value = pinAngle;
			}
			FsmFloat? axVar = pinFsm.Fsm.GetFsmFloat("Attack X");
			if (axVar != null)
			{
				axVar.Value = px;
			}
			FsmFloat? ayVar = pinFsm.Fsm.GetFsmFloat("Attack Y");
			if (ayVar != null)
			{
				ayVar.Value = py;
			}

			pinFsm.SendEvent("ATTACK");
			if ((pinFsm.ActiveStateName ?? string.Empty) == "Pause")
			{
				pinFsm.SetState("Set Attack");
			}
		}
	}

	private void ActionEdit()
	{
		FsmState state = _control.GetState("Stomp")!;
		FsmState state2 = _control.GetState("Swipe R")!;
		FsmState state3 = _control.GetState("Swipe L")!;
		FsmState state4 = _control.AddState("Radial Swipe");
		state4.AddTransition("FINISHED", "Attack Ready Frame");
		FsmState state5 = _control.AddState("Thread Storm");
		state5.AddTransition("FINISHED", "Attack Ready Frame");
		FsmGameObject fsmGameObject = _control.Fsm.GetFsmGameObject("Silk Boss");
		FsmBool fsmBool = _control.Fsm.GetFsmBool("Ready");
		FsmFloat attackX = _control.Fsm.GetFsmFloat("Attack X");
		FsmFloat attackY = _control.Fsm.GetFsmFloat("Attack Y");
		FsmString fsmString = _control.fsm.GetFsmString("Swipe R Event");
		FsmString fsmString2 = _control.fsm.GetFsmString("Swipe L Event");
		FsmString fsmString3 = _control.fsm.GetFsmString("Stomp Event");
		state3.GetAction<FloatAddRandom>(2)!.addMin = 8f;
		state3.GetAction<FloatAddRandom>(2)!.addMax = 8f;
		state2.GetAction<FloatAddRandom>(2)!.addMin = -8f;
		state2.GetAction<FloatAddRandom>(2)!.addMax = -8f;
		FsmState[] array = new FsmState[2] { state3, state2 };
		foreach (FsmState obj in array)
		{
			obj.ClearActionsAfter(2);
			obj.AddMethod((FsmStateAction _) => ForceAllPinsReady());
			obj.AddActions(
				ActionUtils.RandomFloatSetter(attackY, 133f, 134f),
				ActionUtils.FloatSender(PinL1, "Attack Y", attackY),
				ActionUtils.RandomFloatAdder(attackY, 0.5f, 2f),
				ActionUtils.FloatSender(PinM1, "Attack Y", attackY),
				ActionUtils.RandomFloatAdder(attackY, 0.5f, 2f),
				ActionUtils.FloatSender(PinR1, "Attack Y", attackY),
				ActionUtils.RandomFloatAdder(attackY, 3.5f, 4f),
				ActionUtils.FloatSender(PinL2, "Attack Y", attackY),
				ActionUtils.RandomFloatAdder(attackY, 0.5f, 1f),
				ActionUtils.FloatSender(PinM2, "Attack Y", attackY),
				ActionUtils.RandomFloatAdder(attackY, 0.5f, 1f),
				ActionUtils.FloatSender(PinR2, "Attack Y", attackY),
				ActionUtils.RandomFloatAdder(attackY, 3.5f, 4.5f),
				ActionUtils.FloatSender(PinL3, "Attack Y", attackY),
				ActionUtils.RandomFloatAdder(attackY, 0.5f, 1f),
				ActionUtils.FloatSender(PinM3, "Attack Y", attackY),
				ActionUtils.RandomFloatAdder(attackY, 0.5f, 1f),
				ActionUtils.FloatSender(PinR3, "Attack Y", attackY));
		}
		state.ClearActionsAfter(2);
		state.AddMethod((FsmStateAction _) => ForceAllPinsReady());
		state.AddActions(
			ActionUtils.FloatAdder(attackX, -10f),
			ActionUtils.FloatSender(PinL1, "Attack X", attackX),
			ActionUtils.RandomFloatAdder(attackX, 1f, 3.5f),
			ActionUtils.FloatSender(PinM1, "Attack X", attackX),
			ActionUtils.RandomFloatAdder(attackX, 1f, 3.5f),
			ActionUtils.FloatSender(PinR1, "Attack X", attackX),
			ActionUtils.RandomFloatAdder(attackX, 1f, 3.5f),
			ActionUtils.FloatSender(PinL2, "Attack X", attackX),
			ActionUtils.RandomFloatAdder(attackX, 1f, 3.5f),
			ActionUtils.FloatSender(PinM2, "Attack X", attackX),
			ActionUtils.RandomFloatAdder(attackX, 1f, 3.5f),
			ActionUtils.FloatSender(PinR2, "Attack X", attackX),
			ActionUtils.RandomFloatAdder(attackX, 1f, 3.5f),
			ActionUtils.FloatSender(PinL3, "Attack X", attackX),
			ActionUtils.RandomFloatAdder(attackX, 1f, 3.5f),
			ActionUtils.FloatSender(PinM3, "Attack X", attackX),
			ActionUtils.RandomFloatAdder(attackX, 1f, 3.5f),
			ActionUtils.FloatSender(PinR3, "Attack X", attackX));

		// Circular Thread Attack ("Radial Swipe") — deterministic 100% 9-pin circle completion!
		state4.AddAction(ActionUtils.BoolSetter(fsmBool, value: false));
		state4.AddMethod((FsmStateAction _) => DispatchRadialSwipe());
		state4.AddAction(ActionUtils.Waiter(0.65f));

		state5.AddActions(ActionUtils.BoolSetter(fsmBool, value: false));
		state5.AddMethod((FsmStateAction _) => ForceAllPinsReady());
		GameObject[] pins = Pins;
		foreach (GameObject val in pins)
		{
			state.AddActions(ActionUtils.DirectPinEventSender(val, fsmString3));
			state3.AddActions(ActionUtils.FloatSender(val, "Attack X", attackX), ActionUtils.DirectPinEventSender(val, fsmString2));
			state2.AddActions(ActionUtils.FloatSender(val, "Attack X", attackX), ActionUtils.DirectPinEventSender(val, fsmString));
			state5.AddActions(
				ActionUtils.RandomFloatSetter(attackX, 20f, 55f),
				ActionUtils.RandomFloatSetter(attackY, 133f, 150f),
				ActionUtils.RandomFloatSetter(rotation, 720f, 1080f),
				ActionUtils.FloatSender(val, "Attack X", attackX),
				ActionUtils.FloatSender(val, "Attack Y", attackY),
				ActionUtils.FloatSender(val, "Attack Rotation", rotation),
				ActionUtils.DirectPinEventSender(val, attack));
		}
		state5.AddAction(ActionUtils.Waiter(0.65f));
		state.LockState();
		state2.LockState();
		state3.LockState();
		state4.LockState();
		state5.LockState();
	}
}
