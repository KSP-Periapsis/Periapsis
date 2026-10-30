// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Scene;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 341: a person boarding a landed craft must not make it jump. The craft's height over the ground and its vertical speed are read every step across the EVA and the boarding.</summary>
[Trait("Tier", "Install")]
public class BoardingJump341Tests
{
    private readonly ITestOutputHelper _out;
    public BoardingJump341Tests(ITestOutputHelper o) => _out = o;

    public sealed record Result(double HeightBefore, double HeightAfterMin, double HeightAfterMax, double PeakVerticalSpeedAfter, double PeakSpeedAfter, double PeakCompressionChange, string Trace);

    public static Result? Run(string craftFile, bool moon, double lat, double lon, ITestOutputHelper? output = null)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        var path = Path.Combine(root, "Ships", craftFile);
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = path, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), AltitudeMetres = 100_000,
        });
        var session = result.Session;
        var target = moon ? session.DebugBodies().First(b => b.ParentId == result.BodyId).Id : result.BodyId;
        Assert.True(session.DebugLandOnSurface(target, lat, lon, out var message), message);
        for (var i = 0; i < 300; i++)
            session.Step(0.02, warpRate: 1.0);
        Assert.True(session.IsLanded);
        var crew = session.PrimaryCrew.Values.SelectMany(n => n).ToList();
        Assert.NotEmpty(crew);

        (double Height, double Vertical, double Speed, double[] Compression) Read(int vessel)
        {
            session.TryPrimaryPhys(out var phys, out var body);
            var up = phys.Position.Normalized;
            var rel = phys.Velocity - Periapsis.Sim.Frames.BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
            session.TryGetPrimaryContactRadius(out var contact);
            return (phys.Position.Magnitude - contact, Periapsis.Sim.Math.Vec3.Dot(rel, up), rel.Magnitude,
                session.ContactReadouts.Select(c => c.CompressionMetres).ToArray());
        }

        var before = Read(0);
        var massBefore = session.PrimaryInventory?.TotalMassKg ?? 0;
        session.TryPrimaryPhys(out var physBefore, out _);
        var goMessage = session.GoEva(crew[0]);
        Assert.True(goMessage == null, "GoEva refused: " + goMessage);
        for (var i = 0; i < 100; i++)
            session.Step(0.02, warpRate: 1.0);
        double[] Wheels() => session.CaptureFrame().Vessels[0].Parts!.Where(q => q.PartName.StartsWith("roverWheel")).OrderBy(q => q.PartInstanceId).Select(q => q.WheelCompressionMetres).ToArray();
        var massHeld = session.World.Vessels.Where(v => v.Kind == Periapsis.Sim.World.VesselKind.Craft).Select(v => v.Inventory?.TotalMassKg ?? 0).FirstOrDefault();
        var boardMessage = session.Board();
        Assert.True(boardMessage == null, "Board refused: " + boardMessage);
        Assert.Equal(Periapsis.Sim.World.VesselKind.Craft, session.PrimaryKind);
        var wheelsAtBoarding = Wheels();
        output?.WriteLine($"wheel compression drawn in the first frame after boarding [{string.Join(" ", wheelsAtBoarding.Select(w => w.ToString("F3", CultureInfo.InvariantCulture)))}]");
        var sb = new System.Text.StringBuilder();
        session.TryPrimaryPhys(out var physAfter, out _);
        output?.WriteLine($"mass before EVA {massBefore:F2} kg (phys {physBefore.Mass:F2}), held vessel inventory {massHeld:F2}, after boarding inventory {session.PrimaryInventory?.TotalMassKg:F2} (phys {physAfter.Mass:F2}); position change at boarding {(physAfter.Position - physBefore.Position).Magnitude:F4} m");
        double minH = double.MaxValue, maxH = double.MinValue, peakV = 0, peakS = 0, peakC = 0;
        var comp0 = Read(0).Compression;
        var last = before;
        for (var i = 0; i < 300; i++)
        {
            session.Step(0.02, warpRate: 1.0);
            var r = Read(0);
            minH = System.Math.Min(minH, r.Height); maxH = System.Math.Max(maxH, r.Height);
            peakV = System.Math.Max(peakV, System.Math.Abs(r.Vertical));
            peakS = System.Math.Max(peakS, r.Speed);
            for (var k = 0; k < r.Compression.Length && k < comp0.Length; k++)
                peakC = System.Math.Max(peakC, System.Math.Abs(r.Compression[k] - before.Compression.ElementAtOrDefault(k)));
            if (i < 12 || i % 50 == 0)
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  step {0,3}: height {1,7:F4} m, vertical {2,7:F4} m/s, speed {3,7:F4}, compression [{4}] {5}", i, r.Height, r.Vertical, r.Speed,
                    string.Join(" ", r.Compression.Select(c => c.ToString("F3", CultureInfo.InvariantCulture))), session.LastContactDecision));
            last = r;
        }
        output?.WriteLine($"{craftFile} {(moon ? "moon" : "home")}: height before EVA {before.Height:F4} m; after boarding height {minH:F4}..{maxH:F4} m, peak vertical {peakV:F4} m/s, peak speed {peakS:F4}, largest compression change {peakC:F4} m");
        output?.WriteLine(sb.ToString());
        return new Result(before.Height, minH, maxH, peakV, peakS, peakC, sb.ToString());
    }

    [InstallTheory]
    [InlineData("SPH/Prospector Rover.craft", true, 10.0, 20.0)]
    [InlineData("SPH/Prospector Rover.craft", false, -0.5, -74.7)]
    [InlineData("SPH/Aeris 4A.craft", false, -0.5, -74.7)]
    [InlineData("SPH/Crater Crawler.craft", true, 10.0, 20.0)]
    public void Boarding_does_not_make_the_craft_jump(string craft, bool moon, double lat, double lon)
    {
        var r = Run(craft, moon, lat, lon, _out);
        if (r == null) return;
        Assert.InRange(r.PeakVerticalSpeedAfter, 0.0, 0.3);
        Assert.InRange(r.HeightAfterMax - r.HeightBefore, -0.1, 0.1);
        Assert.InRange(r.HeightAfterMin - r.HeightBefore, -0.1, 0.1);
    }
}
