// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Physics;

/// <summary>One attachment joint a crash overloads: the part that hangs on it, the impulse it had to carry and the most it carries (both N s).</summary>
public readonly record struct OverloadedJoint(string ChildPartId, double LoadNewtonSeconds, double LimitNewtonSeconds);

/// <summary>
/// Plan 729 phase 1: which attachment joints of the structure that survives an impact break. A pure walk over the part tree, once per impact, arrays read once.
///
/// <para>The rule (all constants below are <c>[H]</c>, owner-delegated: they only need to feel right, the install gives no unit and no use for plain joints).
/// The parts the cascade destroyed are gone, and what hung on them is a loose piece that flies on. The survivors that took the landing (the stopping layer) are stopped
/// by the ground. Every joint of the structure joined to them then carries the momentum change of what is on its far side from the contact: that side's mass times the
/// speed change the stop gives (<c>(1 + restitution)</c> times the closing speed). A side that touches the ground at both ends is held from both and carries nothing.
/// The load is compared with the joint's limit, the child part's <c>breakingForce</c> (kN) times the physics config's joint factor times a fixed contact time.
/// A joint over its limit breaks and the two sides are separate pieces.</para>
///
/// <para>Normal flight, staging, docking and the servo rules of plan 503 never call this: only an impact does.</para>
/// </summary>
public static class ImpactJointLoad
{
    /// <summary><c>[H]</c> How long the impact takes to act on a joint (s): the limit is a force, the load is a momentum, and the two meet over this time. A fixed value from the plan.</summary>
    public const double ContactSeconds = 0.02;

    /// <summary><c>[H]</c> Restitution used for the speed change of the stop: the far side must change speed by <c>(1 + this)</c> times the closing speed.</summary>
    public const double Restitution = 0.2;

    /// <summary><c>[H]</c> The limit (kN) of a part with no <c>breakingForce</c> key, per tonne of the part's own mass (a light part is not a strong joint).</summary>
    public const double DefaultLimitKilonewtonsPerTonne = 40.0;

    /// <summary><c>[H]</c> The least default limit (kN).</summary>
    public const double MinimumDefaultLimitKilonewtons = 20.0;

    /// <summary>
    /// The joints of the surviving structure that the impact breaks, in part order.
    /// </summary>
    /// <param name="parts">The vessel's parts before the destroyed ones are removed.</param>
    /// <param name="destroyedIds">The parts the cascade destroyed (their joints are gone with them).</param>
    /// <param name="contactIds">The survivors that took the landing; null or empty: nothing is held by the ground and no joint is judged.</param>
    /// <param name="closingSpeed">The closing speed of the impact (m/s).</param>
    /// <param name="forceLimitKilonewtons">A part's <c>breakingForce</c> by part name, null when it has none.</param>
    /// <param name="forceFactor">The physics config's <c>jointBreakForceFactor</c> (install: 50).</param>
    public static List<OverloadedJoint> Find(
        IReadOnlyList<CraftAssemblyPart> parts,
        IReadOnlyCollection<string> destroyedIds,
        IReadOnlyCollection<string>? contactIds,
        double closingSpeed,
        Func<string, double?> forceLimitKilonewtons,
        double forceFactor)
    {
        var result = new List<OverloadedJoint>();
        var n = parts.Count;
        if (n == 0 || contactIds is not { Count: > 0 } || closingSpeed <= 0)
            return result;

        var index = new Dictionary<string, int>(n, StringComparer.Ordinal);
        for (var i = 0; i < n; i++)
            index[parts[i].PartInstanceId] = i;

        var alive = new bool[n];
        var contact = new int[n];
        var parent = new int[n];
        var mass = new double[n];
        for (var i = 0; i < n; i++)
        {
            alive[i] = !Contains(destroyedIds, parts[i].PartInstanceId);
            mass[i] = alive[i] ? parts[i].MassKg ?? 0.0 : 0.0;
        }
        foreach (var id in contactIds)
            if (index.TryGetValue(id, out var ci) && alive[ci])
                contact[ci] = 1;
        for (var i = 0; i < n; i++)
        {
            parent[i] = -1;
            if (alive[i] && parts[i].ParentInstanceId is { Length: > 0 } pid && index.TryGetValue(pid, out var pi) && alive[pi] && pi != i)
                parent[i] = pi;
        }

        // Parents before children: a walk from every root with child lists in two arrays.
        var firstChild = new int[n];
        var nextSibling = new int[n];
        Array.Fill(firstChild, -1);
        Array.Fill(nextSibling, -1);
        for (var i = n - 1; i >= 0; i--)
        {
            if (parent[i] < 0)
                continue;
            nextSibling[i] = firstChild[parent[i]];
            firstChild[parent[i]] = i;
        }
        var order = new int[n];
        var count = 0;
        var stack = new Stack<int>();
        for (var r = 0; r < n; r++)
        {
            if (!alive[r] || parent[r] >= 0)
                continue;
            stack.Push(r);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                order[count++] = node;
                for (var c = firstChild[node]; c >= 0; c = nextSibling[c])
                    stack.Push(c);
            }
        }

        var component = new int[n];
        for (var k = 0; k < count; k++)
        {
            var i = order[k];
            component[i] = parent[i] < 0 ? i : component[parent[i]];
        }
        var subMass = new double[n];
        var subContact = new int[n];
        for (var k = count - 1; k >= 0; k--)
        {
            var i = order[k];
            subMass[i] += mass[i];
            subContact[i] += contact[i];
            if (parent[i] >= 0)
            {
                subMass[parent[i]] += subMass[i];
                subContact[parent[i]] += subContact[i];
            }
        }

        var speedChange = (1.0 + Restitution) * closingSpeed;
        for (var k = 0; k < count; k++)
        {
            var i = order[k];
            if (parent[i] < 0)
                continue;
            var root = component[i];
            if (subContact[root] == 0)
                continue; // nothing of this piece touches the ground: it flies free, no joint of it is loaded
            var within = subContact[i];
            var outside = subContact[root] - within;
            if (within > 0 && outside > 0)
                continue; // held from both sides
            var farMass = within == 0 ? subMass[i] : subMass[root] - subMass[i];
            var load = farMass * speedChange;
            var limitKn = forceLimitKilonewtons(parts[i].PartName) ?? DefaultLimitKilonewtons(mass[i]);
            var limit = limitKn * 1000.0 * System.Math.Max(forceFactor, 0.0) * ContactSeconds;
            if (load > limit)
                result.Add(new OverloadedJoint(parts[i].PartInstanceId, load, limit));
        }
        return result;
    }

    /// <summary>The limit (kN) of a part with no <c>breakingForce</c>: <see cref="DefaultLimitKilonewtonsPerTonne"/> per tonne of its mass, not under <see cref="MinimumDefaultLimitKilonewtons"/>.</summary>
    public static double DefaultLimitKilonewtons(double massKg) =>
        System.Math.Max(MinimumDefaultLimitKilonewtons, DefaultLimitKilonewtonsPerTonne * massKg / 1000.0);

    private static bool Contains(IReadOnlyCollection<string> ids, string id)
    {
        if (ids is ISet<string> set)
            return set.Contains(id);
        if (ids is IReadOnlySet<string> rset)
            return rset.Contains(id);
        foreach (var x in ids)
            if (string.Equals(x, id, StringComparison.Ordinal))
                return true;
        return false;
    }
}
