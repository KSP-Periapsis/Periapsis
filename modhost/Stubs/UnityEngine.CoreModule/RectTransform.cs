// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Reflection;

// Plan 1621 (ADR-020): the canvas UI's transform and event types, which live in the core module (modsigs: RectTransform in 7 corpus DLLs, members below;
// UnityEvent and UnityAction are what the UI controls' events derive from), and Object.Instantiate (7 DLLs). Behaviour from the engine vendor's public
// script reference. Layout is kept as numbers only: rect = sizeDelta (anchors not stretched by a parent) [H].
namespace UnityEngine
{
    /// <summary>Plan 1627 (SCANsat.Unity): which of a rect transform's values a layout component drives (editor bookkeeping; flags from the script reference).</summary>
    [Flags]
    public enum DrivenTransformProperties
    {
        None = 0,
        All = -1,
        AnchoredPositionX = 2,
        AnchoredPositionY = 4,
        AnchoredPosition = 6,
        AnchoredPositionZ = 8,
        AnchoredPosition3D = 14,
        Rotation = 16,
        ScaleX = 32,
        ScaleY = 64,
        ScaleZ = 128,
        Scale = 224,
        AnchorMinX = 256,
        AnchorMinY = 512,
        AnchorMin = 768,
        AnchorMaxX = 1024,
        AnchorMaxY = 2048,
        AnchorMax = 3072,
        Anchors = 3840,
        SizeDeltaX = 4096,
        SizeDeltaY = 8192,
        SizeDelta = 12288,
        PivotX = 16384,
        PivotY = 32768,
        Pivot = 49152,
    }

    /// <summary>Plan 1627: records driven rect transforms (it only marks values read-only in the engine's editor; nothing here).</summary>
    public struct DrivenRectTransformTracker
    {
        public void Add(Object driver, RectTransform rectTransform, DrivenTransformProperties drivenProperties)
        {
        }

        public void Clear()
        {
        }
    }

    /// <summary>Plan 1621: components a component needs on its object; AddComponent adds them first (script reference: RequireComponent).</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = true)]
    public sealed class RequireComponent : Attribute
    {
        public RequireComponent(Type requiredComponent) => m_Type0 = requiredComponent;

        public RequireComponent(Type requiredComponent, Type requiredComponent2)
        {
            m_Type0 = requiredComponent;
            m_Type1 = requiredComponent2;
        }

        public Type m_Type0;
        public Type m_Type1;
    }

    /// <summary>A UI object's transform: anchors, pivot, size.</summary>
    public class RectTransform : Transform
    {
        /// <summary>An axis of <see cref="SetSizeWithCurrentAnchors"/>. Values <c>[P]</c>.</summary>
        public enum Axis
        {
            Horizontal = 0,
            Vertical = 1,
        }

        public Vector2 anchorMin { get; set; } = new Vector2(0.5f, 0.5f);

        public Vector2 anchorMax { get; set; } = new Vector2(0.5f, 0.5f);

        public Vector2 pivot { get; set; } = new Vector2(0.5f, 0.5f);

        public Vector2 sizeDelta { get; set; } = new Vector2(100f, 100f);

        public Vector2 anchoredPosition
        {
            get => new Vector2(localPosition.x, localPosition.y);
            set => localPosition = new Vector3(value.x, value.y, localPosition.z);
        }

        public Vector3 anchoredPosition3D
        {
            get => localPosition;
            set => localPosition = value;
        }

        public Vector2 offsetMin
        {
            get => anchoredPosition - Mul(sizeDelta, pivot);
            set
            {
                var max = offsetMax;
                sizeDelta = max - value;
                anchoredPosition = value + Mul(sizeDelta, pivot);
            }
        }

        public Vector2 offsetMax
        {
            get => anchoredPosition + Mul(sizeDelta, new Vector2(1f - pivot.x, 1f - pivot.y));
            set
            {
                var min = offsetMin;
                sizeDelta = value - min;
                anchoredPosition = min + Mul(sizeDelta, pivot);
            }
        }

        private static Vector2 Mul(Vector2 a, Vector2 b) => new Vector2(a.x * b.x, a.y * b.y);

        public Rect rect => new Rect(-pivot.x * sizeDelta.x, -pivot.y * sizeDelta.y, sizeDelta.x, sizeDelta.y);

        public void SetSizeWithCurrentAnchors(Axis axis, float size) =>
            sizeDelta = axis == Axis.Horizontal ? new Vector2(size, sizeDelta.y) : new Vector2(sizeDelta.x, size);

        /// <summary>The four corners in world space, bottom left first, clockwise.</summary>
        public void GetWorldCorners(Vector3[] fourCornersArray)
        {
            if (fourCornersArray == null || fourCornersArray.Length < 4)
                return;
            var r = rect;
            fourCornersArray[0] = TransformPoint(new Vector3(r.xMin, r.yMin, 0f));
            fourCornersArray[1] = TransformPoint(new Vector3(r.xMin, r.yMax, 0f));
            fourCornersArray[2] = TransformPoint(new Vector3(r.xMax, r.yMax, 0f));
            fourCornersArray[3] = TransformPoint(new Vector3(r.xMax, r.yMin, 0f));
        }
    }

    public partial class Object
    {
        /// <summary>
        /// Plan 1621: a copy of an object. A game object is copied with its children and components (each component's fields copied as they are; a
        /// reference to another component of the copied tree is pointed at that component's copy) [P: the script reference's Instantiate].
        /// </summary>
        public static T Instantiate<T>(T original) where T : Object => (T)Clone(original, null);

        /// <summary>Plan 1622: the copy is put under <paramref name="parent"/> before its behaviours wake (so an Awake that reads its parent finds it).</summary>
        public static T Instantiate<T>(T original, Transform parent) where T : Object => (T)Clone(original, parent);

        public static T Instantiate<T>(T original, Transform parent, bool instantiateInWorldSpace) where T : Object => (T)Clone(original, parent);

        /// <summary>Plan 1622 (Dynamic Battery Storage): a copy placed at a position and rotation.</summary>
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation) where T : Object
        {
            var copy = (T)Clone(original, null, (position, rotation));
            return copy;
        }

        public static Object Instantiate(Object original) => Clone(original, null);

        /// <summary>
        /// Plan 1622: the whole tree is copied and its references re-pointed first; then every copied behaviour wakes (Awake, OnEnable) in tree order, so an
        /// Awake that looks up a child or a serialized reference finds the copy (script reference: Instantiate wakes the clone after it is complete).
        /// </summary>
        private static Object Clone(Object original, Transform parent, (Vector3 Position, Quaternion Rotation)? pose = null)
        {
            if (original == null)
                return null;
            if (original is GameObject go)
            {
                var map = new Dictionary<Object, Object>();
                var copy = CopyTree(go, null, map);
                foreach (var pair in map)
                    if (pair.Value is Component c && !(c is Transform))
                        Remap(c, map);
                if (parent != null)
                    copy.transform.SetParent(parent);
                if (pose is { } p)
                {
                    copy.transform.position = p.Position;
                    copy.transform.rotation = p.Rotation;
                }
                WakeTree(copy.transform);
                return copy;
            }
            if (original is Component comp)
            {
                var root = (GameObject)Clone(comp.gameObject, parent, pose);
                return root.GetComponent(comp.GetType());
            }
            return (Object)original.MemberwiseClone();
        }

        private static void WakeTree(Transform t)
        {
            foreach (var c in new List<Component>(t.gameObject.Components))
                if (!(c is Transform))
                    Periapsis.ModHost.Native.Engine.EngineRuntime.Current.Attached(c);
            var children = new List<Transform>();
            foreach (Transform child in t)
                children.Add(child);
            foreach (var child in children)
                WakeTree(child);
        }

        private static GameObject CopyTree(GameObject source, Transform parent, Dictionary<Object, Object> map)
        {
            var copy = new GameObject(source.name) { layer = source.layer, tag = source.tag };
            copy.SetActive(source.activeSelf);
            if (source.transform.GetType() != typeof(Transform))
                copy.AddComponent(source.transform.GetType());
            CopyFields(source.transform, copy.transform);
            copy.transform.SetParent(parent);
            map[source] = copy;
            map[source.transform] = copy.transform;
            foreach (var c in source.Components)
            {
                if (c is Transform)
                    continue;
                var nc = (Component)c.MemberwiseClone();
                if (nc is MonoBehaviour cloned)
                {
                    // Plan 2092: the copy of a started behaviour is not started, and no table holds an entry for it (the field copy took the marks with it).
                    cloned.PeriapsisStartedIn = null;
                    cloned.PeriapsisFailingEntries = 0;
                    cloned.PeriapsisMutedEntries = 0;
                }
                nc.Owner = copy;
                copy.AdoptClone(nc);
                map[c] = nc;
            }
            var children = new List<Transform>();
            foreach (Transform child in source.transform)
                children.Add(child);
            foreach (var child in children)
                CopyTree(child.gameObject, copy.transform, map);
            return copy;
        }

        private static void CopyFields(Transform from, Transform to)
        {
            to.localPosition = from.localPosition;
            to.localRotation = from.localRotation;
            to.localScale = from.localScale;
            if (from is RectTransform rf && to is RectTransform rt)
            {
                rt.anchorMin = rf.anchorMin;
                rt.anchorMax = rf.anchorMax;
                rt.pivot = rf.pivot;
                rt.sizeDelta = rf.sizeDelta;
            }
        }

        private static bool ElementIsObject(Type t)
        {
            var e = t.IsArray ? t.GetElementType() : t.IsGenericType && t.GetGenericArguments().Length == 1 ? t.GetGenericArguments()[0] : null;
            return e != null && typeof(Object).IsAssignableFrom(e);
        }

        private static void Remap(Component c, Dictionary<Object, Object> map)
        {
            for (var t = c.GetType(); t != null && t != typeof(Component); t = t.BaseType)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (typeof(Object).IsAssignableFrom(f.FieldType) && f.GetValue(c) is Object o && map.TryGetValue(o, out var n))
                        f.SetValue(c, n);
                    // Plan 1622: a serialized list or array of references (a prefab's List<Toggle>) gets its own copy, pointed at the copies.
                    else if (f.GetValue(c) is System.Collections.IList list && ElementIsObject(f.FieldType))
                    {
                        System.Collections.IList fresh;
                        if (list is Array a)
                            fresh = (Array)a.Clone();
                        else
                        {
                            fresh = (System.Collections.IList)Activator.CreateInstance(list.GetType());
                            foreach (var item in list)
                                fresh.Add(item);
                        }
                        for (var i = 0; i < fresh.Count; i++)
                            if (fresh[i] is Object e && map.TryGetValue(e, out var en))
                                fresh[i] = en;
                        f.SetValue(c, fresh);
                    }
                    // An event of the copy is its own, without the listeners code added to the original [P: only serialized listeners are copied].
                    else if (f.GetValue(c) is Events.UnityEventBase ev)
                    {
                        var fresh = (Events.UnityEventBase)Activator.CreateInstance(ev.GetType(), nonPublic: true);
                        // Plan 1629: the serialized listeners are copied, their objects pointed at the copies.
                        foreach (var call in ev.PeriapsisPersistent)
                            fresh.PeriapsisPersistent.Add(new Events.PeriapsisPersistentCall
                            {
                                Target = call.Target != null && map.TryGetValue(call.Target, out var nt) ? nt : call.Target,
                                Method = call.Method,
                                Mode = call.Mode,
                                Argument = call.Argument is Object ao && map.TryGetValue(ao, out var na) ? na : call.Argument,
                            });
                        f.SetValue(c, fresh);
                    }
                }
        }
    }
}

namespace UnityEngine.Events
{
    public delegate void UnityAction();

    public delegate void UnityAction<T0>(T0 arg0);

    /// <summary>
    /// Plan 1629 (not a loader literal): one serialized listener of an event: the object and the method a prefab names, and the argument mode with its value
    /// (the bundle's <c>m_PersistentCalls</c>; modes 0 event-defined, 1 none, 2 object, 3 int, 4 float, 5 string, 6 bool [P: the type tree's field names]).
    /// </summary>
    public sealed class PeriapsisPersistentCall
    {
        public Object Target;
        public string Method;
        public int Mode;
        public object Argument;
    }

    /// <summary>
    /// Plan 1621: a persistent event's base (the listeners added from code are what runs). Plan 1629: the prefab's serialized listeners run too, before the
    /// listeners code added [P: the script reference's order], and survive <c>RemoveAllListeners</c> (which removes only code-added ones).
    /// </summary>
    public abstract class UnityEventBase
    {
        private readonly List<PeriapsisPersistentCall> _persistent = new List<PeriapsisPersistentCall>();

        public void RemoveAllListeners() => Clear();

        protected abstract void Clear();

        public int GetPersistentEventCount() => _persistent.Count;

        /// <summary>Plan 1629 (not a loader literal): the serialized listeners.</summary>
        public List<PeriapsisPersistentCall> PeriapsisPersistent => _persistent;

        /// <summary>Runs the serialized listeners with the event's own arguments (an exception is logged, as the engine logs one from a listener).</summary>
        /// <summary>
        /// Plan 1629 (not a loader literal): true while a prefab's serialized fields are read; no event fires then (deserializing a toggle's state is not
        /// a change of it [P]). A prefab toggle set on during the read called SCANsat's colour picker before any of the prefab's objects had woken.
        /// </summary>
        [ThreadStatic]
        public static bool PeriapsisMuted;

        /// <summary>Runs the serialized listeners; false when events are muted (the caller then runs none of its own either).</summary>
        /// <summary>
        /// A runtime listener (AddListener) runs guarded, as a serialized one does and as the engine guards a listener: an exception is logged
        /// (grouped and capped by the engine runtime's exception count) and the other listeners still run. Unguarded, a mod's failing click handler
        /// vanished without a line (plan 1798).
        /// </summary>
        protected static void CallListener(Action call) =>
            Periapsis.ModHost.Native.Engine.EngineRuntime.Current.Guard(call);

        protected bool InvokePersistent(params object[] eventArgs)
        {
            if (PeriapsisMuted)
                return false;
            using var culture = Periapsis.ModHost.Native.Engine.EngineRuntime.EnterModCulturePass(); // Plan 1968: one pass for the listeners
            foreach (var call in _persistent.ToArray())
            {
                if (call.Target == null || string.IsNullOrEmpty(call.Method))
                    continue;
                var args = call.Mode switch
                {
                    0 => eventArgs,
                    1 => Array.Empty<object>(),
                    _ => new[] { call.Argument },
                };
                MethodInfo method = null;
                for (var t = call.Target.GetType(); t != null && method == null; t = t.BaseType)
                    foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (m.Name == call.Method && m.GetParameters().Length == args.Length && Fits(m.GetParameters(), args))
                        {
                            method = m;
                            break;
                        }
                if (method == null)
                    continue;
                var target = call.Target;
                Periapsis.ModHost.Native.Engine.EngineRuntime.Current.Guard(() => method.Invoke(target, args));
            }
            return true;
        }

        private static bool Fits(ParameterInfo[] ps, object[] args)
        {
            for (var i = 0; i < ps.Length; i++)
                if (args[i] != null && !ps[i].ParameterType.IsInstanceOfType(args[i]))
                    return false;
            return true;
        }
    }

    public class UnityEvent : UnityEventBase
    {
        private readonly List<UnityAction> _calls = new List<UnityAction>();

        public void AddListener(UnityAction call) => _calls.Add(call);

        public void RemoveListener(UnityAction call) => _calls.Remove(call);

        protected override void Clear() => _calls.Clear();

        public void Invoke()
        {
            if (!InvokePersistent())
                return;
            foreach (var c in _calls.ToArray())
                if (c != null) CallListener(() => c.Invoke());
        }
    }

    public abstract class UnityEvent<T0> : UnityEventBase
    {
        private readonly List<UnityAction<T0>> _calls = new List<UnityAction<T0>>();

        public void AddListener(UnityAction<T0> call) => _calls.Add(call);

        public void RemoveListener(UnityAction<T0> call) => _calls.Remove(call);

        protected override void Clear() => _calls.Clear();

        public void Invoke(T0 arg0)
        {
            if (!InvokePersistent(arg0))
                return;
            foreach (var c in _calls.ToArray())
                if (c != null) CallListener(() => c.Invoke(arg0));
        }
    }

    /// <summary>Plan 1626: a two-argument action (SCANsat).</summary>
    public delegate void UnityAction<T0, T1>(T0 arg0, T1 arg1);

    /// <summary>Plan 1626: a two-argument event (3 corpus DLLs: SCANsat and its parts).</summary>
    public abstract class UnityEvent<T0, T1> : UnityEventBase
    {
        private readonly List<UnityAction<T0, T1>> _calls = new List<UnityAction<T0, T1>>();

        public void AddListener(UnityAction<T0, T1> call) => _calls.Add(call);

        public void RemoveListener(UnityAction<T0, T1> call) => _calls.Remove(call);

        protected override void Clear() => _calls.Clear();

        public void Invoke(T0 arg0, T1 arg1)
        {
            if (!InvokePersistent(arg0, arg1))
                return;
            foreach (var c in _calls.ToArray())
                if (c != null) CallListener(() => c.Invoke(arg0, arg1));
        }
    }

    /// <summary>Plan 1627: a three-argument action and event (SCANsat's colour picker, Contract Configurator).</summary>
    public delegate void UnityAction<T0, T1, T2>(T0 arg0, T1 arg1, T2 arg2);

    public abstract class UnityEvent<T0, T1, T2> : UnityEventBase
    {
        private readonly List<UnityAction<T0, T1, T2>> _calls = new List<UnityAction<T0, T1, T2>>();

        public void AddListener(UnityAction<T0, T1, T2> call) => _calls.Add(call);

        public void RemoveListener(UnityAction<T0, T1, T2> call) => _calls.Remove(call);

        protected override void Clear() => _calls.Clear();

        public void Invoke(T0 arg0, T1 arg1, T2 arg2)
        {
            if (!InvokePersistent(arg0, arg1, arg2))
                return;
            foreach (var c in _calls.ToArray())
                if (c != null) CallListener(() => c.Invoke(arg0, arg1, arg2));
        }
    }
}
