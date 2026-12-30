using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HutongGames.PlayMaker;
using UnityEngine;

namespace Vasi
{
    public static class Mirror
    {
        private static readonly ConcurrentDictionary<Type, ConcurrentDictionary<string, FieldInfo>> FieldCache =
            new ConcurrentDictionary<Type, ConcurrentDictionary<string, FieldInfo>>();

        private const BindingFlags AllFlags =
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static FieldInfo ResolveField(Type type, string name)
        {
            if (type == null || string.IsNullOrEmpty(name))
                return null;

            var typeFields = FieldCache.GetOrAdd(type, _ => new ConcurrentDictionary<string, FieldInfo>());
            if (typeFields.TryGetValue(name, out FieldInfo cached))
                return cached;

            Type cur = type;
            while (cur != null && cur != typeof(object))
            {
                FieldInfo fi = cur.GetField(name, AllFlags);
                if (fi != null)
                {
                    typeFields[name] = fi;
                    return fi;
                }
                cur = cur.BaseType;
            }
            return null;
        }

        public static TField GetField<TObject, TField>(TObject obj, string name)
        {
            try
            {
                Type t = obj != null ? obj.GetType() : typeof(TObject);
                FieldInfo fi = ResolveField(t, name) ?? ResolveField(typeof(TObject), name);
                if (fi != null)
                {
                    object val = fi.GetValue(fi.IsStatic ? null : (object)obj);
                    if (val is TField typed)
                        return typed;
                }
            }
            catch (Exception ex)
            {
                Modding.Logger.LogWarn($"[SpeedrunMod:Mirror] GetField<{typeof(TObject).Name}, {typeof(TField).Name}>('{name}') failed: {ex.Message}");
            }
            return default;
        }

        public static void SetField<TObject, TField>(TObject obj, string name, TField value)
        {
            try
            {
                Type t = obj != null ? obj.GetType() : typeof(TObject);
                FieldInfo fi = ResolveField(t, name) ?? ResolveField(typeof(TObject), name);
                if (fi != null)
                {
                    fi.SetValue(fi.IsStatic ? null : (object)obj, value);
                }
            }
            catch (Exception ex)
            {
                Modding.Logger.LogWarn($"[SpeedrunMod:Mirror] SetField<{typeof(TObject).Name}, {typeof(TField).Name}>('{name}') failed: {ex.Message}");
            }
        }
    }

    public class InvokeMethodAction : FsmStateAction
    {
        private readonly Action _action;

        public InvokeMethodAction(Action action)
        {
            _action = action;
        }

        public override void OnEnter()
        {
            try
            {
                _action?.Invoke();
            }
            catch (Exception ex)
            {
                Modding.Logger.LogError($"[SpeedrunMod:InvokeMethod] {ex}");
            }
            Finish();
        }
    }

    public static class FsmUtil
    {
        public static FsmState GetState(PlayMakerFSM fsm, string stateName)
        {
            if (fsm == null || fsm.Fsm == null || string.IsNullOrEmpty(stateName))
                return null;

            FsmState[] states = fsm.Fsm.States;
            if (states == null)
                return null;

            for (int i = 0; i < states.Length; i++)
            {
                if (states[i] != null && states[i].Name == stateName)
                    return states[i];
            }
            return null;
        }

        public static FsmState CreateState(PlayMakerFSM fsm, string stateName)
        {
            if (fsm == null || fsm.Fsm == null)
                return null;

            FsmState existing = GetState(fsm, stateName);
            if (existing != null)
                return existing;

            FsmState state = new FsmState(fsm.Fsm)
            {
                Name = stateName,
                Actions = new FsmStateAction[0],
                Transitions = new FsmTransition[0]
            };

            FsmState[] states = fsm.Fsm.States ?? new FsmState[0];
            FsmState[] next = new FsmState[states.Length + 1];
            Array.Copy(states, next, states.Length);
            next[states.Length] = state;
            fsm.Fsm.States = next;
            return state;
        }

        public static FsmState CopyState(PlayMakerFSM fsm, string fromStateName, string toStateName)
        {
            if (fsm == null || fsm.Fsm == null)
                return null;

            FsmState existing = GetState(fsm, toStateName);
            if (existing != null)
                return existing;

            FsmState src = GetState(fsm, fromStateName);
            if (src == null)
                return CreateState(fsm, toStateName);

            FsmState copy = new FsmState(src)
            {
                Name = toStateName
            };

            if (src.Actions != null)
            {
                FsmStateAction[] acts = new FsmStateAction[src.Actions.Length];
                Array.Copy(src.Actions, acts, src.Actions.Length);
                copy.Actions = acts;
            }

            if (src.Transitions != null)
            {
                FsmTransition[] trans = new FsmTransition[src.Transitions.Length];
                for (int i = 0; i < src.Transitions.Length; i++)
                {
                    FsmTransition t = src.Transitions[i];
                    trans[i] = t != null
                        ? new FsmTransition
                        {
                            FsmEvent = t.FsmEvent,
                            ToState = t.ToState,
                            ToFsmState = t.ToFsmState
                        }
                        : new FsmTransition();
                }
                copy.Transitions = trans;
            }

            FsmState[] states = fsm.Fsm.States ?? new FsmState[0];
            FsmState[] next = new FsmState[states.Length + 1];
            Array.Copy(states, next, states.Length);
            next[states.Length] = copy;
            fsm.Fsm.States = next;
            return copy;
        }

        public static void ChangeTransition(PlayMakerFSM fsm, string stateName, string eventName, string toState)
        {
            ChangeTransition(GetState(fsm, stateName), eventName, toState);
        }

        public static void ChangeTransition(FsmState state, string eventName, string toState)
        {
            if (state == null || state.Transitions == null || string.IsNullOrEmpty(eventName))
                return;

            Fsm targetFsm = state.Fsm;
            FsmState destState = null;
            if (targetFsm != null && targetFsm.States != null)
            {
                for (int i = 0; i < targetFsm.States.Length; i++)
                {
                    if (targetFsm.States[i] != null && targetFsm.States[i].Name == toState)
                    {
                        destState = targetFsm.States[i];
                        break;
                    }
                }
            }

            for (int i = 0; i < state.Transitions.Length; i++)
            {
                FsmTransition t = state.Transitions[i];
                if (t != null && (t.EventName == eventName || (t.FsmEvent != null && t.FsmEvent.Name == eventName)))
                {
                    t.ToState = toState;
                    if (destState != null)
                        t.ToFsmState = destState;
                    return;
                }
            }

            AddTransition(state, eventName, toState);
        }

        public static void AddTransition(FsmState state, string eventName, string toState)
        {
            if (state == null || string.IsNullOrEmpty(eventName))
                return;

            FsmEvent ev = FsmEvent.GetFsmEvent(eventName) ?? new FsmEvent(eventName);
            AddTransition(state, ev, toState);
        }

        public static void AddTransition(FsmState state, FsmEvent fsmEvent, string toState)
        {
            if (state == null || fsmEvent == null)
                return;

            Fsm targetFsm = state.Fsm;
            if (targetFsm != null)
            {
                FsmEvent[] evs = targetFsm.Events ?? new FsmEvent[0];
                bool hasEv = false;
                for (int i = 0; i < evs.Length; i++)
                {
                    if (evs[i] != null && evs[i].Name == fsmEvent.Name)
                    {
                        hasEv = true;
                        break;
                    }
                }
                if (!hasEv)
                {
                    FsmEvent[] nextEvs = new FsmEvent[evs.Length + 1];
                    Array.Copy(evs, nextEvs, evs.Length);
                    nextEvs[evs.Length] = fsmEvent;
                    targetFsm.Events = nextEvs;
                }
            }
            FsmState destState = null;
            if (targetFsm != null && targetFsm.States != null)
            {
                for (int i = 0; i < targetFsm.States.Length; i++)
                {
                    if (targetFsm.States[i] != null && targetFsm.States[i].Name == toState)
                    {
                        destState = targetFsm.States[i];
                        break;
                    }
                }
            }

            FsmTransition[] trans = state.Transitions ?? new FsmTransition[0];
            for (int i = 0; i < trans.Length; i++)
            {
                if (trans[i] != null && trans[i].FsmEvent != null && trans[i].FsmEvent.Name == fsmEvent.Name)
                {
                    trans[i].ToState = toState;
                    if (destState != null)
                        trans[i].ToFsmState = destState;
                    return;
                }
            }

            FsmTransition newTrans = new FsmTransition
            {
                FsmEvent = fsmEvent,
                ToState = toState,
                ToFsmState = destState
            };

            FsmTransition[] next = new FsmTransition[trans.Length + 1];
            Array.Copy(trans, next, trans.Length);
            next[trans.Length] = newTrans;
            state.Transitions = next;
        }

        public static T GetAction<T>(PlayMakerFSM fsm, string stateName, int index) where T : FsmStateAction
        {
            return GetAction<T>(GetState(fsm, stateName), index);
        }

        public static T GetAction<T>(FsmState state, int index) where T : FsmStateAction
        {
            if (state == null || state.Actions == null)
                return null;

            if (index >= 0 && index < state.Actions.Length && state.Actions[index] is T direct)
                return direct;

            return GetAction<T>(state);
        }

        public static T GetAction<T>(PlayMakerFSM fsm, string stateName) where T : FsmStateAction
        {
            return GetAction<T>(GetState(fsm, stateName));
        }

        public static T GetAction<T>(FsmState state) where T : FsmStateAction
        {
            if (state == null || state.Actions == null)
                return null;

            for (int i = 0; i < state.Actions.Length; i++)
            {
                if (state.Actions[i] is T match)
                    return match;
            }
            return null;
        }

        public static void AddAction(FsmState state, FsmStateAction action)
        {
            if (state == null || action == null)
                return;

            FsmStateAction[] acts = state.Actions ?? new FsmStateAction[0];
            FsmStateAction[] next = new FsmStateAction[acts.Length + 1];
            Array.Copy(acts, next, acts.Length);
            next[acts.Length] = action;
            action.Init(state);
            state.Actions = next;
        }

        public static void InsertAction(FsmState state, int index, FsmStateAction action)
        {
            if (state == null || action == null)
                return;

            List<FsmStateAction> list = (state.Actions ?? new FsmStateAction[0]).ToList();
            int clamped = Mathf.Clamp(index, 0, list.Count);
            list.Insert(clamped, action);
            action.Init(state);
            state.Actions = list.ToArray();
        }

        public static void RemoveAction(FsmState state, int index)
        {
            if (state == null || state.Actions == null || index < 0 || index >= state.Actions.Length)
                return;

            List<FsmStateAction> list = state.Actions.ToList();
            list.RemoveAt(index);
            state.Actions = list.ToArray();
        }

        public static void RemoveAction<T>(FsmState state) where T : FsmStateAction
        {
            if (state == null || state.Actions == null)
                return;

            List<FsmStateAction> list = state.Actions.ToList();
            int idx = list.FindIndex(a => a is T);
            if (idx >= 0)
            {
                list.RemoveAt(idx);
                state.Actions = list.ToArray();
            }
        }

        public static void RemoveAllOfType<T>(FsmState state) where T : FsmStateAction
        {
            if (state == null || state.Actions == null)
                return;

            state.Actions = state.Actions.Where(a => !(a is T)).ToArray();
        }

        public static void AddMethod(FsmState state, Action method)
        {
            if (state == null || method == null)
                return;

            AddAction(state, new InvokeMethodAction(method));
        }

        public static FsmInt GetOrCreateInt(PlayMakerFSM fsm, string name)
        {
            if (fsm == null || fsm.FsmVariables == null || string.IsNullOrEmpty(name))
                return new FsmInt();

            FsmInt existing = fsm.FsmVariables.FindFsmInt(name);
            if (existing != null)
                return existing;

            FsmInt created = new FsmInt(name) { Value = 0 };
            FsmInt[] vars = fsm.FsmVariables.IntVariables ?? new FsmInt[0];
            FsmInt[] next = new FsmInt[vars.Length + 1];
            Array.Copy(vars, next, vars.Length);
            next[vars.Length] = created;
            fsm.FsmVariables.IntVariables = next;
            return created;
        }

        private static void Init(this FsmStateAction action, FsmState state)
        {
            if (action == null || state == null)
                return;

            action.State = state;
            action.Fsm = state.Fsm;
        }
    }
}
