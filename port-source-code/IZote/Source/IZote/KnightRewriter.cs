using System.Collections.Generic;
using HKMirror.Hooks.OnHooks;
using HKMirror.Reflection;
using HKMirror.Reflection.InstanceClasses;
using HutongGames.PlayMaker;
using Modding.Utils;
using Satchel;
using UnityEngine;

namespace IZote
{
    internal class KnightRewriter
    {
        private float heightScale = 2f;
        private bool preivouslyOnGround;
        private bool mustStomp;
        private Vector3 directionLock;

        public void Initialize(Dictionary<string, Dictionary<string, GameObject>> preloadedObjects)
        {
            OnHeroController.WithOrig.DoAttack += DoAttack;
            OnHeroController.WithOrig.CanDoubleJump += CanDoubleJump;
            OnHeroController.WithOrig.CanCast += CanCast;
            OnHeroController.BeforeOrig.FixedUpdate += FixedUpdate;
        }

        private void ScaleHeight(Component component, float scale)
        {
            if (component == null) return;
            Vector3 localScale = component.transform.localScale;
            localScale.y *= scale;
            component.transform.localScale = localScale;
        }

        private void ScaleHeight(GameObject go, float scale)
        {
            if (go == null) return;
            Vector3 localScale = go.transform.localScale;
            localScale.y *= scale;
            go.transform.localScale = localScale;
        }

        public void Enter()
        {
            HeroController instance = HeroController.instance;
            if (instance == null) return;

            instance.RUN_SPEED = 12f;
            instance.RUN_SPEED_CH = 12f;
            instance.RUN_SPEED_CH_COMBO = 12f;
            var rb = instance.GetComponent<Rigidbody2D>();
            if (rb != null) rb.gravityScale = 1.5f;

            instance.JUMP_SPEED = 25f;
            var box = instance.GetComponent<BoxCollider2D>();
            if (box != null) box.size = new Vector2(2.5469f, 3.75f);

            GameObject heroBox = instance.gameObject.Find("HeroBox");
            if (heroBox != null)
            {
                var hbCol = heroBox.GetComponent<BoxCollider2D>();
                if (hbCol != null) hbCol.size = new Vector2(2.5469f, 3.75f);
            }

            var sprite = instance.GetComponent<tk2dSprite>();
            if (sprite != null) sprite.color = Vector4.zero;

            ScaleHeight(instance.dashBurst, heightScale);
            ScaleHeight(instance.sharpShadowPrefab, heightScale);
            ScaleHeight(instance.shadowdashDownBurstPrefab, heightScale);
            ScaleHeight(instance.shadowdashBurstPrefab, heightScale);
            ScaleHeight(instance.shadowRechargePrefab, heightScale);
            ScaleHeight(instance.shadowdashParticlesPrefab, heightScale);
            ScaleHeight(instance.shadowRingPrefab, heightScale);

            instance.DASH_SPEED = 35f;
            instance.DASH_SPEED_SHARP = 35f;
            instance.BIG_FALL_TIME = float.PositiveInfinity;
            preivouslyOnGround = instance.cState.onGround;
        }

        public void Exit()
        {
            HeroController instance = HeroController.instance;
            if (instance == null) return;

            instance.RUN_SPEED = 8.3f;
            instance.RUN_SPEED_CH = 10f;
            instance.RUN_SPEED_CH_COMBO = 11.5f;
            var rb = instance.GetComponent<Rigidbody2D>();
            if (rb != null) rb.gravityScale = 0.79f;

            instance.JUMP_SPEED = 16.65f;
            var box = instance.GetComponent<BoxCollider2D>();
            if (box != null) box.size = new Vector2(0.5f, 1.2813f);

            GameObject heroBox = instance.gameObject.Find("HeroBox");
            if (heroBox != null)
            {
                var hbCol = heroBox.GetComponent<BoxCollider2D>();
                if (hbCol != null) hbCol.size = new Vector2(0.4554f, 1.1875f);
            }

            var sprite = instance.GetComponent<tk2dSprite>();
            if (sprite != null) sprite.color = Vector4.one;

            ScaleHeight(instance.dashBurst, 1f / heightScale);
            ScaleHeight(instance.sharpShadowPrefab, 1f / heightScale);
            ScaleHeight(instance.shadowdashDownBurstPrefab, 1f / heightScale);
            ScaleHeight(instance.shadowdashBurstPrefab, 1f / heightScale);
            ScaleHeight(instance.shadowRechargePrefab, 1f / heightScale);
            ScaleHeight(instance.shadowdashParticlesPrefab, 1f / heightScale);
            ScaleHeight(instance.shadowRingPrefab, 1f / heightScale);

            instance.DASH_SPEED = 20f;
            instance.DASH_SPEED_SHARP = 28f;
            instance.BIG_FALL_TIME = 1.1f;
        }

        private void DoAttack(On.HeroController.orig_DoAttack orig, HeroController self)
        {
            GameObject gameObject = HeroController.instance.gameObject;
            Transform transform = gameObject.transform.Find("Grey Prince");
            if (transform == null)
            {
                orig(self);
            }
        }

        private bool CanDoubleJump(On.HeroController.orig_CanDoubleJump orig, HeroController self)
        {
            GameObject gameObject = HeroController.instance.gameObject;
            Transform transform = gameObject.transform.Find("Grey Prince");
            if (transform == null)
            {
                return orig(self);
            }
            return false;
        }

        private bool CanCast(On.HeroController.orig_CanCast orig, HeroController self)
        {
            GameObject gameObject = HeroController.instance.gameObject;
            Transform transform = gameObject.transform.Find("Grey Prince");
            if (transform == null)
            {
                return orig(self);
            }
            return false;
        }

        private void FixedUpdate(OnHeroController.Delegates.Params_FixedUpdate args)
        {
            if (!IZote.instance.zoteRewriter.ready || HeroController.instance == null)
            {
                return;
            }

            HeroController instance = HeroController.instance;
            GameObject gameObject = instance.gameObject;
            Transform transform = gameObject.transform.Find("Grey Prince");
            if (transform == null) return;

            PlayMakerFSM playMakerFSM = FSMUtility.LocateMyFSM(transform.gameObject, "Control");
            if (playMakerFSM == null) return;

            if (playMakerFSM.ActiveStateName == "Land Dir" ||
                playMakerFSM.ActiveStateName == "Slash Waves L" ||
                playMakerFSM.ActiveStateName == "Slash Waves R" ||
                playMakerFSM.ActiveStateName == "Stomp Slash" ||
                playMakerFSM.ActiveStateName == "Slash End" ||
                playMakerFSM.ActiveStateName == "Spit Antic" ||
                playMakerFSM.ActiveStateName == "Spit L" ||
                playMakerFSM.ActiveStateName == "Spit Recover")
            {
                instance.RUN_SPEED = 0f;
                instance.RUN_SPEED_CH = 0f;
                instance.RUN_SPEED_CH_COMBO = 0f;
            }
            else if (IZote.instance.zoteRewriter.slamEffectNew != null &&
                     IZote.instance.zoteRewriter.slamEffectNew.activeSelf)
            {
                instance.RUN_SPEED = 6f;
                instance.RUN_SPEED_CH = 6f;
                instance.RUN_SPEED_CH_COMBO = 6f;
            }
            else
            {
                instance.RUN_SPEED = 12f;
                instance.RUN_SPEED_CH = 12f;
                instance.RUN_SPEED_CH_COMBO = 12f;
            }

            if (!HeroController.instance.cState.onGround)
            {
                instance.RUN_SPEED = 12f;
                instance.RUN_SPEED_CH = 12f;
                instance.RUN_SPEED_CH_COMBO = 12f;
            }
        }

        public void UpdateBefore()
        {
        }

        public string UpdateAfter()
        {
            HeroControllerRR heroControllerRR = HeroController.instance.Reflect();
            heroControllerRR.nailChargeTimer = 0f;
            if (heroControllerRR.runEffect != null)
            {
                heroControllerRR.runEffect.SetActive(false);
            }

            GameObject runEffectsClone = heroControllerRR.gameObject.scene.FindGameObject("Run Effects(Clone)");
            if (runEffectsClone != null)
            {
                UnityEngine.Object.Destroy(runEffectsClone);
            }

            Transform transform = heroControllerRR.transform.Find("Grey Prince");
            GameObject gameObject = transform.gameObject;
            PlayMakerFSM playMakerFSM = FSMUtility.LocateMyFSM(gameObject, "Control");

            if (playMakerFSM.ActiveStateName == "Stomp" ||
                playMakerFSM.ActiveStateName == "Land Dir" ||
                playMakerFSM.ActiveStateName == "Slash Waves L" ||
                playMakerFSM.ActiveStateName == "Slash Waves R" ||
                playMakerFSM.ActiveStateName == "Stomp Slash" ||
                playMakerFSM.ActiveStateName == "Slash End" ||
                playMakerFSM.ActiveStateName == "Spit Antic" ||
                playMakerFSM.ActiveStateName == "Spit L" ||
                playMakerFSM.ActiveStateName == "Spit Recover")
            {
                heroControllerRR.transform.localScale = directionLock;
            }
            else if (heroControllerRR.transform.localScale.x < 0f)
            {
                heroControllerRR.cState.facingRight = true;
            }
            else
            {
                heroControllerRR.cState.facingRight = false;
            }

            if (!preivouslyOnGround && HeroController.instance.cState.onGround)
            {
                preivouslyOnGround = true;
                if (mustStomp)
                {
                    mustStomp = false;
                    heroControllerRR.gameObject.GetComponent<Rigidbody2D>().gravityScale = 1.5f;
                    return "Slash";
                }
                return "Land";
            }

            preivouslyOnGround = HeroController.instance.cState.onGround;

            var inputActions = heroControllerRR.inputHandler?.inputActions;

            if (HeroController.instance.cState.onGround &&
                inputActions != null &&
                inputActions.attack.IsPressed &&
                heroControllerRR.CanAttack())
            {
                GameObject gameObject2 = heroControllerRR.gameObject;
                Rigidbody2D component = gameObject2.GetComponent<Rigidbody2D>();
                Vector2 velocity = component.velocity;
                if (playMakerFSM.ActiveStateName == "Charge Start" && Mathf.Abs(velocity.x) < 1f)
                {
                    int dir = (gameObject2.transform.localScale.x < 0f) ? 1 : (-1);
                    Vector3 localPosition = gameObject2.transform.localPosition;
                    localPosition.x += Time.deltaTime * (float)dir;
                    gameObject2.transform.localPosition = localPosition;
                }
                return "Charge";
            }

            // Support QuickCast, DreamNail, or Up+Cast so mobile touch users can easily spit Zotelings
            bool spitPressed = inputActions != null &&
                ((inputActions.quickCast != null && inputActions.quickCast.IsPressed) ||
                 (inputActions.dreamNail != null && inputActions.dreamNail.IsPressed) ||
                 (inputActions.cast != null && inputActions.cast.IsPressed && inputActions.up != null && inputActions.up.IsPressed));

            if (HeroController.instance.cState.onGround && spitPressed && heroControllerRR.CanAttack())
            {
                directionLock = heroControllerRR.transform.localScale;
                return "Spit";
            }

            if (inputActions != null && inputActions.attack.IsPressed && heroControllerRR.CanAttack())
            {
                mustStomp = true;
                heroControllerRR.gameObject.GetComponent<Rigidbody2D>().gravityScale = 4f;
                directionLock = heroControllerRR.transform.localScale;
                return "Stomp";
            }

            if (mustStomp)
            {
                return "Stomp";
            }

            if (heroControllerRR.cState.dashing)
            {
                return "Dash";
            }

            if ((int)heroControllerRR.hero_state == 2)
            {
                return "Run";
            }

            if (HeroController.instance.cState.onGround)
            {
                return "Stand";
            }

            return "Jump";
        }
    }
}
