// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// Pooled electrical charge state for a vessel.
/// Follows the pooled-buffer model (docs/003a): all EC tanks on the vessel are merged into
/// a single virtual battery with combined capacity. Individual tank amounts exist only on the
/// <see cref="ResourceInventory"/>; this struct tracks the pooled view that
/// <see cref="ElectricalSystem"/> drives.
/// </summary>
public readonly record struct EcState(
    /// <summary>Current pooled EC in the vessel (EC units).</summary>
    double Ec,
    /// <summary>Combined max EC across all battery tanks (EC units).</summary>
    double MaxEc);
