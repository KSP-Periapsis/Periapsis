// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

public class BodyPropagatorTests
{
    // Test hierarchy: Star (id=1) → Planet (id=2) → Moon (id=3)
    // Circular orbits, zero inclination, for predictable assertions.

    private const double StarMu = 1e14;
    private const double PlanetMu = 1e10;
    private const double MoonMu = 1e6;

    private const double PlanetSma = 1e7;     // 10 Mm from star
    private const double MoonSma = 1e6;       // 1 Mm from planet

    /// <summary>Three-body hierarchy with circular ephemerides.</summary>
    private static List<BodyRecord> MakeHierarchy()
    {
        var star = new BodyRecord(1, StarMu, 1e18, null, 6.957e8);

        var planetElements = new OrbitalElements(PlanetSma, 0, 0, 0, 0, 0, 0, 1);
        var planet = new BodyRecord(2, PlanetMu, 1e12, 1, 6e6, new BodyEphemeris(planetElements));

        var moonElements = new OrbitalElements(MoonSma, 0, 0, 0, 0, 0, 0, 2);
        var moon = new BodyRecord(3, MoonMu, 5e10, 2, 1.7e6, new BodyEphemeris(moonElements));

        return new List<BodyRecord> { star, planet, moon };
    }

    [Fact]
    public void Root_body_stays_at_origin()
    {
        var bodies = MakeHierarchy();
        var positions = BodyPropagator.ComputePositions(bodies, universalTime: 100);

        Assert.Equal(Vec3.Zero, positions[1]);
    }

    [Fact]
    public void Body_without_ephemeris_stays_at_origin()
    {
        var body = new BodyRecord(1, StarMu, 1e18, null, 6.957e8);
        var positions = BodyPropagator.ComputePositions(new[] { body }, universalTime: 100);

        Assert.Equal(Vec3.Zero, positions[1]);
    }

    [Fact]
    public void Circular_orbit_planet_at_quarter_period_is_90_degrees()
    {
        var bodies = MakeHierarchy();

        // Orbital period T = 2π √(a³/μ)
        var T = 2 * System.Math.PI * System.Math.Sqrt(PlanetSma * PlanetSma * PlanetSma / StarMu);
        var quarterT = T / 4;

        var positions = BodyPropagator.ComputePositions(bodies, quarterT);

        // At t=0, planet starts at (a, 0, 0) (mean anomaly = 0, circular → at periapsis = +X).
        // At t=T/4, planet should be at ~(0, a, 0) (90° around in the XY plane for zero inc).
        var planetPos = positions[2];
        Assert.True(System.Math.Abs(planetPos.X) < 1.0, $"X should be ~0, got {planetPos.X}");
        Assert.True(System.Math.Abs(planetPos.Y - PlanetSma) < 1.0, $"Y should be ~{PlanetSma}, got {planetPos.Y}");
        Assert.True(System.Math.Abs(planetPos.Z) < 1.0, $"Z should be ~0, got {planetPos.Z}");
    }

    [Fact]
    public void Circular_orbit_planet_at_full_period_returns_to_start()
    {
        var bodies = MakeHierarchy();

        var T = 2 * System.Math.PI * System.Math.Sqrt(PlanetSma * PlanetSma * PlanetSma / StarMu);

        var positions = BodyPropagator.ComputePositions(bodies, T);

        // After one full period, planet should be back near (a, 0, 0).
        var planetPos = positions[2];
        Assert.Equal(PlanetSma, planetPos.X, precision: 0);
        Assert.Equal(0, planetPos.Y, precision: 0);
        Assert.Equal(0, planetPos.Z, precision: 0);
    }

    [Fact]
    public void Moon_position_is_composed_with_parent()
    {
        var bodies = MakeHierarchy();

        var T = 2 * System.Math.PI * System.Math.Sqrt(PlanetSma * PlanetSma * PlanetSma / StarMu);
        var quarterT = T / 4;

        var positions = BodyPropagator.ComputePositions(bodies, quarterT);

        // At T/4: planet at (0, 0, a_planet). Moon should be near planet + offset.
        var planetPos = positions[2];
        var moonPos = positions[3];

        // Moon distance from star ≈ planet distance (moon offset is small relative to planet orbit).
        var moonDistFromOrigin = moonPos.Magnitude;
        Assert.True(moonDistFromOrigin > PlanetSma - MoonSma - 1);
        Assert.True(moonDistFromOrigin < PlanetSma + MoonSma + 1);

        // Moon distance from planet ≈ MoonSma (circular orbit).
        var moonRelPlanet = moonPos - planetPos;
        Assert.Equal(MoonSma, moonRelPlanet.Magnitude, precision: 0);
    }

    [Fact]
    public void Velocities_are_computed_for_orbiting_bodies()
    {
        var bodies = MakeHierarchy();

        var T = 2 * System.Math.PI * System.Math.Sqrt(PlanetSma * PlanetSma * PlanetSma / StarMu);
        var quarterT = T / 4;

        var velocities = BodyPropagator.ComputeVelocities(bodies, quarterT);

        // Root body has no velocity.
        Assert.Equal(Vec3.Zero, velocities[1]);

        // Planet velocity should be non-zero (orbiting).
        var planetVel = velocities[2];
        Assert.True(planetVel.Magnitude > 0);

        // For circular orbit: v = √(μ/a), perpendicular to radius.
        var expectedSpeed = System.Math.Sqrt(StarMu / PlanetSma);
        Assert.Equal(expectedSpeed, planetVel.Magnitude, precision: 1);
    }

    [Fact]
    public void ComputeAll_returns_same_as_separate_calls()
    {
        var bodies = MakeHierarchy();
        var ut = 12345.0;

        var posOnly = BodyPropagator.ComputePositions(bodies, ut);
        var velOnly = BodyPropagator.ComputeVelocities(bodies, ut);
        var (posAll, velAll) = BodyPropagator.ComputeAll(bodies, ut);

        foreach (var b in bodies)
        {
            Assert.Equal(posOnly[b.Id], posAll[b.Id]);
            Assert.Equal(velOnly[b.Id], velAll[b.Id]);
        }
    }

    [Fact]
    public void ComputeAllInto_gives_the_same_entries_as_ComputeAll_into_reused_dictionaries()
    {
        var bodies = MakeHierarchy();
        var pos = new Dictionary<int, Vec3>();
        var vel = new Dictionary<int, Vec3>();
        foreach (var ut in new[] { 12345.0, 99999.5, 0.0 })
        {
            var (posAll, velAll) = BodyPropagator.ComputeAll(bodies, ut);
            BodyPropagator.ComputeAllInto(bodies, ut, pos, vel); // the same two dictionaries every time: cleared, not stale
            Assert.Equal(posAll.Count, pos.Count);
            Assert.Equal(velAll.Count, vel.Count);
            foreach (var b in bodies)
            {
                Assert.Equal(posAll[b.Id], pos[b.Id]);
                Assert.Equal(velAll[b.Id], vel[b.Id]);
            }
        }
    }

    [Fact]
    public void Config_parse_creates_ephemeris_from_orbital_elements()
    {
        var config = """
            BODY
            {
                id = 1
                mu = 1e14
                radius = 6000000
                soi = 1e12
                parent = 0
            }
            BODY
            {
                id = 2
                mu = 1e10
                radius = 500000
                soi = 5e6
                parent = 1
                sma = 1e7
                ecc = 0.01
                inc = 5.0
                lpe = 90.0
                lan = 45.0
                mna = 1.5
                epoch = 100
            }
            """;

        var cat = BodyCatalogueConfig.Parse(config);

        // Root body: no ephemeris.
        Assert.Null(cat[1].Ephemeris);

        // Orbiting body: ephemeris present with correct values.
        var eph = cat[2].Ephemeris;
        Assert.NotNull(eph);
        Assert.Equal(1e7, eph.Value.Elements.SemiMajorAxis, precision: 1);
        Assert.Equal(0.01, eph.Value.Elements.Eccentricity, precision: 10);
        Assert.Equal(5.0, eph.Value.Elements.InclinationDegrees, precision: 10);
        Assert.Equal(90.0, eph.Value.Elements.ArgumentOfPeriapsisDegrees, precision: 10);
        Assert.Equal(45.0, eph.Value.Elements.LongitudeOfAscendingNodeDegrees, precision: 10);
        Assert.Equal(1.5, eph.Value.Elements.MeanAnomaly, precision: 10);
        Assert.Equal(100.0, eph.Value.Elements.Epoch, precision: 10);
        Assert.Equal(1, eph.Value.Elements.BodyRefId);
    }

    [Fact]
    public void Config_parse_no_sma_means_no_ephemeris()
    {
        var config = """
            BODY
            {
                id = 1
                mu = 1e14
                radius = 6000000
                soi = 1e12
                parent = 0
            }
            """;

        var cat = BodyCatalogueConfig.Parse(config);
        Assert.Null(cat[1].Ephemeris);
    }

    [Fact]
    public void Config_parse_ephemeris_without_parent_throws()
    {
        var config = """
            BODY
            {
                id = 1
                mu = 1e14
                radius = 6000000
                soi = 1e12
                parent = 0
                sma = 1e7
                ecc = 0
                inc = 0
                lpe = 0
                lan = 0
                mna = 0
            }
            """;

        Assert.Throws<InvalidOperationException>(() => BodyCatalogueConfig.Parse(config));
    }

    [Fact]
    public void World_AdvanceRails_updates_body_positions_with_ephemerides()
    {
        var bodies = MakeHierarchy();
        var initialPositions = BodyPropagator.ComputePositions(bodies, 0);
        var initialVelocities = BodyPropagator.ComputeVelocities(bodies, 0);

        var world = new SimWorld(bodies, initialPositions, universalTime: 0, initialVelocities);

        // Advance by a significant time.
        var T = 2 * System.Math.PI * System.Math.Sqrt(PlanetSma * PlanetSma * PlanetSma / StarMu);
        var dt = T / 4;
        world.AdvanceRails(dt, dt);

        // Body positions should have changed.
        var newPlanetPos = world.BodyPositions[2];
        Assert.NotEqual(initialPositions[2], newPlanetPos);

        // Planet should now be ~90° from start (in XY plane for zero inclination).
        Assert.True(System.Math.Abs(newPlanetPos.X) < 1.0, $"X should be ~0, got {newPlanetPos.X}");
        Assert.True(System.Math.Abs(newPlanetPos.Y - PlanetSma) < 1.0, $"Y should be ~{PlanetSma}, got {newPlanetPos.Y}");
        Assert.True(System.Math.Abs(newPlanetPos.Z) < 1.0, $"Z should be ~0, got {newPlanetPos.Z}");

        // Root body still at origin.
        Assert.Equal(Vec3.Zero, world.BodyPositions[1]);
    }

    [Fact]
    public void World_without_ephemerides_keeps_static_positions()
    {
        // Verify backward compatibility: bodies without ephemerides don't move.
        var star = new BodyRecord(1, StarMu, 1e18, null, 6.957e8);
        var planet = new BodyRecord(2, PlanetMu, 1e12, 1, 6e6); // no ephemeris

        var bodies = new List<BodyRecord> { star, planet };
        var positions = new Dictionary<int, Vec3>
        {
            [1] = Vec3.Zero,
            [2] = new Vec3(1e7, 0, 0),
        };

        var world = new SimWorld(bodies, positions, universalTime: 0);
        world.AdvanceRails(1000, 1000);

        // Planet should still be at its initial static position.
        Assert.Equal(new Vec3(1e7, 0, 0), world.BodyPositions[2]);
    }

    // --- Body rotation tests ---

    [Fact]
    public void RotationAngleAt_returns_zero_without_rotation_period()
    {
        var body = new BodyRecord(1, 1e14, 1e18, null, 6e6);
        Assert.Equal(0, body.RotationAngleAt(1000));
        Assert.Equal(0, body.RotationAngleAt(0));
    }

    [Fact]
    public void RotationAngleAt_advances_linearly_with_time()
    {
        var period = 100.0;
        var body = new BodyRecord(1, 1e14, 1e18, null, 6e6, null, period, 0);

        // At t=0, angle = 0
        Assert.Equal(0, body.RotationAngleAt(0), precision: 12);

        // At t=T/4, angle = π/2
        Assert.Equal(System.Math.PI / 2, body.RotationAngleAt(25), precision: 10);

        // At t=T, angle = 2π
        Assert.Equal(2 * System.Math.PI, body.RotationAngleAt(100), precision: 10);

        // At t=2T, angle = 4π (wraps continuously, not modulo'd)
        Assert.Equal(4 * System.Math.PI, body.RotationAngleAt(200), precision: 10);
    }

    [Fact]
    public void RotationAngleAt_respects_initial_phase()
    {
        var period = 100.0;
        var phase = System.Math.PI / 3;
        var body = new BodyRecord(1, 1e14, 1e18, null, 6e6, null, period, phase);

        // At t=0, angle = initial phase
        Assert.Equal(phase, body.RotationAngleAt(0), precision: 12);

        // At t=T, angle = phase + 2π
        Assert.Equal(phase + 2 * System.Math.PI, body.RotationAngleAt(100), precision: 10);
    }

    [Fact]
    public void Config_parse_reads_rotation_period_and_phase()
    {
        var config = """
            BODY
            {
                id = 1
                mu = 1e14
                radius = 6000000
                soi = 1e12
                parent = 0
                rotPeriod = 86164
                rotPhase = 1.5
            }
            """;

        var cat = BodyCatalogueConfig.Parse(config);
        Assert.Equal(86164, cat[1].RotationPeriod);
        Assert.Equal(1.5, cat[1].InitialPhase);
    }

    [Fact]
    public void Config_parse_rotation_without_period_is_null()
    {
        var config = """
            BODY
            {
                id = 1
                mu = 1e14
                radius = 6000000
                soi = 1e12
                parent = 0
            }
            """;

        var cat = BodyCatalogueConfig.Parse(config);
        Assert.Null(cat[1].RotationPeriod);
        Assert.Null(cat[1].InitialPhase);
    }

    [Fact]
    public void Config_parse_negative_rotPeriod_throws()
    {
        var config = """
            BODY
            {
                id = 1
                mu = 1e14
                radius = 6000000
                soi = 1e12
                parent = 0
                rotPeriod = -100
            }
            """;

        Assert.Throws<InvalidOperationException>(() => BodyCatalogueConfig.Parse(config));
    }

    [Fact]
    public void Presentation_adapter_includes_rotation_angle()
    {
        var period = 100.0;
        var body = new BodyRecord(1, 1e14, 1e18, null, 6e6, null, period, 0);
        var bodies = new List<BodyRecord> { body };
        var positions = new Dictionary<int, Vec3> { [1] = Vec3.Zero };

        var world = new SimWorld(bodies, positions, universalTime: 25);
        var frame = SimPresentationAdapter.Capture(world);

        Assert.Single(frame.Bodies);
        Assert.Equal((float)(System.Math.PI / 2), frame.Bodies[0].RotationAngle, precision: 4);
    }
}
