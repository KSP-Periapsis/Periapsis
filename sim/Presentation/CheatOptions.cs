// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1679: the debug window's cheats, as the original's debug menu offers them. They belong to the running session (not saved with the
/// game: the original keeps its cheats for the run only, [P] owner recollection) and cost nothing while all are off.
/// </summary>
public sealed class CheatOptions
{
    /// <summary>Every electric charge tank of every craft stays full.</summary>
    public bool UnlimitedElectricity { get; set; }

    /// <summary>Every propellant tank stays full: every resource except electric charge and the ones in <see cref="NotPropellant"/>.</summary>
    public bool UnlimitedPropellant { get; set; }

    /// <summary>Parts still heat up but are never destroyed by heat (part, heat loop and parachute canopy limits are ignored).</summary>
    public bool NoHeating { get; set; }

    /// <summary>True when a resource cheat is on (the step's refill runs only then).</summary>
    public bool AnyResource => UnlimitedElectricity || UnlimitedPropellant;

    /// <summary>Resources that are not propellant: mined cargo, the heat shield's ablator and the intake air (an environmental resource).</summary>
    public static readonly IReadOnlySet<string> NotPropellant = new HashSet<string>(System.StringComparer.Ordinal) { "Ore", "Ablator", "IntakeAir" };

    /// <summary>True when a tank of <paramref name="resourceName"/> is kept full by the cheats that are on.</summary>
    public bool Refills(string resourceName) =>
        string.Equals(resourceName, "ElectricCharge", System.StringComparison.Ordinal)
            ? UnlimitedElectricity
            : UnlimitedPropellant && !NotPropellant.Contains(resourceName);
}
