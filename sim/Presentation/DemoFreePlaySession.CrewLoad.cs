// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// Plan 352: the load the people aboard the controlled vessel feel, in g: thrust, drag and lift over the vessel's mass (<see cref="CrewPortraitRules.GLoad"/>), as of the last captured frame. Zero in
    /// free fall and with no vessel. Presentation only: the portraits' mood reads it.
    /// </summary>
    public double CrewGLoad { get; private set; }

    /// <summary>Plan 352: the controlled vessel's rate of turn, rad/s (zero when the kinematic path drives rotation).</summary>
    public double CrewSpinRate => AngularVelocity.Magnitude;

    private void UpdateCrewLoad(VesselForceSnapshot? snapshot)
    {
        if (snapshot is not { } forces || PrimaryInventory is not { } inventory)
        {
            CrewGLoad = 0.0;
            return;
        }
        CrewGLoad = CrewPortraitRules.GLoad(forces, inventory.TotalMassKg);
    }
}
