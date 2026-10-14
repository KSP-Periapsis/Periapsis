// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// EC tank flow modes for pooled-buffer electrical systems.
/// <see cref="PoolOnly"/> (default): tank contents are accessible only through
/// <see cref="ElectricalSystem"/>'s pooled model — no direct <see cref="ResourceInventory.Drain"/>
/// for EC outside the electrical engine.
/// <see cref="AllVessel"/>: participates in the normal propellant drain path in addition to
/// the electrical system (e.g. for decoupling or staging bookkeeping).
/// <see cref="NoFlow"/>: participates in neither — the tank is inert from both perspectives.
/// </summary>
public enum EcFlowMode
{
    /// <summary>Pooled-buffer EC tank. Drainable only through <see cref="ElectricalSystem"/>.</summary>
    PoolOnly,

    /// <summary>Full propellant participation (drain + pool).</summary>
    AllVessel,

    /// <summary>Inert: not drainable, not poolable.</summary>
    NoFlow,
}
