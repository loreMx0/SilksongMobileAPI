using System;
using System.Collections;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace SilkGoddess.Behaviours;

[RequireComponent(typeof(tk2dSpriteAnimator))]
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(PlayMakerFSM))]
internal class SilkGod : MonoBehaviour
{
	private static readonly WaitForSeconds Wait06 = new WaitForSeconds(0.6f);

	private static readonly WaitForSeconds Wait025 = new WaitForSeconds(0.25f);

	private static readonly WaitForSeconds Wait01 = new WaitForSeconds(0.1f);

	private static readonly Vector3 WraithScale20 = new Vector3(2f, 2f, 2f);

	private static readonly Vector3 WraithScale18 = new Vector3(1.8f, 1.8f, 1.8f);

	private tk2dSpriteAnimator _anim = null!;

	private Rigidbody2D _body = null!;

	private PlayMakerFSM _control = null!;

	private PlayMakerFSM _attack = null!;

	private PlayMakerFSM _phase = null!;

	private float zlayer;

	private FsmGameObject first = null!;

	private FsmGameObject second = null!;

	private GameObject? wraith;

	private void Awake()
	{
		PatchHelper.CheckAndFixLayerMatrix();
		_anim = ((Component)this).GetComponent<tk2dSpriteAnimator>();
		_body = ((Component)this).GetComponent<Rigidbody2D>();
		_control = FSMUtility.LocateMyFSM(((Component)this).gameObject, "Control");
		_attack = FSMUtility.LocateMyFSM(((Component)this).gameObject, "Attack Control");
		_phase = FSMUtility.LocateMyFSM(((Component)this).gameObject, "Phase Control");
		_control.EnsureFsmLoaded();
		_attack.EnsureFsmLoaded();
		_phase.EnsureFsmLoaded();
		zlayer = ((Component)this).gameObject.transform.position.z - 0.1f;
		Transform? parent = ((Component)this).gameObject.transform.parent;
		Transform? val2 = null;
		if ((UnityEngine.Object?)parent != (UnityEngine.Object)null)
		{
			Transform? val = parent.Find("Boss Title");
			val2 = ((val != null) ? val.Find("Title Text") : null);
		}
		if ((UnityEngine.Object?)val2 != (UnityEngine.Object)null)
		{
			Transform val3 = val2!.Find("Silk_Title_Text");
			if ((UnityEngine.Object)val3 != (UnityEngine.Object)null)
			{
				((Component)val3).gameObject.SetActive(true);
			}
			Transform val4 = val2.Find("Silk_Title_Image");
			if ((UnityEngine.Object)val4 != (UnityEngine.Object)null)
			{
				((Component)val4).gameObject.SetActive(false);
			}
		}
		if (AssetManager.IsReady)
		{
			ImportLoader.SetupTemplates();
		}
		wraith = ImportLoader.GetWraith();
		HealthandPhase();
		SpeedModifier();
		SendCustomAttacks();
		if (AssetManager.IsReady && (UnityEngine.Object)wraith != (UnityEngine.Object)null)
		{
			((MonoBehaviour)this).StartCoroutine(Wraith.PrewarmPoolGradual(6));
		}
		else
		{
			((MonoBehaviour)this).StartCoroutine(WaitForAssetsFallback());
		}
	}

	private IEnumerator WaitForAssetsFallback()
	{
		float timer = 0f;
		while (!AssetManager.IsReady && timer < 20f)
		{
			yield return Wait01;
			timer += 0.1f;
		}
		if (AssetManager.IsReady)
		{
			ImportLoader.SetupTemplates();
			wraith = ImportLoader.GetWraith();
			yield return Wraith.PrewarmPoolGradual(6);
		}
	}

	private void HealthandPhase()
	{
		try
		{
			FsmState? state = _phase.GetState("Set P1");
			if (state != null)
			{
				SetFsmFloat? firstActionOfType = state.GetFirstActionOfType<SetFsmFloat>();
				if (firstActionOfType != null)
				{
					firstActionOfType.setValue = 0.1f;
				}
				state.LockState();
			}
			FsmState? state2 = _phase.GetState("Set P2");
			if (state2 != null)
			{
				SetFsmFloat? firstActionOfType2 = state2.GetFirstActionOfType<SetFsmFloat>();
				if (firstActionOfType2 != null)
				{
					firstActionOfType2.setValue = 0.1f;
				}
				state2.LockState();
			}
			FsmState? state3 = _phase.GetState("Set P3");
			if (state3 != null)
			{
				state3.AddAction((FsmStateAction)new SetFsmBool
				{
					gameObject = new FsmOwnerDefault
					{
						OwnerOption = (OwnerDefaultOption)0
					},
					fsmName = "Attack Control",
					variableName = "Can Spike Pull",
					setValue = false
				});
				state3.LockState();
			}
			FsmState? state4 = _phase.GetState("Set P4");
			if (state4 != null)
			{
				SetFsmFloat? firstActionOfType3 = state4.GetFirstActionOfType<SetFsmFloat>();
				if (firstActionOfType3 != null)
				{
					firstActionOfType3.setValue = 0.2f;
				}
				state4.LockState();
			}
			FsmState? state5 = _phase.GetState("BG Break Sequence");
			if (state5 != null)
			{
				state5.AddAction(new InvokeMethod(RagePhase));
				state5.LockState();
			}
			FsmState? state6 = _control.GetState("Rerise Up");
			if (state6 != null)
			{
				state6.AddMethod((FsmStateAction _) =>
				{
					Wraith.SpawnPrewarmed(new Vector3(26f, 120f, 0f), WraithScale20)?.RiseUp();
					Wraith.SpawnPrewarmed(new Vector3(48f, 120f, 0f), WraithScale20)?.RiseUp();
				});
				state6.LockState();
			}
			FsmState? state7 = _control.GetState("Stun Stagger");
			if (state7 != null)
			{
				state7.AddMethod((FsmStateAction _) =>
				{
					((MonoBehaviour)this).StopAllCoroutines();
				});
				state7.LockState();
			}
			_phase.fsm.GetFsmInt("P1 HP").Value = 50;
			_phase.fsm.GetFsmInt("P2 HP").Value = 250;
			_phase.fsm.GetFsmInt("P3 HP").Value = 400;
			_phase.fsm.GetFsmInt("P4 HP").Value = 500;
			_phase.fsm.GetFsmInt("P5 HP").Value = 400;
			_phase.fsm.GetFsmInt("P6 HP").Value = 400;
		}
		catch (Exception arg)
		{
			InternalLogger.LogError($"[absg] HealthandPhase error: {arg}");
		}
	}

	private void SpeedModifier()
	{
		string[] array = new string[6] { "Drift B", "Drift F", "Dash", "Dash Antic", "Turn Recover", "Drift F Recover" };
		foreach (string text in array)
		{
			tk2dSpriteAnimationClip clipByName = _anim.Library.GetClipByName(text);
			if (clipByName != null)
			{
				clipByName.fps = 40f;
			}
		}
		array = new string[2] { "DashSlash Antic", "DashSlash" };
		foreach (string text2 in array)
		{
			tk2dSpriteAnimationClip clipByName2 = _anim.Library.GetClipByName(text2);
			if (clipByName2 != null)
			{
				clipByName2.fps = 12f;
			}
		}
		SetWaitAndLock(_control, "Dash Recover", 0.2f);
		SetWaitAndLock(_attack, "Spike Lift Aim 2", 0f);
		SetWaitAndLock(_attack, "Spike Lift Aim", 0f);
		SetWaitAndLock(_attack, "Move Restart 3", 0.25f);
		SetWaitAndLock(_attack, "Rubble Pull Recover", 0.1f);
		SetWaitAndLock(_attack, "Spike Lift Intro", 0.1f);
		SetWaitAndLock(_attack, "Slash End", 0.1f);
		SetWaitAndLock(_attack, "Move Restart", 0.2f);
		FsmState? state = _attack.GetState("Dash Attack");
		if (state != null)
		{
			AccelerateToXByScale? firstActionOfType = state.GetFirstActionOfType<AccelerateToXByScale>();
			if (firstActionOfType != null)
			{
				firstActionOfType.accelerationFactor = 10f;
				firstActionOfType.targetSpeed = -80f;
			}
			state.LockState();
		}
		_attack.fsm.GetFsmBool("Double Web Strand").Value = true;
		FsmState? state2 = _attack.GetState("Rubble Attack?");
		if (state2 == null)
		{
			return;
		}
		SendRandomEventV4? action = state2.GetAction<SendRandomEventV4>(4);
		if (action != null)
		{
			action.weights[0] = 1f;
			action.weights[1] = 0.3f;
			action.eventMax[0] = 5;
			action.missedMax[1] = 5;
		}
		state2.LockState();
		FsmState? state3 = _attack.GetState("Rubble Hero R");
		if (state3 != null)
		{
			SendRandomEventV4? action2 = state3.GetAction<SendRandomEventV4>(0);
			if (action2 != null)
			{
				action2.weights[2] = 0f;
			}
			state3.LockState();
		}
		FsmState? state4 = _attack.GetState("Rubble Hero L");
		if (state4 != null)
		{
			SendRandomEventV4? action3 = state4.GetAction<SendRandomEventV4>(0);
			if (action3 != null)
			{
				action3.weights[2] = 0f;
			}
			state4.LockState();
		}
		static void SetWaitAndLock(PlayMakerFSM fsm, string stateName, float time)
		{
			FsmState? state5 = fsm.GetState(stateName);
			if (state5 != null)
			{
				Wait? firstActionOfType2 = state5.GetFirstActionOfType<Wait>();
				if (firstActionOfType2 != null)
				{
					firstActionOfType2.time = time;
				}
				state5.LockState();
			}
		}
	}

	private void SendCustomAttacks()
	{
		try
		{
			FsmState? state = _attack.GetState("Hand Ptn Choice");
			FsmState? state2 = _attack.GetState("Swipe Stomp");
			FsmState? state3 = _attack.GetState("Stomp Swipe");
			FsmState? state4 = _attack.GetState("Pincer Stomp");
			FsmState? state5 = _attack.GetState("Pincer Swipe H");
			if (state == null || state2 == null || state3 == null || state4 == null || state5 == null)
			{
				InternalLogger.LogError("[absg] 'Hand Ptn Choice' or base states are null. Cannot inject attacks.");
				return;
			}
			FsmState val = _attack.AddState("Radial Stomp");
			FsmState val2 = _attack.AddState("Stomp Radial");
			FsmState val3 = _attack.AddState("Swipe Storm");
			FsmState val4 = _attack.AddState("Storm Swipe");
			FsmState val5 = _attack.AddState("Swipe Stomp Next");
			FsmState val6 = _attack.AddState("Stomp Swipe Next");
			FsmState val7 = _attack.AddState("Radial Stomp Next");
			FsmState val8 = _attack.AddState("Stomp Radial Next");
			FsmState val9 = _attack.AddState("Swipe Storm Next");
			FsmState val10 = _attack.AddState("Storm Swipe Next");
			FsmState val11 = _attack.AddState("Follow Swipe");
			FsmState val12 = _attack.AddState("Follow Stomp");
			FsmState val13 = _attack.AddState("Follow Storm");
			FsmState val14 = _attack.AddState("Follow Radial");
			first = _attack.fsm.GetFsmGameObject("Primary Hand");
			second = _attack.fsm.GetFsmGameObject("Secondary Hand");
			FsmStateAction[] array = new FsmStateAction[1];
			SendRandomEventV4 val15 = new SendRandomEventV4();
			val15.events = new FsmEvent[8]
			{
				FsmEvent.GetFsmEvent("STOMP SWIPE"),
				FsmEvent.GetFsmEvent("SWIPE STOMP"),
				FsmEvent.GetFsmEvent("PINCER STOMP"),
				FsmEvent.GetFsmEvent("PINCER SWIPE"),
				state.AddTransition("RAD STOMP", "Radial Stomp"),
				state.AddTransition("STOMP RAD", "Stomp Radial"),
				state.AddTransition("STORM SWIPE", "Storm Swipe"),
				state.AddTransition("SWIPE STORM", "Swipe Storm")
			};
			val15.weights = new FsmFloat[8]
			{
				1f,
				1f,
				0.6f,
				0.6f,
				0.8f,
				0.8f,
				0.8f,
				0.8f
			};
			val15.eventMax = new FsmInt[8]
			{
				2,
				2,
				2,
				2,
				2,
				2,
				2,
				2
			};
			val15.missedMax = new FsmInt[8]
			{
				5,
				5,
				5,
				5,
				5,
				5,
				5,
				5
			};
			val15.activeBool = false;
			array[0] = (FsmStateAction)(object)val15;
			state.Actions = array;
			((FsmStateAction)val15).Init(state);
			state2.ChangeTransition("FINISHED", "Swipe Stomp Next");
			state3.ChangeTransition("FINISHED", "Stomp Swipe Next");
			val.AddTransition("FINISHED", "Radial Stomp Next");
			val2.AddTransition("FINISHED", "Stomp Radial Next");
			val4.AddTransition("FINISHED", "Storm Swipe Next");
			val3.AddTransition("FINISHED", "Swipe Storm Next");
			state5.ReplaceAllActions(new InvokeMethod(FirstStorm), new InvokeCoroutine(SecondStorm, wait: true));
			state4.ReplaceAllActions(ActionUtils.EventSender(first, "STOMP FAR L"), ActionUtils.EventSender(second, "STOMP FAR R"), ActionUtils.Waiter(0.6f));
			state2.ReplaceAllActions(ActionUtils.EventSender(first, "SWIPE"), ActionUtils.EventSender(second, "PREPARE"), ActionUtils.EventSenderWithDelay(second, "STOMP", 0.6f), ActionUtils.Waiter(0.85f));
			state3.ReplaceAllActions(ActionUtils.EventSender(first, "STOMP"), ActionUtils.EventSender(second, "PREPARE"), ActionUtils.EventSenderWithDelay(second, "SWIPE", 0.6f), ActionUtils.Waiter(0.85f));
			val.ReplaceAllActions(new InvokeMethod(FirstRadial), ActionUtils.EventSender(second, "PREPARE"), ActionUtils.EventSenderWithDelay(second, "STOMP", 0.6f), ActionUtils.Waiter(0.85f));
			val2.ReplaceAllActions(ActionUtils.EventSender(first, "STOMP"), ActionUtils.EventSender(second, "PREPARE"), new InvokeCoroutine(SecondStorm, wait: true));
			val3.ReplaceAllActions(ActionUtils.EventSender(first, "SWIPE"), ActionUtils.EventSender(second, "PREPARE"), new InvokeCoroutine(SecondStorm, wait: true));
			val4.ReplaceAllActions(new InvokeMethod(FirstStorm), ActionUtils.EventSender(second, "PREPARE"), new InvokeCoroutine(SecondRadial, wait: true));
			val5.AddAction(ActionUtils.SimpleRandomEvent(new FsmEvent[3]
			{
				val5.AddTransition("FSWIPE", "Follow Swipe"),
				val5.AddTransition("FRAD", "Follow Radial"),
				val5.AddTransition("FINISHED", "Wait For Hands Ready")
			}));
			val6.AddAction(ActionUtils.SimpleRandomEvent(new FsmEvent[3]
			{
				val6.AddTransition("FSTOMP", "Follow Stomp"),
				val6.AddTransition("FSTORM", "Follow Storm"),
				val6.AddTransition("FINISHED", "Wait For Hands Ready")
			}));
			val7.AddAction(ActionUtils.SimpleRandomEvent(new FsmEvent[3]
			{
				val7.AddTransition("FSTORM", "Follow Storm"),
				val7.AddTransition("FSWIPE", "Follow Swipe"),
				val7.AddTransition("FINISHED", "Wait For Hands Ready")
			}));
			val8.AddAction(ActionUtils.SimpleRandomEvent(new FsmEvent[3]
			{
				val8.AddTransition("FSTOMP", "Follow Stomp"),
				val8.AddTransition("FSTORM", "Follow Radial"),
				val8.AddTransition("FINISHED", "Wait For Hands Ready")
			}));
			val9.AddAction(ActionUtils.SimpleRandomEvent(new FsmEvent[3]
			{
				val9.AddTransition("FRAD", "Follow Radial"),
				val9.AddTransition("FSTOMP", "Follow Stomp"),
				val9.AddTransition("FINISHED", "Wait For Hands Ready")
			}));
			val10.AddAction(ActionUtils.SimpleRandomEvent(new FsmEvent[3]
			{
				val10.AddTransition("FSTORM", "Follow Swipe"),
				val10.AddTransition("FSTOMP", "Follow Stomp"),
				val10.AddTransition("FINISHED", "Wait For Hands Ready")
			}));
			FsmState[] array2 = new FsmState[6] { val6, val5, val7, val8, val9, val10 };
			foreach (FsmState state6 in array2)
			{
				state6.InsertAction(0, (FsmStateAction)new BoolTest
				{
					boolVariable = _attack.fsm.GetFsmBool("Can Claw Combo"),
					isFalse = FsmEvent.Finished,
					isTrue = null,
					everyFrame = false
				});
				state6.LockState();
			}
			val13.AddTransition("FINISHED", "Wait For Hands Ready");
			val14.AddTransition("FINISHED", "Wait For Hands Ready");
			val12.AddTransition("FINISHED", "Wait For Hands Ready");
			val11.AddTransition("FINISHED", "Wait For Hands Ready");
			val13.ReplaceAllActions(new InvokeCoroutine(FirstStormDelay, wait: true));
			val14.ReplaceAllActions(new InvokeCoroutine(FirstRadialDelay, wait: true));
			val12.ReplaceAllActions(ActionUtils.EventSenderWithDelay(first, "STOMP", 0.6f), ActionUtils.Waiter(0.85f));
			val11.ReplaceAllActions(ActionUtils.EventSenderWithDelay(first, "SWIPE", 0.6f), ActionUtils.Waiter(0.85f));
			array2 = new FsmState[13]
			{
				state, state2, state3, state4, state5, val, val2, val3, val4, val11,
				val12, val13, val14
			};
			for (int i = 0; i < array2.Length; i++)
			{
				array2[i].LockState();
			}
		}
		catch (Exception arg)
		{
			InternalLogger.LogError($"[absg] SendCustomAttacks CRASH: {arg}");
		}
	}

	private void OnDestroy()
	{
		Wraith.ClearPrewarmedPool();
		FsmHelpers.ClearCaches();
	}

	private void RagePhase()
	{
		Debug.Log((object)"[SilkGoddess] Rage Phase Started");
		DashAddWraith();
		RoarChargeWraith();
	}

	private void DashAddWraith()
	{
		FsmState? state = _phase.GetState("Rubble M");
		if (state != null)
		{
			state.AddMethod((FsmStateAction _) =>
			{
				Wraith.SpawnPrewarmed(new Vector3(35f, 120f, 0f), WraithScale18)?.RiseUp();
				Wraith.SpawnPrewarmed(new Vector3(30f, 100f, 0f), WraithScale18)?.RiseUp();
				Wraith.SpawnPrewarmed(new Vector3(40f, 80f, 0f), WraithScale18)?.RiseUp();
			});
			state.LockState();
		}
	}

	private void RoarChargeWraith()
	{
		FsmState? state = _attack.GetState("Web Cast");
		if (state == null)
		{
			return;
		}
		state.AddMethod((FsmStateAction _) =>
		{
			if (!((UnityEngine.Object)HeroController.instance == (UnityEngine.Object)null))
			{
				Vector3 position = HeroController.instance.transform.position;
				Vector3 val = new Vector3(8f, 0f, 0f);
				Vector3 val2 = new Vector3(0f, 5f, 0f);
				position = ((position.x > 45f) ? (position - val) : ((!(position.x < 35f)) ? (position + (val - val * 2f * (float)UnityEngine.Random.Range(-1, 1))) : (position + val)));
				position += val2 * UnityEngine.Random.Range(0f, 1f);
				Wraith? wraith = Wraith.SpawnPrewarmed(position, WraithScale18);
				position += val2 * UnityEngine.Random.Range(1f, 3f);
				Wraith? wraith2 = Wraith.SpawnPrewarmed(position, WraithScale18);
				wraith?.InstaCharge();
				wraith2?.InstaCharge();
			}
		});
		state.LockState();
	}

	private static void TriggerHandState(GameObject? handObj, string stateName)
	{
		PlayMakerFSM? handControlFsm = SilkHand.GetHandControlFsm(handObj);
		if ((UnityEngine.Object?)(object?)handControlFsm == (UnityEngine.Object)null)
		{
			return;
		}
		FsmBool? readyVar = handControlFsm!.Fsm?.GetFsmBool("Ready");
		if (readyVar != null)
		{
			readyVar.Value = false;
		}
		handControlFsm.SetState(stateName);
	}

	private void FirstRadial()
	{
		TriggerHandState(first.value, "Radial Swipe");
	}

	private IEnumerator SecondRadial()
	{
		yield return Wait06;
		TriggerHandState(second.value, "Radial Swipe");
		yield return Wait025;
	}

	private IEnumerator FirstRadialDelay()
	{
		yield return Wait06;
		TriggerHandState(first.value, "Radial Swipe");
		yield return Wait025;
	}

	private void FirstStorm()
	{
		TriggerHandState(first.value, "Thread Storm");
	}

	private IEnumerator SecondStorm()
	{
		yield return Wait06;
		TriggerHandState(second.value, "Thread Storm");
		yield return Wait025;
	}

	private IEnumerator FirstStormDelay()
	{
		yield return Wait06;
		TriggerHandState(first.value, "Thread Storm");
		yield return Wait025;
	}
}
