// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Tracks the inertial burn direction for an active manoeuvre (plan 035).
/// <para>
/// The node's local-frame components are converted to an inertial direction <b>once at burn
/// start</b> and never re-derived. Re-deriving against a moving orbital frame each tick would
/// rotate the target under the integration — this is the single most important invariant in 035.
/// </para>
/// <para>
/// Remaining Δv is tracked by the session via proportional scaling of the node's planned
/// components (the same mechanism the ghost orbit uses). This type only owns the inertial
/// direction, which the manoeuvre hold mode reads to point the vessel along the burn.
/// </para>
/// </summary>
public struct BurnExecution
{
    /// <summary>Threshold below which a node is considered flown and removed (m/s).</summary>
    public const double RemovalThresholdMetresPerSecond = 1.0;

    /// <summary>The inertial Δv direction at burn start (unit vector). Fixed for the duration.</summary>
    public Vec3 BurnDirection { get; private set; }

    /// <summary>True between <see cref="Begin"/> and <see cref="End"/>.</summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Begin tracking a burn. Converts the node's local-frame Δv to an inertial direction once.
    /// </summary>
    public void Begin(ManoeuvreNode node, OrbitalBasis basis)
    {
        var inertial = basis.ToInertial(
            node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial);
        var mag = inertial.Magnitude;
        BurnDirection = mag > 1e-12 ? inertial / mag : Vec3.Zero;
        IsActive = true;
    }

    /// <summary>Stop tracking.</summary>
    public void End() => IsActive = false;
}
