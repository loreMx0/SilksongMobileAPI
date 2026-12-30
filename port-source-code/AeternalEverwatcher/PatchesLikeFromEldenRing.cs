using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GlobalEnums;
using HarmonyLib;
using HutongGames.PlayMaker;
using TeamCherry.Localization;
using UnityEngine;

namespace AeternalEverwatcher;

public static class PatchesLikeFromEldenRing
{
    private static bool _applied;
    private static int _lastNailClashFrame = -1;

    public static void AddPatch(Harmony harmony, MethodBase? original, MethodInfo? prefix = null, MethodInfo? postfix = null)
    {
        if (original == null) return;
        try
        {
            if (original is MethodInfo origMethod)
            {
                harmony.Patch(origMethod, prefix: prefix, postfix: postfix);
                AeternalEverwatcherPlugin.Log?.LogInfo($"[AeternalEverwatcher] Patched {origMethod.DeclaringType?.Name}.{origMethod.Name}");
            }
        }
        catch (Exception ex)
        {
            AeternalEverwatcherPlugin.Log?.LogWarning($"[AeternalEverwatcher] AddPatch warning on {original.DeclaringType?.Name}.{original.Name}: {ex.Message}");
        }
    }

    public static void ApplyPatches()
    {
        if (_applied) return;
        _applied = true;
        var harmony = new Harmony();

        // 1. PlayMaker FSM LoadActions lock + OnEnter callback dispatch
        AddPatch(harmony,
            AccessTools.Method(typeof(FsmState), nameof(FsmState.LoadActions), Type.EmptyTypes)
            ?? AccessTools.Method(typeof(FsmState), "LoadActions"),
            prefix: AccessTools.Method(typeof(PatchesLikeFromEldenRing), nameof(FsmState_LoadActions_Prefix)));

        AddPatch(harmony,
            AccessTools.Method(typeof(FsmState), nameof(FsmState.OnEnter), Type.EmptyTypes),
            prefix: AccessTools.Method(typeof(PatchesLikeFromEldenRing), nameof(FsmState_OnEnter_Prefix)));

        AddPatch(harmony,
            AccessTools.Method(typeof(FsmState), nameof(FsmState.OnEnter), Type.EmptyTypes),
            postfix: AccessTools.Method(typeof(PatchesLikeFromEldenRing), nameof(FsmState_OnEnter_Postfix)));

        // 2. HealthManager.Hit, HealthManager.TakeDamage & GameManager.BeginSceneTransition prefixes
        AddPatch(harmony,
            AccessTools.Method(typeof(HealthManager), nameof(HealthManager.Hit), new[] { typeof(HitInstance) }),
            prefix: AccessTools.Method(typeof(PatchesLikeFromEldenRing), nameof(HealthManager_Hit)));

        AddPatch(harmony,
            AccessTools.Method(typeof(HealthManager), nameof(HealthManager.TakeDamage), new[] { typeof(HitInstance) }),
            prefix: AccessTools.Method(typeof(PatchesLikeFromEldenRing), nameof(HealthManager_TakeDamage_Prefix)));

        AddPatch(harmony,
            AccessTools.Method(typeof(GameManager), nameof(GameManager.BeginSceneTransition), new[] { typeof(GameManager.SceneLoadInfo) }),
            prefix: AccessTools.Method(typeof(PatchesLikeFromEldenRing), nameof(GameManager_BeginSceneTransition_Prefix)));

        // 3. GameManager.FreezeMoment 2-arg prefix (1-arg overload is inlined on Android HybridCLR)
        AddPatch(harmony,
            AccessTools.Method(typeof(GameManager), nameof(GameManager.FreezeMoment), new[] { typeof(FreezeMomentTypes), typeof(Action) }),
            prefix: AccessTools.Method(typeof(PatchesLikeFromEldenRing), nameof(GameManager_FreezeMoment)));

        // 4. Multi-point Parry / NailClash hooks — dynamically matched to DamageHero.NailClash(float, string, Vector3)
        PatchNailClash(harmony);

        AddPatch(harmony,
            AccessTools.Method(typeof(HeroController), nameof(HeroController.NailParry), Type.EmptyTypes),
            postfix: AccessTools.Method(typeof(PatchesLikeFromEldenRing), nameof(HeroController_NailParry_Postfix)));

        AddPatch(harmony,
            AccessTools.Method(typeof(HeroController), nameof(HeroController.TakeDamage), new[] { typeof(GameObject), typeof(CollisionSide), typeof(int), typeof(HazardType) }),
            prefix: AccessTools.Method(typeof(PatchesLikeFromEldenRing), nameof(HeroController_TakeDamage_Prefix)));

        InstallSceneExtractionGuards(harmony);
    }

    private static void InstallSceneExtractionGuards(Harmony harmony)
    {
        try
        {
            var skipPrefix = AccessTools.Method(typeof(PatchesLikeFromEldenRing), nameof(SkipDuringSceneExtraction_Prefix));
            if (skipPrefix == null) return;
            string[] guardedTypes =
            [
                "DeactivateAfterDelay",
                "PlayMakerFSM",
                "PersistentBoolItem",
                "PersistentIntItem",
                "CameraLockArea",
                "CustomSceneManager",
                "SceneAdditiveLoadConditional",
                "BossSceneController"
            ];
            foreach (string typeName in guardedTypes)
            {
                Type? t = AccessTools.TypeByName(typeName);
                if (t == null) continue;
                foreach (string mName in new[] { "Awake", "OnEnable", "Start" })
                {
                    MethodInfo? m = AccessTools.DeclaredMethod(t, mName, Type.EmptyTypes);
                    if (m != null)
                    {
                        AddPatch(harmony, m, prefix: skipPrefix);
                    }
                }
            }
        }
        catch { }
    }

    private static bool SkipDuringSceneExtraction_Prefix(Component __instance)
    {
        if (!CustomBehaviour.IsExtractingAnyScene || __instance == null) return true;
        try
        {
            string scName = __instance.gameObject.scene.name;
            if (!string.IsNullOrEmpty(scName) &&
                string.Equals(scName, CustomBehaviour.CurrentExtractingSceneName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        catch { }
        return true;
    }

    private static void PatchNailClash(Harmony harmony)
    {
        try
        {
            var nailClashMethod = AccessTools.Method(typeof(DamageHero), nameof(DamageHero.NailClash));
            if (nailClashMethod == null) return;
            var targetParams = nailClashMethod.GetParameters();
            AeternalEverwatcherPlugin.Log?.LogInfo(
                $"[AeternalEverwatcher] DamageHero.NailClash signature: ({string.Join(", ", targetParams.Select(p => p.ParameterType.Name))}) -> {nailClashMethod.ReturnType.Name}");

            string[] candidateNames =
            [
                nameof(NailClash_Postfix_Float_Str_V3),
                nameof(NailClash_Postfix_Int_Str_V3),
                nameof(NailClash_Postfix_Float_Str_V2),
                nameof(NailClash_Postfix_Int_Str_V2),
                nameof(DamageHero_NailClash)
            ];

            MethodInfo? matched = null;
            foreach (var candName in candidateNames)
            {
                var cand = AccessTools.Method(typeof(PatchesLikeFromEldenRing), candName);
                if (cand == null) continue;
                var candParams = cand.GetParameters();
                if (candParams.Length == targetParams.Length + 1)
                {
                    bool ok = true;
                    for (int i = 0; i < targetParams.Length; i++)
                    {
                        if (candParams[i + 1].ParameterType != targetParams[i].ParameterType)
                        {
                            ok = false;
                            break;
                        }
                    }
                    if (ok)
                    {
                        matched = cand;
                        break;
                    }
                }
            }
            matched ??= AccessTools.Method(typeof(PatchesLikeFromEldenRing), nameof(DamageHero_NailClash));
            // Attach as Prefix because DamageHero.NailClash is an IEnumerator coroutine!
            AddPatch(harmony, nailClashMethod, prefix: matched, postfix: null);
        }
        catch (Exception ex)
        {
            AeternalEverwatcherPlugin.Log?.LogWarning($"[AeternalEverwatcher] PatchNailClash warning: {ex.Message}");
        }
    }

    private static readonly FieldInfo? _hmOnDeathField =
        AccessTools.Field(typeof(HealthManager), "OnDeath");

    private static bool FsmState_LoadActions_Prefix(FsmState __instance)
    {
        return !Helpers.ShouldBlockLoadActions(__instance);
    }

    private static void FsmState_OnEnter_Prefix(FsmState __instance)
    {
        if (__instance == null) return;
        bool isBossState = false;
        try
        {
            isBossState = AeternalEverwatcherPlugin.foundWatcher &&
                          AeternalEverwatcherPlugin.controlFsm != null &&
                          __instance.Fsm == AeternalEverwatcherPlugin.controlFsm.Fsm;
        }
        catch { }
        if (!isBossState) return;
        Helpers.CurrentEnterTicket++;
    }

    private static void FsmState_OnEnter_Postfix(FsmState __instance)
    {
        if (__instance == null) return;
        bool isBossState = false;
        try
        {
            isBossState = AeternalEverwatcherPlugin.foundWatcher &&
                          AeternalEverwatcherPlugin.controlFsm != null &&
                          __instance.Fsm == AeternalEverwatcherPlugin.controlFsm.Fsm;
        }
        catch { }
        if (!isBossState) return;

        if (!Helpers.InvokeStatePrefixCallbacks(__instance))
        {
            string stName = __instance.Name ?? "";
            if (!string.IsNullOrEmpty(stName))
            {
                Helpers.InvokeStateCallbacksByName(stName);
            }
        }
    }

    public static void DeferBossOnDeath(HealthManager? __instance)
    {
        HealthManager_Die_Prefix(__instance!);
    }

    private static void HealthManager_Die_Prefix(HealthManager __instance)
    {
        try
        {
            if (!AeternalEverwatcherPlugin.foundWatcher || __instance == null || __instance != AeternalEverwatcherPlugin.healthManager)
                return;

            AeternalEverwatcherPlugin.inDesperationPhase = true;
            if (_hmOnDeathField != null)
            {
                var existingDel = _hmOnDeathField.GetValue(__instance) as Delegate;
                if (existingDel != null)
                {
                    AeternalEverwatcherPlugin.savedOnDeathDelegate = Delegate.Combine(AeternalEverwatcherPlugin.savedOnDeathDelegate, existingDel);
                    _hmOnDeathField.SetValue(__instance, null);
                    AeternalEverwatcherPlugin.Log?.LogInfo("[AeternalEverwatcher] Deferred HealthManager.OnDeath listeners until DesperationSpears finishes!");
                }
            }
        }
        catch (Exception ex)
        {
            AeternalEverwatcherPlugin.Log?.LogWarning($"[AeternalEverwatcher] HealthManager_Die_Prefix warning: {ex.Message}");
        }
    }

    private static bool GameManager_BeginSceneTransition_Prefix(GameManager __instance, GameManager.SceneLoadInfo info)
    {
        try
        {
            if (!AeternalEverwatcherPlugin.inDesperationPhase) return true;
            bool heroDead = HeroController.instance != null && HeroController.instance.cState.dead;
            if (heroDead)
            {
                AeternalEverwatcherPlugin.inDesperationPhase = false;
                AeternalEverwatcherPlugin.savedOnDeathDelegate = null;
                AeternalEverwatcherPlugin.deferredTransitionInfo = null;
                return true;
            }
            AeternalEverwatcherPlugin.deferredTransitionInfo = info;
            AeternalEverwatcherPlugin.Log?.LogInfo($"[AeternalEverwatcher] Held scene transition to '{info?.SceneName}' until DesperationSpears finishes!");
            return false;
        }
        catch
        {
            return true;
        }
    }

    // Mutually exclusive Parry vs Normal damage prefix on HealthManager.Hit:
    // - If this is the 3000-damage execution hit at END_FIGHT_QUOTA, let it proceed.
    // - If a NailClash already occurred on this frame, skip HealthManager.Hit completely (return false) so he never takes both parry and normal damage!
    // - If boss is in any of the 18 StateData.parryableStates, trigger NailClash + ExecuteNailClashEffects() and return false so HealthManager.Hit NEVER falls through to TakeDamage!
    // - Otherwise, enforce __instance.invincible = !Settings.NORMAL_COMBAT and __instance.invincibleFromDirection = 0.
    private static bool HealthManager_Hit(HealthManager __instance, HitInstance hitInstance)
    {
        if (!AeternalEverwatcherPlugin.foundWatcher || __instance == null || AeternalEverwatcherPlugin.controlFsm == null)
            return true;
        if (__instance != AeternalEverwatcherPlugin.healthManager)
            return true;

        // Allow the 3000-damage execution hit when END_FIGHT_QUOTA is reached
        if (hitInstance.DamageDealt >= 3000 && hitInstance.IgnoreInvulnerable)
            return true;

        __instance.invincible = !Settings.NORMAL_COMBAT;
        __instance.invincibleFromDirection = 0;

        // If a sword clash already occurred this frame (via Body Damager tink collider), do NOT process a body hit on the same frame!
        if (_lastNailClashFrame == Time.frameCount)
            return false;

        string activeState = AeternalEverwatcherPlugin.controlFsm.ActiveStateName ?? "";
        if (!StateData.parryableStates.Contains(activeState))
        {
            return true;
        }

        DamageHero? damager = AeternalEverwatcherPlugin.damageHeroComponent;
        if (damager == null)
        {
            Transform? bd = __instance.gameObject.transform.Find("Body Damager") ?? __instance.gameObject.transform.root.Find("Body Damager");
            if (bd != null) damager = bd.GetComponent<DamageHero>();
        }
        if (damager != null)
        {
            AeternalEverwatcherPlugin.Instance.StartCoroutine(damager.NailClash(0f, "Nail Attack", AeternalEverwatcherPlugin.transform.position));
        }
        GameManager.instance.FreezeMoment(FreezeMomentTypes.NailClashEffect);
        ExecuteNailClashEffects();
        // Return false so a parried hit NEVER also runs HealthManager.Hit -> TakeDamage!
        return false;
    }

    // Hard guard on HealthManager.TakeDamage so Aeternal Everwatcher can NEVER take normal damage in Parry-Only mode
    // (even from spells/tools that bypass IsBlockingByDirection), and can NEVER take normal damage on the same frame as a parry in Normal Combat mode!
    private static bool HealthManager_TakeDamage_Prefix(HealthManager __instance, HitInstance hitInstance)
    {
        if (!AeternalEverwatcherPlugin.foundWatcher || __instance == null || __instance != AeternalEverwatcherPlugin.healthManager)
            return true;

        // Allow the 3000-damage execution hit at END_FIGHT_QUOTA
        if (hitInstance.DamageDealt >= 3000 && hitInstance.IgnoreInvulnerable)
            return true;

        // In default Parry-Only mode, block all normal damage
        if (!Settings.NORMAL_COMBAT)
            return false;

        // In Normal Combat mode, block normal damage if a parry happened on this frame or during a parryable state
        if (_lastNailClashFrame == Time.frameCount)
            return false;

        string activeState = AeternalEverwatcherPlugin.controlFsm?.ActiveStateName ?? "";
        if (StateData.parryableStates.Contains(activeState))
            return false;

        return true;
    }

    private static bool GameManager_FreezeMoment(GameManager __instance, FreezeMomentTypes type, Action onFinish)
    {
        if (!AeternalEverwatcherPlugin.foundWatcher || type != FreezeMomentTypes.NailClashEffect) return true;
        ExecuteNailClashEffects();
        if (Settings.PARRY_TIME_FREEZE >= 0 && Settings.PARRY_TIME_FREEZE <= 0.261f)
        {
            AeternalEverwatcherPlugin.Instance.StartCoroutine(GameManager.instance.FreezeMoment(0.01f, Settings.PARRY_TIME_FREEZE - 0.11f, 0.1f, 0f));
            return false;
        }
        return true;
    }

    private static bool GameManager_FreezeMoment_Single(GameManager __instance, FreezeMomentTypes type)
    {
        return GameManager_FreezeMoment(__instance, type, null!);
    }

    private static void NailClash_Postfix_Float_Str_V3(DamageHero __instance, float a, string b, Vector3 c)
    {
        if (!AeternalEverwatcherPlugin.foundWatcher) return;
        ExecuteNailClashEffects();
    }

    private static void NailClash_Postfix_Int_Str_V3(DamageHero __instance, int a, string b, Vector3 c)
    {
        if (!AeternalEverwatcherPlugin.foundWatcher) return;
        ExecuteNailClashEffects();
    }

    private static void NailClash_Postfix_Float_Str_V2(DamageHero __instance, float a, string b, Vector2 c)
    {
        if (!AeternalEverwatcherPlugin.foundWatcher) return;
        ExecuteNailClashEffects();
    }

    private static void NailClash_Postfix_Int_Str_V2(DamageHero __instance, int a, string b, Vector2 c)
    {
        if (!AeternalEverwatcherPlugin.foundWatcher) return;
        ExecuteNailClashEffects();
    }

    private static void DamageHero_NailClash(DamageHero __instance)
    {
        if (!AeternalEverwatcherPlugin.foundWatcher) return;
        ExecuteNailClashEffects();
    }

    private static void HeroController_NailParry_Postfix()
    {
        if (!AeternalEverwatcherPlugin.foundWatcher) return;
        ExecuteNailClashEffects();
    }

    private static void DamageHero_TryClashTinkCollider_Postfix(DamageHero __instance, Collider2D collider, bool __result)
    {
        if (!AeternalEverwatcherPlugin.foundWatcher || !__result) return;
        ExecuteNailClashEffects();
    }

    private static bool HeroController_TakeDamage_Prefix(GameObject? go, CollisionSide damageSide, int damageAmount, HazardType hazardType)
    {
        try
        {
            if (!AeternalEverwatcherPlugin.foundWatcher) return true;
            if (!AeternalEverwatcherPlugin.HasRecentParryProtection(0.65f)) return true;

            // If go is null (SpawnGroundWave floor check) or is a sand wave / sandburst / groundWave / pcrBurst / Body Damager,
            // block the damage so Hornet never takes sand or follow-up contact damage right after parrying!
            if (go == null) return false;
            string n = go.name ?? "";
            string pn = go.transform.parent != null ? (go.transform.parent.name ?? "") : "";
            string rn = go.transform.root != null ? (go.transform.root.name ?? "") : "";
            if (n.IndexOf("sand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Wave", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Burst", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("damager", StringComparison.OrdinalIgnoreCase) >= 0 ||
                pn.IndexOf("sand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                pn.IndexOf("Wave", StringComparison.OrdinalIgnoreCase) >= 0 ||
                pn.IndexOf("Burst", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("sand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("Wave", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("Burst", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }
        }
        catch { }
        return true;
    }

    private static System.Collections.IEnumerator PostParrySandAndIframeGuardRoutine(float iframeDuration)
    {
        Pools.SetAllActiveSandDamagersEnabled(false);
        if (HeroController.instance != null)
            HeroController.instance.StartInvulnerable(iframeDuration);
        yield return null;
        if (HeroController.instance != null)
            HeroController.instance.StartInvulnerable(iframeDuration);
        yield return new WaitForSeconds(0.65f);
        if (!AeternalEverwatcherPlugin.HasRecentParryProtection(0.60f))
        {
            Pools.SetAllActiveSandDamagersEnabled(true);
        }
    }

    private static void ExecuteNailClashEffects()
    {
        if (!AeternalEverwatcherPlugin.foundWatcher || AeternalEverwatcherPlugin.controlFsm == null || AeternalEverwatcherPlugin.healthManager == null)
            return;

        int frame = Time.frameCount;
        if (_lastNailClashFrame == frame) return;
        _lastNailClashFrame = frame;

        AeternalEverwatcherPlugin.lastParryUnscaledTime = Time.unscaledTime;
        AeternalEverwatcherPlugin.lastParryGameTime = Time.time;

        if (AeternalEverwatcherPlugin.damageHeroComponent != null)
            AeternalEverwatcherPlugin.damageHeroComponent.enabled = false;

        AeternalEverwatcherPlugin.parryCounter++;
        string activeState = AeternalEverwatcherPlugin.controlFsm.ActiveStateName ?? "";
        float iframeSeconds = StateData.iframeStates.Contains(activeState) ? 0.65f : 0.45f;
        HeroController.instance.StartInvulnerable(iframeSeconds);
        AeternalEverwatcherPlugin.Instance.StartCoroutine(PostParrySandAndIframeGuardRoutine(iframeSeconds));

        if (!GameManager.instance.TimeSlowed)
            GameManager.instance.FreezeMoment(FreezeMomentTypes.NailClashEffect);

        if (AeternalEverwatcherPlugin.healthManager.SpriteFlash != null)
            AeternalEverwatcherPlugin.healthManager.SpriteFlash.flashArmoured();

        // Original PC mod grants 1 full Silk per parry: HeroController.instance.AddSilk(1, false);
        HeroController.instance.AddSilk(1, false);

        AeternalEverwatcherPlugin.Log?.LogInfo($"[AeternalEverwatcher] Parry #{AeternalEverwatcherPlugin.parryCounter} (P2={AeternalEverwatcherPlugin.PHASE_2}/{Settings.PHASE_2_QUOTA}, P3={AeternalEverwatcherPlugin.PHASE_3}/{Settings.PHASE_3_QUOTA}, End={Settings.END_FIGHT_QUOTA}, state='{activeState}')");

        if (!Settings.NORMAL_COMBAT)
        {
            if (AeternalEverwatcherPlugin.parryCounter < Settings.END_FIGHT_QUOTA ||
                !AeternalEverwatcherPlugin.PHASE_2 ||
                !AeternalEverwatcherPlugin.PHASE_3)
            {
                return;
            }
            AeternalEverwatcherPlugin.ResetFlags();
            HealthManager_Die_Prefix(AeternalEverwatcherPlugin.healthManager);
            AeternalEverwatcherPlugin.healthManager.hp = 1;
            AeternalEverwatcherPlugin.healthManager.TakeDamage(new HitInstance
            {
                Source = HeroController.instance.gameObject,
                AttackType = AttackTypes.Spell,
                DamageDealt = 3000,
                Direction = 0,
                Multiplier = 1f,
                MagnitudeMultiplier = 1f,
                IgnoreInvulnerable = true,
                HitEffectsType = EnemyHitEffectsProfile.EffectsTypes.Full,
                IsNailTag = true
            });
        }
        else
        {
            var hpAfterSubtract = AeternalEverwatcherPlugin.healthManager.hp - PlayerData.instance.nailDamage / 3;
            AeternalEverwatcherPlugin.healthManager.hp = hpAfterSubtract < 1 ? 1 : hpAfterSubtract;
        }
    }
}

public static class BossTitlePatch
{
    private static FieldInfo? _currentEntrySheetsField;

    public static void Apply()
    {
        InjectIntoLanguageSheets();
    }

    public static void InjectIntoLanguageSheets()
    {
        try
        {
            _currentEntrySheetsField ??= AccessTools.Field(typeof(Language), "_currentEntrySheets");
            if (_currentEntrySheetsField?.GetValue(null) is Dictionary<string, Dictionary<string, string>> sheets)
            {
                foreach (var kv in sheets)
                {
                    if (kv.Value == null) continue;
                    if (kv.Value.ContainsKey("GREY_CORAL_WARRIOR_SUPER") || string.Equals(kv.Key, "Titles", StringComparison.OrdinalIgnoreCase))
                    {
                        kv.Value["GREY_CORAL_WARRIOR_SUPER"] = "Aeternal";
                        kv.Value["GREY_CORAL_WARRIOR_MAIN"] = "Everwatcher";
                        kv.Value["GREY_CORAL_WARRIOR_SUB"] = "";
                    }
                }
            }
        }
        catch { }
    }
}
