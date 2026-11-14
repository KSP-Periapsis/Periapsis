// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 1658: the coasting path already passes near the planned-to body before any fresh window: how far, and when.</summary>
public readonly record struct TransferCorrectionOffer(int TargetBodyId, double ApproachUt, double DistanceMetres);

public sealed partial class DemoFreePlaySession
{
    /// <summary>How often (wall clock, ms) the Transfer tool's near-miss check runs again for the same body: it is a scan of the coming half orbit, not per-frame work.</summary>
    public const long CorrectionOfferRefreshWallMilliseconds = 500;

    /// <summary>
    /// Plan 1658 <c>[H]</c> (the original has no such tool): when the path already nears the target, plan a correction burn rather than a fresh transfer. On by default; the Transfer tool shows the
    /// option only while <see cref="TransferCorrectionOfferFor"/> has an offer, and off plans the fresh transfer as before.
    /// </summary>
    public bool TransferPrefersCorrection { get; set; } = true;

    /// <summary>True when the last plan the Transfer tool added was a correction (<see cref="LastCorrectionPlan"/>), not a fresh transfer.</summary>
    public bool LastPlanWasCorrection { get; private set; }

    /// <summary>The last correction planned, or null.</summary>
    public CorrectionPlan? LastCorrectionPlan { get; private set; }

    private TransferCorrectionOffer? _correctionOffer;
    private (int? Body, int Vessel) _correctionOfferKey;
    private long _correctionOfferWallMs = long.MinValue;

    /// <summary>
    /// The near miss of the craft's coasting path to <paramref name="bodyId"/> that a correction can fix (<see cref="TransferCorrection.Offers"/>), or null. Kept for
    /// <see cref="CorrectionOfferRefreshWallMilliseconds"/> per body, so a panel may ask every frame.
    /// </summary>
    public TransferCorrectionOffer? TransferCorrectionOfferFor(int? bodyId)
    {
        var key = (bodyId, PrimaryVesselIndex);
        var wall = Environment.TickCount64;
        if (key == _correctionOfferKey && wall - _correctionOfferWallMs < CorrectionOfferRefreshWallMilliseconds)
            return _correctionOffer;
        _correctionOfferKey = key;
        _correctionOfferWallMs = wall;
        _correctionOffer = FindCorrectionOffer(bodyId);
        return _correctionOffer;
    }

    private TransferCorrectionOffer? FindCorrectionOffer(int? bodyId)
    {
        if (bodyId is not int id || IsLanded || IsCrashed || PrimaryRailsNow() is not { } vessel)
            return null;
        Bodies.BodyRecord? target = null;
        foreach (var b in World.Bodies)
        {
            if (b.Id == id)
                target = b;
        }
        if (target is null || !TransferCorrection.TryFindApproach(vessel, World.Bodies, id, UniversalTime, out var approach))
            return null;
        if (!TransferCorrection.Offers(approach, target.Value, UniversalTime))
            return null;
        return new TransferCorrectionOffer(id, approach.UniversalTime, approach.DistanceMetres);
    }

    /// <summary>
    /// Plan 1658: the Transfer tool's plan for <paramref name="bodyId"/>. With <see cref="TransferPrefersCorrection"/> on and a near miss offered, the fresh transfer is planned too (not added) and,
    /// unless its departure comes before the near miss, the correction burn is added instead. Otherwise the fresh transfer, as <see cref="TryPlanHohmannTo"/>.
    /// </summary>
    public bool TryPlanTransferOrCorrection(int bodyId, out string? failureReason, out double waitTime, out double totalDeltaV)
    {
        LastPlanWasCorrection = false;
        if (TransferPrefersCorrection && World.Vessels.Count > PrimaryVesselIndex && TransferCorrectionOfferFor(bodyId) is { } offer)
        {
            var vessel = PrimaryRailsNow() ?? World.Vessels[PrimaryVesselIndex].Vessel;
            var freshFirst = HohmannPlanner.TryPlanToBody(vessel, World.Bodies, bodyId, out var fresh, out _, TransferWaitsForInPlaneWindow, TransferAsap)
                && fresh is { } f && f.Node1.UniversalTime < offer.ApproachUt;
            if (!freshFirst && TryPlanCorrection(vessel, offer, out failureReason, out waitTime, out totalDeltaV))
                return true;
        }
        return TryPlanHohmannTo(bodyId, out failureReason, out waitTime, out totalDeltaV);
    }

    private bool TryPlanCorrection(RailsVessel vessel, TransferCorrectionOffer offer, out string? failureReason, out double waitTime, out double totalDeltaV)
    {
        waitTime = 0;
        totalDeltaV = 0;
        var approach = new CorrectionApproach(offer.ApproachUt, offer.DistanceMetres);
        if (!TransferCorrection.TrySolve(vessel, World.Bodies, offer.TargetBodyId, UniversalTime, approach, out var plan) || plan.PredictedPeriapsisMetres is null)
        {
            failureReason = "No correction reaches an encounter";
            return false;
        }
        var node = plan.Node;
        if (!ManoeuvrePlan.TryAddNode(node.UniversalTime, node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial, vessel.UniversalTime, vessel.Elements, out failureReason))
            return false;
        var index = ManoeuvrePlan.IndexOfNode(node);
        if (index >= 0)
            ManoeuvrePlan.SelectIndex(index);
        waitTime = node.UniversalTime - UniversalTime;
        totalDeltaV = plan.DeltaVMetresPerSecond;
        PlannedTransferDepartureUt = node.UniversalTime;
        // The panel's closest-approach line and ClearPlannedTransfer read the last plan; the correction's second node and transfer are not used.
        LastHohmannPlan = new HohmannPlanToBodyResult(node, default, default, waitTime, offer.TargetBodyId, 0.0, plan.PredictedPeriapsisMetres);
        LastCorrectionPlan = plan;
        LastPlanWasCorrection = true;
        return true;
    }
}
