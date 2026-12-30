using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using GlobalEnums;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using Silksong.AssetHelper.ManagedAssets;
using Silksong.FsmUtil;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
using Bounds = UnityEngine.Bounds;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace PaleAutomaton;

#if LOCAL_ANDROID_BUILD
[BepInPlugin(Id, Name, Version)]
#else
[BepInAutoPlugin(id: "io.github.astrum-nova.paleautomaton")]
[BepInDependency("org.silksong-modding.fsmutil")]
[BepInDependency("org.silksong-modding.assethelper")]
#endif
public partial class PaleAutomatonPlugin : BaseUnityPlugin
{
#if LOCAL_ANDROID_BUILD
    public const string Id = "io.github.astrum-nova.paleautomaton";
    public const string Name = "PaleAutomaton";
    public const string Version = "1.2.0";
#endif

    //* Boss References
    public static PaleAutomatonPlugin Instance { get; private set; } = null!;
    internal static ManualLogSource? Log { get; private set; }
    private static ManagedAsset<GameObject> SK_ASSET = null!;
    private static ManagedAsset<GameObject> BIG_TITLE = null!;
    private static ManagedAsset<GameObject> GROUND_SPIKES = null!;
    public static ManagedAsset<GameObject> BELL_BIND_EFFECT = null!;
    private static GameObject songKnightBossScene = null!;
    public static GameObject songKnight = null!;
    public static GameObject? bigTitleInstance;
    private static GameObject groundSpikesSetup = null!;
    public static GameObject groundSpikesParent = null!;
    public static GameObject terrainCollider = null!;
    public static PlayMakerFSM controlFsm = null!;
    public static HealthManager healthManager = null!;
    public static DamageHero damageHero = null!;
    public static Rigidbody2D? rb => songKnight != null ? songKnight.GetComponent<Rigidbody2D>() : null;
    private static Scene _currentArenaScene;
    private static bool _wakeSequenceTriggered;

    //* Persistent Runner (survives BepInEx Manager GameObject destruction on Android)
    private sealed class PersistentRunner : MonoBehaviour
    {
        private void LateUpdate()
        {
            if (!bossScene || PHASE_3 || dead || CustomBehaviour.teleporting || songKnight == null || controlFsm == null)
                return;

            try
            {
                var body = rb;
                if (body == null) return;
                string st = controlFsm.ActiveStateName ?? "";

                // Only stop residual horizontal sliding on forced combo transitions that skip native deceleration
                // (e.g. Rising Slash -> CS Antic / Windslash A, or Dive -> Windslash G)
                if (st == "First Idle" || st == "Idle" || st == "Windslash G" || st == "Windslash A" ||
                    st == "WindSlash Antic" || st == "WindSlash" || st == "CS Antic")
                {
                    if (Mathf.Abs(body.velocity.x) > 0.5f)
                    {
                        body.velocity = new Vector2(0f, body.velocity.y);
                    }
                }

                // Restore gravity if a grounded state was entered after an interrupted Dive
                if (body.gravityScale <= 0.01f &&
                    (st == "First Idle" || st == "Idle" || st == "Windslash G" || st == "Dive Land"))
                {
                    body.gravityScale = 1f;
                }
            }
            catch { }
        }
    }

    private static GameObject? _runnerGo;
    private static PersistentRunner? _runner;

    private static PersistentRunner EnsureRunner()
    {
        if (_runnerGo != null && _runner != null) return _runner;
        _runnerGo = new GameObject("PaleAutomaton_PersistentRunner");
        Object.DontDestroyOnLoad(_runnerGo);
        _runnerGo.hideFlags |= HideFlags.HideAndDontSave;
        _runner = _runnerGo.AddComponent<PersistentRunner>();
        return _runner;
    }

    public new Coroutine StartCoroutine(IEnumerator routine)
    {
        return ((MonoBehaviour)EnsureRunner()).StartCoroutine(routine);
    }

    public new void StopAllCoroutines()
    {
        if (_runner != null)
        {
            ((MonoBehaviour)_runner).StopAllCoroutines();
        }
    }
    
    //* Flags
    private static int INITIAL_HP = 1800;
    public static int PHASE_2_THRESHOLD = 1600;
    public static int PHASE_3_THRESHOLD = 800;
    public static int PHASE_4_THRESHOLD = 400;
    public static bool PHASE_2;
    public static bool PHASE_3;
    public static bool PHASE_4;
    public static bool bossScene;
    public static bool windslashGround;
    public static bool customComboSequence;
    private static bool dashToWindslashFollowup;
    public static bool rapidSlashFollowupAllowed;
    private static bool _deathRestartTriggered;
    internal static float _lastDeathTime = 0f;
    private static int _startingHP;
    private static int _lastPhaseCheckLogMs;
    internal static bool dead;
    private static bool _damageFreezeHooked;

    public static GameObject[] GetArenaRootGameObjects()
    {
        try
        {
            if (_currentArenaScene.IsValid())
                return _currentArenaScene.GetRootGameObjects();
        }
        catch { /* ignored */ }
        return SceneManager.GetActiveScene().GetRootGameObjects();
    }

    private static IEnumerator LoadAndInstantiateSceneAsset(
        ManagedAsset<GameObject>? asset,
        string sceneName,
        string objPath,
        Action<GameObject?> onInstantiated)
    {
        SceneAssetRuntimeRepacker.EnsureRegistered();
        GameObject? resultInstance = null;

        GameObject? template = null;
        yield return SceneAssetRuntimeRepacker.ExtractSceneAssetCoroutine(sceneName, objPath, t => template = t);
        if (template != null)
        {
            try
            {
                resultInstance = Instantiate(template);
                resultInstance.name = template.name + "(Clone)";
                resultInstance.transform.SetParent(null, true);
                SceneAssetRuntimeRepacker.StripDeactivateComponents(resultInstance);
                SceneAssetRuntimeRepacker.PinAllAssetsOnHierarchy(resultInstance);
                if (_currentArenaScene.IsValid())
                {
                    try
                    {
                        if (resultInstance.scene != _currentArenaScene)
                            SceneManager.MoveGameObjectToScene(resultInstance, _currentArenaScene);
                    }
                    catch (Exception ex)
                    {
                        Log?.LogWarning($"[PaleAutomaton] MoveGameObjectToScene failed for '{sceneName}/{objPath}': {ex.Message}");
                    }
                }
                Log?.LogInfo($"[PaleAutomaton] Instantiated '{sceneName}/{objPath}' -> '{resultInstance.name}' (scene={resultInstance.scene.name}, activeInHierarchy={resultInstance.activeInHierarchy})");
            }
            catch (Exception ex)
            {
                Log?.LogError($"[PaleAutomaton] Failed instantiating template '{sceneName}/{objPath}': {ex}");
            }
        }
        else
        {
            Log?.LogWarning($"[PaleAutomaton] Extraction of '{sceneName}/{objPath}' returned null; trying AssetHelper fallback.");
        }

        if (resultInstance == null && asset != null)
        {
            var loadStarted = false;
            try { asset.Load(); loadStarted = true; }
            catch (Exception ex) { Log?.LogWarning($"[PaleAutomaton] ManagedAsset.Load({sceneName}/{objPath}) threw: {ex.Message}"); }

            if (loadStarted)
            {
                var attempts = 0;
                const int MaxAttempts = 100;
                while (!Helpers.IsManagedAssetDone(asset) && attempts++ < MaxAttempts)
                    yield return new WaitForSecondsRealtime(0.05f);

                if (Helpers.IsManagedAssetDone(asset) && Helpers.GetManagedAssetResult(asset) != null)
                {
                    try
                    {
                        resultInstance = asset.InstantiateAsset();
                        if (resultInstance != null)
                        {
                            SceneAssetRuntimeRepacker.StripDeactivateComponents(resultInstance);
                            SceneAssetRuntimeRepacker.PinAllAssetsOnHierarchy(resultInstance);
                        }
                    }
                    catch (Exception ex) { Log?.LogWarning($"[PaleAutomaton] InstantiateAsset({sceneName}/{objPath}) threw: {ex.Message}"); }
                }
            }
        }

        onInstantiated(resultInstance);
    }

    private static IEnumerator StartupWarmupRoutine()
    {
        yield return SceneAssetRuntimeRepacker.InitializeWhenAddressablesReady();

        // Wait until the game reaches Menu_Title (past Pre_Menu_Intro / Pre_Menu_Loader) before pre-warming
        while (true)
        {
            var active = SceneManager.GetActiveScene();
            string scName = active.name ?? string.Empty;
            if (active.IsValid() && active.isLoaded && !string.IsNullOrEmpty(scName) &&
                !scName.Equals("Pre_Menu_Intro", StringComparison.OrdinalIgnoreCase) &&
                !scName.Equals("Pre_Menu_Loader", StringComparison.OrdinalIgnoreCase) &&
                !scName.Equals("Initial_Scene", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }
            yield return new WaitForSecondsRealtime(0.25f);
        }

        yield return new WaitForSecondsRealtime(0.6f);
        try
        {
            Language_Get_Patch.Apply();
        }
        catch (Exception ex)
        {
            Log?.LogError($"[PaleAutomaton] Start Language_Get_Patch failed: {ex}");
        }

        // Pre-warm and pin hang_17b and song_24 (sc_wall_spiked) on Menu_Title so entering Arborium_11 is instant
        // and the Phase 3 spike sprites are permanently pinned in memory!
        yield return SceneAssetRuntimeRepacker.HoldAddressablesDependencies("Scenes/Song_24");
        yield return SceneAssetRuntimeRepacker.HoldAddressablesDependencies("Scenes/Hang_17b");
        yield return SceneAssetRuntimeRepacker.HoldAddressablesDependencies("Assets/Prefabs/Hornet Enemies/Song Knight Projectile.prefab");
        yield return SceneAssetRuntimeRepacker.ExtractSceneAssetCoroutine("song_24", "sc_wall_spiked", _ => { });
        yield return SceneAssetRuntimeRepacker.ExtractSceneAssetCoroutine("hang_17b", "Boss Scene - To Additive Load", _ => { });
    }
    
    private void Awake()
    {
        try
        {
            Log = Logger;
            Logger.LogInfo($"Plugin {Name} ({Id}) v{Version} has loaded!");
            Instance = this;
            EnsureRunner();
            Settings.InitializeSettings(Config);
            if (Settings.DEBUG_MODE)
            {
                INITIAL_HP = Settings.INITIAL_HP;
                PHASE_2_THRESHOLD = Settings.PHASE_2_THRESHOLD;
                PHASE_3_THRESHOLD = Settings.PHASE_3_THRESHOLD;
                PHASE_4_THRESHOLD = Settings.PHASE_4_THRESHOLD;
            }
            Patches.ApplyPatches();
            SK_ASSET = ManagedAsset<GameObject>.FromSceneAsset("hang_17b", "Boss Scene - To Additive Load");
            BIG_TITLE = ManagedAsset<GameObject>.FromSceneAsset("cradle_03", "Boss Scene/Boss Title");
            GROUND_SPIKES = ManagedAsset<GameObject>.FromSceneAsset("song_24", "sc_wall_spiked");
            BELL_BIND_EFFECT = ManagedAsset<GameObject>.FromNonSceneAsset("Assets/Prefabs/Heroes/bind_bell_appear.prefab", "localpoolprefabs_assets_shared");
            CustomBehaviour.SK_PROJECTILE_ASSET = ManagedAsset<GameObject>.FromNonSceneAsset("Assets/Prefabs/Hornet Enemies/Song Knight Projectile.prefab", "localpoolprefabs_assets_areahangareasong");
            SceneManager.sceneLoaded += OnSceneLoaded;
            StartCoroutine(StartupWarmupRoutine());
        }
        catch (Exception ex)
        {
            Logger.LogError($"[PaleAutomaton] Awake failed: {ex}");
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        try
        {
            if (HeroController.instance != null && HeroController.instance.cState.dead
                && !scene.name.Equals("Arborium_04", StringComparison.OrdinalIgnoreCase))
            {
                Logger.LogInfo($"[fix-death] Skipping OnSceneLoaded for '{scene.name}' (hero dead, waiting for bench)");
                return;
            }
            if (bossScene || mode == LoadSceneMode.Single)
            {
                Logger.LogInfo($"[PaleAutomaton] sceneLoaded: '{scene.name}' mode={mode} bossScene={bossScene}");
            }

            // 1. Ignore the temporary additive scene loads from our own extractor or AssetHelper
            if (SceneAssetRuntimeRepacker.IsExtractingAnyScene ||
                SceneAssetRuntimeRepacker.IsExtractingScene(scene.name))
            {
                return;
            }

            // 2. Ignore any scene we have ever extracted from — but only when loaded Additively.
            if (SceneAssetRuntimeRepacker.ExtractedSceneNames.Contains(scene.name) && mode == LoadSceneMode.Additive)
            {
                return;
            }

            // 3. Backup redirect if the player ever loads directly into Hang_17b
            if (!bossScene && scene.name.Equals("Hang_17b", StringComparison.OrdinalIgnoreCase) && GameManager.instance != null)
            {
                Logger.LogInfo("[PaleAutomaton] Detected direct load of Hang_17b — redirecting to Arborium_11!");
                StartCoroutine(RedirectHang17bToArboriumCoroutine());
                return;
            }

            var isArborium11 = scene.name.Equals("Arborium_11", StringComparison.OrdinalIgnoreCase);

            bool heroDead = false;
            try { heroDead = HeroController.instance != null && HeroController.instance.cState.dead; }
            catch { }

            if (bossScene && !isArborium11 && mode == LoadSceneMode.Additive && !heroDead)
            {
                Logger.LogInfo($"[PaleAutomaton] Ignoring additive scene load '{scene.name}' during boss fight.");
                return;
            }

            if (heroDead && bossScene)
            {
                Logger.LogInfo($"[fix-death] Player is dead — treating scene '{scene.name}' (mode={mode}) as arena exit.");
            }

            if (!isArborium11 && (GameManager.instance == null || !GameManager.instance.IsGameplayScene()))
            {
                return;
            }

            // 5. Leaving the arena: tear down boss state and restore camera
            if (bossScene && !isArborium11)
            {
                try { if (songKnight != null) songKnight.SetActive(false); } catch { }
                try { if (Helpers.constrainPosition != null) Helpers.constrainPosition.enabled = false; } catch { }
                try { Pools.DisableAll(); } catch { }
                try { DestroyCustomArenaObjects(); } catch { }

                try
                {
                    foreach (var itm in UnityEngine.Object.FindObjectsOfType<InfiniteTerrainMover>(true))
                    {
                        if (itm != null) itm.enabled = false;
                    }
                }
                catch { }

                Logger.LogInfo($"[PaleAutomaton] Left arena for scene '{scene.name}' (mode={mode}) — cleaning up boss state.");
                bossScene = false;
                _wakeSequenceTriggered = false;
                songKnight = null!;
                bigTitleInstance = null;
                controlFsm = null!;
                healthManager = null!;
                windslashGround = false;
                customComboSequence = false;
                dashToWindslashFollowup = false;
                rapidSlashFollowupAllowed = false;
                CustomBehaviour.bellBindEffect = null!;
                CustomBehaviour.thirdRisingSlash = false;
                CustomBehaviour.inPhase4Transition = false;
                CustomBehaviour.teleporting = false;
                CustomBehaviour.csSpam = false;
                Helpers.SetCameraZoom(1f);
                Helpers.ToggleDownSlashHitbox(false);
                Helpers.RestoreCameraState();
                
                Instance.StartCoroutine(ArenaReentryWatcher());
                Helpers.cameraLockArea = null!;
                InfiniteTerrainMover.cameraLockArea = null!;
                _currentArenaScene = default;
                return;
            }

            // 5. Normal (re-)entry into Arborium_11: reset state and init
            bossScene = false;
            _wakeSequenceTriggered = false;
            songKnight = null!;
            bigTitleInstance = null;
            controlFsm = null!;
            healthManager = null!;
            windslashGround = false;
            customComboSequence = false;
            dashToWindslashFollowup = false;
            rapidSlashFollowupAllowed = false;
            CustomBehaviour.bellBindEffect = null!;
            CustomBehaviour.thirdRisingSlash = false;
            CustomBehaviour.inPhase4Transition = false;
            Helpers.SetCameraZoom(1f);
            Helpers.ToggleDownSlashHitbox(false);

            if (!isArborium11) return;

            try
            {
                if (HeroController.instance != null && HeroController.instance.cState.dead)
                {
                    Logger.LogInfo("[fix-death] Arborium_11 entered but hero is still dead — skipping boss init");
                    return;
                }
            }
            catch { }

            _currentArenaScene = scene;
            _deathRestartTriggered = false;
            Helpers.arenaStateSaved = false;
            if (_lastDeathTime > 0f && Time.realtimeSinceStartup - _lastDeathTime < 5f)
            {
                Logger.LogInfo($"[fix-death] Arborium_11 suppressed ({Time.realtimeSinceStartup - _lastDeathTime:F1}s after death)");
                _currentArenaScene = scene;
                return;
            }
            Logger.LogInfo("[PaleAutomaton] Entered Arborium_11 — initializing Pale Automaton boss arena!");
            Language_Get_Patch.InjectIntoLanguageSheets(null);

            PHASE_2 = false;
            PHASE_3 = false;
            PHASE_4 = false;
            windslashGround = false;
            CustomBehaviour.csSpam = false;

            if (PlayerData.instance != null)
            {
                PlayerData.instance.encounteredSongChevalierBoss = true;
            }

            var blackThreadStatesObj = GameObject.Find("Black Thread States");
            if (blackThreadStatesObj != null && blackThreadStatesObj.transform.childCount >= 2)
            {
                blackThreadStatesObj.transform.GetChild(0).gameObject.SetActive(true);
                blackThreadStatesObj.transform.GetChild(1).gameObject.SetActive(false);
            }

            var quest = GameObject.Find("Merchant Quest Parent");
            if (quest != null)
            {
                quest.SetActive(false);
            }

            bossScene = true;
            foreach (var rootGameObject in scene.GetRootGameObjects())
            {
                if (rootGameObject == null) continue;
                if (rootGameObject.name.StartsWith("Alert Range")) Destroy(rootGameObject);
                if (rootGameObject.name.StartsWith("Hero Corpse Marker"))
                {
                    if (rootGameObject.name.EndsWith("(10)")) rootGameObject.transform.position = rootGameObject.transform.position with { x = 129 };
                    else Destroy(rootGameObject);
                }
                if (rootGameObject.name == "terrain collider") terrainCollider = rootGameObject;
                if (rootGameObject.name == "CameraLockArea (1)")
                {
                    Helpers.cameraLockArea = rootGameObject;
                    InfiniteTerrainMover.cameraLockArea = rootGameObject.GetComponent<CameraLockArea>();
                }
            }
            var batSwarms = GameObject.Find("citadel_bat_swarms");
            if (batSwarms != null) Destroy(batSwarms);
            var batSwarmLeft = GameObject.Find("bat swarm_bg_left");
            if (batSwarmLeft != null) Destroy(batSwarmLeft);

            groundSpikesParent = new GameObject("GroundSpikesParent");
            if (_currentArenaScene.IsValid())
            {
                SceneManager.MoveGameObjectToScene(groundSpikesParent, _currentArenaScene);
            }
            groundSpikesParent.SetActive(false);

            StartCoroutine(PlaceHornet());
            StartCoroutine(SpawnSongKnight());
            Pools.Clear();
        }
        catch (Exception ex)
        {
            Logger.LogError($"[PaleAutomaton] sceneLoaded handler failed: {ex}");
        }
    }

    private static IEnumerator RedirectHang17bToArboriumCoroutine()
    {
        yield return null;
        if (GameManager.instance != null)
        {
            GameManager.instance.BeginSceneTransition(new GameManager.SceneLoadInfo
            {
                SceneName = "Arborium_11",
                EntryGateName = "left1",
                PreventCameraFadeOut = true
            });
        }
    }

    public static void EnsureGroundSpikesBuilt()
    {
        try
        {
            if (groundSpikesParent == null)
            {
                groundSpikesParent = new GameObject("GroundSpikesParent");
                if (_currentArenaScene.IsValid() && _currentArenaScene.isLoaded)
                {
                    SceneManager.MoveGameObjectToScene(groundSpikesParent, _currentArenaScene);
                }
            }
            if (groundSpikesSetup == null)
            {
                // Try synchronous cache lookup from SceneAssetRuntimeRepacker if already extracted
                var cached = SceneAssetRuntimeRepacker.TryGetCachedTemplate("song_24", "sc_wall_spiked");
                if (cached != null)
                {
                    groundSpikesSetup = Instantiate(cached);
                    groundSpikesSetup.name = "sc_wall_spiked(Clone)";
                    groundSpikesSetup.transform.SetParent(null, true);
                    SceneAssetRuntimeRepacker.StripDeactivateComponents(groundSpikesSetup);
                    SceneAssetRuntimeRepacker.PinAllAssetsOnHierarchy(groundSpikesSetup);
                }
            }
            if (groundSpikesSetup == null)
            {
                Log?.LogWarning("[PaleAutomaton] EnsureGroundSpikesBuilt: groundSpikesSetup is still null!");
                return;
            }

            if (groundSpikesParent.transform.childCount < 18)
            {
                for (var c = groundSpikesParent.transform.childCount - 1; c >= 0; c--)
                {
                    DestroyImmediate(groundSpikesParent.transform.GetChild(c).gameObject);
                }

                // Compute current offset of mainTerrainArt from its initial Arborium_11 position (75.2634, -34.5, -5.1624)
                // so even if InfiniteTerrainMover already shifted mainTerrainArt, the spikes build in the exact right spot!
                Vector3 terrainOffset = Vector3.zero;
                if (Helpers.mainTerrainArt != null)
                {
                    Vector3 basePos = Helpers.arenaStateSaved
                        ? Helpers.savedMainTerrainPos
                        : new Vector3(75.2634f, -34.5f, -5.1624f);
                    terrainOffset = Helpers.mainTerrainArt.transform.position - basePos;
                }

                Transform? prevParent = groundSpikesParent.transform.parent;
                groundSpikesParent.transform.SetParent(null, true);
                groundSpikesParent.transform.position = terrainOffset;
                groundSpikesParent.transform.rotation = Quaternion.identity;
                groundSpikesParent.transform.localScale = Vector3.one;

                SceneAssetRuntimeRepacker.StripDeactivateComponents(groundSpikesSetup);
                SceneAssetRuntimeRepacker.PinAllAssetsOnHierarchy(groundSpikesSetup);
                groundSpikesSetup.SetActive(true);
                groundSpikesSetup.transform.position = new Vector3(1000f, 1000f, 0f);
                for (var i = 0; i < groundSpikesSetup.transform.childCount; i++)
                {
                    groundSpikesSetup.transform.GetChild(i).gameObject.SetActive(i <= 7);
                }

                for (var i = 0; i < 18; i++)
                {
                    var shifted = Instantiate(groundSpikesSetup, groundSpikesParent.transform, true);
                    shifted.name = $"GroundSpikeSet_{i}";
                    shifted.SetActive(true);
                    if (shifted.transform.childCount > 1)
                    {
                        shifted.transform.GetChild(0).transform.position = shifted.transform.GetChild(0).transform.position with { x = shifted.transform.GetChild(0).transform.position.x - 1.1f };
                        shifted.transform.GetChild(1).transform.position = shifted.transform.GetChild(1).transform.position with { x = shifted.transform.GetChild(1).transform.position.x - 1.1f };
                    }
                    shifted.transform.position = new Vector3(i * 10.15f + 43f + terrainOffset.x, 7f + terrainOffset.y, 0f);

                    for (var c = 0; c < shifted.transform.childCount && c <= 7; c++)
                    {
                        var ch = shifted.transform.GetChild(c);
                        ch.gameObject.SetActive(true);
                        ch.position = ch.position with { z = -1.4537f };
                    }

                    foreach (var sr in shifted.GetComponentsInChildren<SpriteRenderer>(true))
                    {
                        if (sr == null) continue;
                        sr.enabled = true;
                        if (sr.sortingOrder < 50) sr.sortingOrder = 50;
                    }
                }

                var firstSet = groundSpikesParent.transform.GetChild(0);
                if (firstSet.childCount > 7)
                {
                    firstSet.GetChild(0).gameObject.SetActive(false);
                    firstSet.GetChild(2).gameObject.SetActive(false);
                    firstSet.GetChild(3).gameObject.SetActive(false);
                    firstSet.GetChild(1).position = new Vector3(45.5544f + terrainOffset.x, 10.9078f + terrainOffset.y, -1.4537f);
                    firstSet.GetChild(6).position = new Vector3(49.7621f + terrainOffset.x, 10.9079f + terrainOffset.y, -1.4537f);
                    firstSet.GetChild(7).position = new Vector3(48.4338f + terrainOffset.x, 10.9079f + terrainOffset.y, -1.4537f);
                }

                if (Helpers.mainTerrainArt != null)
                {
                    groundSpikesParent.transform.SetParent(Helpers.mainTerrainArt.transform, true);
                }
                else if (prevParent != null)
                {
                    groundSpikesParent.transform.SetParent(prevParent, true);
                }

                groundSpikesSetup.SetActive(false);
                Log?.LogInfo($"[PaleAutomaton] EnsureGroundSpikesBuilt: built {groundSpikesParent.transform.childCount} ground spike sets (terrainOffset={terrainOffset}).");
            }

            if (Helpers.mainTerrainArt != null && groundSpikesParent.transform.parent != Helpers.mainTerrainArt.transform)
            {
                groundSpikesParent.transform.SetParent(Helpers.mainTerrainArt.transform, true);
            }

            // Ensure clonedTerrainArt also has a populated GroundSpikesParent with matching local coordinates
            if (Helpers.clonedTerrainArt != null && groundSpikesParent.transform.childCount >= 18)
            {
                if (Helpers.clonedGroundSpikes == null)
                {
                    var found = Helpers.clonedTerrainArt.transform.Find("GroundSpikesParent");
                    if (found != null) Helpers.clonedGroundSpikes = found.gameObject;
                }
                if (Helpers.clonedGroundSpikes == null || Helpers.clonedGroundSpikes.transform.childCount < 18)
                {
                    if (Helpers.clonedGroundSpikes != null)
                    {
                        DestroyImmediate(Helpers.clonedGroundSpikes);
                    }
                    Helpers.clonedGroundSpikes = Instantiate(groundSpikesParent, Helpers.clonedTerrainArt.transform, false);
                    Helpers.clonedGroundSpikes.name = "GroundSpikesParent";
                    Helpers.clonedGroundSpikes.transform.localPosition = groundSpikesParent.transform.localPosition;
                    Helpers.clonedGroundSpikes.transform.localRotation = groundSpikesParent.transform.localRotation;
                    Helpers.clonedGroundSpikes.transform.localScale = groundSpikesParent.transform.localScale;
                }
            }

            if (!PHASE_3)
            {
                groundSpikesParent.SetActive(false);
                if (Helpers.clonedGroundSpikes != null) Helpers.clonedGroundSpikes.SetActive(false);
            }
        }
        catch (Exception ex)
        {
            Log?.LogError($"[PaleAutomaton] EnsureGroundSpikesBuilt error: {ex}");
        }
    }

    private static IEnumerator PlaceHornet()
    {
        yield return new WaitForSeconds(0.3475f);
        if (HeroController.instance != null)
        {
            if (!_damageFreezeHooked)
            {
                _damageFreezeHooked = true;
                HeroController.instance.OnTakenDamage += () =>
                {
                    if (!bossScene || !Settings.ON_DAMAGE_FREEZE || GameManager.instance == null) return;
                    if (Settings.PARRY_TIME_FREEZE >= 0f && Settings.PARRY_TIME_FREEZE <= 0.261f)
                    {
                        if (Settings.PARRY_TIME_FREEZE > 0f)
                            Instance.StartCoroutine(GameManager.instance.FreezeMoment(0.01f, Settings.PARRY_TIME_FREEZE - 0.11f, 0.1f, 0f));
                    }
                    else
                    {
                        GameManager.instance.FreezeMoment(FreezeMomentTypes.NailClashEffect);
                    }
                };
            }
            HeroController.instance.transform.position = new Vector3(dead ? 44 : 46.8476f, 25.5938f, 0.004f);
            if (dead)
            {
                Instance.StartCoroutine(CustomBehaviour.LieDown());
            }
            else if (songKnight != null)
            {
                Helpers.SetTk2dSpritesSortingOrder(songKnight, 500);
            }
            dead = false;
            if (HeroController.instance.vignette != null)
                HeroController.instance.vignette.enabled = false;

            try
            {
                var wanderer = HeroController.instance.transform.Find("Attacks")?.Find("Wanderer");
                var ds = wanderer?.Find("DownSlash")?.GetComponent<PolygonCollider2D>();
                var dsAlt = wanderer?.Find("DownSlashAlt")?.GetComponent<PolygonCollider2D>();
                if (ds != null) Helpers.originalDownSlash = ds.points;
                if (dsAlt != null) Helpers.originalDownSlashAlt = dsAlt.points;
            }
            catch (Exception ex)
            {
                Log?.LogWarning($"[PaleAutomaton] Could not cache Wanderer DownSlash collider: {ex.Message}");
            }
        }

        if (groundSpikesSetup == null)
        {
            yield return LoadAndInstantiateSceneAsset(GROUND_SPIKES, "song_24", "sc_wall_spiked", inst => groundSpikesSetup = inst!);
        }
        EnsureGroundSpikesBuilt();
    }

    public static IEnumerator FancyZoomOut(float duration, float targetZoom)
    {
        var elapsed = 0f;
        var startZoom = Helpers.GetCameraZoom();
        Log?.LogInfo($"[PaleAutomaton] FancyZoomOut: {startZoom:F3} -> {targetZoom:F3} over {duration:F2}s");
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            var t = Mathf.Clamp01(elapsed / duration);
            Helpers.SetCameraZoom(Mathf.Lerp(startZoom, targetZoom, t < 0.5 ? 4 * t * t * t : 1 - Mathf.Pow(-2 * t + 2, 3) / 2));
            yield return null;
        }
        Helpers.SetCameraZoom(targetZoom);
    }

    private static Sprite? _proceduralWhiteSprite;

    private static Sprite GetOrCreateWhiteSprite()
    {
        if (_proceduralWhiteSprite != null) return _proceduralWhiteSprite;
        var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
        var cols = new Color32[256];
        for (int i = 0; i < cols.Length; i++) cols[i] = new Color32(255, 255, 255, 255);
        tex.SetPixels32(cols);
        tex.Apply();
        tex.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        Object.DontDestroyOnLoad(tex);
        _proceduralWhiteSprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
        _proceduralWhiteSprite.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        Object.DontDestroyOnLoad(_proceduralWhiteSprite);
        return _proceduralWhiteSprite;
    }

    private static IEnumerator DisplayBigTitle()
    {
        // Construct a lightweight 'Boss Title(Clone)' with a 'SilkSwish' child SpriteRenderer
        // (complete with a procedural white sprite so Phase 3 GroundSpikeAntic warning flashes render!)
        if (bigTitleInstance == null)
        {
            var holder = new GameObject("Boss Title(Clone)");
            if (_currentArenaScene.IsValid() && _currentArenaScene.isLoaded)
            {
                SceneManager.MoveGameObjectToScene(holder, _currentArenaScene);
            }
            var swishChild = new GameObject("SilkSwish");
            swishChild.transform.SetParent(holder.transform, false);
            var sr = swishChild.AddComponent<SpriteRenderer>();
            sr.sprite = GetOrCreateWhiteSprite();
            sr.color = new Color(1f, 1f, 1f, 0.9f);
            sr.sortingOrder = 500;
            swishChild.SetActive(false);
            holder.SetActive(false);
            bigTitleInstance = holder;
        }
        yield break;
    }

    private static IEnumerator PreloadProjectileAssetCoroutine()
    {
        if (CustomBehaviour.skProjectileSetup != null || CustomBehaviour.SK_PROJECTILE_ASSET == null)
            yield break;

        try { CustomBehaviour.SK_PROJECTILE_ASSET.Load(); }
        catch { yield break; }

        var attempts = 0;
        const int MaxAttempts = 120;
        while (!Helpers.IsManagedAssetDone(CustomBehaviour.SK_PROJECTILE_ASSET) && attempts++ < MaxAttempts)
        {
            yield return new WaitForSecondsRealtime(0.05f);
        }

        if (!CustomBehaviour.skProjectileSetup &&
            Helpers.IsManagedAssetDone(CustomBehaviour.SK_PROJECTILE_ASSET) &&
            Helpers.GetManagedAssetResult(CustomBehaviour.SK_PROJECTILE_ASSET) != null)
        {
            try
            {
                var loaded = CustomBehaviour.SK_PROJECTILE_ASSET.InstantiateAsset();
                if (loaded != null)
                {
                    Helpers.PrepareWindSlashTemplate(loaded);
                    Destroy(loaded);
                }
            }
            catch (Exception ex)
            {
                Log?.LogWarning($"[PaleAutomaton] PreloadProjectileAssetCoroutine warning: {ex.Message}");
            }
        }
    }

    private static bool TryForceStartBossFsm()
    {
        try
        {
            var fsm = PaleAutomatonPlugin.controlFsm;
            if (fsm == null)
            {
                Log?.LogWarning("[fix-fsm-start] controlFsm is null — cannot force start");
                return false;
            }
            var fsmData = fsm.Fsm;
            if (fsmData == null)
            {
                Log?.LogWarning("[fix-fsm-start] fsm.Fsm is null — cannot force start");
                return false;
            }

            if (fsmData.ActiveState != null)
            {
                return true;
            }

            if (!fsmData.Initialized)
            {
                try
                {
                    var initMethod = typeof(HutongGames.PlayMaker.Fsm).GetMethod(
                        "Init",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                        null, new[] { typeof(UnityEngine.MonoBehaviour) }, null);
                    if (initMethod != null)
                    {
                        initMethod.Invoke(fsmData, new object[] { fsm });
                    }
                }
                catch { }
            }

            if (fsmData.ActiveState == null)
            {
                try
                {
                    var startMethod = typeof(HutongGames.PlayMaker.Fsm).GetMethod(
                        "Start",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                        null, Type.EmptyTypes, null);
                    if (startMethod != null)
                    {
                        startMethod.Invoke(fsmData, null);
                    }
                }
                catch { }
            }

            if (fsmData.ActiveState == null)
            {
                try
                {
                    fsm.enabled = false;
                    fsm.enabled = true;
                }
                catch { }
            }

            if (fsmData.ActiveState == null)
            {
                try { fsm.SetState("Enc Dormant"); } catch { }
            }

            if (fsmData.ActiveState == null)
            {
                try { fsm.SetState("Enc Wake"); } catch { }
            }

            return fsmData.ActiveState != null;
        }
        catch (Exception ex)
        {
            Log?.LogError($"[fix-fsm-start] Outer exception: {ex}");
            return false;
        }
    }

    private static float _comboSeqSince = 0f;

    private static IEnumerator CustomComboWatchdog()
    {
        while (bossScene)
        {
            yield return new WaitForSeconds(0.5f);
            if (customComboSequence)
            {
                if (_comboSeqSince == 0f) _comboSeqSince = Time.realtimeSinceStartup;
                else if (Time.realtimeSinceStartup - _comboSeqSince > 3f)
                {
                    Log?.LogWarning($"[combo] watchdog: customComboSequence stuck for {Time.realtimeSinceStartup - _comboSeqSince:F1}s (state='{controlFsm?.ActiveStateName}'), resetting");
                    customComboSequence = false;
                    _comboSeqSince = 0f;
                }
            }
            else _comboSeqSince = 0f;
        }
    }

    private static void DisableArenaHazards()
    {
        try
        {
            if (PaleAutomatonPlugin.terrainCollider != null)
            {
                PaleAutomatonPlugin.terrainCollider.SetActive(false);
            }
        }
        catch { }

        try
        {
            if (Helpers.fallKiller != null)
            {
                Helpers.fallKiller.transform.position = new Vector3(100000, 100000, 0);
                Helpers.fallKiller.SetActive(false);
            }
        }
        catch { }

        try
        {
            if (CustomBehaviour.groundSpikesCollider != null)
            {
                CustomBehaviour.groundSpikesCollider.transform.position = new Vector3(100000, 100000, 0);
                CustomBehaviour.groundSpikesCollider.SetActive(false);
            }
        }
        catch { }

        try { if (Helpers.mainTerrainArt != null) Helpers.mainTerrainArt.SetActive(false); } catch { }
        try { if (Helpers.clonedTerrainArt != null) Helpers.clonedTerrainArt.SetActive(false); } catch { }
        try { if (PaleAutomatonPlugin.groundSpikesParent != null) PaleAutomatonPlugin.groundSpikesParent.SetActive(false); } catch { }

        try
        {
            if (Helpers.cameraLockArea != null)
            {
                var cla = Helpers.cameraLockArea.GetComponent<CameraLockArea>();
                if (cla != null) cla.enabled = false;
                Helpers.cameraLockArea.SetActive(false);
            }
        }
        catch { }

        Helpers.cameraLockArea = null!;
        InfiniteTerrainMover.cameraLockArea = null!;

        try { if (Helpers.constrainPosition != null) Helpers.constrainPosition.enabled = false; } catch { }
        try { Pools.DisableAll(); } catch { }

        try { Helpers.SetCameraZoom(1f); } catch { }

        Log?.LogInfo("[fix-death] Arena hazards disabled and relocated");
    }

    private static IEnumerator ArenaReentryWatcher()
    {
        while (!bossScene)
        {
            yield return new WaitForSeconds(1f);
            if (HeroController.instance == null) continue;
            if (songKnight != null) continue;
            if (_deathRestartTriggered) continue;
            if (_currentArenaScene.IsValid() && _currentArenaScene.isLoaded) continue;

            var arenaScene = SceneManager.GetSceneByName("Arborium_11");
            if (!arenaScene.IsValid() || !arenaScene.isLoaded) continue;

            var hPos = HeroController.instance.transform.position;
            if (hPos.x < 40f || hPos.x > 190f || hPos.y < 5f || hPos.y > 60f) continue;

            Log?.LogInfo($"[fix-respawn-v5] Player re-entered Arborium_11 at ({hPos.x:F1}, {hPos.y:F1}) — re-initializing boss fight");
            _currentArenaScene = arenaScene;
            PHASE_2 = false;
            PHASE_3 = false;
            PHASE_4 = false;
            windslashGround = false;
            CustomBehaviour.csSpam = false;
            bossScene = true;
            foreach (var rootGo in arenaScene.GetRootGameObjects())
            {
                if (rootGo == null) continue;
                if (rootGo.name == "terrain collider" || rootGo.name == "Terrain Collider") terrainCollider = rootGo;
                if (rootGo.name == "CameraLockArea (1)")
                {
                    Helpers.cameraLockArea = rootGo;
                    InfiniteTerrainMover.cameraLockArea = rootGo.GetComponent<CameraLockArea>();
                }
            }
            if (groundSpikesParent == null)
            {
                groundSpikesParent = new GameObject("GroundSpikesParent");
                if (_currentArenaScene.IsValid())
                {
                    SceneManager.MoveGameObjectToScene(groundSpikesParent, _currentArenaScene);
                }
                groundSpikesParent.SetActive(false);
            }
            Instance.StartCoroutine(PlaceHornet());
            Instance.StartCoroutine(SpawnSongKnight());
            Pools.Clear();
            yield break;
        }
    }

    private static void DestroyCustomArenaObjects()
    {
        try
        {
            if (Helpers.fallKiller != null) { Object.Destroy(Helpers.fallKiller); Helpers.fallKiller = null!; }
            if (CustomBehaviour.groundSpikesCollider != null) { Object.Destroy(CustomBehaviour.groundSpikesCollider); CustomBehaviour.groundSpikesCollider = null!; }
            if (Helpers.clonedTerrainArt != null) { Object.Destroy(Helpers.clonedTerrainArt); Helpers.clonedTerrainArt = null!; }
            if (Helpers.clonedGroundSpikes != null) Helpers.clonedGroundSpikes = null!;
            if (Helpers.clonedGroundSpikesCollider != null) Helpers.clonedGroundSpikesCollider = null!;
            if (groundSpikesParent != null) { Object.Destroy(groundSpikesParent); groundSpikesParent = null!; }
            if (songKnightBossScene != null) { Object.Destroy(songKnightBossScene); songKnightBossScene = null!; }

            foreach (var itm in UnityEngine.Object.FindObjectsOfType<InfiniteTerrainMover>(true))
            {
                if (itm != null) Object.Destroy(itm.gameObject);
            }

            Helpers.RestoreArenaPositions();

            Log?.LogInfo("[fix-respawn] DestroyCustomArenaObjects: cleared all custom arena objects");
        }
        catch (Exception ex)
        {
            Log?.LogWarning($"[fix-respawn] DestroyCustomArenaObjects warning: {ex.Message}");
        }
    }

    private static IEnumerator PlayerDeathRestart()
    {
        Log?.LogInfo("[fix-death] Death detected — starting reset");
        _deathRestartTriggered = false;
        _lastDeathTime = Time.realtimeSinceStartup;

        DisableArenaHazards();

        var attempts = 0;
        while (attempts++ < 900)
        {
            var a04 = SceneManager.GetSceneByName("Arborium_04");
            if (a04.IsValid() && a04.isLoaded) break;
            yield return null;
        }

        yield return new WaitForSeconds(1f);
        DisableArenaHazards();
    }

    private static IEnumerator BossWakeWatcher()
    {
        var stuckFrames = 0;
        var nullStatePolls = 0;
        while (bossScene && songKnight != null)
        {
            yield return new WaitForSeconds(0.5f);

            if (controlFsm == null || HeroController.instance == null) continue;

            string stateName;
            try { stateName = controlFsm.ActiveStateName ?? ""; }
            catch { stateName = ""; }

            var heroX = HeroController.instance.transform.position.x;
            var bossActive = songKnight.activeInHierarchy;

            if (string.IsNullOrEmpty(stateName))
            {
                nullStatePolls++;
                if (nullStatePolls >= 2)
                {
                    TryForceStartBossFsm();
                    nullStatePolls = 0;
                }
                continue;
            }
            nullStatePolls = 0;

            if (!bossActive)
            {
                try { songKnight.SetActive(true); } catch { }
                continue;
            }

            // Arena safety leash: if in Phase 1 or Phase 2 (not intentionally hiding offscreen during Teleport/Phase 3)
            // the boss ever slides > 32 units away from Hornet or falls below floor height, snap him back to the arena floor!
            if (_wakeSequenceTriggered && !PHASE_3 && !CustomBehaviour.teleporting && stateName != "Enc Dormant")
            {
                var bPos = songKnight.transform.position;
                if (Mathf.Abs(bPos.x - heroX) > 32f || bPos.y < 6.0f || bPos.y > 35f)
                {
                    float safeX = Mathf.Clamp(bPos.x, heroX - 12f, heroX + 12f);
                    songKnight.transform.position = new Vector3(safeX, 7.62f, bPos.z);
                    songKnight.transform.rotation = Quaternion.identity;
                    if (rb != null)
                    {
                        rb.velocity = Vector2.zero;
                        rb.gravityScale = 3f;
                    }
                    controlFsm.SetState("First Idle");
                    Log?.LogWarning($"[PaleAutomaton] Leashed runaway boss back to ({safeX:F1}, 7.62) from ({bPos.x:F1}, {bPos.y:F1}) in state '{stateName}'");
                }
            }

            if (stateName == "Enc Dormant" && heroX > 130)
            {
                stuckFrames++;
                try
                {
                    controlFsm.SetState("Enc Wake");
                }
                catch { }
            }
            else
            {
                stuckFrames = 0;
            }
        }
    }

    private static IEnumerator SpawnSongKnight()
    {
        // Ensure groundSpikesSetup ("song_24" -> "sc_wall_spiked") is also ready before waking the boss
        if (groundSpikesSetup == null)
        {
            yield return LoadAndInstantiateSceneAsset(GROUND_SPIKES, "song_24", "sc_wall_spiked", inst => groundSpikesSetup = inst!);
        }
        EnsureGroundSpikesBuilt();

        yield return LoadAndInstantiateSceneAsset(SK_ASSET, "hang_17b", "Boss Scene - To Additive Load", inst => songKnightBossScene = inst!);
        if (songKnightBossScene == null)
        {
            Log?.LogError("[PaleAutomaton] Failed to extract 'Boss Scene - To Additive Load' from 'hang_17b'.");
            yield break;
        }

        if (PlayerData.instance != null)
        {
            PlayerData.instance.encounteredSongChevalierBoss = true;
        }

        songKnightBossScene.name = "Boss Scene - To Additive Load(Clone)";
        SceneAssetRuntimeRepacker.StripDeactivateComponents(songKnightBossScene);

        songKnightBossScene.SetActive(true);
        songKnightBossScene.transform.position = new Vector3(125, 7.19f, 0.004f);

        var childCount = songKnightBossScene.transform.childCount;
        if (childCount < 3)
        {
            Log?.LogError($"[PaleAutomaton] Boss scene has only {childCount} children (expected >= 3). Aborting spawn.");
            yield break;
        }

        songKnight = songKnightBossScene.transform.GetChild(2).gameObject;
        for (var i = songKnightBossScene.transform.childCount - 1; i >= 0; i--)
        {
            if (i == 2) continue;
            var child = songKnightBossScene.transform.GetChild(i).gameObject;
            if (child != null) Destroy(child);
        }
        SceneAssetRuntimeRepacker.StripDeactivateComponents(songKnight);
        songKnight.SetActive(true);

        if (!songKnight.activeInHierarchy)
        {
            songKnight.transform.SetParent(null, true);
            songKnight.SetActive(true);
        }

        yield return null;

        try
        {
            if (!dead) Helpers.SetTk2dSpritesSortingOrder(songKnight, 500);

            healthManager = songKnight.GetComponent<HealthManager>();
            if (healthManager == null)
            {
                Log?.LogError("[PaleAutomaton] songKnight has no HealthManager component. Aborting spawn.");
                yield break;
            }
            healthManager.recoil = null;
            healthManager.hp = INITIAL_HP;
            healthManager.SetImmuneToSpikes(true);
            healthManager.SetImmuneToTraps(true);

            var stunFsm = songKnight.LocateMyFSM("Stun Control");
            if (stunFsm != null) Destroy(stunFsm);
            controlFsm = songKnight.LocateMyFSM("Control");
            if (controlFsm == null)
            {
                Log?.LogError("[PaleAutomaton] 'Control' FSM not found on songKnight. Aborting spawn.");
                yield break;
            }

            controlFsm.EnsureFsmLoaded();
            Helpers.InitializeProjectileTemplatesFromBoss(controlFsm, songKnightBossScene);
            Instance.StartCoroutine(PreloadProjectileAssetCoroutine());
            Helpers.UpdateSaveHeroClamps();

            var mainFsm = songKnight.LocateMyFSM("FSM");
            if (mainFsm != null)
            {
                mainFsm.EnsureFsmLoaded();
                var catchState = mainFsm.GetState("Catch");
                if (catchState != null)
                {
                    var animTo = mainFsm.GetFirstActionOfType<AnimatePositionTo>("Catch");
                    if (animTo != null)
                    {
                        catchState.InsertCustomMethod(() =>
                        {
                            if (HeroController.instance.transform.position.x < songKnight.transform.position.x)
                                animTo.toValue.value.x *= -1;
                        }, 3);
                    }
                }
            }

            damageHero = songKnight.GetComponent<DamageHero>();
            if (damageHero != null) damageHero.enabled = false;

            var comboSlash1 = songKnight.transform.Find("ComboSlash 1");
            if (comboSlash1 != null)
            {
                var comboPoly = comboSlash1.GetComponent<PolygonCollider2D>();
                var mainHitbox = comboPoly != null ? comboPoly.points : Array.Empty<Vector2>();
                comboSlash1.transform.localScale = new Vector3(1, 2, 1);
                foreach (var dh in songKnight.GetComponentsInChildren<DamageHero>(true)) dh.SetDamageAmount(2);
                foreach (var hitboxName in new[] { "DashStab Hit 1", "DashStab Hit 2", "ComboSlash 2" })
                {
                    var hitbox = songKnight.transform.Find(hitboxName);
                    if (hitbox == null) continue;
                    var poly = hitbox.GetComponent<PolygonCollider2D>();
                    if (poly != null && mainHitbox.Length > 0) poly.SetPath(0, mainHitbox);
                    hitbox.transform.localScale = new Vector3(1, 2, 1);
                }
            }

            CustomBehaviour.rb = songKnight.GetComponent<Rigidbody2D>();

            var risingSlash = songKnight.transform.Find("Rising Slash");
            if (risingSlash != null) risingSlash.transform.localScale = new Vector3(1, 1.8f, 1);

            var rapidCollider = songKnight.transform.Find("RapidSlash Collider");
            if (rapidCollider != null) rapidCollider.transform.localScale = new Vector3(1.2f, 1f, 1);

            Helpers.SetTk2dSpritesRenderLayer(songKnight, 500);

            var deathFinalHitPrefab = Resources.FindObjectsOfTypeAll<GameObject>().FirstOrDefault(g => g != null && g.name == "Boss Death FinalHit");
            if (deathFinalHitPrefab != null)
            {
                CustomBehaviour.tpEffectSetup = Instantiate(deathFinalHitPrefab);
                CustomBehaviour.tpEffectSetup.SetActive(false);
                foreach (var n in new[] { "white_solid", "Slash", "Strike L", "Strike R" })
                {
                    var t = CustomBehaviour.tpEffectSetup.transform.Find(n);
                    if (t != null) Destroy(t.gameObject);
                }
            }

            if (songKnight.transform.childCount > 27)
            {
                songKnight.transform.GetChild(27).localScale = new Vector3(2.5f, 2.5f, 1);
                CustomBehaviour.crossSlashAnticSetup = Instantiate(songKnight.transform.GetChild(27).gameObject);
                CustomBehaviour.crossSlashAnticSetup.SetActive(false);
            }

            healthManager.OnDeath += () =>
            {
                if (CustomBehaviour.teleporting) songKnight.transform.position = new Vector3(HeroController.instance.transform.position.x + 4, HeroController.instance.transform.position.y, songKnight.transform.position.z);
                dead = true;
                if (Helpers.fallKiller != null) Helpers.fallKiller.SetActive(false);
                Instance.StopAllCoroutines();
                GameManager.instance.FreezeMoment(FreezeMomentTypes.RaceWinSlow);
                Instance.StartCoroutine(CustomBehaviour.DeathSequence());
            };

            var meshRenderer = songKnight.GetComponent<MeshRenderer>();
            if (meshRenderer != null)
            {
                meshRenderer.forceRenderingOff = false;
                meshRenderer.bounds = new Bounds(Vector3.zero, new Vector3(1000f, 1000f, 1000f));
            }

            SetupPaleAutomaton();
            Log?.LogInfo($"[PaleAutomaton] Pale Automaton spawned and configured at {songKnightBossScene.transform.position} (HP={healthManager.hp})!");

            TryForceStartBossFsm();
            Instance.StartCoroutine(BossWakeWatcher());
            Instance.StartCoroutine(CustomComboWatchdog());
        }
        catch (Exception ex)
        {
            Log?.LogError($"[PaleAutomaton] SpawnSongKnight FAILED: {ex}");
        }
    }

    private static void TriggerBossWakeSequence()
    {
        if (_wakeSequenceTriggered) return;
        _wakeSequenceTriggered = true;
        Log?.LogInfo("[PaleAutomaton] Boss wake sequence triggered (DisplayBigTitle + FancyZoomOut + SetupArena)!");
        Helpers.InitializeProjectileTemplatesFromBoss(controlFsm, songKnightBossScene);
        EnsureGroundSpikesBuilt();
        Instance.StartCoroutine(DisplayBigTitle());
        if (!Settings.DISABLE_CAMERA_ZOOMOUT)
            Instance.StartCoroutine(FancyZoomOut(2, 0.675f));
        Helpers.EnableGlareKiller();
        controlFsm.GetState("Battle Start")?.RemoveActionsOfType<DisplayBossTitle>();
        if (Settings.INFINITE_WALKWAY)
            Helpers.SetupArena();
    }

    private static void PhaseCheck()
    {
        if (healthManager == null) return;

        if (_startingHP <= 0)
        {
            _startingHP = healthManager.hp;
        }
        else if (healthManager.hp > _startingHP)
        {
            _startingHP = healthManager.hp;
        }

        int p2Threshold = (int)(_startingHP * (float)PHASE_2_THRESHOLD / INITIAL_HP);
        int p3Threshold = (int)(_startingHP * (float)PHASE_3_THRESHOLD / INITIAL_HP);
        int p4Threshold = (int)(_startingHP * (float)PHASE_4_THRESHOLD / INITIAL_HP);

        if (Environment.TickCount - _lastPhaseCheckLogMs > 1000)
        {
            _lastPhaseCheckLogMs = Environment.TickCount;
            Log?.LogInfo($"[phase-check] HP={healthManager.hp} startHP={_startingHP} P2={PHASE_2}(thr {p2Threshold}) P3={PHASE_3}(thr {p3Threshold}) P4={PHASE_4}(thr {p4Threshold})");
        }

        if (healthManager.hp <= p2Threshold && !PHASE_2)
        {
            PHASE_2 = true;
            Log?.LogInfo($"[phase-check] >>> PHASE 2 (hp={healthManager.hp} <= {p2Threshold})");
            Instance.StartCoroutine(CustomBehaviour.Phase2Transition());
            SetupPhase2();
            return;
        }
        if (healthManager.hp <= p3Threshold && !PHASE_3)
        {
            if (!CustomBehaviour.crossSlashSetup || !CustomBehaviour.skProjectileSetup)
            {
                Helpers.InitializeProjectileTemplatesFromBoss(controlFsm, songKnightBossScene);
            }
            PHASE_3 = true;
            Log?.LogInfo($"[phase-check] >>> PHASE 3 (hp={healthManager.hp} <= {p3Threshold})");
            if (Helpers.constrainPosition != null)
                Helpers.constrainPosition.enabled = false;
            Instance.StartCoroutine(CustomBehaviour.Phase3Transition());
            SetupPhase3();
            var diveHit = songKnight.transform.Find("Dive Hit");
            var combo1 = songKnight.transform.Find("ComboSlash 1");
            if (diveHit != null && combo1 != null)
            {
                var divePoly = diveHit.GetComponent<PolygonCollider2D>();
                var comboPoly = combo1.GetComponent<PolygonCollider2D>();
                if (divePoly != null && comboPoly != null)
                    divePoly.SetPath(0, comboPoly.points);
                diveHit.transform.localScale = new Vector3(1, 2, 1);
            }
        }
    }

    private static void SetupPaleAutomaton()
    {
        Helpers.ClearCallbacks();
        controlFsm.EnsureFsmLoaded();

        try
        {
            controlFsm.GetState("Hornet Dead").AddCustomMethod(() =>
            {
                if (_deathRestartTriggered) return;
                if (!bossScene) return;
                _deathRestartTriggered = true;
                Log?.LogInfo("[fix-death] Detected Hornet Dead — scheduling boss restart");
                Instance.StartCoroutine(PlayerDeathRestart());
            }, runBeforeActions: true);
        }
        catch { }

        Helpers.RemoveEventFromState("Parry Antic", "TOOK DAMAGE");
        Helpers.RemoveEventFromState("Target Check", "NEEDOLIN");
        Helpers.RemoveEventFromState("Rising Slash Followup", "FALL");
        Helpers.RemoveEventFromState("Rising Slash Followup", "STEP");
        Helpers.RemoveEventFromState("WJ Cross Slash", "CANCEL");
        Helpers.RemoveEventFromState("Jump Rise", "LAND");
        Helpers.RemoveEventFromState("Become Active", "BLOCKED HIT");
        Helpers.RemoveEventFromState("Far Air Attack", "DIVE SLASH");

        controlFsm.GetState("Battle Start")?.RemoveActionsOfType<DisplayBossTitle>();
        controlFsm.GetState("Enc Wake").AddCustomMethod(TriggerBossWakeSequence, runBeforeActions: true);
        controlFsm.GetState("Wake").AddCustomMethod(TriggerBossWakeSequence, runBeforeActions: true);
        controlFsm.GetState("Battle Start").AddCustomMethod(TriggerBossWakeSequence, runBeforeActions: true);

        foreach (var stateName in new[] { "Set DiveSlash", "Set Dash Attack", "Set Wind Slash", "Set CrossSlash", "Set Rising Slash" })
        {
            controlFsm.GetState(stateName).AddCustomMethod(() =>
            {
                if (!PHASE_3 && Math.Abs(songKnight.transform.position.x - HeroController.instance.transform.position.x) > 35)
                {
                    if (Helpers.constrainPosition != null)
                        Helpers.constrainPosition.SetYMax(HeroController.instance.transform.position.y + 100);
                    Instance.StartCoroutine(CustomBehaviour.Teleport(HeroController.instance.transform.position.x + (Random.value > 0.5f ? 10 : -10), 12.9413f, "First Idle"));
                }
                PhaseCheck();
            }, runBeforeActions: true);
        }

        controlFsm.GetState("Idle").AddCustomMethod(() =>
        {
            if (!PHASE_3 && !CustomBehaviour.teleporting && !customComboSequence)
                PhaseCheck();
        }, runBeforeActions: true);

        controlFsm.GetState("DashStab Dash").InsertCustomMethod(() =>
        {
            var velAct = controlFsm.GetFirstActionOfType<SetVelocityByScale>("DashStab Dash");
            if (velAct == null) return;
            var speed = Helpers.GetAdaptedSpeed(25, 230, 330);
            if (!PHASE_3) velAct.speed = -speed;
            else
            {
                var direction = Helpers.GetNormalizedDirection();
                speed *= 1.25f;
                velAct.speed = direction.x * -speed;
                velAct.ySpeed = direction.y * speed;
            }
        }, 0);

        var stab1Activate = controlFsm.GetFirstActionOfType<ActivateGameObject>("Stab 1");
        if (stab1Activate != null)
        {
            controlFsm.GetState("DashStab Dash")?.AddAction(new ActivateGameObject
            {
                gameObject = stab1Activate.gameObject,
                activate = true,
                recursive = false,
                resetOnExit = false,
                everyFrame = false
            });
        }

        var diveVel = controlFsm.GetFirstActionOfType<SetVelocityAsAngle>("Dive");
        if (diveVel != null) diveVel.speed = 120f;

        var diveLandDecel = controlFsm.GetFirstActionOfType<DecelerateXY>("Dive Land");
        if (diveLandDecel != null) diveLandDecel.decelerationX = 0.85f;

        controlFsm.GetState("Windslash G").AddCustomMethod(() =>
        {
            windslashGround = true;
            if (!PHASE_3 && rb != null)
            {
                rb.velocity = new Vector2(0f, Mathf.Min(0f, rb.velocity.y));
            }
        }, runBeforeActions: true);
        controlFsm.GetState("Windslash A").AddCustomMethod(() =>
        {
            windslashGround = false;
            if (!PHASE_3 && rb != null)
            {
                rb.velocity = Vector2.zero;
            }
        }, runBeforeActions: true);
        controlFsm.GetState("WindSlash Antic").AddCustomMethod(() =>
        {
            var prevName = controlFsm.Fsm?.previousActiveState?.name;
            if (!string.IsNullOrEmpty(prevName))
            {
                if (prevName.EndsWith('G')) windslashGround = true;
                else if (prevName.EndsWith('A')) windslashGround = false;
            }
        }, runBeforeActions: true);

        controlFsm.GetState("WindSlash").AddCustomMethod(() =>
        {
            Instance.StartCoroutine(CustomBehaviour.SpawnWindSlash());
        }, runBeforeActions: true);

        var csRecoilVel = controlFsm.GetLastActionOfType<SetVelocityByScale>("CrossSlash Recoil");
        if (csRecoilVel != null) csRecoilVel.speed = 15f;

        var idleWait = controlFsm.GetFirstActionOfType<Wait>("Idle");
        if (idleWait != null) idleWait.time = -1f;

        var idleConv = controlFsm.GetFirstActionOfType<ConvertBoolToFloat>("Idle");
        if (idleConv != null)
        {
            idleConv.floatVariable = 0f;
            idleConv.falseValue = 0f;
            idleConv.trueValue = 0f;
        }

        var diveLClamp = controlFsm.GetFirstActionOfType<FloatClamp>("Dive L");
        if (diveLClamp != null) diveLClamp.minValue = 180;

        var diveRClamp = controlFsm.GetFirstActionOfType<FloatClamp>("Dive R");
        if (diveRClamp != null) diveRClamp.maxValue = 360;

        var diveDirFace = controlFsm.GetLastActionOfType<FaceObjectV2>("Dive Dir");
        if (diveDirFace != null) diveDirFace.pauseBetweenTurns = 0f;

        var csAnticWait = controlFsm.GetLastActionOfType<Wait>("CS Antic");
        if (csAnticWait != null) csAnticWait.time = 0.25f;

        controlFsm.GetState("Rising Slash Antic")?.AddAction(new Wait { time = 0.6f, finishEvent = FsmEvent.Finished, realTime = false });

        var rsVel = controlFsm.GetFirstActionOfType<SetVelocityByScale>("Rising Slash");
        if (rsVel != null)
        {
            rsVel.speed = -80f;
            rsVel.ySpeed = 15;
        }

        var rsFollowCmp = controlFsm.GetFirstActionOfType<FloatCompare>("Rising Slash Followup");
        if (rsFollowCmp != null) rsFollowCmp.float2 = 1000;

        controlFsm.GetState("Dive Antic")?.AddAction(new Wait { time = 0.3f, finishEvent = FsmEvent.Finished, realTime = false });
        controlFsm.GetState("Dive Land").AddCustomMethod(() => Instance.StartCoroutine(Helpers.DiveTurnaround()));
        controlFsm.GetState("WindSlash Antic")?.AddAction(new Wait { time = 0.4f, finishEvent = FsmEvent.Finished, realTime = false });
        controlFsm.GetState("DashStab Antic")?.AddAction(new Wait { time = 0.5f, finishEvent = FsmEvent.Finished, realTime = false });
        controlFsm.GetState("DashStab Dash")?.AddAction(new Wait { time = 0.02f, finishEvent = FsmEvent.Finished, realTime = false });
        controlFsm.GetState("CrossSlash 1").AddCustomMethod(() => Patches.ExtendParryIframesIfRecentlyParried(0.26f));
        controlFsm.GetState("Rising Slash").AddCustomMethod(() => Patches.ExtendParryIframesIfRecentlyParried(0.26f));
        controlFsm.GetState("RapidSlash").AddCustomMethod(() => Patches.ExtendParryIframesIfRecentlyParried(0.28f));
        controlFsm.GetState("Stab 1").AddCustomMethod(() => controlFsm.StartCoroutine(Helpers.DelayedTurnAround(0.15f)));

        Log?.LogInfo("[PaleAutomaton] SetupPaleAutomaton completed successfully!");
    }

    private static void SetupPhase2()
    {
        controlFsm.EnsureFsmLoaded();
        Log?.LogInfo("[PaleAutomaton] Applying SetupPhase2 custom attack combos...");

        var dashToCsState = controlFsm.GetState("Dash to CS?");
        if (dashToCsState != null)
        {
            dashToCsState.EnsureStateLoaded();
            var waitAction = new Wait { time = 0.001f, finishEvent = FsmEvent.Finished, realTime = false };
            waitAction.Init(dashToCsState);
            dashToCsState.Actions = [waitAction];
            dashToCsState.AddCustomMethod(() => controlFsm.SendEvent("FINISHED"));
        }

        controlFsm.GetState("DashStab Dash").InsertCustomMethod(() =>
        {
            var velAct = controlFsm.GetFirstActionOfType<SetVelocityByScale>("DashStab Dash");
            if (velAct == null) return;
            var speed = Helpers.GetAdaptedSpeed(35, 260, 870);
            if (!PHASE_3) velAct.speed = -speed;
            else
            {
                var direction = Helpers.GetNormalizedDirection();
                speed *= 1.25f;
                velAct.speed = direction.x * -speed;
                velAct.ySpeed = direction.y * speed;
            }
        }, 0);

        controlFsm.GetState("Dash Slash Antic").InsertCustomMethod(() =>
        {
            var velAct = controlFsm.GetFirstActionOfType<SetVelocityByScale>("Dash Slash Antic");
            if (velAct == null) return;
            var speed = Helpers.GetAdaptedSpeed(12.5f, 110, 210);
            if (!PHASE_3) velAct.speed = -speed;
            else
            {
                var direction = Helpers.GetNormalizedDirection();
                speed *= 1.15f;
                velAct.speed = direction.x * -speed;
                velAct.ySpeed = direction.y * speed;
            }
        }, 0);

        controlFsm.GetState("Stab 3").InsertCustomMethod(() =>
        {
            var velAct = controlFsm.GetFirstActionOfType<SetVelocityByScale>("Stab 3");
            if (velAct == null) return;
            var speed = Helpers.GetAdaptedSpeed(25f, 250, 300);
            if (!PHASE_3) velAct.speed = -speed;
            else
            {
                var direction = Helpers.GetNormalizedDirection();
                speed *= 1.25f;
                velAct.speed = direction.x * -speed;
                velAct.ySpeed = direction.y * speed;
            }
        }, 0);

        controlFsm.GetState("Rapid Slash Dash").InsertCustomMethod(() =>
        {
            var velAct = controlFsm.GetFirstActionOfType<SetVelocityByScale>("Rapid Slash Dash");
            if (velAct != null) velAct.speed = -Helpers.GetAdaptedSpeed(4, 30, 300);
        }, 0);

        var ds1Act = controlFsm.GetFirstActionOfType<ActivateGameObject>("Dash Slash 1");
        if (ds1Act != null)
        {
            controlFsm.GetState("Dash Slash Antic")?.AddAction(new ActivateGameObject
            {
                gameObject = ds1Act.gameObject,
                activate = true,
                recursive = false,
                resetOnExit = false,
                everyFrame = false
            });
        }

        controlFsm.GetState("Dash Slash End").AddCustomMethod(() => Instance.StartCoroutine(Helpers.DelayedTurnAround(0.1f)));
        controlFsm.GetState("Dash Slash End").AddCustomMethod(() => Instance.StartCoroutine(Helpers.ScheduleNextState(0.25f, "Stab 3")));
        controlFsm.GetState("WindSlash").AddCustomMethod(() =>
        {
            if (PHASE_3) return;
            if (customComboSequence) return;
            if (!windslashGround) Instance.StartCoroutine(CustomBehaviour.DoubleWindslashStarter());
            else if (!dashToWindslashFollowup)
            {
                Instance.StartCoroutine(Helpers.ScheduleNextState(0.3f, "DashStab Antic"));
                Instance.StartCoroutine(Helpers.ScheduleNextState(0.47f, "DashStab Dash"));
                dashToWindslashFollowup = true;
            }
            else dashToWindslashFollowup = false;
        });
        controlFsm.GetState("Stab End 2").AddCustomMethod(() =>
        {
            if (PHASE_3) return;
            if (customComboSequence) return;
            if (rb != null) rb.velocity = new Vector2(0f, Mathf.Min(0f, rb.velocity.y));
            if (!dashToWindslashFollowup)
            {
                windslashGround = true;
                Instance.StartCoroutine(Helpers.ScheduleNextState(0.05f, "Windslash G"));
                Instance.StartCoroutine(Helpers.ScheduleNextState(0.35f, "WindSlash"));
                dashToWindslashFollowup = true;
            }
            else dashToWindslashFollowup = false;
        });
        controlFsm.GetState("Rising Slash").AddCustomMethod(() =>
        {
            if (PHASE_3) return;
            if (customComboSequence) return;
            Instance.StartCoroutine(CustomBehaviour.RisingSlashStarter());
        });
        controlFsm.GetState("Dive Land").AddCustomMethod(() =>
        {
            if (PHASE_3) return;
            if (customComboSequence) return;
            Instance.StartCoroutine(CustomBehaviour.DiveStarter());
        });
        controlFsm.GetState("Dash Slash End 2").AddCustomMethod(() =>
        {
            if (PHASE_3) return;
            if (!rapidSlashFollowupAllowed || !customComboSequence) return;
            Instance.StartCoroutine(CustomBehaviour.RapidSlashFollowup());
        });
        controlFsm.GetState("Rapid Slash End").AddCustomMethod(() =>
        {
            if (PHASE_3) return;
            if (!rapidSlashFollowupAllowed || !customComboSequence) return;
            Instance.StartCoroutine(CustomBehaviour.RapidSlashFollowup());
        });
        controlFsm.GetState("CrossSlash Recoil").AddCustomMethod(() =>
        {
            if (PHASE_3) return;
            if (customComboSequence) return;
            Instance.StartCoroutine(CustomBehaviour.CrossSlashStarter());
        });
        controlFsm.GetState("Jump Antic")?.AddAction(new Wait { time = 0.01f, finishEvent = FsmEvent.Finished, realTime = false });
        var setWsFloat = controlFsm.GetFirstActionOfType<SetFloatValue>("Set Wind Slash");
        if (setWsFloat != null) setWsFloat.floatValue = 9;
    }

    private static void SetupPhase3()
    {
        controlFsm.EnsureFsmLoaded();
        Log?.LogInfo("[PaleAutomaton] Applying SetupPhase3 aerial combat rules...");

        var diveL = controlFsm.GetFirstActionOfType<FloatClamp>("Dive L");
        if (diveL != null) { diveL.minValue = 205f; diveL.maxValue = 265f; }
        var diveR = controlFsm.GetFirstActionOfType<FloatClamp>("Dive R");
        if (diveR != null) { diveR.minValue = 275f; diveR.maxValue = 335f; }
        var diveWait = controlFsm.GetFirstActionOfType<Wait>("Dive Antic");
        if (diveWait != null) diveWait.time = 0.6f;

        string[] states = ["DashStab Dash", "Dash Slash Antic", "Stab 3"];
        foreach (var stateName in states)
            controlFsm.GetState(stateName).AddCustomMethod(Helpers.LookAtHornet, runBeforeActions: true);

        var csJumpFace = controlFsm.GetFirstActionOfType<FaceObjectV2>("CS Jump Antic");
        if (csJumpFace != null)
        {
            controlFsm.GetState("CS Antic")?.AddAction(new FaceObjectV2
            {
                objectA = csJumpFace.objectA,
                objectB = csJumpFace.objectB,
                spriteFacesRight = false,
                playNewAnimation = false,
                newAnimationClip = "",
                resetFrame = false,
                everyFrame = false,
                pauseBetweenTurns = 0
            });
        }

        var diveLandDecel = controlFsm.GetFirstActionOfType<DecelerateXY>("Dive Land");
        if (diveLandDecel != null)
        {
            controlFsm.GetState("Dive Antic")?.AddAction(new DecelerateXY
            {
                gameObject = diveLandDecel.gameObject,
                decelerationX = 0.6f,
                decelerationY = 0.6f,
                brakeOnExit = true
            });
            controlFsm.GetState("First Idle")?.AddAction(new DecelerateXY
            {
                gameObject = diveLandDecel.gameObject,
                decelerationX = 0.7f,
                decelerationY = 0.7f,
                brakeOnExit = true
            });
        }

        var wsAnticWait = controlFsm.GetFirstActionOfType<Wait>("WindSlash Antic");
        if (wsAnticWait != null) wsAnticWait.time = 0.6f;

        MirrorYDecel("Stab 1");
        MirrorYDecel("Stab 2");
        MirrorYDecel("Stab End");
        MirrorYDecel("Dash Slash 1");
        MirrorYDecel("Dash Slash 2");
        MirrorYDecel("Dash Slash End");
        MirrorYDecel("Stab 3");
        MirrorYDecel("Stab 4");
        MirrorYDecel("Stab End 2");
        MirrorYDecel("Dive Land");
        return;

        void MirrorYDecel(string stateName)
        {
            var decel = controlFsm.GetFirstActionOfType<DecelerateXY>(stateName);
            if (decel != null) decel.decelerationY = decel.decelerationX;
        }
    }
}

/// <summary>
/// Android HybridCLR Runtime Scene-Asset Repacker & Addressables Provider.
/// Implements ManagedAsset&lt;GameObject&gt;.FromSceneAsset(sceneName, objPath) at runtime without
/// requiring PC-only AssetHelperLib.dll or AssetsTools.NET.dll.
/// </summary>
public static class SceneAssetRuntimeRepacker
{
    public const string KeyPrefix = "AssetHelper-RepackedScenes/Assets/";
    public const string ProviderIdString = "Silksong.AssetHelper.AndroidSceneAssetProvider";
    public const string LocatorIdString = "AssetHelper-AndroidSceneAssetLocator";

    internal static bool IsExtractingAnyScene { get; private set; }
    internal static string CurrentExtractingSceneName { get; private set; } = string.Empty;

    internal static readonly HashSet<string> ExtractedSceneNames = new(StringComparer.OrdinalIgnoreCase);

    private static bool _registeredInAddressables;
    private static GameObject? _templateContainer;

    private static readonly Dictionary<string, GameObject> ExtractedTemplates = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, object> PinnedSceneBundleHandles = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<AsyncOperationHandle<IList<IAssetBundleResource>>> PinnedDepBundleLists = new();
    private static readonly HashSet<string> HeldAddresses = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> CachedSceneBundleKeys = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> CachedSceneAddressableKeys = new(StringComparer.OrdinalIgnoreCase);
    private static bool _keysIndexed;

    public static GameObject? TryGetCachedTemplate(string sceneName, string objPath)
    {
        var key = BuildCacheKey(sceneName, objPath);
        return ExtractedTemplates.TryGetValue(key, out var go) && go != null ? go : null;
    }

    public static void PinAsset(Object? obj)
    {
        if (obj == null) return;
        try
        {
            obj.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            Object.DontDestroyOnLoad(obj);
        }
        catch { }
    }

    public static void PinAllAssetsOnHierarchy(GameObject? root)
    {
        if (root == null) return;
        try
        {
            foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr == null) continue;
                PinAsset(sr.sprite);
                if (sr.sprite != null) PinAsset(sr.sprite.texture);
                PinAsset(sr.sharedMaterial);
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                PinAsset(r.sharedMaterial);
                if (r.sharedMaterial != null) PinAsset(r.sharedMaterial.mainTexture);
            }
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null) continue;
                PinAsset(mf.sharedMesh);
            }
        }
        catch { }
    }

    public static void StripDeactivateComponents(GameObject? root)
    {
        if (root == null) return;
        try
        {
            foreach (var comp in root.GetComponentsInChildren<Component>(true))
            {
                if (comp == null) continue;
                string tName = comp.GetType().Name;
                if (tName == "DeactivateIfPlayerdataTrue" || tName == "DeactivateIfPlayerdataFalse")
                {
                    Object.DestroyImmediate(comp);
                }
                else if (comp is PersistentBoolItem pbi)
                {
                    pbi.enabled = false;
                }
            }
        }
        catch { }
    }

    public static IEnumerator HoldAddressablesDependencies(string address)
    {
        if (string.IsNullOrEmpty(address) || !HeldAddresses.Add(address))
            yield break;

        AsyncOperationHandle<IList<IResourceLocation>> find = default;
        bool findOk = false;
        try
        {
            find = Addressables.LoadResourceLocationsAsync((object)address, (Type?)null);
            findOk = true;
        }
        catch { }
        if (!findOk)
        {
            HeldAddresses.Remove(address);
            yield break;
        }
        yield return find;
        if (find.Status != AsyncOperationStatus.Succeeded || find.Result == null || find.Result.Count == 0)
        {
            HeldAddresses.Remove(address);
            yield break;
        }
        var deps = new List<IResourceLocation>();
        foreach (var loc in find.Result)
        {
            if (loc == null || !loc.HasDependencies || loc.Dependencies == null) continue;
            foreach (var dep in loc.Dependencies)
            {
                if (dep != null && !deps.Contains(dep))
                    deps.Add(dep);
            }
        }
        if (deps.Count == 0) yield break;

        AsyncOperationHandle<IList<IAssetBundleResource>> files = default;
        bool filesOk = false;
        try
        {
            files = Addressables.ResourceManager.ProvideResources<IAssetBundleResource>(deps, null);
            filesOk = true;
        }
        catch { }
        if (!filesOk)
        {
            HeldAddresses.Remove(address);
            yield break;
        }
        PinnedDepBundleLists.Add(files);
        yield return files;
        if (files.Status == AsyncOperationStatus.Succeeded && files.Result != null)
        {
            PaleAutomatonPlugin.Log?.LogInfo($"[SceneRepacker] Pinned {files.Result.Count} dependency bundle(s) for '{address}'.");
        }
    }

    public static bool IsExtractingScene(string? sceneName)
    {
        if (string.IsNullOrEmpty(sceneName) || string.IsNullOrEmpty(CurrentExtractingSceneName)) return false;
        return string.Equals(sceneName, CurrentExtractingSceneName, StringComparison.OrdinalIgnoreCase);
    }

    private static GameObject EnsureTemplateContainer()
    {
        if (_templateContainer == null)
        {
            _templateContainer = new GameObject("PaleAutomaton_AndroidSceneTemplates");
            Object.DontDestroyOnLoad(_templateContainer);
            _templateContainer.SetActive(false);
        }
        return _templateContainer;
    }

    public static IEnumerator InitializeWhenAddressablesReady()
    {
        var attempts = 0;
        const int MaxAttempts = 40;
        while (!Addressables.ResourceLocators.Any() && attempts++ < MaxAttempts)
        {
            yield return new WaitForSecondsRealtime(0.25f);
        }
        EnsureRegistered();
    }

    public static void EnsureRegistered()
    {
        if (_registeredInAddressables) return;

        try
        {
            if (!Addressables.ResourceLocators.Any()) return;

            var providers = Addressables.ResourceManager.ResourceProviders;
            var hasProvider = false;
            for (var i = 0; i < providers.Count; i++)
            {
                if (providers[i] != null && providers[i].ProviderId == ProviderIdString)
                {
                    hasProvider = true;
                    break;
                }
            }
            if (!hasProvider)
            {
                providers.Add(new AndroidSceneAssetProvider());
            }

            var existingLocators = Addressables.ResourceLocators.ToList();
            var hasLocator = false;
            foreach (var loc in existingLocators)
            {
                if (loc == null) continue;
                if (loc.LocatorId == LocatorIdString)
                {
                    hasLocator = true;
                }
                else if (loc.LocatorId == "AssetHelper-RepackedScenes")
                {
                    Addressables.RemoveResourceLocator(loc);
                }
            }

            if (!hasLocator)
            {
                Addressables.AddResourceLocator(new AndroidSceneAssetLocator());
            }

            _registeredInAddressables = true;
            PaleAutomatonPlugin.Log?.LogInfo("[SceneRepacker] Registered AndroidSceneAssetProvider & AndroidSceneAssetLocator in Addressables.");
        }
        catch (Exception ex)
        {
            PaleAutomatonPlugin.Log?.LogWarning($"[SceneRepacker] EnsureRegistered warning: {ex.Message}");
        }
    }

    private static void EnsureAddressableKeysIndexed()
    {
        if (_keysIndexed) return;
        try
        {
            var locatorsSnapshot = Addressables.ResourceLocators.ToList();
            if (locatorsSnapshot.Count == 0) return;

            foreach (var locator in locatorsSnapshot)
            {
                if (locator == null || locator.LocatorId == LocatorIdString) continue;
                List<string> keysSnapshot;
                try
                {
                    keysSnapshot = locator.Keys.OfType<string>().ToList();
                }
                catch
                {
                    continue;
                }

                foreach (var key in keysSnapshot)
                {
                    if (string.IsNullOrEmpty(key)) continue;

                    if (key.StartsWith("scenes_scenes_scenes/", StringComparison.OrdinalIgnoreCase) &&
                        key.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
                    {
                        var filePart = key.Substring("scenes_scenes_scenes/".Length);
                        var withoutExt = filePart.Substring(0, filePart.Length - ".bundle".Length);
                        if (withoutExt.Length > 33 && withoutExt[withoutExt.Length - 33] == '_')
                        {
                            var baseScene = withoutExt.Substring(0, withoutExt.Length - 33);
                            CachedSceneBundleKeys[baseScene] = key;
                        }
                        else
                        {
                            CachedSceneBundleKeys[withoutExt] = key;
                        }
                    }
                    else if (!key.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
                    {
                        if (key.StartsWith("Scenes/", StringComparison.OrdinalIgnoreCase))
                        {
                            var shortName = key.Substring("Scenes/".Length);
                            CachedSceneAddressableKeys[shortName] = key;
                        }
                        else if (key.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                        {
                            var slash = key.LastIndexOf('/');
                            var file = slash >= 0 ? key.Substring(slash + 1) : key;
                            var shortName = file.Substring(0, file.Length - ".unity".Length);
                            if (!CachedSceneAddressableKeys.ContainsKey(shortName))
                            {
                                CachedSceneAddressableKeys[shortName] = key;
                            }
                        }
                    }
                }
            }

            _keysIndexed = CachedSceneBundleKeys.Count > 0 || CachedSceneAddressableKeys.Count > 0;
        }
        catch (Exception ex)
        {
            PaleAutomatonPlugin.Log?.LogWarning($"[SceneRepacker] EnsureAddressableKeysIndexed warning: {ex.Message}");
        }
    }

    public static bool TryParseSceneAssetKey(string key, out string sceneName, out string objPath)
    {
        sceneName = string.Empty;
        objPath = string.Empty;
        if (string.IsNullOrEmpty(key) || !key.StartsWith(KeyPrefix, StringComparison.OrdinalIgnoreCase))
            return false;

        var remainder = key.Substring(KeyPrefix.Length);
        var slashIdx = remainder.IndexOf('/');
        if (slashIdx <= 0 || slashIdx >= remainder.Length - 1)
            return false;

        sceneName = remainder.Substring(0, slashIdx).ToLowerInvariant();
        objPath = remainder.Substring(slashIdx + 1);
        return true;
    }

    public static string BuildCacheKey(string sceneName, string objPath) =>
        $"{sceneName.ToLowerInvariant()}::{objPath.Trim('/')}";

    public static IEnumerator ExtractSceneAssetCoroutine(string sceneName, string objPath, Action<GameObject?> onComplete)
    {
        var cacheKey = BuildCacheKey(sceneName, objPath);
        if (ExtractedTemplates.TryGetValue(cacheKey, out var cached) && cached != null)
        {
            onComplete(cached);
            yield break;
        }

        var waitCycles = 0;
        while (IsExtractingAnyScene && waitCycles++ < 1800) yield return null;

        if (ExtractedTemplates.TryGetValue(cacheKey, out cached) && cached != null)
        {
            onComplete(cached);
            yield break;
        }

        if (IsExtractingAnyScene)
        {
            PaleAutomatonPlugin.Log?.LogWarning($"[SceneRepacker] Gave up waiting to extract '{objPath}' from '{sceneName}' (another extraction still running).");
            onComplete(null);
            yield break;
        }

        IsExtractingAnyScene = true;
        CurrentExtractingSceneName = sceneName;

        GameObject? extracted = null;
        var inner = ExtractSceneAssetInner(sceneName, objPath, cacheKey, go => extracted = go);
        while (true)
        {
            object? step;
            try
            {
                if (!inner.MoveNext()) break;
                step = inner.Current;
            }
            catch (Exception ex)
            {
                PaleAutomatonPlugin.Log?.LogError($"[SceneRepacker] Extraction of '{objPath}' from '{sceneName}' threw: {ex}");
                break;
            }
            yield return step;
        }

        ExtractedSceneNames.Add(sceneName);
        CurrentExtractingSceneName = string.Empty;
        IsExtractingAnyScene = false;
        onComplete(extracted);
    }

    private static IEnumerator ExtractSceneAssetInner(string sceneName, string objPath, string cacheKey, Action<GameObject?> onComplete)
    {
        PaleAutomatonPlugin.Log?.LogInfo($"[SceneRepacker] Extracting '{objPath}' from scene '{sceneName}'...");

        try { EnsureAddressableKeysIndexed(); } catch { }

        var lowerScene = sceneName.ToLowerInvariant();
        var capitalScene = char.ToUpper(lowerScene[0]) + lowerScene.Substring(1);
        Scene extractedScene = default;
        var loadedViaSceneManager = false;
        AsyncOperationHandle<SceneInstance> pinnedSceneHandle = default;
        var hasPinnedSceneHandle = false;

        // Hold dependency bundles for this scene in memory before loading
        yield return HoldAddressablesDependencies("Scenes/" + capitalScene);
        yield return HoldAddressablesDependencies("Scenes/" + lowerScene);

        // ---- Step 1: Addressables ----
        var candidateKeys = new List<string>();
        if (CachedSceneAddressableKeys.TryGetValue(sceneName, out var indexedKey)) candidateKeys.Add(indexedKey);
        candidateKeys.Add("Scenes/" + capitalScene);
        candidateKeys.Add("Scenes/" + sceneName);
        candidateKeys.Add("Scenes/" + lowerScene);
        candidateKeys.Add(capitalScene);
        candidateKeys.Add(sceneName);
        candidateKeys.Add("Assets/Scenes/Scenes_Scenes/" + lowerScene + ".unity");
        candidateKeys.Add("Assets/Scenes/" + lowerScene + ".unity");

        foreach (var candKey in candidateKeys.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            AsyncOperationHandle<SceneInstance> scHandle = default;
            var scStarted = false;
            try
            {
                scHandle = Addressables.LoadSceneAsync((object)candKey, LoadSceneMode.Additive, false);
                scStarted = true;
            }
            catch (Exception loadEx)
            {
                PaleAutomatonPlugin.Log?.LogWarning($"[SceneRepacker] LoadSceneAsync('{candKey}') threw: {loadEx.Message}");
            }
            if (!scStarted) continue;

            var loadAttempts = 0;
            while (!scHandle.IsDone && loadAttempts++ < 600) yield return null;

            if (!scHandle.IsDone || scHandle.Status != AsyncOperationStatus.Succeeded)
            {
                continue;
            }

            var scene = scHandle.Result.Scene;
            if (!scene.IsValid())
            {
                continue;
            }

            var roots = GetRootsSafe(scene);
            if (roots.Length == 0)
            {
                AsyncOperation? activateOp = null;
                try { activateOp = scHandle.Result.ActivateAsync(); }
                catch { }
                if (activateOp != null)
                {
                    var activateWait = 0;
                    while (!activateOp.isDone && activateWait++ < 600) yield return null;
                }
                roots = GetRootsSafe(scHandle.Result.Scene);
                scene = scHandle.Result.Scene;
            }

            if (roots.Length > 0)
            {
                extractedScene = scene;
                pinnedSceneHandle = scHandle;
                hasPinnedSceneHandle = true;
                PaleAutomatonPlugin.Log?.LogInfo($"[SceneRepacker] Loaded scene '{sceneName}' via '{candKey}' (roots={roots.Length}).");
                break;
            }

            AsyncOperationHandle<SceneInstance> badUnload = default;
            var badUnloadStarted = false;
            try
            {
                badUnload = Addressables.UnloadSceneAsync(scHandle, true);
                badUnloadStarted = true;
            }
            catch { }
            if (badUnloadStarted)
            {
                var badWait = 0;
                while (!badUnload.IsDone && badWait++ < 100) yield return null;
            }
        }

        // ---- Step 2: AssetBundle fallback (only if Step 1 didn't find a scene) ----
        if (!extractedScene.IsValid())
        {
            AssetBundle? loadedSceneBundle = null;
            string? resolvedScenePath = null;

            if (!PinnedSceneBundleHandles.ContainsKey(lowerScene) &&
                CachedSceneBundleKeys.TryGetValue(lowerScene, out var bundleKey))
            {
                AsyncOperationHandle<IAssetBundleResource> bundleHandle = default;
                var startedBundleLoad = false;
                try
                {
                    bundleHandle = Addressables.LoadAssetAsync<IAssetBundleResource>(bundleKey);
                    startedBundleLoad = true;
                }
                catch { }

                if (startedBundleLoad)
                {
                    var attempts = 0;
                    while (!bundleHandle.IsDone && attempts++ < 600) yield return null;
                    if (bundleHandle.IsDone && bundleHandle.Result != null)
                    {
                        PinnedSceneBundleHandles[lowerScene] = bundleHandle;
                        try { loadedSceneBundle = bundleHandle.Result.GetAssetBundle(); } catch { }
                    }
                }
            }

            if (loadedSceneBundle == null)
            {
                try
                {
                    foreach (var b in AssetBundle.GetAllLoadedAssetBundles().ToList())
                    {
                        if (b != null && !string.IsNullOrEmpty(b.name) &&
                            b.name.IndexOf(lowerScene, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            loadedSceneBundle = b;
                            break;
                        }
                    }
                }
                catch { }
            }

            if (loadedSceneBundle != null)
            {
                try
                {
                    var paths = loadedSceneBundle.GetAllScenePaths();
                    if (paths != null && paths.Length > 0) resolvedScenePath = paths[0];
                }
                catch { }
            }

            if (!string.IsNullOrEmpty(resolvedScenePath))
            {
                AsyncOperation? asyncOp = null;
                try { asyncOp = SceneManager.LoadSceneAsync(resolvedScenePath, LoadSceneMode.Additive); }
                catch { }

                if (asyncOp != null)
                {
                    var attempts = 0;
                    while (!asyncOp.isDone && attempts++ < 300) yield return null;
                    extractedScene = FindLoadedScene(sceneName, resolvedScenePath);
                    loadedViaSceneManager = extractedScene.IsValid();
                }
            }
        }

        // ---- Step 3: clone the target (and pin all sprites/textures/materials!) ----
        GameObject? foundTemplate = null;
        if (extractedScene.IsValid())
        {
            try
            {
                var container = EnsureTemplateContainer();
                var targetGo = FindGameObjectInScene(extractedScene, objPath);
                if (targetGo != null)
                {
                    StripDeactivateComponents(targetGo);
                    PinAllAssetsOnHierarchy(targetGo);
                    if (lowerScene == "hang_17b")
                    {
                        Helpers.InitializeProjectileTemplatesFromBoss(null, targetGo);
                    }
                    var origActive = targetGo.activeSelf;
                    var origName = targetGo.name;
                    var origLocalPos = targetGo.transform.localPosition;
                    var origLocalRot = targetGo.transform.localRotation;
                    var origLocalScale = targetGo.transform.localScale;
                    var clone = Object.Instantiate(targetGo, container.transform, false);
                    clone.name = origName;
                    clone.transform.localPosition = origLocalPos;
                    clone.transform.localRotation = origLocalRot;
                    clone.transform.localScale = origLocalScale;
                    StripDeactivateComponents(clone);
                    PinAllAssetsOnHierarchy(clone);
                    clone.SetActive(origActive);
                    ExtractedTemplates[cacheKey] = clone;
                    foundTemplate = clone;
                    PaleAutomatonPlugin.Log?.LogInfo($"[SceneRepacker] Extracted & pinned '{objPath}' from scene '{sceneName}' (children={clone.transform.childCount})!");
                }
                else
                {
                    PaleAutomatonPlugin.Log?.LogError($"[SceneRepacker] Could not find '{objPath}' inside scene '{sceneName}'.");
                }
            }
            catch (Exception ex)
            {
                PaleAutomatonPlugin.Log?.LogError($"[SceneRepacker] Exception extracting '{objPath}' from '{sceneName}': {ex}");
            }
        }
        else
        {
            PaleAutomatonPlugin.Log?.LogError($"[SceneRepacker] Scene '{sceneName}' could not be loaded for extraction.");
        }

        // ---- Step 4: clean up extracted scene WITHOUT calling Addressables.UnloadSceneAsync ----
        if (extractedScene.IsValid())
        {
            if (hasPinnedSceneHandle)
            {
                PinnedSceneBundleHandles[lowerScene + "_scene"] = pinnedSceneHandle;
                foreach (var root in GetRootsSafe(extractedScene))
                {
                    if (root == null) continue;
                    try
                    {
                        root.SetActive(false);
                        Object.Destroy(root);
                    }
                    catch { }
                }
                yield return null;
                AsyncOperation? emptyUnload = null;
                try { emptyUnload = SceneManager.UnloadSceneAsync(extractedScene); }
                catch { }
                if (emptyUnload != null)
                {
                    var emptyWait = 0;
                    while (!emptyUnload.isDone && emptyWait++ < 300) yield return null;
                }
            }
            else if (loadedViaSceneManager)
            {
                AsyncOperation? unloadOp = null;
                try { unloadOp = SceneManager.UnloadSceneAsync(extractedScene); }
                catch { }

                if (unloadOp != null)
                {
                    var attempts = 0;
                    while (!unloadOp.isDone && attempts++ < 300) yield return null;
                }
            }
        }

        onComplete(foundTemplate);
    }

    private static GameObject[] GetRootsSafe(Scene scene)
    {
        try { return scene.IsValid() ? scene.GetRootGameObjects() : Array.Empty<GameObject>(); }
        catch { return Array.Empty<GameObject>(); }
    }

    private static Scene FindLoadedScene(string sceneName, string? scenePath)
    {
        if (!string.IsNullOrEmpty(scenePath))
        {
            var byPath = SceneManager.GetSceneByPath(scenePath);
            if (byPath.IsValid()) return byPath;
        }
        for (var i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            var s = SceneManager.GetSceneAt(i);
            if (s.IsValid() &&
                (string.Equals(s.name, sceneName, StringComparison.OrdinalIgnoreCase) ||
                 (!string.IsNullOrEmpty(s.path) && s.path.IndexOf(sceneName, StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                return s;
            }
        }
        return default;
    }

    private static GameObject? FindGameObjectInScene(Scene scene, string objPath)
    {
        var cleanPath = objPath.Trim('/');
        var parts = cleanPath.Split('/');
        var roots = scene.GetRootGameObjects();

        foreach (var root in roots)
        {
            if (root == null) continue;
            if (string.Equals(root.name, parts[0], StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length == 1) return root;
                var current = root.transform;
                for (var i = 1; i < parts.Length && current != null; i++)
                {
                    current = FindChildCaseInsensitive(current, parts[i]);
                }
                if (current != null) return current.gameObject;
            }
        }

        foreach (var root in roots)
        {
            if (root == null) continue;
            var firstMatch = FindTransformRecursive(root.transform, parts[0]);
            if (firstMatch != null)
            {
                var current = firstMatch;
                for (var i = 1; i < parts.Length && current != null; i++)
                {
                    current = FindChildCaseInsensitive(current, parts[i]);
                }
                if (current != null) return current.gameObject;
            }
        }

        var leafName = parts[parts.Length - 1];
        foreach (var root in roots)
        {
            if (root == null) continue;
            var match = FindTransformRecursive(root.transform, leafName);
            if (match != null) return match.gameObject;
        }

        return null;
    }

    private static Transform? FindChildCaseInsensitive(Transform parent, string name)
    {
        var exact = parent.Find(name);
        if (exact != null) return exact;
        for (var i = 0; i < parent.childCount; i++)
        {
            var c = parent.GetChild(i);
            if (string.Equals(c.name, name, StringComparison.OrdinalIgnoreCase))
                return c;
        }
        return null;
    }

    private static Transform? FindTransformRecursive(Transform current, string targetName)
    {
        if (string.Equals(current.name, targetName, StringComparison.OrdinalIgnoreCase))
            return current;
        for (var i = 0; i < current.childCount; i++)
        {
            var found = FindTransformRecursive(current.GetChild(i), targetName);
            if (found != null) return found;
        }
        return null;
    }

    private sealed class AndroidSceneAssetLocator : IResourceLocator
    {
        public string LocatorId => LocatorIdString;

        public IEnumerable<object> Keys => Array.Empty<object>();

        public IEnumerable<IResourceLocation> AllLocations => Array.Empty<IResourceLocation>();

        public bool Locate(object key, Type type, out IList<IResourceLocation> locations)
        {
            if (key is string keyStr && TryParseSceneAssetKey(keyStr, out _, out _))
            {
                var locType = type != null && type != typeof(object) ? type : typeof(GameObject);
                var loc = new ResourceLocationBase(keyStr, keyStr, ProviderIdString, locType);
                locations = new List<IResourceLocation>(1) { loc };
                return true;
            }

            locations = null!;
            return false;
        }
    }

    private sealed class AndroidSceneAssetProvider : ResourceProviderBase
    {
        public override string ProviderId => ProviderIdString;

        public override bool CanProvide(Type t, IResourceLocation location)
        {
            return location != null && location.ProviderId == ProviderIdString;
        }

        public override Type GetDefaultType(IResourceLocation location) => typeof(GameObject);

        public override void Provide(ProvideHandle provideHandle)
        {
            var key = provideHandle.Location?.PrimaryKey ?? provideHandle.Location?.InternalId ?? string.Empty;
            if (!TryParseSceneAssetKey(key, out var sceneName, out var objPath))
            {
                provideHandle.Complete<GameObject>(null!, false, new ArgumentException($"Invalid scene asset key: {key}"));
                return;
            }

            var cacheKey = BuildCacheKey(sceneName, objPath);
            if (ExtractedTemplates.TryGetValue(cacheKey, out var cached) && cached != null)
            {
                provideHandle.Complete(cached, true, null);
                return;
            }

            if (PaleAutomatonPlugin.Instance != null)
            {
                PaleAutomatonPlugin.Instance.StartCoroutine(ProvideRoutine(provideHandle, sceneName, objPath));
            }
            else
            {
                provideHandle.Complete<GameObject>(null!, false, new InvalidOperationException("PaleAutomatonPlugin.Instance is null"));
            }
        }

        private static IEnumerator ProvideRoutine(ProvideHandle provideHandle, string sceneName, string objPath)
        {
            GameObject? result = null;
            yield return ExtractSceneAssetCoroutine(sceneName, objPath, go => result = go);
            provideHandle.Complete(result!, result != null,
                result != null ? null : new Exception($"Failed to extract '{objPath}' from scene '{sceneName}'"));
        }

        public override void Release(IResourceLocation location, object asset)
        {
            // Keep extracted templates cached in _templateContainer across retries
        }
    }
}
