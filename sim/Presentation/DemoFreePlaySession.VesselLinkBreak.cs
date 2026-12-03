// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// Plan 2126: the force a link holds in this tick is the impulse its solve applied divided by the tick; a link whose force exceeds its break force
    /// breaks (true: the caller removes it). A rope that is slack applies none.
    /// </summary>
    private static bool NoteLinkForce(VesselLink link, double impulse, double deltaTime)
    {
        if (deltaTime <= 0 || impulse <= 0)
            return false;
        var force = impulse / deltaTime;
        if (force > link.PeakForceNewtons)
            link.PeakForceNewtons = force;
        if (force <= link.BreakForceNewtons)
            return false;
        link.BrokenAtNewtons = force;
        return true;
    }

    /// <summary>Plan 2126: the force (N) each broken link broke at, by handle, until it is unlinked.</summary>
    private readonly Dictionary<int, double> _brokenLinkForces = new();

    int? IExternalVesselLinks.Link(string vesselKeyA, string vesselKeyB, TetherKind kind, double restLength, string? partIdA, string? partIdB,
        (double X, double Y, double Z) offsetA, (double X, double Y, double Z) offsetB, double breakForceNewtons)
    {
        var handle = ((IExternalVesselLinks)this).Link(vesselKeyA, vesselKeyB, kind, restLength, partIdA, partIdB, offsetA, offsetB);
        if (handle is { } h && _linkHandles.TryGetValue(h, out var link) && breakForceNewtons > 0)
            link.BreakForceNewtons = breakForceNewtons;
        return handle;
    }

    bool IExternalVesselLinks.IsHeld(int handle)
    {
        if (!_linkHandles.TryGetValue(handle, out var link))
            return false;
        if (_vesselLinks.Contains(link))
            return true;
        if (link.BrokenAtNewtons > 0)
            _brokenLinkForces[handle] = link.BrokenAtNewtons;
        return false;
    }

    double IExternalVesselLinks.BrokenForce(int handle) => _brokenLinkForces.TryGetValue(handle, out var force) ? force : 0.0;
}
