using System;
using System.Collections;
using HutongGames.PlayMaker;

namespace SilkGoddess;

public class InvokeCoroutine : FsmStateAction
{
	private readonly Func<IEnumerator> _coroutine;

	private readonly bool _wait;

	public InvokeCoroutine(Func<IEnumerator> coroutine, bool wait)
	{
		_coroutine = coroutine;
		_wait = wait;
	}

	private IEnumerator Coroutine()
	{
		yield return _coroutine();
		((FsmStateAction)this).Finish();
	}

	public override void OnEnter()
	{
		((FsmStateAction)this).Fsm.Owner.StartCoroutine(_wait ? Coroutine() : _coroutine());
		if (!_wait)
		{
			((FsmStateAction)this).Finish();
		}
	}
}
