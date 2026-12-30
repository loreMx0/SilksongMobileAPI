using System;
using System.Collections.Generic;
using HKMirror.Hooks.OnHooks;
using HutongGames.PlayMaker;
using Modding;
using Satchel;
using UnityEngine;

namespace IZote
{
    public class IZote : Mod, IMenuMod
    {
        public static IZote instance;

        internal KnightRewriter knightRewriter = new KnightRewriter();
        internal ZoteRewriter zoteRewriter = new ZoteRewriter();

        // Mobile usability: Auto-transform into Grey Prince Zote on gameplay entry by default
        // (can also be toggled anytime in Pause Menu -> Options -> Mods -> IZote or via F2 key)
        public bool AutoTransformEnabled = true;
        private bool _manuallyExitedSession;
        private float _roarStartWatchdogTime = -1f;

        public bool ToggleButtonInsideMenu => false;

        public IZote() : base("IZote")
        {
            instance = this;
        }

        public override string GetVersion() => "1.0.0.0";

        public override List<(string, string)> GetPreloadNames()
        {
            return new List<(string, string)>
            {
                ("GG_Grey_Prince_Zote", "Grey Prince"),
                ("GG_Mighty_Zote", "Battle Control")
            };
        }

        public List<IMenuMod.MenuEntry> GetMenuData(IMenuMod.MenuEntry? toggleButtonEntry)
        {
            return new List<IMenuMod.MenuEntry>
            {
                new IMenuMod.MenuEntry(
                    "Play as Grey Prince Zote",
                    new[] { "ON (Auto)", "OFF (Manual / F2)" },
                    "Automatically transform the Knight into Grey Prince Zote in gameplay.",
                    idx =>
                    {
                        bool enable = (idx == 0);
                        AutoTransformEnabled = enable;
                        _manuallyExitedSession = !enable;
                        if (HeroController.instance != null && HeroController.instance.gameObject != null)
                        {
                            Transform gp = HeroController.instance.gameObject.transform.Find("Grey Prince");
                            if (enable && gp == null)
                            {
                                knightRewriter.Enter();
                                zoteRewriter.Enter();
                                _roarStartWatchdogTime = Time.unscaledTime;
                            }
                            else if (!enable && gp != null)
                            {
                                zoteRewriter.Exit();
                                knightRewriter.Exit();
                            }
                        }
                    },
                    () => AutoTransformEnabled ? 0 : 1
                ),
                new IMenuMod.MenuEntry(
                    "Transform / Revert Now",
                    new[] { "Ready", "Trigger Now" },
                    "Immediately toggle transforming into or out of Grey Prince Zote.",
                    idx =>
                    {
                        if (idx == 1)
                        {
                            ToggleZoteTransformation();
                        }
                    },
                    () => 0
                )
            };
        }

        public override void Initialize(Dictionary<string, Dictionary<string, GameObject>> preloadedObjects)
        {
            knightRewriter.Initialize(preloadedObjects);
            zoteRewriter.Initialize(preloadedObjects);
            OnHeroController.BeforeOrig.Update += UpdateBefore;
            OnHeroController.AfterOrig.Update += UpdateAfter;
            Log("IZote (Mobile Port v1.0.0.0) initialized!");
        }

        public void ToggleZoteTransformation()
        {
            if (HeroController.instance == null || HeroController.instance.gameObject == null) return;
            GameObject hero = HeroController.instance.gameObject;
            Transform gp = hero.transform.Find("Grey Prince");
            if (gp != null)
            {
                _manuallyExitedSession = true;
                zoteRewriter.Exit();
                knightRewriter.Exit();
            }
            else
            {
                _manuallyExitedSession = false;
                knightRewriter.Enter();
                zoteRewriter.Enter();
                _roarStartWatchdogTime = Time.unscaledTime;
            }
        }

        private void UpdateBefore(OnHeroController.Delegates.Params_Update args)
        {
            if (HeroController.instance == null || HeroController.instance.gameObject == null)
                return;

            GameObject hero = HeroController.instance.gameObject;
            Transform gp = hero.transform.Find("Grey Prince");

            if (Input.GetKeyDown(KeyCode.F2))
            {
                ToggleZoteTransformation();
                gp = hero.transform.Find("Grey Prince");
            }
            else if (AutoTransformEnabled && !_manuallyExitedSession && gp == null)
            {
                // Auto-transform on mobile once the Knight is active in a gameplay scene and not transitioning
                if (HeroController.instance.cState != null &&
                    !HeroController.instance.cState.transitioning &&
                    HeroController.instance.acceptingInput &&
                    (GameManager.instance == null || GameManager.instance.IsGameplayScene()))
                {
                    knightRewriter.Enter();
                    zoteRewriter.Enter();
                    _roarStartWatchdogTime = Time.unscaledTime;
                    gp = hero.transform.Find("Grey Prince");
                }
            }

            if (gp == null)
            {
                zoteRewriter.ready = false;
                return;
            }

            if (!gp.gameObject.activeSelf)
            {
                gp.gameObject.SetActive(true);
            }

            // Watchdog: if Grey Prince's 3-second intro Roar was interrupted by a scene transition,
            // ensure zoteRewriter.ready becomes true after 3.5s so the player is never stuck unready
            if (!zoteRewriter.ready && _roarStartWatchdogTime > 0f && Time.unscaledTime - _roarStartWatchdogTime > 3.5f)
            {
                PlayMakerFSM ctrl = FSMUtility.LocateMyFSM(gp.gameObject, "Control");
                if (ctrl != null)
                {
                    ctrl.GetAction("Roar End", 0)?.OnEnter();
                    ctrl.GetAction("Roar End", 2)?.OnEnter();
                }
                zoteRewriter.ready = true;
            }

            if (zoteRewriter.ready)
            {
                gp.localPosition = new Vector3(0.1f, 1.1f, 0.001f);
                tk2dSprite sprite = hero.GetComponent<tk2dSprite>();
                if (sprite != null)
                {
                    sprite.color = Vector4.zero;
                }
                knightRewriter.UpdateBefore();
            }
        }

        private void SetStateSafe(PlayMakerFSM control, string stateName)
        {
            if (control == null || control.ActiveStateName == stateName)
            {
                return;
            }

            if (control.ActiveStateName == "Land Waves" || control.ActiveStateName == "Land Normal")
            {
                return;
            }

            if (control.ActiveStateName == "Land Dir" ||
                control.ActiveStateName == "Slash Waves L" ||
                control.ActiveStateName == "Slash Waves R" ||
                control.ActiveStateName == "Stomp Slash" ||
                control.ActiveStateName == "Slash End")
            {
                if (stateName != "Stomp Shift L" && stateName != "Jump")
                {
                    return;
                }
                GameObject stompHit = control.gameObject.Find("Stomp Hit");
                if (stompHit != null)
                {
                    stompHit.SetActive(false);
                }
            }

            if (control.ActiveStateName == "Spit Antic" ||
                control.ActiveStateName == "Spit L" ||
                control.ActiveStateName == "Spit Recover")
            {
                if (stateName != "Stomp Shift L" && stateName != "Jump")
                {
                    return;
                }
            }

            if (control.ActiveStateName == "Run")
            {
                FsmStateAction action = control.GetAction("Run End", 1);
                action?.OnEnter();
            }
            else if ((control.ActiveStateName == "Charge Antic" && stateName != "Charge Start") ||
                     control.ActiveStateName == "Charge Start")
            {
                foreach (int idx in new List<int> { 4, 5, 6, 7, 9 })
                {
                    FsmStateAction action2 = control.GetAction("Charge Fall", idx);
                    action2?.OnEnter();
                }
            }

            control.SetState(stateName);
        }

        private void UpdateAfter(OnHeroController.Delegates.Params_Update args)
        {
            if (!zoteRewriter.ready || HeroController.instance == null || HeroController.instance.gameObject == null)
            {
                return;
            }

            GameObject hero = HeroController.instance.gameObject;
            Transform gpTr = hero.transform.Find("Grey Prince");
            if (gpTr == null)
            {
                zoteRewriter.ready = false;
                return;
            }

            GameObject gpGo = gpTr.gameObject;
            PlayMakerFSM control = FSMUtility.LocateMyFSM(gpGo, "Control");
            if (control == null) return;

            string nextState = knightRewriter.UpdateAfter();
            if (nextState == "Stand")
            {
                SetStateSafe(control, "Stand");
            }
            else if (nextState == "Run")
            {
                if (control.ActiveStateName != "Run")
                {
                    SetStateSafe(control, "Run Antic");
                }
            }
            else if (nextState == "Dash")
            {
                SetStateSafe(control, "Stomp Shift L");
            }
            else if (nextState == "Jump")
            {
                SetStateSafe(control, "Jump");
            }
            else if (nextState == "Land")
            {
                SetStateSafe(control, "Land Waves");
            }
            else if (nextState == "Stomp")
            {
                SetStateSafe(control, "Stomp");
            }
            else if (nextState == "Slash")
            {
                SetStateSafe(control, "Land Dir");
            }
            else if (nextState == "Charge")
            {
                if (control.ActiveStateName != "Charge Start")
                {
                    SetStateSafe(control, "Charge Antic");
                }
            }
            else if (nextState == "Spit")
            {
                SetStateSafe(control, "Spit Antic");
            }
        }
    }
}
