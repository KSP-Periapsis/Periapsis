// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    private PadRendezvous.Result? _padRendezvous;
    private int _padRendezvousTarget = -1;
    private long _padRendezvousTicks;

    /// <summary>The wall-clock gap between two recomputations of the pad rendezvous (a few Hz; the countdown itself is read from absolute times, so it stays smooth).</summary>
    private const long PadRendezvousRefreshMs = 250;

    /// <summary>
    /// Plan 738: the launch windows to the vessel target, or null unless the controlled vessel is landed and the target is a vessel in a closed orbit about the same body. Cached; refreshed about four times a
    /// second of wall-clock time and at once when the target changes.
    /// </summary>
    internal PadRendezvous.Result? PadRendezvousNow()
    {
        if (!IsLanded || TargetVesselIndex is not int index || index < 0 || index >= World.Vessels.Count || index == PrimaryVesselIndex
            || !TryGetPrimaryRelativeState(out var self, out var body) || World.Vessels[index].Vessel is not { } target
            || target.DominantBodyId != body.Id || body.RotationPeriod is not { } period || body.EquatorialRadius is not { } radius)
        {
            _padRendezvous = null;
            _padRendezvousTarget = -1;
            return null;
        }
        var now = Environment.TickCount64;
        if (_padRendezvousTarget == index && now - _padRendezvousTicks < PadRendezvousRefreshMs && _padRendezvous is { } cached
            && (cached.Best is not { } b || b.UniversalTime >= UniversalTime - 1.0))
            return cached;
        _padRendezvousTarget = index;
        _padRendezvousTicks = now;
        _padRendezvous = PadRendezvous.Compute(body.Mu, radius, period, self.Position, UniversalTime, target.Elements, PadRendezvous.DefaultsFor(body.Mu, radius, period));
        return _padRendezvous;
    }
}
