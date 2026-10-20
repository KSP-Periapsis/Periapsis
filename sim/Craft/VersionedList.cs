// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections;

namespace Periapsis.Sim.Craft;

/// <summary>
/// A list that counts its own changes (plan 409). The editor's draft is edited in place from dozens of places, so a head cannot tell by reference whether the parts changed; with a version it
/// asks "did anything change since I last looked" in one integer compare instead of rebuilding or comparing every part every frame. Only the members the draft uses are offered.
/// </summary>
internal sealed class VersionedList<T> : IReadOnlyList<T>
{
    private readonly List<T> _items = new();

    /// <summary>Counts every change of the list (an element replaced counts).</summary>
    public int Version { get; private set; }

    public int Count => _items.Count;

    public T this[int index]
    {
        get => _items[index];
        set
        {
            _items[index] = value;
            ++Version;
        }
    }

    public void Add(T item)
    {
        _items.Add(item);
        ++Version;
    }

    public void AddRange(IEnumerable<T> items)
    {
        _items.AddRange(items);
        ++Version;
    }

    public void Insert(int index, T item)
    {
        _items.Insert(index, item);
        ++Version;
    }

    public int RemoveAll(Predicate<T> match)
    {
        var removed = _items.RemoveAll(match);
        if (removed > 0)
            ++Version;
        return removed;
    }

    public void Clear()
    {
        _items.Clear();
        ++Version;
    }

    public T[] ToArray() => _items.ToArray();

    public List<T>.Enumerator GetEnumerator() => _items.GetEnumerator();

    IEnumerator<T> IEnumerable<T>.GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();
}
