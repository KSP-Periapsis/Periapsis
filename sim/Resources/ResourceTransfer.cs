// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Resources;

/// <summary>
/// What lies between two parts of a vessel, for a manual resource transfer (plan 758): whether the path in the part tree crosses a decoupler edge, whether one of those decouplers
/// blocks fuel (its crossfeed is off: the edge the feed sections are cut at, <see cref="ActiveEngines"/>), and whether it crosses a docking joint (a port on a port).
/// </summary>
public readonly record struct TransferPath(bool CrossesDecoupler, bool BlockedByCrossfeed, bool CrossesDock)
{
    /// <summary>The two parts are in one stage and one vessel piece: nothing between them.</summary>
    public bool IsLocal => !CrossesDecoupler && !CrossesDock;

    /// <summary>
    /// The path between <paramref name="a"/> and <paramref name="b"/> in <paramref name="parts"/> (the tree the parent links make). An edge from a part to its parent is a decoupler edge when the
    /// part's name is in <paramref name="decouplers"/> (it blocks fuel unless <see cref="PartCrossfeed.FlowsThrough"/>), and a docking joint when both ends satisfy <paramref name="isDockingPort"/>.
    /// A part that is not in the list (or two parts in different trees) gives <see cref="Local"/>.
    /// </summary>
    public static TransferPath Between(IReadOnlyList<CraftAssemblyPart> parts, string a, string b, HashSet<string>? decouplers, Func<string, bool> isDockingPort)
    {
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(isDockingPort);
        var byId = new Dictionary<string, CraftAssemblyPart>(StringComparer.Ordinal);
        foreach (var p in parts)
            byId[p.PartInstanceId] = p;
        if (!byId.ContainsKey(a) || !byId.ContainsKey(b) || string.Equals(a, b, StringComparison.Ordinal))
            return Local;

        var chainA = Chain(byId, a);
        var chainB = Chain(byId, b);
        var onA = new HashSet<string>(chainA, StringComparer.Ordinal);
        string? common = null;
        foreach (var id in chainB)
        {
            if (onA.Contains(id))
            {
                common = id;
                break;
            }
        }
        if (common is null)
            return Local;

        bool decoupler = false, blocked = false, dock = false;
        void Walk(List<string> chain)
        {
            foreach (var id in chain)
            {
                if (string.Equals(id, common, StringComparison.Ordinal))
                    break;
                var part = byId[id];
                if (decouplers is not null && part.PartName is { } name && decouplers.Contains(name))
                {
                    decoupler = true;
                    if (!PartCrossfeed.FlowsThrough(part, decouplers))
                        blocked = true;
                }
                if (part.ParentInstanceId is { } parentId && byId.TryGetValue(parentId, out var parent)
                    && part.PartName is { } own && isDockingPort(own) && parent.PartName is { } parentName && isDockingPort(parentName))
                    dock = true;
            }
        }
        Walk(chainA);
        Walk(chainB);
        return new TransferPath(decoupler, blocked, dock);
    }

    /// <summary>The path with nothing on it.</summary>
    public static TransferPath Local => default;

    private static List<string> Chain(Dictionary<string, CraftAssemblyPart> byId, string start)
    {
        var chain = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var current = start;
        while (current is not null && seen.Add(current) && byId.TryGetValue(current, out var part))
        {
            chain.Add(current);
            current = part.ParentInstanceId;
        }
        return chain;
    }
}

/// <summary>Why a manual transfer is refused by the rules of plan 758 (the session words it).</summary>
public enum TransferVerdict
{
    /// <summary>Allowed.</summary>
    Allowed,

    /// <summary>The game's "resource transfer obeys crossfeed rules" is on and a decoupler between the parts does not cross-feed.</summary>
    NoCrossfeed,

    /// <summary>Career game: the research building's level does not allow a transfer between stages or vessels yet.</summary>
    NeedsUpgrade,
}

/// <summary>
/// The rules for a manual resource transfer (plan 758): within one stage and vessel piece it is always allowed; across a decoupler it is refused when the game obeys crossfeed rules and the
/// decoupler does not cross-feed, and needs the research building's upgrade in a career game; across a docking joint it needs that upgrade (docking joints always cross-feed).
/// </summary>
public static class ResourceTransferRules
{
    /// <summary>The verdict for a path, the game's setting and whether the career gate is closed (<c>FacilityLimits.ResourceTransfer == false</c>).</summary>
    public static TransferVerdict Verdict(TransferPath path, bool obeyCrossfeed, bool gateClosed)
    {
        if (path.IsLocal)
            return TransferVerdict.Allowed;
        if (obeyCrossfeed && path.BlockedByCrossfeed)
            return TransferVerdict.NoCrossfeed;
        if (gateClosed)
            return TransferVerdict.NeedsUpgrade;
        return TransferVerdict.Allowed;
    }
}

/// <summary>One running transfer: <see cref="Resource"/> moves from <see cref="FromPartId"/> to <see cref="ToPartId"/> at <see cref="RateFraction"/> of <see cref="ResourceTransfer.RateUnitsPerSecond"/>.</summary>
public readonly record struct ActiveResourceTransfer(string Resource, string FromPartId, string ToPartId, double RateFraction = 1.0);

/// <summary>
/// Moving a resource between the tanks of two parts (plan 758), conserving units: what leaves the source's tanks of that resource goes into the destination's, never below empty or over
/// capacity. One resource has one density, so the mass is conserved too. A tank with flow mode <see cref="ResourceFlowMode.NoFlow"/> is not moved (the definitions' <c>transfer = NONE</c>:
/// solid fuel, ablator; the EVA propellant).
/// </summary>
public static class ResourceTransfer
{
    /// <summary>Units a second at full rate <c>[H]</c> (the original's rate is not in a file read here).</summary>
    public const double RateUnitsPerSecond = 20.0;

    /// <summary>The slowest rate the window offers, as a fraction of <see cref="RateUnitsPerSecond"/>.</summary>
    public const double MinRateFraction = 0.05;

    private const double Epsilon = 1e-9;

    /// <summary>The pooled vessel resource, never moved by hand: the electrical step shares it across the vessel (plan 394) <c>[H]</c>.</summary>
    private const string ElectricCharge = "ElectricCharge";

    private static bool Movable(ResourceTank tank, string resource, string partId) =>
        tank.FlowMode != ResourceFlowMode.NoFlow
        && !string.Equals(tank.Definition.Name, ElectricCharge, StringComparison.Ordinal)
        && string.Equals(tank.OwnerPartInstanceId, partId, StringComparison.Ordinal)
        && string.Equals(tank.Definition.Name, resource, StringComparison.Ordinal);

    /// <summary>The two propellants of <see cref="Combined"/>.</summary>
    public const string LiquidFuel = "LiquidFuel";

    /// <inheritdoc cref="LiquidFuel"/>
    public const string Oxidizer = "Oxidizer";

    /// <summary>The window's combined choice (plan 1360): liquid fuel and oxidizer move together in the tanks' mixing ratio.</summary>
    public const string Combined = "LiquidFuel+Oxidizer";

    /// <summary>
    /// The share of liquid fuel and of oxidizer (summing to 1) a combined transfer from <paramref name="fromPart"/> moves: the proportion of the source's tank capacities, which is the
    /// config's fill proportion (0.9 : 1.1 for the stock tanks). Null when the source has no movable capacity of both.
    /// </summary>
    public static (double Fuel, double Oxidizer)? CombinedShares(ResourceInventory inventory, string fromPart)
    {
        var fuel = Held(inventory, LiquidFuel, fromPart).Capacity;
        var ox = Held(inventory, Oxidizer, fromPart).Capacity;
        if (fuel <= Epsilon || ox <= Epsilon)
            return null;
        return (fuel / (fuel + ox), ox / (fuel + ox));
    }

    /// <summary>The most total units (fuel plus oxidizer) a combined transfer can move now: the scarcest of what the source holds and the room the destination has, each in its share.</summary>
    public static double CombinedLimit(ResourceInventory inventory, string fromPart, string toPart)
    {
        if (CombinedShares(inventory, fromPart) is not { } share || string.Equals(fromPart, toPart, StringComparison.Ordinal))
            return 0.0;
        var limit = double.MaxValue;
        foreach (var (name, fraction) in new[] { (LiquidFuel, share.Fuel), (Oxidizer, share.Oxidizer) })
        {
            var (have, _) = Held(inventory, name, fromPart);
            var (held, capacity) = Held(inventory, name, toPart);
            limit = System.Math.Min(limit, System.Math.Min(have, capacity - held) / fraction);
        }
        return System.Math.Max(0.0, limit);
    }

    /// <summary>What a part holds of a resource that can be moved: the amount and the capacity over its movable tanks (the sum of both propellants for <see cref="Combined"/>).</summary>
    public static (double Amount, double Capacity) Held(ResourceInventory inventory, string resource, string partId)
    {
        if (string.Equals(resource, Combined, StringComparison.Ordinal))
        {
            var (fa, fc) = Held(inventory, LiquidFuel, partId);
            var (oa, oc) = Held(inventory, Oxidizer, partId);
            return (fa + oa, fc + oc);
        }
        double amount = 0, capacity = 0;
        foreach (var tank in inventory.Tanks)
        {
            if (!Movable(tank, resource, partId))
                continue;
            amount += tank.Amount;
            capacity += tank.MaxAmount;
        }
        return (amount, capacity);
    }

    /// <summary>The resources a part holds in tanks that can be moved (name order of the tank list, each once).</summary>
    public static IReadOnlyList<string> MovableResources(ResourceInventory inventory, string partId)
    {
        var names = new List<string>();
        foreach (var tank in inventory.Tanks)
        {
            if (tank.FlowMode != ResourceFlowMode.NoFlow && tank.MaxAmount > 0 && !string.Equals(tank.Definition.Name, ElectricCharge, StringComparison.Ordinal)
                && string.Equals(tank.OwnerPartInstanceId, partId, StringComparison.Ordinal) && !names.Contains(tank.Definition.Name))
                names.Add(tank.Definition.Name);
        }
        if (names.Contains(LiquidFuel) && names.Contains(Oxidizer))
            names.Add(Combined);
        return names;
    }

    /// <summary>
    /// Moves up to <paramref name="units"/> of <paramref name="resource"/> from the tanks of <paramref name="fromPart"/> to those of <paramref name="toPart"/>. Returns the new inventory and the
    /// units moved (the least of what was asked, what the source holds and the room the destination has).
    /// </summary>
    public static (ResourceInventory Inventory, double Moved) Move(ResourceInventory inventory, string resource, string fromPart, string toPart, double units)
    {
        Guard.ThrowIfNull(inventory);
        if (units <= 0 || string.Equals(fromPart, toPart, StringComparison.Ordinal))
            return (inventory, 0.0);
        if (string.Equals(resource, Combined, StringComparison.Ordinal))
        {
            if (CombinedShares(inventory, fromPart) is not { } share)
                return (inventory, 0.0);
            var total = System.Math.Min(units, CombinedLimit(inventory, fromPart, toPart));
            if (total <= Epsilon)
                return (inventory, 0.0);
            var (afterFuel, movedFuel) = Move(inventory, LiquidFuel, fromPart, toPart, total * share.Fuel);
            var (afterBoth, movedOx) = Move(afterFuel, Oxidizer, fromPart, toPart, total * share.Oxidizer);
            return (afterBoth, movedFuel + movedOx);
        }
        var (have, _) = Held(inventory, resource, fromPart);
        var (held, capacity) = Held(inventory, resource, toPart);
        var moved = System.Math.Min(units, System.Math.Min(have, capacity - held));
        if (moved <= Epsilon)
            return (inventory, 0.0);

        var tanks = inventory.Tanks.ToArray();
        var take = moved;
        for (var i = 0; i < tanks.Length && take > 0; i++)
        {
            if (!Movable(tanks[i], resource, fromPart))
                continue;
            var part = System.Math.Min(take, tanks[i].Amount);
            tanks[i] = tanks[i].WithAmount(tanks[i].Amount - part);
            take -= part;
        }
        var give = moved - take;
        var delivered = give;
        for (var i = 0; i < tanks.Length && give > 0; i++)
        {
            if (!Movable(tanks[i], resource, toPart))
                continue;
            var part = System.Math.Min(give, tanks[i].MaxAmount - tanks[i].Amount);
            tanks[i] = tanks[i].WithAmount(tanks[i].Amount + part);
            give -= part;
        }
        return (inventory.WithTanks(tanks), delivered - give);
    }

    /// <summary>
    /// One step of a running transfer: moves <c>rate x RateUnitsPerSecond x dt</c> units. <paramref name="done"/> is true when nothing more can move (the source is empty or the destination
    /// full), so the caller ends the transfer.
    /// </summary>
    public static (ResourceInventory Inventory, double Moved, bool Done) Step(ResourceInventory inventory, ActiveResourceTransfer transfer, double deltaSeconds)
    {
        var rate = System.Math.Clamp(transfer.RateFraction, MinRateFraction, 1.0) * RateUnitsPerSecond;
        var (after, moved) = Move(inventory, transfer.Resource, transfer.FromPartId, transfer.ToPartId, rate * System.Math.Max(0.0, deltaSeconds));
        if (string.Equals(transfer.Resource, Combined, StringComparison.Ordinal))
            return (after, moved, CombinedLimit(after, transfer.FromPartId, transfer.ToPartId) <= Epsilon);
        var (have, _) = Held(after, transfer.Resource, transfer.FromPartId);
        var (held, capacity) = Held(after, transfer.Resource, transfer.ToPartId);
        return (after, moved, have <= Epsilon || capacity - held <= Epsilon);
    }
}
