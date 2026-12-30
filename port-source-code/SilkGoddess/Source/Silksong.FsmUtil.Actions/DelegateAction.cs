using System;
using HutongGames.PlayMaker;

namespace Silksong.FsmUtil.Actions;

public class DelegateAction<TArg> : FsmStateAction
{
	public Action<TArg>? Method;

	public TArg? Arg;

	public override void Reset()
	{
		Method = null;
		((FsmStateAction)this).Reset();
	}

	public override void OnEnter()
	{
		if (Method != null && Arg != null)
		{
			Method(Arg);
		}
		if (!(Arg is Action action) || action != new Action(base.Finish))
		{
			((FsmStateAction)this).Finish();
		}
	}
}
