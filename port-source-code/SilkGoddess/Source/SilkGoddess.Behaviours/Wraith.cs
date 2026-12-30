using System.Collections;
using System.Collections.Generic;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace SilkGoddess.Behaviours;

internal class Wraith : MonoBehaviour
{
	private static readonly WaitForSeconds Wait3s = new WaitForSeconds(3f);

	private static readonly Queue<Wraith> PrewarmedQueue = new Queue<Wraith>(8);

	private PlayMakerFSM _control = null!;

	private Transform _transform = null!;

	private HealthManager? _healthManager;

	private bool _baseInitialized;

	internal static void PrewarmPool(int count)
	{
		GameObject? wraith = ImportLoader.GetWraith();
		if (!((UnityEngine.Object)wraith == (UnityEngine.Object)null))
		{
			while (PrewarmedQueue.Count < count)
			{
				GameObject val = UnityEngine.Object.Instantiate<GameObject>(wraith!, new Vector3(40f, 80f, 0f), Quaternion.identity);
				val.SetActive(false);
				Wraith wraith2 = val.GetComponent<Wraith>() ?? val.AddComponent<Wraith>();
				wraith2.EnsureBaseInitialized();
				PrewarmedQueue.Enqueue(wraith2);
			}
		}
	}

	internal static IEnumerator PrewarmPoolGradual(int count)
	{
		GameObject? wraith = ImportLoader.GetWraith();
		if ((UnityEngine.Object)wraith == (UnityEngine.Object)null)
		{
			yield break;
		}
		while (PrewarmedQueue.Count < count)
		{
			if ((UnityEngine.Object)wraith == (UnityEngine.Object)null)
			{
				yield break;
			}
			GameObject val = UnityEngine.Object.Instantiate<GameObject>(wraith, new Vector3(40f, 80f, 0f), Quaternion.identity);
			val.SetActive(false);
			Wraith wraith2 = val.GetComponent<Wraith>() ?? val.AddComponent<Wraith>();
			wraith2.EnsureBaseInitialized();
			PrewarmedQueue.Enqueue(wraith2);
			yield return null;
		}
	}

	internal static Wraith? SpawnPrewarmed(Vector3 position, Vector3 scale)
	{
		while (PrewarmedQueue.Count > 0)
		{
			Wraith wraith = PrewarmedQueue.Dequeue();
			if ((UnityEngine.Object)wraith != (UnityEngine.Object)null && (UnityEngine.Object)((Component)wraith).gameObject != (UnityEngine.Object)null)
			{
				GameObject gameObject = ((Component)wraith).gameObject;
				wraith._transform.position = position;
				wraith._transform.localScale = scale;
				gameObject.SetActive(true);
				return wraith;
			}
		}
		GameObject? wraith2 = ImportLoader.GetWraith();
		if ((UnityEngine.Object)wraith2 == (UnityEngine.Object)null)
		{
			return null;
		}
		GameObject val = UnityEngine.Object.Instantiate<GameObject>(wraith2!, position, Quaternion.identity);
		val.transform.localScale = scale;
		val.SetActive(true);
		Wraith wraith3 = val.GetComponent<Wraith>() ?? val.AddComponent<Wraith>();
		wraith3.EnsureBaseInitialized();
		return wraith3;
	}

	internal static void ClearPrewarmedPool()
	{
		PrewarmedQueue.Clear();
	}

	private void Awake()
	{
		EnsureBaseInitialized();
	}

	internal void EnsureBaseInitialized()
	{
		if (_baseInitialized)
		{
			return;
		}
		_baseInitialized = true;
		GameObject gameObject = ((Component)this).gameObject;
		_transform = gameObject.transform;
		_healthManager = gameObject.GetComponent<HealthManager>();
		FsmHelpers.TrackCustomObject(gameObject);
		Rigidbody2D component = gameObject.GetComponent<Rigidbody2D>();
		if ((UnityEngine.Object)component != (UnityEngine.Object)null)
		{
			component.collisionDetectionMode = (CollisionDetectionMode2D)0;
		}
		tk2dSpriteAnimation? val = (tk2dSpriteAnimation?)(((UnityEngine.Object?)(object?)ImportLoader.wraithanim != (UnityEngine.Object)null) ? ((object)ImportLoader.wraithanim!.GetComponent<tk2dSpriteAnimation>()) : ((object?)AndroidAssetHelper.GetCachedWraithAnim()));
		if ((UnityEngine.Object?)val != (UnityEngine.Object)null)
		{
			tk2dSpriteAnimator component2 = gameObject.GetComponent<tk2dSpriteAnimator>();
			if ((UnityEngine.Object)component2 != (UnityEngine.Object)null && (UnityEngine.Object)component2.Library == (UnityEngine.Object)null)
			{
				component2.Library = val!;
			}
		}
		if ((UnityEngine.Object)ImportLoader.wraithsprite != (UnityEngine.Object)null)
		{
			tk2dSprite component3 = gameObject.GetComponent<tk2dSprite>();
			if ((UnityEngine.Object)component3 != (UnityEngine.Object)null && (UnityEngine.Object)((tk2dBaseSprite)component3).collection == (UnityEngine.Object)null)
			{
				((tk2dBaseSprite)component3).collection = ImportLoader.wraithsprite;
			}
		}
		_control = FSMUtility.LocateMyFSM(gameObject, "Control");
		_control.EnsureFsmLoaded();
		FsmState? state = _control.GetState("Init");
		state?.RemoveAction(4);
		state?.RemoveAction(2);
		state?.LockState();
		FsmState? state2 = _control.GetState("Summon");
		state2?.RemoveAction(3);
		state2?.LockState();
		_control.fsm.GetFsmBool("No Respawn").Value = true;
		FsmState? state3 = _control.GetState("Idle");
		state3?.AddAction(ActionUtils.WaiterWithEvent(0.1f, FsmEvent.GetFsmEvent("SUMMON")));
		state3?.LockState();
	}

	internal void InstaCharge()
	{
		EnsureBaseInitialized();
		FsmState state = _control.GetState("Charge Antic 1")!;
		FsmState state2 = _control.GetState("Charge")!;
		FsmState state3 = _control.GetState("Start Chase")!;
		state3.GetAction<Wait>(3)!.time = 0.3f;
		state3.LockState();
		FsmState state4 = _control.GetState("Chase")!;
		state4.AddAction(ActionUtils.Passer(FsmEvent.GetFsmEvent("ATTACK")));
		state4.LockState();
		FsmState state5 = _control.GetState("Grab")!;
		state5.AddMethod((FsmStateAction _) =>
		{
			((MonoBehaviour)this).StopAllCoroutines();
		});
		state5.LockState();
		FsmState state6 = _control.GetState("Dmg Pause")!;
		state6.AddMethod((FsmStateAction _) =>
		{
			UnityEngine.Object.Destroy((UnityEngine.Object)((Component)this).gameObject);
		});
		state6.LockState();
		ClampAngleByScale firstActionOfType = state.GetFirstActionOfType<ClampAngleByScale>()!;
		firstActionOfType.positiveMinValue = 0f;
		firstActionOfType.positiveMaxValue = 0f;
		firstActionOfType.negativeMinValue = 180f;
		firstActionOfType.negativeMaxValue = 180f;
		state.LockState();
		state2.GetFirstActionOfType<SetVelocityAsAngle>()!.speed = 40f;
		state2.GetFirstActionOfType<Wait>()!.time = 2f;
		state2.RemoveAction(4);
		state2.LockState();
		((MonoBehaviour)this).StartCoroutine(DeleteAfter());
	}

	internal void RiseUp()
	{
		EnsureBaseInitialized();
		FsmState state = _control.GetState("Idle")!;
		state.RemoveAction(1);
		state.LockState();
		FsmState state2 = _control.GetState("Summon")!;
		state2.AddAction(ActionUtils.Waiter(4f));
		state2.LockState();
		if ((UnityEngine.Object)_healthManager == (UnityEngine.Object)null)
		{
			_healthManager = ((Component)this).gameObject.GetComponent<HealthManager>();
		}
		if ((UnityEngine.Object)_healthManager != (UnityEngine.Object)null)
		{
			_healthManager!.hp = 5;
		}
		((MonoBehaviour)this).StartCoroutine(Rising());
	}

	private IEnumerator DeleteAfter()
	{
		yield return Wait3s;
		UnityEngine.Object.Destroy((UnityEngine.Object)((Component)this).gameObject);
	}

	private IEnumerator Rising()
	{
		while (_transform.position.y < 140f)
		{
			Vector3 position = _transform.position;
			position.y += 15f * Time.deltaTime;
			_transform.position = position;
			yield return null;
		}
		if ((UnityEngine.Object)_healthManager != (UnityEngine.Object)null && _healthManager!.hp > 0)
		{
			_control.SetState("Startle Start");
		}
		else
		{
			UnityEngine.Object.Destroy((UnityEngine.Object)((Component)this).gameObject);
		}
	}
}
