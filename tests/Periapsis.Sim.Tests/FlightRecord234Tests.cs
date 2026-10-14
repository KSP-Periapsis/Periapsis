// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 234: the flight record's peaks and the flight-end event (total loss, lost command, and the cases that are
/// not an end: a person going outside, a switch of vessel, losing a part that is not the command part).
/// </summary>
public class FlightRecord234Tests
{
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;

    private const string PartsText = """
        PART
        {
            name = demo.probe
            title = Demo Probe
            category = Pods
            mass = 0.05
            CrewCapacity = 1
            MODULE
            {
                name = ModuleCommand
                minimumCrew = 0
            }
        }
        PART
        {
            name = demo.tank
            title = Demo Tank
            category = FuelTank
            mass = 0.1
        }
        """;

    private const string CraftText =
        "ship = Record Test\nversion = periapsis-test\ntype = VAB\n"
        + "\nPART\n{\npart = demo.probe_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = demo.tank_2\n}\n"
        + "\nPART\n{\npart = demo.tank_2\npos = 0,1,0\nrot = 0,0,0,1\nlink = demo.probe_1\n}\n";

    private const string EvaBodyText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    /// <summary>The EvaSessionTests fixture with this craft: 1.5 m above a bare sphere, with crew aboard.</summary>
    private static DemoFreePlaySession OnTheGround()
    {
        var s = Session(orbit: true, bodies: EvaBodyText);
        var position = new Periapsis.Sim.Math.Vec3(600_000.0 + 1.5, 0, 0);
        s.SetPrimaryPhysics(new Periapsis.Sim.Physics.PhysicsState(2, position,
            Periapsis.Sim.Frames.BodyFixedFrame.SurfaceVelocity(position, 21600),
            s.UniversalTime, s.PrimaryInventory?.TotalMassKg ?? 800));
        s.SetPrimaryAttitude(Periapsis.Sim.Math.Quat.FromAxisAngle(Periapsis.Sim.Math.Vec3.UnitY, System.Math.PI / 2));
        Run(s, 150);
        return s;
    }

    private static DemoFreePlaySession Session(bool orbit, string? bodies = null)
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-234-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "record.craft");
        File.WriteAllText(craftPath, CraftText);
        return DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: orbit ? 200_000 : 0,
            bodiesConfigText: bodies ?? TestCraftHelper.TestBodiesText,
            spawnOnPad: !orbit,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
    }

    private static void Run(DemoFreePlaySession s, int steps, double dt = 0.02)
    {
        for (var i = 0; i < steps; i++)
            s.Step(dt);
    }

    private static List<FlightEndedEvent> Watch(DemoFreePlaySession s)
    {
        var events = new List<FlightEndedEvent>();
        s.FlightEnded += events.Add;
        return events;
    }

    private static string PartId(DemoFreePlaySession s, string name) =>
        s.World.Vessels[P].AssemblyParts!.First(p => p.PartName == name.Replace('.', '_')).PartInstanceId;

    private static void RemovePart(DemoFreePlaySession s, string name) =>
        s.World.RemoveParts(P, new[] { PartId(s, name) }, new Dictionary<string, double>());

    [Fact]
    public void Record_tracks_duration_altitude_speed_and_parts_over_a_scripted_run()
    {
        var s = Session(orbit: true);
        Assert.False(s.FlightRecord.Started);
        Run(s, 101);
        var r = s.FlightRecord;
        Assert.True(r.Started);
        Assert.InRange(r.DurationSeconds, 99 * 0.02 - 1e-6, 100 * 0.02 + 1e-6);
        Assert.InRange(r.MaxAltitudeMetres, 199_000, 201_000);
        Assert.True(r.MaxSurfaceSpeed > 1000, "orbital craft over a rotating body moves fast against the ground");
        Assert.Equal(2, r.PartsAtLaunch);
        Assert.Equal(2, r.PartsNow);
        Assert.True(r.MaxMach < 1e-9); // vacuum: no air, no Mach
        Assert.True(r.MaxFeltG < 0.05, "a coasting craft in orbit feels no acceleration, got " + r.MaxFeltG);

        var peak = r.MaxSurfaceSpeed;
        Run(s, 50);
        Assert.True(s.FlightRecord.MaxSurfaceSpeed >= peak - 1e-9);
        Assert.True(s.FlightRecord.DurationSeconds > r.DurationSeconds);
    }

    [Fact]
    public void Record_on_the_pad_feels_one_g_and_has_not_moved()
    {
        var s = Session(orbit: false);
        Run(s, 100);
        var r = s.FlightRecord;
        Assert.InRange(r.MaxFeltG, 0.5, 2.0);
        Assert.True(r.MaxGroundDistanceMetres < 5.0, "ground distance " + r.MaxGroundDistanceMetres);
        Assert.Equal(0, s.FlightEndSerial);
    }

    [Fact]
    public void Total_destruction_raises_the_end_once()
    {
        var s = Session(orbit: false);
        var events = Watch(s);
        Run(s, 5);
        Assert.Empty(events);

        // Every part overheats in one step: the same total-loss path as a crash or burn-up.
        foreach (var part in s.World.Vessels[P].AssemblyParts!)
            Assert.True(s.SetPartTemperature(part.PartInstanceId, 1e6));
        Run(s, 20);

        Assert.True(s.IsCrashed);
        var only = Assert.Single(events);
        Assert.Equal(FlightEndCause.Destroyed, only.Cause);
        Assert.False(string.IsNullOrWhiteSpace(only.Message));
        Assert.True(only.Record.Started);
        Assert.Equal(FlightEndCause.Destroyed, s.FlightRecord.EndCause);
        Assert.Equal(1, s.FlightEndSerial);
    }

    [Fact]
    public void Losing_the_command_part_raises_the_end_once_and_losing_another_part_does_not()
    {
        var s = Session(orbit: true);
        var events = Watch(s);
        Run(s, 5);

        RemovePart(s, "demo.tank");
        Run(s, 5);
        Assert.Empty(events);
        Assert.Equal(1, s.FlightRecord.PartsAtLaunch - s.FlightRecord.PartsNow);

        RemovePart(s, "demo.probe");
        Run(s, 20);
        var only = Assert.Single(events);
        Assert.Equal(FlightEndCause.CommandLost, only.Cause);
        Assert.Equal(FlightEndCause.CommandLost, s.FlightRecord.EndCause);
    }

    [Fact]
    public void A_revert_re_arms_the_end_event()
    {
        var s = Session(orbit: true);
        var events = Watch(s);
        Run(s, 3);
        Assert.True(s.ForceFlightEnd(FlightEndCause.Destroyed));
        Assert.False(s.ForceFlightEnd(FlightEndCause.CommandLost));
        Assert.Single(events);

        s.ResetFlightRecord();
        Assert.False(s.FlightRecord.Started);
        Assert.True(s.ForceFlightEnd(FlightEndCause.CommandLost));
        Assert.Equal(2, events.Count);
        Assert.Equal(2, s.FlightEndSerial);
    }

    [Fact]
    public void Going_outside_and_boarding_is_not_an_end()
    {
        var s = OnTheGround();
        var events = Watch(s);
        Run(s, 100);
        var crew = s.PrimaryCrew;
        Assert.NotEmpty(crew);
        var name = crew.Values.Single().Single();

        Assert.Null(s.GoEva(name));
        Assert.Equal(VesselKind.Eva, s.PrimaryKind);
        Run(s, 100);
        Assert.Empty(events);
        Assert.False(s.FlightRecord.Started);

        Assert.Null(s.Board());
        Run(s, 100);
        Assert.Empty(events);
        Assert.Equal(0, s.FlightEndSerial);
    }

    [Fact]
    public void Switching_vessel_starts_a_new_record_and_is_not_an_end()
    {
        var s = OnTheGround();
        var events = Watch(s);
        Run(s, 100);
        var crew = s.PrimaryCrew;
        Assert.NotEmpty(crew);
        var name = crew.Values.Single().Single();
        Assert.Null(s.GoEva(name));
        Run(s, 10);
        Assert.Null(s.SwitchControlTo(1)); // back to the craft
        Run(s, 50);
        Assert.Empty(events);
        Assert.True(s.FlightRecord.Started);
        Assert.True(s.FlightRecord.DurationSeconds < 100 * 0.02);
    }
}
