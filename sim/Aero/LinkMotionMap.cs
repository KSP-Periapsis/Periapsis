// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections;

namespace Periapsis.Sim.Aero;

/// <summary>
/// Plan 499: <see cref="VesselDragOcclusion.PartLinks"/> without a list and a dictionary entry per carried part every step. The links each part hangs on (indices into the rig's links, in the rig's order) are fixed for as long as the rig is,
/// so they are made once (<see cref="CarriedBy"/>); a step supplies only the motion of each link (null for a link that does not move this step). A read gives what the per-part dictionary gave: the motion of the first moving link the part
/// hangs on, the others in <see cref="LinkMotion.Outer"/> in the rig's order. A part on several moving links gets its answer made once per step.
/// </summary>
public sealed class LinkMotionMap : IReadOnlyDictionary<string, LinkMotion>
{
    private readonly IReadOnlyDictionary<string, int[]> _carriedBy;
    private readonly LinkMotion?[] _motions;
    private readonly Dictionary<string, LinkMotion> _made = new(StringComparer.Ordinal);

    /// <summary><paramref name="carriedBy"/>: part id to the indices of the links it hangs on, ascending; <paramref name="motions"/>: the motion of each link this step, null for one that does not move.</summary>
    public LinkMotionMap(IReadOnlyDictionary<string, int[]> carriedBy, LinkMotion?[] motions)
    {
        _carriedBy = carriedBy;
        _motions = motions;
    }

    /// <summary>The links each part hangs on, from the links' moving-part id lists (link order, ascending indices).</summary>
    public static Dictionary<string, int[]> CarriedBy(IReadOnlyList<IReadOnlyList<string>> movingIdsPerLink)
    {
        var lists = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var i = 0; i < movingIdsPerLink.Count; i++)
        {
            foreach (var id in movingIdsPerLink[i])
            {
                if (!lists.TryGetValue(id, out var list))
                    lists[id] = list = new List<int>(1);
                list.Add(i);
            }
        }
        var result = new Dictionary<string, int[]>(lists.Count, StringComparer.Ordinal);
        foreach (var (id, list) in lists)
            result[id] = list.ToArray();
        return result;
    }

    /// <inheritdoc />
    public bool TryGetValue(string key, out LinkMotion value)
    {
        value = default;
        if (!_carriedBy.TryGetValue(key, out var links))
            return false;
        if (links.Length == 1)
        {
            if (_motions[links[0]] is not { } only)
                return false;
            value = only;
            return true;
        }
        lock (_made)
        {
            if (_made.TryGetValue(key, out value))
                return true;
            LinkMotion? first = null;
            List<LinkMotion>? rest = null;
            foreach (var index in links)
            {
                if (_motions[index] is not { } motion)
                    continue;
                if (first is null)
                    first = motion;
                else
                    (rest ??= new List<LinkMotion>(links.Length - 1)).Add(motion);
            }
            if (first is not { } head)
                return false;
            value = rest is null ? head : head with { Outer = rest };
            _made[key] = value;
            return true;
        }
    }

    /// <inheritdoc />
    public bool ContainsKey(string key) => TryGetValue(key, out _);

    /// <inheritdoc />
    public LinkMotion this[string key] => TryGetValue(key, out var value) ? value : throw new KeyNotFoundException(key);

    /// <inheritdoc />
    public IEnumerable<string> Keys
    {
        get
        {
            foreach (var key in _carriedBy.Keys)
            {
                if (ContainsKey(key))
                    yield return key;
            }
        }
    }

    /// <inheritdoc />
    public IEnumerable<LinkMotion> Values
    {
        get
        {
            foreach (var key in _carriedBy.Keys)
            {
                if (TryGetValue(key, out var value))
                    yield return value;
            }
        }
    }

    /// <inheritdoc />
    public int Count
    {
        get
        {
            var count = 0;
            foreach (var key in _carriedBy.Keys)
            {
                if (ContainsKey(key))
                    count++;
            }
            return count;
        }
    }

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, LinkMotion>> GetEnumerator()
    {
        foreach (var key in _carriedBy.Keys)
        {
            if (TryGetValue(key, out var value))
                yield return new KeyValuePair<string, LinkMotion>(key, value);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
