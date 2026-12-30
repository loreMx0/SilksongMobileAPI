using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using Silksong.FsmUtil;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AeternalEverwatcher;

public static class Helpers
{
    private static readonly MethodInfo? _fsmInitMethod =
        AccessTools.Method(typeof(Fsm), "Init", new[] { typeof(MonoBehaviour) });
    private static readonly PropertyInfo? _stateActionsLoadedProp =
        AccessTools.Property(typeof(FsmState), "ActionsLoaded");
    private static readonly FieldInfo? _stateActionsLoadedField =
        AccessTools.Field(typeof(FsmState), "actionsLoaded");
    private static readonly FieldInfo? _stateActionsField =
        AccessTools.Field(typeof(FsmState), "actions");
    private static readonly FieldInfo? _initHpField =
        AccessTools.Field(typeof(HealthManager), "initHp");

    internal static int CurrentEnterTicket = 1;
    private static Collider2D[]? _cachedTerrainColliders;

    private sealed class DedupCallback
    {
        private readonly Action _callback;
        private readonly string _stateName;
        private int _lastRunTicket = -1;

        public DedupCallback(string stateName, Action callback)
        {
            _stateName = stateName;
            _callback = callback;
        }

        public void Invoke()
        {
            int ticket = CurrentEnterTicket;
            if (_lastRunTicket == ticket) return;
            _lastRunTicket = ticket;
            try
            {
                _callback();
            }
            catch (Exception ex)
            {
                AeternalEverwatcherPlugin.Log?.LogError($"[AeternalEverwatcher] State callback error in '{_stateName}': {ex}");
            }
        }
    }

    private sealed class StateCallbackList
    {
        public readonly List<Action> Callbacks = new();
    }

    private static readonly ConditionalWeakTable<FsmState, StateCallbackList> StateCallbacks = new();
    private static readonly HashSet<PlayMakerFSM> PreprocessCache = new();
    internal static readonly Dictionary<string, List<Action>> CallbacksByName = new();
    private static readonly ConditionalWeakTable<FsmState, object> LockedStates = new();

    private static bool _terrainModifiedThisScene;

    public static void ClearStateCallbacks()
    {
        CallbacksByName.Clear();
        PreprocessCache.Clear();
        _cachedTerrainColliders = null;
        _terrainModifiedThisScene = false;
    }

    public static void SetInitialHpSafe(HealthManager hm, int hpVal)
    {
        if (hm == null) return;
        try
        {
            _initHpField?.SetValue(hm, hpVal);
        }
        catch { }
    }

    public static void EnsureFsmLoaded(this PlayMakerFSM? fsm)
    {
        if (fsm == null) return;
        if (PreprocessCache.Add(fsm))
        {
            try { fsm.Preprocess(); } catch { }
        }
        try
        {
            if (fsm.Fsm != null && !fsm.Fsm.Initialized)
            {
                _fsmInitMethod?.Invoke(fsm.Fsm, new object[] { fsm });
            }
        }
        catch { }

        try
        {
            var states = fsm.Fsm?.States;
            if (states == null) return;
            foreach (var st in states)
            {
                st.EnsureStateLoaded();
            }
        }
        catch (Exception ex)
        {
            AeternalEverwatcherPlugin.Log?.LogWarning($"[Helpers] EnsureFsmLoaded warning on '{fsm.FsmName}': {ex.Message}");
        }
    }

    public static void EnsureStateLoaded(this FsmState? st)
    {
        if (st == null) return;
        try
        {
            if (!LockedStates.TryGetValue(st, out _))
            {
                var current = st.Actions;
                if (current == null || current.Length == 0)
                {
                    st.LoadActions();
                }
                LockedStates.Add(st, new object());
            }

            _stateActionsLoadedField?.SetValue(st, true);
            if (_stateActionsLoadedProp != null && _stateActionsLoadedProp.CanWrite)
            {
                _stateActionsLoadedProp.SetValue(st, true);
            }
        }
        catch { }
    }

    internal static bool ShouldBlockLoadActions(FsmState? st)
    {
        if (st == null || !LockedStates.TryGetValue(st, out _)) return false;
        try
        {
            var existing = _stateActionsField != null
                ? _stateActionsField.GetValue(st) as FsmStateAction[]
                : st.Actions;
            // Note: existing.Length == 0 is valid when RemoveProjectileWallEvents intentionally empties "Wall End", "Floor?", or "Recycle"!
            if (existing == null) return false;

            _stateActionsLoadedField?.SetValue(st, true);
            if (_stateActionsLoadedProp != null && _stateActionsLoadedProp.CanWrite)
            {
                _stateActionsLoadedProp.SetValue(st, true);
            }

            foreach (var act in existing)
            {
                if (act == null) continue;
                try { act.Init(st); } catch { }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void AddCustomMethod(this FsmState? state, Action? callback)
    {
        if (state == null || callback == null) return;
        var stateName = state.Name ?? "";
        if (string.IsNullOrEmpty(stateName)) return;

        state.EnsureStateLoaded();
        var dedup = new DedupCallback(stateName, callback);

        var cbList = StateCallbacks.GetOrCreateValue(state);
        cbList.Callbacks.Add(dedup.Invoke);

        if (!CallbacksByName.TryGetValue(stateName, out var byNameList))
        {
            byNameList = new List<Action>();
            CallbacksByName[stateName] = byNameList;
        }
        byNameList.Add(dedup.Invoke);

        FsmUtil.AddMethod(state, dedup.Invoke);
    }

    internal static bool InvokeStatePrefixCallbacks(FsmState? state)
    {
        if (state == null) return false;
        if (!StateCallbacks.TryGetValue(state, out var list) || list.Callbacks.Count == 0)
            return false;
        var snapshot = list.Callbacks.ToArray();
        foreach (var cb in snapshot)
        {
            try { cb(); } catch { }
        }
        return true;
    }

    internal static bool InvokeStateCallbacksByName(string stateName)
    {
        if (string.IsNullOrEmpty(stateName)) return false;
        if (!CallbacksByName.TryGetValue(stateName, out var list) || list.Count == 0)
            return false;
        var snapshot = list.ToArray();
        foreach (var cb in snapshot)
        {
            try { cb(); } catch { }
        }
        return true;
    }

    public static GameObject? FindSceneObject(string exactName)
    {
        GameObject? found = GameObject.Find(exactName);
        if (found != null) return found;
        try
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root == null) continue;
                if (root.name == exactName) return root;
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name == exactName) return t.gameObject;
                }
            }
        }
        catch { }
        return null;
    }

    public static float GetPosDiffSpeed() =>
        Mathf.Clamp(Math.Abs(HeroController.instance.transform.position.x - AeternalEverwatcherPlugin.transform.position.x) * 30f, 230f, 270f);

    public static bool ObjLeftOfHornet(GameObject go) =>
        go.transform.position.x < HeroController.instance.transform.position.x;

    public static void MakeProjectileIgnoreEnvironment(GameObject projectile)
    {
        var colliders = projectile.GetComponentsInChildren<Collider2D>(true);
        if (colliders == null || colliders.Length == 0) return;
        var environmentLayer = LayerMask.NameToLayer("Terrain");
        var enemiesLayer = LayerMask.NameToLayer("Enemies");
        var heroBoxLayer = LayerMask.NameToLayer("HeroBox");

        // Keep global Enemies vs Terrain collision enabled so the boss never falls through the floor/walls!
        if (environmentLayer >= 0 && enemiesLayer >= 0)
        {
            Physics2D.IgnoreLayerCollision(enemiesLayer, environmentLayer, false);
        }

        if (_cachedTerrainColliders == null && environmentLayer >= 0)
        {
            try
            {
                var allCols = Object.FindObjectsByType<Collider2D>(FindObjectsSortMode.None);
                if (allCols != null)
                {
                    _cachedTerrainColliders = allCols.Where(c => c != null && c.gameObject.layer == environmentLayer).ToArray();
                }
            }
            catch { }
        }

        foreach (var col in colliders)
        {
            if (col == null) continue;
            col.isTrigger = true;
            if (heroBoxLayer >= 0)
            {
                Physics2D.IgnoreLayerCollision(col.gameObject.layer, heroBoxLayer, false);
            }
            if (_cachedTerrainColliders != null)
            {
                for (int i = 0; i < _cachedTerrainColliders.Length; i++)
                {
                    var scCol = _cachedTerrainColliders[i];
                    if (scCol != null)
                    {
                        try { Physics2D.IgnoreCollision(col, scCol, true); } catch { }
                    }
                }
            }
        }
    }

    // Matches PC AeternalEverwatcher and PaleAutomaton:
    // - Strips "WALL" transitions and RecycleSelf actions (preserving "Init" -> "Floor?" transition so the projectile initializes!)
    // - Empties and locks "Wall End", "Floor?", and "Recycle" so once the projectile enters "Floor?", it flies freely without recycling!
    public static void RemoveProjectileWallEvents(GameObject projectile)
    {
        var fsm = projectile.LocateMyFSM("Control") ?? projectile.GetComponent<PlayMakerFSM>();
        if (fsm == null) return;
        fsm.EnsureFsmLoaded();
        foreach (var state in fsm.FsmStates)
        {
            if (state == null) continue;
            state.EnsureStateLoaded();
            try { state.RemoveActionsOfType<RecycleSelf>(); } catch { }
            if (state.Transitions != null)
            {
                var newTransitions = state.Transitions
                    .Where(t => t != null && !string.Equals(t.EventName, "WALL", StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                if (newTransitions.Length != state.Transitions.Length) state.Transitions = newTransitions;
            }
            state.EnsureStateLoaded();
        }
        foreach (var stateName in new[] { "Wall End", "Floor?", "Recycle" })
        {
            var s = fsm.GetState(stateName);
            if (s == null) continue;
            s.EnsureStateLoaded();
            s.Transitions = Array.Empty<FsmTransition>();
            s.Actions = Array.Empty<FsmStateAction>();
            s.EnsureStateLoaded();
        }
    }

    public static void MakeProjectileRenderAboveWalls(GameObject projectile)
    {
        if (projectile == null) return;
        try
        {
            foreach (var sp in projectile.GetComponentsInChildren<tk2dBaseSprite>(true))
            {
                if (sp != null) sp.SortingOrder = 2000;
            }
            foreach (var r in projectile.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null) r.sortingOrder = 2000;
            }
        }
        catch { }
    }

    public static void removeEventFromState(string stateName, string eventName)
    {
        var state = AeternalEverwatcherPlugin.controlFsm.FsmStates.FirstOrDefault(s => s.Name == stateName);
        if (state == null || state.Transitions == null) return;
        state.EnsureStateLoaded();
        state.Transitions = state.Transitions
            .Where(t => t.EventName != eventName)
            .ToArray();
    }

    public static IEnumerator DestroyLater(GameObject go, float delay)
    {
        yield return new WaitForSeconds(delay);
        if (go != null) go.SetActive(false);
    }

    public static void SandColorSetup(GameObject wave, string name)
    {
        if (wave == null) return;
        wave.name = name;
        foreach (var pt in wave.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (pt == null) continue;
            if (pt.name is "sand_blown" or "particles_small") continue;
            var main = pt.main;
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white);
            var renderer = pt.GetComponent<ParticleSystemRenderer>();
            if (renderer != null && renderer.material != null)
            {
                renderer.material.color = Color.white;
                switch (pt.name)
                {
                    case "sand_burst  back":
                        renderer.material.SetColor(Color1, new Color(Settings.SAND_EFFECTS_BRIGHTNESS * 2f, Settings.SAND_EFFECTS_BRIGHTNESS * 2f, Settings.SAND_EFFECTS_BRIGHTNESS * 2f, 1f));
                        break;
                    case "sand_burst front":
                        renderer.material.SetColor(Color1, new Color(Settings.SAND_EFFECTS_BRIGHTNESS * (name == "sandTelegraph" ? 1.8f : 2.2f), Settings.SAND_EFFECTS_BRIGHTNESS * (name == "sandTelegraph" ? 1.5f : 2.2f), Settings.SAND_EFFECTS_BRIGHTNESS * (name == "sandTelegraph" ? 1.5f : 2.2f), 0.3f));
                        if (!Settings.BOSS_AND_PLAYER_ABOVE_SAND || name == "sandTelegraph") renderer.sortingOrder = 2000;
                        break;
                    default:
                        renderer.material.SetColor(Color1, new Color(Settings.SAND_EFFECTS_BRIGHTNESS * 2f, Settings.SAND_EFFECTS_BRIGHTNESS * 2f, Settings.SAND_EFFECTS_BRIGHTNESS * 2f, 1f));
                        break;
                }
            }
            // NOTE: UnityEngine.ParticleSystem+NoiseModule::set_enabled is stripped in Silksong Android IL2CPP!
            // Calling pt.noise.enabled throws MissingMethodException and aborts InitSandEffects()/Wake Roar 2.
            // We intentionally skip NoiseModule on Android so sandburst, groundWave, pcrBurst, and sandTelegraph initialize cleanly.
        }
    }

    public static void SandSpeedSetup(GameObject wave, float velLimit = 2.0f)
    {
        // NOTE: LimitVelocityOverLifetimeModule is stripped in Silksong Android IL2CPP!
        // Use preserved MainModule.startSpeedMultiplier instead so HybridCLR never throws MissingMethodException.
        if (wave == null) return;
        foreach (var pt in wave.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (pt == null) continue;
            try
            {
                var main = pt.main;
                main.startSpeedMultiplier = Mathf.Clamp(velLimit / 3f, 0.25f, 3f);
            }
            catch { }
        }
    }

    private static void GroundWaveSetup(GameObject wave)
    {
        if (wave == null) return;
        var damagerTf = wave.transform.FindRelativeTransformWithPath("damager", false);
        if (damagerTf != null)
        {
            var damagerHitboxOriginal = damagerTf.GetComponent<PolygonCollider2D>();
            if (damagerHitboxOriginal != null)
            {
                Vector2[] points = [new(-30f, 3f), new(30f, 3f), new(30f, 0f), new(-30f, 0f)];
                damagerHitboxOriginal.SetPath(0, points);
            }
        }
        // NOTE: ShapeModule.set_scale and EmissionModule.GetBursts/get_burstCount are stripped in Silksong Android IL2CPP!
        // Use preserved Transform.localScale, EmissionModule.SetBursts(Burst[]),Burst(float, short, short), and MainModule.set_maxParticles.
        foreach (var pt in wave.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (pt == null) continue;
            try
            {
                pt.transform.localScale = new Vector3(6f, 1f, 1f);
                var emission = pt.emission;
                ParticleSystem.Burst[] bursts = [new ParticleSystem.Burst(0f, (short)200, (short)400)];
                emission.SetBursts(bursts);
                var main = pt.main;
                main.maxParticles = 1000;
            }
            catch { }
        }
    }

    public static void EnsureSandEffectsInitialized()
    {
        try
        {
            if (CustomBehaviour.sandburstSmall == null && AeternalEverwatcherPlugin.transform != null)
            {
                Transform? slamTf = AeternalEverwatcherPlugin.transform.Find("Pt SwordSlam");
                if (slamTf != null)
                {
                    CustomBehaviour.sandburstSmall = Object.Instantiate(slamTf.gameObject);
                    CustomBehaviour.sandburstSmall.SetActive(false);
                    SandColorSetup(CustomBehaviour.sandburstSmall, "sandburstSmall");
                }
            }
            if (CustomBehaviour.sandburst == null && AeternalEverwatcherPlugin.controlFsm != null)
            {
                InitSandEffects();
            }
        }
        catch (Exception ex)
        {
            AeternalEverwatcherPlugin.Log?.LogWarning($"[Helpers] EnsureSandEffectsInitialized warning: {ex.Message}");
        }
    }

    public static void InitSandEffects()
    {
        var actGo = AeternalEverwatcherPlugin.controlFsm.GetLastActionOfType<ActivateGameObject>("Uppercut 1")?.gameObject?.GameObject?.Value;
        if (actGo == null) return;
        SandColorSetup(actGo, "sandburst");
        CustomBehaviour.sandburst = Object.Instantiate(actGo);
        CustomBehaviour.sandburst.SetActive(false);
        SandSpeedSetup(CustomBehaviour.sandburst, 3f);

        CustomBehaviour.groundWave = Object.Instantiate(CustomBehaviour.sandburst);
        CustomBehaviour.groundWave.SetActive(false);
        SandColorSetup(CustomBehaviour.groundWave, "groundWave");
        GroundWaveSetup(CustomBehaviour.groundWave);

        CustomBehaviour.pcrBurst = Object.Instantiate(CustomBehaviour.groundWave);
        CustomBehaviour.pcrBurst.name = "pcrBurst";
        CustomBehaviour.pcrBurst.SetActive(false);
        SandSpeedSetup(CustomBehaviour.groundWave);

        CustomBehaviour.sandTelegraph = Object.Instantiate(CustomBehaviour.groundWave);
        if (CustomBehaviour.sandTelegraph.transform.Find("damager") != null)
            Object.Destroy(CustomBehaviour.sandTelegraph.transform.Find("damager").gameObject);
        if (CustomBehaviour.sandTelegraph.transform.Find("sand_blown") != null)
            Object.Destroy(CustomBehaviour.sandTelegraph.transform.Find("sand_blown").gameObject);
        if (CustomBehaviour.sandTelegraph.transform.Find("particles_small") != null)
            Object.Destroy(CustomBehaviour.sandTelegraph.transform.Find("particles_small").gameObject);
        if (CustomBehaviour.sandTelegraph.transform.Find("sand_burst") != null)
            Object.Destroy(CustomBehaviour.sandTelegraph.transform.Find("sand_burst").gameObject);
        if (CustomBehaviour.sandTelegraph.transform.Find("sand_burst  back") != null)
            Object.Destroy(CustomBehaviour.sandTelegraph.transform.Find("sand_burst  back").gameObject);
        CustomBehaviour.sandTelegraph.name = "sandTelegraph";
        SandColorSetup(CustomBehaviour.sandTelegraph, "sandTelegraph");
        CustomBehaviour.sandTelegraph.SetActive(false);
    }

    public static IEnumerator FinishStateEarly(string eventName, float delay)
    {
        yield return new WaitForSeconds(delay);
        if (AeternalEverwatcherPlugin.controlFsm != null)
            AeternalEverwatcherPlugin.controlFsm.SendEvent(eventName);
    }

    public static bool CheckDamage()
    {
        if (!AeternalEverwatcherPlugin.tookDamage) return false;
        AeternalEverwatcherPlugin.tookDamage = false;
        return true;
    }

    public static void ModifyTerrain()
    {
        if (_terrainModifiedThisScene)
        {
            return;
        }
        _terrainModifiedThisScene = true;
        try
        {
            var battleRange = FindSceneObject("Battle Range");
            if (battleRange != null)
            {
                battleRange.transform.position = battleRange.transform.position with { x = 75.2f };
                battleRange.transform.localScale = new Vector3(5f, 25f, 1f);
            }
            var roomTrans = FindSceneObject("right1");
            if (roomTrans != null)
            {
                roomTrans.transform.localScale = roomTrans.transform.localScale with { y = 10f };
            }
            var camlock4 = FindSceneObject("CameraLockArea (4)");
            if (camlock4 != null)
            {
                camlock4.transform.position = camlock4.transform.position with { x = 81f };
                camlock4.transform.localScale = camlock4.transform.localScale with { x = 7f };
            }
            FindSceneObject("CameraLockArea (5)")?.SetActive(false);

            FindSceneObject("sand_centipede_scuffle")?.SetActive(false);
            FindSceneObject("Sand Centipede Hero Damager")?.SetActive(false);
            FindSceneObject("Sand Centipede Group")?.SetActive(false);
            FindSceneObject("Sand_Centipede_Ambient_Audio Variant")?.SetActive(false);

            FindSceneObject("terrain collider non slider")?.SetActive(false);
            FindSceneObject("terrain collider non slider (1)")?.SetActive(false);
            FindSceneObject("terrain collider non slider (2)")?.SetActive(false);
            FindSceneObject("terrain collider non slider (3)")?.SetActive(false);
            FindSceneObject("terrain collider (13)")?.SetActive(false);
            FindSceneObject("terrain collider (12)")?.SetActive(false);
            FindSceneObject("terrain collider (11)")?.SetActive(false);
            FindSceneObject("terrain collider (10)")?.SetActive(false);
            FindSceneObject("Roof Collider_Basic")?.SetActive(false);
            FindSceneObject("Roof Collider_Basic (2)")?.SetActive(false);

            var horn23 = FindSceneObject("Giant_Conch_bg_horn (23)");
            if (horn23 != null)
            {
                var roofFiller = Object.Instantiate(horn23);
                roofFiller.transform.localScale = new Vector3(4.3223f, 5.3747f, 1f);
                roofFiller.transform.position = new Vector3(159.4092f, 45.6818f, -5.1127f);
                roofFiller.transform.SetRotation2D(338.352f);
            }

            var tilemapGo = FindSceneObject("TileMap Render Data");
            if (tilemapGo != null && tilemapGo.transform.childCount > 0)
            {
                var tilemapRenderData = tilemapGo.transform.GetChild(0);
                foreach (string chunkName in new[] { "Chunk 1 5", "Chunk 1 4", "Chunk 1 3", "Chunk 0 5" })
                {
                    Transform? ch = tilemapRenderData.Find(chunkName);
                    if (ch != null)
                    {
                        foreach (var ec in ch.gameObject.GetComponents<EdgeCollider2D>())
                            if (ec != null) ec.enabled = false;
                    }
                }
                var terrain = tilemapRenderData.Find("Chunk 0 4");
                if (terrain != null)
                {
                    terrain.transform.localScale = terrain.localScale with { x = 300f };
                    terrain.transform.position = terrain.position with { x = 0f };
                    if (FindSceneObject("BorderLeftHitbox") == null)
                    {
                        var borderLeft = Object.Instantiate(terrain, terrain.parent);
                        borderLeft.transform.position = new Vector3(-2.6f, 5f, 0f);
                        borderLeft.transform.localScale = new Vector3(1f, 65f, 1f);
                        borderLeft.gameObject.AddComponent<NonSlider>();
                        if (borderLeft.gameObject.GetComponent<MeshRenderer>() != null)
                            borderLeft.gameObject.GetComponent<MeshRenderer>().enabled = false;
                        borderLeft.gameObject.name = "BorderLeftHitbox";
                    }
                    if (FindSceneObject("BorderRightHitbox") == null)
                    {
                        var borderRight = Object.Instantiate(terrain, terrain.parent);
                        borderRight.transform.position = new Vector3(173f, -2f, 0f);
                        borderRight.transform.localScale = new Vector3(1f, 65f, 1f);
                        borderRight.gameObject.AddComponent<NonSlider>();
                        if (borderRight.gameObject.GetComponent<MeshRenderer>() != null)
                            borderRight.gameObject.GetComponent<MeshRenderer>().enabled = false;
                        borderRight.gameObject.name = "BorderRightHitbox";
                    }
                    var stepFix = Object.Instantiate(terrain, terrain.parent);
                    stepFix.transform.position = new Vector3(173.9688f, 3.0291f, terrain.transform.position.z);
                }
            }

            if (FindSceneObject("Terrain Extension 1") == null)
            {
                var terrainExtension1 = new GameObject("Terrain Extension 1");
                var terrainExtension2 = new GameObject("Terrain Extension 2");
                HashSet<string> whiteList =
                [
                    "kingdom_gate_0000_sand_dune_ground",
                    "bone_deep",
                    "Bone_floor_02"
                ];
                HashSet<string> assetBlacklist =
                [
                    "kingdom_gate_0000_sand_dune_ground (28)",
                    "kingdom_gate_0000_sand_dune_ground (19)",
                    "bone_deep_0170_t (14)",
                    "bone_deep_0170_t (12)",
                    "bone_deep_0170_t (16)",
                    "bone_deep_0170_t (15)",
                    "bone_deep_0170_t (13)",
                ];
                foreach (var rootGameObject in SceneManager.GetActiveScene().GetRootGameObjects())
                {
                    if (rootGameObject != null &&
                        whiteList.Any(assetName => rootGameObject.name.StartsWith(assetName)) &&
                        !assetBlacklist.Contains(rootGameObject.name))
                    {
                        var newAsset = Object.Instantiate(rootGameObject, terrainExtension1.transform);
                        var objX = rootGameObject.transform.position.x;
                        var offsetFromCenter = objX - 108f - 10f;
                        newAsset.transform.position = rootGameObject.transform.position with { x = objX - offsetFromCenter * 2f };
                        var newAssetFar = Object.Instantiate(rootGameObject, terrainExtension2.transform);
                        newAssetFar.transform.position = rootGameObject.transform.position with { x = objX - offsetFromCenter * 2f - 54f };
                    }
                }
            }

            var envLayer = LayerMask.NameToLayer("Terrain");
            if (envLayer >= 0)
            {
                var allCols = Object.FindObjectsByType<Collider2D>(FindObjectsSortMode.None);
                if (allCols != null)
                {
                    _cachedTerrainColliders = allCols.Where(c => c != null && c.gameObject.layer == envLayer).ToArray();
                }
            }
        }
        catch (Exception ex)
        {
            AeternalEverwatcherPlugin.Log?.LogWarning($"[Helpers] ModifyTerrain warning: {ex.Message}");
        }
    }

    public static void SetSpearX(GameObject spear, float x)
    {
        if (spear != null)
            spear.transform.position = spear.transform.position with { x = x };
    }

    public static readonly int Color1 = Shader.PropertyToID("_Color");
}
