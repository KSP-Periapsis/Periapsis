// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

// Plan 1642 (ADR-020): the pooling and allocation-free query library the game's assembly carries (namespace Smooth), as the autopilot mod binds it
// (modsigs of MechJeb2.dll). The query type is a value type with a context type argument; here every query is backed by an ordinary sequence and
// the context arguments only carry the mod's generic shape [H: the library's own allocation behaviour is not reproduced]. Pools hand out new
// objects and keep released ones.
namespace Smooth.Delegates
{
    public delegate void DelegateAction<T>(T t);

    public delegate T DelegateFunc<T>();

    public delegate R DelegateFunc<T, R>(T t);

    public delegate R DelegateFunc<T1, T2, R>(T1 t1, T2 t2);
}

namespace Smooth.Dispose
{
    /// <summary>A borrowed value that goes back to its pool when disposed.</summary>
    public class Disposable<T> : IDisposable
    {
        private readonly Action<T> _release;

        internal Disposable(T value, Action<T> release)
        {
            this.value = value;
            _release = release;
        }

        public T value { get; }

        public void Dispose() => _release?.Invoke(value);
    }
}

namespace Smooth.Pools
{
    using Smooth.Delegates;
    using Smooth.Dispose;

    /// <summary>One pool's counts, by pooled type.</summary>
    public class PoolsStatus
    {
        public static Dictionary<Type, PoolsStatus> poolsInfo = new Dictionary<Type, PoolsStatus>();

        public int allocated;
        public int maxSize;
    }

    public class Pool<T>
    {
        private readonly Stack<T> _values = new Stack<T>();
        private readonly DelegateFunc<T> _create;
        private readonly DelegateAction<T> _reset;

        public Pool(DelegateFunc<T> create, DelegateAction<T> reset)
        {
            _create = create;
            _reset = reset;
        }

        public int Size => _values.Count;

        public T Borrow() => _values.Count > 0 ? _values.Pop() : _create();

        public void Release(T value)
        {
            _reset?.Invoke(value);
            _values.Push(value);
        }

        public Disposable<T> BorrowDisposable() => new Disposable<T>(Borrow(), Release);
    }

    public static class ListPool<T>
    {
        public static Pool<List<T>> Instance { get; } = new Pool<List<T>>(() => new List<T>(), l => l.Clear());
    }
}

namespace Smooth.Slinq.Context
{
    public struct IListContext<T>
    {
    }

    public struct PredicateContext<T, C, P>
    {
    }

    public struct SelectContext<U, T, C>
    {
    }

    public struct SelectSlinqContext<U, UC, T, C>
    {
    }
}

namespace Smooth.Slinq
{
    using Smooth.Delegates;
    using Smooth.Slinq.Context;

    /// <summary>A query over <typeparamref name="T"/> (backed by a sequence).</summary>
    public struct Slinq<T, C>
    {
        internal IEnumerable<T> Items;

        internal Slinq(IEnumerable<T> items) => Items = items;

        internal IEnumerable<T> Seq => Items ?? Array.Empty<T>();

        public U AddTo<U>(U collection)
        {
            if (collection is ICollection<T> c)
                foreach (var t in Seq)
                    c.Add(t);
            return collection;
        }

        public bool All(DelegateFunc<T, bool> predicate)
        {
            foreach (var t in Seq)
                if (!predicate(t))
                    return false;
            return true;
        }

        public bool Any(DelegateFunc<T, bool> predicate)
        {
            foreach (var t in Seq)
                if (predicate(t))
                    return true;
            return false;
        }

        public T FirstOrDefault()
        {
            foreach (var t in Seq)
                return t;
            return default;
        }
    }

    public static class Slinqable
    {
        public static Slinq<T, IListContext<T>> Slinq<T>(this IList<T> list) => new Slinq<T, IListContext<T>>(list);
    }

    public static class Slinq
    {
        public static Slinq<U, SelectContext<U, T, C>> Select<U, T, C>(this Slinq<T, C> slinq, DelegateFunc<T, U> selector) =>
            new Slinq<U, SelectContext<U, T, C>>(System.Linq.Enumerable.Select(slinq.Seq, t => selector(t)));

        public static Slinq<U, SelectSlinqContext<U, UC, T, C>> SelectMany<U, UC, T, C>(this Slinq<T, C> slinq, DelegateFunc<T, Slinq<U, UC>> selector) =>
            new Slinq<U, SelectSlinqContext<U, UC, T, C>>(System.Linq.Enumerable.SelectMany(slinq.Seq, t => selector(t).Seq));

        public static Slinq<T, PredicateContext<T, C, P>> Where<T, C, P>(this Slinq<T, C> slinq, DelegateFunc<T, P, bool> predicate, P parameter) =>
            new Slinq<T, PredicateContext<T, C, P>>(System.Linq.Enumerable.Where(slinq.Seq, t => predicate(t, parameter)));
    }
}
