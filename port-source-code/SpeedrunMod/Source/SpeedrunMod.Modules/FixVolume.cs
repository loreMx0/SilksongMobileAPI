using System.Collections;
using GlobalEnums;
using JetBrains.Annotations;
using On;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class FixVolume : FauxMod
{
    [SerializeToSetting]
    public static float DoubleDamageVolumeModifier = 0.8f;

    public static float Volume => global::GameManager.instance != null ? global::GameManager.instance.GetImplicitCinematicVolume() : 1f;

    public override void Initialize()
    {
        Unload();
        On.HeroController.StartRecoil += StartRecoil;
        SceneManager.activeSceneChanged += SceneChanged;
    }

    private static void SceneChanged(Scene arg0, Scene arg1)
    {
        if (!arg1.name.ToLower().Contains("dream"))
        {
            return;
        }
        GameObject[] array = UnityEngine.Object.FindObjectsOfType<GameObject>();
        foreach (GameObject val in array)
        {
            if (val != null && ((UnityEngine.Object)val).name.Contains("grass"))
            {
                AudioSource component = val.GetComponent<AudioSource>();
                if (component != null)
                {
                    component.volume = Volume;
                }
            }
        }
    }

    private static IEnumerator StartRecoil(On.HeroController.orig_StartRecoil orig, global::HeroController self, CollisionSide impactside, bool spawndamageeffect, int damageamount)
    {
        if (self?.takeHitDoublePrefab != null)
        {
            AudioSource src = self.takeHitDoublePrefab.GetComponent<AudioSource>();
            if (src != null)
            {
                src.volume = Mathf.Clamp(Volume * DoubleDamageVolumeModifier, 0f, 1f);
            }
        }
        yield return orig.Invoke(self, impactside, spawndamageeffect, damageamount);
    }

    public override void Unload()
    {
        On.HeroController.StartRecoil -= StartRecoil;
        SceneManager.activeSceneChanged -= SceneChanged;
    }
}
