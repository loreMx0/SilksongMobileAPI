using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Architect.Behaviour.Utility;
using GlobalEnums;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using Silksong.AssetHelper.ManagedAssets;
using Silksong.FsmUtil;
using Silksong.FsmUtil.Actions;
using UnityEngine;
using UnityEngine.SceneManagement;
using Bounds = UnityEngine.Bounds;
using Object = UnityEngine.Object;

namespace PaleAutomaton;

public static class Helpers
{
    private static readonly WaitForSeconds _waitForSeconds0_15 = new(0.15f);
    private static readonly WaitForSeconds _waitForSeconds1 = new(1);

    private const BindingFlags AllInstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly FieldInfo? _tk2dCamField =
        AccessTools.Field(typeof(GameCameras), "tk2dCam");
    private static readonly PropertyInfo? _tk2dCamProp =
        AccessTools.Property(typeof(GameCameras), "tk2dCam");
    private static PropertyInfo? _zoomFactorProp;
    private static FieldInfo? _zoomFactorField;

    private static readonly MethodInfo? _onInsideStateChangedMethod =
        AccessTools.Method(typeof(CameraLockArea), "OnInsideStateChanged", new[] { typeof(bool) })
        ?? AccessTools.Method(typeof(CameraLockArea), "OnInsideStateChanged");
    private static readonly PropertyInfo? _ignoreInSuperjumpProp =
        AccessTools.Property(typeof(CameraLockArea), "IgnoreInSuperjump")
        ?? AccessTools.Property(typeof(CameraLockArea), "ignoreInSuperjump");
    private static readonly FieldInfo? _ignoreInSuperjumpField =
        AccessTools.Field(typeof(CameraLockArea), "IgnoreInSuperjump")
        ?? AccessTools.Field(typeof(CameraLockArea), "ignoreInSuperjump");

    private static readonly MethodInfo? _fsmInitMethod =
        AccessTools.Method(typeof(Fsm), "Init", new[] { typeof(MonoBehaviour) });
    private static readonly PropertyInfo? _stateActionsLoadedProp =
        AccessTools.Property(typeof(FsmState), "ActionsLoaded");
    private static readonly FieldInfo? _stateActionsLoadedField =
        AccessTools.Field(typeof(FsmState), "actionsLoaded");
    private static readonly FieldInfo? _stateActionsField =
        AccessTools.Field(typeof(FsmState), "actions");

    private sealed class DedupCallback
    {
        private readonly Action _callback;
        private readonly string _stateName;
        private int _lastRunFrame = -1;

        public DedupCallback(string stateName, Action callback)
        {
            _stateName = stateName;
            _callback = callback;
        }

        public void Invoke()
        {
            var frame = Time.frameCount;
            if (_lastRunFrame == frame) return;
            _lastRunFrame = frame;
            try
            {
                _callback();
            }
            catch (Exception ex)
            {
                PaleAutomatonPlugin.Log?.LogError($"[PaleAutomaton] State callback error in '{_stateName}': {ex}");
            }
        }
    }

    private sealed class StateCallbackList
    {
        public readonly List<Action> Callbacks = new();
    }

    // Separate Prefix (runBeforeActions: true / InsertCustomMethod) from Postfix (runBeforeActions: false)
    // so end-of-state callbacks run AFTER the state's native PlayMaker actions have initialized!
    private static readonly ConditionalWeakTable<FsmState, StateCallbackList> StatePrefixCallbacks = new();
    private static readonly ConditionalWeakTable<FsmState, StateCallbackList> StatePostfixCallbacks = new();
    private static readonly HashSet<PlayMakerFSM> PreprocessCache = new();
    internal static readonly Dictionary<string, List<Action>> PrefixCallbacksByName = new();
    internal static readonly Dictionary<string, List<Action>> PostfixCallbacksByName = new();
    private static readonly ConditionalWeakTable<FsmState, object> LockedStates = new();

    public static Vector3 savedLockAreaPosition;
    public static Vector3 savedLockAreaScale;
    public static float savedCamXMin;
    public static float savedCamXMax;
    public static float savedCamYMin;
    public static float savedCamYMax;
    public static bool savedLockAreaEnabled;
    public static bool lockAreaStateSaved;
    public static Vector3 savedMainTerrainPos;
    public static Vector3 savedTerrainColliderPos;
    public static Vector3 savedTerrainColliderScale;
    public static bool arenaStateSaved;

    public static void ClearCallbacks()
    {
        PrefixCallbacksByName.Clear();
            PostfixCallbacksByName.Clear();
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
        catch { }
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
                : null;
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

    public static void AddCustomMethod(this FsmState? state, Action? callback, bool runBeforeActions = false)
    {
        if (callback == null || state == null) return;
        var stateName = state.Name ?? "";
        if (string.IsNullOrEmpty(stateName)) return;

        state.EnsureStateLoaded();
        var dedup = new DedupCallback(stateName, callback);

        if (runBeforeActions)
        {
            var list = StatePrefixCallbacks.GetOrCreateValue(state);
            list.Callbacks.Add(dedup.Invoke);

            if (!PrefixCallbacksByName.TryGetValue(stateName, out var nameList))
            {
                nameList = new List<Action>();
                PrefixCallbacksByName[stateName] = nameList;
            }
            nameList.Add(dedup.Invoke);
        }
        else
        {
            var list = StatePostfixCallbacks.GetOrCreateValue(state);
            list.Callbacks.Add(dedup.Invoke);

            if (!PostfixCallbacksByName.TryGetValue(stateName, out var nameList))
            {
                nameList = new List<Action>();
                PostfixCallbacksByName[stateName] = nameList;
            }
            nameList.Add(dedup.Invoke);
        }

        try
        {
            var invokeAction = new Silksong.FsmUtil.Actions.InvokeMethod(dedup.Invoke);
            if (runBeforeActions)
                state.InsertAction(invokeAction, 0);
            else
                state.AddAction(invokeAction);
            invokeAction.Init(state);
        }
        catch { }
    }

    public static void InsertCustomMethod(this FsmState? state, Action? callback, int index = 0)
    {
        if (state == null || callback == null) return;
        state.EnsureStateLoaded();
        var stateName = state.Name ?? "";
        var dedup = new DedupCallback(stateName, callback);
        if (index == 0)
        {
            var list = StatePrefixCallbacks.GetOrCreateValue(state);
            list.Callbacks.Add(dedup.Invoke);
            if (!string.IsNullOrEmpty(stateName))
            {
                if (!PrefixCallbacksByName.TryGetValue(stateName, out var nameList))
                {
                    nameList = new List<Action>();
                    PrefixCallbacksByName[stateName] = nameList;
                }
                nameList.Add(dedup.Invoke);
            }
        }
        else
        {
            var list = StatePostfixCallbacks.GetOrCreateValue(state);
            list.Callbacks.Add(dedup.Invoke);
            if (!string.IsNullOrEmpty(stateName))
            {
                if (!PostfixCallbacksByName.TryGetValue(stateName, out var nameList))
                {
                    nameList = new List<Action>();
                    PostfixCallbacksByName[stateName] = nameList;
                }
                nameList.Add(dedup.Invoke);
            }
        }
        try
        {
            var invokeAction = new Silksong.FsmUtil.Actions.InvokeMethod(dedup.Invoke);
            state.InsertAction(invokeAction, index);
            invokeAction.Init(state);
        }
        catch { /* ignored */ }
    }

    internal static bool InvokeStatePrefixCallbacks(FsmState? state)
    {
        if (state == null) return false;
        if (!StatePrefixCallbacks.TryGetValue(state, out var list) || list.Callbacks.Count == 0)
            return false;
        for (var i = 0; i < list.Callbacks.Count; i++)
        {
            try { list.Callbacks[i]?.Invoke(); } catch { }
        }
        return true;
    }

    internal static bool InvokeStatePrefixCallbacksByName(string stateName)
    {
        if (string.IsNullOrEmpty(stateName)) return false;
        if (!PrefixCallbacksByName.TryGetValue(stateName, out var list) || list.Count == 0) return false;
        for (var i = 0; i < list.Count; i++)
        {
            try { list[i]?.Invoke(); } catch { }
        }
        return true;
    }

    internal static bool InvokeStatePostfixCallbacks(FsmState? state)
    {
        if (state == null || !StatePostfixCallbacks.TryGetValue(state, out var list) || list.Callbacks.Count == 0)
            return false;
        for (var i = 0; i < list.Callbacks.Count; i++)
        {
            try { list.Callbacks[i]?.Invoke(); } catch { }
        }
        return true;
    }

    internal static bool InvokeStatePostfixCallbacksByName(string stateName)
    {
        if (string.IsNullOrEmpty(stateName)) return false;
        if (!PostfixCallbacksByName.TryGetValue(stateName, out var list) || list.Count == 0) return false;
        for (var i = 0; i < list.Count; i++)
        {
            try { list[i]?.Invoke(); } catch { }
        }
        return true;
    }

    public static float GetCameraZoom()
    {
        try
        {
            if (GameCameras.instance == null) return 1f;
            var cam = _tk2dCamField != null
                ? _tk2dCamField.GetValue(GameCameras.instance)
                : _tk2dCamProp?.GetValue(GameCameras.instance);
            if (cam == null) return 1f;
            var t = cam.GetType();
            _zoomFactorProp ??= AccessTools.Property(t, "ZoomFactor");
            if (_zoomFactorProp != null && _zoomFactorProp.GetValue(cam) is float fProp) return fProp;
            _zoomFactorField ??= AccessTools.Field(t, "ZoomFactor") ?? AccessTools.Field(t, "zoomFactor") ?? AccessTools.Field(t, "_zoomFactor");
            if (_zoomFactorField != null && _zoomFactorField.GetValue(cam) is float fField) return fField;
        }
        catch { /* ignored */ }
        return 1f;
    }

    public static void SetCameraZoom(float zoom)
    {
        try
        {
            if (GameCameras.instance == null) return;
            var cam = _tk2dCamField != null
                ? _tk2dCamField.GetValue(GameCameras.instance)
                : _tk2dCamProp?.GetValue(GameCameras.instance);
            if (cam == null) return;
            var t = cam.GetType();
            _zoomFactorProp ??= AccessTools.Property(t, "ZoomFactor");
            if (_zoomFactorProp != null && _zoomFactorProp.CanWrite)
            {
                _zoomFactorProp.SetValue(cam, zoom);
                return;
            }
            _zoomFactorField ??= AccessTools.Field(t, "ZoomFactor") ?? AccessTools.Field(t, "zoomFactor") ?? AccessTools.Field(t, "_zoomFactor");
            _zoomFactorField?.SetValue(cam, zoom);
        }
        catch { /* ignored */ }
    }

    public static void SetTk2dSpritesSortingOrder(GameObject root, int sortingOrder)
    {
        if (root == null) return;
        foreach (var comp in root.GetComponentsInChildren<Component>(true))
        {
            if (comp == null || comp.GetType().Name != "tk2dSprite") continue;
            var t = comp.GetType();
            var prop = t.GetProperty("SortingOrder", AllInstanceFlags);
            if (prop != null && prop.CanWrite) prop.SetValue(comp, sortingOrder);
        }
    }

    public static void SetTk2dSpritesRenderLayer(GameObject root, int renderLayer)
    {
        if (root == null) return;
        foreach (var comp in root.GetComponentsInChildren<Component>(true))
        {
            if (comp == null || comp.GetType().Name != "tk2dSprite") continue;
            var t = comp.GetType();
            var field = t.GetField("renderLayer", AllInstanceFlags);
            if (field != null) field.SetValue(comp, renderLayer);
            else
            {
                var prop = t.GetProperty("renderLayer", AllInstanceFlags);
                if (prop != null && prop.CanWrite) prop.SetValue(comp, renderLayer);
            }
        }
    }

    public static void InvokeOnInsideStateChanged(this CameraLockArea area, bool isInside)
    {
        if (area == null) return;
        try
        {
            _onInsideStateChangedMethod?.Invoke(area, new object[] { isInside });
        }
        catch { /* ignored */ }
    }

    public static bool GetIgnoreInSuperjump(this CameraLockArea area)
    {
        if (area == null) return false;
        try
        {
            if (_ignoreInSuperjumpProp != null && _ignoreInSuperjumpProp.GetValue(area) is bool bProp) return bProp;
            if (_ignoreInSuperjumpField != null && _ignoreInSuperjumpField.GetValue(area) is bool bField) return bField;
        }
        catch { /* ignored */ }
        return false;
    }

    public static bool IsManagedAssetDone<T>(ManagedAsset<T>? asset) where T : Object
    {
        if (asset == null) return false;
        try
        {
            if (asset.IsLoaded) return true;
#if LOCAL_ANDROID_BUILD
            return asset.Handle.HasValue && asset.Handle.Value.IsDone;
#else
            return asset.Handle.IsDone;
#endif
        }
        catch
        {
            return false;
        }
    }

    public static T? GetManagedAssetResult<T>(ManagedAsset<T>? asset) where T : Object
    {
        if (asset == null) return null;
        try
        {
#if LOCAL_ANDROID_BUILD
            return asset.Handle.HasValue ? asset.Handle.Value.Result : null;
#else
            return asset.Handle.Result;
#endif
        }
        catch
        {
            return null;
        }
    }

    public static void InitializeProjectileTemplatesFromBoss(PlayMakerFSM? fsm, GameObject? bossRoot = null)
    {
        try
        {
            if (fsm != null)
            {
                ScanFsmForProjectiles(fsm);
            }

            var root = bossRoot ?? PaleAutomatonPlugin.songKnight;
            if (root != null)
            {
                foreach (var childFsm in root.GetComponentsInChildren<PlayMakerFSM>(true))
                {
                    if (childFsm != null && childFsm != fsm)
                        ScanFsmForProjectiles(childFsm);
                }

                foreach (var comp in root.GetComponentsInChildren<Component>(true))
                {
                    if (comp == null || comp.GetType().Name != "PersonalObjectPool") continue;
                    var t = comp.GetType();
                    var poolField = AccessTools.Field(t, "startupPool") ?? AccessTools.Field(t, "StartupPool");
                    var poolProp = AccessTools.Property(t, "startupPool") ?? AccessTools.Property(t, "StartupPool");
                    var listObj = poolField != null ? poolField.GetValue(comp) : poolProp?.GetValue(comp);
                    if (listObj is IEnumerable enumerable)
                    {
                        foreach (var item in enumerable)
                        {
                            if (item == null) continue;
                            var it = item.GetType();
                            var pfField = AccessTools.Field(it, "prefab") ?? AccessTools.Field(it, "Prefab");
                            var pfProp = AccessTools.Property(it, "prefab") ?? AccessTools.Property(it, "Prefab");
                            var prefab = (pfField != null ? pfField.GetValue(item) : pfProp?.GetValue(item)) as GameObject;
                            CheckAndPrepareCandidatePrefab(prefab);
                        }
                    }
                }
            }

            if (!CustomBehaviour.crossSlashSetup || !CustomBehaviour.skProjectileSetup)
            {
                foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
                {
                    if (go == null || string.IsNullOrEmpty(go.name)) continue;
                    if (go.name.EndsWith("_POOLED", StringComparison.Ordinal)) continue;
                    CheckAndPrepareCandidatePrefab(go);
                    if (CustomBehaviour.crossSlashSetup && CustomBehaviour.skProjectileSetup)
                        break;
                }
            }
        }
        catch { }
    }

    private static void ScanFsmForProjectiles(PlayMakerFSM fsm)
    {
        fsm.EnsureFsmLoaded();
        var states = fsm.Fsm?.States;
        if (states != null)
        {
            foreach (var state in states)
            {
                if (state?.Actions == null) continue;
                foreach (var act in state.Actions)
                {
                    if (act is SpawnObjectFromGlobalPool spawnAct)
                    {
                        CheckAndPrepareCandidatePrefab(spawnAct.gameObject?.Value);
                    }
                    else if (act is CreateObject createAct)
                    {
                        CheckAndPrepareCandidatePrefab(createAct.gameObject?.Value);
                    }
                }
            }
        }

        var goVars = fsm.FsmVariables?.GameObjectVariables;
        if (goVars != null)
        {
            foreach (var gv in goVars)
            {
                CheckAndPrepareCandidatePrefab(gv?.Value);
            }
        }
    }

    private static void CheckAndPrepareCandidatePrefab(GameObject? prefab)
    {
        if (prefab == null || string.IsNullOrEmpty(prefab.name)) return;
        if (!CustomBehaviour.crossSlashSetup &&
            prefab.name.StartsWith("Song Knight CrossSlash", StringComparison.OrdinalIgnoreCase))
        {
            PrepareCrossSlashTemplate(prefab);
        }
        else if (!CustomBehaviour.skProjectileSetup &&
                 prefab.name.StartsWith("Song Knight Projectile", StringComparison.OrdinalIgnoreCase))
        {
            PrepareWindSlashTemplate(prefab);
        }
    }

    public static void PrepareCrossSlashTemplate(GameObject sourcePrefab)
    {
        if (sourcePrefab == null || CustomBehaviour.crossSlashSetup) return;
        try
        {
            var parent = Pools.EnsureParent();
            CustomBehaviour.crossSlashSetup = Object.Instantiate(sourcePrefab, parent.transform, true);
            CustomBehaviour.crossSlashSetup.SetActive(false);
            CustomBehaviour.crossSlashSetup.transform.localScale = new Vector3(2.50f, 2.50f, 1.00f);
            MakeProjectileRenderAboveWalls(CustomBehaviour.crossSlashSetup);
            CustomBehaviour.crossSlashSetup.name = "CrossSlashSetup";
            var csFsm = CustomBehaviour.crossSlashSetup.GetComponent<PlayMakerFSM>();
            if (csFsm != null)
            {
                csFsm.EnsureFsmLoaded();
                csFsm.GetState("Recycle")?.RemoveActionsOfType<RecycleSelf>();
            }
        }
        catch { }
    }

    public static void PrepareWindSlashTemplate(GameObject sourcePrefab)
    {
        if (sourcePrefab == null || CustomBehaviour.skProjectileSetup) return;
        try
        {
            var parent = Pools.EnsureParent();
            CustomBehaviour.skProjectileSetup = Object.Instantiate(sourcePrefab, parent.transform, true);
            CustomBehaviour.skProjectileSetup.SetActive(false);
            CustomBehaviour.skProjectileSetup.transform.position = new Vector3(0, -1000, 0);
            CustomBehaviour.skProjectileSetup.name = "WindSlash";
            var col = CustomBehaviour.skProjectileSetup.GetComponent<Collider2D>();
            if (col != null) col.isTrigger = true;
            MakeProjectileIgnoreEnvironment(CustomBehaviour.skProjectileSetup);
            RemoveProjectileWallEvents(CustomBehaviour.skProjectileSetup);
            MakeProjectileRenderAboveWalls(CustomBehaviour.skProjectileSetup);
            if (CustomBehaviour.skProjectileSetup.GetComponent<ProjectileMover>() == null)
                CustomBehaviour.skProjectileSetup.AddComponent<ProjectileMover>();
            var dh = CustomBehaviour.skProjectileSetup.GetComponent<DamageHero>();
            if (dh != null) dh.SetDamageAmount(2);
        }
        catch { }
    }

    public static void MakeProjectileIgnoreEnvironment(GameObject projectile)
    {
        var colliders = projectile.GetComponentsInChildren<Collider2D>(true);
        if (colliders == null || colliders.Length == 0) return;
        foreach (var col in colliders)
        {
            var environmentLayer = LayerMask.NameToLayer("Terrain");
            if (environmentLayer >= 0) Physics2D.IgnoreLayerCollision(projectile.layer, environmentLayer, true);
            col.isTrigger = true;
        }
    }
    public static void MakeProjectileRenderAboveWalls(GameObject projectile)
    {
        SetTk2dSpritesSortingOrder(projectile, 1000);
    }
    public static void RemoveProjectileWallEvents(GameObject projectile)
    {
        var fsm = projectile.LocateMyFSM("Control") ?? projectile.GetComponent<PlayMakerFSM>();
        if (fsm == null) return;
        fsm.EnsureFsmLoaded();
        foreach (var state in fsm.FsmStates)
        {
            if (state == null) continue;
            state.EnsureStateLoaded();
            var newTransitions = state.Transitions.Where(t => !t.EventName.Equals("WALL", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (newTransitions.Length != state.Transitions.Length) state.Transitions = newTransitions;
            state.RemoveActionsOfType<RecycleSelf>();
        }
        foreach (var stateName in new[] { "Wall End", "Floor?", "Recycle" })
        {
            var s = fsm.GetState(stateName);
            if (s == null) continue;
            s.EnsureStateLoaded();
            s.Transitions = [];
            s.Actions = [];
        }
    }
    public static void RemoveEventFromState(string stateName, string eventName)
    {
        var state = PaleAutomatonPlugin.controlFsm?.FsmStates?.FirstOrDefault(s => s.Name == stateName);
        if (state == null) return;
        state.EnsureStateLoaded();
        state.Transitions = state.Transitions.Where(t => t.EventName != eventName).ToArray();
    }
    public static IEnumerator DelayedTurnAround(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (PaleAutomatonPlugin.controlFsm != null)
            PaleAutomatonPlugin.controlFsm.transform.FlipLocalScale(x:true);
    }
    public static IEnumerator ScheduleNextState(float delay, string state)
    {
        yield return new WaitForSeconds(delay);
        if (PaleAutomatonPlugin.controlFsm != null && !PaleAutomatonPlugin.PHASE_3 && !CustomBehaviour.teleporting && !PaleAutomatonPlugin.dead)
        {
            if (PaleAutomatonPlugin.rb != null &&
                (state == "Windslash G" || state == "Windslash A" || state == "WindSlash" || state == "DashStab Antic"))
            {
                PaleAutomatonPlugin.rb.velocity = new Vector2(0f, Mathf.Min(0f, PaleAutomatonPlugin.rb.velocity.y));
                if (state != "Windslash A") PaleAutomatonPlugin.rb.gravityScale = 3f;
            }
            PaleAutomatonPlugin.controlFsm.SetState(state);
        }
    }
    private static void SetupGroundSpikeHitbox(GameObject groundSpikesCollider)
    {
        groundSpikesCollider.name = "GroundSpikeColliderComponent";
        groundSpikesCollider.layer = LayerMask.NameToLayer("Enemies");
        var damageHero = groundSpikesCollider.GetComponent<DamageHero>() ?? groundSpikesCollider.AddComponent<DamageHero>();
        if (damageHero != null)
        {
            damageHero.SetDamageAmount(2);
            damageHero.hazardType = HazardType.NON_HAZARD;
        }
        var collider = groundSpikesCollider.GetComponent<PolygonCollider2D>() ?? groundSpikesCollider.AddComponent<PolygonCollider2D>();
        if (collider != null)
        {
            collider.name = "GroundSpikeColliderComponent";
            collider.SetPath(0, new List<Vector2>()
            {
                new(0, 0),
                new(0, 1),
                new(1, 1),
                new(1, 0),
            });
        }
        groundSpikesCollider.transform.position = groundSpikesCollider.transform.position with { y = 12.5f };
        groundSpikesCollider.transform.localScale = groundSpikesCollider.transform.localScale with { y = 180 };
        groundSpikesCollider.transform.localScale = groundSpikesCollider.transform.localScale with { x = 16.4f };
    }
    public static IEnumerator TpEffect(bool corpse = false)
    {
        var tpEffect = Pools.GetTpEffect();
        if (tpEffect == null) yield break;
        tpEffect.transform.position = !corpse ? PaleAutomatonPlugin.songKnight.transform.position : PaleAutomatonPlugin.songKnight.transform.Find("Corpse Song Knight(Clone)").transform.position;
        tpEffect.SetActive(true);
        PaleAutomatonPlugin.healthManager?.SpriteFlash?.flashArmoured();
        yield return _waitForSeconds1;
        if (tpEffect != null) tpEffect.SetActive(false);
    }
    public static IEnumerator DiveTurnaround()
    {
        yield return _waitForSeconds0_15;
        if (PaleAutomatonPlugin.songKnight == null || HeroController.instance == null) yield break;
        if (PaleAutomatonPlugin.songKnight.transform.localScale.x > 0)
        {
            if (PaleAutomatonPlugin.songKnight.transform.position.x < HeroController.instance.transform.position.x) PaleAutomatonPlugin.songKnight.transform.FlipLocalScale(x: true);
        }
        else
        {
            if (PaleAutomatonPlugin.songKnight.transform.position.x > HeroController.instance.transform.position.x) PaleAutomatonPlugin.songKnight.transform.FlipLocalScale(x: true);
        }
    }
    public static Vector2 GetNormalizedDirection()
    {
        var res = (HeroController.instance.transform.position - PaleAutomatonPlugin.songKnight.transform.position).normalized;
        res.x = Math.Abs(res.x);
        return res;
    }
    public static void LookAtHornet() 
    {
        if (HeroController.instance == null || PaleAutomatonPlugin.songKnight == null || PaleAutomatonPlugin.controlFsm == null) return;
        var diff = HeroController.instance.transform.position - PaleAutomatonPlugin.songKnight.transform.position;
        var angle = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
        if (HeroController.instance.transform.position.x < PaleAutomatonPlugin.songKnight.transform.position.x) angle -= 180;
        PaleAutomatonPlugin.songKnight.transform.rotation = Quaternion.Euler(0, 0, PaleAutomatonPlugin.controlFsm.ActiveStateName.Equals("Dive Antic") ? 0 : angle);
    }
    public static float GetAdaptedSpeed(float speed, float min, float max) => Mathf.Clamp(Math.Abs(HeroController.instance.transform.position.x - PaleAutomatonPlugin.songKnight.transform.position.x) * speed, min, max);
    public static Vector2[]? originalDownSlash = null!;
    public static Vector2[]? originalDownSlashAlt = null!;
    private static readonly Vector2[] expandedDownSlash = [
        new(3.524622f, 0.000000f),
        new(3.256326f, 1.211478f),
        new(2.492284f, 2.238519f),
        new(1.348815f, 2.924766f),
        new(0.000000f, 3.165744f),
        new(-1.348815f, 2.924766f),
        new(-2.492284f, 2.238519f),
        new(-3.256326f, 1.211478f),
        new(-3.524622f, 0.000000f),
        new(-3.256326f, -1.211478f),
        new(-2.492284f, -2.238519f),
        new(-1.348815f, -2.924766f),
        new(-0.000000f, -3.165744f),
        new(1.348815f, -2.924766f),
        new(2.492284f, -2.238519f),
        new(3.256326f, -1.211478f),
    ];
    public static void ToggleDownSlashHitbox(bool useExpanded)
    {
        if (originalDownSlash == null || originalDownSlashAlt == null || HeroController.instance == null) return;
        var wanderer = HeroController.instance.transform.Find("Attacks")?.Find("Wanderer");
        if (wanderer == null) return;
        wanderer.Find("DownSlash")?.GetComponent<PolygonCollider2D>()?.SetPath(0, useExpanded ? expandedDownSlash : originalDownSlash);
        wanderer.Find("DownSlashAlt")?.GetComponent<PolygonCollider2D>()?.SetPath(0, useExpanded ? expandedDownSlash : originalDownSlashAlt);
    }
    public static void DisableChargingEffects()
    {
        if (PaleAutomatonPlugin.songKnight == null || PaleAutomatonPlugin.songKnight.transform.childCount <= 18) return;
        PaleAutomatonPlugin.songKnight.transform.GetChild(17).gameObject.SetActive(false);
        PaleAutomatonPlugin.songKnight.transform.GetChild(18).gameObject.SetActive(false);
    }
    public static void UpdateSaveHeroClamps()
    {
        if (HeroController.instance == null) return;
        var heroX = HeroController.instance.transform.position.x;

        PaleAutomatonPlugin.controlFsm.EnsureFsmLoaded();
        var dashSlash3Clamp = PaleAutomatonPlugin.controlFsm?.GetFirstActionOfType<FloatClamp>("Dash Slash 3");
        if (dashSlash3Clamp != null)
        {
            dashSlash3Clamp.minValue = heroX - 1000;
            dashSlash3Clamp.maxValue = heroX + 1000;
        }

        var saveHeroFsm = PaleAutomatonPlugin.songKnight?.LocateMyFSM("Save Hero");
        if (saveHeroFsm != null)
        {
            saveHeroFsm.EnsureFsmLoaded();
            var state2Clamp = saveHeroFsm.GetFirstActionOfType<FloatClamp>("State 2");
            if (state2Clamp != null)
            {
                state2Clamp.minValue = heroX - 1000;
                state2Clamp.maxValue = heroX + 1000;
            }
        }

        var meshRenderer = PaleAutomatonPlugin.songKnight?.GetComponent<MeshRenderer>();
        if (meshRenderer != null)
        {
            meshRenderer.forceRenderingOff = false;
            meshRenderer.bounds = new Bounds(HeroController.instance.transform.position, new Vector3(1000f, 1000f, 1000f));
        }
    }
    private static readonly HashSet<string> arenaWhitelist = [
        "Black Thread States",
        "strut_bg_song_bridge_example",
        "Main Terrain Art",
        "Cloned Terrain Art",
        "GroundSpikesParent",
        "FallKiller",
        "GroundSpikeColliderComponent",
        "GroundSpikesCollider",
        "song_city_default (1)",
        "GameObject (11)",
        "wind_tiled_set",
        "Hero Corpse Marker (10)",
        "Hornet Cocoon Corpse(Clone)",
        "BlurPlane",
        "Spike Collider",
        "CameraLockArea (1)",
        "Camera Wind Region",
        "terrain collider",
        "Terrain Collider",
        "BossHealthBarCanvas",
        "Boss Scene - To Additive Load(Clone)",
    ];
    private static readonly HashSet<string> arenaBlacklist = [
        "dust_root_bg_set (1)",
        "dust_root_bg_set",
        "black_fader_moon (4)",
    ];
    public static GameObject mainTerrainArt = null!;
    public static GameObject clonedTerrainArt = null!;
    public static GameObject clonedGroundSpikes = null!;
    public static GameObject clonedGroundSpikesCollider = null!;
    public static GameObject fallKiller = null!;
    public static GameObject cameraLockArea = null!;
    public static ConstrainPosition constrainPosition = null!;

    private static GlareKiller? _glareKiller;

    public static void EnableGlareKiller()
    {
        if (_glareKiller != null) return;
        try
        {
            var go = new GameObject("PaleAutomaton_GlareKiller");
            Object.DontDestroyOnLoad(go);
            _glareKiller = go.AddComponent<GlareKiller>();
        }
        catch { }
    }

    public static void RestoreCameraState()
    {
        try
        {
            if (cameraLockArea == null || !lockAreaStateSaved) return;
            cameraLockArea.transform.position = savedLockAreaPosition;
            cameraLockArea.transform.localScale = savedLockAreaScale;
            var cla = cameraLockArea.GetComponent<CameraLockArea>();
            if (cla != null)
            {
                cla.cameraXMin = savedCamXMin;
                cla.cameraXMax = savedCamXMax;
                cla.cameraYMin = savedCamYMin;
                cla.cameraYMax = savedCamYMax;
                cla.enabled = false;
                cla.enabled = savedLockAreaEnabled;
                cla.InvokeOnInsideStateChanged(true);
            }
            if (GameCameras.instance != null && GameCameras.instance.cameraController != null)
            {
                GameCameras.instance.cameraController.SetAllowExitingSceneBounds(false);
            }
            lockAreaStateSaved = false;
        }
        catch { }
    }

    public static void SetupArena()
    {
        try
        {
            PaleAutomatonPlugin.Log?.LogInfo("[PaleAutomaton] Helpers.SetupArena() starting...");
            constrainPosition = PaleAutomatonPlugin.songKnight.GetComponent<ConstrainPosition>()
                                ?? PaleAutomatonPlugin.songKnight.AddComponent<ConstrainPosition>();
            constrainPosition.constrainY = true;
            constrainPosition.SetYMax(HeroController.instance.transform.position.y + 100);
            constrainPosition.SetYMin(11);

            GameCameras.instance.cameraController.SetAllowExitingSceneBounds(true);
            var sceneBorderRemover = new GameObject("Scene Border Remover");
            Object.DontDestroyOnLoad(sceneBorderRemover);
            SceneBorderRemover.Init();
            sceneBorderRemover.AddComponent<SceneBorderRemover>();
            sceneBorderRemover.transform.position = new Vector3(0, 0, 0.1f);

            var arenaRoots = PaleAutomatonPlugin.GetArenaRootGameObjects();
            var spikeColliderOrig = arenaRoots.FirstOrDefault(g => g != null && g.name == "Spike Collider")
                                    ?? GameObject.Find("Spike Collider");

            if (PaleAutomatonPlugin.terrainCollider != null)
            {
                if (PaleAutomatonPlugin.terrainCollider.transform.position.y > 1000f)
                    PaleAutomatonPlugin.terrainCollider.transform.position = PaleAutomatonPlugin.terrainCollider.transform.position with { y = 0 };
                PaleAutomatonPlugin.terrainCollider.transform.localScale = PaleAutomatonPlugin.terrainCollider.transform.localScale with { x = 3f };
                PaleAutomatonPlugin.terrainCollider.transform.position = PaleAutomatonPlugin.terrainCollider.transform.position with { x = -100 };
            }

            if (spikeColliderOrig != null)
            {
                CustomBehaviour.groundSpikesCollider = Object.Instantiate(spikeColliderOrig);
                SetupGroundSpikeHitbox(CustomBehaviour.groundSpikesCollider);
                CustomBehaviour.groundSpikesCollider.SetActive(false);

                fallKiller = Object.Instantiate(spikeColliderOrig);
                SetupGroundSpikeHitbox(fallKiller);
                fallKiller.name = "FallKiller";
                fallKiller.transform.position = fallKiller.transform.position with { y = -2 };
                fallKiller.GetComponent<DamageHero>()?.SetDamageAmount(999);
                fallKiller.transform.localScale = fallKiller.transform.localScale with { y = 500, x = 100 };
                fallKiller.AddComponent<NonBouncer>();
                fallKiller.SetActive(true);
            }

            foreach (var gameObject in arenaRoots)
            {
                if (gameObject == null) continue;
                if (gameObject.name.Contains("Audio")) continue;
                if (arenaWhitelist.Contains(gameObject.name))
                {
                    switch (gameObject.name)
                    {
                        case "CameraLockArea (1)":
                            savedLockAreaPosition = gameObject.transform.position;
                            savedLockAreaScale = gameObject.transform.localScale;
                            var savedCla = gameObject.GetComponent<CameraLockArea>();
                            if (savedCla != null)
                            {
                                savedCamXMin = savedCla.cameraXMin;
                                savedCamXMax = savedCla.cameraXMax;
                                savedCamYMin = savedCla.cameraYMin;
                                savedCamYMax = savedCla.cameraYMax;
                                savedLockAreaEnabled = savedCla.enabled;
                            }
                            lockAreaStateSaved = true;

                            gameObject.transform.position = gameObject.transform.position with { x = 150.7405f };
                            gameObject.transform.localScale = gameObject.transform.localScale with
                            {
                                x = gameObject.transform.localScale.x * 5,
                                y = gameObject.transform.localScale.y * 5
                            };
                            cameraLockArea = gameObject;
                            InfiniteTerrainMover.cameraLockArea = gameObject.GetComponent<CameraLockArea>();
                            break;
                        case "Spike Collider":
                            gameObject.transform.position = gameObject.transform.position with { y = -1000 };
                            break;
                        case "wind_tiled_set":
                            foreach (var planeName in new[] { "plane", "plane (1)", "plane (2)", "plane (3)" })
                            {
                                var p = gameObject.transform.Find(planeName);
                                if (p != null)
                                {
                                    p.localScale *= 200;
                                    p.localScale = p.localScale with { y = p.localScale.y * 500 };
                                }
                            }
                            break;
                        case "strut_bg_song_bridge_example":
                            gameObject.SetActive(true);
                            foreach (var objName in (string[])[
                                         "bridge_under_strut_plat_45_angle (8)",
                                         "dock_arch_small_strut_0001_1 (328)",
                                         "dock_arch_small_strut_0001_1 (373)",
                                         "dock_arch_small_strut_0001_1 (354)",
                                         "dock_arch_small_strut_0001_1 (557)",
                                         "dock_arch_small_strut_0001_1 (554)",
                                         "dock_arch_small_strut_0001_1 (549)",
                                         "dock_arch_small_strut_0001_1 (547)",
                                         "dock_arch_small_strut_0001_1 (546)",
                                         "dock_arch_small_strut_0001_1 (537)",
                                         "dock_arch_small_strut_0001_1 (532)",
                                         "dock_arch_small_strut_0001_1 (527)",
                                         "dock_arch_small_strut_0001_1 (525)",
                                         "dock_arch_small_strut_0001_1 (522)",
                                         "dock_arch_small_strut_0001_1 (520)",
                                         "dock_arch_small_strut_0001_1 (515)",
                                         "dock_arch_small_strut_0001_1 (512)",
                                         "dock_arch_small_strut_0001_1 (511)",
                                         "dock_arch_small_strut_0001_1 (509)",
                                         "dock_arch_small_strut_0001_1 (508)",
                                         "dock_arch_small_strut_0001_1 (507)",
                                         "dock_arch_small_strut_0001_1 (499)",
                                         "dock_arch_small_strut_0001_1 (495)",
                                         "dock_arch_small_strut_0001_1 (491)",
                                         "dock_arch_small_strut_0001_1 (466)",
                                         "dock_arch_small_strut_0001_1 (489)",
                                         "dock_arch_small_strut_0001_1 (488)",
                                         "dock_arch_small_strut_0001_1 (484)",
                                         "dock_arch_small_strut_0001_1 (480)",
                                         "dock_arch_small_strut_0001_1 (479)",
                                         "dock_arch_small_strut_0001_1 (530)",
                                         "dock_arch_small_strut_0001_1 (510)",
                                         "dock_arch_small_strut_0001_1 (470)",
                                         "dock_arch_small_strut_0001_1 (468)",
                                         "dock_arch_small_strut_0001_1 (427)",
                                         "dock_arch_small_strut_0001_1 (408)",
                                         "dock_arch_small_strut_0001_1 (406)",
                                         "dock_arch_small_strut_0001_1 (28)",
                                         "sc_metal_strut_back (40)",
                                         "sc_metal_strut_back (33)",
                                         "sc_metal_strut_back (32)",
                                     ])
                            {
                                gameObject.transform.Find(objName)?.gameObject.SetActive(false);
                            }

                            mainTerrainArt = gameObject;
                            if (!arenaStateSaved)
                            {
                                savedMainTerrainPos = gameObject.transform.position;
                                if (PaleAutomatonPlugin.terrainCollider != null)
                                {
                                    savedTerrainColliderPos = PaleAutomatonPlugin.terrainCollider.transform.position;
                                    savedTerrainColliderScale = PaleAutomatonPlugin.terrainCollider.transform.localScale;
                                }
                                arenaStateSaved = true;
                            }
                            if (PaleAutomatonPlugin.terrainCollider != null)
                            {
                                PaleAutomatonPlugin.terrainCollider.name = "Terrain Collider";
                                PaleAutomatonPlugin.terrainCollider.transform.SetParent(mainTerrainArt.transform);
                            }
                            if (CustomBehaviour.groundSpikesCollider != null)
                            {
                                CustomBehaviour.groundSpikesCollider.transform.SetParent(mainTerrainArt.transform);
                            }

                            var infiniteTerrainMoverLeft = new GameObject("Infinite Terrain Mover Left");
                            var colliderLeft = infiniteTerrainMoverLeft.AddComponent<BoxCollider2D>();
                            colliderLeft.isTrigger = true;
                            infiniteTerrainMoverLeft.transform.localScale = new Vector3(1, 100000, 1);
                            infiniteTerrainMoverLeft.transform.position = infiniteTerrainMoverLeft.transform.position with { x = 75, y = 49000 };
                            infiniteTerrainMoverLeft.transform.SetParent(gameObject.transform);

                            var infiniteTerrainMoverRight = new GameObject("Infinite Terrain Mover Right");
                            var colliderRight = infiniteTerrainMoverRight.AddComponent<BoxCollider2D>();
                            colliderRight.isTrigger = true;
                            infiniteTerrainMoverRight.transform.localScale = new Vector3(1, 100000, 1);
                            infiniteTerrainMoverRight.transform.position = infiniteTerrainMoverRight.transform.position with { x = 185, y = 49000 };
                            infiniteTerrainMoverRight.transform.SetParent(gameObject.transform);

                            var itmLeft = infiniteTerrainMoverLeft.AddComponent<InfiniteTerrainMover>();
                            var itmRight = infiniteTerrainMoverRight.AddComponent<InfiniteTerrainMover>();
                            itmLeft.other = infiniteTerrainMoverRight;
                            itmRight.other = infiniteTerrainMoverLeft;

                            PaleAutomatonPlugin.EnsureGroundSpikesBuilt();
                            if (PaleAutomatonPlugin.groundSpikesParent != null)
                            {
                                PaleAutomatonPlugin.groundSpikesParent.transform.SetParent(mainTerrainArt.transform, true);
                            }

                            clonedTerrainArt = Object.Instantiate(mainTerrainArt);
                            clonedGroundSpikes = clonedTerrainArt.transform.Find("GroundSpikesParent")?.gameObject!;
                            if (clonedGroundSpikes != null) clonedGroundSpikes.SetActive(false);
                            clonedGroundSpikesCollider = (clonedTerrainArt.transform.Find("GroundSpikeColliderComponent")
                                                          ?? clonedTerrainArt.transform.Find("GroundSpikesCollider"))?.gameObject!;
                            if (clonedGroundSpikesCollider != null) clonedGroundSpikesCollider.SetActive(false);
                            clonedTerrainArt.transform.position = new Vector3(-98.7366f, -34.5f, -5.1624f);
                            clonedTerrainArt.transform.Find("Infinite Terrain Mover Right")?.gameObject.SetActive(false);
                            clonedTerrainArt.transform.Find("Infinite Terrain Mover Left")?.gameObject.SetActive(true);
                            mainTerrainArt.transform.Find("Infinite Terrain Mover Right")?.gameObject.SetActive(true);
                            mainTerrainArt.transform.Find("Infinite Terrain Mover Left")?.gameObject.SetActive(true);
                            mainTerrainArt.name = "Main Terrain Art";
                            clonedTerrainArt.name = "Cloned Terrain Art";
                            break;
                        case "BlurPlane":
                            gameObject.transform.SetParent(HeroController.instance.transform);
                            gameObject.transform.position = gameObject.transform.position with { y = gameObject.transform.position.y - 10 };
                            break;
                        case "Black Thread States":
                            if (gameObject.transform.childCount > 0)
                            {
                                var normalWorld = gameObject.transform.GetChild(0);
                                foreach (var objName in (string[])[
                                             "hanging_garden__0013_fence_mid (9)",
                                             "song_city_pipes_0016_1 (16)",
                                             "song_fence_standard (8)",
                                             "song_city_pipes_0016_1 (12)",
                                             "song_city_pipes_0016_1 (11)",
                                             "song_city_pipes_0016_1 (15)",
                                             "hanging_garden__0013_fence_mid (10)",
                                             "song_city_pipes_0016_1 (9)",
                                             "hanging_garden__0017_arch_brace (6)",
                                             "hanging_garden__0013_fence_mid (16)",
                                             "hanging_garden__0013_fence_mid (17)",
                                             "break_lamp_slab_bridge",
                                             "arborium_tunnel_simple",
                                         ])
                                {
                                    normalWorld.Find(objName)?.gameObject.SetActive(false);
                                }
                            }
                            if (gameObject.transform.childCount > 1)
                            {
                                var blackThreadWorld = gameObject.transform.GetChild(1);
                                blackThreadWorld.gameObject.SetActive(true);
                                blackThreadWorld.transform.position = new Vector3(19.9373f, 21.1073f, 0);
                                blackThreadWorld.localScale = blackThreadWorld.localScale with { x = -1 };
                                if (blackThreadWorld.childCount > 0)
                                {
                                    var child0 = blackThreadWorld.GetChild(0);
                                    foreach (var objIndex in (int[])[16, 18, 19, 24])
                                    {
                                        if (objIndex < child0.childCount)
                                            child0.GetChild(objIndex).gameObject.SetActive(false);
                                    }
                                }
                                foreach (var objIndex in (int[])[
                                             2, 3, 4, 5, 7, 8, 9, 10, 13, 22, 23, 24, 25, 26,
                                             28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40,
                                         ])
                                {
                                    if (objIndex < blackThreadWorld.childCount)
                                        blackThreadWorld.GetChild(objIndex).gameObject.SetActive(false);
                                }
                            }
                            break;
                        case "GameObject (11)":
                            for (var i = 0; i < gameObject.transform.childCount; i++)
                            {
                                var ch = gameObject.transform.GetChild(i).gameObject;
                                if (ch.name.StartsWith("deepnest_stalactites_bg_simple_wall") ||
                                    ch.name == "sc_outer_bg_towers_0010_1_bg_outer_wall (2)")
                                {
                                    ch.SetActive(false);
                                }
                            }
                            break;
                    }
                    continue;
                }
                if (gameObject.transform.position.z < 25 || arenaBlacklist.Contains(gameObject.name))
                    gameObject.SetActive(false);
            }

            if (PaleAutomatonPlugin.terrainCollider != null)
                PaleAutomatonPlugin.terrainCollider.SetActive(true);
            if (fallKiller != null)
                fallKiller.SetActive(true);

            if (InfiniteTerrainMover.cameraLockArea != null && HeroController.instance != null)
            {
                var hx = HeroController.instance.transform.position.x;
                InfiniteTerrainMover.cameraLockArea.cameraXMin = hx - 500f;
                InfiniteTerrainMover.cameraLockArea.cameraXMax = hx + 500f;
                InfiniteTerrainMover.cameraLockArea.enabled = false;
                InfiniteTerrainMover.cameraLockArea.enabled = true;
                InfiniteTerrainMover.cameraLockArea.InvokeOnInsideStateChanged(true);
            }

            PaleAutomatonPlugin.Log?.LogInfo("[PaleAutomaton] Helpers.SetupArena() completed successfully!");
        }
        catch (Exception ex)
        {
            PaleAutomatonPlugin.Log?.LogError($"[PaleAutomaton] Helpers.SetupArena() FAILED: {ex}");
        }
    }

    public static void RestoreArenaPositions()
    {
        try
        {
            foreach (var itm in Object.FindObjectsOfType<InfiniteTerrainMover>(true))
            {
                if (itm != null) Object.Destroy(itm.gameObject);
            }

            if (arenaStateSaved && mainTerrainArt != null)
            {
                mainTerrainArt.transform.position = savedMainTerrainPos;
                mainTerrainArt.SetActive(true);
            }

            if (arenaStateSaved && PaleAutomatonPlugin.terrainCollider != null)
            {
                PaleAutomatonPlugin.terrainCollider.transform.position = savedTerrainColliderPos;
                PaleAutomatonPlugin.terrainCollider.transform.localScale = savedTerrainColliderScale;
                PaleAutomatonPlugin.terrainCollider.SetActive(true);
            }
        }
        catch { }
    }
}

public class GlareKiller : MonoBehaviour
{
    private readonly string[] _namesToKill = { "screen fader", "screenfader", "white flash", "whiteflash" };

    private void LateUpdate()
    {
        if (!PaleAutomatonPlugin.bossScene) return;

        try
        {
            if (GameCameras.instance == null) return;
            var fadeFsm = GameCameras.instance.cameraFadeFSM;
            if (fadeFsm == null || fadeFsm.Fsm == null) return;

            var state = fadeFsm.Fsm.ActiveState?.Name ?? "";
            if (state.IndexOf("Out", System.StringComparison.OrdinalIgnoreCase) >= 0) return;

            foreach (var sr in fadeFsm.gameObject.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr == null) continue;
                var lname = sr.gameObject.name.ToLowerInvariant();
                var match = false;
                for (var i = 0; i < _namesToKill.Length; i++)
                {
                    if (lname.Contains(_namesToKill[i])) { match = true; break; }
                }
                if (!match) continue;

                var c = sr.color;
                if (c.a > 0.01f)
                {
                    c.a = 0f;
                    sr.color = c;
                }
            }
        }
        catch { }
    }
}
