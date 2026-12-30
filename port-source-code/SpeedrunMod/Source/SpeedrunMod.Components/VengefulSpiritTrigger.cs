using System;
using UnityEngine;

namespace SpeedrunMod.Components;

public class VengefulSpiritTrigger : MonoBehaviour
{
    public Action<GameObject> OnVengefulSpiritHit { get; set; }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other != null && ((Component)other).gameObject.layer == 17 && ((UnityEngine.Object)((Component)other).gameObject).name.Contains("Fireball"))
        {
            OnVengefulSpiritHit?.Invoke(((Component)other).gameObject);
        }
    }
}
