using System.Collections;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class FixTerrain : FauxMod
{
    public override void Initialize()
    {
        Unload();
        SceneManager.activeSceneChanged += SceneChanged;
    }

    public override void Unload()
    {
        SceneManager.activeSceneChanged -= SceneChanged;
    }

    private static void SceneChanged(Scene from, Scene to)
    {
        if (global::HeroController.instance == null)
            return;

        switch (to.name)
        {
        case "Crossroads_21":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(Crossroads_21());
            break;
        case "Tutorial_01":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(Tutorial_01());
            break;
        case "Ruins2_06":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(Ruins2_06());
            break;
        case "RestingGrounds_05":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(RestingGrounds_05());
            break;
        case "Fungus3_22":
            ((MonoBehaviour)global::HeroController.instance).StartCoroutine(Fungus3_22());
            break;
        }
    }

    private static IEnumerator Crossroads_21()
    {
        yield return null;
        GameObject chunk = GameObject.Find("Chunk 0 0");
        if (chunk == null) yield break;
        EdgeCollider2D col = chunk.GetComponentsInChildren<EdgeCollider2D>().FirstOrDefault(x => x.points.Length == 24);
        if (col != null)
        {
            List<Vector2> pts = col.points.ToList();
            pts[4] = new Vector2(29.5f, 10f);
            pts[5] = new Vector2(29.5f, 5.7f);
            pts[6] = new Vector2(31f, 5.7f);
            col.points = pts.ToArray();
        }
    }

    private static IEnumerator Tutorial_01()
    {
        yield return null;
        GameObject rc4 = GameObject.Find("Roof Collider (4)");
        if (rc4 != null) rc4.transform.position = new Vector3(5f, 59.8f);
        GameObject chunk = GameObject.Find("Chunk 1 0");
        if (chunk != null)
        {
            EdgeCollider2D col = chunk.GetComponentsInChildren<EdgeCollider2D>().FirstOrDefault(x => x.points.Length == 14);
            if (col != null)
            {
                List<Vector2> pts = col.points.ToList();
                pts[9] = new Vector2(3f, 29.5f);
                pts[10] = new Vector2(5f, 29.5f);
                col.points = pts.ToArray();
            }
        }
    }

    private static IEnumerator Ruins2_06()
    {
        yield return null;
        GameObject chunk = GameObject.Find("Chunk 1 0");
        if (chunk == null) yield break;
        EdgeCollider2D col = chunk.GetComponentsInChildren<EdgeCollider2D>().FirstOrDefault(x => x.points.Length == 16);
        if (col != null)
        {
            List<Vector2> pts = col.points.ToList();
            pts.Insert(12, new Vector2(12f, 6f));
            pts.Insert(13, new Vector2(12f, 4.8f));
            pts[14] = new Vector2(13f, 4.8f);
            col.points = pts.ToArray();
        }
    }

    private static IEnumerator RestingGrounds_05()
    {
        yield return null;
        GameObject chunk = GameObject.Find("Chunk 2 0");
        if (chunk == null) yield break;
        EdgeCollider2D col = chunk.GetComponentsInChildren<EdgeCollider2D>().FirstOrDefault(x => x.points.Length == 9);
        if (col != null)
        {
            List<Vector2> pts = col.points.ToList();
            pts[1] = new Vector2(24f, 7f);
            pts.RemoveAt(2);
            col.points = pts.ToArray();
        }
    }

    private static IEnumerator Fungus3_22()
    {
        yield return null;
        GameObject c0 = GameObject.Find("Chunk 0 0");
        if (c0 != null)
        {
            EdgeCollider2D col = c0.GetComponentsInChildren<EdgeCollider2D>().FirstOrDefault(x => x.points.Length > 0 && x.points[0] == new Vector2(13f, 9f));
            if (col != null)
            {
                List<Vector2> pts = col.points.ToList();
                pts[1] = new Vector2(13f, 6.6f);
                pts.Insert(2, new Vector2(14f, 6.6f));
                pts.Insert(3, new Vector2(14f, 8f));
                pts.Insert(4, new Vector2(25f, 8f));
                pts.Insert(5, new Vector2(25f, 6.6f));
                pts[6] = new Vector2(26f, 6.6f);
                col.points = pts.ToArray();
            }
        }
        GameObject c1 = GameObject.Find("Chunk 1 0");
        if (c1 != null)
        {
            EdgeCollider2D col2 = c1.GetComponentsInChildren<EdgeCollider2D>().FirstOrDefault(x => x.points.Length == 22);
            if (col2 != null)
            {
                List<Vector2> pts2 = col2.points.ToList();
                pts2.Insert(18, new Vector2(21f, 28f));
                pts2.Insert(19, new Vector2(21f, 27f));
                pts2[20] = new Vector2(22f, 27f);
                col2.points = pts2.ToArray();
            }
        }
        GameObject c2 = GameObject.Find("Chunk 2 0");
        if (c2 != null)
        {
            EdgeCollider2D col3 = c2.GetComponentsInChildren<EdgeCollider2D>().FirstOrDefault(x => x.points.Length == 16);
            if (col3 != null)
            {
                List<Vector2> pts3 = col3.points.ToList();
                pts3[1] = new Vector2(13f, 7.6f);
                pts3.Insert(2, new Vector2(14f, 7.6f));
                pts3.Insert(3, new Vector2(14f, 9f));
                col3.points = pts3.ToArray();
            }
        }
    }
}
