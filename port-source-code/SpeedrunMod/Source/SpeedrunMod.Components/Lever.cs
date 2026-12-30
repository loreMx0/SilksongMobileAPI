using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpeedrunMod.Components;

public class Lever : MonoBehaviour
{
    public PersistentBoolData BoolData { get; set; }
    public Action OnHit { get; set; }

    public Lever()
    {
        PersistentBoolData val = new PersistentBoolData();
        Scene activeScene = SceneManager.GetActiveScene();
        val.sceneName = activeScene.name;
        val.id = ((UnityEngine.Object)this).name;
        BoolData = val;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other != null && ((Component)other).gameObject.layer == 17 && ((UnityEngine.Object)((Component)other).gameObject).name.Contains("Slash"))
        {
            SceneData sceneData = GameManager.instance.sceneData;
            PersistentBoolData val = sceneData.FindMyState(BoolData) ?? BoolData;
            if (!val.activated)
            {
                val.activated = true;
                OnHit?.Invoke();
                sceneData.SaveMyState(val);
            }
        }
    }
}
