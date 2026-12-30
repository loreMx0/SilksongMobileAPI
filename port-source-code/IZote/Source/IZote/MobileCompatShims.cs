using System;
using System.Collections.Generic;
using System.Reflection;
using HutongGames.PlayMaker;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HKMirror.Reflection.InstanceClasses
{
    /// <summary>
    /// Mobile-safe replacement for HKMirror's HeroControllerRR reflection wrapper.
    /// Caches FieldInfo and MethodInfo lookups so UpdateAfter runs with zero overhead.
    /// </summary>
    public sealed class HeroControllerRR
    {
        private const BindingFlags PrivateFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly FieldInfo _nailChargeTimerField =
            typeof(HeroController).GetField("nailChargeTimer", PrivateFlags);
        private static readonly FieldInfo _runEffectField =
            typeof(HeroController).GetField("runEffect", PrivateFlags);
        private static readonly FieldInfo _inputHandlerField =
            typeof(HeroController).GetField("inputHandler", PrivateFlags);
        private static readonly MethodInfo _canAttackMethod =
            typeof(HeroController).GetMethod("CanAttack", PrivateFlags, null, Type.EmptyTypes, null);

        public readonly HeroController orig;

        public HeroControllerRR(HeroController orig)
        {
            this.orig = orig;
        }

        public float nailChargeTimer
        {
            get
            {
                if (orig != null && _nailChargeTimerField != null)
                {
                    try { return (float)_nailChargeTimerField.GetValue(orig); } catch { }
                }
                return 0f;
            }
            set
            {
                if (orig != null && _nailChargeTimerField != null)
                {
                    try { _nailChargeTimerField.SetValue(orig, value); } catch { }
                }
            }
        }

        public GameObject runEffect
        {
            get
            {
                if (orig != null && _runEffectField != null)
                {
                    try { return _runEffectField.GetValue(orig) as GameObject; } catch { }
                }
                return null;
            }
        }

        public GameObject gameObject => orig != null ? orig.gameObject : null;
        public Transform transform => orig != null ? orig.transform : null;
        public HeroControllerStates cState => orig != null ? orig.cState : null;
        public GlobalEnums.ActorStates hero_state => orig != null ? orig.hero_state : GlobalEnums.ActorStates.idle;

        public InputHandler inputHandler
        {
            get
            {
                if (orig != null && _inputHandlerField != null)
                {
                    try
                    {
                        var ih = _inputHandlerField.GetValue(orig) as InputHandler;
                        if (ih != null) return ih;
                    }
                    catch { }
                }
                if (GameManager.instance != null && GameManager.instance.inputHandler != null)
                    return GameManager.instance.inputHandler;
                return InputHandler.Instance;
            }
        }

        public bool CanAttack()
        {
            if (orig != null && _canAttackMethod != null)
            {
                try { return (bool)_canAttackMethod.Invoke(orig, null); } catch { }
            }
            return true;
        }
    }
}

namespace HKMirror.Reflection
{
    using HKMirror.Reflection.InstanceClasses;

    public static class Extensions
    {
        public static HeroControllerRR Reflect(this HeroController self) => new HeroControllerRR(self);
    }
}

namespace HKMirror.Hooks.OnHooks
{
    /// <summary>
    /// Mobile-safe replacement for HKMirror's OnHeroController hook wrappers using
    /// standard MMHOOK_Assembly-CSharp On.HeroController events.
    /// </summary>
    public static class OnHeroController
    {
        public static class Delegates
        {
            public struct Params_Update
            {
                public HeroController self;
            }
            public delegate void Update_BeforeArgs(Params_Update args);
            public delegate void Update_AfterArgs(Params_Update args);

            public struct Params_FixedUpdate
            {
                public HeroController self;
            }
            public delegate void FixedUpdate_BeforeArgs(Params_FixedUpdate args);
        }

        public static class BeforeOrig
        {
            private static bool _updateHooked;
            private static event Delegates.Update_BeforeArgs _updateBefore;

            public static event Delegates.Update_BeforeArgs Update
            {
                add
                {
                    _updateBefore += value;
                    if (!_updateHooked)
                    {
                        _updateHooked = true;
                        On.HeroController.Update += HookUpdate;
                    }
                }
                remove => _updateBefore -= value;
            }

            private static void HookUpdate(On.HeroController.orig_Update orig, HeroController self)
            {
                try
                {
                    _updateBefore?.Invoke(new Delegates.Params_Update { self = self });
                }
                catch (Exception ex)
                {
                    Modding.Logger.LogError($"[IZote] UpdateBefore error: {ex}");
                }
                orig(self);
                try
                {
                    AfterOrig.InvokeUpdateAfter(new Delegates.Params_Update { self = self });
                }
                catch (Exception ex)
                {
                    Modding.Logger.LogError($"[IZote] UpdateAfter error: {ex}");
                }
            }

            private static bool _fixedUpdateHooked;
            private static event Delegates.FixedUpdate_BeforeArgs _fixedUpdateBefore;

            public static event Delegates.FixedUpdate_BeforeArgs FixedUpdate
            {
                add
                {
                    _fixedUpdateBefore += value;
                    if (!_fixedUpdateHooked)
                    {
                        _fixedUpdateHooked = true;
                        On.HeroController.FixedUpdate += HookFixedUpdate;
                    }
                }
                remove => _fixedUpdateBefore -= value;
            }

            private static void HookFixedUpdate(On.HeroController.orig_FixedUpdate orig, HeroController self)
            {
                try
                {
                    _fixedUpdateBefore?.Invoke(new Delegates.Params_FixedUpdate { self = self });
                }
                catch (Exception ex)
                {
                    Modding.Logger.LogError($"[IZote] FixedUpdate error: {ex}");
                }
                orig(self);
            }
        }

        public static class AfterOrig
        {
            private static event Delegates.Update_AfterArgs _updateAfter;

            public static event Delegates.Update_AfterArgs Update
            {
                add => _updateAfter += value;
                remove => _updateAfter -= value;
            }

            internal static void InvokeUpdateAfter(Delegates.Params_Update args)
            {
                _updateAfter?.Invoke(args);
            }
        }

        public static class WithOrig
        {
            public static event On.HeroController.hook_DoAttack DoAttack
            {
                add => On.HeroController.DoAttack += value;
                remove => On.HeroController.DoAttack -= value;
            }

            public static event On.HeroController.hook_CanDoubleJump CanDoubleJump
            {
                add => On.HeroController.CanDoubleJump += value;
                remove => On.HeroController.CanDoubleJump -= value;
            }

            public static event On.HeroController.hook_CanCast CanCast
            {
                add => On.HeroController.CanCast += value;
                remove => On.HeroController.CanCast -= value;
            }
        }
    }
}

namespace Satchel
{
    public sealed class CustomFsmAction : FsmStateAction
    {
        public Action method;

        public CustomFsmAction(Action method)
        {
            this.method = method;
        }

        public override void Reset()
        {
            base.Reset();
        }

        public override void OnEnter()
        {
            try
            {
                method?.Invoke();
            }
            catch (Exception ex)
            {
                Modding.Logger.LogError($"[IZote:CustomFsmAction] {ex}");
            }
            Finish();
        }
    }

    public static class GameObjectUtils
    {
        public static GameObject Find(this GameObject go, string name)
        {
            if (go == null || string.IsNullOrEmpty(name)) return null;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform child = t.GetChild(i);
                if (child != null && child.gameObject.name == name)
                    return child.gameObject;
            }
            for (int i = 0; i < t.childCount; i++)
            {
                Transform child = t.GetChild(i);
                if (child != null)
                {
                    GameObject found = Find(child.gameObject, name);
                    if (found != null) return found;
                }
            }
            return null;
        }

        public static bool RemoveComponent<T>(this GameObject go) where T : Component
        {
            if (go == null) return false;
            T comp = go.GetComponent<T>();
            if (comp != null)
            {
                UnityEngine.Object.DestroyImmediate(comp);
                return true;
            }
            return false;
        }

        public static List<GameObject> GetAllGameObjects(this Scene scene)
        {
            List<GameObject> list = new List<GameObject>();
            if (!scene.IsValid() || !scene.isLoaded) return list;
            GameObject[] roots = scene.GetRootGameObjects();
            if (roots != null)
            {
                for (int i = 0; i < roots.Length; i++)
                {
                    if (roots[i] != null)
                        list.Add(roots[i]);
                }
            }
            return list;
        }
    }

    public static class FsmUtil
    {
        public static void EnsureLoaded(PlayMakerFSM fsm, FsmState state = null)
        {
            if (fsm != null)
            {
                try
                {
                    if (fsm.Fsm == null || fsm.Fsm.States == null || fsm.Fsm.States.Length == 0)
                    {
                        fsm.Preprocess();
                    }
                }
                catch { }
            }
            if (state != null)
            {
                try
                {
                    if (state.Actions == null || state.Actions.Length == 0)
                    {
                        state.LoadActions();
                    }
                }
                catch { }
            }
        }

        public static FsmState GetState(this PlayMakerFSM fsm, string stateName)
        {
            if (fsm == null || string.IsNullOrEmpty(stateName)) return null;
            EnsureLoaded(fsm);
            FsmState[] states = fsm.FsmStates;
            if (states == null && fsm.Fsm != null) states = fsm.Fsm.States;
            if (states == null) return null;
            for (int i = 0; i < states.Length; i++)
            {
                if (states[i] != null && states[i].Name == stateName)
                {
                    EnsureLoaded(fsm, states[i]);
                    return states[i];
                }
            }
            return null;
        }

        public static FsmStateAction GetAction(this PlayMakerFSM fsm, string stateName, int index)
        {
            FsmState state = fsm.GetState(stateName);
            if (state == null || state.Actions == null || index < 0 || index >= state.Actions.Length)
                return null;
            return state.Actions[index];
        }

        public static T GetAction<T>(this PlayMakerFSM fsm, string stateName, int index) where T : FsmStateAction
        {
            return fsm.GetAction(stateName, index) as T;
        }

        public static void AddAction(this PlayMakerFSM fsm, string stateName, FsmStateAction action)
        {
            FsmState state = fsm.GetState(stateName);
            state.AddAction(action);
        }

        public static void AddAction(this FsmState state, FsmStateAction action)
        {
            if (state == null || action == null) return;
            EnsureLoaded(null, state);
            FsmStateAction[] orig = state.Actions ?? new FsmStateAction[0];
            FsmStateAction[] next = new FsmStateAction[orig.Length + 1];
            Array.Copy(orig, next, orig.Length);
            next[orig.Length] = action;
            try { action.Init(state); } catch { }
            state.Actions = next;
        }

        public static void InsertAction(this PlayMakerFSM fsm, string stateName, FsmStateAction action, int index)
        {
            FsmState state = fsm.GetState(stateName);
            if (state == null || action == null) return;
            EnsureLoaded(fsm, state);
            List<FsmStateAction> list = new List<FsmStateAction>(state.Actions ?? new FsmStateAction[0]);
            int clamped = Mathf.Clamp(index, 0, list.Count);
            list.Insert(clamped, action);
            try { action.Init(state); } catch { }
            state.Actions = list.ToArray();
        }

        public static void RemoveAction(this PlayMakerFSM fsm, string stateName, int index)
        {
            FsmState state = fsm.GetState(stateName);
            if (state == null || state.Actions == null || index < 0 || index >= state.Actions.Length)
                return;
            List<FsmStateAction> list = new List<FsmStateAction>(state.Actions);
            list.RemoveAt(index);
            state.Actions = list.ToArray();
        }

        public static void AddCustomAction(this PlayMakerFSM fsm, string stateName, Action method)
        {
            fsm.AddAction(stateName, new CustomFsmAction(method));
        }

        public static void AddCustomAction(this FsmState state, Action method)
        {
            state.AddAction(new CustomFsmAction(method));
        }

        public static void InsertCustomAction(this PlayMakerFSM fsm, string stateName, Action method, int index)
        {
            fsm.InsertAction(stateName, new CustomFsmAction(method), index);
        }

        public static void AddTransition(this PlayMakerFSM fsm, string stateName, string @event, string toState)
        {
            FsmState state = fsm.GetState(stateName);
            if (state == null || string.IsNullOrEmpty(@event)) return;

            FsmEvent fsmEv = FsmEvent.GetFsmEvent(@event) ?? new FsmEvent(@event);
            FsmState destState = fsm.GetState(toState);

            FsmTransition[] orig = state.Transitions ?? new FsmTransition[0];
            for (int i = 0; i < orig.Length; i++)
            {
                if (orig[i] != null && (orig[i].EventName == @event || (orig[i].FsmEvent != null && orig[i].FsmEvent.Name == @event)))
                {
                    orig[i].ToState = toState;
                    orig[i].ToFsmState = destState;
                    return;
                }
            }

            FsmTransition[] next = new FsmTransition[orig.Length + 1];
            Array.Copy(orig, next, orig.Length);
            next[orig.Length] = new FsmTransition
            {
                FsmEvent = fsmEv,
                ToState = toState,
                ToFsmState = destState
            };
            state.Transitions = next;
        }

        public static void RemoveTransition(this PlayMakerFSM fsm, string stateName, string @event)
        {
            FsmState state = fsm.GetState(stateName);
            if (state == null || state.Transitions == null) return;
            List<FsmTransition> list = new List<FsmTransition>();
            for (int i = 0; i < state.Transitions.Length; i++)
            {
                FsmTransition tr = state.Transitions[i];
                if (tr == null) continue;
                string evName = tr.EventName ?? (tr.FsmEvent != null ? tr.FsmEvent.Name : "");
                if (evName != @event)
                {
                    list.Add(tr);
                }
            }
            state.Transitions = list.ToArray();
        }
    }
}
