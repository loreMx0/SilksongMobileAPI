using System;
using System.Collections;
using System.Collections.Generic;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using Silksong.AssetHelper.ManagedAssets;
using Silksong.FsmUtil;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace PaleAutomaton;

public static class CustomBehaviour
{
    private static readonly WaitForSeconds _waitForSeconds1_1 = new(1.1f);
    private static readonly WaitForSeconds _waitForSeconds1_7 = new(1.7f);
    private static readonly WaitForSeconds _waitForSeconds0_05 = new(0.05f);
    private static readonly WaitForSeconds _waitForSeconds0_175 = new(0.175f);
    private static readonly WaitForSeconds _waitForSeconds0_01 = new(0.01f);
    private static readonly WaitForSeconds _waitForSeconds0_55 = new(0.55f);
    private static readonly WaitForSeconds _waitForSeconds0_2 = new(0.2f);
    private static readonly WaitForSeconds _waitForSeconds0_1 = new(0.1f);
    private static readonly WaitForSeconds _waitForSeconds0_8 = new(0.8f);
    private static readonly WaitForSeconds _waitForSeconds0_6 = new(0.6f);
    private static readonly WaitForSeconds _waitForSeconds0_5 = new(0.5f);
    private static readonly WaitForSeconds _waitForSeconds0_15 = new(0.15f);
    private static readonly WaitForSeconds _waitForSeconds0_4 = new(0.4f);
    private static readonly WaitForSeconds _waitForSeconds0_7 = new(0.7f);
    private static readonly WaitForSeconds _waitForSeconds1 = new(1);
    private static readonly WaitForSeconds _waitForSeconds0_3 = new(0.3f);
    private static readonly WaitForSeconds _waitForSeconds10 = new(10);
    public static ManagedAsset<GameObject> SK_PROJECTILE_ASSET = null!;
    public static GameObject skProjectileSetup = null!;
    public static GameObject tpEffectSetup = null!;
    public static GameObject crossSlashSetup = null!;
    public static GameObject crossSlashAnticSetup = null!;
    public static GameObject groundSpikesCollider = null!;
    public static GameObject bellBindEffect = null!;
    public static Rigidbody2D rb = null!;
    public static bool teleporting;
    public static bool csSpam;
    public static bool thirdRisingSlash;
    public static bool inPhase4Transition;
    private static readonly List<int> attackMemory = [3, 4, 5];
    private static string parriedState = "";
    private static int _lastWindSlashFrame = -1;

    //! SPAWN CUSTOM OBJECTS
    public static IEnumerator SpawnWindSlash()
    {
        if (_lastWindSlashFrame == Time.frameCount) yield break;
        _lastWindSlashFrame = Time.frameCount;

        if (!skProjectileSetup)
        {
            Helpers.InitializeProjectileTemplatesFromBoss(PaleAutomatonPlugin.controlFsm);
        }
        if (!skProjectileSetup)
        {
            if (SK_PROJECTILE_ASSET != null)
            {
                try { SK_PROJECTILE_ASSET.Load(); } catch { }
                var attempts = 0;
                const int MaxAttempts = 120;
                while (!Helpers.IsManagedAssetDone(SK_PROJECTILE_ASSET) && attempts++ < MaxAttempts)
                {
                    yield return new WaitForSecondsRealtime(0.05f);
                }
                if (Helpers.IsManagedAssetDone(SK_PROJECTILE_ASSET) && Helpers.GetManagedAssetResult(SK_PROJECTILE_ASSET) != null)
                {
                    var loaded = SK_PROJECTILE_ASSET.InstantiateAsset();
                    if (loaded != null)
                    {
                        Helpers.PrepareWindSlashTemplate(loaded);
                        Object.Destroy(loaded);
                    }
                }
            }
            if (!skProjectileSetup)
            {
                yield break;
            }
        }

        var instance = Pools.GetWindSlash();
        if (instance == null) yield break;

        Helpers.MakeProjectileIgnoreEnvironment(instance);
        Helpers.RemoveProjectileWallEvents(instance);
        Helpers.MakeProjectileRenderAboveWalls(instance);
        if (instance.GetComponent<ProjectileMover>() == null)
            instance.AddComponent<ProjectileMover>();

        var fsm = instance.GetComponent<PlayMakerFSM>();
        instance.SetActive(true);

        var dh = instance.GetComponent<DamageHero>();
        if (dh != null) dh.enabled = !inPhase4Transition;
        yield return inPhase4Transition ? _waitForSeconds10 : _waitForSeconds1;
        if (instance != null)
        {
            instance.SetActive(false);
            fsm?.Reset();
        }
    }

    private static IEnumerator SpawnCrossSlash(float x, float y, float startDelay, float activationDelay, bool randomizePosition = false, float scaleMultiplier = 1, bool csStarter = false, bool iframes = false)
    {
        if (!crossSlashSetup)
        {
            Helpers.InitializeProjectileTemplatesFromBoss(PaleAutomatonPlugin.controlFsm);
        }

        var xOffset = randomizePosition ? Random.Range(-2, 2) + 0.00001f : 0;
        var yOffset = randomizePosition ? Random.Range(-2, 2) + 0.00001f : 0;
        if (csStarter && randomizePosition)
        {
            xOffset /= 2;
            yOffset /= 2;
        }
        var rotation = 90 + (randomizePosition ? Random.Range(-10, 10) : 0) + (csStarter && PaleAutomatonPlugin.songKnight.transform.localScale.x == 1 ? 270 : 90);
        var scaleModifier = Random.Range(2f, 2.3f) * scaleMultiplier;
        yield return new WaitForSeconds(startDelay);
        var antic = Pools.GetCrossSlashAntic();
        if (antic != null)
        {
            antic.transform.localScale = new Vector3(1, 1, 1);
            antic.SetActive(true);
            antic.transform.position = new Vector3(x + xOffset, y + yOffset, antic.transform.position.z);
            antic.transform.localScale *= scaleModifier;
            antic.transform.SetRotation2D(rotation);
            antic.transform.FlipLocalScale(y: true);
        }
        yield return new WaitForSeconds(activationDelay - startDelay);
        if (antic != null) antic.SetActive(false);
        var crossSlash = Pools.GetCrossSlash();
        if (crossSlash == null) yield break;
        crossSlash.transform.localScale = new Vector3(1, 1, 1);
        try
        {
            var csFsm = crossSlash.GetComponent<PlayMakerFSM>();
            csFsm.EnsureFsmLoaded();
            var recycleState = csFsm?.GetState("Recycle");
            if (recycleState != null)
            {
                recycleState.EnsureStateLoaded();
                recycleState.RemoveActionsOfType<RecycleSelf>();
            }
            Helpers.MakeProjectileRenderAboveWalls(crossSlash);
        }
        catch { /*ignored*/ }
        if (iframes) Patches.ExtendParryIframesIfRecentlyParried(0.26f);
        crossSlash.SetActive(true);
        crossSlash.transform.position = antic != null ? antic.transform.position : new Vector3(x + xOffset, y + yOffset, 0);
        crossSlash.transform.localScale *= scaleModifier;
        crossSlash.transform.SetRotation2D(rotation - 20);
        yield return _waitForSeconds0_3;
        if (crossSlash != null) crossSlash.SetActive(false);
    }

    //! MISC
    private static IEnumerator GroundSpikeAntic(GameObject silkSwish, float delay, bool flip = false)
    {
        if (silkSwish == null) yield break;
        silkSwish.SetActive(false);
        yield return new WaitForSeconds(delay);
        if (silkSwish == null) yield break;
        if (silkSwish.transform.childCount > 2)
            Object.Destroy(silkSwish.transform.GetChild(2).gameObject);
        float baseX = HeroController.instance != null ? HeroController.instance.transform.position.x : silkSwish.transform.position.x;
        silkSwish.transform.position = new Vector3(baseX + Random.Range(-10f, 10f), 9.5f, -1.5f);
        silkSwish.transform.localScale = new Vector3(16f, 0.35f, 1f);
        if (flip) silkSwish.transform.FlipLocalScale(x: true);
        silkSwish.SetActive(true);
        yield return _waitForSeconds0_2;
        if (silkSwish != null) Object.Destroy(silkSwish);
    }

    public static IEnumerator LieDown()
    {
        var keepHornetInPlace = HeroController.instance.gameObject.AddComponent<KeepHornetInPlace>();
        var heroController = HeroController.instance;
        var heroAnim = heroController.GetComponent<HeroAnimationController>();
        heroAnim.PlayClipForced("Prostrate");
        yield return _waitForSeconds1;
        var clipLength1 = heroAnim.GetClipDuration("Wake Up Ground");
        heroAnim.PlayClipForced("Wake Up Ground");
        while (clipLength1 > 0f)
        {
            yield return null;
            clipLength1 -= Time.deltaTime;
        }
        keepHornetInPlace.enabled = false;
    }

    public static IEnumerator DeathSequence()
    {
        yield return _waitForSeconds0_7;
        PaleAutomatonPlugin.songKnight = null!;
        GameManager.instance.BeginSceneTransition(new GameManager.SceneLoadInfo
        {
            IsFirstLevelForPlayer = false,
            SceneName = "Hang_17b",
            SceneResourceLocation = null,
            AsyncPriority = 0,
            HeroLeaveDirection = null,
            EntryGateName = null,
            EntryDelay = 0,
            EntrySkip = false,
            PreventCameraFadeOut = false,
            WaitForSceneTransitionCameraFade = false,
            Visualization = GameManager.SceneLoadVisualizations.Default,
            AlwaysUnloadUnusedAssets = false,
            ForceWaitFetch = false,
            TransitionID = 0
        });
        yield return _waitForSeconds0_4;
        if (PaleAutomatonPlugin.songKnight == null) yield break;
        PaleAutomatonPlugin.songKnight.transform.position = PaleAutomatonPlugin.songKnight.transform.position with { x = 500000 };
        var corpseTransform = PaleAutomatonPlugin.songKnight.transform.Find("Corpse Song Knight(Clone)");
        if (corpseTransform == null) yield break;
        var corpse = corpseTransform.gameObject;
        corpse.SetActive(true);
        var corpseFsm = corpse.GetComponent<PlayMakerFSM>();
        corpseFsm.EnsureFsmLoaded();
        corpseFsm.SetState("Land");
        var animAct = corpseFsm.GetFirstActionOfType<Tk2dPlayAnimationWithEvents>("Leave Antic");
        if (animAct != null) animAct.clipName = "Bow";
        corpseFsm.GetState("Leave Antic")?.RemoveActionsOfType<AudioPlayRandomVoiceFromTableV2>();
        corpseFsm.GetState("Leave Antic").AddCustomMethod(() => corpse.transform.FlipLocalScale(x: true));
        corpseFsm.GetState("Leave Jump").AddCustomMethod(() =>
        {
            PaleAutomatonPlugin.Instance.StartCoroutine(Helpers.TpEffect(corpse: true));
            corpse.transform.position = corpse.transform.position with { x = 500000 };
        });
        corpse.transform.position = new Vector3(50.0426f, 27.0411f, 0.0097f);
    }

    public static IEnumerator AnticParry()
    {
        var currentState = PaleAutomatonPlugin.controlFsm.ActiveStateName;
        if (parriedState.Equals(currentState)) yield break;
        PaleAutomatonPlugin.controlFsm.SetState("Parry Dir");
        yield return _waitForSeconds0_15;
        parriedState = currentState;
        PaleAutomatonPlugin.controlFsm.SetState(currentState switch
        {
            "Dive Antic" => "Dive Dir",
            _ => currentState
        });
    }

    public static IEnumerator Teleport(float x, float y, string nextState, float delay = 0.2f, float finishNextStateIn = -1, bool lookAtHornet = false)
    {
        teleporting = true;
        if (rb != null) rb.velocity = Vector2.zero;
        PaleAutomatonPlugin.controlFsm.Fsm.manualUpdate = true;
        var transform = PaleAutomatonPlugin.songKnight.transform;
        PaleAutomatonPlugin.Instance.StartCoroutine(Helpers.TpEffect());
        transform.position = transform.position with { y = HeroController.instance.transform.position.y + 100 };
        PaleAutomatonPlugin.controlFsm.SetState("First Idle");
        yield return new WaitForSeconds(delay);
        transform.position = transform.position with { x = x, y = y };
        if (rb != null) rb.velocity = Vector2.zero;
        PaleAutomatonPlugin.Instance.StartCoroutine(Helpers.TpEffect());
        PaleAutomatonPlugin.controlFsm.Fsm.manualUpdate = false;
        PaleAutomatonPlugin.controlFsm.SetState(nextState);
        if (lookAtHornet) Helpers.LookAtHornet();
        else PaleAutomatonPlugin.songKnight.transform.rotation = Quaternion.Euler(0, 0, 0);
        if (finishNextStateIn != -1)
        {
            yield return new WaitForSeconds(finishNextStateIn);
            PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
        }
        Helpers.DisableChargingEffects();
        teleporting = false;
    }

    //! PHASE TRANSITIONS
    public static IEnumerator Phase2Transition()
    {
        teleporting = true;
        yield return null;
        PaleAutomatonPlugin.Log?.LogInfo("[PaleAutomaton] Entering Phase 2 Transition!");
        PaleAutomatonPlugin.controlFsm.EnsureFsmLoaded();
        Helpers.DisableChargingEffects();
        if (PaleAutomatonPlugin.rb != null)
        {
            PaleAutomatonPlugin.rb.velocity = Vector2.zero;
            PaleAutomatonPlugin.rb.gravityScale = 3f;
        }
        if (PaleAutomatonPlugin.songKnight != null && HeroController.instance != null)
        {
            var pos = PaleAutomatonPlugin.songKnight.transform.position;
            float clampedX = Mathf.Clamp(pos.x, HeroController.instance.transform.position.x - 16f, HeroController.instance.transform.position.x + 16f);
            PaleAutomatonPlugin.songKnight.transform.position = new Vector3(clampedX, 7.62f, pos.z);
            PaleAutomatonPlugin.songKnight.transform.rotation = Quaternion.identity;
        }
        StartRoarEmitter? roarAction = null;
        var parryStance = PaleAutomatonPlugin.controlFsm.GetState("Parry Stance");
        if (parryStance != null)
        {
            parryStance.EnsureStateLoaded();
            roarAction = new StartRoarEmitter
            {
                spawnPoint = new FsmOwnerDefault { gameObject = PaleAutomatonPlugin.songKnight, GameObject = PaleAutomatonPlugin.songKnight },
                delay = 0f,
                stunHero = false,
                roarBurst = false,
                isSmall = false,
                noVisualEffect = false,
                forceThroughBind = true,
                stopOnExit = true
            };
            try { roarAction.Init(parryStance); } catch { }
            parryStance.AddAction(roarAction);
        }
        PaleAutomatonPlugin.controlFsm.SetState("Parry Stance");
        if (PaleAutomatonPlugin.rb != null) PaleAutomatonPlugin.rb.velocity = Vector2.zero;
        PaleAutomatonPlugin.controlFsm.Fsm.manualUpdate = true;
        HeroController.instance.StartInvulnerable(1.3f);
        yield return _waitForSeconds1;
        PaleAutomatonPlugin.controlFsm.Fsm.manualUpdate = false;
        if (PaleAutomatonPlugin.rb != null)
        {
            PaleAutomatonPlugin.rb.velocity = Vector2.zero;
            PaleAutomatonPlugin.rb.gravityScale = 3f;
        }
        teleporting = false;
        PaleAutomatonPlugin.controlFsm.SetState("First Idle");
        try { roarAction?.OnExit(); } catch { }
        PaleAutomatonPlugin.controlFsm.GetState("Parry Stance")?.RemoveActionsOfType<StartRoarEmitter>();
        StopAllActiveRoarEmitters();
    }

    private static void StopAllActiveRoarEmitters()
    {
        try
        {
            if (GameCameras.instance != null && GameCameras.instance.gameObject != null)
            {
                FSMUtility.SendEventToGameObject(GameCameras.instance.gameObject, "END", true);
            }
            if (PaleAutomatonPlugin.songKnight != null)
            {
                FSMUtility.SendEventToGameObject(PaleAutomatonPlugin.songKnight, "END", true);
                foreach (var src in PaleAutomatonPlugin.songKnight.GetComponentsInChildren<AudioSource>(true))
                {
                    if (src != null && src.isPlaying && (src.loop || (src.clip != null && src.clip.name.IndexOf("roar", StringComparison.OrdinalIgnoreCase) >= 0) || (src.clip != null && src.clip.name.IndexOf("scream", StringComparison.OrdinalIgnoreCase) >= 0)))
                    {
                        src.Stop();
                    }
                }
            }
            foreach (var fsm in Object.FindObjectsByType<PlayMakerFSM>(FindObjectsSortMode.None))
            {
                if (fsm == null || fsm.gameObject == null) continue;
                string gn = fsm.gameObject.name ?? "";
                string fn = fsm.FsmName ?? "";
                if (gn.IndexOf("Roar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    fn.IndexOf("Roar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    gn.IndexOf("Wave Emitter", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    try { fsm.SendEvent("END"); } catch { }
                    try { FSMUtility.SendEventToGameObject(fsm.gameObject, "END", true); } catch { }
                }
            }
        }
        catch { }
    }

    public static IEnumerator Phase3Transition()
    {
        yield return null;
        PaleAutomatonPlugin.Log?.LogInfo("[PaleAutomaton] Entering Phase 3 Transition!");
        PaleAutomatonPlugin.controlFsm.EnsureFsmLoaded();
        Helpers.DisableChargingEffects();
        yield return Teleport(100, HeroController.instance.transform.position.y + 500, "First Idle");
        teleporting = true;
        PaleAutomatonPlugin.controlFsm.Fsm.manualUpdate = true;
        if (InfiniteTerrainMover.cameraLockArea != null)
        {
            InfiniteTerrainMover.cameraLockArea.cameraYMax = 15;
            InfiniteTerrainMover.cameraLockArea.enabled = false;
            InfiniteTerrainMover.cameraLockArea.enabled = true;
            InfiniteTerrainMover.cameraLockArea.InvokeOnInsideStateChanged(true);
        }
        yield return _waitForSeconds0_4;

        var bigTitleObj = PaleAutomatonPlugin.bigTitleInstance != null
            ? PaleAutomatonPlugin.bigTitleInstance
            : GameObject.Find("Boss Title(Clone)");
        GameObject? silkSwishOriginal = null;
        if (bigTitleObj != null && bigTitleObj.transform.childCount > 0)
        {
            silkSwishOriginal = bigTitleObj.transform.GetChild(0).gameObject;
            silkSwishOriginal.SetActive(false);
            foreach (var spriteRenderer in silkSwishOriginal.GetComponentsInChildren<SpriteRenderer>(true))
                spriteRenderer.sortingOrder = 500;
            float hx = HeroController.instance != null ? HeroController.instance.transform.position.x : 125f;
            silkSwishOriginal.transform.position = new Vector3(hx, 9.5f, -1.5f);
            silkSwishOriginal.transform.localScale = new Vector3(16f, 0.35f, 1f);
            PaleAutomatonPlugin.Instance.StartCoroutine(GroundSpikeAntic(Object.Instantiate(silkSwishOriginal), 0)); yield return null;
            PaleAutomatonPlugin.Instance.StartCoroutine(GroundSpikeAntic(Object.Instantiate(silkSwishOriginal), 0.5f, true)); yield return null;
            PaleAutomatonPlugin.Instance.StartCoroutine(GroundSpikeAntic(Object.Instantiate(silkSwishOriginal), 0.2f)); yield return null;
            PaleAutomatonPlugin.Instance.StartCoroutine(GroundSpikeAntic(Object.Instantiate(silkSwishOriginal), 0.25f, true)); yield return null;
            PaleAutomatonPlugin.Instance.StartCoroutine(GroundSpikeAntic(Object.Instantiate(silkSwishOriginal), 0.4f)); yield return null;
            PaleAutomatonPlugin.Instance.StartCoroutine(GroundSpikeAntic(Object.Instantiate(silkSwishOriginal), 0.45f, true)); yield return null;
            PaleAutomatonPlugin.Instance.StartCoroutine(GroundSpikeAntic(Object.Instantiate(silkSwishOriginal), 0.6f)); yield return null;
            PaleAutomatonPlugin.Instance.StartCoroutine(GroundSpikeAntic(Object.Instantiate(silkSwishOriginal), 0.65f, true)); yield return null;
            PaleAutomatonPlugin.Instance.StartCoroutine(GroundSpikeAntic(Object.Instantiate(silkSwishOriginal), 0.8f)); yield return null;
            PaleAutomatonPlugin.Instance.StartCoroutine(GroundSpikeAntic(Object.Instantiate(silkSwishOriginal), 0.85f, true)); yield return null;
        }

        yield return Teleport(500, HeroController.instance.transform.position.y + 100, "First Idle");
        teleporting = true;
        PaleAutomatonPlugin.controlFsm.Fsm.manualUpdate = true;
        yield return _waitForSeconds0_6;
        if (silkSwishOriginal != null)
        {
            float hx = HeroController.instance != null ? HeroController.instance.transform.position.x : 125f;
            silkSwishOriginal.transform.position = new Vector3(hx, 9.5f, -1.5f);
            silkSwishOriginal.transform.localScale = new Vector3(60f, 0.45f, 1f);
            silkSwishOriginal.SetActive(true);
        }
        yield return _waitForSeconds0_4;
        if (silkSwishOriginal != null) silkSwishOriginal.SetActive(false);

        var windSlashHit = PaleAutomatonPlugin.songKnight.transform.Find("WindSlash Hit");
        if (windSlashHit != null) Object.Destroy(windSlashHit.gameObject);

        PaleAutomatonPlugin.EnsureGroundSpikesBuilt();
        if (PaleAutomatonPlugin.groundSpikesParent != null)
        {
            if (Helpers.mainTerrainArt != null && PaleAutomatonPlugin.groundSpikesParent.transform.parent != Helpers.mainTerrainArt.transform)
            {
                PaleAutomatonPlugin.groundSpikesParent.transform.SetParent(Helpers.mainTerrainArt.transform, true);
            }
            PaleAutomatonPlugin.groundSpikesParent.SetActive(true);
            for (var i = 0; i < PaleAutomatonPlugin.groundSpikesParent.transform.childCount; i++)
            {
                var setTr = PaleAutomatonPlugin.groundSpikesParent.transform.GetChild(i);
                setTr.gameObject.SetActive(true);
                foreach (var sr in setTr.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (sr != null)
                    {
                        sr.enabled = true;
                        if (sr.sortingOrder < 50) sr.sortingOrder = 50;
                    }
                }
            }
        }
        if (Helpers.clonedGroundSpikes != null)
        {
            Helpers.clonedGroundSpikes.SetActive(true);
            for (var i = 0; i < Helpers.clonedGroundSpikes.transform.childCount; i++)
            {
                var setTr = Helpers.clonedGroundSpikes.transform.GetChild(i);
                setTr.gameObject.SetActive(true);
                foreach (var sr in setTr.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (sr != null)
                    {
                        sr.enabled = true;
                        if (sr.sortingOrder < 50) sr.sortingOrder = 50;
                    }
                }
            }
        }
        if (groundSpikesCollider != null) groundSpikesCollider.SetActive(true);
        if (Helpers.clonedGroundSpikesCollider != null) Helpers.clonedGroundSpikesCollider.SetActive(true);
        PaleAutomatonPlugin.Log?.LogInfo($"[PaleAutomaton] Phase 3 Ground Spikes activated (main children={PaleAutomatonPlugin.groundSpikesParent?.transform.childCount ?? -1}, cloned children={Helpers.clonedGroundSpikes?.transform.childCount ?? -1})");

        if (!Settings.DISABLE_CAMERA_ZOOMOUT) PaleAutomatonPlugin.Instance.StartCoroutine(PaleAutomatonPlugin.FancyZoomOut(2, 0.575f));
        yield return _waitForSeconds0_5;
        if (PaleAutomatonPlugin.terrainCollider != null)
            PaleAutomatonPlugin.terrainCollider.transform.position = PaleAutomatonPlugin.terrainCollider.transform.position with { y = -50 };
        var otherTerrainCollider = Helpers.clonedTerrainArt != null ? Helpers.clonedTerrainArt.transform.Find("Terrain Collider") : null;
        if (otherTerrainCollider != null)
            otherTerrainCollider.transform.position = otherTerrainCollider.transform.position with { y = -50 };
        yield return _waitForSeconds0_5;
        if (InfiniteTerrainMover.cameraLockArea != null)
        {
            InfiniteTerrainMover.cameraLockArea.cameraYMax = 100000;
            InfiniteTerrainMover.cameraLockArea.enabled = false;
            InfiniteTerrainMover.cameraLockArea.enabled = true;
            InfiniteTerrainMover.cameraLockArea.InvokeOnInsideStateChanged(true);
        }
        if (Settings.CUSTOM_POGO_HITBOX) Helpers.ToggleDownSlashHitbox(true);
        if (Settings.BELL_BIND_EFFECT_ON_THE_BOSS && PaleAutomatonPlugin.BELL_BIND_EFFECT != null)
        {
            PaleAutomatonPlugin.BELL_BIND_EFFECT.Load();
            var attempts = 0;
            const int MaxAttempts = 120;
            while (!Helpers.IsManagedAssetDone(PaleAutomatonPlugin.BELL_BIND_EFFECT) && attempts++ < MaxAttempts)
            {
                yield return new WaitForSecondsRealtime(0.05f);
            }
            if (Helpers.IsManagedAssetDone(PaleAutomatonPlugin.BELL_BIND_EFFECT) && Helpers.GetManagedAssetResult(PaleAutomatonPlugin.BELL_BIND_EFFECT) != null)
            {
                bellBindEffect = PaleAutomatonPlugin.BELL_BIND_EFFECT.InstantiateAsset();
                bellBindEffect.transform.SetParent(PaleAutomatonPlugin.songKnight.transform);
                bellBindEffect.GetComponent<FollowTransform>().enabled = false;
                bellBindEffect.transform.localScale = new Vector3(1.7f, 1.7f, 1);
                bellBindEffect.transform.localPosition = Vector3.zero;
                bellBindEffect.SetActive(true);
            }
        }
        var risingSlash = PaleAutomatonPlugin.songKnight.transform.Find("Rising Slash");
        if (risingSlash != null) risingSlash.transform.localScale = new Vector3(1, 1f, 1);
        teleporting = false;
        PaleAutomatonPlugin.Instance.StartCoroutine(SelectPhase3Attack());
    }

    private static IEnumerator Phase4Transition()
    {
        PaleAutomatonPlugin.Log?.LogInfo("[PaleAutomaton] Entering Phase 4 Transition!");
        Helpers.DisableChargingEffects();
        inPhase4Transition = true;
        var hPos = HeroController.instance.transform.position;
        var yPos = Math.Clamp(hPos.y - 8, 20, hPos.y + 9999);
        yield return Teleport(hPos.x, yPos, "Windslash A");
        PaleAutomatonPlugin.songKnight.transform.Find("Charge Effect")?.gameObject.SetActive(true);
        PaleAutomatonPlugin.songKnight.transform.localScale = PaleAutomatonPlugin.songKnight.transform.localScale with { x = 1 };
        PaleAutomatonPlugin.songKnight.transform.SetRotation2D(90);
        PaleAutomatonPlugin.controlFsm.Fsm.Stop();
        yield return _waitForSeconds0_8;
        PaleAutomatonPlugin.controlFsm.Fsm.Start();
        PaleAutomatonPlugin.controlFsm.SetState("WindSlash");
        PaleAutomatonPlugin.songKnight.transform.Find("Charge Effect")?.gameObject.SetActive(false);
        yield return _waitForSeconds0_1;
        if (PaleAutomatonPlugin.groundSpikesParent != null) PaleAutomatonPlugin.groundSpikesParent.SetActive(false);
        if (Helpers.mainTerrainArt != null) Helpers.mainTerrainArt.SetActive(false);
        if (Helpers.clonedTerrainArt != null) Helpers.clonedTerrainArt.SetActive(false);
        yield return _waitForSeconds0_2;
        PaleAutomatonPlugin.songKnight.transform.SetRotation2D(0);
        yield return Teleport(hPos.x, HeroController.instance.transform.position.y + 100, "First Idle");
        inPhase4Transition = false;
        yield return _waitForSeconds0_5;
    }

    //! PHASE 2
    private static IEnumerator WaitUntilDiveLandedAndResetGroundPhysics(float maxWaitSeconds)
    {
        float elapsed = 0f;
        while (elapsed < maxWaitSeconds && PaleAutomatonPlugin.songKnight != null && !PaleAutomatonPlugin.PHASE_3)
        {
            string st = PaleAutomatonPlugin.controlFsm?.ActiveStateName ?? "";
            if (st == "Dive Land" || st == "Idle" || st == "First Idle" ||
                (st == "Dive" && PaleAutomatonPlugin.songKnight.transform.position.y <= 12.2f))
            {
                break;
            }
            elapsed += Time.deltaTime;
            yield return null;
        }
        if (PaleAutomatonPlugin.songKnight != null && !PaleAutomatonPlugin.PHASE_3)
        {
            PaleAutomatonPlugin.songKnight.transform.rotation = Quaternion.identity;
            if (rb != null)
            {
                rb.velocity = Vector2.zero;
                if (rb.gravityScale <= 0.01f) rb.gravityScale = 1f;
            }
        }
    }

    public static IEnumerator RisingSlashStarter()
    {
        PaleAutomatonPlugin.customComboSequence = true;
        yield return _waitForSeconds0_55;
        if (PaleAutomatonPlugin.PHASE_3) { PaleAutomatonPlugin.customComboSequence = false; yield break; }
        if (rb != null) rb.velocity = Vector2.zero;
        PaleAutomatonPlugin.controlFsm.SetState("CrossSlash 1");
        yield return _waitForSeconds0_1;
        if (PaleAutomatonPlugin.PHASE_3) { PaleAutomatonPlugin.customComboSequence = false; yield break; }
        PaleAutomatonPlugin.controlFsm.SetState("Rising Slash Antic");
        var rsVel = PaleAutomatonPlugin.controlFsm.GetFirstActionOfType<SetVelocityByScale>("Rising Slash");
        if (rsVel != null) rsVel.speed = -70f;
        yield return _waitForSeconds0_01;
        PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
        yield return _waitForSeconds0_4;
        if (PaleAutomatonPlugin.PHASE_3) { PaleAutomatonPlugin.customComboSequence = false; yield break; }
        if (rb != null) rb.velocity = Vector2.zero;
        PaleAutomatonPlugin.controlFsm.SetState("Windslash A");
        yield return _waitForSeconds0_3;
        PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
        if (Random.value > 0.5f)
        {
            yield return _waitForSeconds0_2;
            if (!PaleAutomatonPlugin.PHASE_3)
            {
                if (rb != null) rb.velocity = Vector2.zero;
                PaleAutomatonPlugin.controlFsm.SetState("WindSlash");
            }
            yield return _waitForSeconds0_2;
            if (!PaleAutomatonPlugin.PHASE_3)
            {
                PaleAutomatonPlugin.controlFsm.SetState("Dive Dir");
            }
            yield return _waitForSeconds0_2;
        }
        else
        {
            yield return _waitForSeconds0_175;
            if (!PaleAutomatonPlugin.PHASE_3)
            {
                PaleAutomatonPlugin.controlFsm.SetState("Dive Dir");
                yield return _waitForSeconds0_05;
                PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
                yield return WaitUntilDiveLandedAndResetGroundPhysics(0.65f);
                if (!PaleAutomatonPlugin.PHASE_3)
                {
                    PaleAutomatonPlugin.controlFsm.SetState("Windslash G");
                    yield return _waitForSeconds0_3;
                    PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
                }
            }
        }
        if (rsVel != null) rsVel.speed = -80f;
        yield return _waitForSeconds0_3;
        PaleAutomatonPlugin.customComboSequence = false;
    }

    public static IEnumerator DoubleWindslashStarter()
    {
        PaleAutomatonPlugin.customComboSequence = true;
        yield return _waitForSeconds0_2;
        if (PaleAutomatonPlugin.PHASE_3) { PaleAutomatonPlugin.customComboSequence = false; yield break; }
        if (rb != null) rb.velocity = Vector2.zero;
        PaleAutomatonPlugin.controlFsm.SetState("WindSlash");
        yield return _waitForSeconds0_2;
        if (PaleAutomatonPlugin.PHASE_3) { PaleAutomatonPlugin.customComboSequence = false; yield break; }
        PaleAutomatonPlugin.controlFsm.SetState("Dive Dir");
        yield return WaitUntilDiveLandedAndResetGroundPhysics(0.85f);
        if (!PaleAutomatonPlugin.PHASE_3)
        {
            PaleAutomatonPlugin.controlFsm.SetState("Windslash G");
            yield return _waitForSeconds0_3;
            PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
        }
        yield return _waitForSeconds0_3;
        PaleAutomatonPlugin.customComboSequence = false;
    }

    public static IEnumerator RapidSlashFollowup()
    {
        yield return null;
        if (PaleAutomatonPlugin.PHASE_3) { PaleAutomatonPlugin.customComboSequence = false; yield break; }
        if (rb != null)
        {
            rb.velocity = new Vector2(0f, Mathf.Min(0f, rb.velocity.y));
            rb.gravityScale = 3f;
        }
        PaleAutomatonPlugin.controlFsm.SetState("DashStab Antic");
        PaleAutomatonPlugin.Instance.StartCoroutine(Helpers.ScheduleNextState(0.4f, "Stab 3"));
        yield return _waitForSeconds0_3;
        PaleAutomatonPlugin.customComboSequence = false;
    }

    public static IEnumerator DiveStarter()
    {
        PaleAutomatonPlugin.customComboSequence = true;
        if (rb != null)
        {
            rb.velocity = Vector2.zero;
            rb.gravityScale = 3f;
        }
        var radpiSlash = Random.value > 0.5f;
        if (radpiSlash)
        {
            yield return _waitForSeconds0_3;
            if (!PaleAutomatonPlugin.PHASE_3)
            {
                PaleAutomatonPlugin.rapidSlashFollowupAllowed = true;
                PaleAutomatonPlugin.controlFsm.SetState("Rapid Slash Dash");
            }
        }
        else
        {
            yield return _waitForSeconds0_2;
            if (!PaleAutomatonPlugin.PHASE_3)
            {
                PaleAutomatonPlugin.controlFsm.SetState("Rising Slash Antic");
                yield return _waitForSeconds0_15;
                PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
                yield return _waitForSeconds0_4;
                if (!PaleAutomatonPlugin.PHASE_3)
                {
                    if (rb != null) rb.velocity = Vector2.zero;
                    PaleAutomatonPlugin.controlFsm.SetState("CS Antic");
                    yield return _waitForSeconds0_1;
                    PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
                    yield return _waitForSeconds0_3;
                    if (!PaleAutomatonPlugin.PHASE_3)
                    {
                        if (rb != null) rb.velocity = Vector2.zero;
                        PaleAutomatonPlugin.controlFsm.SetState("Windslash A");
                        yield return _waitForSeconds0_3;
                        PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
                    }
                }
            }
        }
        yield return _waitForSeconds0_3;
        if (!radpiSlash)
        {
            if (rb != null && !PaleAutomatonPlugin.PHASE_3) rb.gravityScale = 3f;
            PaleAutomatonPlugin.customComboSequence = false;
        }
    }

    public static IEnumerator CrossSlashStarter()
    {
        PaleAutomatonPlugin.customComboSequence = true;
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(PaleAutomatonPlugin.songKnight.transform.localScale.x * -9 + PaleAutomatonPlugin.songKnight.transform.position.x, PaleAutomatonPlugin.songKnight.transform.position.y - 2, 0.05f, 0.15f, scaleMultiplier: 0.7f, csStarter: true));
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(PaleAutomatonPlugin.songKnight.transform.localScale.x * -15 + PaleAutomatonPlugin.songKnight.transform.position.x, PaleAutomatonPlugin.songKnight.transform.position.y - 3, 0.1f, 0.3f, scaleMultiplier: 0.4f, csStarter: true));
        yield return _waitForSeconds0_1;
        if (!PaleAutomatonPlugin.PHASE_3)
        {
            if (rb != null) rb.velocity = Vector2.zero;
            PaleAutomatonPlugin.controlFsm.SetState("Windslash A");
            yield return _waitForSeconds0_3;
            PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
            yield return _waitForSeconds0_175;
            if (!PaleAutomatonPlugin.PHASE_3)
            {
                PaleAutomatonPlugin.controlFsm.SetState("Dive Dir");
                yield return _waitForSeconds0_05;
                PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
                yield return WaitUntilDiveLandedAndResetGroundPhysics(0.65f);
            }
        }
        PaleAutomatonPlugin.customComboSequence = false;
    }

    //! PHASE 3+4
    private static IEnumerator SelectPhase3Attack()
    {
        if (!PaleAutomatonPlugin.bossScene) yield break;
        while (PaleAutomatonPlugin.songKnight)
        {
            var gravVar = PaleAutomatonPlugin.controlFsm.FsmVariables.GetFsmFloat("Gravity");
            if (gravVar != null) gravVar.Value = 0;
            PaleAutomatonPlugin.controlFsm.SetState("First Idle");
            yield return _waitForSeconds0_5;
            if (PaleAutomatonPlugin.healthManager.hp <= PaleAutomatonPlugin.PHASE_4_THRESHOLD && !PaleAutomatonPlugin.PHASE_4)
            {
                PaleAutomatonPlugin.PHASE_4 = true;
                yield return Phase4Transition();
            }
            if (PaleAutomatonPlugin.PHASE_4)
            {
                if (Helpers.fallKiller != null)
                    Helpers.fallKiller.transform.position = Helpers.fallKiller.transform.position with { x = HeroController.instance.transform.position.x - 250 };
                if (InfiniteTerrainMover.cameraLockArea != null)
                {
                    var claBounds = InfiniteTerrainMover.cameraLockArea.box2d.bounds;
                    claBounds.min = claBounds.min with { x = HeroController.instance.transform.position.x - 500 };
                    claBounds.max = claBounds.max with { x = HeroController.instance.transform.position.x + 500 };
                    InfiniteTerrainMover.cameraLockArea.cameraXMin = HeroController.instance.transform.position.x - 500;
                    InfiniteTerrainMover.cameraLockArea.cameraXMax = HeroController.instance.transform.position.x + 500;
                    InfiniteTerrainMover.cameraLockArea.cameraYMax = HeroController.instance.transform.position.y + 100000;
                    Helpers.UpdateSaveHeroClamps();
                    InfiniteTerrainMover.cameraLockArea.enabled = false;
                    if (Helpers.cameraLockArea != null)
                        Helpers.cameraLockArea.transform.position = Helpers.cameraLockArea.transform.position with { x = HeroController.instance.transform.position.x };
                    InfiniteTerrainMover.cameraLockArea.enabled = true;
                    InfiniteTerrainMover.cameraLockArea.InvokeOnInsideStateChanged(true);
                }
            }
            if (PaleAutomatonPlugin.controlFsm.GetFsmBoolIfExists("Hornet Dead"))
            {
                yield return Teleport(HeroController.instance.transform.position.x, HeroController.instance.transform.position.y + 100, "First Idle");
                yield return _waitForSeconds1;
                Pools.DisableAll();
                yield break;
            }
            int attack;
            do attack = Random.Range(1, 6); while (attackMemory.Contains(attack));
            attackMemory.RemoveAt(0);
            attackMemory.Add(attack);
            yield return attack switch
            {
                1 => WindSlashSpam(),
                2 => LiterallyBoundlessInfinity(),
                3 => CrossSlashSpam(),
                4 => DiveIntoCrossSlash(),
                5 => TripleRisingSlash(),
                _ => throw new ArgumentOutOfRangeException()
            };
        }
        yield return _waitForSeconds1;
        Pools.DisableAll();
    }

    private static IEnumerator LiterallyBoundlessInfinity()
    {
        var direction = Random.value > 0.5f ? -1 : 1;
        var hcPos = HeroController.instance.transform.position;
        var yOffset = Random.Range(-3, 3);
        var xPos = hcPos.x + 13 * direction - yOffset * direction;
        yield return Teleport(xPos, hcPos.y + yOffset, "DashStab Antic", lookAtHornet: true);
        yield return _waitForSeconds1_7;
        PaleAutomatonPlugin.controlFsm.SetState("DashStab Antic");
        yield return _waitForSeconds0_05;
        PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
        yield return _waitForSeconds1_1;
    }

    private static IEnumerator DiveIntoCrossSlash()
    {
        var direction = Random.value > 0.5f ? -1 : 1;
        var hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x + 8.5f * direction, hcPos.y + 5, "Dive Dir");
        yield return _waitForSeconds0_7;
        hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x + 8.5f * -direction, hcPos.y + 5, "Dive Dir", delay: 0, finishNextStateIn: 0.2f);
        yield return _waitForSeconds0_2;
        hcPos = HeroController.instance.transform.position;
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(hcPos.x, hcPos.y, 0f, 0.4f));
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(hcPos.x - 7, hcPos.y + 7, 0.05f, 0.45f, true));
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(hcPos.x + 7, hcPos.y - 7, 0.1f, 0.5f, true));
        yield return Teleport(hcPos.x, hcPos.y + 500, "First Idle", delay: 0f, finishNextStateIn: 0f);
        yield return _waitForSeconds0_8;
        hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x + 8.5f * -direction, hcPos.y + 5, "Dive Dir", finishNextStateIn: 0.2f);
        yield return _waitForSeconds0_2;
        hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x + 8.5f * direction, hcPos.y + 5, "Dive Dir", delay: 0, finishNextStateIn: 0.2f);
        yield return _waitForSeconds0_2;
        hcPos = HeroController.instance.transform.position;
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(hcPos.x, hcPos.y, 0f, 0.4f));
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(hcPos.x + 7, hcPos.y + 7, 0.05f, 0.45f, true));
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(hcPos.x - 7, hcPos.y - 7, 0.1f, 0.5f, true));
        yield return Teleport(hcPos.x, hcPos.y + 500, "First Idle", delay: 0f, finishNextStateIn: 0f);
        yield return _waitForSeconds0_8;
        hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x + 8.5f * -direction, hcPos.y + 5, "Dive Dir", finishNextStateIn: 0.2f);
        yield return _waitForSeconds0_2;
    }

    private static IEnumerator WindSlashSpam()
    {
        var direction = Random.value > 0.5f ? -1 : 1;
        var xOffset = Random.Range(10f, 13f) * direction;
        var yOffset = Random.Range(-4f, 1f);
        var hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x + xOffset, hcPos.y + yOffset, "Windslash A", lookAtHornet: true);
        yield return _waitForSeconds0_6;
        PaleAutomatonPlugin.controlFsm.SetState("WindSlash");
        yield return _waitForSeconds0_2;
        xOffset = Random.Range(10f, 13f) * -direction;
        yOffset = Random.Range(-4f, 1f);
        hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x + xOffset, hcPos.y + yOffset, "Windslash A", lookAtHornet: true);
        yield return _waitForSeconds0_6;
        xOffset = Random.Range(10f, 13f) * direction;
        yOffset = Random.Range(-4f, 1f);
        hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x + xOffset, hcPos.y + yOffset, "Windslash A", lookAtHornet: true);
        yield return _waitForSeconds0_6;
        xOffset = Random.Range(10f, 13f) * -direction;
        yOffset = Random.Range(-4f, 1f);
        hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x + xOffset, hcPos.y + yOffset, "Windslash A", lookAtHornet: true);
        yield return _waitForSeconds0_6;
        PaleAutomatonPlugin.controlFsm.SetState("WindSlash");
        yield return _waitForSeconds0_2;
        PaleAutomatonPlugin.controlFsm.SetState("WindSlash");
        yield return _waitForSeconds0_2;
    }

    private static IEnumerator CrossSlashSpam()
    {
        var anticTime = 0.8f;
        var csWait = PaleAutomatonPlugin.controlFsm.GetFirstActionOfType<Wait>("CS Antic");
        if (csWait != null) csWait.time = anticTime;
        var direction = Random.value > 0.5f ? -1 : 1;
        var hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x + 3 * direction, hcPos.y - 2, "CS Antic", lookAtHornet: true);
        yield return new WaitForSeconds(anticTime + 0.2f);
        hcPos = HeroController.instance.transform.position;
        PaleAutomatonPlugin.Instance.StartCoroutine(Teleport(hcPos.x, hcPos.y + 500, "First Idle"));
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(hcPos.x, hcPos.y, 0, 0.3f, csStarter: true, randomizePosition: true, iframes: true));
        yield return _waitForSeconds0_6;
        hcPos = HeroController.instance.transform.position;
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(hcPos.x, hcPos.y, 0, 0.3f, csStarter: true, randomizePosition: true, iframes: true));
        yield return Teleport(hcPos.x + 3 * -direction, hcPos.y - 2, "CS Antic", lookAtHornet: true);
        yield return new WaitForSeconds(anticTime + 0.2f);
        hcPos = HeroController.instance.transform.position;
        PaleAutomatonPlugin.Instance.StartCoroutine(Teleport(hcPos.x, hcPos.y + 500, "First Idle"));
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(hcPos.x, hcPos.y, 0, 0.3f, csStarter: true, randomizePosition: true, iframes: true));
        yield return _waitForSeconds0_6;
        hcPos = HeroController.instance.transform.position;
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(hcPos.x, hcPos.y, 0, 0.3f, csStarter: true, randomizePosition: true, iframes: true));
        yield return Teleport(hcPos.x + 3 * direction, hcPos.y - 2, "CS Antic", lookAtHornet: true);
        yield return new WaitForSeconds(anticTime + 0.2f);
        hcPos = HeroController.instance.transform.position;
        PaleAutomatonPlugin.Instance.StartCoroutine(Teleport(hcPos.x, hcPos.y + 500, "First Idle"));
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(hcPos.x, hcPos.y, 0, 0.3f, csStarter: true, randomizePosition: true, iframes: true));
        yield return _waitForSeconds0_6;
        hcPos = HeroController.instance.transform.position;
        PaleAutomatonPlugin.Instance.StartCoroutine(SpawnCrossSlash(hcPos.x, hcPos.y, 0, 0.3f, csStarter: true, randomizePosition: true, iframes: true));
        yield return _waitForSeconds0_6;
    }

    private static IEnumerator TripleRisingSlash()
    {
        thirdRisingSlash = false;
        var rsVel = PaleAutomatonPlugin.controlFsm.GetFirstActionOfType<SetVelocityByScale>("Rising Slash");
        if (rsVel != null) rsVel.ySpeed = 40;
        var direction = Random.value > 0.5f ? -1 : 1;
        var hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x + 4 * direction, hcPos.y - 6, "Rising Slash Antic", finishNextStateIn: 0.5f);
        yield return _waitForSeconds0_5;
        PaleAutomatonPlugin.controlFsm.SetState("CrossSlash 1");
        yield return _waitForSeconds0_1;
        hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x + 4 * -direction, hcPos.y - 6, "Rising Slash Antic", finishNextStateIn: 0.1f);
        yield return _waitForSeconds0_5;
        PaleAutomatonPlugin.controlFsm.SetState("CrossSlash 1");
        yield return _waitForSeconds0_1;
        if (rsVel != null)
        {
            rsVel.speed = 0;
            rsVel.ySpeed = 90;
        }
        hcPos = HeroController.instance.transform.position;
        yield return Teleport(hcPos.x, hcPos.y - 6, "Rising Slash Antic", finishNextStateIn: 0.1f);
        yield return _waitForSeconds0_2;
        thirdRisingSlash = true;
        yield return _waitForSeconds0_3;
        PaleAutomatonPlugin.controlFsm.SetState("Windslash A");
        yield return _waitForSeconds0_2;
        PaleAutomatonPlugin.controlFsm.SendEvent("FINISHED");
        if (rsVel != null)
        {
            rsVel.speed = -80;
            rsVel.ySpeed = 15;
        }
        yield return _waitForSeconds0_2;
    }
}
