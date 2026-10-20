// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Contracts;

/// <summary>
/// A small deterministic random source (plan 421): the same seeds give the same numbers on every platform and runtime (the generator and its tests rely on it; <see cref="System.Random"/> makes no such promise).
/// SplitMix64.
/// </summary>
public sealed class ContractRandom
{
    private ulong _state;

    public ContractRandom(int seed, int round, int salt = 0)
    {
        _state = unchecked((ulong)seed * 0x9E3779B97F4A7C15UL) ^ unchecked((ulong)round * 0xBF58476D1CE4E5B9UL) ^ unchecked((ulong)salt * 0x94D049BB133111EBUL) ^ 0x1234567ABCDEF01UL;
        NextUInt64();
    }

    public ulong NextUInt64()
    {
        unchecked
        {
            _state += 0x9E3779B97F4A7C15UL;
            var z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>A number in [0, 1).</summary>
    public double NextDouble() => (NextUInt64() >> 11) * (1.0 / 9007199254740992.0);

    /// <summary>A number in [<paramref name="min"/>, <paramref name="max"/>).</summary>
    public double Range(double min, double max) => min + (max - min) * NextDouble();

    /// <summary>An integer in [0, <paramref name="count"/>).</summary>
    public int Next(int count) => count <= 1 ? 0 : (int)(NextUInt64() % (ulong)count);

    public T Pick<T>(IReadOnlyList<T> items) => items[Next(items.Count)];

    /// <summary>An index chosen with probability proportional to <paramref name="weights"/> (all zero: uniform).</summary>
    public int PickWeighted(IReadOnlyList<double> weights)
    {
        var total = 0.0;
        foreach (var w in weights)
            total += System.Math.Max(0.0, w);
        if (total <= 0.0)
            return Next(weights.Count);
        var roll = NextDouble() * total;
        for (var i = 0; i < weights.Count; i++)
        {
            roll -= System.Math.Max(0.0, weights[i]);
            if (roll < 0.0)
                return i;
        }
        return weights.Count - 1;
    }
}
