// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Presentation;

/// <summary>What the Transfer tool's Target row can do now (plan 870): the kind of target, its name, and why it cannot be planned to (null: it can).</summary>
public readonly record struct TransferTargetStatus(TargetKind Kind, string? Name, string? Refusal);

public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// Plan 870: whether the current target (a body or a vessel) can be the transfer's destination. Refused with a short reason: no target, the craft's own body, a body the planner cannot
    /// reach, a waypoint, a landed or open-orbit vessel, a vessel about another body, or a craft that is not in orbit.
    /// </summary>
    public TransferTargetStatus GetTransferTargetStatus()
    {
        var kind = TargetKind;
        var name = TargetName;
        if (kind == TargetKind.None)
            return new TransferTargetStatus(kind, null, "No target set");
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return new TransferTargetStatus(kind, name, "No vessel");
        var own = World.Vessels[PrimaryVesselIndex].Vessel;
        if (kind == TargetKind.Waypoint)
            return new TransferTargetStatus(kind, name, "A waypoint is not an orbit");
        if (kind == TargetKind.Body && TargetBodyId == own.DominantBodyId)
            return new TransferTargetStatus(kind, name, "Already in this body's orbit");
        if (IsLanded || IsCrashed)
            return new TransferTargetStatus(kind, name, "Not in orbit");
        if (kind == TargetKind.Body)
        {
            foreach (var body in GetEligibleHohmannTargets())
            {
                if (body.Id == TargetBodyId)
                    return new TransferTargetStatus(kind, name, null);
            }
            return new TransferTargetStatus(kind, name, "Cannot transfer to this body from here");
        }
        if (TargetVesselIndex is not int index || index < 0 || index >= World.Vessels.Count || index == PrimaryVesselIndex)
            return new TransferTargetStatus(kind, name, "No target set");
        var entry = World.Vessels[index];
        if (entry.LandedBodyFixed is not null)
            return new TransferTargetStatus(kind, name, "Target is landed");
        if (entry.Vessel.DominantBodyId != own.DominantBodyId)
            return new TransferTargetStatus(kind, name, "Target orbits " + BodyNameOf(entry.Vessel.DominantBodyId));
        if (entry.Vessel.Elements.Eccentricity >= 1.0 || entry.Vessel.Elements.SemiMajorAxis <= 0.0)
            return new TransferTargetStatus(kind, name, "Target is not in a closed orbit");
        return new TransferTargetStatus(kind, name, null);
    }

    /// <summary>
    /// Plan 1191 <c>[H]</c> (the original has no such tool): the Transfer tool's option "wait for an in-plane window". Off (the default) plans the first window the phase angle gives, the plane difference
    /// reported; on waits for the window at which the target crosses the craft's orbit plane at arrival, so no plane change is needed, at the price of a longer wait.
    /// </summary>
    public bool TransferWaitsForInPlaneWindow { get; set; }

    /// <summary>Takes the departure node of the last planned transfer out of the manoeuvre plan (so the other option's plan can replace it). True when a node went.</summary>
    public bool ClearPlannedTransfer()
    {
        if (LastHohmannPlan is not { } plan || PlannedTransferDepartureUt is null)
            return false;
        var index = ManoeuvrePlan.IndexOfNode(plan.Node1);
        if (index < 0)
            return false;
        ManoeuvrePlan.SelectIndex(index);
        ManoeuvrePlan.RemoveSelected();
        return true;
    }

    private string BodyNameOf(int bodyId)
    {
        foreach (var body in World.Bodies)
        {
            if (body.Id == bodyId)
                return DebugBodyName(body);
        }
        return "another body";
    }

    /// <summary>
    /// Plan 870: plans the transfer to the current target and adds its departure burn to the manoeuvre plan: a body through <see cref="TryPlanHohmannTo"/>, a vessel through
    /// <see cref="HohmannPlanner.TryPlanToOrbit"/> (no plane change, no intercept search). False with the reason otherwise.
    /// </summary>
    public bool TryPlanToTarget(out string? failureReason, out double waitTime, out double totalDeltaV)
    {
        waitTime = 0;
        totalDeltaV = 0;
        var status = GetTransferTargetStatus();
        if (status.Refusal is { } refusal)
        {
            failureReason = refusal;
            return false;
        }
        if (status.Kind == TargetKind.Body && TargetBodyId is int bodyId)
            return TryPlanHohmannTo(bodyId, out failureReason, out waitTime, out totalDeltaV);
        var vessel = World.Vessels[PrimaryVesselIndex].Vessel;
        var target = World.Vessels[TargetVesselIndex!.Value].Vessel;
        if (!HohmannPlanner.TryPlanToOrbit(vessel, World.Bodies, target.Elements, out var result, out failureReason))
            return false;
        return AddPlannedTransfer(result!.Value, vessel, out failureReason, out waitTime, out totalDeltaV);
    }
}
