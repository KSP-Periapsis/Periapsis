// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Sim.World;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2118: a mod decouples a part (<c>Part.decouple</c>, <c>Part.Undock</c>: a Kerbal Attachment System winch lets the hook on its node go). The stand-in
/// subtree moves to a stand-in vessel of its own at once (the mod goes on and reads <c>part.vessel</c>), under a provisional key; the flight splits its own
/// vessel the same way at the start of its next external step (<see cref="TakeDecoupleRequests"/>) and tells the key of the piece (<see cref="ConfirmDecouple"/>),
/// which the provisional vessel is renamed to. The parts stay the same objects throughout: a mod's joint is anchored to them. Generic (ADR-019).
/// </summary>
public sealed partial class NativeModuleProvider
{
    private readonly List<ExternalDecoupleRequest> _decoupleRequests = new();
    private int _decoupledVessels;

    /// <summary>Plan 2118: sets the engine seam (called when the flight supplies its vessel links, with the joint seam).</summary>
    private void HookDecoupling()
    {
        Part.PeriapsisDecoupled = OnPartDecoupled;
        Part.PeriapsisCoupled = OnPartCoupled; // plan 2120
        HookHelmet();
        Part.PeriapsisFlightPartCount = v => v.parts.Select(p => _linkParts.TryGetValue(p, out var id) ? id.Vessel : null).FirstOrDefault(k => k != null) is { } key
            && _flightPartCounts.TryGetValue(key, out var n) ? n : v.parts.Count; // plan 2123
    }

    private readonly Dictionary<string, int> _flightPartCounts = new();

    private readonly List<ExternalCoupleRequest> _coupleRequests = new();

    /// <summary>
    /// Plan 2120: a part came back onto its parent (<see cref="Part.Couple"/>): the inverse of <see cref="OnPartDecoupled"/>. The part and everything below
    /// it leave the stand-in vessel they were in for the parent's, the registries follow, and the flight is asked to merge its piece into the parent's vessel.
    /// </summary>
    private void OnPartCoupled(Part cut, Vessel from)
    {
        if (_world is not { } world || cut.parent == null || from == null || cut.parent.vessel is not { } host || host == from
            || !_linkParts.TryGetValue(cut, out var pieceId) || !_linkParts.TryGetValue(cut.parent, out var hostId) || pieceId.Vessel == hostId.Vessel)
            return;
        var subtree = new List<Part>();
        CollectSubtree(cut, subtree);
        var moved = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in subtree)
        {
            if (!_linkParts.TryGetValue(part, out var id) || id.Vessel != pieceId.Vessel)
                continue;
            moved.Add(id.PartId);
            from.parts.Remove(part);
            from.PeriapsisLeaveCrossfeed(part);
            if (part.protoPartSnapshot is { } snapshot)
            {
                from.protoVessel.protoPartSnapshots.Remove(snapshot);
                snapshot.pVesselRef = host.protoVessel;
                host.protoVessel.protoPartSnapshots.Add(snapshot);
            }
            host.parts.Add(part);
            part.vessel = host;
            part.crossfeedPartSet = host.PeriapsisJoinCrossfeed(part);
            part.transform.SetParent(host.transform, true);
        }
        MoveRegistry(pieceId.Vessel, hostId.Vessel, moved);
        from.PeriapsisRefreshRoot();
        host.PeriapsisRefreshRoot();
        _modifiedVessels.Add(host);
        _coupleRequests.Add(new ExternalCoupleRequest(pieceId.Vessel, hostId.Vessel, moved.ToList(),
            // Plan 2123: a part joined to a part it did not come off couples two vessels: the flight puts them together where they stand (no part ids: back where it hung).
            cut.PeriapsisFormerParent == cut.parent ? null : pieceId.PartId, cut.PeriapsisFormerParent == cut.parent ? null : hostId.PartId));
    }

    /// <inheritdoc />
    public IReadOnlyList<ExternalCoupleRequest> TakeCoupleRequests()
    {
        if (_coupleRequests.Count == 0)
            return Array.Empty<ExternalCoupleRequest>();
        var taken = _coupleRequests.ToList();
        _coupleRequests.Clear();
        return taken;
    }

    /// <inheritdoc />
    public void ConfirmCouple(ExternalCoupleRequest request, bool merged)
    {
        if (merged)
            _world?.ForgetVessel(request.PieceKey); // the piece's stand-in vessel is empty now and the flight no longer has the vessel
    }

    private void OnPartDecoupled(Part cut, Vessel left)
    {
        if (_world is not { } world || !_linkParts.TryGetValue(cut, out var origin))
            return;
        var subtree = new List<Part>();
        CollectSubtree(cut, subtree);
        var key = "#decoupled-" + (++_decoupledVessels).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var vessel = world.VesselFor(key, left?.vesselName ?? "");
        var moved = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in subtree)
        {
            if (!_linkParts.TryGetValue(part, out var id) || id.Vessel != origin.Vessel)
                continue;
            moved.Add(id.PartId);
            if (left != null)
            {
                left.parts.Remove(part);
                left.PeriapsisLeaveCrossfeed(part);
                if (part.protoPartSnapshot is { } snapshot)
                {
                    left.protoVessel.protoPartSnapshots.Remove(snapshot);
                    snapshot.pVesselRef = vessel.protoVessel;
                    vessel.protoVessel.protoPartSnapshots.Add(snapshot);
                }
            }
            vessel.parts.Add(part);
            part.vessel = vessel;
            part.crossfeedPartSet = vessel.PeriapsisJoinCrossfeed(part);
            part.transform.SetParent(vessel.transform, true);
        }
        MoveRegistry(origin.Vessel, key, moved);
        if (left != null)
        {
            PartLinkPruner.Prune(left.parts);
            left.PeriapsisRefreshRoot();
            _modifiedVessels.Add(left);
        }
        vessel.PeriapsisRefreshRoot();
        _modifiedVessels.Add(vessel);
        var cutId = _linkParts[cut].PartId;
        _decoupleRequests.Add(new ExternalDecoupleRequest(origin.Vessel, cutId, key, moved.ToList()));
    }

    private static void CollectSubtree(Part part, List<Part> into)
    {
        into.Add(part);
        foreach (var child in part.children)
            CollectSubtree(child, into);
    }

    /// <summary>The flight parts of <paramref name="oldKey"/> named in <paramref name="partIds"/> (all of them when null) are the parts of <paramref name="newKey"/> from now on.</summary>
    private void MoveRegistry(string oldKey, string newKey, ISet<string>? partIds)
    {
        foreach (var entry in _flightParts.Where(e => e.Key.Vessel == oldKey && (partIds is null || partIds.Contains(e.Key.Part))).ToList())
        {
            _flightParts.Remove(entry.Key);
            _flightParts[(newKey, entry.Key.Part)] = (entry.Value.Part, entry.Value.Request with { VesselKey = newKey });
            RegisterLinkPart(entry.Value.Part, newKey, entry.Key.Part);
            ModelObjectVisibility.Register(entry.Value.Part, newKey, entry.Key.Part);
        }
        foreach (var part in _parts)
            if (part.VesselKey == oldKey && (partIds is null || partIds.Contains(part.PartId)))
                part.VesselKey = newKey;
        foreach (var entry in _bareParts.Where(e => e.Key.Vessel == oldKey && (partIds is null || partIds.Contains(e.Key.Part))).ToList())
        {
            _bareParts.Remove(entry.Key);
            _bareParts[(newKey, entry.Key.Part)] = entry.Value;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<ExternalDecoupleRequest> TakeDecoupleRequests()
    {
        if (_decoupleRequests.Count == 0)
            return Array.Empty<ExternalDecoupleRequest>();
        var taken = _decoupleRequests.ToList();
        _decoupleRequests.Clear();
        return taken;
    }

    /// <inheritdoc />
    public void ConfirmDecouple(string provisionalKey, string? vesselKey)
    {
        if (vesselKey is null || vesselKey == provisionalKey)
            return;
        MoveRegistry(provisionalKey, vesselKey, null);
        _world?.RenameVessel(provisionalKey, vesselKey);
    }
}
