// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>What a command part reads out for hibernation right now (plan 197).</summary>
public readonly record struct HibernationStatus(bool Asleep, bool OnWarp, bool Hibernating, double DrawMultiplier, double EcPerSecond);

/// <summary>
/// Plan 197: an uncrewed command part that supports it can hibernate.
/// <para>
/// <b>State.</b> Two sparse maps on the vessel (<see cref="WorldVessel.HibernationStates"/> and
/// <see cref="WorldVessel.HibernateOnWarp"/>, part id to true) like the lights, so staging and decoupling partition
/// them and a flight save keeps them. They start from the craft's <c>hibernation</c> / <c>hibernateOnWarp</c> keys.
/// </para>
/// <para>
/// <b>Effect.</b> A part counts as hibernating when it is asleep, or when it hibernates in warp and the session
/// warps above 1x. A hibernating part draws its rate times its multiplier (the electrical step gets the saving)
/// and gives no control authority (<see cref="HasControlAuthority"/>).
/// </para>
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The action id that puts a command part to sleep or wakes it (plan 197).</summary>
    public const string ActionToggleHibernation = "ToggleHibernation";

    /// <summary>The action id that turns hibernate-in-warp on or off for a command part (plan 197).</summary>
    public const string ActionToggleHibernateOnWarp = "ToggleHibernateOnWarp";

    private IReadOnlyDictionary<string, HibernationSpec>? _hibernationByPartName;

    /// <summary>Hibernation-capable command parts by part name, built once from the catalogue (plan 197).</summary>
    private IReadOnlyDictionary<string, HibernationSpec> HibernationByPartName
    {
        get
        {
            if (_hibernationByPartName is not null)
                return _hibernationByPartName;
            var dict = new Dictionary<string, HibernationSpec>(StringComparer.Ordinal);
            if (_partCatalogueByName is not null)
            {
                foreach (var kvp in _partCatalogueByName)
                {
                    if (CommandModuleData.ReadHibernation(kvp.Value) is { } spec)
                        dict[kvp.Key] = spec;
                }
            }
            return _hibernationByPartName = dict;
        }
    }

    /// <summary>Whether a part is a command part that can hibernate.</summary>
    public bool IsHibernationPart(string partName) =>
        partName is not null && HibernationByPartName.ContainsKey(partName);

    private bool WarpHibernates => _currentWarpRate > 1.0 + 1e-9;

    private static bool Flagged(IReadOnlyDictionary<string, bool>? map, string partInstanceId) =>
        map is not null && partInstanceId is not null && map.TryGetValue(partInstanceId, out var on) && on;

    /// <summary>Whether a command part is asleep by the player's choice (not counting hibernate in warp).</summary>
    public bool IsHibernationOn(int vesselIndex, string partInstanceId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count
        && Flagged(World.Vessels[vesselIndex].HibernationStates, partInstanceId);

    /// <summary>Whether a command part hibernates in warp.</summary>
    public bool IsHibernateOnWarp(int vesselIndex, string partInstanceId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count
        && Flagged(World.Vessels[vesselIndex].HibernateOnWarp, partInstanceId);

    /// <summary>Whether a part is hibernating this moment: asleep, or hibernating in warp while warped (plan 197).</summary>
    private bool IsHibernating(WorldVessel entry, CraftAssemblyPart part) =>
        part.PartName is { } name
        && HibernationByPartName.ContainsKey(name)
        && (Flagged(entry.HibernationStates, part.PartInstanceId)
            || (WarpHibernates && Flagged(entry.HibernateOnWarp, part.PartInstanceId)));

    /// <summary>
    /// EC per second the hibernating parts of a vessel do not draw: rate times one minus the multiplier (plan 197).
    /// </summary>
    private double HibernationSavingRate(WorldVessel entry)
    {
        if (entry.AssemblyParts is not { } parts || _commandModulesByPartName is null
            || (entry.HibernationStates is not { Count: > 0 } && entry.HibernateOnWarp is not { Count: > 0 }))
            return 0.0;
        double saving = 0;
        foreach (var part in parts)
        {
            if (part.PartName is { } name
                && _commandModulesByPartName.TryGetValue(name, out var cmd)
                && IsHibernating(entry, part))
                saving += cmd.EcRatePerSecond * (1.0 - HibernationByPartName[name].DrawMultiplier);
        }
        return saving;
    }

    /// <summary>Put a command part to sleep or wake it (plan 197). Returns null on success, or why not.</summary>
    public string? SetHibernation(int vesselIndex, string partInstanceId, bool asleep)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return "invalid vessel";
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || !IsHibernationPart(part.PartName))
            return "cannot hibernate";
        World.SetHibernationStates(vesselIndex, WithFlag(entry.HibernationStates, partInstanceId, asleep));
        return null;
    }

    /// <summary>Turn hibernate in warp on or off for a command part (plan 197). Returns null on success, or why not.</summary>
    public string? SetHibernateOnWarp(int vesselIndex, string partInstanceId, bool on)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return "invalid vessel";
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || !IsHibernationPart(part.PartName))
            return "cannot hibernate";
        World.SetHibernateOnWarp(vesselIndex, WithFlag(entry.HibernateOnWarp, partInstanceId, on));
        return null;
    }

    private static IReadOnlyDictionary<string, bool>? WithFlag(
        IReadOnlyDictionary<string, bool>? existing, string partInstanceId, bool on)
    {
        var dict = existing is not null
            ? new Dictionary<string, bool>(existing, StringComparer.Ordinal)
            : new Dictionary<string, bool>(StringComparer.Ordinal);
        if (on)
            dict[partInstanceId] = true;
        else
            dict.Remove(partInstanceId);
        return dict.Count > 0 ? dict : null;
    }

    /// <summary>
    /// Readout for the part window and the harness (plan 197): the two flags, whether the part is hibernating now,
    /// its draw multiplier and what it draws now in EC/s. Null for a part that cannot hibernate.
    /// </summary>
    public HibernationStatus? GetHibernationStatus(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || part.PartName is null
            || !HibernationByPartName.TryGetValue(part.PartName, out var spec))
            return null;
        var asleep = Flagged(entry.HibernationStates, partInstanceId);
        var onWarp = Flagged(entry.HibernateOnWarp, partInstanceId);
        var now = IsHibernating(entry, part);
        var rate = _commandModulesByPartName is not null && _commandModulesByPartName.TryGetValue(part.PartName, out var cmd)
            ? cmd.EcRatePerSecond
            : 0.0;
        return new HibernationStatus(asleep, onWarp, now, spec.DrawMultiplier, now ? rate * spec.DrawMultiplier : rate);
    }
}
