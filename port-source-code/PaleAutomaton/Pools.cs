using System.Collections.Generic;
using UnityEngine;

namespace PaleAutomaton;

public static class Pools
{
    private static GameObject? pooledObjectsParent;
    private static List<GameObject> windSlashes = [];
    private static List<GameObject> tpEffects = [];
    private static List<GameObject> crossSlashes = [];
    private static List<GameObject> crossSlashAntics = [];

    public static GameObject EnsureParent()
    {
        if (pooledObjectsParent == null)
        {
            pooledObjectsParent = new GameObject("Pooled Objects Parent");
            Object.DontDestroyOnLoad(pooledObjectsParent);
        }
        return pooledObjectsParent;
    }

    public static GameObject GetWindSlash() => GetPooledObject(ref windSlashes, CustomBehaviour.skProjectileSetup);
    public static GameObject GetTpEffect() => GetPooledObject(ref tpEffects, CustomBehaviour.tpEffectSetup);
    public static GameObject GetCrossSlash() => GetPooledObject(ref crossSlashes, CustomBehaviour.crossSlashSetup);
    public static GameObject GetCrossSlashAntic() => GetPooledObject(ref crossSlashAntics, CustomBehaviour.crossSlashAnticSetup);

    private static GameObject GetPooledObject(ref List<GameObject> pool, GameObject setup)
    {
        if (setup == null) return null!;
        for (var i = pool.Count - 1; i >= 0; i--)
        {
            var obj = pool[i];
            if (obj == null)
            {
                pool.RemoveAt(i);
                continue;
            }
            if (!obj.activeSelf)
            {
                return obj;
            }
        }
        return AddToPool(ref pool, setup);
    }
    private static GameObject AddToPool(ref List<GameObject> pool, GameObject setup)
    {
        if (setup == null) return null!;
        var parent = EnsureParent();
        var clone = Object.Instantiate(setup, parent.transform, true)!;
        clone.name += "_POOLED";
        pool.Add(clone);
        return clone;
    }
    public static void Clear()
    {
        if (pooledObjectsParent != null)
        {
            Object.Destroy(pooledObjectsParent);
        }
        pooledObjectsParent = new GameObject("Pooled Objects Parent");
        Object.DontDestroyOnLoad(pooledObjectsParent);
        windSlashes.Clear();
        tpEffects.Clear();
        crossSlashes.Clear();
        crossSlashAntics.Clear();
    }
    public static void DisableAll()
    {
        if (pooledObjectsParent == null) return;
        var childCount = pooledObjectsParent.transform.childCount;
        for (var i = 0; i < childCount; i++)
        {
            var child = pooledObjectsParent.transform.GetChild(i);
            if (child != null && child.gameObject != null)
            {
                child.gameObject.SetActive(false);
            }
        }
    }
}
