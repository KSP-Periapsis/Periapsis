// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// The transfer planner's course correction (plan 1658): a craft on the star's orbit whose coasting path misses the innermost planet by a few hundred thousand km some
/// days ahead is offered a small burn that turns the near miss into an encounter, instead of a fresh transfer at the next window.
/// </summary>
public class TransferCorrectionTests
{
    private readonly ITestOutputHelper _output;

    public TransferCorrectionTests(ITestOutputHelper output) => _output = output;

    private const int StarId = 1;
    private const int HomeId = 2;
    private const int InnerId = 3;
    private const double StarMu = 1.1723328e18;
    private const double Day = 86_400.0;

    private static OrbitalElements About(double a, double e, double meanAnomaly, int body) => new(a, e, 0.0, 0.0, 0.0, meanAnomaly, 0.0, body);

    // The same small system as the interplanetary transfer tests: the inner planet's sphere is 9,600 km.
    private static BodyRecord[] SmallSystem() =>
    [
        new BodyRecord(StarId, StarMu, 1e15, null, 2.6e8),
        new BodyRecord(HomeId, 3.5316e12, 8.4e7, StarId, 6.0e5, new BodyEphemeris(About(1.36e10, 0.0, 1.0, StarId))),
        new BodyRecord(InnerId, 1.6e11, 9.6e6, StarId, 2.5e5, new BodyEphemeris(About(5.26e9, 0.0, 2.5, StarId))),
    ];

    /// <summary>
    /// The owner's case: an inward transfer from the home orbit whose periapsis passes <paramref name="missMetres"/> outside the planet's position at <paramref name="approachUt"/>
    /// (along the planet's own motion, so the miss is across the track). Out of plane by <paramref name="outOfPlaneMetres"/> as well.
    /// </summary>
    private static RailsVessel NearMiss(BodyRecord[] bodies, double approachUt, double missMetres, double outOfPlaneMetres = 0.0)
    {
        var inner = bodies[2];
        var planet = TwoBody.StateFromElements(StarMu, inner.Ephemeris!.Value.Elements, approachUt);
        var up = planet.Position.Normalized;
        var position = planet.Position + up * missMetres + new Vec3(0, 0, outOfPlaneMetres);
        var rp = position.Magnitude;
        const double ra = 1.36e10;
        var vp = System.Math.Sqrt(StarMu * 2.0 * ra / (rp * (ra + rp)));
        var state = new StateVector(position, planet.Velocity.Normalized * vp);
        var elements = TwoBody.ElementsFromState(StarMu, state, approachUt, StarId);
        return new RailsVessel(StarId, elements, 0.0, "Near miss");
    }

    [Fact]
    public void The_near_miss_is_found_where_it_is_and_offered()
    {
        var bodies = SmallSystem();
        var craft = NearMiss(bodies, 16 * Day, 1.86e8);
        Assert.True(TransferCorrection.TryFindApproach(craft, bodies, InnerId, 0.0, out var approach));
        _output.WriteLine($"approach {approach.DistanceMetres / 1000:F0} km at {approach.UniversalTime / Day:F2} d; offer radius {TransferCorrection.OfferRadius(bodies[2]) / 1000:F0} km");
        Assert.InRange(approach.DistanceMetres, 1.80e8, 1.87e8);
        Assert.InRange(approach.UniversalTime, 15.5 * Day, 16.5 * Day);
        Assert.True(TransferCorrection.Offers(approach, bodies[2], 0.0));
        Assert.True(TransferCorrection.Offers(approach, bodies[2], 0.0, nextWindowDepartureUt: 350 * Day));
    }

    [Fact]
    public void No_correction_when_the_miss_is_wide_or_a_window_comes_first_or_the_approach_is_now()
    {
        var bodies = SmallSystem();
        var target = bodies[2];
        // 5 percent of the 5.26e9 m orbit is 2.63e8 m.
        Assert.Equal(0.05 * 5.26e9, TransferCorrection.OfferRadius(target), 1.0);
        Assert.False(TransferCorrection.Offers(new CorrectionApproach(16 * Day, 3.0e8), target, 0.0));
        Assert.False(TransferCorrection.Offers(new CorrectionApproach(16 * Day, 1.86e8), target, 0.0, nextWindowDepartureUt: 10 * Day));
        Assert.False(TransferCorrection.Offers(new CorrectionApproach(100.0, 1.86e8), target, 0.0));
        // A moon's sphere is a large share of its orbit: twice the sphere counts there.
        var moon = new BodyRecord(9, 6.5e10, 2.43e6, HomeId, 2.0e5, new BodyEphemeris(About(1.2e7, 0.0, 0.0, HomeId)));
        Assert.Equal(2 * 2.43e6, TransferCorrection.OfferRadius(moon), 1.0);
        // The craft must orbit the target's parent.
        var parked = new RailsVessel(HomeId, new OrbitalElements(750_000.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, HomeId), 0.0);
        Assert.False(TransferCorrection.TryFindApproach(parked, bodies, InnerId, 0.0, out _));
    }

    [Theory]
    [InlineData(1.86e8, 0.0)]
    [InlineData(6.1e7, 0.0)]
    [InlineData(1.86e8, 2.0e7)]
    [InlineData(-1.5e8, 0.0)]
    public void The_correction_reaches_an_encounter_inside_the_sphere(double miss, double outOfPlane)
    {
        var bodies = SmallSystem();
        var target = bodies[2];
        var craft = NearMiss(bodies, 16 * Day, miss, outOfPlane);
        Assert.True(TransferCorrection.TryFindApproach(craft, bodies, InnerId, 0.0, out var approach));
        var sw = Stopwatch.StartNew();
        Assert.True(TransferCorrection.TrySolve(craft, bodies, InnerId, 0.0, approach, out var plan));
        var ms = sw.Elapsed.TotalMilliseconds;
        var n = plan.Node;
        _output.WriteLine($"miss {approach.DistanceMetres / 1000:F0} km in {approach.UniversalTime / Day:F1} d: burn at {n.UniversalTime / Day:F2} d ({plan.BurnShareOfCoast:P0} of the coast), "
            + $"dv {plan.DeltaVMetresPerSecond:F1} m/s (pro {n.DeltaVPrograde:F1}, nrm {n.DeltaVNormal:F1}, rad {n.DeltaVRadial:F1}), periapsis {plan.PredictedPeriapsisMetres / 1000:F0} km "
            + $"(aim {plan.AimPeriapsisMetres / 1000:F0} km, sphere {target.SphereOfInfluenceRadius / 1000:F0} km), solved in {ms:F0} ms");
        Assert.NotNull(plan.PredictedPeriapsisMetres);
        Assert.True(plan.PredictedPeriapsisMetres < target.SphereOfInfluenceRadius);
        // The chosen periapsis (plan 1590's wanted height above the surface), as the map draws it.
        Assert.True(SafeEncounter.InBand(target, plan.PredictedPeriapsisMetres!.Value), $"periapsis {plan.PredictedPeriapsisMetres:F0} m outside the safe band");
        Assert.InRange(n.UniversalTime, HohmannPlanner.MinimumDepartureLeadSeconds, approach.UniversalTime);
        var magnitude = System.Math.Sqrt(n.DeltaVPrograde * n.DeltaVPrograde + n.DeltaVNormal * n.DeltaVNormal + n.DeltaVRadial * n.DeltaVRadial);
        Assert.True(System.Math.Abs(magnitude - plan.DeltaVMetresPerSecond) < 1e-6 * System.Math.Max(1.0, magnitude));
        // Cheap against any fresh transfer (thousands of m/s from an orbit about the star).
        Assert.True(plan.DeltaVMetresPerSecond < 600.0, $"dv {plan.DeltaVMetresPerSecond:F1} m/s");
    }

    [Fact]
    public void The_burn_goes_where_it_costs_least_of_the_places_tried()
    {
        var bodies = SmallSystem();
        var target = bodies[2];
        var craft = NearMiss(bodies, 16 * Day, 1.86e8);
        Assert.True(TransferCorrection.TryFindApproach(craft, bodies, InnerId, 0.0, out var approach));
        Assert.True(TransferCorrection.TrySolve(craft, bodies, InnerId, 0.0, approach, out var plan));
        Assert.True(TransferCorrection.TryArrivalSpeed(StarMu, craft.Elements, target.Ephemeris!.Value.Elements, approach.UniversalTime, out var vInf));
        var offset = SafeEncounter.StartOffset(target, vInf);
        _output.WriteLine($"chosen: {plan.BurnShareOfCoast:P0} of the coast, {plan.DeltaVMetresPerSecond:F1} m/s; arrival speed {vInf:F0} m/s, start offset {offset / 1000:F0} km");
        foreach (var share in TransferCorrection.BurnShares)
        {
            var tb = share * approach.UniversalTime;
            Assert.True(TransferCorrection.TrySolveAt(StarMu, craft.Elements, target.Ephemeris!.Value.Elements, offset, tb, approach.UniversalTime, out var dv));
            _output.WriteLine($"burn at {share:P0} of the coast ({tb / Day:F1} d): {dv.Magnitude:F1} m/s");
            // The refined offset differs from the start offset by a few hundred km of a 186,000 km miss: within 2 percent.
            Assert.True(plan.DeltaVMetresPerSecond <= 1.02 * dv.Magnitude, $"chosen {plan.DeltaVMetresPerSecond:F1} m/s, {share:P0} costs {dv.Magnitude:F1}");
        }
    }
}
