using System;
using HutongGames.PlayMaker;

namespace SilkGoddess;

public class InvokeMethod : FsmStateAction
{
	private readonly Action _action;

	public InvokeMethod(Action action)
	{
		_action = action;
	}

	public override void OnEnter()
	{
		_action();
		((FsmStateAction)this).Finish();
	}
}
