using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GlobalEnums;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using Silksong.FsmUtil;
using TeamCherry.Localization;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PaleAutomaton;

[HarmonyPatch]
public static class Patches
{
    private static bool _applied;
    private static int _lastNailClashFrame = -1;

    public static Harmony CreateHarmony(string id)
    {
#if LOCAL_ANDROID_BUILD
        return new Harmony();
#else
        var paramless = typeof(Harmony).GetConstructor(Type.EmptyTypes);
        if (paramless != null)
            return (Harmony)paramless.Invoke(null);
        var withId = typeof(Harmony).GetConstructor(new[] { typeof(string) });
        if (withId != null)
            return (Harmony)withId.Invoke(new object[] { id });
        return (Harmony)Activator.CreateInstance(typeof(Harmony))!;
#endif
    }

    public static void AddPatch(Harmony harmony, MethodBase? original, MethodInfo? prefix = null, MethodInfo? postfix = null)
    {
        if (original == null)
        {
            PaleAutomatonPlugin.Log?.LogWarning($"[PaleAutomaton] AddPatch skipped: target method was null (prefix={prefix?.Name}, postfix={postfix?.Name}).");
            return;
        }

        try
        {
#if LOCAL_ANDROID_BUILD
            if (original is MethodInfo origMethod)
            {
                harmony.Patch(origMethod, prefix: prefix, postfix: postfix);
                PaleAutomatonPlugin.Log?.LogInfo($"[PaleAutomaton] Patched {origMethod.DeclaringType?.Name}.{origMethod.Name}");
                return;
            }
#endif
            foreach (var m in typeof(Harmony).GetMethods())
            {
                if (m.Name != "Patch") continue;
                var ps = m.GetParameters();
                if (ps.Length >= 3 && ps[0].ParameterType.IsAssignableFrom(original.GetType()))
                {
                    if (ps[1].ParameterType == typeof(MethodInfo))
                    {
                        var args = new object?[ps.Length];
                        args[0] = original;
                        args[1] = prefix;
                        args[2] = postfix;
                        m.Invoke(harmony, args);
                        PaleAutomatonPlugin.Log?.LogInfo($"[PaleAutomaton] Patched {original.DeclaringType?.Name}.{original.Name}");
                        return;
                    }
                    if (ps[1].ParameterType.Name == "HarmonyMethod")
                    {
                        var hmType = ps[1].ParameterType;
                        var hmCtor = hmType.GetConstructor(new[] { typeof(MethodInfo) });
                        if (hmCtor != null)
                        {
                            var args = new object?[ps.Length];
                            args[0] = original;
                            args[1] = prefix != null ? hmCtor.Invoke(new object[] { prefix }) : null;
                            args[2] = postfix != null ? hmCtor.Invoke(new object[] { postfix }) : null;
                            m.Invoke(harmony, args);
                            PaleAutomatonPlugin.Log?.LogInfo($"[PaleAutomaton] Patched {original.DeclaringType?.Name}.{original.Name}");
                            return;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            PaleAutomatonPlugin.Log?.LogError($"[PaleAutomaton] AddPatch failed for {original.DeclaringType?.Name}.{original.Name}: {ex}");
        }
    }

    public static void ApplyPatches()
    {
        if (_applied) return;
        _applied = true;
        var harmony = CreateHarmony("io.github.astrum-nova.paleautomaton.patches");

        AddPatch(harmony,
            AccessTools.Method(typeof(FsmState), nameof(FsmState.LoadActions), Type.EmptyTypes)
            ?? AccessTools.Method(typeof(FsmState), "LoadActions"),
            prefix: AccessTools.Method(typeof(Patches), nameof(FsmState_LoadActions_Prefix)));

        AddPatch(harmony,
            AccessTools.Method(typeof(FsmState), nameof(FsmState.OnEnter), Type.EmptyTypes),
            prefix: AccessTools.Method(typeof(Patches), nameof(FsmState_OnEnter_Prefix)));

        AddPatch(harmony,
            AccessTools.Method(typeof(FsmState), nameof(FsmState.OnEnter), Type.EmptyTypes),
            postfix: AccessTools.Method(typeof(Patches), nameof(FsmState_OnEnter_Postfix)));

        AddPatch(harmony,
            AccessTools.Method(typeof(GameManager), nameof(GameManager.BeginSceneTransition), new[] { typeof(GameManager.SceneLoadInfo) })
            ?? AccessTools.Method(typeof(GameManager), nameof(GameManager.BeginSceneTransition)),
            prefix: AccessTools.Method(typeof(Patches), nameof(GameManager_BeginSceneTransition_Prefix)));

        AddPatch(harmony,
            AccessTools.Method(typeof(SpawnObjectFromGlobalPool), nameof(SpawnObjectFromGlobalPool.OnEnter), Type.EmptyTypes),
            postfix: AccessTools.Method(typeof(Patches), nameof(SpawnObjectFromGlobalPool_OnEnter_Postfix)));

        AddPatch(harmony,
            AccessTools.Method(typeof(GameManager), nameof(GameManager.FreezeMoment), new[] { typeof(FreezeMomentTypes), typeof(Action) }),
            prefix: AccessTools.Method(typeof(Patches), nameof(GameManager_FreezeMoment)));

        AddPatch(harmony,
            AccessTools.Method(typeof(HeroController), nameof(HeroController.NailParry), Type.EmptyTypes)
            ?? AccessTools.Method(typeof(HeroController), "NailParry"),
            postfix: AccessTools.Method(typeof(Patches), nameof(HeroController_NailParry_Postfix)));

        AddPatch(harmony,
            AccessTools.Method(typeof(HeroController), nameof(HeroController.TakeDamage)),
            prefix: AccessTools.Method(typeof(Patches), nameof(HeroController_TakeDamage_Prefix)));

        AddPatch(harmony,
            AccessTools.Method(typeof(HealthManager), nameof(HealthManager.Hit), new[] { typeof(HitInstance) })
            ?? AccessTools.Method(typeof(HealthManager), nameof(HealthManager.Hit)),
            prefix: AccessTools.Method(typeof(Patches), nameof(HealthManager_Hit)));

        PatchNailClash(harmony);

        AddPatch(harmony,
            AccessTools.Method(typeof(DamageHero), nameof(DamageHero.OnEnable), Type.EmptyTypes),
            postfix: AccessTools.Method(typeof(Patches), nameof(DamageHero_OnEnable)));

        AddPatch(harmony,
            AccessTools.Method(typeof(CameraController), nameof(CameraController.LockToArea), new[] { typeof(CameraLockArea) }),
            prefix: AccessTools.Method(typeof(Patches), nameof(CameraController_LockToArea)));

        InstallSceneExtractionGuards(harmony);
    }

    private static void InstallSceneExtractionGuards(Harmony harmony)
    {
        try
        {
            var skipPrefix = AccessTools.Method(typeof(Patches), nameof(SkipDuringSceneExtraction_Prefix));
            if (skipPrefix == null) return;
            string[] guardedTypes =
            [
                "PlayMakerFSM",
                "PersistentBoolItem",
                "PersistentIntItem",
                "CameraLockArea",
                "CustomSceneManager",
                "SceneAdditiveLoadConditional",
                "BossSceneController"
            ];
            foreach (var typeName in guardedTypes)
            {
                var t = AccessTools.TypeByName(typeName);
                if (t == null) continue;
                foreach (var methodName in new[] { "Awake", "OnEnable", "Start" })
                {
                    var m = AccessTools.DeclaredMethod(t, methodName, Type.EmptyTypes);
                    if (m != null)
                        AddPatch(harmony, m, prefix: skipPrefix);
                }
            }
        }
        catch { }
    }

    private static bool SkipDuringSceneExtraction_Prefix(Component __instance)
    {
        if (!SceneAssetRuntimeRepacker.IsExtractingAnyScene || __instance == null) return true;
        try
        {
            var scName = __instance.gameObject.scene.name;
            if (!string.IsNullOrEmpty(scName) && SceneAssetRuntimeRepacker.IsExtractingScene(scName))
                return false;
        }
        catch { }
        return true;
    }

    private static bool FsmState_LoadActions_Prefix(FsmState __instance)
    {
        return !Helpers.ShouldBlockLoadActions(__instance);
    }

    private static void FsmState_OnEnter_Prefix(FsmState __instance)
    {
        if (__instance == null) return;
        var stateName = __instance.Name ?? "";

        bool isBossState = false;
        try { isBossState = PaleAutomatonPlugin.controlFsm != null && __instance.Fsm == PaleAutomatonPlugin.controlFsm.Fsm; }
        catch { }

        if (!isBossState) return;

        var firedObject = Helpers.InvokeStatePrefixCallbacks(__instance);

        if (!firedObject && !string.IsNullOrEmpty(stateName))
        {
            Helpers.InvokeStatePrefixCallbacksByName(stateName);
        }
    }

    private static void FsmState_OnEnter_Postfix(FsmState __instance)
    {
        if (__instance == null) return;
        var stateName = __instance.Name ?? "";
        bool isBossState = false;
        try { isBossState = PaleAutomatonPlugin.controlFsm != null && __instance.Fsm == PaleAutomatonPlugin.controlFsm.Fsm; }
        catch { }
        if (!isBossState) return;

        var firedObj = Helpers.InvokeStatePostfixCallbacks(__instance);
        if (!firedObj && !string.IsNullOrEmpty(stateName))
        {
            Helpers.InvokeStatePostfixCallbacksByName(stateName);
        }
    }

    private static void PatchNailClash(Harmony harmony)
    {
        try
        {
            var nailClashMethod = AccessTools.Method(typeof(DamageHero), nameof(DamageHero.NailClash));
            if (nailClashMethod == null) return;

            var targetParams = nailClashMethod.GetParameters();
            string[] candidatePrefixNames =
            [
                nameof(NailClash_Prefix_Int_Str_V3),
                nameof(NailClash_Prefix_Int_Str_V2),
                nameof(NailClash_Prefix_Float_Str_V3),
                nameof(NailClash_Prefix_Float_Str_V2),
                nameof(NailClash_Prefix_Atk_Str_V3),
                nameof(NailClash_Prefix_Atk_Str_V2),
                nameof(DamageHero_NailClash_Prefix)
            ];

            MethodInfo? matchedPrefix = null;
            foreach (var candName in candidatePrefixNames)
            {
                var cand = AccessTools.Method(typeof(Patches), candName);
                if (cand == null) continue;
                var candParams = cand.GetParameters();
                if (candParams.Length == targetParams.Length + 1)
                {
                    var match = true;
                    for (var i = 0; i < targetParams.Length; i++)
                    {
                        if (candParams[i + 1].ParameterType != targetParams[i].ParameterType)
                        {
                            match = false;
                            break;
                        }
                    }
                    if (match)
                    {
                        matchedPrefix = cand;
                        break;
                    }
                }
            }

            matchedPrefix ??= AccessTools.Method(typeof(Patches), nameof(DamageHero_NailClash_Prefix));
            AddPatch(harmony, nailClashMethod, prefix: matchedPrefix, postfix: null);
        }
        catch { }
    }

    internal static string Peek(object? target, string member)
    {
        if (target == null) return "null-target";
        try
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var t = target.GetType();
            var fi = t.GetField(member, flags);
            if (fi != null) return fi.GetValue(target)?.ToString() ?? "null";
            var pi = t.GetProperty(member, flags);
            if (pi != null) return pi.GetValue(target)?.ToString() ?? "null";
            return "n/a";
        }
        catch (Exception ex)
        {
            return "err:" + ex.GetType().Name;
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.BeginSceneTransition))]
    public static bool GameManager_BeginSceneTransition_Prefix(GameManager __instance, GameManager.SceneLoadInfo info)
    {
        try
        {
            if (SceneAssetRuntimeRepacker.IsExtractingAnyScene)
            {
                bool heroDead = false;
                try { heroDead = HeroController.instance != null && HeroController.instance.cState.dead; }
                catch { }
                if (!heroDead)
                {
                    return false;
                }
            }

            if (info == null) return true;
            if (!string.Equals(info.SceneName, "Hang_17b", StringComparison.OrdinalIgnoreCase)) return true;

            if (HeroController.instance != null && HeroController.instance.cState.dead)
            {
                return false;
            }
            if (PaleAutomatonPlugin._lastDeathTime > 0f
                && Time.realtimeSinceStartup - PaleAutomatonPlugin._lastDeathTime < 5f)
            {
                return false;
            }

            PaleAutomatonPlugin.Log?.LogInfo("[PaleAutomaton] Redirecting Hang_17b transition -> Arborium_11 (left1)");
            info.SceneName = "Arborium_11";
            info.EntryGateName = "left1";
            info.PreventCameraFadeOut = true;
            if (GameCameras.instance != null && GameCameras.instance.cameraFadeFSM != null)
            {
                GameCameras.instance.cameraFadeFSM.SetState("Scene Fade Out Instant");
            }
            return true;
        }
        catch (Exception ex)
        {
            PaleAutomatonPlugin.Log?.LogError($"[PaleAutomaton] BeginSceneTransition_Prefix error: {ex}");
            return true;
        }
    }

    [HarmonyPatch(typeof(SpawnObjectFromGlobalPool), nameof(SpawnObjectFromGlobalPool.OnEnter))]
    [HarmonyPostfix]
    private static void SpawnObjectFromGlobalPool_OnEnter_Postfix(SpawnObjectFromGlobalPool __instance)
    {
        try
        {
            if (!PaleAutomatonPlugin.bossScene || !PaleAutomatonPlugin.controlFsm || __instance == null) return;

            var go = __instance.storeObject?.Value;
            var prefab = __instance.gameObject?.Value;
            var targetName = go != null ? go.name : (prefab != null ? prefab.name : string.Empty);
            if (string.IsNullOrEmpty(targetName)) return;

            if (targetName.StartsWith("Song Knight CrossSlash", StringComparison.OrdinalIgnoreCase))
            {
                if (go == null && prefab != null)
                {
                    var spawnPos = __instance.spawnPoint?.Value != null
                        ? __instance.spawnPoint.Value.transform.position
                        : PaleAutomatonPlugin.songKnight.transform.position;
                    if (__instance.position != null && !__instance.position.IsNone)
                        spawnPos += __instance.position.Value;
                    go = Object.Instantiate(prefab, spawnPos, Quaternion.identity);
                    go.SetActive(true);
                    if (__instance.storeObject != null) __instance.storeObject.Value = go;
                }
                if (go != null)
                {
                    go.transform.localScale = new Vector3(2.50f, 2.50f, 1.00f);
                    Helpers.MakeProjectileRenderAboveWalls(go);
                    go.name = "CrossSlashSetup";
                    if (!CustomBehaviour.crossSlashSetup)
                    {
                        Helpers.PrepareCrossSlashTemplate(go);
                    }
                }
            }
            else if (targetName.StartsWith("Song Knight Projectile", StringComparison.OrdinalIgnoreCase))
            {
                if (!CustomBehaviour.skProjectileSetup && (go != null || prefab != null))
                {
                    Helpers.PrepareWindSlashTemplate(go != null ? go : prefab!);
                }
                if (CustomBehaviour.skProjectileSetup != null)
                {
                    PaleAutomatonPlugin.Instance.StartCoroutine(CustomBehaviour.SpawnWindSlash());
                    if (go != null) Object.Destroy(go);
                }
            }
        }
        catch (Exception ex)
        {
            PaleAutomatonPlugin.Log?.LogError($"[PaleAutomaton] SpawnObjectFromGlobalPool_OnEnter_Postfix error: {ex}");
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.FreezeMoment), new Type[] { typeof(FreezeMomentTypes), typeof(Action) })]
    private static bool GameManager_FreezeMoment(GameManager __instance, FreezeMomentTypes type, Action onFinish)
    {
        if (!PaleAutomatonPlugin.bossScene) return true;
        if (type == FreezeMomentTypes.NailClashEffect)
        {
            HandleNailClashSideEffects(null, fromFreezeMoment: true);
            if (Settings.DISABLE_PARRY_FREEZE || Settings.PARRY_TIME_FREEZE == 0f) return false;
            if (Settings.PARRY_TIME_FREEZE > 0f && Settings.PARRY_TIME_FREEZE <= 0.261f && PaleAutomatonPlugin.Instance != null)
            {
                PaleAutomatonPlugin.Instance.StartCoroutine(__instance.FreezeMoment(0.01f, Settings.PARRY_TIME_FREEZE - 0.11f, 0.1f, 0f, onFinish));
                return false;
            }
            return true;
        }
        else if (type == FreezeMomentTypes.BossDeathSlow)
        {
            return false;
        }
        return true;
    }

    private static void HeroController_NailParry_Postfix()
    {
        if (!PaleAutomatonPlugin.bossScene) return;
        HandleNailClashSideEffects(null);
    }

    private static float _lastParryGameTime = -100f;
    private static float _parryProtectedUntilTime = -100f;
    private static FieldInfo? _heroBoxField;
    private static FieldInfo? _hbIsHitBufferedField;
    private static FieldInfo? _hbLastDamageHeroField;
    private static FieldInfo? _hbLastDamagingObjectField;

    public static bool HasActiveParryIframes()
    {
        if (!PaleAutomatonPlugin.bossScene) return false;
        if (Time.time <= _parryProtectedUntilTime) return true;
        if (HeroController.instance != null && HeroController.instance.parryInvulnTimer > 0.001f) return true;
        return false;
    }

    public static void GrantParryIframeWindow(float durationSeconds)
    {
        if (durationSeconds <= 0f) return;
        var targetUntil = Time.time + durationSeconds;
        if (targetUntil > _parryProtectedUntilTime)
            _parryProtectedUntilTime = targetUntil;

        var hc = HeroController.instance;
        if (hc != null)
        {
            if (hc.parryInvulnTimer < durationSeconds)
                hc.parryInvulnTimer = durationSeconds;
            ClearBufferedHeroBoxHits(hc);
        }
    }

    /// <summary>
    /// If the player parried the previous step of a chained combo within the last 0.36s,
    /// ensures they have a brief grace window (durationSeconds) so an immediate chained
    /// sub-attack (e.g. Rising Slash -> CrossSlash 1) cannot overlap and cheap-shot them,
    /// without granting free i-frames when the player did not parry.
    /// </summary>
    public static void ExtendParryIframesIfRecentlyParried(float durationSeconds)
    {
        if (!PaleAutomatonPlugin.bossScene) return;
        if (Time.time - _lastParryGameTime <= 0.38f)
        {
            GrantParryIframeWindow(durationSeconds);
        }
    }

    private static void ClearBufferedHeroBoxHits(HeroController hc)
    {
        try
        {
            _heroBoxField ??= AccessTools.Field(typeof(HeroController), "heroBox");
            var heroBox = _heroBoxField?.GetValue(hc);
            if (heroBox == null) return;
            var hbType = heroBox.GetType();
            _hbIsHitBufferedField ??= AccessTools.Field(hbType, "isHitBuffered");
            _hbLastDamageHeroField ??= AccessTools.Field(hbType, "lastDamageHero");
            _hbLastDamagingObjectField ??= AccessTools.Field(hbType, "lastDamagingObject");
            _hbIsHitBufferedField?.SetValue(heroBox, false);
            _hbLastDamageHeroField?.SetValue(heroBox, null);
            _hbLastDamagingObjectField?.SetValue(heroBox, null);
        }
        catch { }
    }

    private static bool HeroController_TakeDamage_Prefix(HeroController __instance, GameObject go, CollisionSide damageSide, int damageAmount, HazardType hazardType)
    {
        try
        {
            if (!PaleAutomatonPlugin.bossScene) return true;
            // Allow FallKiller (999 damage) if the player falls out of the arena
            if (damageAmount >= 900) return true;
            if (HasActiveParryIframes())
            {
                ClearBufferedHeroBoxHits(__instance);
                return false;
            }
        }
        catch { }
        return true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(HealthManager), nameof(HealthManager.Hit))]
    private static bool HealthManager_Hit(HealthManager __instance, HitInstance hitInstance)
    {
        try
        {
            if (!PaleAutomatonPlugin.bossScene) return true;
            if (!PaleAutomatonPlugin.controlFsm) return true;
            if (StateData.IsInParryableState())
            {
                HandleNailClashSideEffects(PaleAutomatonPlugin.damageHero);
                var clashDir = hitInstance.Direction;
                while (clashDir < 0f) clashDir += 360f;
                while (clashDir >= 360f) clashDir -= 360f;
                PaleAutomatonPlugin.Instance.StartCoroutine(
                    PaleAutomatonPlugin.damageHero.NailClash(clashDir, "Nail Attack", PaleAutomatonPlugin.songKnight.transform.position));
                GameManager.instance.FreezeMoment(FreezeMomentTypes.NailClashEffect);
                return false;
            }
            if (PaleAutomatonPlugin.controlFsm.ActiveStateName.Contains("Antic") &&
                PaleAutomatonPlugin.controlFsm.ActiveStateName is not "Dash Slash Antic" &&
                !PaleAutomatonPlugin.customComboSequence &&
                !PaleAutomatonPlugin.PHASE_3 &&
                !Settings.DISABLE_BOSS_PARRYING_YOU)
            {
                PaleAutomatonPlugin.Instance.StartCoroutine(CustomBehaviour.AnticParry());
            }
        }
        catch (Exception ex)
        {
            PaleAutomatonPlugin.Log?.LogError($"[PaleAutomaton] HealthManager_Hit error: {ex}");
        }
        return true;
    }

    private static void NailClash_Prefix_Int_Str_V3(DamageHero __instance, int a, string b, Vector3 c) => HandleNailClashSideEffects(__instance);
    private static void NailClash_Prefix_Int_Str_V2(DamageHero __instance, int a, string b, Vector2 c) => HandleNailClashSideEffects(__instance);
    private static void NailClash_Prefix_Float_Str_V3(DamageHero __instance, float a, string b, Vector3 c) => HandleNailClashSideEffects(__instance);
    private static void NailClash_Prefix_Float_Str_V2(DamageHero __instance, float a, string b, Vector2 c) => HandleNailClashSideEffects(__instance);
    private static void NailClash_Prefix_Atk_Str_V3(DamageHero __instance, AttackTypes a, string b, Vector3 c) => HandleNailClashSideEffects(__instance);
    private static void NailClash_Prefix_Atk_Str_V2(DamageHero __instance, AttackTypes a, string b, Vector2 c) => HandleNailClashSideEffects(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(DamageHero), nameof(DamageHero.NailClash))]
    private static void DamageHero_NailClash_Prefix(DamageHero __instance) => HandleNailClashSideEffects(__instance);

    public static void HandleNailClashSideEffects(DamageHero? __instance, bool fromFreezeMoment = false)
    {
        try
        {
            if (!PaleAutomatonPlugin.bossScene || PaleAutomatonPlugin.healthManager == null) return;

            var activeState = PaleAutomatonPlugin.controlFsm != null ? (PaleAutomatonPlugin.controlFsm.ActiveStateName ?? "") : "";
            var isMultiHitOrFlurry =
                CustomBehaviour.csSpam ||
                activeState is "RapidSlash" or "Rising Slash" or "CrossSlash 1" or "CrossSlash 2" ||
                (__instance != null && (__instance.gameObject.name is "Rising Slash" or "RapidSlash" ||
                                        (__instance.transform.parent != null && __instance.transform.parent.gameObject.name.StartsWith("CrossSlashSetup"))));

            // Balanced parry i-frame window:
            // - 0.28s for normal attacks (~0.18s after the 0.10s NailParryRecover)
            // - 0.34s for multi-hit flurries / CrossSlash clusters
            // Enough so lingering/overlapping hitboxes of the parried attack never cheap-shot Hornet,
            // short enough that Hornet must still time parries or dodge subsequent combo attacks.
            var parryIframeDuration = isMultiHitOrFlurry ? 0.34f : 0.28f;
            _lastParryGameTime = Time.time;
            GrantParryIframeWindow(parryIframeDuration);

            // If Hornet parried a WindSlash projectile (or a WindSlash is overlapping Hornet at parry moment),
            // suppress that parried projectile from re-enabling DamageHero as it finishes passing through Hornet.
            if (__instance != null)
            {
                var pm = __instance.GetComponent<ProjectileMover>() ?? __instance.GetComponentInParent<ProjectileMover>();
                pm?.SuppressDamageAfterParry(0.42f);
            }
            ProjectileMover.SuppressNearbyProjectilesOnParry(5.5f, 0.34f);

            if (_lastNailClashFrame == Time.frameCount) return;
            _lastNailClashFrame = Time.frameCount;

            if (!fromFreezeMoment && !Settings.DISABLE_PARRY_FREEZE && Settings.PARRY_TIME_FREEZE != 0f &&
                GameManager.instance != null && !GameManager.instance.TimeSlowed)
            {
                GameManager.instance.FreezeMoment(FreezeMomentTypes.NailClashEffect);
            }

            if (HeroController.instance != null && HeroController.instance.cState.downAttacking)
                HeroController.instance.DownspikeBounce(false);

            int currentParts = PlayerData.instance != null ? PlayerData.instance.silkParts : 0;
            int partsToAdd = (currentParts >= 1) ? (3 - currentParts) : 1;
            HeroController.instance.AddSilkParts(partsToAdd, false);
            try
            {
                var timeLeftField = AccessTools.Field(typeof(HeroController), "silkPartsTimeLeft");
                timeLeftField?.SetValue(HeroController.instance, 0f);
            }
            catch { }
            if (PaleAutomatonPlugin.healthManager.SpriteFlash != null)
                PaleAutomatonPlugin.healthManager.SpriteFlash.flashArmoured();

            var damage = PlayerData.instance.nailDamage / 2;
            if (PaleAutomatonPlugin.PHASE_4)
            {
                if (PaleAutomatonPlugin.healthManager.hp - damage > 1) PaleAutomatonPlugin.healthManager.hp -= damage;
                else PaleAutomatonPlugin.healthManager.hp = 1;
            }
            else if (PaleAutomatonPlugin.PHASE_3)
            {
                if (PaleAutomatonPlugin.healthManager.hp - damage > PaleAutomatonPlugin.PHASE_4_THRESHOLD) PaleAutomatonPlugin.healthManager.hp -= damage;
                else PaleAutomatonPlugin.healthManager.hp = PaleAutomatonPlugin.PHASE_4_THRESHOLD;
            }
            else if (PaleAutomatonPlugin.PHASE_2)
            {
                if (PaleAutomatonPlugin.healthManager.hp - damage > PaleAutomatonPlugin.PHASE_3_THRESHOLD) PaleAutomatonPlugin.healthManager.hp -= damage;
                else PaleAutomatonPlugin.healthManager.hp = PaleAutomatonPlugin.PHASE_3_THRESHOLD;
            }
            else
            {
                if (PaleAutomatonPlugin.healthManager.hp - damage > PaleAutomatonPlugin.PHASE_2_THRESHOLD) PaleAutomatonPlugin.healthManager.hp -= damage;
                else PaleAutomatonPlugin.healthManager.hp = PaleAutomatonPlugin.PHASE_2_THRESHOLD;
            }
        }
        catch (Exception ex)
        {
            PaleAutomatonPlugin.Log?.LogWarning($"[PaleAutomaton] HandleNailClashSideEffects warning: {ex.Message}");
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(DamageHero), nameof(DamageHero.OnEnable))]
    private static void DamageHero_OnEnable(DamageHero __instance)
    {
        if (!PaleAutomatonPlugin.bossScene) return;
        if (__instance != null && __instance.name == "Song Knight") __instance.enabled = false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(CameraController), nameof(CameraController.LockToArea))]
    public static bool CameraController_LockToArea(CameraController __instance, CameraLockArea lockArea)
    {
        if (lockArea == null || lockArea.gameObject == null) return true;
        var isArenaLockArea = (Helpers.cameraLockArea != null && lockArea.gameObject == Helpers.cameraLockArea)
                              || (PaleAutomatonPlugin.bossScene && lockArea.gameObject.name == "CameraLockArea (1)");
        if (!isArenaLockArea) return true;

        if (!__instance.lockZoneList.Contains(lockArea) || lockArea == __instance.currentLockArea)
        {
            if (lockArea != __instance.currentLockArea) __instance.lockZoneList.Add(lockArea);
            if (__instance.currentLockArea != null && __instance.currentLockArea.priority > lockArea.priority) return false;
            if (lockArea.GetIgnoreInSuperjump() && __instance.hero_ctrl.cState.superDashing) return false;
            __instance.currentLockArea = lockArea;
            if (__instance.mode != CameraController.CameraMode.FROZEN) __instance.SetMode(CameraController.CameraMode.LOCKED);
            __instance.xLockMin = lockArea.cameraXMin;
            __instance.xLockMax = lockArea.cameraXMax;
            __instance.yLockMin = lockArea.cameraYMin < 8.3f ? 8.3f : lockArea.cameraYMin;
            __instance.yLockMax = lockArea.cameraYMax;
            if (__instance.startLockedTimer > 0f && (__instance.hero_ctrl.transitionState != HeroTransitionState.WAITING_TO_TRANSITION || __instance.instantLockedArea.Contains(lockArea)))
            {
                var position = __instance.hero_ctrl.transform.position;
                position.x += __instance.camTarget.xOffset;
                __instance.camTarget.transform.SetPosition2D(__instance.KeepWithinLockBounds(position));
                __instance.camTarget.destination = __instance.camTarget.transform.position;
                __instance.camTarget.EnterLockZoneInstant(__instance.xLockMin, __instance.xLockMax, __instance.yLockMin, __instance.yLockMax);
                __instance.gameObject.transform.SetPosition2D(__instance.KeepWithinLockBounds(position));
                __instance.destination = __instance.gameObject.transform.position;
                __instance.instantLockedArea.Add(lockArea);
                lockArea.OnDestroyEvent += __instance.OnLockAreaDestroyed;
                return false;
            }
        }
        var hcPos = HeroController.instance.transform.position.x;
        __instance.camTarget.EnterLockZone(hcPos - 500, hcPos + 500, __instance.yLockMin, __instance.yLockMax);
        return false;
    }
}

public static class Language_Get_Patch
{
    private static bool _applied;

    private static readonly Dictionary<string, string> CustomEntries = new(StringComparer.Ordinal)
    {
        ["SONG_KNIGHT_SUPER"] = "Pale",
        ["SONG_KNIGHT_MAIN"] = "Automaton",
        ["SONG_KNIGHT_OUTRO_1"] = "B-b-bested once again. C-clearly i have much t-t-to learn.<hpage>I could hardly keep up myself, machine.<page>Thank you for our d-d-duel.",
        ["SONG_KNIGHT_OUTRO_2"] = "M-may you save us all from the s-s-silken curse, little spider."
    };

    public static void Apply()
    {
        InjectIntoLanguageSheets(null);
        if (_applied) return;
        _applied = true;
        try
        {
            var harmony = Patches.CreateHarmony("io.github.astrum-nova.paleautomaton.language");
            var original = AccessTools.Method(typeof(Language), nameof(Language.Get), new[] { typeof(string), typeof(string) });
            var prefix = AccessTools.Method(typeof(Language_Get_Patch), nameof(Prefix));
            if (original != null && prefix != null)
            {
                Patches.AddPatch(harmony, original, prefix: prefix, postfix: null);
            }
        }
        catch { }
    }

    private static void Prefix(string key, string sheetTitle)
    {
        if (string.IsNullOrEmpty(key) || !CustomEntries.ContainsKey(key)) return;
        InjectIntoLanguageSheets(sheetTitle);
    }

    public static void InjectIntoLanguageSheets(string? targetSheet)
    {
        try
        {
            const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var field in typeof(Language).GetFields(StaticFlags))
            {
                if (field.GetValue(null) is not IDictionary outerDict) continue;
                if (!string.IsNullOrEmpty(targetSheet) && outerDict.Contains(targetSheet) && outerDict[targetSheet] is IDictionary targetInner)
                {
                    foreach (var kv in CustomEntries)
                        targetInner[kv.Key] = kv.Value;
                }
                foreach (DictionaryEntry entry in outerDict)
                {
                    if (entry.Value is IDictionary innerDict)
                    {
                        foreach (var kv in CustomEntries)
                            innerDict[kv.Key] = kv.Value;
                    }
                }
            }
        }
        catch { /* ignored */ }
    }
}
