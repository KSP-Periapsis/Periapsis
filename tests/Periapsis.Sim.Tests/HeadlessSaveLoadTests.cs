using Periapsis.Data.Config;
using Periapsis.Headless;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Tests;

public class HeadlessSaveLoadTests
{
    [Fact]
    public void Save_writes_flightstate_with_vessel()
    {
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-save-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "demo-flight.cfg");

        try
        {
            var session = HeadlessSession.Create(preferDemoCraft: true, altitudeAboveSurface: 200_000);
            session.Step(1.0);
            session.Step(1.0);
            var ut = session.CurrentUniversalTime;
            var a0 = session.CurrentElements!.Value.SemiMajorAxis;

            session.SaveFlightState(path);
            Assert.True(File.Exists(path));

            var text = File.ReadAllText(path);
            Assert.Contains("FLIGHTSTATE", text);
            Assert.Contains("VESSEL", text);
            Assert.Contains("ORBIT", text);

            var file = ConfigParser.Parse(text).File!;
            var fs = file.Nodes.First(n => n.Name == "FLIGHTSTATE");
            var utStr = fs.GetValues("UT")[0];
            Assert.True(double.TryParse(utStr, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var utFile));
            Assert.Equal(ut, utFile, precision: 6);

            var vessels = FlightSave.FindVessels(text);
            Assert.Single(vessels);

            // SMA preserved in elements
            Assert.Equal(a0, vessels[0].Orbit.SemiMajorAxis, precision: 3);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void Save_two_vessels()
    {
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-save2-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "two.cfg");
        try
        {
            var session = HeadlessSession.Create(
                preferDemoCraft: true,
                altitudeAboveSurface: 200_000,
                targetAlt: 200_000,
                targetPhaseDeg: 20);
            Assert.Equal(2, session.VesselCount);
            session.Step(1.0);
            session.SaveFlightState(path);

            var vessels = FlightSave.FindVessels(File.ReadAllText(path));
            Assert.Equal(2, vessels.Count);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void Save_load_round_trip_sma_and_count()
    {
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-rt-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "rt.cfg");
        try
        {
            var original = HeadlessSession.Create(
                preferDemoCraft: true,
                altitudeAboveSurface: 200_000,
                targetAlt: 250_000,
                targetPhaseDeg: 15);
            original.Step(2.0);
            var n0 = original.VesselCount;
            var a0 = original.CurrentElements!.Value.SemiMajorAxis;
            original.SaveFlightState(path);

            var loaded = HeadlessSession.Create(loadPath: path, preferDemoCraft: false);
            Assert.Equal(n0, loaded.VesselCount);
            Assert.Equal(a0, loaded.CurrentElements!.Value.SemiMajorAxis, precision: 3);
            Assert.NotNull(loaded.LoadSource);

            loaded.Step(1.0);
            Assert.True(loaded.CurrentUniversalTime > 0);
            if (loaded.VesselCount >= 2)
            {
                var m = loaded.SampleRelativeMetrics();
                Assert.NotNull(m);
                Assert.True(m!.Value.Distance >= 0);
            }
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void Load_missing_file_throws()
    {
        Assert.Throws<FileNotFoundException>(() =>
            HeadlessSession.Create(loadPath: Path.Combine(Path.GetTempPath(), "no-such-periapsis-save.cfg")));
    }

    [Fact]
    public void Load_plus_physics_throws()
    {
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-lp-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "x.cfg");
        try
        {
            var s = HeadlessSession.Create(preferDemoCraft: true);
            s.SaveFlightState(path);
            Assert.Throws<InvalidOperationException>(() =>
                HeadlessSession.Create(loadPath: path, physicsMode: true, burnSeconds: 0));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void Load_plus_craft_throws()
    {
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-lc-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "x.cfg");
        try
        {
            HeadlessSession.Create(preferDemoCraft: true).SaveFlightState(path);
            Assert.Throws<InvalidOperationException>(() =>
                HeadlessSession.Create(loadPath: path, craftPath: "content/demo-craft.craft"));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void Save_after_dock_writes_one_vessel()
    {
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-docksave-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "docked.cfg");
        try
        {
            var session = HeadlessSession.Create(
                preferDemoCraft: true,
                altitudeAboveSurface: 200_000,
                targetAlt: 200_000,
                targetPhaseDeg: 0,
                tryDock: true,
                dockDistance: 1000);
            session.Step(1.0);
            Assert.True(session.DockSucceeded);
            Assert.Equal(1, session.VesselCount);
            session.SaveFlightState(path);
            Assert.Single(FlightSave.FindVessels(File.ReadAllText(path)));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }
}
