using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FadedPhantom
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class FadedPhantomMobile : BaseUnityPlugin
    {
        public const string PluginGuid = "com.tj.phantom";
        public const string PluginName = "Faded Phantom (Mobile)";
        public const string PluginVersion = "0.1.4";

        internal static FadedPhantomMobile Instance;
        internal static ManualLogSource Log;
        private static Harmony _harmony;
        private static bool _harmonyPatched;

        internal static ConfigEntry<bool> CfgEnabled;
        internal static ConfigEntry<int> CfgPhantomHp;
        internal static ConfigEntry<bool> CfgDoubleDamage;
        internal static ConfigEntry<bool> CfgExtraPin;
        internal static ConfigEntry<bool> CfgThrowExplosion;
        internal static ConfigEntry<bool> CfgRageSpam;

        private static bool _enabled = true;
        private static int _phantomHp = 1500;
        private static bool _doubleDamage = true;
        private static bool _extraPin = true;
        private static bool _throwExplosion = true;
        private static bool _rageSpam = true;

        private static readonly HashSet<int> PatchedFsmIds = new HashSet<int>();
        private static readonly Dictionary<int, GameObject> ActiveExtraPins = new Dictionary<int, GameObject>();

        private static bool _reflectionInitialized;
        private static Type _playMakerFsmType;
        private static Type _fsmType;
        private static Type _fsmStateType;
        private static Type _fsmStateActionType;
        private static Type _fsmTransitionType;
        private static Type _fsmEventType;
        private static Type _fsmFloatType;
        private static Type _fsmIntType;
        private static Type _fsmBoolType;
        private static Type _fsmGameObjectType;
        private static Type _fsmOwnerDefaultType;
        private static Type _ownerDefaultOptionType;
        private static Type _healthManagerType;
        private static Type _damageHeroType;
        private static Type _rigidbody2DType;
        private static Type _particleSystemRendererType;

        // PlayMaker Action types
        private static Type _actWaitType;
        private static Type _actSetVelocityByScaleType;
        private static Type _actSetVelocityAsAngleType;
        private static Type _actFaceObjectV2Type;
        private static Type _actSetGravity2dScaleType;
        private static Type _actRandomFloatType;
        private static Type _actRandomIntType;
        private static Type _actCheckHeroPerformanceRegionType;
        private static Type _actBoolTestType;
        private static Type _actSetFloatValueType;
        private static Type _actSetBoolValueType;
        private static Type _actSetIntValueType;
        private static Type _actIntCompareType;
        private static Type _actGetPositionType;
        private static Type _actSetPosition2DType;
        private static Type _actSetParentType;
        private static Type _actSendRandomEventV4Type;
        private static Type _actActivateGameObjectType;
        private static Type _actTk2dPlayAnimWithEventsType;
        private static Type _actPlayParticleEmitterType;
        private static Type _actAudioPlayRandomVoiceV2Type;

        private static MethodInfo _fsmPreprocessMethod;
        private static MethodInfo _fsmInitMethod;
        private static MethodInfo _fsmGetStateMethod;
        private static MethodInfo _stateLoadActionsMethod;
        private static MethodInfo _stateCopyActionDataMethod;
        private static MethodInfo _fsmEventGetFsmEventMethod;

        private const BindingFlags AllFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private const BindingFlags IgnoreCaseFlags = AllFlags | BindingFlags.IgnoreCase;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            try
            {
                CfgEnabled = Config.Bind("General", "Enabled", true, "Enable the Faded Phantom boss fight overhaul.");
                CfgPhantomHp = Config.Bind("Balance", "PhantomHP", 1500, "Starting HP for Faded Phantom (vanilla is ~650, Faded Phantom default is 1500).");
                CfgDoubleDamage = Config.Bind("Balance", "DoubleDamageStabsAndPins", true, "Make Stab 1, Stab 2, and Pin Projectiles deal 2 masks of damage.");
                CfgExtraPin = Config.Bind("Attacks", "EnableExtraPin", true, "Spawn an angled second Pin Projectile during Ground Throw (G Throw).");
                CfgThrowExplosion = Config.Bind("Attacks", "EnableThrowExplosion", true, "Trigger a Dragoon Blast explosion when Phantom lands from an Aerial Throw (A Throw).");
                CfgRageSpam = Config.Bind("Attacks", "EnableRageSpam", true, "Enable rapid multi-slam Dragoon sequence during Rage.");

                LoadConfigValues();
                InitReflection();
                ApplyPatches();

                SceneManager.sceneLoaded += OnSceneLoaded;

                Log.LogInfo($"{PluginName} v{PluginVersion} loaded! (HP={_phantomHp}, DoubleDmg={_doubleDamage}, ExtraPin={_extraPin}, ThrowBlast={_throwExplosion}, RageSpam={_rageSpam})");
            }
            catch (Exception ex)
            {
                Log.LogError($"Awake failed: {ex}");
            }
        }

        private void OnDestroy()
        {
            try
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
            }
            catch (Exception) { }
        }

        private static void LoadConfigValues()
        {
            _enabled = CfgEnabled == null || CfgEnabled.Value;
            _phantomHp = CfgPhantomHp != null ? CfgPhantomHp.Value : 1500;
            _doubleDamage = CfgDoubleDamage == null || CfgDoubleDamage.Value;
            _extraPin = CfgExtraPin == null || CfgExtraPin.Value;
            _throwExplosion = CfgThrowExplosion == null || CfgThrowExplosion.Value;
            _rageSpam = CfgRageSpam == null || CfgRageSpam.Value;

            try
            {
                List<string> candidatePaths = new List<string>();
                if (!string.IsNullOrEmpty(Paths.ConfigPath))
                {
                    candidatePaths.Add(Path.Combine(Paths.ConfigPath, PluginGuid + ".cfg"));
                    candidatePaths.Add(Path.Combine(Paths.ConfigPath, "FadedPhantom.cfg"));
                }
                if (!string.IsNullOrEmpty(Paths.PluginPath))
                {
                    candidatePaths.Add(Path.Combine(Paths.PluginPath, PluginGuid + ".cfg"));
                    candidatePaths.Add(Path.Combine(Paths.PluginPath, "FadedPhantom", PluginGuid + ".cfg"));
                }

                foreach (string path in candidatePaths)
                {
                    if (!File.Exists(path)) continue;
                    string[] lines = File.ReadAllLines(path);
                    foreach (string raw in lines)
                    {
                        string line = raw.Trim();
                        if (string.IsNullOrEmpty(line) || line.StartsWith("#") || line.StartsWith("[")) continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim();
                        string val = line.Substring(eq + 1).Trim();
                        bool bVal;
                        int iVal;

                        if (string.Equals(key, "Enabled", StringComparison.OrdinalIgnoreCase) && bool.TryParse(val, out bVal))
                            _enabled = bVal;
                        else if (string.Equals(key, "PhantomHP", StringComparison.OrdinalIgnoreCase) && int.TryParse(val, out iVal) && iVal > 0)
                            _phantomHp = iVal;
                        else if (string.Equals(key, "DoubleDamageStabsAndPins", StringComparison.OrdinalIgnoreCase) && bool.TryParse(val, out bVal))
                            _doubleDamage = bVal;
                        else if (string.Equals(key, "EnableExtraPin", StringComparison.OrdinalIgnoreCase) && bool.TryParse(val, out bVal))
                            _extraPin = bVal;
                        else if (string.Equals(key, "EnableThrowExplosion", StringComparison.OrdinalIgnoreCase) && bool.TryParse(val, out bVal))
                            _throwExplosion = bVal;
                        else if (string.Equals(key, "EnableRageSpam", StringComparison.OrdinalIgnoreCase) && bool.TryParse(val, out bVal))
                            _rageSpam = bVal;
                    }
                    break;
                }
            }
            catch (Exception ex)
            {
                Log.LogWarning($"LoadConfigValues warning: {ex.Message}");
            }
        }

        private static Type FindPlayMakerActionType(string shortName)
        {
            return AccessTools.TypeByName("HutongGames.PlayMaker.Actions." + shortName)
                ?? AccessTools.TypeByName(shortName);
        }

        private static void InitReflection()
        {
            if (_reflectionInitialized) return;
            _reflectionInitialized = true;

            try
            {
                _playMakerFsmType = AccessTools.TypeByName("PlayMakerFSM") ?? AccessTools.TypeByName("HutongGames.PlayMaker.PlayMakerFSM");
                _fsmType = AccessTools.TypeByName("HutongGames.PlayMaker.Fsm");
                _fsmStateType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmState");
                _fsmStateActionType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmStateAction");
                _fsmTransitionType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmTransition");
                _fsmEventType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmEvent");
                _fsmFloatType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmFloat");
                _fsmIntType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmInt");
                _fsmBoolType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmBool");
                _fsmGameObjectType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmGameObject");
                _fsmOwnerDefaultType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmOwnerDefault");
                _ownerDefaultOptionType = AccessTools.TypeByName("HutongGames.PlayMaker.OwnerDefaultOption");

                _healthManagerType = AccessTools.TypeByName("HealthManager");
                _damageHeroType = AccessTools.TypeByName("DamageHero");
                _rigidbody2DType = AccessTools.TypeByName("UnityEngine.Rigidbody2D");
                _particleSystemRendererType = AccessTools.TypeByName("UnityEngine.ParticleSystemRenderer");

                _actWaitType = FindPlayMakerActionType("Wait");
                _actSetVelocityByScaleType = FindPlayMakerActionType("SetVelocityByScale");
                _actSetVelocityAsAngleType = FindPlayMakerActionType("SetVelocityAsAngle");
                _actFaceObjectV2Type = FindPlayMakerActionType("FaceObjectV2");
                _actSetGravity2dScaleType = FindPlayMakerActionType("SetGravity2dScale");
                _actRandomFloatType = FindPlayMakerActionType("RandomFloat");
                _actRandomIntType = FindPlayMakerActionType("RandomInt");
                _actCheckHeroPerformanceRegionType = FindPlayMakerActionType("CheckHeroPerformanceRegion");
                _actBoolTestType = FindPlayMakerActionType("BoolTest");
                _actSetFloatValueType = FindPlayMakerActionType("SetFloatValue");
                _actSetBoolValueType = FindPlayMakerActionType("SetBoolValue");
                _actSetIntValueType = FindPlayMakerActionType("SetIntValue");
                _actIntCompareType = FindPlayMakerActionType("IntCompare");
                _actGetPositionType = FindPlayMakerActionType("GetPosition");
                _actSetPosition2DType = FindPlayMakerActionType("SetPosition2D");
                _actSetParentType = FindPlayMakerActionType("SetParent");
                _actSendRandomEventV4Type = FindPlayMakerActionType("SendRandomEventV4");
                _actActivateGameObjectType = FindPlayMakerActionType("ActivateGameObject");
                _actTk2dPlayAnimWithEventsType = FindPlayMakerActionType("Tk2dPlayAnimationWithEvents");
                _actPlayParticleEmitterType = FindPlayMakerActionType("PlayParticleEmitter");
                _actAudioPlayRandomVoiceV2Type = FindPlayMakerActionType("AudioPlayRandomVoiceFromTableV2");

                if (_playMakerFsmType != null)
                {
                    _fsmPreprocessMethod = AccessTools.Method(_playMakerFsmType, "Preprocess", Type.EmptyTypes);
                }
                if (_fsmType != null)
                {
                    _fsmGetStateMethod = AccessTools.Method(_fsmType, "GetState", new[] { typeof(string) });
                    _fsmInitMethod = AccessTools.Method(_fsmType, "Init", new[] { typeof(MonoBehaviour) });
                }
                if (_fsmStateType != null)
                {
                    _stateLoadActionsMethod = AccessTools.Method(_fsmStateType, "LoadActions", Type.EmptyTypes);
                    _stateCopyActionDataMethod = AccessTools.Method(_fsmStateType, "CopyActionData", new[] { _fsmStateType });
                }
                if (_fsmEventType != null)
                {
                    _fsmEventGetFsmEventMethod = AccessTools.Method(_fsmEventType, "GetFsmEvent", new[] { typeof(string) });
                }
            }
            catch (Exception ex)
            {
                Log.LogError($"InitReflection failed: {ex}");
            }
        }

        private static void ApplyPatches()
        {
            if (_harmonyPatched) return;
            try
            {
                _harmony = new Harmony();

                if (_playMakerFsmType != null)
                {
                    MethodInfo fsmAwake = AccessTools.Method(_playMakerFsmType, "Awake");
                    MethodInfo fsmStart = AccessTools.Method(_playMakerFsmType, "Start");
                    MethodInfo fsmPostfix = AccessTools.Method(typeof(FadedPhantomMobile), nameof(OnFsmAwakeOrStartPostfix));

                    if (fsmAwake != null && fsmPostfix != null)
                    {
                        _harmony.Patch(fsmAwake, prefix: null, postfix: fsmPostfix);
                        Log.LogInfo("Patched PlayMakerFSM.Awake");
                    }
                    if (fsmStart != null && fsmPostfix != null)
                    {
                        _harmony.Patch(fsmStart, prefix: null, postfix: fsmPostfix);
                        Log.LogInfo("Patched PlayMakerFSM.Start");
                    }
                }

                if (_fsmStateType != null)
                {
                    MethodInfo stateOnEnter = AccessTools.Method(_fsmStateType, "OnEnter");
                    MethodInfo enterPostfix = AccessTools.Method(typeof(FadedPhantomMobile), nameof(OnFsmStateEnteredPostfix));
                    if (stateOnEnter != null && enterPostfix != null)
                    {
                        _harmony.Patch(stateOnEnter, prefix: null, postfix: enterPostfix);
                        Log.LogInfo("Patched FsmState.OnEnter");
                    }

                    MethodInfo stateOnExit = AccessTools.Method(_fsmStateType, "OnExit");
                    MethodInfo exitPostfix = AccessTools.Method(typeof(FadedPhantomMobile), nameof(OnFsmStateExitedPostfix));
                    if (stateOnExit != null && exitPostfix != null)
                    {
                        _harmony.Patch(stateOnExit, prefix: null, postfix: exitPostfix);
                        Log.LogInfo("Patched FsmState.OnExit");
                    }
                }

                _harmonyPatched = true;
            }
            catch (Exception ex)
            {
                Log.LogError($"ApplyPatches failed: {ex}");
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            try
            {
                if (!_harmonyPatched)
                    ApplyPatches();

                LoadConfigValues();
                CleanupExtraPins();

                if (!_enabled) return;
                StartCoroutine(DelayedPhantomScanCoroutine());
            }
            catch (Exception ex)
            {
                Log.LogError($"OnSceneLoaded failed: {ex}");
            }
        }

        private static IEnumerator DelayedPhantomScanCoroutine()
        {
            yield return null;
            ScanSceneForPhantom();
            yield return new WaitForSeconds(0.5f);
            ScanSceneForPhantom();
        }

        private static void ScanSceneForPhantom()
        {
            try
            {
                if (!_enabled || _playMakerFsmType == null) return;
                UnityEngine.Object[] allFsms = UnityEngine.Object.FindObjectsOfType(_playMakerFsmType);
                if (allFsms == null) return;
                foreach (UnityEngine.Object obj in allFsms)
                {
                    Component comp = obj as Component;
                    if (comp != null)
                        TryPatchPhantomFsm(comp);
                }
            }
            catch (Exception) { }
        }

        private static void OnFsmAwakeOrStartPostfix(object __instance)
        {
            try
            {
                if (!_enabled) return;
                Component fsmComp = __instance as Component;
                if (fsmComp != null)
                    TryPatchPhantomFsm(fsmComp);
            }
            catch (Exception ex)
            {
                Log.LogError($"OnFsmAwakeOrStartPostfix failed: {ex}");
            }
        }

        private static bool IsPhantomControlFsm(Component fsmComp, out object rawFsm, out GameObject owner)
        {
            rawFsm = null;
            owner = null;
            if (fsmComp == null || fsmComp.gameObject == null) return false;

            owner = fsmComp.gameObject;
            if (!owner.name.StartsWith("Phantom", StringComparison.OrdinalIgnoreCase))
                return false;

            EnsureFsmInitialized(fsmComp);
            rawFsm = GetMember(fsmComp, fsmComp.GetType(), "Fsm");
            if (rawFsm == null) return false;

            // Verify this is Phantom's main combat FSM by checking for "Range Check" and "G Throw"
            return GetStateFromFsm(rawFsm, "Range Check") != null && GetStateFromFsm(rawFsm, "G Throw") != null;
        }

        private static void TryPatchPhantomFsm(Component fsmComp)
        {
            object rawFsm;
            GameObject owner;
            if (!IsPhantomControlFsm(fsmComp, out rawFsm, out owner))
                return;

            int id = fsmComp.GetInstanceID();
            if (PatchedFsmIds.Contains(id))
                return;

            // Make sure states have loaded their actions before patching
            Array allStates = GetMember(rawFsm, rawFsm.GetType(), "States") as Array;
            if (allStates != null)
            {
                foreach (object st in allStates)
                    EnsureStateActionsLoaded(st);
            }

            SetBossHp(owner, _phantomHp);
            PatchValues(rawFsm, owner);
            AddActions(rawFsm, owner);

            if (_throwExplosion)
                PatchThrowExplosion(rawFsm, owner);

            if (_extraPin)
                PatchExtraPinWait(rawFsm);

            if (_rageSpam)
                PatchRageSpam(rawFsm, owner);

            PatchedFsmIds.Add(id);
            Log.LogInfo($"Faded Phantom applied to '{owner.name}' (FSM id={id}, HP={_phantomHp})!");
        }

        private static void OnFsmStateEnteredPostfix(object __instance)
        {
            try
            {
                if (!_enabled || __instance == null) return;

                string stateName = GetMember(__instance, __instance.GetType(), "Name") as string;
                if (string.IsNullOrEmpty(stateName)) return;

                object rawFsm = GetMember(__instance, __instance.GetType(), "Fsm");
                if (rawFsm == null) return;

                Component fsmComp = (GetMember(rawFsm, rawFsm.GetType(), "FsmComponent")
                                  ?? GetMember(rawFsm, rawFsm.GetType(), "Owner")) as Component;
                if (fsmComp == null || fsmComp.gameObject == null) return;

                GameObject owner = fsmComp.gameObject;
                if (!owner.name.StartsWith("Phantom", StringComparison.OrdinalIgnoreCase))
                    return;

                int fsmId = fsmComp.GetInstanceID();
                if (!PatchedFsmIds.Contains(fsmId))
                {
                    TryPatchPhantomFsm(fsmComp);
                }

                // Ensure Pantheon of Pharloom's post-load HP scaling does not lower Faded Phantom's 1500 HP at fight start
                if (stateName == "Range Check" || stateName == "Init" || stateName == "Intro")
                {
                    int currentHp = GetBossHp(owner);
                    if (currentHp > 0 && currentHp < _phantomHp)
                    {
                        SetBossHp(owner, _phantomHp);
                    }
                }

                // Execute custom InstantiateAndMoveWithAngle when entering "G Throw"
                if (_extraPin && stateName == "G Throw")
                {
                    SpawnExtraPinOnGroundThrow(rawFsm, owner, fsmId);
                }
            }
            catch (Exception ex)
            {
                Log.LogError($"OnFsmStateEnteredPostfix failed: {ex}");
            }
        }

        private static void OnFsmStateExitedPostfix(object __instance)
        {
            try
            {
                if (!_enabled || !_extraPin || __instance == null) return;

                string stateName = GetMember(__instance, __instance.GetType(), "Name") as string;
                if (stateName != "G Throw") return;

                object rawFsm = GetMember(__instance, __instance.GetType(), "Fsm");
                if (rawFsm == null) return;

                Component fsmComp = (GetMember(rawFsm, rawFsm.GetType(), "FsmComponent")
                                  ?? GetMember(rawFsm, rawFsm.GetType(), "Owner")) as Component;
                if (fsmComp == null) return;

                int fsmId = fsmComp.GetInstanceID();
                GameObject prevPin;
                if (ActiveExtraPins.TryGetValue(fsmId, out prevPin))
                {
                    if (prevPin != null)
                        UnityEngine.Object.Destroy(prevPin);
                    ActiveExtraPins.Remove(fsmId);
                }
            }
            catch (Exception ex)
            {
                Log.LogError($"OnFsmStateExitedPostfix failed: {ex}");
            }
        }

        private static void SpawnExtraPinOnGroundThrow(object rawFsm, GameObject owner, int fsmId)
        {
            GameObject pinPrefab = GetFsmGameObjectVariableValue(rawFsm, "Pin Projectile");
            if (pinPrefab == null || owner == null) return;

            GameObject oldPin;
            if (ActiveExtraPins.TryGetValue(fsmId, out oldPin) && oldPin != null)
            {
                UnityEngine.Object.Destroy(oldPin);
                ActiveExtraPins.Remove(fsmId);
            }

            const float angle = -20f;
            const float speed = 70f;

            float scaleX = pinPrefab.transform.localScale.x;
            Quaternion rot = Quaternion.Euler(0f, 0f, angle * scaleX);
            GameObject instance = UnityEngine.Object.Instantiate(pinPrefab, owner.transform.position, rot);
            instance.transform.position = owner.transform.position;

            double rad = (90.0 - angle) * (Math.PI / 180.0);
            float vx = (float)Math.Sin(rad) * speed * instance.transform.localScale.x;
            float vy = (float)Math.Cos(rad) * speed;
            Vector2 vel = new Vector2(-vx, -vy);

            Component rb2d = _rigidbody2DType != null ? instance.GetComponent(_rigidbody2DType) : instance.GetComponent("Rigidbody2D");
            if (rb2d != null)
            {
                SetMember(rb2d, rb2d.GetType(), "linearVelocity", vel);
                SetMember(rb2d, rb2d.GetType(), "velocity", vel);
            }

            instance.SetActive(true);
            ActiveExtraPins[fsmId] = instance;
        }

        private static void CleanupExtraPins()
        {
            foreach (var kvp in ActiveExtraPins)
            {
                if (kvp.Value != null)
                    UnityEngine.Object.Destroy(kvp.Value);
            }
            ActiveExtraPins.Clear();
        }

        // =====================================================================
        // 1. PatchValues: Attack Speeds, Gravity, Phase Unlock, & 2-Mask Damage
        // =====================================================================
        private static void PatchValues(object rawFsm, GameObject owner)
        {
            object finishedEvent = GetFinishedEvent();

            object stRangeCheck = GetStateFromFsm(rawFsm, "Range Check");
            if (stRangeCheck == null)
            {
                Log.LogWarning("State 'Range Check' couldn't be found.");
                return;
            }
            object checkHero = GetFirstActionOfType(stRangeCheck, _actCheckHeroPerformanceRegionType, "CheckHeroPerformanceRegion");
            if (checkHero != null)
            {
                SetFsmFloatField(checkHero, "MinReactDelay", 0f);
                SetFsmFloatField(checkHero, "MaxReactDelay", 0.1f);
            }

            object stGThrow = GetStateFromFsm(rawFsm, "G Throw");
            if (stGThrow != null)
            {
                object vel = GetFirstActionOfType(stGThrow, _actSetVelocityByScaleType, "SetVelocityByScale");
                SetFsmFloatField(vel, "speed", -70f);
            }

            object stGPullWait = GetStateFromFsm(rawFsm, "G Pull Wait");
            if (stGPullWait != null)
            {
                object w = GetFirstActionOfType(stGPullWait, _actWaitType, "Wait");
                SetFsmFloatField(w, "time", 0.1f);
            }

            object stAThrow = GetStateFromFsm(rawFsm, "A Throw");
            if (stAThrow != null)
            {
                object velAngle = GetFirstActionOfType(stAThrow, _actSetVelocityAsAngleType, "SetVelocityAsAngle");
                SetFsmFloatField(velAngle, "speed", 90f);
            }

            object stAPullWait = GetStateFromFsm(rawFsm, "A Pull Wait");
            if (stAPullWait != null)
            {
                object w = GetFirstActionOfType(stAPullWait, _actWaitType, "Wait");
                SetFsmFloatField(w, "time", 0.1f);
            }

            object stParryBlock = GetStateFromFsm(rawFsm, "Parry Block");
            if (stParryBlock != null)
            {
                object face = GetFirstActionOfType(stParryBlock, _actFaceObjectV2Type, "FaceObjectV2");
                SetFsmFloatOrRawFloat(face, "pauseBetweenTurns", 0.1f);
            }

            object stRunTo = GetStateFromFsm(rawFsm, "Run To");
            if (stRunTo != null)
            {
                object w = GetFirstActionOfType(stRunTo, _actWaitType, "Wait");
                SetFsmFloatField(w, "time", 0.4f);
                object vel = GetFirstActionOfType(stRunTo, _actSetVelocityByScaleType, "SetVelocityByScale");
                SetFsmFloatField(vel, "speed", -20f);
            }

            object stLand = GetStateFromFsm(rawFsm, "Land");
            if (stLand != null)
            {
                object grav = GetFirstActionOfType(stLand, _actSetGravity2dScaleType, "SetGravity2dScale");
                SetFsmFloatField(grav, "gravityScale", 4f);
            }

            object stJump = GetStateFromFsm(rawFsm, "Jump");
            if (stJump != null)
            {
                object rf = GetFirstActionOfType(stJump, _actRandomFloatType, "RandomFloat");
                SetFsmFloatField(rf, "min", 60f);
                SetFsmFloatField(rf, "max", 60f);
            }

            object stAThunk = GetStateFromFsm(rawFsm, "A Thunk");
            if (stAThunk != null)
            {
                object w = GetFirstActionOfType(stAThunk, _actWaitType, "Wait");
                SetFsmFloatField(w, "time", 0.15f);
            }

            object stStabAntic = GetStateFromFsm(rawFsm, "Stab Antic");
            if (stStabAntic != null)
            {
                object face = GetFirstActionOfType(stStabAntic, _actFaceObjectV2Type, "FaceObjectV2");
                SetFsmFloatOrRawFloat(face, "pauseBetweenTurns", 0f);
            }

            for (int i = 1; i < 6; i += 2)
            {
                object stStab = GetStateFromFsm(rawFsm, "Stab " + i);
                if (stStab != null)
                {
                    object vel = GetFirstActionOfType(stStab, _actSetVelocityByScaleType, "SetVelocityByScale");
                    SetFsmFloatField(vel, "speed", -90f);
                }
            }

            object stPhase = GetStateFromFsm(rawFsm, "Phase?");
            if (stPhase != null)
            {
                Array actions = GetStateActions(stPhase);
                if (actions != null)
                {
                    List<object> kept = new List<object>();
                    bool removed = false;
                    foreach (object act in actions)
                    {
                        if (!removed && act != null && act.GetType().Name == "BoolTest")
                        {
                            object isFalseEv = GetMember(act, act.GetType(), "isFalse");
                            string evName = isFalseEv != null ? GetMember(isFalseEv, isFalseEv.GetType(), "Name") as string : null;
                            if (Equals(isFalseEv, finishedEvent) || evName == "FINISHED")
                            {
                                removed = true;
                                continue;
                            }
                        }
                        kept.Add(act);
                    }
                    SetStateActions(stPhase, kept);
                }
            }

            if (_doubleDamage)
            {
                SetDamageDealt(GetFsmGameObjectVariableValue(rawFsm, "Hit Stab 1"), 2);
                SetDamageDealt(GetFsmGameObjectVariableValue(rawFsm, "Hit Stab 2"), 2);
                SetDamageDealt(GetFsmGameObjectVariableValue(rawFsm, "Pin Projectile"), 2);
            }
        }

        // =====================================================================
        // 2. AddActions: Jump Dragoon Chain, Parry Swipe Launch, Far Range Spam
        // =====================================================================
        private static void AddActions(object rawFsm, GameObject owner)
        {
            object finishedEvent = GetFinishedEvent();
            object stDragoonAntic = GetStateFromFsm(rawFsm, "Dragoon Antic");
            object stInAir = GetStateFromFsm(rawFsm, "In Air");
            object stParryAntic = GetStateFromFsm(rawFsm, "Parry Antic");

            if (stDragoonAntic != null && stInAir != null && stParryAntic != null && _actSetFloatValueType != null)
            {
                object stJumpDragoon = CreateFsmState(rawFsm, "Jump Dragoon");
                object setFloat = Activator.CreateInstance(_actSetFloatValueType);
                SetMember(setFloat, _actSetFloatValueType, "floatVariable", CreateFsmFloat(0.75f));
                SetMember(setFloat, _actSetFloatValueType, "floatValue", CreateFsmFloat(0.6f));
                SetMember(setFloat, _actSetFloatValueType, "everyFrame", false);
                SetStateActions(stJumpDragoon, new List<object> { setFloat });

                object trToDragoonAntic = CreateFsmTransition(finishedEvent, "FINISHED", "Dragoon Antic", stDragoonAntic);
                SetStateTransitions(stJumpDragoon, new List<object> { trToDragoonAntic });

                RedirectTransitionTarget(stInAir, "Parry Antic", "Jump Dragoon", stJumpDragoon);

                Array daActions = GetStateActions(stDragoonAntic);
                if (daActions != null)
                {
                    foreach (object act in daActions)
                    {
                        if (act != null && act.GetType().Name == "GetPosition")
                        {
                            string actName = GetMember(act, act.GetType(), "Name") as string;
                            if (actName == "Get Pos" || string.IsNullOrEmpty(actName))
                            {
                                SetFsmFloatField(act, "y", 0f);
                                break;
                            }
                        }
                    }
                }
            }

            object stParrySwipe = GetStateFromFsm(rawFsm, "Parry Swipe");
            if (stParrySwipe != null && _actSetVelocityByScaleType != null)
            {
                object vel = Activator.CreateInstance(_actSetVelocityByScaleType);
                SetMember(vel, _actSetVelocityByScaleType, "gameObject", CreateOwnerDefaultUseOwner());
                SetFsmFloatField(vel, "speed", 0f);
                SetFsmFloatField(vel, "ySpeed", 15f);
                SetMember(vel, _actSetVelocityByScaleType, "everyFrame", false);
                AppendActionToState(stParrySwipe, vel);

                object w = GetFirstActionOfType(stParrySwipe, _actWaitType, "Wait");
                SetFsmFloatField(w, "time", 0.5f);
            }

            object stFarRange = GetStateFromFsm(rawFsm, "Far Range");
            if (stFarRange != null)
            {
                Array frActions = GetStateActions(stFarRange);
                if (frActions != null)
                {
                    foreach (object act in frActions)
                    {
                        if (act != null && act.GetType().Name == "SendRandomEventV4")
                        {
                            string actName = GetMember(act, act.GetType(), "Name") as string;
                            if (actName == "Spam" || true)
                            {
                                Array evArr = Array.CreateInstance(_fsmEventType, 3);
                                evArr.SetValue(GetOrCreateFsmEvent(rawFsm, "RUN TO"), 0);
                                evArr.SetValue(GetOrCreateFsmEvent(rawFsm, "G THROW"), 1);
                                evArr.SetValue(GetOrCreateFsmEvent(rawFsm, "A THROW"), 2);
                                SetMember(act, act.GetType(), "events", evArr);

                                Array weightsArr = Array.CreateInstance(_fsmFloatType, 3);
                                weightsArr.SetValue(CreateFsmFloat(1f), 0);
                                weightsArr.SetValue(CreateFsmFloat(3f), 1);
                                weightsArr.SetValue(CreateFsmFloat(2f), 2);
                                SetMember(act, act.GetType(), "weights", weightsArr);

                                Array maxArr = Array.CreateInstance(_fsmIntType, 3);
                                maxArr.SetValue(CreateFsmInt(1), 0);
                                maxArr.SetValue(CreateFsmInt(2), 1);
                                maxArr.SetValue(CreateFsmInt(2), 2);
                                SetMember(act, act.GetType(), "eventMax", maxArr);

                                Array missedArr = Array.CreateInstance(_fsmIntType, 3);
                                missedArr.SetValue(CreateFsmInt(8), 0);
                                missedArr.SetValue(CreateFsmInt(4), 1);
                                missedArr.SetValue(CreateFsmInt(4), 2);
                                SetMember(act, act.GetType(), "missedMax", missedArr);
                                break;
                            }
                        }
                    }
                }
            }

            object stDragoonEnd = GetStateFromFsm(rawFsm, "Dragoon End");
            if (stDragoonEnd != null)
            {
                SetStateActions(stDragoonEnd, new List<object>());
            }
        }

        // =====================================================================
        // 3. PatchThrowExplosion: Aerial Pin Throw -> Dragoon Blast Combo
        // =====================================================================
        private static void PatchThrowExplosion(object rawFsm, GameObject owner)
        {
            object stPos = GetStateFromFsm(rawFsm, "Pos");
            object stAThrow = GetStateFromFsm(rawFsm, "A Throw");
            object stAThunk = GetStateFromFsm(rawFsm, "A Thunk");
            object stDropAntic = GetStateFromFsm(rawFsm, "Drop Antic");
            object stADash = GetStateFromFsm(rawFsm, "A Dash");
            object stFinalCatch2 = GetStateFromFsm(rawFsm, "Final Catch 2");
            object stDragoonDown = GetStateFromFsm(rawFsm, "Dragoon Down");
            object stRemoveFocus = GetStateFromFsm(rawFsm, "Remove Focus?");
            object stDragoonBlast = GetStateFromFsm(rawFsm, "Dragoon Blast");
            object stToIdle = GetStateFromFsm(rawFsm, "To Idle");

            if (stPos == null || stAThrow == null || stAThunk == null || stDropAntic == null ||
                stADash == null || stFinalCatch2 == null || stDragoonDown == null ||
                stRemoveFocus == null || stDragoonBlast == null || stToIdle == null)
            {
                return;
            }

            GameObject dragoonFocus = GetFsmGameObjectVariableValue(rawFsm, "Dragoon Focus");
            GameObject pinProjectile = GetFsmGameObjectVariableValue(rawFsm, "Pin Projectile");
            GameObject dragoonBlast = GetFsmGameObjectVariableValue(rawFsm, "Dragoon Blast");
            GameObject dragoonDown = GetFsmGameObjectVariableValue(rawFsm, "Dragoon Down");
            GameObject ptDragoonDust = GetFsmGameObjectVariableValue(rawFsm, "Pt Dragoon Dust");

            if (dragoonFocus == null || pinProjectile == null || dragoonBlast == null || dragoonDown == null || ptDragoonDust == null)
                return;

            // Helper dummy state "Vessel" to clone GetPosition and SetPosition2D from "Pos"
            object stVessel = CreateUnregisteredFsmState(rawFsm, "Vessel");
            CopyStateActions(stVessel, stPos);
            object getPosPin = GetFirstActionOfType(stVessel, _actGetPositionType, "GetPosition");
            object setPosFocus = GetFirstActionOfType(stVessel, _actSetPosition2DType, "SetPosition2D");
            SetFsmFloatField(setPosFocus, "Y", 104f);

            SetStateActions(stVessel, new List<object>());
            CopyStateActions(stVessel, stPos);
            object setPosDown = GetFirstActionOfType(stVessel, _actSetPosition2DType, "SetPosition2D");
            SetFsmFloatField(setPosDown, "Y", 104f);

            SetStateActions(stVessel, new List<object>());
            CopyStateActions(stVessel, stPos);
            object setPosBlast = GetFirstActionOfType(stVessel, _actSetPosition2DType, "SetPosition2D");
            SetFsmFloatField(setPosBlast, "Y", 104f);

            SetStateActions(stVessel, new List<object>());
            CopyStateActions(stVessel, stPos);
            object setPosDust = GetFirstActionOfType(stVessel, _actSetPosition2DType, "SetPosition2D");
            SetFsmFloatField(setPosDust, "Y", 104f);

            object finishedEvent = GetFinishedEvent();
            object boolVariable = CreateFsmBool(false);

            object stDragoonThrowPos = CreateFsmState(rawFsm, "Dragoon Throw Pos");
            RedirectTransitionTarget(stAThrow, "A Thunk", "Dragoon Throw Pos", stDragoonThrowPos);
            object trToThunk = CreateFsmTransition(finishedEvent, "FINISHED", "A Thunk", stAThunk);
            SetStateTransitions(stDragoonThrowPos, new List<object> { trToThunk });

            CopyStateActions(stDragoonThrowPos, stDropAntic);
            RemoveActionsOfType(stDragoonThrowPos, "Wait");

            if (getPosPin != null)
            {
                SetMember(getPosPin, getPosPin.GetType(), "gameObject", CreateOwnerDefaultSpecify(pinProjectile));
                AppendActionToState(stDragoonThrowPos, getPosPin);
            }

            AppendActionToState(stDragoonThrowPos, CreateSetParentAction(dragoonFocus, null));

            if (setPosFocus != null)
            {
                SetMember(setPosFocus, setPosFocus.GetType(), "gameObject", CreateOwnerDefaultSpecify(dragoonFocus));
                AppendActionToState(stDragoonThrowPos, setPosFocus);
            }

            AppendActionToState(stDragoonThrowPos, CreateSetBoolValueAction(boolVariable, true));

            // In "A Dash": detach and position Dragoon Down, Dragoon Blast, and Pt Dragoon Dust
            AppendActionToState(stADash, CreateSetParentAction(dragoonDown, null));
            AppendActionToState(stADash, CreateSetParentAction(dragoonBlast, null));
            AppendActionToState(stADash, CreateSetParentAction(ptDragoonDust, null));

            if (setPosDown != null)
            {
                SetMember(setPosDown, setPosDown.GetType(), "gameObject", CreateOwnerDefaultSpecify(dragoonDown));
                AppendActionToState(stADash, setPosDown);
            }
            if (setPosBlast != null)
            {
                SetMember(setPosBlast, setPosBlast.GetType(), "gameObject", CreateOwnerDefaultSpecify(dragoonBlast));
                AppendActionToState(stADash, setPosBlast);
            }
            if (setPosDust != null)
            {
                SetMember(setPosDust, setPosDust.GetType(), "gameObject", CreateOwnerDefaultSpecify(ptDragoonDust));
                AppendActionToState(stADash, setPosDust);
            }

            // In "Final Catch 2": trigger Dragoon Down + Dragoon Blast if boolVariable is true
            SetStateActions(stFinalCatch2, new List<object>());
            CopyStateActions(stFinalCatch2, stDragoonDown);
            RemoveActionsOfType(stFinalCatch2, "Wait");

            object actDeactivateFocus = GetFirstActionOfType(stRemoveFocus, _actActivateGameObjectType, "ActivateGameObject");
            if (actDeactivateFocus != null)
                AppendActionToState(stFinalCatch2, actDeactivateFocus);

            if (_actBoolTestType != null)
            {
                object bt = Activator.CreateInstance(_actBoolTestType);
                SetMember(bt, _actBoolTestType, "boolVariable", boolVariable);
                SetMember(bt, _actBoolTestType, "isFalse", finishedEvent);
                SetMember(bt, _actBoolTestType, "everyFrame", false);
                InsertActionInState(stFinalCatch2, 0, bt);
            }

            object tk2dAnim = GetFirstActionOfType(stDragoonBlast, _actTk2dPlayAnimWithEventsType, "Tk2dPlayAnimationWithEvents");
            if (tk2dAnim != null)
            {
                SetMember(tk2dAnim, tk2dAnim.GetType(), "animationCompleteEvent", null);
                AppendActionToState(stFinalCatch2, tk2dAnim);
            }

            object playParticles = GetFirstActionOfType(stDragoonBlast, _actPlayParticleEmitterType, "PlayParticleEmitter");
            if (playParticles != null)
                AppendActionToState(stFinalCatch2, playParticles);

            RemoveActionsOfType(stFinalCatch2, "AudioPlayRandomVoiceFromTableV2");

            // In "To Idle": re-parent Dragoon objects back to Phantom and reset boolVariable
            AppendActionToState(stToIdle, CreateSetParentAction(dragoonFocus, owner));
            AppendActionToState(stToIdle, CreateSetParentAction(dragoonBlast, owner));
            AppendActionToState(stToIdle, CreateSetParentAction(dragoonDown, owner));
            AppendActionToState(stToIdle, CreateSetParentAction(ptDragoonDust, owner));
            AppendActionToState(stToIdle, CreateSetBoolValueAction(boolVariable, false));

            try
            {
                Component psr = _particleSystemRendererType != null
                    ? ptDragoonDust.GetComponent(_particleSystemRendererType)
                    : ptDragoonDust.GetComponent("ParticleSystemRenderer");
                Renderer rend = psr as Renderer;
                if (rend != null && rend.material != null)
                {
                    rend.material.color = new Color(1f, 1f, 1f, 0.4f);
                }
            }
            catch (Exception) { }
        }

        // =====================================================================
        // 4. PatchExtraPinWait: Ground Throw Wait Time Adjustment
        // =====================================================================
        private static void PatchExtraPinWait(object rawFsm)
        {
            object stGThrow = GetStateFromFsm(rawFsm, "G Throw");
            if (stGThrow != null)
            {
                object w = GetFirstActionOfType(stGThrow, _actWaitType, "Wait");
                SetFsmFloatField(w, "time", 0.4f);
            }
        }

        // =====================================================================
        // 5. PatchRageSpam: Multi-Slam Dragoon Rage Sequence
        // =====================================================================
        private static void PatchRageSpam(object rawFsm, GameObject owner)
        {
            object stRageChoice = GetStateFromFsm(rawFsm, "Rage Choice");
            object stRageWait = GetStateFromFsm(rawFsm, "Rage Wait");
            object stRageReady = GetStateFromFsm(rawFsm, "Rage Ready?");
            object stRageInAir = GetStateFromFsm(rawFsm, "Rage In Air");
            object stRageLand = GetStateFromFsm(rawFsm, "Rage Land");
            object stRageBurstLeft = GetStateFromFsm(rawFsm, "Rage Burst Left");
            object stRageBurstRight = GetStateFromFsm(rawFsm, "Rage Burst Right");
            object stDragoonSlam = GetStateFromFsm(rawFsm, "Dragoon Slam");
            object stRageRoar = GetStateFromFsm(rawFsm, "Rage Roar");
            object stRageEnd = GetStateFromFsm(rawFsm, "Rage End");

            if (stRageWait != null)
            {
                object dropTimeVar = FindFsmFloatVariable(rawFsm, "Dragoon Drop Time");
                if (dropTimeVar != null && _actSetFloatValueType != null)
                {
                    object setDrop = Activator.CreateInstance(_actSetFloatValueType);
                    SetMember(setDrop, _actSetFloatValueType, "floatVariable", dropTimeVar);
                    SetMember(setDrop, _actSetFloatValueType, "floatValue", CreateFsmFloat(0.8f));
                    SetMember(setDrop, _actSetFloatValueType, "everyFrame", false);
                    AppendActionToState(stRageWait, setDrop);
                }
            }

            if (stRageChoice == null || stRageWait == null || stRageReady == null ||
                stRageInAir == null || stRageLand == null || stRageBurstLeft == null ||
                stRageBurstRight == null || stDragoonSlam == null || stRageRoar == null || stRageEnd == null)
            {
                return;
            }

            object fsmInt = FindFsmIntVariable(rawFsm, "Rage Jumps") ?? CreateFsmInt(0);
            object evChoice = GetOrCreateFsmEvent(rawFsm, "Choice");
            object evNone = GetOrCreateFsmEvent(rawFsm, "None");
            object evLeft = GetOrCreateFsmEvent(rawFsm, "Left");
            object evRight = GetOrCreateFsmEvent(rawFsm, "Right");
            object evSlam = GetOrCreateFsmEvent(rawFsm, "Slam");
            object evEnd = GetOrCreateFsmEvent(rawFsm, "End");
            object evInAir = GetOrCreateFsmEvent(rawFsm, "In Air");

            object stDecider = CreateFsmState(rawFsm, "Rage Spam Decider");

            // Disable RandomInt in "Rage Choice"
            Array choiceActions = GetStateActions(stRageChoice);
            if (choiceActions != null)
            {
                foreach (object act in choiceActions)
                {
                    if (act != null && act.GetType().Name == "RandomInt")
                        SetMember(act, act.GetType(), "Enabled", false);
                }
            }

            AppendActionToState(stRageReady, CreateSetIntValueAction(fsmInt, 3));

            AppendActionToState(stDecider, CreateIntCompareAction(fsmInt, 0, evChoice, evNone, evChoice));
            AppendActionToState(stDecider, CreateIntCompareAction(fsmInt, 1, evLeft, evNone, evNone));
            AppendActionToState(stDecider, CreateIntCompareAction(fsmInt, 2, evRight, evNone, evNone));
            AppendActionToState(stDecider, CreateIntCompareAction(fsmInt, 3, evSlam, evNone, evNone));
            AppendActionToState(stDecider, CreateIntCompareAction(fsmInt, 4, evEnd, evNone, evNone));

            object stSub1 = CreateFsmState(rawFsm, "Rage Sub 1");
            AppendActionToState(stSub1, CreateSetIntValueAction(fsmInt, 1));

            object stSub2 = CreateFsmState(rawFsm, "Rage Sub 2");
            AppendActionToState(stSub2, CreateSetIntValueAction(fsmInt, 2));

            RedirectFirstTransitionTarget(stRageRoar, "Rage Spam Decider", stDecider);

            SetStateTransitions(stDecider, new List<object>
            {
                CreateFsmTransition(evChoice, "Choice", "Rage Choice", stRageChoice),
                CreateFsmTransition(evLeft, "Left", "Rage Burst Left", stRageBurstLeft),
                CreateFsmTransition(evRight, "Right", "Rage Burst Right", stRageBurstRight),
                CreateFsmTransition(evSlam, "Slam", "Dragoon Slam", stDragoonSlam),
                CreateFsmTransition(evEnd, "End", "Rage End", stRageEnd)
            });

            SetStateTransitions(stRageWait, new List<object>
            {
                CreateFsmTransition(evChoice, "Choice", "Rage Choice", stRageChoice)
            });

            SetStateTransitions(stRageReady, new List<object>
            {
                CreateFsmTransition(evInAir, "In Air", "Rage In Air", stRageInAir)
            });

            RedirectFirstTransitionTarget(stRageInAir, "Rage Land", stRageLand);
            RedirectFirstTransitionTarget(stRageLand, "Rage Wait", stRageWait);
            RedirectFirstTransitionTarget(stRageBurstLeft, "Rage Sub 1", stSub1);

            SetStateTransitions(stSub1, new List<object>
            {
                CreateFsmTransition(evChoice, "Choice", "Rage Choice", stRageChoice)
            });

            RedirectFirstTransitionTarget(stRageBurstRight, "Rage Sub 2", stSub2);

            SetStateTransitions(stSub2, new List<object>
            {
                CreateFsmTransition(evChoice, "Choice", "Rage Choice", stRageChoice)
            });

            object stRageBlast = CreateFsmState(rawFsm, "Rage Blast");
            if (_actWaitType != null)
            {
                object w = Activator.CreateInstance(_actWaitType);
                SetFsmFloatField(w, "time", 0.3f);
                SetMember(w, _actWaitType, "finishEvent", evChoice);
                SetMember(w, _actWaitType, "realTime", false);
                AppendActionToState(stRageBlast, w);
            }

            SetStateTransitions(stRageBlast, new List<object>
            {
                CreateFsmTransition(evChoice, "Choice", "Rage Choice", stRageChoice)
            });

            RedirectFirstTransitionTarget(stDragoonSlam, "Rage Blast", stRageBlast);

            Array slamActions = GetStateActions(stDragoonSlam);
            if (slamActions != null && slamActions.Length > 0)
            {
                List<object> slamList = new List<object>();
                for (int i = 0; i < slamActions.Length - 1; i++)
                    slamList.Add(slamActions.GetValue(i));
                object lastAction = slamActions.GetValue(slamActions.Length - 1);
                SetStateActions(stDragoonSlam, slamList);

                AppendActionToState(stRageBlast, CreateSetIntValueAction(fsmInt, 4));
                if (lastAction != null)
                    AppendActionToState(stRageBlast, lastAction);
            }

            object stDragoonRecover = GetStateFromFsm(rawFsm, "Dragoon Recover");
            if (stDragoonRecover != null)
                AppendActionToState(stDragoonRecover, CreateSetIntValueAction(fsmInt, 0));

            object stInAir = GetStateFromFsm(rawFsm, "In Air");
            if (stInAir != null)
                AppendActionToState(stInAir, CreateSetIntValueAction(fsmInt, 0));

            object stDragoonEnd = GetStateFromFsm(rawFsm, "Dragoon End");
            if (stDragoonEnd != null)
                AppendActionToState(stDragoonEnd, CreateSetIntValueAction(fsmInt, 1));

            object stInit = GetStateFromFsm(rawFsm, "Init");
            if (stInit != null)
                AppendActionToState(stInit, CreateSetIntValueAction(fsmInt, 1));
        }

        // =====================================================================
        // Reflection & PlayMaker FSM Helpers
        // =====================================================================
        private static object GetMember(object instance, Type type, string name)
        {
            if (type == null || string.IsNullOrEmpty(name)) return null;
            PropertyInfo pi = type.GetProperty(name, AllFlags) ?? type.GetProperty(name, IgnoreCaseFlags);
            if (pi != null) return pi.GetValue(instance, null);

            FieldInfo fi = type.GetField(name, AllFlags) ?? type.GetField(name, IgnoreCaseFlags);
            if (fi != null) return fi.GetValue(instance);

            return null;
        }

        private static void SetMember(object instance, Type type, string name, object value)
        {
            if (type == null || string.IsNullOrEmpty(name)) return;
            PropertyInfo pi = type.GetProperty(name, AllFlags) ?? type.GetProperty(name, IgnoreCaseFlags);
            if (pi != null && pi.CanWrite)
            {
                pi.SetValue(instance, value, null);
                return;
            }

            FieldInfo fi = type.GetField(name, AllFlags) ?? type.GetField(name, IgnoreCaseFlags);
            if (fi != null)
            {
                fi.SetValue(instance, value);
            }
        }

        private static void EnsureFsmInitialized(Component fsmComp)
        {
            if (fsmComp == null) return;
            try
            {
                _fsmPreprocessMethod?.Invoke(fsmComp, null);
            }
            catch (Exception) { }

            try
            {
                object rawFsm = GetMember(fsmComp, fsmComp.GetType(), "Fsm");
                if (rawFsm != null)
                {
                    object initVal = GetMember(rawFsm, rawFsm.GetType(), "Initialized");
                    if (initVal is bool b && !b && _fsmInitMethod != null)
                    {
                        _fsmInitMethod.Invoke(rawFsm, new object[] { fsmComp });
                    }
                }
            }
            catch (Exception) { }
        }

        private static void EnsureStateActionsLoaded(object state)
        {
            if (state == null) return;
            Array actions = GetMember(state, state.GetType(), "Actions") as Array;
            if ((actions == null || actions.Length == 0) && _stateLoadActionsMethod != null)
            {
                try
                {
                    _stateLoadActionsMethod.Invoke(state, null);
                }
                catch (Exception) { }
            }
        }

        private static object GetStateFromFsm(object rawFsm, string stateName)
        {
            if (rawFsm == null || string.IsNullOrEmpty(stateName)) return null;
            object found = null;
            if (_fsmGetStateMethod != null)
            {
                try
                {
                    found = _fsmGetStateMethod.Invoke(rawFsm, new object[] { stateName });
                }
                catch (Exception) { }
            }

            if (found == null)
            {
                Array states = GetMember(rawFsm, rawFsm.GetType(), "States") as Array;
                if (states != null)
                {
                    foreach (object st in states)
                    {
                        if (st != null && (GetMember(st, st.GetType(), "Name") as string) == stateName)
                        {
                            found = st;
                            break;
                        }
                    }
                }
            }

            EnsureStateActionsLoaded(found);
            return found;
        }

        private static object CreateUnregisteredFsmState(object rawFsm, string stateName)
        {
            if (_fsmStateType == null || rawFsm == null) return null;
            object st = Activator.CreateInstance(_fsmStateType, new object[] { rawFsm });
            SetMember(st, _fsmStateType, "Name", stateName);
            return st;
        }

        private static object CreateFsmState(object rawFsm, string stateName)
        {
            object existing = GetStateFromFsm(rawFsm, stateName);
            if (existing != null) return existing;

            object st = CreateUnregisteredFsmState(rawFsm, stateName);
            if (st == null) return null;

            Array states = GetMember(rawFsm, rawFsm.GetType(), "States") as Array;
            int oldLen = states != null ? states.Length : 0;
            Array newStates = Array.CreateInstance(_fsmStateType, oldLen + 1);
            if (states != null && oldLen > 0)
                Array.Copy(states, newStates, oldLen);
            newStates.SetValue(st, oldLen);
            SetMember(rawFsm, rawFsm.GetType(), "States", newStates);
            return st;
        }

        private static void CopyStateActions(object dstState, object srcState)
        {
            if (dstState == null || srcState == null || _stateCopyActionDataMethod == null) return;
            EnsureStateActionsLoaded(srcState);
            try
            {
                _stateCopyActionDataMethod.Invoke(dstState, new object[] { srcState });
            }
            catch (Exception) { }
        }

        private static Array GetStateActions(object state)
        {
            if (state == null) return null;
            EnsureStateActionsLoaded(state);
            return GetMember(state, state.GetType(), "Actions") as Array;
        }

        private static void SetStateActions(object state, List<object> actionsList)
        {
            if (state == null || _fsmStateActionType == null) return;
            int count = actionsList != null ? actionsList.Count : 0;
            Array arr = Array.CreateInstance(_fsmStateActionType, count);
            for (int i = 0; i < count; i++)
            {
                object act = actionsList[i];
                if (act != null)
                {
                    SetMember(act, act.GetType(), "State", state);
                    arr.SetValue(act, i);
                }
            }
            SetMember(state, state.GetType(), "Actions", arr);
        }

        private static void AppendActionToState(object state, object action)
        {
            if (state == null || action == null) return;
            Array cur = GetStateActions(state);
            List<object> list = new List<object>();
            if (cur != null)
            {
                foreach (object a in cur)
                    list.Add(a);
            }
            list.Add(action);
            SetStateActions(state, list);
        }

        private static void InsertActionInState(object state, int index, object action)
        {
            if (state == null || action == null) return;
            Array cur = GetStateActions(state);
            List<object> list = new List<object>();
            if (cur != null)
            {
                foreach (object a in cur)
                    list.Add(a);
            }
            if (index < 0) index = 0;
            if (index > list.Count) index = list.Count;
            list.Insert(index, action);
            SetStateActions(state, list);
        }

        private static void RemoveActionsOfType(object state, string shortTypeName)
        {
            if (state == null) return;
            Array cur = GetStateActions(state);
            if (cur == null) return;
            List<object> kept = new List<object>();
            foreach (object a in cur)
            {
                if (a != null && a.GetType().Name == shortTypeName)
                    continue;
                kept.Add(a);
            }
            SetStateActions(state, kept);
        }

        private static object GetFirstActionOfType(object state, Type actionType, string fallbackShortName)
        {
            Array actions = GetStateActions(state);
            if (actions == null) return null;
            foreach (object act in actions)
            {
                if (act == null) continue;
                if ((actionType != null && actionType.IsAssignableFrom(act.GetType())) ||
                    act.GetType().Name == fallbackShortName)
                {
                    return act;
                }
            }
            return null;
        }

        private static object CreateFsmTransition(object fsmEvent, string eventName, string toStateName, object toStateObj)
        {
            if (_fsmTransitionType == null) return null;
            object tr = Activator.CreateInstance(_fsmTransitionType);
            if (fsmEvent != null)
                SetMember(tr, _fsmTransitionType, "FsmEvent", fsmEvent);
            if (!string.IsNullOrEmpty(eventName))
                SetMember(tr, _fsmTransitionType, "EventName", eventName);
            SetMember(tr, _fsmTransitionType, "ToState", toStateName);
            SetMember(tr, _fsmTransitionType, "toState", toStateName);
            if (toStateObj != null)
            {
                SetMember(tr, _fsmTransitionType, "ToFsmState", toStateObj);
                SetMember(tr, _fsmTransitionType, "toFsmState", toStateObj);
            }
            return tr;
        }

        private static void SetStateTransitions(object state, List<object> transitions)
        {
            if (state == null || _fsmTransitionType == null) return;
            int count = transitions != null ? transitions.Count : 0;
            Array arr = Array.CreateInstance(_fsmTransitionType, count);
            for (int i = 0; i < count; i++)
                arr.SetValue(transitions[i], i);
            SetMember(state, state.GetType(), "Transitions", arr);
        }

        private static void RedirectTransitionTarget(object state, string oldTargetName, string newTargetName, object newTargetState)
        {
            if (state == null) return;
            Array transitions = GetMember(state, state.GetType(), "Transitions") as Array;
            if (transitions == null) return;
            foreach (object tr in transitions)
            {
                if (tr == null) continue;
                string toState = GetMember(tr, tr.GetType(), "ToState") as string;
                if (toState == oldTargetName)
                {
                    SetMember(tr, tr.GetType(), "ToState", newTargetName);
                    SetMember(tr, tr.GetType(), "toState", newTargetName);
                    SetMember(tr, tr.GetType(), "ToFsmState", newTargetState);
                    SetMember(tr, tr.GetType(), "toFsmState", newTargetState);
                    break;
                }
            }
        }

        private static void RedirectFirstTransitionTarget(object state, string newTargetName, object newTargetState)
        {
            if (state == null) return;
            Array transitions = GetMember(state, state.GetType(), "Transitions") as Array;
            if (transitions == null || transitions.Length == 0) return;
            object tr = transitions.GetValue(0);
            if (tr != null)
            {
                SetMember(tr, tr.GetType(), "ToState", newTargetName);
                SetMember(tr, tr.GetType(), "toState", newTargetName);
                SetMember(tr, tr.GetType(), "ToFsmState", newTargetState);
                SetMember(tr, tr.GetType(), "toFsmState", newTargetState);
            }
        }

        private static object GetFinishedEvent()
        {
            if (_fsmEventType == null) return null;
            return GetMember(null, _fsmEventType, "Finished")
                ?? (_fsmEventGetFsmEventMethod != null ? _fsmEventGetFsmEventMethod.Invoke(null, new object[] { "FINISHED" }) : null);
        }

        private static object GetOrCreateFsmEvent(object rawFsm, string eventName)
        {
            if (_fsmEventType == null || string.IsNullOrEmpty(eventName)) return null;
            object ev = null;
            if (_fsmEventGetFsmEventMethod != null)
            {
                try
                {
                    ev = _fsmEventGetFsmEventMethod.Invoke(null, new object[] { eventName });
                }
                catch (Exception) { }
            }
            if (ev == null)
            {
                try
                {
                    ev = Activator.CreateInstance(_fsmEventType, new object[] { eventName });
                }
                catch (Exception) { }
            }

            if (ev != null && rawFsm != null)
            {
                Array events = GetMember(rawFsm, rawFsm.GetType(), "Events") as Array;
                bool exists = false;
                if (events != null)
                {
                    foreach (object e in events)
                    {
                        if (e != null && (GetMember(e, e.GetType(), "Name") as string) == eventName)
                        {
                            exists = true;
                            break;
                        }
                    }
                }
                if (!exists)
                {
                    int oldLen = events != null ? events.Length : 0;
                    Array newEvents = Array.CreateInstance(_fsmEventType, oldLen + 1);
                    if (events != null && oldLen > 0)
                        Array.Copy(events, newEvents, oldLen);
                    newEvents.SetValue(ev, oldLen);
                    SetMember(rawFsm, rawFsm.GetType(), "Events", newEvents);
                }
            }

            return ev;
        }

        private static object CreateFsmFloat(float value)
        {
            if (_fsmFloatType == null) return null;
            object ff = Activator.CreateInstance(_fsmFloatType);
            SetMember(ff, _fsmFloatType, "Value", value);
            return ff;
        }

        private static object CreateFsmInt(int value)
        {
            if (_fsmIntType == null) return null;
            object fi = Activator.CreateInstance(_fsmIntType);
            SetMember(fi, _fsmIntType, "Value", value);
            return fi;
        }

        private static object CreateFsmBool(bool value)
        {
            if (_fsmBoolType == null) return null;
            object fb = Activator.CreateInstance(_fsmBoolType);
            SetMember(fb, _fsmBoolType, "Value", value);
            return fb;
        }

        private static object CreateFsmGameObject(GameObject go)
        {
            if (_fsmGameObjectType == null) return null;
            object fgo = Activator.CreateInstance(_fsmGameObjectType);
            SetMember(fgo, _fsmGameObjectType, "Value", go);
            return fgo;
        }

        private static object CreateOwnerDefaultUseOwner()
        {
            if (_fsmOwnerDefaultType == null) return null;
            object od = Activator.CreateInstance(_fsmOwnerDefaultType);
            if (_ownerDefaultOptionType != null)
                SetMember(od, _fsmOwnerDefaultType, "OwnerOption", Enum.ToObject(_ownerDefaultOptionType, 0));
            return od;
        }

        private static object CreateOwnerDefaultSpecify(GameObject go)
        {
            if (_fsmOwnerDefaultType == null) return null;
            object od = Activator.CreateInstance(_fsmOwnerDefaultType);
            if (_ownerDefaultOptionType != null)
                SetMember(od, _fsmOwnerDefaultType, "OwnerOption", Enum.ToObject(_ownerDefaultOptionType, 1));
            SetMember(od, _fsmOwnerDefaultType, "GameObject", CreateFsmGameObject(go));
            return od;
        }

        private static object CreateSetParentAction(GameObject targetGo, GameObject parentGo)
        {
            if (_actSetParentType == null) return null;
            object act = Activator.CreateInstance(_actSetParentType);
            SetMember(act, _actSetParentType, "gameObject", CreateOwnerDefaultSpecify(targetGo));
            SetMember(act, _actSetParentType, "parent", CreateFsmGameObject(parentGo));
            SetMember(act, _actSetParentType, "resetLocalPosition", CreateFsmBool(true));
            SetMember(act, _actSetParentType, "resetLocalRotation", CreateFsmBool(true));
            return act;
        }

        private static object CreateSetBoolValueAction(object boolVariable, bool val)
        {
            if (_actSetBoolValueType == null) return null;
            object act = Activator.CreateInstance(_actSetBoolValueType);
            SetMember(act, _actSetBoolValueType, "boolVariable", boolVariable);
            SetMember(act, _actSetBoolValueType, "boolValue", CreateFsmBool(val));
            SetMember(act, _actSetBoolValueType, "everyFrame", false);
            return act;
        }

        private static object CreateSetIntValueAction(object intVariable, int val)
        {
            if (_actSetIntValueType == null) return null;
            object act = Activator.CreateInstance(_actSetIntValueType);
            SetMember(act, _actSetIntValueType, "intVariable", intVariable);
            SetMember(act, _actSetIntValueType, "intValue", CreateFsmInt(val));
            SetMember(act, _actSetIntValueType, "everyFrame", false);
            return act;
        }

        private static object CreateIntCompareAction(object intVar, int compareTo, object equalEv, object lessEv, object greaterEv)
        {
            if (_actIntCompareType == null) return null;
            object act = Activator.CreateInstance(_actIntCompareType);
            SetMember(act, _actIntCompareType, "integer1", intVar);
            SetMember(act, _actIntCompareType, "integer2", CreateFsmInt(compareTo));
            SetMember(act, _actIntCompareType, "equal", equalEv);
            SetMember(act, _actIntCompareType, "lessThan", lessEv);
            SetMember(act, _actIntCompareType, "greaterThan", greaterEv);
            SetMember(act, _actIntCompareType, "everyFrame", false);
            return act;
        }

        private static void SetFsmFloatField(object action, string fieldName, float value)
        {
            if (action == null || string.IsNullOrEmpty(fieldName)) return;
            object existing = GetMember(action, action.GetType(), fieldName);
            if (existing != null && _fsmFloatType != null && _fsmFloatType.IsAssignableFrom(existing.GetType()))
            {
                SetMember(existing, existing.GetType(), "Value", value);
                SetMember(existing, existing.GetType(), "UseVariable", false);
                return;
            }
            SetMember(action, action.GetType(), fieldName, CreateFsmFloat(value));
        }

        private static void SetFsmFloatOrRawFloat(object action, string fieldName, float value)
        {
            if (action == null || string.IsNullOrEmpty(fieldName)) return;
            FieldInfo fi = action.GetType().GetField(fieldName, AllFlags) ?? action.GetType().GetField(fieldName, IgnoreCaseFlags);
            if (fi != null && fi.FieldType == typeof(float))
            {
                fi.SetValue(action, value);
                return;
            }
            PropertyInfo pi = action.GetType().GetProperty(fieldName, AllFlags) ?? action.GetType().GetProperty(fieldName, IgnoreCaseFlags);
            if (pi != null && pi.PropertyType == typeof(float) && pi.CanWrite)
            {
                pi.SetValue(action, value, null);
                return;
            }
            SetFsmFloatField(action, fieldName, value);
        }

        private static object FindFsmFloatVariable(object rawFsm, string varName)
        {
            if (rawFsm == null || string.IsNullOrEmpty(varName)) return null;
            object vars = GetMember(rawFsm, rawFsm.GetType(), "Variables");
            if (vars == null) return null;
            Array floatVars = GetMember(vars, vars.GetType(), "FloatVariables") as Array;
            if (floatVars == null) return null;
            foreach (object fv in floatVars)
            {
                if (fv != null && (GetMember(fv, fv.GetType(), "Name") as string) == varName)
                    return fv;
            }
            return null;
        }

        private static object FindFsmIntVariable(object rawFsm, string varName)
        {
            if (rawFsm == null || string.IsNullOrEmpty(varName)) return null;
            object vars = GetMember(rawFsm, rawFsm.GetType(), "Variables");
            if (vars == null) return null;
            Array intVars = GetMember(vars, vars.GetType(), "IntVariables") as Array;
            if (intVars == null) return null;
            foreach (object iv in intVars)
            {
                if (iv != null && (GetMember(iv, iv.GetType(), "Name") as string) == varName)
                    return iv;
            }
            return null;
        }

        private static GameObject GetFsmGameObjectVariableValue(object rawFsm, string varName)
        {
            if (rawFsm == null || string.IsNullOrEmpty(varName)) return null;
            object vars = GetMember(rawFsm, rawFsm.GetType(), "Variables");
            if (vars == null) return null;
            Array goVars = GetMember(vars, vars.GetType(), "GameObjectVariables") as Array;
            if (goVars == null) return null;
            foreach (object gv in goVars)
            {
                if (gv != null && (GetMember(gv, gv.GetType(), "Name") as string) == varName)
                    return GetMember(gv, gv.GetType(), "Value") as GameObject;
            }
            return null;
        }

        private static int GetBossHp(GameObject go)
        {
            if (go == null) return 0;
            Component hm = _healthManagerType != null ? go.GetComponent(_healthManagerType) : go.GetComponent("HealthManager");
            if (hm == null) return 0;
            object val = GetMember(hm, hm.GetType(), "hp");
            return val is int i ? i : 0;
        }

        private static void SetBossHp(GameObject go, int hp)
        {
            if (go == null) return;
            Component hm = _healthManagerType != null ? go.GetComponent(_healthManagerType) : go.GetComponent("HealthManager");
            if (hm != null)
            {
                SetMember(hm, hm.GetType(), "hp", hp);
            }
        }

        private static void SetDamageDealt(GameObject go, int damage)
        {
            if (go == null) return;
            Component dh = _damageHeroType != null ? go.GetComponent(_damageHeroType) : go.GetComponent("DamageHero");
            if (dh != null)
            {
                SetMember(dh, dh.GetType(), "damageDealt", damage);
            }
        }
    }
}
