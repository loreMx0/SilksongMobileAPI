using System.Collections.Generic;
using System.Linq;
using Silksong.FsmUtil;
using UnityEngine;

namespace AeternalEverwatcher;

public static class Pools
{
    private static GameObject? pooledObjectsParent;
    private static readonly List<GameObject> spears = [];
    private static readonly List<GameObject> windSlashes = [];
    private static readonly List<GameObject> sandWaves = [];
    private static readonly List<GameObject> groundWaves = [];
    private static readonly List<GameObject> sandBurstSmalls = [];
    private static readonly List<GameObject> pcrBursts = [];
    private static readonly List<GameObject> sandTelegraphs = [];

    private static Transform GetParentTransform()
    {
        if (pooledObjectsParent == null)
        {
            pooledObjectsParent = new GameObject("Pooled Objects Parent");
            Object.DontDestroyOnLoad(pooledObjectsParent);
        }
        return pooledObjectsParent.transform;
    }

    public static GameObject? GetSpear() => GetPooledObject(spears, CustomBehaviour.khannUcSpearSetup);
    public static GameObject? GetWindSlash() => GetPooledObject(windSlashes, CustomBehaviour.skProjectileSetup);
    public static GameObject? GetSandWave() => GetPooledObject(sandWaves, CustomBehaviour.sandburst);
    public static GameObject? GetGroundWave() => GetPooledObject(groundWaves, CustomBehaviour.groundWave);
    public static GameObject? GetSandBurstSmall() => GetPooledObject(sandBurstSmalls, CustomBehaviour.sandburstSmall);
    public static GameObject? GetPcrBurst() => GetPooledObject(pcrBursts, CustomBehaviour.pcrBurst);
    public static GameObject? GetSandTelegraph() => GetPooledObject(sandTelegraphs, CustomBehaviour.sandTelegraph);

    public static void SetAllActiveSandDamagersEnabled(bool enabled)
    {
        foreach (var list in new[] { sandWaves, groundWaves, pcrBursts })
        {
            for (int i = 0; i < list.Count; i++)
            {
                var go = list[i];
                if (go == null || !go.activeInHierarchy) continue;
                foreach (var dh in go.GetComponentsInChildren<DamageHero>(true))
                {
                    if (dh != null) dh.enabled = enabled;
                }
                foreach (var col in go.GetComponentsInChildren<Collider2D>(true))
                {
                    if (col != null) col.enabled = enabled;
                }
            }
        }
        try
        {
            var actGo = AeternalEverwatcherPlugin.controlFsm?.GetLastActionOfType<HutongGames.PlayMaker.Actions.ActivateGameObject>("Uppercut 1")?.gameObject?.GameObject?.Value;
            if (actGo != null)
            {
                foreach (var dh in actGo.GetComponentsInChildren<DamageHero>(true))
                {
                    if (dh != null) dh.enabled = enabled;
                }
                foreach (var col in actGo.GetComponentsInChildren<Collider2D>(true))
                {
                    if (col != null) col.enabled = enabled;
                }
            }
        }
        catch { }
    }

    public static void PrewarmSpears()
    {
        if (CustomBehaviour.khannUcSpearSetup == null) return;
        spears.RemoveAll(o => o == null);
        while (spears.Count < 15) AddToPool(spears, CustomBehaviour.khannUcSpearSetup);
    }

    public static void PrewarmTelegraps()
    {
        if (CustomBehaviour.sandTelegraph == null) return;
        for (var i = 0; i < 3; i++) AddToPool(sandTelegraphs, CustomBehaviour.sandTelegraph);
    }

    private static GameObject? GetPooledObject(List<GameObject> pool, GameObject? setup)
    {
        if (setup == null) return null;
        pool.RemoveAll(o => o == null);
        foreach (var obj in pool)
        {
            bool available = !setup.name.Equals("spear")
                ? !obj.activeInHierarchy
                : (obj.transform.childCount == 0 || !obj.transform.GetChild(0).gameObject.activeInHierarchy);
            if (available)
            {
                return obj;
            }
        }
        return AddToPool(pool, setup);
    }

    private static GameObject AddToPool(List<GameObject> pool, GameObject setup)
    {
        var clone = Object.Instantiate(setup, GetParentTransform());
        CustomBehaviour.RestorePinnedAssetsOnHierarchy(clone);
        clone.name += "_POOLED";
        pool.Add(clone);
        return clone;
    }

    public static void Clear()
    {
        if (pooledObjectsParent != null)
        {
            Object.Destroy(pooledObjectsParent);
            pooledObjectsParent = null;
        }
        pooledObjectsParent = new GameObject("Pooled Objects Parent");
        Object.DontDestroyOnLoad(pooledObjectsParent);
        spears.Clear();
        windSlashes.Clear();
        sandWaves.Clear();
        groundWaves.Clear();
        sandBurstSmalls.Clear();
        pcrBursts.Clear();
        sandTelegraphs.Clear();
    }
}
