// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Presentation;

/// <summary>What the landing aids of plan 386 know now: where the paths come down, and the suicide burn.</summary>
/// <param name="Current">Where the vessel's present path meets a surface (an airless body), or null.</param>
/// <param name="Nodes">Per manoeuvre node, where the path after its burn meets a surface (an airless body), or null; empty without a plan.</param>
/// <param name="Burn">When a full-thrust burn must start to stop over <paramref name="Current"/>, or null (no landing on this body, no thrust).</param>
/// <param name="UniversalTime">The time these were computed for.</param>
public sealed record LandingAidsState(LandingSpot? Current, IReadOnlyList<LandingSpot?> Nodes, SuicideBurnTiming? Burn, double UniversalTime)
{
    /// <summary>Nothing predicted.</summary>
    public static LandingAidsState None { get; } = new(null, Array.Empty<LandingSpot?>(), null, 0.0);
}

public sealed partial class DemoFreePlaySession
{
    /// <summary>Fewest real seconds between two recomputations of the landing aids (the work is a few thousand Kepler steps).</summary>
    public const double LandingAidsMinRealSeconds = 0.4;

    /// <summary>Plan 435: true while a manoeuvre handle is held (the panel sets it); the planned-orbit searches wait for the release.</summary>
    public bool ManoeuvreDragActive { get; set; }

    private LandingAidsState _landingAids = LandingAidsState.None;
    private long _landingAidsStamp;
    private int _landingAidsPlanHash;
    private double _landingAidsUt = double.NaN;
    private bool _landingAidsHavePlan;

    /// <summary>
    /// Plan 386: the predicted landings of the vessel's present path and of the path after each manoeuvre node, on bodies without an atmosphere only (a body with air hides them),
    /// and the suicide burn for the present path. Cached; recomputed at most every <see cref="LandingAidsMinRealSeconds"/> of real time and at once when the plan changes.
    /// Nothing for a vessel on the ground.
    /// </summary>
    public LandingAidsState LandingAids
    {
        get
        {
            // Plan 435: a handle held down changes the plan every frame; the prediction (a terrain walk of every path) waits for the release.
            if (ManoeuvreDragActive && _landingAidsStamp != 0)
                return _landingAids;
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            var plan = ManoeuvrePlan;
            var planHash = plan is { Count: > 0 } ? OrbitLines.ComputePlanHash(plan) : 0;
            var elapsed = (now - _landingAidsStamp) / (double)System.Diagnostics.Stopwatch.Frequency;
            var planChanged = planHash != _landingAidsPlanHash || (plan is { Count: > 0 }) != _landingAidsHavePlan;
            if (_landingAidsStamp != 0 && !planChanged && (elapsed < LandingAidsMinRealSeconds || UniversalTime == _landingAidsUt))
                return _landingAids;
            _landingAidsStamp = now;
            _landingAidsPlanHash = planHash;
            _landingAidsHavePlan = plan is { Count: > 0 };
            _landingAidsUt = UniversalTime;
            _landingAids = ComputeLandingAids();
            return _landingAids;
        }
    }

    /// <summary>Plan 436: Auto takes the surface frame when the path comes down on this body within this many seconds, whatever the altitude rule says.</summary>
    public const double LandingViewEnterSeconds = 240.0;

    /// <summary>Plan 436: and keeps it until the landing is further off than this (hysteresis, so the frame does not flicker).</summary>
    public const double LandingViewLeaveSeconds = 360.0;

    private bool _landingViewLatched;

    /// <summary>
    /// Plan 436 (owner rule): true while the vessel is on a landing trajectory (the plan 386 prediction of its present path meets this airless body)
    /// and low enough (reads the last <see cref="LandingAids"/> the HUD computed, never computing one itself, so it cannot freeze a stale prediction in the throttled cache): under the surface-frame ceiling or within <see cref="LandingViewEnterSeconds"/> of impact. Latched with <see cref="LandingViewLeaveSeconds"/>.
    /// </summary>
    private bool AutoLandingView()
    {
        if (IsLanded || IsCrashed || !TryGetPrimaryRelativeState(out var state, out var body)
            || _landingAids.Current is not { InPatch: false } spot || spot.BodyId != body.Id)
        {
            _landingViewLatched = false;
            return false;
        }
        var seconds = spot.UniversalTime - UniversalTime;
        var altitude = body.EquatorialRadius is double radius ? state.Position.Magnitude - radius : double.MaxValue;
        var ceiling = SpaceBoundary.SurfaceFrameCeilingMetres(body);
        _landingViewLatched = _landingViewLatched
            ? seconds <= LandingViewLeaveSeconds || altitude <= ceiling
            : seconds <= LandingViewEnterSeconds || altitude <= ceiling;
        return _landingViewLatched;
    }

    private LandingAidsState ComputeLandingAids()
    {
        if (IsLanded || IsCrashed || IsSplashed || World.Vessels.Count <= PrimaryVesselIndex || !TryGetPrimaryRelativeState(out var state, out var body))
            return LandingAidsState.None;
        if (state.Velocity.SqrMagnitude <= 0 || state.Position.SqrMagnitude <= 0 || body.Mu <= 0)
            return LandingAidsState.None;

        var ut = UniversalTime;
        OrbitalElements elements;
        try
        {
            elements = TwoBody.ElementsFromState(body.Mu, state, ut, body.Id);
        }
        catch (ArgumentException)
        {
            return LandingAidsState.None;
        }
        var live = new RailsVessel(body.Id, elements, ut);
        var bodies = World.Bodies;

        LandingSpot? current = null;
        try
        {
            current = LandingPrediction.Predict(live, bodies, World.BodyPositions, World.BodyVelocities, ElevationSampler, ut);
        }
        catch (ArgumentException)
        {
        }
        current = AirlessOnly(current);

        var nodes = new List<LandingSpot?>();
        var plan = ManoeuvrePlan;
        if (plan is { Count: > 0 })
        {
            IReadOnlyList<RailsVessel>? chain = null;
            try
            {
                chain = plan.GetChainedStates(live, bodies, World.BodyPositions, World.BodyVelocities, PinnedBurnPlannedState); // plan 710: as planned while the first node is burned
            }
            catch (ArgumentException)
            {
            }
            for (var i = 0; i < plan.Count; i++)
            {
                LandingSpot? spot = null;
                if (chain is not null && i + 1 < chain.Count)
                {
                    var after = chain[i + 1];
                    var end = i + 1 < plan.Count ? plan.Nodes[i + 1].UniversalTime : double.PositiveInfinity;
                    try
                    {
                        spot = AirlessOnly(LandingPrediction.Predict(after, bodies, World.BodyPositions, World.BodyVelocities, ElevationSampler, after.UniversalTime, end));
                    }
                    catch (ArgumentException)
                    {
                    }
                }
                nodes.Add(spot);
            }
        }

        SuicideBurnTiming? burn = null;
        if (current is { InPatch: false } spotNow && spotNow.BodyId == body.Id && PrimaryInventory is { } inventory && inventory.TotalMassKg > 0 && !AreEnginesStarved)
        {
            var thrust = ThrustAtRadiusNewtons(body.Id, state.Position.Magnitude);
            if (thrust > 0)
                burn = LandingPrediction.SuicideBurn(body, elements, ut, spotNow, thrust, inventory.TotalMassKg);
        }
        return new LandingAidsState(current, nodes, burn, ut);
    }

    /// <summary>The spot when its body has no atmosphere (a body with air shows no landing aids), else null.</summary>
    private LandingSpot? AirlessOnly(LandingSpot? spot)
    {
        if (spot is not { } s)
            return null;
        foreach (var candidate in World.Bodies)
        {
            if (candidate.Id == s.BodyId)
                return LandingPrediction.HasAtmosphere(candidate) ? null : spot;
        }
        return null;
    }

    /// <summary>
    /// Plan 386: where a landing spot is now, in the inertial frame centred on its body (the ground point turns with the body, so it sits where the surface point is at the current
    /// time, which is where the map's globe has it).
    /// </summary>
    public Vec3 LandingSpotInertialRelative(LandingSpot spot)
    {
        foreach (var body in World.Bodies)
        {
            if (body.Id == spot.BodyId)
                return Periapsis.Sim.Frames.BodyFixedFrame.ToInertial(spot.BodyFixed, body.RotationAngleAt(UniversalTime));
        }
        return spot.BodyFixed;
    }
}
