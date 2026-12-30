using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WhiteKnightLace
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class WhiteKnightLaceMobile : BaseUnityPlugin
    {
        public const string PluginGuid = "io.github.ccarchive878.lace2animever";
        public const string PluginName = "WhiteKnightLace";
        public const string PluginVersion = "1.1.0";

        internal static WhiteKnightLaceMobile Instance;
        internal static ManualLogSource Log;
        private static Harmony _harmony;
        private static bool _patchesApplied;

        // Core PlayMaker & Game Reflection Types Haha
        internal static Type PlayMakerFsmType;
        internal static Type FsmType;
        internal static Type FsmStateType;
        internal static Type FsmStateActionType;
        internal static Type FsmTransitionType;
        internal static Type FsmEventType;
        internal static Type FsmOwnerDefaultType;
        internal static Type FsmOwnerOptionType;
        internal static Type NamedVariableType;
        internal static Type FsmIntType;
        internal static Type FsmFloatType;
        internal static Type FsmStringType;
        internal static Type FsmBoolType;
        internal static Type FsmGameObjectType;
        internal static Type FsmVector2Type;
        internal static Type FsmObjectType;
        internal static Type FsmVariablesType;
        internal static Type FsmUtilityType;

        // PlayMaker Action Types
        internal static Type ActSetVelocityByScale;
        internal static Type ActSetVelocity2d;
        internal static Type ActDecelerateXY;
        internal static Type ActTk2dPlayAnimation;
        internal static Type ActTk2dPlayAnimationWithEvents;
        internal static Type ActTk2dWatchAnimationEvents;
        internal static Type ActWait;
        internal static Type ActSetRecoilSpeed;
        internal static Type ActSetRecoilBlocked;
        internal static Type ActFloatMultiply;
        internal static Type ActSetPosition;
        internal static Type ActGetAngleToTarget2D;
        internal static Type ActRotateTo;
        internal static Type ActSendRandomEventV3;
        internal static Type ActBoolTest;
        internal static Type ActGetXDistance;
        internal static Type ActFloatCompare;
        internal static Type ActSendEventByName;
        internal static Type ActGetPosition2D;
        internal static Type ActSetPolygonCollider;
        internal static Type ActCheckFacingTarget;
        internal static Type ActActivateGameObject;
        internal static Type ActSetInvincible;
        internal static Type ActAudioPlayerOneShot;
        internal static Type ActAudioPlayerOneShotSingle;

        // Unity Module Types (resolved via reflection so Physics2D/Audio/Animation DLLs are not required at compile time)
        internal static Type AnimatorType;
        internal static Type AudioSourceType;
        internal static Type AudioClipType;
        internal static Type PolygonCollider2DType;

        // Silksong Game Types
        internal static Type HealthManagerType;
        internal static Type PlayerDataType;
        internal static Type GameManagerType;
        internal static Type HeroControllerType;
        internal static Type PersonalObjectPoolType;
        internal static Type StartupPoolType;
        internal static Type ObjectPoolType;
        internal static Type DamageHeroType;
        internal static Type Tk2dSpriteAnimatorType;
        internal static Type Tk2dSpriteAnimationType;
        internal static Type Tk2dSpriteAnimationClipType;
        internal static Type Tk2dSpriteType;
        internal static Type AlertRangeType;
        internal static Type AddressablesType;
        internal static Type ManagedAssetsType;

        // Preloaded Assets
        internal static object SlashBladeManagedAsset;
        internal static object DownAudManagedAsset;
        internal static GameObject SlashBladePrefab;
        internal static UnityEngine.Object DownAudClip;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            try
            {
                string modDir = Path.GetDirectoryName(Info?.Location);
                if (string.IsNullOrEmpty(modDir))
                {
                    modDir = Path.Combine(Paths.PluginPath, "WhiteKnightLace");
                }
                if (!Directory.Exists(modDir))
                {
                    Directory.CreateDirectory(modDir);
                }

                Log.LogInfo($"Plugin {PluginName} ({PluginGuid}) v{PluginVersion} has loaded!");
                InitReflection();

                // Parameterless Harmony constructor required on Silksong Android HybridCLR bridge
                _harmony = new Harmony();

                InitManagedAssets();
                StartCoroutine(PreloadAssetsCoroutine());

                SceneManager.activeSceneChanged += OnActiveSceneChanged;
            }
            catch (Exception ex)
            {
                Log.LogError($"[WhiteKnightLace] Awake failed: {ex}");
            }
        }

        private void OnDestroy()
        {
            try
            {
                SceneManager.activeSceneChanged -= OnActiveSceneChanged;
                if (_harmony != null && _patchesApplied)
                {
                    UnpatchMyHarmony(_harmony);
                    _patchesApplied = false;
                }
            }
            catch (Exception ex)
            {
                Log.LogError($"[WhiteKnightLace] OnDestroy failed: {ex}");
            }
        }

        private static void InitReflection()
        {
            try
            {
                PlayMakerFsmType = AccessTools.TypeByName("PlayMakerFSM");
                FsmType = AccessTools.TypeByName("HutongGames.PlayMaker.Fsm");
                FsmStateType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmState");
                FsmStateActionType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmStateAction");
                FsmTransitionType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmTransition");
                FsmEventType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmEvent");
                FsmOwnerDefaultType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmOwnerDefault");
                FsmOwnerOptionType = AccessTools.TypeByName("HutongGames.PlayMaker.OwnerDefaultOption");
                NamedVariableType = AccessTools.TypeByName("HutongGames.PlayMaker.NamedVariable");
                FsmIntType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmInt");
                FsmFloatType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmFloat");
                FsmStringType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmString");
                FsmBoolType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmBool");
                FsmGameObjectType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmGameObject");
                FsmVector2Type = AccessTools.TypeByName("HutongGames.PlayMaker.FsmVector2");
                FsmObjectType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmObject");
                FsmVariablesType = AccessTools.TypeByName("HutongGames.PlayMaker.FsmVariables");
                FsmUtilityType = AccessTools.TypeByName("FSMUtility");

                ActSetVelocityByScale = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.SetVelocityByScale");
                ActSetVelocity2d = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.SetVelocity2d");
                ActDecelerateXY = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.DecelerateXY");
                ActTk2dPlayAnimation = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.Tk2dPlayAnimation");
                ActTk2dPlayAnimationWithEvents = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.Tk2dPlayAnimationWithEvents");
                ActTk2dWatchAnimationEvents = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.Tk2dWatchAnimationEvents");
                ActWait = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.Wait");
                ActSetRecoilSpeed = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.SetRecoilSpeed");
                ActSetRecoilBlocked = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.SetRecoilBlocked");
                ActFloatMultiply = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.FloatMultiply");
                ActSetPosition = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.SetPosition");
                ActGetAngleToTarget2D = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.GetAngleToTarget2D");
                ActRotateTo = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.RotateTo");
                ActSendRandomEventV3 = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.SendRandomEventV3");
                ActBoolTest = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.BoolTest");
                ActGetXDistance = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.GetXDistance");
                ActFloatCompare = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.FloatCompare");
                ActSendEventByName = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.SendEventByName");
                ActGetPosition2D = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.GetPosition2D");
                ActSetPolygonCollider = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.SetPolygonCollider");
                ActCheckFacingTarget = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.CheckFacingTarget");
                ActActivateGameObject = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.ActivateGameObject");
                ActSetInvincible = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.SetInvincible");
                ActAudioPlayerOneShot = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.AudioPlayerOneShot");
                ActAudioPlayerOneShotSingle = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.AudioPlayerOneShotSingle");

                AnimatorType = AccessTools.TypeByName("UnityEngine.Animator");
                AudioSourceType = AccessTools.TypeByName("UnityEngine.AudioSource");
                AudioClipType = AccessTools.TypeByName("UnityEngine.AudioClip");
                PolygonCollider2DType = AccessTools.TypeByName("UnityEngine.PolygonCollider2D");

                HealthManagerType = AccessTools.TypeByName("HealthManager");
                PlayerDataType = AccessTools.TypeByName("PlayerData");
                GameManagerType = AccessTools.TypeByName("GameManager");
                HeroControllerType = AccessTools.TypeByName("HeroController");
                PersonalObjectPoolType = AccessTools.TypeByName("PersonalObjectPool");
                StartupPoolType = AccessTools.TypeByName("StartupPool");
                ObjectPoolType = AccessTools.TypeByName("ObjectPool");
                DamageHeroType = AccessTools.TypeByName("DamageHero");
                Tk2dSpriteAnimatorType = AccessTools.TypeByName("tk2dSpriteAnimator");
                Tk2dSpriteAnimationType = AccessTools.TypeByName("tk2dSpriteAnimation");
                Tk2dSpriteAnimationClipType = AccessTools.TypeByName("tk2dSpriteAnimationClip");
                Tk2dSpriteType = AccessTools.TypeByName("tk2dSprite");
                AlertRangeType = AccessTools.TypeByName("AlertRange");
                AddressablesType = AccessTools.TypeByName("UnityEngine.AddressableAssets.Addressables");
                ManagedAssetsType = AccessTools.TypeByName("Silksong.AssetHelper.ManagedAssets");
            }
            catch (Exception ex)
            {
                Log.LogError($"[WhiteKnightLace] InitReflection error: {ex}");
            }
        }

        private static void InitManagedAssets()
        {
            if (ManagedAssetsType == null) return;
            try
            {
                MethodInfo fromNonScene = ManagedAssetsType
                    .GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(m => m.Name == "FromNonSceneAsset" && m.IsGenericMethod && m.GetParameters().Length == 2);

                if (fromNonScene != null)
                {
                    MethodInfo bladeMethod = fromNonScene.MakeGenericMethod(typeof(GameObject));
                    SlashBladeManagedAsset = bladeMethod.Invoke(null, new object[]
                    {
                        "Assets/Prefabs/Hornet Bosses/lace_wild_slash_blade.prefab",
                        "localpoolprefabs_assets_areasong"
                    });

                    if (AudioClipType != null)
                    {
                        MethodInfo audMethod = fromNonScene.MakeGenericMethod(AudioClipType);
                        DownAudManagedAsset = audMethod.Invoke(null, new object[]
                        {
                            "Assets/Audio/SFX/HornetEnemy/Lace/lace_diagonal_down_attack_pt1.wav",
                            "sfxstatic_assets_laceboss"
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                Log.LogWarning($"[WhiteKnightLace] AssetHelper init skipped: {ex.Message}");
            }
        }

        internal static IEnumerator PreloadAssetsCoroutine()
        {
            if (SlashBladeManagedAsset != null)
            {
                object handle = null;
                try
                {
                    MethodInfo loadM = SlashBladeManagedAsset.GetType().GetMethod("Load", BindingFlags.Public | BindingFlags.Instance);
                    handle = loadM?.Invoke(SlashBladeManagedAsset, null);
                }
                catch { }
                if (handle is IEnumerator en) yield return en;
                else if (handle != null) yield return handle;

                try
                {
                    PropertyInfo handleProp = SlashBladeManagedAsset.GetType().GetProperty("Handle", BindingFlags.Public | BindingFlags.Instance);
                    object hVal = handleProp?.GetValue(SlashBladeManagedAsset, null);
                    PropertyInfo resProp = hVal?.GetType().GetProperty("Result", BindingFlags.Public | BindingFlags.Instance);
                    SlashBladePrefab = resProp?.GetValue(hVal, null) as GameObject;
                }
                catch { }
            }

            if (DownAudManagedAsset != null)
            {
                object handle = null;
                try
                {
                    MethodInfo loadM = DownAudManagedAsset.GetType().GetMethod("Load", BindingFlags.Public | BindingFlags.Instance);
                    handle = loadM?.Invoke(DownAudManagedAsset, null);
                }
                catch { }
                if (handle is IEnumerator en) yield return en;
                else if (handle != null) yield return handle;

                try
                {
                    PropertyInfo handleProp = DownAudManagedAsset.GetType().GetProperty("Handle", BindingFlags.Public | BindingFlags.Instance);
                    object hVal = handleProp?.GetValue(DownAudManagedAsset, null);
                    PropertyInfo resProp = hVal?.GetType().GetProperty("Result", BindingFlags.Public | BindingFlags.Instance);
                    DownAudClip = resProp?.GetValue(hVal, null) as UnityEngine.Object;
                }
                catch { }
            }

            // Fallback to Unity Addressables directly when AssetHelper is absent
            if (AddressablesType != null)
            {
                MethodInfo loadAssetAsync = AddressablesType
                    .GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(m => m.Name == "LoadAssetAsync" && m.IsGenericMethod && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(object));

                if (loadAssetAsync != null)
                {
                    if (SlashBladePrefab == null)
                    {
                        object op = null;
                        try
                        {
                            op = loadAssetAsync.MakeGenericMethod(typeof(GameObject))
                                .Invoke(null, new object[] { "Assets/Prefabs/Hornet Bosses/lace_wild_slash_blade.prefab" });
                        }
                        catch { }
                        if (op != null)
                        {
                            yield return op;
                            try
                            {
                                SlashBladePrefab = op.GetType().GetProperty("Result")?.GetValue(op, null) as GameObject;
                            }
                            catch { }
                        }
                    }

                    if (DownAudClip == null && AudioClipType != null)
                    {
                        object op = null;
                        try
                        {
                            op = loadAssetAsync.MakeGenericMethod(AudioClipType)
                                .Invoke(null, new object[] { "Assets/Audio/SFX/HornetEnemy/Lace/lace_diagonal_down_attack_pt1.wav" });
                        }
                        catch { }
                        if (op != null)
                        {
                            yield return op;
                            try
                            {
                                DownAudClip = op.GetType().GetProperty("Result")?.GetValue(op, null) as UnityEngine.Object;
                            }
                            catch { }
                        }
                    }
                }
            }
        }

        private static void OnActiveSceneChanged(Scene from, Scene to)
        {
            try
            {
                if (to.name == "Song_Tower_01")
                {
                    if (_harmony != null && _patchesApplied)
                    {
                        UnpatchMyHarmony(_harmony);
                        _patchesApplied = false;
                    }

                    if (!IsLaceTowerDefeated())
                    {
                        Log.LogMessage("Lace not defeated on this save file, therefore patching in modded boss");
                        ApplyPatches();
                    }
                    else
                    {
                        Log.LogMessage("Lace (Cradle) is already defeated in this save file!");
                    }
                }
            }
            catch (Exception ex)
            {
                Log.LogError($"[WhiteKnightLace] OnActiveSceneChanged error: {ex}");
            }
        }

        private static bool IsLaceTowerDefeated()
        {
            try
            {
                if (GameManagerType == null || PlayerDataType == null) return false;
                object gm = GameManagerType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null);
                object pd = PlayerDataType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null);
                if (gm == null || pd == null) return false;

                FieldInfo profField = PlayerDataType.GetField("profileID", BindingFlags.Public | BindingFlags.Instance);
                int profileId = profField != null ? (int)profField.GetValue(pd) : 0;

                MethodInfo getSaveGameData = GameManagerType.GetMethod("GetSaveGameData", new[] { typeof(int) });
                object saveGameData = getSaveGameData?.Invoke(gm, new object[] { profileId });
                if (saveGameData != null)
                {
                    MethodInfo getStats = GameManagerType.GetMethod("GetSaveStatsFromData", BindingFlags.Public | BindingFlags.Static);
                    object stats = getStats?.Invoke(null, new object[] { saveGameData });
                    object innerSgd = stats?.GetType().GetField("saveGameData")?.GetValue(stats);
                    object innerPd = innerSgd?.GetType().GetField("playerData")?.GetValue(innerSgd);
                    if (innerPd != null)
                    {
                        FieldInfo defField = innerPd.GetType().GetField("defeatedLaceTower");
                        if (defField != null) return (bool)defField.GetValue(innerPd);
                    }
                }

                FieldInfo directField = PlayerDataType.GetField("defeatedLaceTower", BindingFlags.Public | BindingFlags.Instance);
                if (directField != null) return (bool)directField.GetValue(pd);
            }
            catch (Exception ex)
            {
                Log.LogWarning($"[WhiteKnightLace] IsLaceTowerDefeated check fallback: {ex.Message}");
            }
            return false;
        }

        // Cross-version safe unpatch helper.
        // Fully reflection-based so it compiles against any HarmonyLib version.
        private static void UnpatchMyHarmony(Harmony harmony)
        {
            if (harmony == null) return;
            Type t = harmony.GetType();

            // Try UnpatchSelf first (Harmony 2.2.0+)
            try
            {
                MethodInfo m = t.GetMethod("UnpatchSelf",
                    BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null);
                if (m != null) { m.Invoke(harmony, null); return; }
            }
            catch { }

            // Fallback: UnpatchAll(string harmonyId) — read Id via reflection too
            try
            {
                string id = t.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance)?.GetValue(harmony, null) as string;
                if (string.IsNullOrEmpty(id))
                    id = t.GetField("Id", BindingFlags.Public | BindingFlags.Instance)?.GetValue(harmony) as string;

                if (!string.IsNullOrEmpty(id))
                {
                    MethodInfo m = t.GetMethod("UnpatchAll", new[] { typeof(string) });
                    if (m != null) { m.Invoke(harmony, new object[] { id }); return; }
                }
            }
            catch { }

            // Last resort: parameterless UnpatchAll()
            try
            {
                MethodInfo m = t.GetMethod("UnpatchAll", Type.EmptyTypes);
                if (m != null) m.Invoke(harmony, null);
            }
            catch { }
        }

        private static void ApplyPatches()
        {
            if (_patchesApplied || _harmony == null) return;
            try
            {
                if (PlayMakerFsmType != null)
                {
                    MethodInfo startOrig = AccessTools.Method(PlayMakerFsmType, "Start");
                    MethodInfo startPost = AccessTools.Method(typeof(WhiteKnightLaceMobile), nameof(PlayMakerFSM_Start_Postfix));
                    if (startOrig != null && startPost != null)
                    {
                        _harmony.Patch(startOrig, prefix: null, postfix: startPost);
                    }
                }

if (FsmStateType != null)
{
    MethodInfo stateOnEnter = AccessTools.Method(FsmStateType, "OnEnter");
    MethodInfo stateOnEnterPostfix = AccessTools.Method(typeof(WhiteKnightLaceMobile), nameof(FsmState_OnEnter_Postfix));
    if (stateOnEnter != null && stateOnEnterPostfix != null)
    {
        try
        {
            _harmony.Patch(stateOnEnter, prefix: null, postfix: stateOnEnterPostfix);
            Log.LogInfo("[WhiteKnightLace] Patched FsmState.OnEnter.");
        }
        catch (Exception patchEx)
        {
            Log.LogWarning($"[WhiteKnightLace] Failed to patch FsmState.OnEnter: {patchEx.Message}");
        }
    }
    else
    {
        Log.LogWarning("[WhiteKnightLace] FsmState.OnEnter not found — state-hook attacks will not fire.");
    }
}
    _patchesApplied = true;
    }
    catch (Exception ex)
    {
        Log.LogError($"[WhiteKnightLace] ApplyPatches error: {ex}");
    }
}

        private static void PlayMakerFSM_Start_Postfix(object __instance)
        {
            try
            {
                Component comp = __instance as Component;
                if (comp == null || comp.gameObject == null) return;

                if (comp.gameObject.name == "Lace Boss2 New")
                {
                    string fsmName = PlayMakerFsmType?.GetProperty("FsmName")?.GetValue(__instance, null) as string;
                    if (fsmName == "Control" && comp.gameObject.layer == LayerMask.NameToLayer("Enemies"))
                    {
                        if (comp.gameObject.GetComponent<LaceKnightBehaviour>() == null)
                        {
                            comp.gameObject.AddComponent<LaceKnightBehaviour>();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.LogError($"[WhiteKnightLace] PlayMakerFSM_Start_Postfix error: {ex}");
            }
        }

        private static void FsmState_OnEnter_Postfix(object __instance)
{
    try
    {
        if (__instance == null || LaceKnightBehaviour.ActiveInstance == null) return;

        // Read the state's name (property on newer builds, field on older ones)
        string stateName = __instance.GetType().GetProperty("Name")?.GetValue(__instance, null) as string;
        if (string.IsNullOrEmpty(stateName))
            stateName = __instance.GetType().GetField("name")?.GetValue(__instance) as string;
        if (string.IsNullOrEmpty(stateName)) return;

        // Read the FSM this state belongs to
        object fsm = __instance.GetType().GetProperty("Fsm")?.GetValue(__instance, null)
                  ?? __instance.GetType().GetField("fsm")?.GetValue(__instance);
        if (fsm == null) return;

        // Only act if this state belongs to Lace's Control FSM
        object target = LaceKnightBehaviour.ActiveInstance.ControlFsmObject;
        if (target != null && !ReferenceEquals(fsm, target)) return;

        LaceKnightBehaviour.ActiveInstance.OnControlStateEntered(stateName);
    }
    catch (Exception ex)
    {
        Log.LogError($"[WhiteKnightLace] FsmState_OnEnter_Postfix error: {ex}");
    }
}
}

    /// <summary>
    /// Audio controller attached to wild slash blade prefabs (reconstructs Lace2AnimeVer.WildBladeSfx).
    /// </summary>
    public class WildBladeSfx : MonoBehaviour
    {
        private Component _animator;
        private float _speed = 1f;

        private void Awake()
        {
            try
            {
                if (WhiteKnightLaceMobile.AnimatorType != null)
                {
                    _animator = GetComponent(WhiteKnightLaceMobile.AnimatorType);
                    if (_animator != null)
                    {
                        object spd = FsmUtilHelper.GetProperty(_animator, "speed");
                        if (spd is float f && f > 0.01f) _speed = f;
                    }
                }
                StartCoroutine(SfxRoutine());
            }
            catch (Exception ex)
            {
                WhiteKnightLaceMobile.Log.LogWarning($"[WhiteKnightLace] WildBladeSfx.Awake error: {ex.Message}");
            }
        }

        private void OnEnable()
        {
            try
            {
                if (_animator == null && WhiteKnightLaceMobile.AnimatorType != null)
                {
                    _animator = GetComponent(WhiteKnightLaceMobile.AnimatorType);
                }
                if (_animator != null)
                {
                    object spd = FsmUtilHelper.GetProperty(_animator, "speed");
                    if (spd is float f && f > 0.01f) _speed = f;
                }
                StopAllCoroutines();
                StartCoroutine(SfxRoutine());
            }
            catch { }
        }

        private IEnumerator SfxRoutine()
        {
            if (WhiteKnightLaceMobile.DownAudClip == null)
            {
                yield return WhiteKnightLaceMobile.Instance.StartCoroutine(WhiteKnightLaceMobile.PreloadAssetsCoroutine());
            }

            if (transform.childCount == 0 || WhiteKnightLaceMobile.AudioSourceType == null) yield break;
            Component aud = transform.GetChild(0).GetComponent(WhiteKnightLaceMobile.AudioSourceType);
            if (aud == null) yield break;

            UnityEngine.Object slashClip = LaceKnightBehaviour.ActiveInstance != null
                ? LaceKnightBehaviour.ActiveInstance.GetComboSlash4Clip(2)
                : null;

            if (slashClip != null)
            {
                FsmUtilHelper.SetProperty(aud, "clip", slashClip);
                FsmUtilHelper.InvokeMethod(aud, "Play");
            }

            yield return new WaitForSeconds(0.95f / Mathf.Max(0.1f, _speed));

            if (WhiteKnightLaceMobile.DownAudClip != null && aud != null)
            {
                FsmUtilHelper.SetProperty(aud, "clip", WhiteKnightLaceMobile.DownAudClip);
                FsmUtilHelper.InvokeMethod(aud, "Play");
            }
        }
    }

    /// <summary>
    /// Full port of LaceKnightBehaviour + all custom FsmStateActions from Lace2AnimeVer.dll.
    /// </summary>
    public class LaceKnightBehaviour : MonoBehaviour
    {
        internal static LaceKnightBehaviour ActiveInstance;

        private Component _control;
        internal object ControlFsmObject;
        private GameObject _cutPrefab;
        private GameObject _wildSlashClone;

        // Exact static float arrays from <PrivateImplementationDetails> in Lace2AnimeVer.dll
        private static readonly float[] WheelAngles = { 90.7f, 225.0f, 270.0f, 145.0f, 90.0f };
        private static readonly float[] WheelScalesP1 = { -1.0f, -1.0f, 1.0f, -1.0f, 1.0f };
        private static readonly float[] WheelScalesP2P3 = { -2.0f, -2.0f, 2.0f, -2.0f, 2.0f };
        private static readonly float[] WheelYOffsets = { 2.5f, 2.0f, 3.0f, 1.9f, -50.0f };
        private static readonly float[] WheelXOffsetsP2P3 = { 0.6f, -1.55f, 0.0f, 0.0f, 0.0f };
        private static readonly float[] FlurryZAngles = { 27.0f, 20.0f, 30.0f, 33.0f };
        private static readonly float[] FlurryZAnglesPosScale = { 56.0f, 49.0f, 54.75f, 60.0f };

        private bool _p2CounterConfigured;
        private bool _p2BombSlashConfigured;

        private void Awake()
        {
            ActiveInstance = this;
            StartCoroutine(SaveControlCoroutine());
        }

        private void OnDestroy()
        {
            if (ActiveInstance == this) ActiveInstance = null;
        }

        private IEnumerator SaveControlCoroutine()
        {
            _control = LocateMyFSM(gameObject, "Control");
            while (_control == null)
            {
                yield return null;
                _control = LocateMyFSM(gameObject, "Control");
            }

            ControlFsmObject = FsmUtilHelper.GetFsm(_control);
            yield return StartCoroutine(SavedSlashPrefabCoroutine());
            InitBossEncounter();
        }

        private IEnumerator SavedSlashPrefabCoroutine()
        {
            if (WhiteKnightLaceMobile.SlashBladePrefab == null)
            {
                yield return StartCoroutine(WhiteKnightLaceMobile.PreloadAssetsCoroutine());
            }

            GameObject src = WhiteKnightLaceMobile.SlashBladePrefab;
            if (src != null)
            {
                src.SetActive(false);
                _wildSlashClone = Instantiate(src);
                _wildSlashClone.name = "lace_wild_slash_V";
                _wildSlashClone.transform.position = new Vector3(60f, 60f, 0f);
                _wildSlashClone.SetActive(true);
            }
        }

        // =========================================================================
        // Main Initialization (RVA 0x2ec4)
        // =========================================================================
        private void InitBossEncounter()
        {
            try
            {
                Component hm = GetComponent(WhiteKnightLaceMobile.HealthManagerType);
                if (hm != null)
                {
                    FsmUtilHelper.SetField(hm, "initHp", 1000);
                    FsmUtilHelper.SetField(hm, "hp", 1000);
                }

                FsmUtilHelper.SetIntVariable(_control, "P2 HP", 770);
                FsmUtilHelper.SetIntVariable(_control, "P3 HP", 430);

                SetupStartupPools();          // RVA 0x2f74
                SetupPoseLeanNew();           // RVA 0x3004
                ModifyPhase1();               // RVA 0x3110
                ModifyCounterAndRapidAir();   // RVA 0x3230
                ModifyBombSlashAndFall();     // RVA 0x3474
                SetupVerticalCutAndFlurries();// RVA 0x36c4
                SetupJumpSlamSequence();      // RVA 0x3b58
                SetupDiveFollowSequence();    // RVA 0x4200
                SetupRkWheelSlashSequence();  // RVA 0x46e8
                SetupThrustFlySequence();     // RVA 0x4aec
                SetupPhase3FocusSequence();   // RVA 0x4d68

                WhiteKnightLaceMobile.Log.LogInfo("[WhiteKnightLace] Full Lace 2 rework applied!");
            }
            catch (Exception ex)
            {
                WhiteKnightLaceMobile.Log.LogError($"[WhiteKnightLace] InitBossEncounter failed: {ex}");
            }
        }

        // =========================================================================
        // RVA 0x2f74: StartupPool expansion & WildBladeSfx attachment
        // =========================================================================
        private void SetupStartupPools()
        {
            try
            {
                Component pool = GetComponent(WhiteKnightLaceMobile.PersonalObjectPoolType);
                if (pool == null) return;

                IList startupPool = FsmUtilHelper.GetField(pool, "startupPool") as IList;
                if (startupPool == null || startupPool.Count == 0) return;

                object item0 = startupPool[0];
                _cutPrefab = FsmUtilHelper.GetField(item0, "prefab") as GameObject;

                GameObject wildSlashGo = _wildSlashClone ?? GameObject.Find("lace_wild_slash_V") ?? WhiteKnightLaceMobile.SlashBladePrefab;
                if (wildSlashGo != null && WhiteKnightLaceMobile.StartupPoolType != null)
                {
                    object newEntry = Activator.CreateInstance(WhiteKnightLaceMobile.StartupPoolType);
                    FsmUtilHelper.SetField(newEntry, "size", 3);
                    FsmUtilHelper.SetField(newEntry, "prefab", wildSlashGo);
                    startupPool.Add(newEntry);
                }

                GameObject bladePref = GetStartupPoolPrefab(3);
                if (bladePref != null)
                {
                    if (bladePref.transform.childCount > 0 && WhiteKnightLaceMobile.AudioSourceType != null)
                    {
                        Component aud = bladePref.transform.GetChild(0).GetComponent(WhiteKnightLaceMobile.AudioSourceType);
                        if (aud != null) FsmUtilHelper.SetProperty(aud, "playOnAwake", false);
                    }
                    if (bladePref.GetComponent<WildBladeSfx>() == null)
                    {
                        bladePref.AddComponent<WildBladeSfx>();
                    }
                }
            }
            catch (Exception ex)
            {
                WhiteKnightLaceMobile.Log.LogWarning($"[WhiteKnightLace] SetupStartupPools error: {ex.Message}");
            }
        }

        // =========================================================================
        // RVA 0x3004: "Pose Lean New"
        // =========================================================================
        private void SetupPoseLeanNew()
        {
            object state = FsmUtilHelper.CreateState(_control, "Pose Lean New");
            var actions = new List<object>
            {
                FsmUtilHelper.GetStateAction(_control, "Pose Lean", 1),
                FsmUtilHelper.CreateSetVelocityByScale(0f, 0f, everyFrame: true),
                FsmUtilHelper.CreateTk2dPlayAnimationWithEvents("Pose Lean", "FINISHED"),
                FsmUtilHelper.CreateWait(0.22f, "FINISHED")
            };
            FsmUtilHelper.SetStateActions(state, actions);
            FsmUtilHelper.AddState(_control, state);
            FsmUtilHelper.AddTransition(state, "FINISHED", "Idle");
        }

        // =========================================================================
        // RVA 0x3110: Phase 1 B Slash & Charge Recover
        // =========================================================================
        private void ModifyPhase1()
        {
            FsmUtilHelper.ChangeTransition(_control, "Charge Recover", "FINISHED", "B Slash HopAntic");
            FsmUtilHelper.AddAction(_control, "B Slash 1", FsmUtilHelper.CreateSetRecoilSpeed(6.5f));
            FsmUtilHelper.AddAction(_control, "B Slash 1", FsmUtilHelper.CreateSetRecoilBlocked(true, true, false, false));

            object comboSlash4Audio = FsmUtilHelper.GetStateAction(_control, "ComboSlash 4", 5);
            if (comboSlash4Audio != null)
            {
                FsmUtilHelper.AddAction(_control, "B Slash 1", comboSlash4Audio);
                FsmUtilHelper.AddAction(_control, "B Slash 2", comboSlash4Audio);
                FsmUtilHelper.AddAction(_control, "B Slash 3", comboSlash4Audio);
            }
        }

        // =========================================================================
        // RVA 0x3230: Counter TeleIn & RapidSlash Air Tracking
        // =========================================================================
        public void ModifyCounterAndRapidAir()
        {
            object counterState = FsmUtilHelper.GetState(_control, "Counter TeleIn");
            object floatMult = FsmUtilHelper.GetStateAction(counterState, 2);
            object setPos = FsmUtilHelper.GetStateAction(counterState, 5);

            if (setPos != null)
            {
                FsmUtilHelper.SetField(setPos, "y", FsmUtilHelper.ToFsmFloat(108.65f));
            }
            if (floatMult != null)
            {
                FsmUtilHelper.SetField(floatMult, "multiplyBy", FsmUtilHelper.ToFsmFloat(13.0f));
            }

            object angleAtCounter = FsmUtilHelper.AddFloatVariable(_control, "Angle At Counter", 0f);
            object chaseAngle = FsmUtilHelper.AddFloatVariable(_control, "Chase Angle", 0f);

            bool p2Shift = FsmUtilHelper.GetBoolVariableValue(_control, "P2 Shift") || FsmUtilHelper.GetBoolVariableValue(_control, "Did P2 Shift");
            if (p2Shift && !_p2CounterConfigured)
            {
                _p2CounterConfigured = true;
                if (floatMult != null)
                {
                    FsmUtilHelper.SetField(floatMult, "multiplyBy", FsmUtilHelper.ToFsmFloat(1.75f));
                }

                GameObject heroGo = GetHeroGameObject();
                if (heroGo != null)
                {
                    FsmUtilHelper.AddAction(_control, "RapidSlash Air",
                        FsmUtilHelper.CreateGetAngleToTarget2D(heroGo, angleAtCounter, everyFrame: false));
                    FsmUtilHelper.AddAction(_control, "RapidSlash Air",
                        FsmUtilHelper.CreateGetAngleToTarget2D(heroGo, chaseAngle, everyFrame: true));
                    FsmUtilHelper.AddAction(_control, "RapidSlash Air",
                        FsmUtilHelper.CreateRotateTo(chaseAngle, 10f));
                }
            }
        }

        // =========================================================================
        // RVA 0x3474: Bomb Slash Clip Frame Swap & "B Slash Fall"
        // =========================================================================
        public void ModifyBombSlashAndFall()
        {
            try
            {
                Component anim = GetComponent(WhiteKnightLaceMobile.Tk2dSpriteAnimatorType);
                object library = FsmUtilHelper.GetField(anim, "library");
                if (library != null)
                {
                    MethodInfo getClip = library.GetType().GetMethod("GetClipByName", new[] { typeof(string) });
                    object bombClip = getClip?.Invoke(library, new object[] { "Bomb Slash" });
                    object anticClip = getClip?.Invoke(library, new object[] { "Bomb Slash Antic" });
                    Array bombFrames = FsmUtilHelper.GetField(bombClip, "frames") as Array;
                    Array anticFrames = FsmUtilHelper.GetField(anticClip, "frames") as Array;

                    if (bombFrames != null && anticFrames != null && bombFrames.Length >= 7 && anticFrames.Length >= 7)
                    {
                        bombFrames.SetValue(bombFrames.GetValue(0), 2);
                        bombFrames.SetValue(anticFrames.GetValue(6), 3);
                        bombFrames.SetValue(anticFrames.GetValue(5), 4);
                        bombFrames.SetValue(anticFrames.GetValue(6), 5);
                        bombFrames.SetValue(bombFrames.GetValue(1), 6);
                    }
                }
            }
            catch { }

            if (_p2BombSlashConfigured) return;
            _p2BombSlashConfigured = true;

            object bSlashFall = FsmUtilHelper.CreateState(_control, "B Slash Fall");
            FsmUtilHelper.AddState(_control, bSlashFall);

            object fallState = FsmUtilHelper.GetState(_control, "Fall");
            var fallActions = new List<object>
            {
                FsmUtilHelper.GetStateAction(fallState, 1),
                FsmUtilHelper.GetStateAction(fallState, 2),
                FsmUtilHelper.GetStateAction(fallState, 3),
                FsmUtilHelper.GetStateAction(fallState, 4),
                FsmUtilHelper.CreateTk2dPlayAnimation("", "Multihit AirEnd"),
                FsmUtilHelper.CreateSetRecoilSpeed(15f),
                FsmUtilHelper.CreateSetRecoilBlocked(false, false, false, false)
            };
            FsmUtilHelper.SetStateActions(bSlashFall, fallActions);

            FsmUtilHelper.ChangeTransition(_control, "B Slash End", "FINISHED", "B Slash Fall");
            FsmUtilHelper.AddTransition(bSlashFall, "LAND", "Land");

            object waitShort = FsmUtilHelper.CreateWait(0.015f, "FINISHED");
            FsmUtilHelper.AddAction(_control, "B Slash 1", waitShort);
            FsmUtilHelper.AddAction(_control, "B Slash 2", waitShort);
            FsmUtilHelper.AddAction(_control, "B Slash 2 Wall", waitShort);
            FsmUtilHelper.AddAction(_control, "B Slash 3", waitShort);
        }

        // =========================================================================
        // RVA 0x36c4: "Vertical Cut", "Vertical Cut Antic", Flurries & Velocity Resets
        // =========================================================================
        private void SetupVerticalCutAndFlurries()
        {
            object vCutState = FsmUtilHelper.CreateState(_control, "Vertical Cut");
            FsmUtilHelper.AddState(_control, vCutState);
            var vCutActions = new List<object>
            {
                FsmUtilHelper.GetStateAction(_control, "ComboSlash 6", 9),
                FsmUtilHelper.CreateTk2dWatchAnimationEvents("FINISHED")
            };
            FsmUtilHelper.SetStateActions(vCutState, vCutActions);

            object vCutAntic = FsmUtilHelper.CreateState(_control, "Vertical Cut Antic");
            FsmUtilHelper.AddState(_control, vCutAntic);
            var vCutAnticActions = new List<object>
            {
                FsmUtilHelper.CreateTk2dPlayAnimationWithEvents("Engarde", "FINISHED"),
                FsmUtilHelper.CreateWait(0.465f, "FINISHED")
            };
            FsmUtilHelper.SetStateActions(vCutAntic, vCutAnticActions);

            FsmUtilHelper.AddTransition(vCutAntic, "FINISHED", "Vertical Cut");
            FsmUtilHelper.AddTransition(vCutState, "FINISHED", "Distance Check");

            object vCutTracker = FsmUtilHelper.AddIntVariable(_control, "Vertical Cut Tracker", 0);
            object vCutMissed = FsmUtilHelper.AddIntVariable(_control, "Vertical Cut Missed", 0);

            object farRandom = FsmUtilHelper.GetStateAction(_control, "Far", 7);
            FsmUtilHelper.AppendSendRandomEventV3(farRandom, "FINISHED", 0.6f, vCutTracker, 1, vCutMissed, 5);
            FsmUtilHelper.AddTransition(_control, "Far", "FINISHED", "Vertical Cut Antic");

            FsmUtilHelper.AddAction(_control, "CrossSlash Antic", FsmUtilHelper.CreateSetVelocityByScale(0f, 0f, false));
            FsmUtilHelper.AddAction(_control, "Slash Slam", FsmUtilHelper.CreateSetVelocityByScale(0f, 0f, false));
            FsmUtilHelper.AddAction(_control, "P2 Shift 1", FsmUtilHelper.CreateSetVelocityByScale(0f, 0f, false));
            FsmUtilHelper.AddAction(_control, "P3 RoarAntic", FsmUtilHelper.CreateSetVelocityByScale(0f, 0f, false));
        }

        // =========================================================================
        // RVA 0x3b58: Jump Slam Sequence ("Jump Slam Check" -> "Jump Slam Land")
        // =========================================================================
        private void SetupJumpSlamSequence()
        {
            object heroDistX = FsmUtilHelper.AddFloatVariable(_control, "Hero Distance X", 0f);
            object selfY = FsmUtilHelper.AddFloatVariable(_control, "Self Y", 0f);

            object slamCheck = FsmUtilHelper.CreateState(_control, "Jump Slam Check");
            FsmUtilHelper.AddState(_control, slamCheck);
            GameObject heroGo = GetHeroGameObject();
            var checkActions = new List<object>
            {
                FsmUtilHelper.CreateBoolTest(FsmUtilHelper.GetBoolVariable(_control, "Did P2 Shift"), null, "FINISHED", false),
                FsmUtilHelper.CreateGetXDistance(heroGo, heroDistX, false),
                FsmUtilHelper.CreateFloatCompare(heroDistX, FsmUtilHelper.ToFsmFloat(3.5f), 0f, "J SLASH", "J SLASH", "FINISHED", false)
            };
            FsmUtilHelper.SetStateActions(slamCheck, checkActions);

            object slamSwish = FsmUtilHelper.CreateState(_control, "Jump Slam Swish");
            FsmUtilHelper.AddState(_control, slamSwish);
            var swishActions = new List<object>
            {
                FsmUtilHelper.CreateSetVelocityByScale(-1.4f, 4.0f, false),
                FsmUtilHelper.GetStateAction(_control, "Downstab Antic", 0),
                FsmUtilHelper.GetStateAction(_control, "Downstab Antic", 3),
                FsmUtilHelper.GetStateAction(_control, "ComboSlash 1", 4),
                FsmUtilHelper.CreateTk2dPlayAnimationWithEvents("Downstab Followup", "FINISHED")
            };
            FsmUtilHelper.SetStateActions(slamSwish, swishActions);

            object slamDownAntic = FsmUtilHelper.CreateState(_control, "Jump Slam Down Antic");
            FsmUtilHelper.AddState(_control, slamDownAntic);
            var downAnticActions = new List<object>
            {
                FsmUtilHelper.CreateSetVelocityByScale(0f, 0f, false),
                FsmUtilHelper.CreateTk2dPlayAnimationWithEvents("Downstab End", "FINISHED")
            };
            FsmUtilHelper.SetStateActions(slamDownAntic, downAnticActions);

            object slashSlamSend = FsmUtilHelper.GetStateAction(_control, "Slash Slam", 15);
            object stunEventTarget = FsmUtilHelper.GetField(slashSlamSend, "eventTarget");

            object slamPrep = FsmUtilHelper.CreateState(_control, "Jump Slam Prep");
            FsmUtilHelper.AddState(_control, slamPrep);
            var prepActions = new List<object>
            {
                FsmUtilHelper.CreateSetRecoilSpeed(0f),
                FsmUtilHelper.CreateSendEventByName(stunEventTarget, "STUN CONTROL STOP", 0f),
                FsmUtilHelper.CreateWait(0.075f, "FINISHED")
            };
            FsmUtilHelper.SetStateActions(slamPrep, prepActions);

            object slamDown = FsmUtilHelper.CreateState(_control, "Jump Slam Down");
            FsmUtilHelper.AddState(_control, slamDown);
            var downActions = new List<object>
            {
                FsmUtilHelper.GetStateAction(_control, "CrossSlash", 7),
                FsmUtilHelper.CreateSetVelocity2d(0f, -85f, false),
                FsmUtilHelper.CreateGetPosition2D(selfY, true),
                FsmUtilHelper.CreateFloatCompare(selfY, FsmUtilHelper.ToFsmFloat(100.5775f), 0f, "FINISHED", "FINISHED", null, true)
            };
            FsmUtilHelper.SetStateActions(slamDown, downActions);

            object slamLand = FsmUtilHelper.CreateState(_control, "Jump Slam Land");
            FsmUtilHelper.AddState(_control, slamLand);
            var landActions = new List<object>
            {
                FsmUtilHelper.CreateSetRecoilSpeed(15f),
                FsmUtilHelper.GetStateAction(_control, "Slash Slam", 3),
                FsmUtilHelper.GetStateAction(_control, "Slash Slam", 4),
                FsmUtilHelper.GetStateAction(_control, "Slash Slam", 9),
                FsmUtilHelper.GetStateAction(_control, "Slash Slam", 14),
                FsmUtilHelper.GetStateAction(_control, "Slash Slam", 15),
                FsmUtilHelper.GetStateAction(_control, "Bounce Back", 1)
            };
            FsmUtilHelper.SetStateActions(slamLand, landActions);

            FsmUtilHelper.ChangeTransition(_control, "Force L?", "FINISHED", "Jump Slam Check");
            FsmUtilHelper.AddTransition(slamCheck, "FINISHED", "Downstab Antic");
            FsmUtilHelper.AddTransition(slamCheck, "J SLASH", "Jump Slam Swish");
            FsmUtilHelper.AddTransition(slamSwish, "FINISHED", "Jump Slam Down Antic");
            FsmUtilHelper.AddTransition(slamDownAntic, "FINISHED", "Jump Slam Prep");
            FsmUtilHelper.AddTransition(slamPrep, "FINISHED", "Jump Slam Down");
            FsmUtilHelper.AddTransition(slamDown, "FINISHED", "Jump Slam Land");
            FsmUtilHelper.AddTransition(slamLand, "FINISHED", "Pose");
        }

        // =========================================================================
        // RVA 0x4200: Dive Follow Sequence ("Dive Follow?" -> "Dive Follow Long")
        // =========================================================================
        private void SetupDiveFollowSequence()
        {
            object polyAction = null;
            try
            {
                object origPoly = FsmUtilHelper.GetStateAction(_control, "ComboSlash 2", 0);
                object ownerDef = FsmUtilHelper.GetField(origPoly, "gameObject");
                object fsmGo = FsmUtilHelper.GetField(ownerDef, "gameObject");
                GameObject colSource = FsmUtilHelper.GetProperty(fsmGo, "Value") as GameObject;
                if (colSource != null)
                {
                    GameObject newCol = Instantiate(colSource);
                    newCol.transform.SetParent(transform);
                    newCol.transform.localPosition = new Vector3(0f, -1f, newCol.transform.localPosition.z);
                    Vector3 ls = newCol.transform.localScale;
                    newCol.transform.localScale = new Vector3(0.6f, ls.y, ls.z);
                    polyAction = FsmUtilHelper.CreateSetPolygonCollider(newCol, true, true);
                }
            }
            catch { }

            object diveFollowCheck = FsmUtilHelper.CreateState(_control, "Dive Follow?");
            FsmUtilHelper.AddState(_control, diveFollowCheck);
            FsmUtilHelper.SetStateActions(diveFollowCheck, new List<object>
            {
                FsmUtilHelper.CreateCheckFacingTarget(GetHeroGameObject(), true, "COMBO", "NEXT")
            });

            object diveShort = FsmUtilHelper.CreateState(_control, "Dive Follow Short");
            FsmUtilHelper.AddState(_control, diveShort);
            FsmUtilHelper.SetStateActions(diveShort, new List<object>
            {
                FsmUtilHelper.CreateDecelerateXY(0.875f, 0.94f, false),
                FsmUtilHelper.CreateTk2dPlayAnimationWithEvents("Quick Slash", "FINISHED"),
                polyAction,
                FsmUtilHelper.GetStateAction(_control, "ComboSlash 2", 4)
            });

            object diveLong = FsmUtilHelper.CreateState(_control, "Dive Follow Long");
            FsmUtilHelper.AddState(_control, diveLong);
            FsmUtilHelper.SetStateActions(diveLong, new List<object>
            {
                FsmUtilHelper.CreateTk2dPlayAnimationWithEvents("Combo Strike 1", "FINISHED"),
                FsmUtilHelper.CreateSetVelocityByScale(34.25f, 0f, false),
                FsmUtilHelper.CreateDecelerateXY(0.925f, 0f, true),
                polyAction,
                FsmUtilHelper.GetStateAction(_control, "ComboSlash 2", 1),
                FsmUtilHelper.GetStateAction(_control, "ComboSlash 2", 4),
                FsmUtilHelper.GetStateAction(_control, "ComboSlash 2", 6),
                FsmUtilHelper.GetStateAction(_control, "J Slash Antic", 4),
                FsmUtilHelper.GetStateAction(_control, "Charge", 8)
            });

            FsmUtilHelper.InsertAction(_control, "Downstab Land", 5,
                FsmUtilHelper.CreateBoolTest(FsmUtilHelper.GetBoolVariable(_control, "Did P2 Shift"), "COMBO", null, false));

            object diveCancel = FsmUtilHelper.CreateState(_control, "Dive Follow Cancel");
            FsmUtilHelper.AddState(_control, diveCancel);
            FsmUtilHelper.SetStateActions(diveCancel, new List<object>
            {
                FsmUtilHelper.CreateTk2dPlayAnimationWithEvents("Downstab End", "FINISHED"),
                FsmUtilHelper.CreateSetVelocityByScale(0f, 0f, false)
            });

            FsmUtilHelper.AddTransition(_control, "Downstab Land", "COMBO", "Dive Follow?");
            FsmUtilHelper.AddTransition(diveFollowCheck, "NEXT", "Dive Follow Cancel");
            FsmUtilHelper.AddTransition(diveCancel, "FINISHED", "Will Counter?");
            FsmUtilHelper.AddTransition(diveFollowCheck, "COMBO", "Dive Follow Short");
            FsmUtilHelper.AddTransition(diveShort, "FINISHED", "Dive Follow Long");
            FsmUtilHelper.AddTransition(diveLong, "FINISHED", "Pose Lean New");
        }

        // =========================================================================
        // RVA 0x46e8: RK Wheel Slash Sequence ("RK Slash Antic" -> "RK Slash Attack")
        // =========================================================================
        private void SetupRkWheelSlashSequence()
        {
            object crossSlashAct = FsmUtilHelper.GetStateAction(_control, "CrossSlash Antic", 6);
            object targetOwnerDef = FsmUtilHelper.GetField(crossSlashAct, "gameObject");

            object rkAntic = FsmUtilHelper.CreateState(_control, "RK Slash Antic");
            FsmUtilHelper.SetStateActions(rkAntic, new List<object>
            {
                FsmUtilHelper.CreateTk2dPlayAnimationWithEvents("Jump Antic", "NEXT"),
                FsmUtilHelper.GetStateAction(_control, "Pose Lean", 2),
                FsmUtilHelper.GetStateAction(_control, "J Slash Antic", 4)
            });

            object rkLines = FsmUtilHelper.CreateState(_control, "RK Slash Lines");
            FsmUtilHelper.SetStateActions(rkLines, new List<object>
            {
                FsmUtilHelper.GetStateAction(_control, "B Slash Hop 2", 2),
                FsmUtilHelper.CreateActivateGameObject(targetOwnerDef, true, false),
                FsmUtilHelper.CreateWait(0.65f, "NEXT")
            });

            object rkAttack = FsmUtilHelper.CreateState(_control, "RK Slash Attack");
            FsmUtilHelper.SetStateActions(rkAttack, new List<object>
            {
                FsmUtilHelper.CreateTk2dPlayAnimationWithEvents("Combo Slash Q", "NEXT"),
                FsmUtilHelper.CreateActivateGameObject(targetOwnerDef, true, true),
                FsmUtilHelper.GetStateAction(_control, "ComboSlash 2", 4),
                FsmUtilHelper.GetStateAction(_control, "ComboSlash 2", 6)
            });

            FsmUtilHelper.AddState(_control, rkAntic);
            FsmUtilHelper.AddState(_control, rkLines);
            FsmUtilHelper.AddState(_control, rkAttack);

            FsmUtilHelper.AddTransition(rkAntic, "NEXT", "RK Slash Lines");
            FsmUtilHelper.AddTransition(rkLines, "NEXT", "RK Slash Attack");
            FsmUtilHelper.AddTransition(rkAttack, "NEXT", "Distance Check");

            object wTracker = FsmUtilHelper.AddIntVariable(_control, "Wheel Slash Tracker", 0);
            object wMissed = FsmUtilHelper.AddIntVariable(_control, "Wheel Slash Missed", 0);

            object farRandom = FsmUtilHelper.GetStateAction(_control, "Far", 7);
            FsmUtilHelper.AppendSendRandomEventV3(farRandom, "FAR", 0.5f, wTracker, 1, wMissed, 4);
            FsmUtilHelper.AddTransition(_control, "Far", "FAR", "RK Slash Antic");
        }

        // =========================================================================
        // RVA 0x4aec: Thrust Turn & Fly Sequence
        // =========================================================================
        private void SetupThrustFlySequence()
        {
            FsmUtilHelper.AddFloatVariable(_control, "Angle To Hero", 0f);
            FsmUtilHelper.AddFloatVariable(_control, "Thrust Distance Hero", 0f);

            object thrustTurn = FsmUtilHelper.CreateState(_control, "Thrust Turn");
            FsmUtilHelper.SetStateActions(thrustTurn, new List<object>
            {
                FsmUtilHelper.CreateTk2dPlayAnimationWithEvents("Charge Crossup", "FINISHED"),
                FsmUtilHelper.GetStateAction(_control, "B Slash Hop 2", 2)
            });

            object thrustFly = FsmUtilHelper.CreateState(_control, "Thrust Fly");
            FsmUtilHelper.SetStateActions(thrustFly, new List<object>
            {
                FsmUtilHelper.CreateTk2dPlayAnimation("", "Tele Out"),
                FsmUtilHelper.GetStateAction(_control, "B Slash Hop 2", 2),
                FsmUtilHelper.GetStateAction(_control, "Pose Lean", 2),
                FsmUtilHelper.GetStateAction(_control, "Counter TeleOut", 6),
                FsmUtilHelper.GetStateAction(_control, "Crossup Antic", 4),
                FsmUtilHelper.CreateSetVelocityByScale(6.2554f, 0.7654f, true),
                FsmUtilHelper.CreateWait(0.45f, "FINISHED")
            });

            object thrustFlyEnd = FsmUtilHelper.CreateState(_control, "Thrust Fly End");
            FsmUtilHelper.SetStateActions(thrustFlyEnd, new List<object>
            {
                FsmUtilHelper.CreateWait(0.01f, "FINISHED")
            });

            FsmUtilHelper.AddState(_control, thrustFlyEnd);
            FsmUtilHelper.AddState(_control, thrustFly);
            FsmUtilHelper.AddState(_control, thrustTurn);

            FsmUtilHelper.ChangeTransition(_control, "Charge Recover", "FINISHED", "Thrust Turn");
            FsmUtilHelper.AddTransition(thrustTurn, "FINISHED", "Thrust Fly");
            FsmUtilHelper.AddTransition(thrustFly, "FINISHED", "Thrust Fly End");
            FsmUtilHelper.AddTransition(thrustFlyEnd, "FINISHED", "Tele In");
        }

        // =========================================================================
        // RVA 0x4d68: Phase 3 Focus & Laugh Web Barrage
        // =========================================================================
        private void SetupPhase3FocusSequence()
        {
            FsmUtilHelper.AddAction(_control, "P3 RoarAntic", FsmUtilHelper.GetStateAction(_control, "CrossSlash Antic", 5));

            object p3FocusAntic = FsmUtilHelper.CreateState(_control, "P3 Focus Antic");
            FsmUtilHelper.AddState(_control, p3FocusAntic);
            FsmUtilHelper.SetStateActions(p3FocusAntic, new List<object>
            {
                FsmUtilHelper.CreateTk2dPlayAnimationWithEvents("P2 Shift", "FINISHED"),
                FsmUtilHelper.GetStateAction(_control, "B Slash Hop 2", 2),
                FsmUtilHelper.GetStateAction(_control, "Pose Lean", 2)
            });

            object p3Focus = FsmUtilHelper.CreateState(_control, "P3 Focus");
            FsmUtilHelper.AddState(_control, p3Focus);
            FsmUtilHelper.SetStateActions(p3Focus, new List<object>
            {
                FsmUtilHelper.GetStateAction(_control, "Death Pose", 4),
                FsmUtilHelper.CreateSetInvincible(true, 0, true),
                FsmUtilHelper.CreateTk2dPlayAnimation("", "Laugh"),
                FsmUtilHelper.CreateWait(4.457f, "FINISHED")
            });

            FsmUtilHelper.ChangeTransition(_control, "P3 Roar", "FINISHED", "P3 Focus Antic");
            FsmUtilHelper.AddTransition(p3FocusAntic, "FINISHED", "P3 Focus");
            FsmUtilHelper.AddTransition(p3Focus, "FINISHED", "P3 Restore Recoil");
        }

        // =========================================================================
        // State Entry Dispatcher (Executes Custom FsmStateActions 1:1)
        // =========================================================================
        internal void OnControlStateEntered(string stateName)
        {
            switch (stateName)
            {
                case "Vertical Cut":
                    ExecutePullWebSlash();
                    break;

                case "ComboSlash 6":
                    ExecuteSprayCuts();
                    break;

                case "RapidSlash Air":
                    StartCoroutine(DoFlurryAirCoroutine(4));
                    break;

                case "RapidSlash Loop":
                    StartCoroutine(DoFlurryGroundCoroutine(4));
                    break;

                case "P2 Shift 1":
                    ExecuteDoModCompMethod(2);
                    break;

                case "Quick Slash 1":
                    ExecuteLatticeSlash(1.0f);
                    break;

                case "Thrust Fly End":
                    ExecuteLatticeSlash(3.0f);
                    break;

                case "Jump Slam Swish":
                    ExecuteCircleSpawn(1);
                    break;

                case "Jump Slam Prep":
                    SetDamageHeroDealt(2);
                    break;

                case "Jump Slam Land":
                    SetDamageHeroDealt(1);
                    break;

                case "RK Slash Lines":
                    ExecuteWheelSlash();
                    break;

                case "P3 Focus":
                    StartCoroutine(P3CutSequenceCoroutine());
                    break;
            }
        }

        // =========================================================================
        // Custom Action 1: PullWebSlash & P3Webs (RVA 0x20e0 & 0x520c)
        // =========================================================================
        private void ExecutePullWebSlash()
        {
            bool didP3 = FsmUtilHelper.GetBoolVariableValue(_control, "Did P3 Shift");
            if (didP3)
            {
                StartCoroutine(P3WebsCoroutine());
                return;
            }

            float offset = -12.945f;
            GameObject prefab = GetStartupPoolPrefab(0);
            if (prefab == null) return;

            for (int remaining = 8; remaining > 0; remaining--)
            {
                GameObject s = SpawnFromPool(prefab);
                if (s == null) continue;

                s.transform.position = transform.position + new Vector3(offset, 0f, 0f);
                float flipX = UnityEngine.Random.Range(0, 2) == 0 ? -1f : 1f;
                s.transform.localScale = new Vector3(flipX, 4f, 0f);

                EnableCutComponents(s, enableAudio: true);
                offset += 4.45f;
            }
        }

        private IEnumerator P3WebsCoroutine()
        {
            float p3LaceScale = transform.localScale.x;
            float intOffset = 0f;
            float[] xPositions = new float[19];

            for (int i = 0; i < xPositions.Length; i++)
            {
                if (Mathf.Approximately(p3LaceScale, -1f))
                {
                    xPositions[i] = 32.3673f + intOffset;
                }
                else
                {
                    xPositions[i] = 77.7543f - intOffset;
                }
                intOffset += 3.375f;
            }

            GameObject prefab = GetStartupPoolPrefab(0);
            for (int totalCuts = 18; totalCuts >= 0; totalCuts--)
            {
                if (prefab != null)
                {
                    GameObject s = SpawnFromPool(prefab);
                    if (s != null)
                    {
                        s.transform.position = new Vector3(xPositions[totalCuts], 100.6244f, 0f);
                        EnableCutComponents(s, enableAudio: false, animSpeed: 0.7f);
                        s.transform.localScale = new Vector3(p3LaceScale, 4f, 0f);
                    }
                }
                yield return new WaitForSeconds(0.365f);
            }
        }

        // =========================================================================
        // Custom Action 2: SprayCuts (RVA 0x22d8)
        // =========================================================================
        private void ExecuteSprayCuts()
        {
            bool didP3 = FsmUtilHelper.GetBoolVariableValue(_control, "Did P3 Shift");
            bool didP2 = FsmUtilHelper.GetBoolVariableValue(_control, "Did P2 Shift");

            int count = 3;
            if (didP2) count = 7;
            if (didP3) count = 11;

            float angleOffset = UnityEngine.Random.Range(-20, 20);
            float p2AddScale = UnityEngine.Random.Range(1, 3);
            float p3AddScale = UnityEngine.Random.Range(1.45f, 1.85f);
            if (!didP3) angleOffset = -12.945f;

            GameObject prefab = GetStartupPoolPrefab(0);
            if (prefab == null) return;

            for (int i = count; i > 0; i--)
            {
                GameObject s = Instantiate(prefab);
                if (transform.localScale.x < 0f)
                {
                    s.transform.rotation = Quaternion.Euler(0f, 0f, 342f + angleOffset);
                    s.transform.position = transform.position + new Vector3(-1f, 0f, 0f);
                }
                else
                {
                    s.transform.rotation = Quaternion.Euler(0f, 0f, 90f + angleOffset);
                    s.transform.position = transform.position + new Vector3(1f, 0f, 0f);
                }

                s.transform.localScale = new Vector3(1f, 1f, 1f);
                if (didP2) s.transform.localScale = new Vector3(1f + p2AddScale, 1f, 1f);
                if (didP3) s.transform.localScale = new Vector3(1f + p3AddScale, 1f, 1f);

                EnableCutComponents(s, enableAudio: !didP3);
                angleOffset = UnityEngine.Random.Range(-20, 20);
            }
        }

        // =========================================================================
        // Custom Action 3 & 4: FlurryAir & FlurryGround (RVA 0x54a8 & 0x5720)
        // =========================================================================
        private IEnumerator DoFlurryAirCoroutine(int numSlashes)
        {
            float laceScale = transform.localScale.x;
            Vector3 spawnSpot = transform.childCount > 4 ? transform.GetChild(4).position : transform.position;
            float downshift = 4.6861f;
            GameObject cutPref = GetStartupPoolPrefab(3);

            for (int cutsRemaining = numSlashes; cutsRemaining > 0; cutsRemaining--)
            {
                if (cutPref != null)
                {
                    GameObject pref = Instantiate(cutPref);
                    pref.transform.position = spawnSpot;
                    Vector3 ls = pref.transform.localScale;
                    pref.transform.localScale = new Vector3(1.4f * laceScale, 1.25f, ls.z);
                    pref.transform.position = new Vector3(pref.transform.position.x, pref.transform.position.y - 2f, 0.006f);
                    pref.transform.Translate(new Vector3(8.9562f * laceScale, -1f * downshift, 0f));

                    SetAnimatorSpeed(pref, 1.35f);
                }
                downshift += 0.65f;
                yield return new WaitForSeconds(0.065f);
            }
        }

        private IEnumerator DoFlurryGroundCoroutine(int numSlashes)
        {
            float laceScale = transform.localScale.x;
            Vector3 spawnSpot = transform.childCount > 4 ? transform.GetChild(4).position : transform.position;
            GameObject cutPref = GetStartupPoolPrefab(3);
            int ind = 0;

            for (int cutsRemaining = numSlashes; cutsRemaining > 0; cutsRemaining--)
            {
                if (cutPref != null)
                {
                    GameObject pref = Instantiate(cutPref);
                    pref.transform.position = new Vector3(
                        spawnSpot.x + 10.2f * laceScale,
                        spawnSpot.y + 2.4f,
                        0.006f);

                    float rotZ;
                    if (Mathf.Approximately(laceScale, 1f))
                    {
                        pref.transform.localScale = new Vector3(-1.75f, -2f, pref.transform.localScale.z);
                        rotZ = FlurryZAnglesPosScale[ind % FlurryZAnglesPosScale.Length];
                    }
                    else
                    {
                        pref.transform.localScale = new Vector3(1.75f * laceScale, -2f, pref.transform.localScale.z);
                        rotZ = FlurryZAngles[ind % FlurryZAngles.Length];
                    }

                    Vector3 euler = pref.transform.eulerAngles;
                    pref.transform.eulerAngles = new Vector3(euler.x, euler.y, rotZ);

                    SetAnimatorSpeed(pref, 1.351f);
                }
                ind++;
                yield return new WaitForSeconds(0.5575f);
            }
        }

        // =========================================================================
        // Custom Action 5: CircleSpawn (RVA 0x2650)
        // =========================================================================
        private void ExecuteCircleSpawn(int choice)
        {
            if (choice != 1) return;
            GameObject prefab = GetStartupPoolPrefab(0);
            if (prefab == null) return;

            float xOff = 2.0f;
            float yPos = transform.position.y - 1.0f;
            float scaleX = transform.localScale.x;

            for (int i = 0; i < 3; i++)
            {
                Vector3 pos = new Vector3(transform.position.x + xOff * scaleX, yPos, 0f);
                SpawnFromPool(prefab, pos, Quaternion.identity);
                xOff += 3.0f;
                yPos -= 3.0f;
            }
        }

        // =========================================================================
        // Custom Action 6: WheelSlash, ExtraWheels & SfxWheel (RVA 0x2710)
        // =========================================================================
        private void ExecuteWheelSlash()
        {
            bool didP2 = FsmUtilHelper.GetBoolVariableValue(_control, "Did P2 Shift");
            bool didP3 = FsmUtilHelper.GetBoolVariableValue(_control, "Did P3 Shift");

            float[] a = WheelAngles;
            float[] x = (didP2 || didP3) ? WheelXOffsetsP2P3 : new float[5];
            float[] y = (didP2 || didP3) ? WheelYOffsets : new float[5];
            float[] s = (didP2 || didP3) ? WheelScalesP2P3 : WheelScalesP1;

            if (didP3) StartCoroutine(ExtraWheelsCoroutine());
            SpawnWheelRing(a, x, y, s, 0f);
            if (didP3) StartCoroutine(ExtraWheelsCoroutine());
        }

        private void SpawnWheelRing(float[] a, float[] x, float[] y, float[] s, float extraXOffset)
        {
            GameObject pref = GetStartupPoolPrefab(3);
            GameObject heroGo = GetHeroGameObject();
            if (pref == null || heroGo == null) return;

            Transform hornet = heroGo.transform;
            for (int i = 0; i < 5; i++)
            {
                Vector3 spawnPos = new Vector3(
                    hornet.position.x + x[i] + extraXOffset,
                    hornet.position.y + y[i],
                    -0.77f);

                GameObject sp = SpawnFromPool(pref, spawnPos, Quaternion.identity);
                if (sp == null) continue;

                SetAnimatorSpeed(sp, 0.9f);

                float absS = Mathf.Abs(s[i]);
                sp.transform.localScale = new Vector3(s[i], absS, absS);
                Vector3 euler = sp.transform.eulerAngles;
                sp.transform.eulerAngles = new Vector3(euler.x, euler.y, a[i]);

                if (i == 0 && WhiteKnightLaceMobile.AudioSourceType != null)
                {
                    Component aud = sp.GetComponent(WhiteKnightLaceMobile.AudioSourceType)
                                 ?? sp.AddComponent(WhiteKnightLaceMobile.AudioSourceType);
                    if (aud != null)
                    {
                        FsmUtilHelper.SetProperty(aud, "playOnAwake", false);
                        UnityEngine.Object clip = GetComboSlash4Clip(2);
                        if (clip != null) FsmUtilHelper.SetProperty(aud, "clip", clip);
                        StartCoroutine(SfxWheelCoroutine(aud));
                    }
                }
            }
        }

        private IEnumerator ExtraWheelsCoroutine()
        {
            yield return new WaitForSeconds(0.5f);
            float mult = UnityEngine.Random.Range(0, 2) == 0 ? -1f : 1f;

            for (int n = 0; n < 2; n++)
            {
                float offEX = UnityEngine.Random.Range(2f, 7f) * mult;
                SpawnWheelRing(WheelAngles, WheelXOffsetsP2P3, WheelYOffsets, WheelScalesP2P3, offEX);
                yield return new WaitForSeconds(0.5f);
                mult *= -1f;
            }
        }

        private IEnumerator SfxWheelCoroutine(Component aud)
        {
            if (aud == null) yield break;
            FsmUtilHelper.InvokeMethod(aud, "Play");
            yield return new WaitForSeconds(1.0f);

            UnityEngine.Object impactClip = GetSlashSlamImpactClip();
            if (impactClip != null && aud != null)
            {
                FsmUtilHelper.SetProperty(aud, "clip", impactClip);
                FsmUtilHelper.InvokeMethod(aud, "Play");
            }
        }

        // =========================================================================
        // Custom Action 7: LatticeSlash (RVA 0x2a34)
        // =========================================================================
        private void ExecuteLatticeSlash(float scl)
        {
            float[] scales = { -scl, -scl, scl, -scl, scl };
            GameObject pref = GetStartupPoolPrefab(3);
            GameObject heroGo = GetHeroGameObject();
            if (pref == null || heroGo == null) return;

            Transform hornet = heroGo.transform;
            for (int i = 0; i < 5; i++)
            {
                Vector3 pos = new Vector3(hornet.position.x, hornet.position.y, -0.77f);
                GameObject sp = SpawnFromPool(pref, pos, Quaternion.identity);
                if (sp == null) continue;

                SetAnimatorSpeed(sp, 1.0f);

                float absS = Mathf.Abs(scales[i]);
                sp.transform.localScale = new Vector3(scales[i], absS, absS);
                Vector3 euler = sp.transform.eulerAngles;
                sp.transform.eulerAngles = new Vector3(euler.x, euler.y, WheelAngles[i]);

                if (hornet.position.y <= 105f && scales[i] > 1.0f)
                {
                    Vector3 p = sp.transform.position;
                    sp.transform.position = new Vector3(p.x, p.y + 4.25f, p.z);
                }
            }
        }

        // =========================================================================
        // Custom Action 8: DoModCompMethod (RVA 0x2bdc)
        // =========================================================================
        private void ExecuteDoModCompMethod(int index)
        {
            if (index == 2)
            {
                ModifyCounterAndRapidAir();
            }
            else if (index == 3)
            {
                ModifyBombSlashAndFall();
            }
        }

        // =========================================================================
        // Custom Action 9: P3Cut (CutSequence, LRFast, RLFast - RVA 0x2c80)
        // =========================================================================
        private IEnumerator P3CutSequenceCoroutine()
        {
            StartCoroutine(LRFastCoroutine());
            yield return new WaitForSeconds(1.06f);
            StartCoroutine(RLFastCoroutine());
            yield return new WaitForSeconds(2.1234f);
            SpawnP3FinalTripleCut();
        }

        private IEnumerator LRFastCoroutine()
        {
            GameObject pref = GetStartupPoolPrefab(0);
            if (pref == null) yield break;

            float toNext = 0f;
            for (int i = 0; i < 10; i++)
            {
                for (int e = 0; e < 3; e++)
                {
                    GameObject sp = SpawnFromPool(pref);
                    if (sp != null)
                    {
                        EnableCutComponents(sp, enableAudio: false, animSpeed: 1.225f);
                        sp.transform.localScale = new Vector3(1f, 4f, sp.transform.localScale.z);
                        sp.transform.position = new Vector3(32.3673f + toNext, 100.6244f, 0f);
                    }
                    toNext += 1.25f;
                    yield return new WaitForSeconds(0.1f);
                }
                toNext += 4.785f;
                yield return new WaitForSeconds(0.3456f);
            }
        }

        private IEnumerator RLFastCoroutine()
        {
            GameObject pref = GetStartupPoolPrefab(0);
            if (pref == null) yield break;

            float toNext = 0f;
            for (int i = 0; i < 13; i++)
            {
                for (int e = 0; e < 3; e++)
                {
                    GameObject sp = SpawnFromPool(pref);
                    if (sp != null)
                    {
                        EnableCutComponents(sp, enableAudio: false, animSpeed: 1.225f);
                        sp.transform.localScale = new Vector3(-1f, 4f, sp.transform.localScale.z);
                        sp.transform.position = new Vector3(77.7543f - toNext, 100.6244f, 0f);
                    }
                    toNext += 1.25f;
                    yield return new WaitForSeconds(0.1f);
                }
                toNext += 3.785f;
                yield return new WaitForSeconds(0.1912f);
            }
        }

        private void SpawnP3FinalTripleCut()
        {
            GameObject pref = GetStartupPoolPrefab(0);
            if (pref == null) return;

            GameObject s1 = SpawnFromPool(pref);
            if (s1 != null)
            {
                s1.transform.localScale = new Vector3(2.5f, 2.5f, 1f);
                s1.transform.localPosition = new Vector3(47.7729f, 105.5232f, 0f);
                EnableCutComponents(s1, enableAudio: false, animSpeed: 0.7f);
            }

            GameObject s2 = SpawnFromPool(pref);
            if (s2 != null)
            {
                s2.transform.localScale = new Vector3(-2.5f, 2.5f, 1f);
                s2.transform.localPosition = new Vector3(71.3753f, 105.5232f, 0f);
                EnableCutComponents(s2, enableAudio: false, animSpeed: 0.7f);
            }

            GameObject s3 = SpawnFromPool(pref);
            if (s3 != null)
            {
                s3.transform.localScale = new Vector3(-2.5f, 2.5f, 1f);
                s3.transform.localPosition = new Vector3(52.7074f, 105.5232f, 0f);
                EnableCutComponents(s3, enableAudio: false, animSpeed: 0.7f);
            }
        }

        // =========================================================================
        // Object Pool & Component Helpers
        // =========================================================================
        private GameObject GetStartupPoolPrefab(int index)
        {
            try
            {
                Component pool = GetComponent(WhiteKnightLaceMobile.PersonalObjectPoolType);
                IList list = FsmUtilHelper.GetField(pool, "startupPool") as IList;
                if (list != null && index >= 0 && index < list.Count)
                {
                    return FsmUtilHelper.GetField(list[index], "prefab") as GameObject;
                }
            }
            catch { }
            return index == 3 ? (_wildSlashClone ?? WhiteKnightLaceMobile.SlashBladePrefab) : _cutPrefab;
        }

        private GameObject SpawnFromPool(GameObject prefab, Vector3? pos = null, Quaternion? rot = null)
        {
            if (prefab == null) return null;
            try
            {
                if (WhiteKnightLaceMobile.ObjectPoolType != null)
                {
                    if (pos.HasValue && rot.HasValue)
                    {
                        MethodInfo spawnPos = WhiteKnightLaceMobile.ObjectPoolType.GetMethod("Spawn",
                            new[] { typeof(GameObject), typeof(Transform), typeof(Vector3), typeof(Quaternion) });
                        if (spawnPos != null)
                        {
                            GameObject res = spawnPos.Invoke(null, new object[] { prefab, null, pos.Value, rot.Value }) as GameObject;
                            if (res != null) return res;
                        }
                    }
                    else
                    {
                        MethodInfo spawnSimple = WhiteKnightLaceMobile.ObjectPoolType.GetMethod("Spawn", new[] { typeof(GameObject) });
                        if (spawnSimple != null)
                        {
                            GameObject res = spawnSimple.Invoke(null, new object[] { prefab }) as GameObject;
                            if (res != null) return res;
                        }
                    }
                }
            }
            catch { }

            GameObject fallback = Instantiate(prefab, pos ?? Vector3.zero, rot ?? Quaternion.identity);
            fallback.SetActive(true);
            return fallback;
        }

        private static void SetAnimatorSpeed(GameObject go, float speed)
        {
            if (go == null || WhiteKnightLaceMobile.AnimatorType == null) return;
            Component anim = go.GetComponent(WhiteKnightLaceMobile.AnimatorType);
            if (anim != null) FsmUtilHelper.SetProperty(anim, "speed", speed);
        }

        private void EnableCutComponents(GameObject cutGo, bool enableAudio, float? animSpeed = null)
        {
            if (cutGo == null) return;
            try
            {
                if (WhiteKnightLaceMobile.Tk2dSpriteType != null)
                {
                    Behaviour spr = cutGo.GetComponent(WhiteKnightLaceMobile.Tk2dSpriteType) as Behaviour;
                    if (spr != null) spr.enabled = true;
                }

                if (WhiteKnightLaceMobile.AnimatorType != null)
                {
                    Behaviour anim = cutGo.GetComponent(WhiteKnightLaceMobile.AnimatorType) as Behaviour;
                    if (anim != null)
                    {
                        if (animSpeed.HasValue) FsmUtilHelper.SetProperty(anim, "speed", animSpeed.Value);
                        anim.enabled = true;
                    }
                }

                if (WhiteKnightLaceMobile.PolygonCollider2DType != null)
                {
                    Behaviour poly = cutGo.GetComponent(WhiteKnightLaceMobile.PolygonCollider2DType) as Behaviour;
                    if (poly != null) poly.enabled = true;
                }

                if (WhiteKnightLaceMobile.AudioSourceType != null)
                {
                    Behaviour aud = cutGo.GetComponent(WhiteKnightLaceMobile.AudioSourceType) as Behaviour;
                    if (aud != null) aud.enabled = enableAudio;
                }
            }
            catch { }
        }

        private void SetDamageHeroDealt(int damage)
        {
            try
            {
                if (WhiteKnightLaceMobile.DamageHeroType == null) return;
                Component dh = GetComponent(WhiteKnightLaceMobile.DamageHeroType);
                if (dh != null) FsmUtilHelper.SetField(dh, "damageDealt", damage);
            }
            catch { }
        }

        internal UnityEngine.Object GetComboSlash4Clip(int clipIndex)
        {
            try
            {
                object act = FsmUtilHelper.GetStateAction(_control, "ComboSlash 4", 5);
                Array clips = FsmUtilHelper.GetField(act, "audioClips") as Array;
                if (clips != null && clipIndex >= 0 && clipIndex < clips.Length)
                {
                    return clips.GetValue(clipIndex) as UnityEngine.Object;
                }
            }
            catch { }
            return null;
        }

        private UnityEngine.Object GetSlashSlamImpactClip()
        {
            try
            {
                object act = FsmUtilHelper.GetStateAction(_control, "Slash Slam", 3);
                object fsmObj = FsmUtilHelper.GetField(act, "audioClip");
                return FsmUtilHelper.GetField(fsmObj, "value") as UnityEngine.Object;
            }
            catch { }
            return null;
        }

        private static GameObject GetHeroGameObject()
        {
            try
            {
                object hc = WhiteKnightLaceMobile.HeroControllerType?
                    .GetProperty("instance", BindingFlags.Public | BindingFlags.Static)?
                    .GetValue(null, null);
                return (hc as Component)?.gameObject;
            }
            catch { }
            return null;
        }

        private static Component LocateMyFSM(GameObject go, string fsmName)
        {
            if (go == null || WhiteKnightLaceMobile.PlayMakerFsmType == null) return null;
            try
            {
                if (WhiteKnightLaceMobile.FsmUtilityType != null)
                {
                    MethodInfo locate = WhiteKnightLaceMobile.FsmUtilityType.GetMethod("LocateMyFSM", new[] { typeof(GameObject), typeof(string) });
                    if (locate != null) return locate.Invoke(null, new object[] { go, fsmName }) as Component;
                }

                Component[] fsms = go.GetComponents(WhiteKnightLaceMobile.PlayMakerFsmType);
                foreach (Component fsm in fsms)
                {
                    string name = fsm.GetType().GetProperty("FsmName")?.GetValue(fsm, null) as string;
                    if (name == fsmName) return fsm;
                }
            }
            catch { }
            return null;
        }
    }

    /// <summary>
    /// Reflection-backed replacement for Silksong.FsmUtil and PlayMaker action builders.
    /// Compiles without requiring PlayMaker.dll or Silksong.FsmUtil.dll at build time.
    /// </summary>
    internal static class FsmUtilHelper
    {
        public static object GetField(object obj, string fieldName)
        {
            if (obj == null) return null;
            FieldInfo fi = AccessTools.Field(obj.GetType(), fieldName);
            return fi?.GetValue(obj);
        }

        public static void SetField(object obj, string fieldName, object value)
        {
            if (obj == null) return;
            FieldInfo fi = AccessTools.Field(obj.GetType(), fieldName);
            fi?.SetValue(obj, value);
        }

        public static object GetProperty(object obj, string propName)
        {
            if (obj == null) return null;
            PropertyInfo pi = AccessTools.Property(obj.GetType(), propName);
            return pi?.GetValue(obj, null);
        }

        public static void SetProperty(object obj, string propName, object value)
        {
            if (obj == null) return;
            PropertyInfo pi = AccessTools.Property(obj.GetType(), propName);
            pi?.SetValue(obj, value, null);
        }

        public static object InvokeMethod(object obj, string methodName, params object[] args)
        {
            if (obj == null) return null;
            Type[] argTypes = args != null ? args.Select(a => a.GetType()).ToArray() : Type.EmptyTypes;
            MethodInfo mi = AccessTools.Method(obj.GetType(), methodName, argTypes);
            return mi?.Invoke(obj, args);
        }

        public static object GetFsm(Component fsmComp)
        {
            if (fsmComp == null) return null;
            return GetField(fsmComp, "fsm") ?? GetProperty(fsmComp, "Fsm");
        }

        public static object GetVariables(Component fsmComp)
        {
            if (fsmComp == null) return null;
            return GetProperty(fsmComp, "FsmVariables") ?? GetProperty(GetFsm(fsmComp), "Variables");
        }

        public static object GetEvent(string eventName)
        {
            if (string.IsNullOrEmpty(eventName) || WhiteKnightLaceMobile.FsmEventType == null) return null;
            MethodInfo m = WhiteKnightLaceMobile.FsmEventType.GetMethod("GetFsmEvent", new[] { typeof(string) });
            return m?.Invoke(null, new object[] { eventName });
        }

        public static object CreateOwnerDefaultSelf()
        {
            if (WhiteKnightLaceMobile.FsmOwnerDefaultType == null) return null;
            object od = Activator.CreateInstance(WhiteKnightLaceMobile.FsmOwnerDefaultType);
            if (WhiteKnightLaceMobile.FsmOwnerOptionType != null)
            {
                SetField(od, "ownerOption", Enum.ToObject(WhiteKnightLaceMobile.FsmOwnerOptionType, 0));
            }
            return od;
        }

        public static object CreateOwnerDefaultSpecify(GameObject go)
        {
            if (WhiteKnightLaceMobile.FsmOwnerDefaultType == null) return null;
            object od = Activator.CreateInstance(WhiteKnightLaceMobile.FsmOwnerDefaultType);
            if (WhiteKnightLaceMobile.FsmOwnerOptionType != null)
            {
                SetField(od, "ownerOption", Enum.ToObject(WhiteKnightLaceMobile.FsmOwnerOptionType, 1));
            }
            SetField(od, "gameObject", ToFsmGameObject(go));
            return od;
        }

        public static object ToFsmFloat(float val)
        {
            if (WhiteKnightLaceMobile.FsmFloatType == null) return null;
            object f = Activator.CreateInstance(WhiteKnightLaceMobile.FsmFloatType);
            SetField(f, "value", val);
            return f;
        }

        public static object ToFsmInt(int val)
        {
            if (WhiteKnightLaceMobile.FsmIntType == null) return null;
            object i = Activator.CreateInstance(WhiteKnightLaceMobile.FsmIntType);
            SetField(i, "value", val);
            return i;
        }

        public static object ToFsmBool(bool val)
        {
            if (WhiteKnightLaceMobile.FsmBoolType == null) return null;
            object b = Activator.CreateInstance(WhiteKnightLaceMobile.FsmBoolType);
            SetField(b, "value", val);
            return b;
        }

        public static object ToFsmString(string val)
        {
            if (WhiteKnightLaceMobile.FsmStringType == null) return null;
            object s = Activator.CreateInstance(WhiteKnightLaceMobile.FsmStringType);
            SetField(s, "value", val ?? "");
            return s;
        }

        public static object ToFsmGameObject(GameObject go)
        {
            if (WhiteKnightLaceMobile.FsmGameObjectType == null) return null;
            object g = Activator.CreateInstance(WhiteKnightLaceMobile.FsmGameObjectType);
            SetField(g, "value", go);
            return g;
        }

        public static object ToFsmVector2(Vector2 vec)
        {
            if (WhiteKnightLaceMobile.FsmVector2Type == null) return null;
            object v = Activator.CreateInstance(WhiteKnightLaceMobile.FsmVector2Type);
            SetField(v, "value", vec);
            return v;
        }

        public static object GetBoolVariable(Component fsmComp, string name)
        {
            object vars = GetVariables(fsmComp);
            if (vars == null) return null;
            MethodInfo find = vars.GetType().GetMethod("FindFsmBool", new[] { typeof(string) })
                           ?? vars.GetType().GetMethod("GetFsmBool", new[] { typeof(string) });
            return find?.Invoke(vars, new object[] { name });
        }

        public static bool GetBoolVariableValue(Component fsmComp, string name)
        {
            object fsmBool = GetBoolVariable(fsmComp, name);
            if (fsmBool == null) return false;
            object val = GetField(fsmBool, "value") ?? GetProperty(fsmBool, "Value");
            return val is bool b && b;
        }

        public static void SetIntVariable(Component fsmComp, string name, int value)
        {
            object vars = GetVariables(fsmComp);
            if (vars == null) return;
            MethodInfo find = vars.GetType().GetMethod("FindFsmInt", new[] { typeof(string) })
                           ?? vars.GetType().GetMethod("GetFsmInt", new[] { typeof(string) });
            object fsmInt = find?.Invoke(vars, new object[] { name });
            if (fsmInt != null) SetField(fsmInt, "value", value);
        }

        public static object AddFloatVariable(Component fsmComp, string name, float value)
        {
            if (WhiteKnightLaceMobile.FsmFloatType == null) return null;
            object vars = GetVariables(fsmComp);
            if (vars == null) return null;

            object existing = (vars.GetType().GetMethod("FindFsmFloat", new[] { typeof(string) })
                ?.Invoke(vars, new object[] { name }));
            if (existing != null)
            {
                SetField(existing, "value", value);
                return existing;
            }

            object nf = Activator.CreateInstance(WhiteKnightLaceMobile.FsmFloatType);
            SetField(nf, "name", name);
            SetField(nf, "value", value);

            Array arr = GetField(vars, "floatVariables") as Array;
            SetField(vars, "floatVariables", AppendArray(WhiteKnightLaceMobile.FsmFloatType, arr, nf));
            return nf;
        }

        public static object AddIntVariable(Component fsmComp, string name, int value)
        {
            if (WhiteKnightLaceMobile.FsmIntType == null) return null;
            object vars = GetVariables(fsmComp);
            if (vars == null) return null;

            object existing = (vars.GetType().GetMethod("FindFsmInt", new[] { typeof(string) })
                ?.Invoke(vars, new object[] { name }));
            if (existing != null)
            {
                SetField(existing, "value", value);
                return existing;
            }

            object ni = Activator.CreateInstance(WhiteKnightLaceMobile.FsmIntType);
            SetField(ni, "name", name);
            SetField(ni, "value", value);

            Array arr = GetField(vars, "intVariables") as Array;
            SetField(vars, "intVariables", AppendArray(WhiteKnightLaceMobile.FsmIntType, arr, ni));
            return ni;
        }

        public static object CreateState(Component fsmComp, string stateName)
        {
            object fsm = GetFsm(fsmComp);
            if (fsm == null || WhiteKnightLaceMobile.FsmStateType == null) return null;
            object st = Activator.CreateInstance(WhiteKnightLaceMobile.FsmStateType, new object[] { fsm });
            SetField(st, "name", stateName);
            return st;
        }

        public static object GetState(Component fsmComp, string stateName)
        {
            object fsm = GetFsm(fsmComp);
            if (fsm == null) return null;
            Array states = (GetField(fsm, "states") ?? GetProperty(fsm, "States")) as Array;
            if (states == null) return null;
            foreach (object s in states)
            {
                string n = (GetField(s, "name") ?? GetProperty(s, "Name")) as string;
                if (n == stateName) return s;
            }
            return null;
        }

        public static void AddState(Component fsmComp, object state)
        {
            object fsm = GetFsm(fsmComp);
            if (fsm == null || state == null || WhiteKnightLaceMobile.FsmStateType == null) return;
            Array states = (GetField(fsm, "states") ?? GetProperty(fsm, "States")) as Array;
            SetField(fsm, "states", AppendArray(WhiteKnightLaceMobile.FsmStateType, states, state));
        }

        public static object GetStateAction(Component fsmComp, string stateName, int index)
        {
            return GetStateAction(GetState(fsmComp, stateName), index);
        }

        public static object GetStateAction(object state, int index)
        {
            if (state == null) return null;
            Array actions = (GetProperty(state, "Actions") ?? GetField(state, "actions")) as Array;
            if (actions != null && index >= 0 && index < actions.Length)
            {
                return actions.GetValue(index);
            }
            return null;
        }

        public static void SetStateActions(object state, IList<object> actionsList)
        {
            if (state == null || WhiteKnightLaceMobile.FsmStateActionType == null) return;
            var valid = actionsList.Where(a => a != null).ToList();
            Array arr = Array.CreateInstance(WhiteKnightLaceMobile.FsmStateActionType, valid.Count);
            for (int i = 0; i < valid.Count; i++) arr.SetValue(valid[i], i);
            SetProperty(state, "Actions", arr);
            MethodInfo saveActions = state.GetType().GetMethod("SaveActions");
            saveActions?.Invoke(state, null);
        }

        public static void AddAction(Component fsmComp, string stateName, object action)
        {
            object state = GetState(fsmComp, stateName);
            if (state == null || action == null || WhiteKnightLaceMobile.FsmStateActionType == null) return;
            Array actions = (GetProperty(state, "Actions") ?? GetField(state, "actions")) as Array;
            Array updated = AppendArray(WhiteKnightLaceMobile.FsmStateActionType, actions, action);
            SetProperty(state, "Actions", updated);
            state.GetType().GetMethod("SaveActions")?.Invoke(state, null);
        }

        public static void InsertAction(Component fsmComp, string stateName, int index, object action)
        {
            object state = GetState(fsmComp, stateName);
            if (state == null || action == null || WhiteKnightLaceMobile.FsmStateActionType == null) return;
            Array actions = (GetProperty(state, "Actions") ?? GetField(state, "actions")) as Array;
            int len = actions != null ? actions.Length : 0;
            int clamped = Mathf.Clamp(index, 0, len);
            Array updated = Array.CreateInstance(WhiteKnightLaceMobile.FsmStateActionType, len + 1);
            for (int i = 0; i < clamped; i++) updated.SetValue(actions.GetValue(i), i);
            updated.SetValue(action, clamped);
            for (int i = clamped; i < len; i++) updated.SetValue(actions.GetValue(i), i + 1);
            SetProperty(state, "Actions", updated);
            state.GetType().GetMethod("SaveActions")?.Invoke(state, null);
        }

        public static void AddTransition(Component fsmComp, string stateName, string eventName, string toState)
        {
            AddTransition(GetState(fsmComp, stateName), eventName, toState);
        }

        public static void AddTransition(object state, string eventName, string toState)
        {
            if (state == null || WhiteKnightLaceMobile.FsmTransitionType == null) return;
            object tr = Activator.CreateInstance(WhiteKnightLaceMobile.FsmTransitionType);
            SetField(tr, "fsmEvent", GetEvent(eventName));
            SetField(tr, "toState", toState);

            Array trans = (GetProperty(state, "Transitions") ?? GetField(state, "transitions")) as Array;
            SetProperty(state, "Transitions", AppendArray(WhiteKnightLaceMobile.FsmTransitionType, trans, tr));
        }

        public static void ChangeTransition(Component fsmComp, string stateName, string eventName, string toState)
        {
            object state = GetState(fsmComp, stateName);
            if (state == null) return;
            Array trans = (GetProperty(state, "Transitions") ?? GetField(state, "transitions")) as Array;
            if (trans == null) return;
            foreach (object tr in trans)
            {
                object ev = GetField(tr, "fsmEvent") ?? GetProperty(tr, "FsmEvent");
                string evName = (GetField(ev, "name") ?? GetProperty(ev, "Name")) as string;
                if (evName == eventName)
                {
                    SetField(tr, "toState", toState);
                    return;
                }
            }
        }

        public static void AppendSendRandomEventV3(object action, string eventName, float weight, object trackInt, int eventMax, object missedInt, int missedMax)
        {
            if (action == null) return;
            SetField(action, "events", AppendArray(WhiteKnightLaceMobile.FsmEventType, GetField(action, "events") as Array, GetEvent(eventName)));
            SetField(action, "weights", AppendArray(WhiteKnightLaceMobile.FsmFloatType, GetField(action, "weights") as Array, ToFsmFloat(weight)));
            SetField(action, "trackingInts", AppendArray(WhiteKnightLaceMobile.FsmIntType, GetField(action, "trackingInts") as Array, trackInt));
            SetField(action, "eventMax", AppendArray(WhiteKnightLaceMobile.FsmIntType, GetField(action, "eventMax") as Array, ToFsmInt(eventMax)));
            SetField(action, "trackingIntsMissed", AppendArray(WhiteKnightLaceMobile.FsmIntType, GetField(action, "trackingIntsMissed") as Array, missedInt));
            SetField(action, "missedMax", AppendArray(WhiteKnightLaceMobile.FsmIntType, GetField(action, "missedMax") as Array, ToFsmInt(missedMax)));
        }

        private static Array AppendArray(Type elemType, Array existing, object item)
        {
            if (elemType == null) return existing;
            int len = existing != null ? existing.Length : 0;
            Array res = Array.CreateInstance(elemType, len + 1);
            if (existing != null && len > 0) Array.Copy(existing, res, len);
            res.SetValue(item, len);
            return res;
        }

        // --- PlayMaker Action Builders ---

        public static object CreateSetVelocityByScale(float speed, float ySpeed, bool everyFrame)
        {
            if (WhiteKnightLaceMobile.ActSetVelocityByScale == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActSetVelocityByScale);
            SetField(a, "gameObject", CreateOwnerDefaultSelf());
            SetField(a, "speed", ToFsmFloat(speed));
            SetField(a, "ySpeed", ToFsmFloat(ySpeed));
            SetField(a, "everyFrame", everyFrame);
            return a;
        }

        public static object CreateSetVelocity2d(float x, float y, bool everyFrame)
        {
            if (WhiteKnightLaceMobile.ActSetVelocity2d == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActSetVelocity2d);
            SetField(a, "gameObject", CreateOwnerDefaultSelf());
            SetField(a, "vector", ToFsmVector2(new Vector2(x, y)));
            SetField(a, "x", ToFsmFloat(x));
            SetField(a, "y", ToFsmFloat(y));
            SetField(a, "everyFrame", everyFrame);
            return a;
        }

        public static object CreateDecelerateXY(float decelX, float decelY, bool brakeOnExit)
        {
            if (WhiteKnightLaceMobile.ActDecelerateXY == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActDecelerateXY);
            SetField(a, "gameObject", CreateOwnerDefaultSelf());
            SetField(a, "decelerationX", ToFsmFloat(decelX));
            SetField(a, "decelerationY", ToFsmFloat(decelY));
            SetField(a, "brakeOnExit", brakeOnExit);
            return a;
        }

        public static object CreateTk2dPlayAnimation(string animLibName, string clipName)
        {
            if (WhiteKnightLaceMobile.ActTk2dPlayAnimation == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActTk2dPlayAnimation);
            SetField(a, "gameObject", CreateOwnerDefaultSelf());
            SetField(a, "animLibName", ToFsmString(animLibName));
            SetField(a, "clipName", ToFsmString(clipName));
            return a;
        }

        public static object CreateTk2dPlayAnimationWithEvents(string clipName, string completeEvent)
        {
            if (WhiteKnightLaceMobile.ActTk2dPlayAnimationWithEvents == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActTk2dPlayAnimationWithEvents);
            SetField(a, "gameObject", CreateOwnerDefaultSelf());
            SetField(a, "clipName", ToFsmString(clipName));
            SetField(a, "animationCompleteEvent", GetEvent(completeEvent));
            return a;
        }

        public static object CreateTk2dWatchAnimationEvents(string completeEvent)
        {
            if (WhiteKnightLaceMobile.ActTk2dWatchAnimationEvents == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActTk2dWatchAnimationEvents);
            SetField(a, "gameObject", CreateOwnerDefaultSelf());
            SetField(a, "animationCompleteEvent", GetEvent(completeEvent));
            return a;
        }

        public static object CreateWait(float time, string finishEvent)
        {
            if (WhiteKnightLaceMobile.ActWait == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActWait);
            SetField(a, "time", ToFsmFloat(time));
            SetField(a, "finishEvent", GetEvent(finishEvent));
            return a;
        }

        public static object CreateSetRecoilSpeed(float speed)
        {
            if (WhiteKnightLaceMobile.ActSetRecoilSpeed == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActSetRecoilSpeed);
            SetField(a, "target", CreateOwnerDefaultSelf());
            SetField(a, "newRecoilSpeed", ToFsmFloat(speed));
            return a;
        }

        public static object CreateSetRecoilBlocked(bool up, bool down, bool left, bool right)
        {
            if (WhiteKnightLaceMobile.ActSetRecoilBlocked == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActSetRecoilBlocked);
            SetField(a, "Target", CreateOwnerDefaultSelf());
            SetField(a, "IsUpBlocked", ToFsmBool(up));
            SetField(a, "IsDownBlocked", ToFsmBool(down));
            SetField(a, "IsLeftBlocked", ToFsmBool(left));
            SetField(a, "IsRightBlocked", ToFsmBool(right));
            return a;
        }

        public static object CreateGetAngleToTarget2D(GameObject target, object storeAngle, bool everyFrame)
        {
            if (WhiteKnightLaceMobile.ActGetAngleToTarget2D == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActGetAngleToTarget2D);
            SetField(a, "gameObject", CreateOwnerDefaultSelf());
            SetField(a, "target", ToFsmGameObject(target));
            SetField(a, "offsetX", ToFsmFloat(0f));
            SetField(a, "offsetY", ToFsmFloat(0f));
            SetField(a, "storeAngle", storeAngle);
            SetField(a, "everyFrame", everyFrame);
            return a;
        }

        public static object CreateRotateTo(object targetAngleFsmFloat, float speed)
        {
            if (WhiteKnightLaceMobile.ActRotateTo == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActRotateTo);
            SetField(a, "gameObject", CreateOwnerDefaultSelf());
            SetField(a, "targetAngle", targetAngleFsmFloat);
            SetField(a, "speed", ToFsmFloat(speed));
            return a;
        }

        public static object CreateBoolTest(object boolVar, string isTrueEvent, string isFalseEvent, bool everyFrame)
        {
            if (WhiteKnightLaceMobile.ActBoolTest == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActBoolTest);
            SetField(a, "boolVariable", boolVar);
            if (!string.IsNullOrEmpty(isTrueEvent)) SetField(a, "isTrue", GetEvent(isTrueEvent));
            if (!string.IsNullOrEmpty(isFalseEvent)) SetField(a, "isFalse", GetEvent(isFalseEvent));
            SetField(a, "everyFrame", everyFrame);
            return a;
        }

        public static object CreateGetXDistance(GameObject target, object storeResult, bool everyFrame)
        {
            if (WhiteKnightLaceMobile.ActGetXDistance == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActGetXDistance);
            SetField(a, "gameObject", CreateOwnerDefaultSelf());
            SetField(a, "target", ToFsmGameObject(target));
            SetField(a, "storeResult", storeResult);
            SetField(a, "everyFrame", everyFrame);
            return a;
        }

        public static object CreateFloatCompare(object float1, object float2, float tolerance, string equalEvent, string lessEvent, string greaterEvent, bool everyFrame)
        {
            if (WhiteKnightLaceMobile.ActFloatCompare == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActFloatCompare);
            SetField(a, "float1", float1);
            SetField(a, "float2", float2);
            SetField(a, "tolerance", ToFsmFloat(tolerance));
            if (!string.IsNullOrEmpty(equalEvent)) SetField(a, "equal", GetEvent(equalEvent));
            if (!string.IsNullOrEmpty(lessEvent)) SetField(a, "lessThan", GetEvent(lessEvent));
            if (!string.IsNullOrEmpty(greaterEvent)) SetField(a, "greaterThan", GetEvent(greaterEvent));
            SetField(a, "everyFrame", everyFrame);
            return a;
        }

        public static object CreateSendEventByName(object eventTarget, string sendEvent, float delay)
        {
            if (WhiteKnightLaceMobile.ActSendEventByName == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActSendEventByName);
            SetField(a, "eventTarget", eventTarget);
            SetField(a, "sendEvent", ToFsmString(sendEvent));
            SetField(a, "delay", ToFsmFloat(delay));
            SetField(a, "everyFrame", false);
            return a;
        }

        public static object CreateGetPosition2D(object storeY, bool everyFrame)
        {
            if (WhiteKnightLaceMobile.ActGetPosition2D == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActGetPosition2D);
            SetField(a, "gameObject", CreateOwnerDefaultSelf());
            SetField(a, "vector", ToFsmVector2(Vector2.zero));
            SetField(a, "x", ToFsmFloat(0f));
            SetField(a, "y", storeY);
            SetField(a, "space", Space.World);
            SetField(a, "everyFrame", everyFrame);
            return a;
        }

        public static object CreateSetPolygonCollider(GameObject targetGo, bool active, bool resetOnExit)
        {
            if (WhiteKnightLaceMobile.ActSetPolygonCollider == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActSetPolygonCollider);
            SetField(a, "gameObject", CreateOwnerDefaultSpecify(targetGo));
            SetField(a, "active", ToFsmBool(active));
            SetField(a, "resetOnExit", resetOnExit);
            return a;
        }

        public static object CreateCheckFacingTarget(GameObject targetGo, bool spriteFacesRight, string facingEvent, string notFacingEvent)
        {
            if (WhiteKnightLaceMobile.ActCheckFacingTarget == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActCheckFacingTarget);
            SetField(a, "facingObject", CreateOwnerDefaultSelf());
            SetField(a, "target", ToFsmGameObject(targetGo));
            SetField(a, "spriteFacesRight", spriteFacesRight);
            SetField(a, "facingEvent", GetEvent(facingEvent));
            SetField(a, "notFacingEvent", GetEvent(notFacingEvent));
            SetField(a, "facingBool", ToFsmBool(false));
            SetField(a, "notFacingBool", ToFsmBool(false));
            SetField(a, "everyFrame", false);
            return a;
        }

        public static object CreateActivateGameObject(object ownerDefault, bool activate, bool resetOnExit)
        {
            if (WhiteKnightLaceMobile.ActActivateGameObject == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActActivateGameObject);
            SetField(a, "gameObject", ownerDefault);
            SetField(a, "activate", ToFsmBool(activate));
            SetField(a, "recursive", ToFsmBool(false));
            SetField(a, "resetOnExit", resetOnExit);
            SetField(a, "everyFrame", false);
            return a;
        }

        public static object CreateSetInvincible(bool invincible, int fromDir, bool resetOnStateExit)
        {
            if (WhiteKnightLaceMobile.ActSetInvincible == null) return null;
            object a = Activator.CreateInstance(WhiteKnightLaceMobile.ActSetInvincible);
            SetField(a, "target", CreateOwnerDefaultSelf());
            SetField(a, "Invincible", ToFsmBool(invincible));
            SetField(a, "InvincibleFromDirection", ToFsmInt(fromDir));
            SetField(a, "resetOnStateExit", resetOnStateExit);
            return a;
        }
    }
}
