using System;
using System.Collections;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace SilkGoddess.Behaviours;

internal class SilkPin : MonoBehaviour
{
	private struct StormPoolSlot
	{
		public GameObject? Instance;

		public Transform? Transform;

		public Animator? Animator;

		public GameObject? DamagerObj;

		public CircleCollider2D? DamagerCollider;
	}

	private static readonly Vector3 BurstScale = new Vector3(0.7f, 0.7f, 0.7f);

	private static readonly Vector3 StormScale = new Vector3(0.5f, 0.5f, 0.5f);

	private static readonly WaitForSeconds Wait05 = new WaitForSeconds(0.5f);

	private static WaitForSeconds? _cachedClipLengthWait;

	private static float _cachedClipLength = -1f;

	private static int _lastStormAudioFrame = -1;

	private PlayMakerFSM _control = null!;

	private Transform _selfTransform = null!;

	private GameObject? tstorm;

	private GameObject? burst;

	private Transform? _burstTransform;

	private DeactivateAfterDelay? _burstDad;

	private Animator[] _burstAnimators = Array.Empty<Animator>();

	private tk2dSpriteAnimator[] _burstTkAnimators = Array.Empty<tk2dSpriteAnimator>();

	// 1 storm slot per pin (18 total instead of 36) cuts pin storm pool memory & instantiation time in half
	private readonly StormPoolSlot[] _stormPool = new StormPoolSlot[1];

	private bool _stormPoolCreated;

	private GameObject? audio;

	private AudioClip? stormsound;

	private void Awake()
	{
		_selfTransform = ((Component)this).gameObject.transform;
		_control = FSMUtility.LocateMyFSM(((Component)this).gameObject, "Control");
		_control.EnsureFsmLoaded();
		if ((UnityEngine.Object)ObjectPool.instance != (UnityEngine.Object)null && ObjectPool.instance.startupPools != null)
		{
			var startupPools = ObjectPool.instance.startupPools;
			foreach (var val in startupPools)
			{
				if ((UnityEngine.Object)val.prefab != (UnityEngine.Object)null && ((UnityEngine.Object)val.prefab).name == "Audio Player Actor")
				{
					audio = val.prefab;
					break;
				}
			}
		}
		stormsound = ImportLoader.GetAudioStorm();
		FsmFloat fsmFloat = _control.fsm.GetFsmFloat("Attack Rotation");
		FsmState state = _control.GetState("Antic Pull")!;
		FsmState state2 = _control.AddState("Prepare Storm");
		FsmState state3 = _control.AddState("Thread Storm");
		FsmState state4 = _control.GetState("Set Attack")!;
		state4.GetAction<SetBoolValue>(2)!.boolValue = true;
		state4.LockState();
		FsmState state5 = _control.GetState("Return")!;
		state5.AddAction(ActionUtils.FloatSetter(fsmFloat, 0f));
		state5.LockState();
		FsmState state6 = _control.GetState("Pull Out")!;
		state6.GetAction<Wait>(4)!.time = 0.05f;
		state6.GetAction<WaitBool>(5)!.time = 0.05f;
		state6.LockState();
		FsmState state7 = _control.GetState("Antic Pause")!;
		state7.GetAction<Wait>(3)!.time = 0.1f;
		state7.LockState();
		FsmState state8 = _control.GetState("Tele To")!;
		state8.GetAction<FloatMultiply>(8)!.multiplyBy = 0.01f;
		state8.LockState();
		_control.Fsm.GetFsmFloat("Travel Time Multiplier").value = 0.01f;
		state.AddTransition("STORM", "Prepare Storm");
		state2.AddTransition("FINISHED", "Thread Storm");
		state3.AddTransition("FINISHED", "Return");
		state.InsertAction(6, (FsmStateAction)new FloatCompare
		{
			float1 = fsmFloat,
			float2 = 400f,
			tolerance = 0f,
			lessThan = null,
			greaterThan = FsmEvent.GetFsmEvent("STORM"),
			equal = null
		});
		state.LockState();
		state2.AddActions(new InvokeMethod(PrepareStorm), ActionUtils.FloatSetter(fsmFloat, 0f), ActionUtils.Waiter(0.8f));
		state2.LockState();
		state3.AddActions(new InvokeMethod(ThreadStorm));
		state3.LockState();

		// Ensure that if a pin was moved out of "Pause" by a "PREPARE" event (e.g. from vanilla "Hand Ptn Antic"),
		// that prepared state also transitions to "Set Attack" when "Radial Swipe" sends "ATTACK", so all 9 swords always form the full circle!
		FsmState? pauseState = _control.GetState("Pause");
		if (pauseState?.Transitions != null)
		{
			for (int t = 0; t < pauseState.Transitions.Length; t++)
			{
				FsmTransition tr = pauseState.Transitions[t];
				if (tr != null && !string.IsNullOrEmpty(tr.ToState) && tr.ToState != "Set Attack")
				{
					FsmState? prepState = _control.GetState(tr.ToState);
					if (prepState != null)
					{
						bool hasAttack = false;
						if (prepState.Transitions != null)
						{
							for (int k = 0; k < prepState.Transitions.Length; k++)
							{
								if (prepState.Transitions[k]?.EventName == "ATTACK")
								{
									hasAttack = true;
									break;
								}
							}
						}
						if (!hasAttack)
						{
							prepState.AddTransition("ATTACK", "Set Attack");
							prepState.LockState();
						}
					}
				}
			}
		}

		// Always stagger Burst & Storm pool instantiation across frames via WarmWhenReadyRoutine()
		// so all 18 SilkPin instances never instantiate 36 prefabs synchronously in a single frame on Cradle_03 entry!
		((MonoBehaviour)this).StartCoroutine(WarmWhenReadyRoutine());
	}

	private IEnumerator WarmWhenReadyRoutine()
	{
		while (!AssetManager.IsReady)
		{
			yield return null;
		}
		// Stagger across frames by instance ID so all 18 pins never instantiate in the same frame
		int staggerFrames = Mathf.Abs(((UnityEngine.Object)this).GetInstanceID()) % 9;
		for (int i = 0; i < staggerFrames; i++)
		{
			yield return null;
		}
		EnsureBurstCreated();
		yield return null;
		EnsureStormPoolCreated();
	}

	private void EnsureBurstCreated()
	{
		if (!((UnityEngine.Object)burst != (UnityEngine.Object)null))
		{
			GameObject? circle = ImportLoader.GetCircle();
			if ((UnityEngine.Object)circle != (UnityEngine.Object)null)
			{
				burst = UnityEngine.Object.Instantiate<GameObject>(circle!, new Vector3(40f, 136f, 0f), Quaternion.identity);
				FsmHelpers.TrackCustomObject(burst);
				_burstTransform = burst.transform;
				_burstDad = burst.GetComponent<DeactivateAfterDelay>() ?? burst.AddComponent<DeactivateAfterDelay>();
				_burstDad.time = 1f;
				_burstTransform.localScale = BurstScale;
				_burstAnimators = burst.GetComponentsInChildren<Animator>(true) ?? Array.Empty<Animator>();
				_burstTkAnimators = burst.GetComponentsInChildren<tk2dSpriteAnimator>(true) ?? Array.Empty<tk2dSpriteAnimator>();
				burst.SetActive(false);
			}
		}
	}

	private void EnsureStormPoolCreated()
	{
		if (_stormPoolCreated)
		{
			return;
		}
		if ((UnityEngine.Object)tstorm == (UnityEngine.Object)null)
		{
			tstorm = ImportLoader.GetThreadStorm();
		}
		if ((UnityEngine.Object)tstorm == (UnityEngine.Object)null)
		{
			return;
		}
		tstorm!.transform.localScale = StormScale;
		for (int i = 0; i < _stormPool.Length; i++)
		{
			GameObject val = UnityEngine.Object.Instantiate<GameObject>(tstorm, new Vector3(40f, 136f, 0f), Quaternion.identity);
			FsmHelpers.TrackCustomObject(val);
			Transform transform = val.transform;
			transform.localScale = StormScale;
			Animator component = val.GetComponent<Animator>();
			if ((UnityEngine.Object)component != (UnityEngine.Object)null)
			{
				if ((UnityEngine.Object)component.runtimeAnimatorController == (UnityEngine.Object)null && (UnityEngine.Object)ImportLoader.stormanim != (UnityEngine.Object)null)
				{
					component.runtimeAnimatorController = ImportLoader.stormanim;
				}
				component.cullingMode = (AnimatorCullingMode)0;
				((Behaviour)component).enabled = true;
			}
			Transform val2 = transform.Find("damager");
			GameObject? val3 = (((UnityEngine.Object)val2 != (UnityEngine.Object)null) ? ((Component)val2).gameObject : null);
			CircleCollider2D? val4 = (((UnityEngine.Object)val3 != (UnityEngine.Object)null) ? val3!.GetComponent<CircleCollider2D>() : null);
			if ((UnityEngine.Object)val3 != (UnityEngine.Object)null)
			{
				val3!.SetActive(true);
			}
			if ((UnityEngine.Object)val4 != (UnityEngine.Object)null)
			{
				((Behaviour)val4!).enabled = true;
			}
			val.SetActive(false);
			if ((UnityEngine.Object)val.GetComponent<Threadstorm>() == (UnityEngine.Object)null)
			{
				val.AddComponent<Threadstorm>();
			}
			_stormPool[i] = new StormPoolSlot
			{
				Instance = val,
				Transform = transform,
				Animator = component,
				DamagerObj = val3,
				DamagerCollider = val4
			};
		}
		_stormPoolCreated = true;
	}

	private void PrepareStorm()
	{
		EnsureBurstCreated();
		if ((UnityEngine.Object)burst == (UnityEngine.Object)null || (UnityEngine.Object)_burstTransform == (UnityEngine.Object)null)
		{
			return;
		}
		burst!.SetActive(false);
		_burstTransform!.position = _selfTransform.position;
		_burstTransform.localScale = BurstScale;
		if ((UnityEngine.Object)_burstDad != (UnityEngine.Object)null)
		{
			_burstDad!.time = 1f;
			((Behaviour)_burstDad).enabled = true;
		}
		burst.SetActive(true);
		for (int i = 0; i < _burstAnimators.Length; i++)
		{
			Animator val = _burstAnimators[i];
			if ((UnityEngine.Object)val != (UnityEngine.Object)null && (UnityEngine.Object)val.runtimeAnimatorController != (UnityEngine.Object)null)
			{
				val.Play(0, -1, 0f);
				val.Update(0f);
			}
		}
		for (int j = 0; j < _burstTkAnimators.Length; j++)
		{
			tk2dSpriteAnimator val2 = _burstTkAnimators[j];
			if ((UnityEngine.Object)val2 != (UnityEngine.Object)null && val2.DefaultClip != null)
			{
				val2.PlayFromFrame(0);
			}
		}
	}

	private void ThreadStorm()
	{
		EnsureStormPoolCreated();
		if (!_stormPoolCreated)
		{
			return;
		}
		Vector3 position = (((UnityEngine.Object)_burstTransform != (UnityEngine.Object)null) ? _burstTransform!.position : _selfTransform.position);
		StormPoolSlot stormPoolSlot = _stormPool[0];
		if ((UnityEngine.Object)stormPoolSlot.Instance == (UnityEngine.Object)null)
		{
			_stormPoolCreated = false;
			EnsureStormPoolCreated();
			if (!_stormPoolCreated)
			{
				return;
			}
			stormPoolSlot = _stormPool[0];
		}
		stormPoolSlot.Instance!.SetActive(false);
		stormPoolSlot.Transform!.position = position;
		stormPoolSlot.Transform.localScale = StormScale;
		if ((UnityEngine.Object)stormPoolSlot.DamagerObj != (UnityEngine.Object)null)
		{
			stormPoolSlot.DamagerObj!.SetActive(true);
		}
		if ((UnityEngine.Object)stormPoolSlot.DamagerCollider != (UnityEngine.Object)null)
		{
			((Behaviour)stormPoolSlot.DamagerCollider!).enabled = true;
		}
		Animator? animator = stormPoolSlot.Animator;
		if ((UnityEngine.Object)animator != (UnityEngine.Object)null)
		{
			if ((UnityEngine.Object)animator!.runtimeAnimatorController == (UnityEngine.Object)null && (UnityEngine.Object)ImportLoader.stormanim != (UnityEngine.Object)null)
			{
				animator.runtimeAnimatorController = ImportLoader.stormanim;
			}
			((Behaviour)animator).enabled = true;
		}
		stormPoolSlot.Instance.SetActive(true);
		if ((UnityEngine.Object)animator != (UnityEngine.Object)null && (UnityEngine.Object)animator!.runtimeAnimatorController != (UnityEngine.Object)null)
		{
			animator.Play(0, -1, 0f);
			animator.Update(0f);
		}
		PlayOneShot();
	}

	private void PlayOneShot()
	{
		int frameCount = Time.frameCount;
		if (_lastStormAudioFrame == frameCount)
		{
			return;
		}
		_lastStormAudioFrame = frameCount;
		if ((UnityEngine.Object)stormsound == (UnityEngine.Object)null)
		{
			stormsound = ImportLoader.GetAudioStorm();
		}
		if (!((UnityEngine.Object)audio == (UnityEngine.Object)null) && !((UnityEngine.Object)stormsound == (UnityEngine.Object)null) && !((UnityEngine.Object)GameManager.instance == (UnityEngine.Object)null))
		{
			if (_cachedClipLengthWait == null || Mathf.Abs(_cachedClipLength - stormsound!.length) > 0.01f)
			{
				_cachedClipLength = stormsound!.length;
				_cachedClipLengthWait = new WaitForSeconds(_cachedClipLength);
			}
			((MonoBehaviour)GameManager.instance).StartCoroutine(PlayAndRecycle());
		}
		IEnumerator PlayAndRecycle()
		{
			GameObject audioPlayer = ObjectPoolExtensions.Spawn(audio, _selfTransform.position);
			if (!((UnityEngine.Object)audioPlayer == (UnityEngine.Object)null))
			{
				AudioSource audioSource = audioPlayer.GetComponent<AudioSource>();
				audioSource.clip = stormsound;
				audioSource.pitch = 1f;
				audioSource.volume = 0.6f;
				yield return Wait05;
				if ((UnityEngine.Object)audioSource != (UnityEngine.Object)null)
				{
					audioSource.Play();
				}
				yield return _cachedClipLengthWait;
				if ((UnityEngine.Object)audioSource != (UnityEngine.Object)null)
				{
					audioSource.clip = null;
				}
				if ((UnityEngine.Object)audioPlayer != (UnityEngine.Object)null)
				{
					ObjectPoolExtensions.Recycle(audioPlayer);
				}
			}
		}
	}

	private void OnDestroy()
	{
		if ((UnityEngine.Object)burst != (UnityEngine.Object)null)
		{
			UnityEngine.Object.Destroy((UnityEngine.Object)burst!);
		}
		for (int i = 0; i < _stormPool.Length; i++)
		{
			if ((UnityEngine.Object)_stormPool[i].Instance != (UnityEngine.Object)null)
			{
				UnityEngine.Object.Destroy((UnityEngine.Object)_stormPool[i].Instance!);
				_stormPool[i].Instance = null;
			}
		}
	}
}
