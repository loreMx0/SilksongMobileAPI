using System.Collections;
using UnityEngine;

namespace SilkGoddess.Behaviours;

internal class Threadstorm : MonoBehaviour
{
	private static readonly WaitForSeconds Wait2s = new WaitForSeconds(2f);

	private void OnEnable()
	{
		((MonoBehaviour)this).StopAllCoroutines();
		((MonoBehaviour)this).StartCoroutine(DeactivateAfter());
	}

	private IEnumerator DeactivateAfter()
	{
		yield return Wait2s;
		((Component)this).gameObject.SetActive(false);
	}

	static Threadstorm()
	{
	}
}
