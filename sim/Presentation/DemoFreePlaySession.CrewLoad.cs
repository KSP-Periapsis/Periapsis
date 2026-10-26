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

    /// <summary>
    /// Plan 671: the g the flight HUD's g mode shows: <see cref="CrewGLoad"/> (the same proper acceleration), except that a craft resting on the ground feels the ground push back, so it reads its weight in g
    /// (1 g on the pad of the home body) when that is more than the load.
    /// </summary>
    public double GMeterG { get; private set; }

    /// <summary>Plan 671: the weight in g of a craft held on the ground when no force snapshot exists (a pad that is not simulated): the body's pull there; 0 otherwise.</summary>
    private double RestingWeightG()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex || PrimarySituation() != VesselSituation.Landed)
            return 0.0;
        var body = FindBody(World, World.Vessels[PrimaryVesselIndex].Vessel.DominantBodyId);
        if (PositionOf(PrimaryVesselIndex, body) is not { } state)
            return 0.0;
        var r = state.Position.Magnitude;
        return r > 1.0 ? body.Mu / (r * r) / CrewPortraitRules.StandardGravity : 0.0;
    }

    private void UpdateCrewLoad(VesselForceSnapshot? snapshot)
    {
        if (snapshot is not { } forces || PrimaryInventory is not { } inventory)
        {
            CrewGLoad = 0.0;
            GMeterG = RestingWeightG();
            return;
        }
        CrewGLoad = CrewPortraitRules.GLoad(forces, inventory.TotalMassKg);
        GMeterG = CrewGLoad;
        if (inventory.TotalMassKg > 1e-9 && PrimarySituation() == VesselSituation.Landed)
            GMeterG = System.Math.Max(CrewGLoad, forces.GravityForce.Magnitude / inventory.TotalMassKg / CrewPortraitRules.StandardGravity);
    }
}
