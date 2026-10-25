// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 426: what the contracts hand the map: the ghost orbit of an orbit target with its markers and match, the survey waypoints, the bodies, and the offered ones for the tracking station.</summary>
public class ContractTargets426Tests
{
    private const double HomeRadius = 600_000.0;

    private static (DemoFreePlaySession Session, CareerState State) Session()
    {
        var (s, state) = ContractsSession421Tests.CareerSession();
        s.ContractCatalogue = ContractsCatalogue.FromText(ContractFixture426.CatalogueText, ContractFixture.AgentsText);
        return (s, state);
    }

    private static Contract Add(CareerState state, ContractState contractState, params ContractParameter[] parameters)
    {
        var c = new Contract
        {
            Id = state.Contracts!.NextId++,
            TypeName = ContractTypes.Satellite,
            Body = "Home",
            State = contractState,
            TitleKey = ContractTextKeys.SatelliteSpecificTitle,
            TitleArgs = new List<string> { "Home" },
        };
        c.Parameters.AddRange(parameters);
        state.Contracts.Contracts.Add(c);
        return c;
    }

    private static ContractParameter Orbit(double pe, double ap, double inclination = 0.0, int id = 1) => new()
    {
        Id = id,
        Kind = ParameterKind.ReachOrbit,
        Body = "Home",
        PeriapsisAltitude = pe,
        ApoapsisAltitude = ap,
        InclinationDegrees = inclination,
        AltitudeTolerance = 5.0,
        AngleTolerance = 9.0,
        TitleKey = ContractTextKeys.SatelliteOrbitParameter,
        TitleArgs = new List<string> { "Home", ContractTextKeys.DeviationReasonable },
    };

    private static OrbitLineSet Sample(DemoFreePlaySession s, ContractTargetSet targets)
    {
        var query = OrbitLineQuery.Default;
        query.MapView = true;
        query.OrbitMetres = 5_000_000;
        query.VesselIndex = DemoFreePlaySession.PrimaryVesselIndex;
        query.ContractOrbits = targets.Orbits;
        var home = s.World.Bodies.First(b => b.Name == "Home");
        query.Origin = s.World.BodyPositions[home.Id];
        return new OrbitLines().Sample(s.World, query);
    }

    [Fact]
    public void An_orbit_target_is_a_closed_ghost_orbit_with_the_contracts_periapsis_apoapsis_and_inclination()
    {
        var (s, state) = Session();
        Add(state, ContractState.Active, Orbit(250_000, 400_000, 30.0));
        var targets = s.ContractTargets(false);
        var target = Assert.Single(targets.Orbits);
        Assert.Equal(250_000, target.PeriapsisAltitude);
        var set = Sample(s, targets);
        var line = Assert.Single(set.Lines, l => l.Kind == OrbitLineKind.Contract);
        Assert.True(line.Closed);
        Assert.Equal(OrbitLines.ContractOrbitSamples, line.Count);
        var radii = line.Points.Take(line.Count).Select(p => p.Magnitude).ToList();
        Assert.Equal(HomeRadius + 250_000, radii.Min(), 3);
        Assert.InRange(radii.Max(), HomeRadius + 399_000, HomeRadius + 400_000 + 1);
        // The plane is inclined 30 degrees to the reference plane: the normal of the first quarter of the orbit.
        var normal = Vec3.Cross(line.Points[0], line.Points[line.Count / 4]).Normalized;
        Assert.Equal(30.0, System.Math.Acos(System.Math.Clamp(normal.Z, -1.0, 1.0)) * 180.0 / System.Math.PI, 0);
        // The markers sit at the two apsides.
        var pe = Assert.Single(set.ContractMarkers, m => m.Kind == ContractMarkerKind.Periapsis);
        var ap = Assert.Single(set.ContractMarkers, m => m.Kind == ContractMarkerKind.Apoapsis);
        Assert.Equal(HomeRadius + 250_000, pe.Position.Magnitude, 3);
        Assert.Equal(HomeRadius + 400_000, ap.Position.Magnitude, 3);
        Assert.Contains("250,000", pe.Label);
        Assert.Contains("400,000", ap.Label);
        // Plan 642: the inclination is on the ascending node's label, with no marker of its own.
        var node = Assert.Single(set.ContractMarkers, m => m.Kind == ContractMarkerKind.AscendingNode);
        Assert.StartsWith("AN 30°", node.Label);
        Assert.Equal("DN", Assert.Single(set.ContractMarkers, m => m.Kind == ContractMarkerKind.DescendingNode).Label);
        Assert.DoesNotContain(set.ContractMarkers, m => m.Label.Contains("Inclination"));
        Assert.Equal(2 + 2 + OrbitLines.ContractDirectionChevrons, set.ContractMarkers.Count);
    }

    [Theory]
    [InlineData(30.0, 1.0)]
    [InlineData(150.0, -1.0)]
    public void Plan636_a_satellite_contracts_orbit_is_drawn_with_its_direction_and_nodes(double inclination, double expectedSense)
    {
        var (s, state) = Session();
        Add(state, ContractState.Active, Orbit(250_000, 400_000, inclination));
        var set = Sample(s, s.ContractTargets(false));
        var chevrons = set.ContractMarkers.Where(m => m.Kind == ContractMarkerKind.Direction).ToList();
        Assert.Equal(OrbitLines.ContractDirectionChevrons, chevrons.Count);
        foreach (var chevron in chevrons)
        {
            // The sense of travel about the pole: positive going the way the planet turns (prograde), negative against it.
            var sense = Vec3.Cross(chevron.Position, chevron.Direction).Z;
            Assert.True(sense * expectedSense > 0.0, "chevron points the wrong way round the pole");
        }
        // The nodes are on the equator, opposite each other; the ascending one goes north.
        var an = Assert.Single(set.ContractMarkers, m => m.Kind == ContractMarkerKind.AscendingNode);
        var dn = Assert.Single(set.ContractMarkers, m => m.Kind == ContractMarkerKind.DescendingNode);
        Assert.Equal(0.0, an.Position.Z, 3);
        Assert.Equal(0.0, dn.Position.Z, 3);
        Assert.True(Vec3.Dot(an.Position, dn.Position) < 0.0);
        // The target's orbit has the contract's inclination (the sign of the plane's tilt tells the direction).
        var target = Assert.Single(s.ContractTargets(false).Orbits);
        Assert.Equal(inclination, target.Elements.InclinationDegrees, 6);
    }

    [Fact]
    public void The_match_follows_the_vessel_in_and_out_of_the_orbit_the_contract_asks_for()
    {
        var (s, state) = Session();
        var here = Assert.Single(s.BuildContractObservations());
        // The session's probe is in a circular orbit near 200 km, level with the reference plane: a contract for that is met, one for 300 km is not.
        var met = Add(state, ContractState.Active, Orbit(here.PeriapsisAltitude!.Value, here.ApoapsisAltitude!.Value, here.InclinationDegrees ?? 0.0));
        var far = Add(state, ContractState.Active, Orbit(300_000, 320_000));
        // The right height but the wrong plane: periapsis and apoapsis are ok, the inclination is 40 degrees off (the vessel is level).
        var tilted = Add(state, ContractState.Active, Orbit(here.PeriapsisAltitude!.Value, here.ApoapsisAltitude!.Value, 40.0));
        var targets = s.ContractTargets(false);
        var tiltedTarget = targets.Orbits.Single(t => t.ContractId == tilted.Id);
        Assert.True(tiltedTarget.Match is { PeriapsisOk: true, ApoapsisOk: true, InclinationOk: false });
        Assert.False(tiltedTarget.Matched);
        Assert.Contains("ok", tiltedTarget.PeriapsisLabel);
        Assert.Contains("ok", tiltedTarget.ApoapsisLabel);
        Assert.Contains("-40.0°", tiltedTarget.InclinationLabel);
        var metTarget = targets.Orbits.Single(t => t.ContractId == met.Id);
        var farTarget = targets.Orbits.Single(t => t.ContractId == far.Id);
        Assert.True(metTarget.Matched);
        Assert.False(farTarget.Matched);
        Assert.True(farTarget.Match is { PeriapsisOk: false, ApoapsisOk: false });
        Assert.InRange(farTarget.Match!.Value.PeriapsisError, -110_000, -90_000);
        Assert.Contains("ok", metTarget.PeriapsisLabel);
        Assert.Contains("-", farTarget.PeriapsisLabel);
        var set = Sample(s, targets);
        Assert.True(set.Lines.Single(l => l.Kind == OrbitLineKind.Contract && l.OwnerId == metTarget.OwnerId).Matched);
        Assert.False(set.Lines.Single(l => l.Kind == OrbitLineKind.Contract && l.OwnerId == farTarget.OwnerId).Matched);
    }

    [Fact]
    public void Only_the_stations_map_shows_the_offered_contracts_and_every_accepted_contract_names_its_body()
    {
        var (s, state) = Session();
        Add(state, ContractState.Offered, Orbit(250_000, 400_000));
        Assert.Empty(s.ContractTargets(false).Orbits);
        Assert.Empty(s.ContractTargets(false).BodyIds);
        var station = s.ContractTargets(true);
        Assert.Single(station.Orbits);
        Assert.True(station.Orbits[0].Offered);
        Assert.Empty(station.BodyIds); // an offer does not highlight a body
        var active = Add(state, ContractState.Active, Orbit(250_000, 400_000, id: 1));
        // The targets are cached for half a second of game time, and made again when a contract changes (the engine's notice).
        Assert.Same(s.ContractTargets(true), s.ContractTargets(true));
        s.Contracts!.Cancel(active.Id, s.UniversalTime);
        Assert.Empty(s.ContractTargets(false).Orbits);
    }

    [Fact]
    public void An_accepted_contract_highlights_its_body_and_a_finished_orbit_parameter_is_not_drawn()
    {
        var (s, state) = Session();
        var done = Orbit(250_000, 400_000);
        done.State = ParameterState.Complete;
        var contract = Add(state, ContractState.Active, done, Orbit(260_000, 410_000, id: 2));
        var targets = s.ContractTargets(false);
        var home = s.World.Bodies.First(b => b.Name == "Home");
        Assert.Contains(home.Id, targets.BodyIds);
        var drawn = Assert.Single(targets.Orbits);
        Assert.Equal(2, drawn.ParameterId);
        Assert.Equal((contract.Id * 16) + 2, drawn.OwnerId);
    }

    [Fact]
    public void A_survey_waypoint_is_a_place_on_its_body_and_the_flight_view_finds_the_ones_in_range()
    {
        var (s, state) = Session();
        var here = Assert.Single(s.BuildContractObservations());
        var (latitude, longitude, _) = BodyFixedFrame.ToSpherical(here.BodyFixed!.Value);
        ContractParameter Waypoint(int id, double latOffset) => new()
        {
            Id = id,
            Kind = ParameterKind.SurveyPoint,
            Body = "Home",
            Latitude = (latitude * 180.0 / System.Math.PI) + latOffset,
            Longitude = longitude * 180.0 / System.Math.PI,
            RangeMetres = 15_000,
            Band = WaypointBand.High,
            BandThreshold = 1000,
            ExperimentId = "barometerScan",
            SiteName = "@" + ContractTextKeys.SurveySite + "|observational",
            TitleKey = ContractTextKeys.SurveyTitleOne,
        };
        Add(state, ContractState.Active, Waypoint(1, 0.0), Waypoint(2, 20.0));
        var targets = s.ContractTargets(false);
        Assert.Equal(2, targets.Waypoints.Count);
        var first = targets.Waypoints.Single(w => w.ParameterId == 1);
        Assert.Equal("barometerScan", first.Experiment);
        Assert.Equal(15_000, first.RangeMetres);
        // The unit vector is the direction of the place from the body's centre, and the place is where the vessel is above.
        Assert.Equal(1.0, first.BodyFixedUnit.Magnitude, 9);
        Assert.True(Vec3.Dot(first.BodyFixedUnit, here.BodyFixed!.Value.Normalized) > 0.999999);
        // The one under the vessel is in range at once; the one 20 degrees away (about 200 km) is far outside.
        var near = s.ContractWaypointsNear(50_000);
        var found = Assert.Single(near);
        Assert.Equal(1, found.Waypoint.ParameterId);
        Assert.InRange(found.DistanceMetres, 0.0, 100.0);
        Assert.Equal(2, s.ContractWaypointsNear(1e7).Count);
        Assert.Equal(1, s.ContractWaypointsNear(1e7)[0].Waypoint.ParameterId); // nearest first
    }

    [Fact]
    public void Outside_a_career_game_there_is_nothing_to_show()
    {
        var (s, _) = ContractsSession421Tests.CareerSession(GameModeRules.Sandbox, 0);
        Assert.True(s.ContractTargets(true).IsEmpty);
        Assert.Empty(s.ContractWaypointsNear(1e9));
    }
}
