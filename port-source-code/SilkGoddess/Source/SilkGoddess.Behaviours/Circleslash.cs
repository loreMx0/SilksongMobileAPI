using System.Collections;
using UnityEngine;

namespace SilkGoddess.Behaviours;

internal class Circleslash : MonoBehaviour
{
	private PlayMakerFSM _control;

	private void Awake()
	{
		((MonoBehaviour)this).StartCoroutine(Delaydeactivate());
		Debug.Log((object)"krilled lace");
	}

	private IEnumerator Delaydeactivate()
	{
		yield return (object)new WaitForSeconds(0.5f);
		((Component)this).gameObject.SetActive(false);
	}
}
