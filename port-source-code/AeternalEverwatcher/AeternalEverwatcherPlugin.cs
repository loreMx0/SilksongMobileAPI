using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using GlobalEnums;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using Silksong.FsmUtil;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace AeternalEverwatcher;

[BepInPlugin(Id, Name, Version)]
public partial class AeternalEverwatcherPlugin : BaseUnityPlugin
{
    public const string Id = "io.github.astrum-nova.aeternaleverwatcher";
    public const string Name = "AeternalEverwatcher";
    public const string Version = "1.3.4";

    private static bool _coral39InitializedThisLoad;

    private sealed class PersistentRunner : MonoBehaviour
    {
        private float _nextScenePollTime;

        private void Update()
        {
            if (Time.unscaledTime < _nextScenePollTime) return;
            _nextScenePollTime = Time.unscaledTime + 0.25f;
            try
            {
                bool inCoral39 = IsCoral39SceneLoaded();
                if (!inCoral39)
                {
                    _coral39InitializedThisLoad = false;
                    return;
                }
                if (!_coral39InitializedThisLoad && !inDesperationPhase && (!foundWatcher || controlFsm == null || transform == null))
                {
                    _coral39InitializedThisLoad = true;
                    OnCoral39Detected("PersistentRunner.Update");
                }
            }
            catch { }
        }

        private void LateUpdate()
        {
            if (!foundWatcher || transform == null || healthManager == null || healthManager.hp <= 0)
                return;
            try
            {
                if (!Settings.NORMAL_COMBAT)
                {
                    healthManager.invincible = true;
                    healthManager.invincibleFromDirection = 0;
                }
                if (HasRecentParryProtection(0.65f))
                {
                    Pools.SetAllActiveSandDamagersEnabled(false);
                    if (HeroController.instance != null)
                    {
                        HeroController.instance.StartInvulnerable(0.35f);
                        HeroController.instance.invulnerableDuration = 0.35f;
                    }
                }
                string st = controlFsm != null ? (controlFsm.ActiveStateName ?? "") : "";
                if (string.IsNullOrEmpty(st) || st == "Init" || st == "Sleep" || st == "Wake Antic" || st == "Wake Roar 1" || st == "Wake Roar 2")
                    return;

                Vector3 pos = transform.position;
                if (Mathf.Abs(pos.x) < 0.01f && Mathf.Abs(pos.y) < 0.01f)
                    return;

                bool isDigging = StateData.undergroundStates.Contains(st);
                float minY = isDigging ? -2.5f : 3.0f;
                float maxY = 44f;
                float minX = 1.5f;
                float maxX = 169.5f;

                if (pos.x < minX || pos.x > maxX || pos.y < minY || pos.y > maxY)
                {
                    float clampedX = Mathf.Clamp(pos.x, minX + 1.5f, maxX - 1.5f);
                    float clampedY = Mathf.Clamp(pos.y, isDigging ? 0f : 6.8f, maxY - 2f);
                    transform.position = new Vector3(clampedX, clampedY, pos.z);
                    var rb = transform.GetComponent<Rigidbody2D>();
                    if (rb != null)
                    {
                        Vector2 v = rb.velocity;
                        if ((pos.x < minX && v.x < 0f) || (pos.x > maxX && v.x > 0f)) v.x = 0f;
                        if ((pos.y < minY && v.y < 0f) || (pos.y > maxY && v.y > 0f)) v.y = 0f;
                        rb.velocity = v;
                    }
                    Log?.LogWarning($"[AeternalEverwatcher][DIAG] Clamped out-of-bounds boss position ({pos.x:F1}, {pos.y:F1}) -> ({clampedX:F1}, {clampedY:F1}) in state '{st}'");
                }
            }
            catch { }
        }
    }

    private static ManualLogSource? _logger;
    internal static ManualLogSource? Log => _logger;
    public static void log(string msg) => _logger?.LogInfo(msg);

    public static AeternalEverwatcherPlugin Instance { get; private set; } = null!;
    private static GameObject? _runnerGo;
    private static PersistentRunner? _runner;

    public static bool PHASE_2;
    public static bool PHASE_3;
    public static int parryCounter;
    public static PlayMakerFSM controlFsm = null!;
    public static HealthManager healthManager = null!;
    public new static Transform transform = null!;
    public static DamageHero damageHeroComponent = null!;
    public static bool foundWatcher;
    private static bool didSlashCombo1;
    public static bool fiveSLash;
    private static bool fiveSLashedOnce;
    public static bool pcrSlamming;
    public static bool eigongAirDashing;
    public static bool quadSlashing;
    public static bool tookDamage;
    public static bool inDesperationPhase;
    public static Delegate? savedOnDeathDelegate;
    public static GameManager.SceneLoadInfo? deferredTransitionInfo;
    public static float lastParryUnscaledTime = -10f;
    public static float lastParryGameTime = -10f;

    public static bool HasRecentParryProtection(float windowSeconds = 0.65f)
    {
        return (Time.unscaledTime - lastParryUnscaledTime) <= windowSeconds ||
               (Time.time - lastParryGameTime) <= windowSeconds;
    }
    private static bool sandburstOutSetup;
    private static bool _damageEventHookedOnHero;

    private static void EnsureRunner()
    {
        if (_runnerGo != null && _runner != null) return;
        _runnerGo = new GameObject("AeternalEverwatcher_PersistentRunner");
        Object.DontDestroyOnLoad(_runnerGo);
        _runner = _runnerGo.AddComponent<PersistentRunner>();
    }

    // Shadow MonoBehaviour.StartCoroutine so all Instance.StartCoroutine(...) calls run on the live persistent runner
    // (BepInEx on Android HybridCLR destroys the temporary Chainloader Manager GameObject after Awake).
    public new Coroutine StartCoroutine(IEnumerator routine)
    {
        EnsureRunner();
        return ((MonoBehaviour)_runner!).StartCoroutine(routine);
    }

    private void Awake()
    {
        Instance = this;
        _logger = base.Logger;
        _logger.LogInfo($"Plugin {Name} ({Id}) v{Version} has loaded on Android HybridCLR!");

        try
        {
            Settings.SetupSettings(base.Config);
            EnsureRunner();
            // Apply Harmony patches and hook SceneManager.sceneLoaded BEFORE any external asset calls
            // (and never touch AssetHelper.ManagedAsset inside Awake, since AeternalEverwatcher loads #1 alphabetically before AssetHelper #2!).
            PatchesLikeFromEldenRing.ApplyPatches();
            SceneManager.sceneLoaded += OnSceneLoaded;
            StartCoroutine(BackgroundAssetWarmupRoutine());

            _logger.LogInfo("[AeternalEverwatcher][DIAG] v1.5.2 active (Menu_Title Warmup + Pinned Scene Handle Spikes + Song Knight Projectile + Mutually Exclusive Parry/Normal Damage).");
        }
        catch (Exception ex)
        {
            _logger.LogError($"[AeternalEverwatcher] Awake error: {ex}");
        }
    }

    private void OnDestroy()
    {
        // Do NOT unpatch Harmony when BepInEx's ephemeral Manager GameObject is destroyed on Android.
    }

    private static IEnumerator BackgroundAssetWarmupRoutine()
    {
        // Wait until Pre_Menu_Intro and Pre_Menu_Loader have finished and Menu_Title is active
        while (true)
        {
            Scene active = SceneManager.GetActiveScene();
            string scName = active.name ?? string.Empty;
            if (active.IsValid() && active.isLoaded && !string.IsNullOrEmpty(scName) &&
                !string.Equals(scName, "Pre_Menu_Intro", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(scName, "Pre_Menu_Loader", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(scName, "Initial_Scene", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }
            yield return null;
        }
        float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 0.6f)
        {
            yield return null;
        }

        CustomBehaviour.InitManagedAssets();
        BossTitlePatch.InjectIntoLanguageSheets();
        yield return CustomBehaviour.WarmupExternalAssetsRoutine();
    }

    private static bool IsCoral39SceneLoaded()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s.IsValid() && s.isLoaded && string.Equals(s.name, "Coral_39", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        try
        {
            if (CustomBehaviour.IsExtractingAnyScene &&
                string.Equals(scene.name, CustomBehaviour.CurrentExtractingSceneName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (mode == LoadSceneMode.Additive && !string.Equals(scene.name, "Coral_39", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            foundWatcher = false;
            inDesperationPhase = false;
            savedOnDeathDelegate = null;
            deferredTransitionInfo = null;
            Helpers.ClearStateCallbacks();

            if (!string.Equals(scene.name, "Coral_39", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _coral39InitializedThisLoad = true;
            OnCoral39Detected("SceneManager.sceneLoaded");
        }
        catch (Exception ex)
        {
            Log?.LogError($"[AeternalEverwatcher] OnSceneLoaded error: {ex}");
        }
    }

    internal static void OnCoral39Detected(string triggerSource)
    {
        try
        {
            if (foundWatcher && controlFsm != null && transform != null)
            {
                return;
            }
            // Ensure Harmony patches are always active even if Awake was interrupted for any reason
            PatchesLikeFromEldenRing.ApplyPatches();
            Log?.LogInfo($"[AeternalEverwatcher][DIAG] Entered Coral_39 (via {triggerSource}) — initializing Aeternal Everwatcher!");
            BossTitlePatch.InjectIntoLanguageSheets();

            if (Settings.DISABLE_WIND_EFFECTS)
            {
                GameObject? windGo = Helpers.FindSceneObject("wind_effects");
                if (windGo != null) windGo.SetActive(false);
            }

            if (PlayerData.instance != null)
            {
                PlayerData.instance.wokeGreyWarrior = false;
                PlayerData.instance.defeatedGreyWarrior = false;
            }

            PlayMakerFSM[] allFsms = Object.FindObjectsByType<PlayMakerFSM>(FindObjectsSortMode.None);
            if (allFsms != null)
            {
                foreach (PlayMakerFSM fsm in allFsms)
                {
                    if (fsm == null || !string.Equals(fsm.name, "Coral Warrior Grey", StringComparison.Ordinal))
                        continue;

                    switch (fsm.FsmName)
                    {
                        case "Stun Control":
                            Object.Destroy(fsm);
                            break;
                        case "Control":
                            controlFsm = fsm;
                            healthManager = fsm.GetComponent<HealthManager>();
                            if (healthManager != null)
                            {
                                healthManager.invincible = !Settings.NORMAL_COMBAT;
                                healthManager.invincibleFromDirection = 0;
                                if (!Settings.NORMAL_COMBAT)
                                {
                                    healthManager.hp = 5000;
                                    Helpers.SetInitialHpSafe(healthManager, 5000);
                                    healthManager.TookDamage += () =>
                                    {
                                        if (!Settings.NORMAL_COMBAT && (parryCounter < Settings.END_FIGHT_QUOTA || !PHASE_2 || !PHASE_3))
                                        {
                                            healthManager.HealToMax();
                                            if (healthManager.hp < 5000) healthManager.hp = 5000;
                                        }
                                    };
                                }
                                else
                                {
                                    healthManager.hp = Settings.NORMAL_HP;
                                    Helpers.SetInitialHpSafe(healthManager, Settings.NORMAL_HP);
                                }
                                if (healthManager.recoil != null)
                                {
                                    healthManager.recoil.enabled = false;
                                }
                            }

                            transform = fsm.gameObject.transform;
                            Transform? bodyDamagerTf = transform.Find("Body Damager");
                            if (bodyDamagerTf != null)
                            {
                                damageHeroComponent = bodyDamagerTf.GetComponent<DamageHero>();
                            }

                            tk2dSprite? watcherSprite = transform.gameObject.GetComponentInChildren<tk2dSprite>();
                            if (watcherSprite != null)
                            {
                                watcherSprite.renderLayer = 200;
                            }

                            if (HeroController.instance != null)
                            {
                                tk2dSprite[] heroSprites = HeroController.instance.GetComponentsInChildren<tk2dSprite>(true);
                                if (heroSprites != null)
                                {
                                    foreach (tk2dSprite hs in heroSprites)
                                    {
                                        if (hs != null) hs.renderLayer = 500;
                                    }
                                }
                            }
                            foundWatcher = true;
                            break;
                    }
                }
            }

            if (!foundWatcher || controlFsm == null)
            {
                Log?.LogWarning("[AeternalEverwatcher] 'Coral Warrior Grey' Control FSM not found on initial scan; starting delayed search...");
                Instance.StartCoroutine(DelayedFindWatcherRoutine());
                return;
            }

            FinishWatcherSceneInit();
        }
        catch (Exception ex)
        {
            Log?.LogError($"[AeternalEverwatcher] OnSceneLoaded error: {ex}");
        }
    }

    private static IEnumerator DelayedFindWatcherRoutine()
    {
        for (int i = 0; i < 60 && !foundWatcher; i++)
        {
            yield return null;
            PlayMakerFSM[] allFsms = Object.FindObjectsByType<PlayMakerFSM>(FindObjectsSortMode.None);
            if (allFsms == null) continue;
            foreach (PlayMakerFSM fsm in allFsms)
            {
                if (fsm == null || !string.Equals(fsm.name, "Coral Warrior Grey", StringComparison.Ordinal))
                    continue;
                if (fsm.FsmName == "Stun Control")
                {
                    Object.Destroy(fsm);
                }
                else if (fsm.FsmName == "Control")
                {
                    controlFsm = fsm;
                    healthManager = fsm.GetComponent<HealthManager>();
                    if (healthManager != null)
                    {
                        healthManager.invincible = !Settings.NORMAL_COMBAT;
                        healthManager.invincibleFromDirection = 0;
                    }
                    transform = fsm.gameObject.transform;
                    damageHeroComponent = transform.Find("Body Damager")?.GetComponent<DamageHero>()!;
                    foundWatcher = true;
                }
            }
        }
        if (foundWatcher && controlFsm != null)
        {
            FinishWatcherSceneInit();
        }
    }

    private static void FinishWatcherSceneInit()
    {
        if (HeroController.instance != null && !_damageEventHookedOnHero)
        {
            _damageEventHookedOnHero = true;
            HeroController.instance.OnTakenDamage += () =>
            {
                if (!foundWatcher) return;
                tookDamage = true;
                if (!Settings.ON_DAMAGE_FREEZE) return;
                if (Settings.PARRY_TIME_FREEZE >= 0 && Settings.PARRY_TIME_FREEZE <= 0.261f)
                    Instance.StartCoroutine(GameManager.instance.FreezeMoment(0.01f, Settings.PARRY_TIME_FREEZE - 0.11f, 0.1f, 0f));
                else
                    GameManager.instance.FreezeMoment(FreezeMomentTypes.NailClashEffect);
            };
        }

        PHASE_2 = false;
        PHASE_3 = false;
        parryCounter = 0;
        didSlashCombo1 = false;
        fiveSLash = false;
        fiveSLashedOnce = false;
        pcrSlamming = false;
        eigongAirDashing = false;
        quadSlashing = false;
        inDesperationPhase = false;
        savedOnDeathDelegate = null;
        deferredTransitionInfo = null;
        sandburstOutSetup = false;
        CustomBehaviour.ResetArenaBordersState();
        ResetFlags();
        Pools.Clear();

        SetupWatcher();
        Instance.StartCoroutine(EnforceWatcherHpAgainstPantheonRoutine());
        Instance.StartCoroutine(CustomBehaviour.EnsureCombatAssetsAndBordersReadyRoutine());
    }

    // Prevents Pantheon of Pharloom's post-load coroutine ("Scaled HP for ... (HealthManager)")
    // from overriding Aeternal Everwatcher's HP!
    private static IEnumerator EnforceWatcherHpAgainstPantheonRoutine()
    {
        int targetHp = Settings.NORMAL_COMBAT ? Settings.NORMAL_HP : 5000;
        float start = Time.realtimeSinceStartup;
        while (foundWatcher && healthManager != null && Time.realtimeSinceStartup - start < 4.5f)
        {
            string st = controlFsm != null ? (controlFsm.ActiveStateName ?? "") : "";
            bool stillWaking = st == "Sleep" || st == "Wake Antic" || st == "Wake Roar 1" || st == "Wake Roar 2" || st == "Init Idle" || string.IsNullOrEmpty(st);
            if (!Settings.NORMAL_COMBAT)
            {
                healthManager.invincible = true;
                healthManager.invincibleFromDirection = 0;
                if (healthManager.hp != 5000)
                {
                    healthManager.hp = 5000;
                    Helpers.SetInitialHpSafe(healthManager, 5000);
                }
            }
            else if (stillWaking && healthManager.hp != targetHp)
            {
                Log?.LogInfo($"[AeternalEverwatcher] Restoring Normal Combat HP from Pantheon override ({healthManager.hp} -> {targetHp})");
                healthManager.hp = targetHp;
                Helpers.SetInitialHpSafe(healthManager, targetHp);
            }
            yield return null;
        }
    }

    public static void ResetFlags()
    {
        didSlashCombo1 = false;
        fiveSLash = false;
        fiveSLashedOnce = false;
        eigongAirDashing = false;
        tookDamage = false;
    }

    private static bool Phase2ConditionParryOnly() =>
        parryCounter >= Settings.PHASE_2_QUOTA && !PHASE_2 &&
        CustomBehaviour.groundWave != null && CustomBehaviour.pcrBurst != null &&
        CustomBehaviour.sandburst != null && CustomBehaviour.sandburstSmall != null;

    private static bool Phase2ConditionNormal() =>
        healthManager != null && healthManager.hp <= Settings.NORMAL_PHASE_2_QUOTA && !PHASE_2 &&
        CustomBehaviour.groundWave != null && CustomBehaviour.pcrBurst != null &&
        CustomBehaviour.sandburst != null && CustomBehaviour.sandburstSmall != null;

    private static bool Phase3ConditionParryOnly() =>
        parryCounter >= Settings.PHASE_3_QUOTA && !PHASE_3 && PHASE_2;

    private static bool Phase3ConditionNormal() =>
        healthManager != null && healthManager.hp <= Settings.NORMAL_PHASE_3_QUOTA && !PHASE_3 && PHASE_2;

    private static bool PhaseCheck()
    {
        if (fiveSLash || eigongAirDashing || pcrSlamming || quadSlashing) return false;
        Helpers.EnsureSandEffectsInitialized();
        if (Settings.NORMAL_COMBAT ? Phase2ConditionNormal() : Phase2ConditionParryOnly())
        {
            parryCounter = Settings.PHASE_2_QUOTA;
            ResetFlags();
            PHASE_2 = true;
            Log?.LogInfo("[AeternalEverwatcher] Entering PHASE 2!");
            controlFsm.SetState("Stun Start");
            Pools.PrewarmTelegraps();
            return true;
        }
        if (Settings.NORMAL_COMBAT ? !Phase3ConditionNormal() : !Phase3ConditionParryOnly()) return false;
        parryCounter = Settings.PHASE_3_QUOTA;
        ResetFlags();
        PHASE_3 = true;
        Log?.LogInfo("[AeternalEverwatcher] Entering PHASE 3!");
        controlFsm.SetState("Stun Start");
        return true;
    }

    private static void SetupWatcher()
    {
        // Force PlayMaker to deserialize and lock all states on controlFsm so LoadActions() never wipes our custom actions!
        controlFsm.EnsureFsmLoaded();

        if (healthManager != null)
        {
            healthManager.invincible = !Settings.NORMAL_COMBAT;
            healthManager.invincibleFromDirection = 0;
        }

        // Pre-initialize sandburst, groundWave, pcrBurst, sandTelegraph, and sandburstSmall immediately
        // so "Very Far", "Uppercut Antic Q", and Phase 2 checks NEVER encounter null sand prefabs!
        Helpers.EnsureSandEffectsInitialized();

        //* Initialization
        var sleepRegion = controlFsm.GetFirstActionOfType<CheckHeroPerformanceRegion>("Sleep");
        if (sleepRegion != null)
        {
            sleepRegion.MinReactDelay = 1f;
            sleepRegion.MaxReactDelay = 1f;
        }
        bool sleepShiftDone = false;
        void ApplySleepShiftOnce()
        {
            if (sleepShiftDone || transform == null) return;
            sleepShiftDone = true;
            Vector3 oldPos = transform.position;
            transform.position = oldPos with { x = oldPos.x + 15f };
            Log?.LogInfo($"[AeternalEverwatcher][DIAG] Shifted Coral Warrior Grey sleep position: {oldPos.x:F2} -> {transform.position.x:F2} (activeState='{controlFsm?.ActiveStateName}')");
        }
        controlFsm.GetState("Sleep").AddCustomMethod(ApplySleepShiftOnce);
        if (controlFsm.ActiveStateName == "Sleep" || controlFsm.ActiveStateName == "Init" || string.IsNullOrEmpty(controlFsm.ActiveStateName))
        {
            ApplySleepShiftOnce();
        }
        controlFsm.GetState("Wake Roar 2").AddCustomMethod(() =>
        {
            // Re-enforce HP after Pantheon of Pharloom's scene startup scaling
            if (healthManager != null)
            {
                healthManager.invincible = !Settings.NORMAL_COMBAT;
                healthManager.invincibleFromDirection = 0;
                int desiredHp = Settings.NORMAL_COMBAT ? Settings.NORMAL_HP : 5000;
                if (!PHASE_2 && !PHASE_3 && healthManager.hp < desiredHp)
                {
                    healthManager.hp = desiredHp;
                    Helpers.SetInitialHpSafe(healthManager, desiredHp);
                }
            }
            if (sandburstOutSetup) return;
            try { controlFsm.RemoveActionsOfType<DisplayBossTitle>("Wake Roar 2"); } catch { }
            var actGo = controlFsm.GetFirstActionOfType<ActivateGameObject>("Wake Roar 2")?.gameObject?.GameObject?.Value;
            if (actGo != null)
            {
                Helpers.SandColorSetup(actGo, "sandburstOut");
            }
            sandburstOutSetup = true;
        });
        // Immediately apply terrain extension in SetupWatcher() (ArenaBorders(true) runs right after asset warmup in EnsureCombatAssetsAndBordersReadyRoutine)
        Helpers.ModifyTerrain();

        controlFsm.GetState("Wake Antic").AddCustomMethod(() =>
        {
            Instance.StartCoroutine(CustomBehaviour.ArenaBorders(true));
            Helpers.ModifyTerrain();
        });
        controlFsm.GetState("Stun Recover").AddCustomMethod(() =>
        {
            Instance.StartCoroutine(CustomBehaviour.SpawnGroundWave());
            if (damageHeroComponent != null) damageHeroComponent.enabled = false;
        });
        var stunLandAct = controlFsm.GetLastActionOfType<ActivateGameObject>("Stun Land");
        if (stunLandAct != null) stunLandAct.activate = false;

        var stunnedState = controlFsm.GetState("Stunned");
        if (stunnedState != null)
        {
            stunnedState.EnsureStateLoaded();
            var jitter = new ObjectJitter
            {
                gameObject = new FsmOwnerDefault
                {
                    ownerOption = OwnerDefaultOption.UseOwner,
                    OwnerOption = OwnerDefaultOption.UseOwner,
                    gameObject = transform.gameObject,
                    GameObject = transform.gameObject
                },
                x = 0.2f,
                y = 0.2f,
                z = 0f,
                allowMovement = false,
                limitFps = 30f,
            };
            // Register StunSpears BEFORE ObjectJitter because ObjectJitter runs every frame without calling Finish()!
            stunnedState.AddCustomMethod(() =>
            {
                Log?.LogInfo($"[AeternalEverwatcher] Stunned state entered (PHASE_2={PHASE_2}, PHASE_3={PHASE_3}) -> spawning StunSpears!");
                Instance.StartCoroutine(CustomBehaviour.StunSpears());
            });
            stunnedState.AddAction(jitter);
            try { jitter.Init(stunnedState); } catch { }
        }

        var roarEmitter = controlFsm.GetFirstActionOfType<StartRoarEmitter>("Wake Roar 2");
        if (roarEmitter != null) roarEmitter.stunHero = false;
        var wakeRoarWait = controlFsm.GetFirstActionOfType<Wait>("Wake Roar 2");
        if (wakeRoarWait != null) wakeRoarWait.time = 0.5f;
        var emergeWait = controlFsm.GetFirstActionOfType<Wait>("Emerge Pause");
        if (emergeWait != null) emergeWait.time = 0f;

        //* Neutral
        var initIdleWait = controlFsm.GetFirstActionOfType<Wait>("Init Idle");
        if (initIdleWait != null) initIdleWait.time = 0.3f;
        var idleWait = controlFsm.GetFirstActionOfType<Wait>("Idle");
        if (idleWait != null) idleWait.time = 0f;

        controlFsm.GetState("Very Far").AddCustomMethod(() =>
        {
            if (quadSlashing || pcrSlamming || eigongAirDashing || fiveSLash) return;
            Instance.StartCoroutine(CustomBehaviour.SpawnGroundWave());
        });
        var rangeOutWait = controlFsm.GetFirstActionOfType<Wait>("Range Out Pause");
        if (rangeOutWait != null) rangeOutWait.time = 0f;

        //* Slash Combo
        var faceComboQ = controlFsm.GetFirstActionOfType<FaceObjectV2>("Slash Combo Antic Q");
        if (faceComboQ != null) faceComboQ.everyFrame = true;
        controlFsm.GetState("Slash Combo Antic Q").AddCustomMethod(() =>
        {
            if (PhaseCheck()) return;
            Instance.StartCoroutine(Helpers.FinishStateEarly("FINISHED", 0.45f));
            var vel = controlFsm.GetFirstActionOfType<SetVelocityByScale>("Slash Combo 1");
            if (vel != null) vel.speed = fiveSLash ? 0f : Helpers.GetPosDiffSpeed() * -1f;
        });

        var faceCombo = controlFsm.GetFirstActionOfType<FaceObjectV2>("Slash Combo Antic");
        if (faceCombo != null) faceCombo.everyFrame = true;
        controlFsm.GetState("Slash Combo Antic").AddCustomMethod(() =>
        {
            if (!quadSlashing && PhaseCheck()) return;
            Instance.StartCoroutine(Helpers.FinishStateEarly("FINISHED", 0.55f));
            var vel = controlFsm.GetFirstActionOfType<SetVelocityByScale>("Slash Combo 1");
            if (vel != null) vel.speed = fiveSLash ? 0f : Helpers.GetPosDiffSpeed() * -1f;
        });

        controlFsm.GetState("Slash Combo 1").AddCustomMethod(() =>
        {
            if (PHASE_2 && !fiveSLash && !quadSlashing) didSlashCombo1 = true;
        });
        controlFsm.GetState("Slash Combo 3").AddCustomMethod(() =>
        {
            if (PHASE_2 && !eigongAirDashing && !quadSlashing)
                Instance.StartCoroutine(CustomBehaviour.SpawnSkProjectile());
        });
        controlFsm.GetState("Slash Combo 4").AddCustomMethod(() =>
        {
            var vel5 = controlFsm.GetFirstActionOfType<SetVelocityByScale>("Slash Combo 5");
            if (vel5 != null) vel5.speed = Helpers.GetPosDiffSpeed() * (fiveSLash ? -1f : 1f);
        });
        controlFsm.GetState("Slash Combo 5").AddCustomMethod(() =>
        {
            transform.FlipLocalScale(x: !fiveSLash && !quadSlashing);
        });
        controlFsm.GetState("Slash Combo 7").AddCustomMethod(() =>
        {
            if (PHASE_3)
            {
                if (fiveSLash && !pcrSlamming && !eigongAirDashing)
                {
                    if (!fiveSLashedOnce)
                    {
                        Instance.StartCoroutine(CustomBehaviour.Teleport(
                            HeroController.instance.transform.position.x + 3.5f * transform.localScale.x * -1f,
                            transform.position.y,
                            "Slash Combo Antic Q"));
                        fiveSLashedOnce = true;
                    }
                    else
                    {
                        Instance.StartCoroutine(CustomBehaviour.Teleport(
                            HeroController.instance.transform.position.x + 5f * transform.localScale.x,
                            transform.position.y,
                            "Slash Combo 8"));
                        fiveSLashedOnce = false;
                    }
                }
            }
            if (PHASE_2 && !eigongAirDashing && !quadSlashing)
                Instance.StartCoroutine(CustomBehaviour.SpawnSkProjectile());
            if (didSlashCombo1)
                Instance.StartCoroutine(CustomBehaviour.SandTelegraph("slam"));
        });
        controlFsm.GetState("Switchup 2").AddCustomMethod(() =>
        {
            var vel9 = controlFsm.GetFirstActionOfType<SetVelocityByScale>("Slash Combo 9");
            if (vel9 != null) vel9.speed = Helpers.GetPosDiffSpeed() * -0.5f;
        });
        controlFsm.GetState("Slash Combo 11").AddCustomMethod(() =>
        {
            Helpers.EnsureSandEffectsInitialized();
            if (PHASE_2 && didSlashCombo1)
            {
                Instance.StartCoroutine(CustomBehaviour.SpawnSandWave(transform.localScale.x > 0f, transform.localScale.x < 0f));
            }
            ResetFlags();
        });
        controlFsm.GetState("Slash Combo 13").AddCustomMethod(() =>
        {
            controlFsm.SetState("Range Check");
        });

        //* F Slash Branch
        controlFsm.GetState("F Slash Antic").AddCustomMethod(() =>
        {
            if (!quadSlashing && PhaseCheck()) return;
            var fSlash2Vel = controlFsm.GetFirstActionOfType<SetVelocityByScale>("F Slash 2");
            if (fSlash2Vel != null)
            {
                fSlash2Vel.ySpeed = eigongAirDashing ? -50f : 0f;
                fSlash2Vel.speed = Helpers.GetPosDiffSpeed() * -0.60f * (eigongAirDashing ? 0.75f : 1f) * (quadSlashing ? 0f : 1f);
            }
            if (eigongAirDashing || quadSlashing || !PHASE_2) return;
            var num = Random.Range(0, 3);
            if (num == 0) Instance.StartCoroutine(CustomBehaviour.QuadWindSlash());
            else if (num == 1) Instance.StartCoroutine(CustomBehaviour.SpawnGroundWave());
        });
        controlFsm.GetState("F Slash Recover").AddCustomMethod(() =>
        {
            if (PHASE_2 && !eigongAirDashing && !quadSlashing)
                Instance.StartCoroutine(CustomBehaviour.SpawnSkProjectile());
            else if (PHASE_3 && eigongAirDashing)
                controlFsm.SetState("F Slash Antic");
            if (quadSlashing)
                controlFsm.SetState("Init Idle");
        });

        //* Jump Slash / Dash
        controlFsm.GetState("Dash To Jump").AddCustomMethod(() => controlFsm.SetState("Jump Slash Antic"));
        controlFsm.GetState("Dash To Antic").AddCustomMethod(() => controlFsm.SetState("Jump Slash Antic"));
        controlFsm.GetState("Jump Slash Antic").AddCustomMethod(() =>
        {
            if (quadSlashing) controlFsm.Fsm.ManualUpdate = true;
            else controlFsm.SetState("F Slash Antic");
        });
        var jumpLaunchVel = controlFsm.GetFirstActionOfType<SetVelocity2d>("Jump Slash Launch");
        if (jumpLaunchVel != null) jumpLaunchVel.y = 3f;

        //* Digging / Uppercut
        var digPosClamp = controlFsm.GetFirstActionOfType<FloatClamp>("Dig Pos");
        if (digPosClamp != null) digPosClamp.minValue = 0f;
        var digOutWait = controlFsm.GetFirstActionOfType<Wait>("Dig Out Antic");
        if (digOutWait != null) digOutWait.time = 0.3f;
        var digOutVel = controlFsm.GetFirstActionOfType<SetVelocityByScale>("Dig Out Uppercut");
        if (digOutVel != null) digOutVel.speed = 120f;
        var uppercutFace = controlFsm.GetFirstActionOfType<FaceObjectV2>("Uppercut Antic");
        if (uppercutFace != null) uppercutFace.everyFrame = true;

        controlFsm.GetState("Uppercut Antic Q").AddCustomMethod(() =>
        {
            Instance.StartCoroutine(CustomBehaviour.SandTelegraph(pcrSlamming ? "ground" : "uppercut"));
        });
        controlFsm.GetState("Uppercut Antic").AddCustomMethod(() =>
        {
            if (!pcrSlamming && PhaseCheck()) return;
            switch (Random.Range(0, PHASE_3 ? 3 : 4))
            {
                case 0 when PHASE_3:
                    fiveSLash = true;
                    fiveSLashedOnce = false;
                    controlFsm.SetState("Slash Combo Antic Q");
                    Instance.StartCoroutine(CustomBehaviour.Teleport(transform.position.x, transform.position.y));
                    break;
                case 1:
                    controlFsm.SetState("Evade Antic");
                    break;
                case 0 when !PHASE_3:
                case 2:
                case 3:
                    if (PHASE_2 && !pcrSlamming) Instance.StartCoroutine(CustomBehaviour.SandTelegraph("uppercut"));
                    break;
            }
        });

        var uppercut1Vel = controlFsm.GetFirstActionOfType<SetVelocityByScale>("Uppercut 1");
        if (uppercut1Vel != null) uppercut1Vel.speed = 70f;
        controlFsm.GetState("Uppercut 1").AddCustomMethod(() =>
        {
            Helpers.EnsureSandEffectsInitialized();
            if (PHASE_2) Instance.StartCoroutine(CustomBehaviour.SpawnSandWave());
            if (!pcrSlamming && PHASE_3) Instance.StartCoroutine(CustomBehaviour.PCRSlams());
        });
        controlFsm.GetState("Uppercut End").AddCustomMethod(() =>
        {
            var ucLaunchClamp = controlFsm.GetFirstActionOfType<FloatClamp>("Uppercut Launch");
            if (ucLaunchClamp != null) ucLaunchClamp.minValue = 0f;
            controlFsm.SetState("Uppercut Launch");
        });
        controlFsm.GetState("Die").AddCustomMethod(() =>
        {
            PatchesLikeFromEldenRing.DeferBossOnDeath(healthManager);
            Instance.StartCoroutine(CustomBehaviour.DesperationSpears());
        });

        foreach (var stateName in new[]
                 {
                     "Slash Combo 1",
                     "Slash Combo 5",
                     "Slash Combo 9",
                     "F Slash Antic",
                     "Uppercut 1",
                     "Uppercut 2",
                     "Dig Out Uppercut",
                     "Jump Slash Air"
                 })
        {
            controlFsm.GetState(stateName).AddCustomMethod(() =>
            {
                if (damageHeroComponent != null) damageHeroComponent.enabled = true;
            });
        }

        foreach (var stateName in new[]
                 {
                     "Slash Combo 4",
                     "Slash Combo 8",
                     "Slash Combo 12",
                     "F Slash Recover",
                     "Jump Away Antic",
                     "Jump Slash Antic"
                 })
        {
            controlFsm.GetState(stateName).AddCustomMethod(() =>
            {
                if (damageHeroComponent != null) damageHeroComponent.enabled = false;
            });
        }

        if (Settings.NORMAL_COMBAT)
        {
            controlFsm.GetState("Stun Start").AddCustomMethod(() =>
            {
                if (healthManager != null) healthManager.invincible = true;
            });
            controlFsm.GetState("Stun Recover").AddCustomMethod(() =>
            {
                if (healthManager != null) healthManager.invincible = false;
            });
        }

        Helpers.removeEventFromState("Slash Combo Antic", "BLOCKED HIT");
        Helpers.removeEventFromState("Evade Antic", "BLOCKED HIT");
        Helpers.removeEventFromState("Jump Away Antic", "BLOCKED HIT");
        Helpers.removeEventFromState("Jump Slash Antic", "BLOCKED HIT");
        Helpers.removeEventFromState("Dash", "BLOCKED HIT");
        Helpers.removeEventFromState("Uppercut Antic", "BLOCKED HIT");
        Helpers.removeEventFromState("Init Idle", "BLOCKED HIT");
        Helpers.removeEventFromState("Idle", "BLOCKED HIT");

        Log?.LogInfo("[AeternalEverwatcher] SetupWatcher complete — all states and custom attacks wired!");
    }
}
