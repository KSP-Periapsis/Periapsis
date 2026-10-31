// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text.RegularExpressions;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Periapsis.Sim.SpaceObjects;
using Periapsis.Sim.World;
using Xunit.Abstractions;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 688 (docs/41): asteroid vessels. The numbers are the ones of the saved asteroids: every one of the 269 in the install's 75 saves reads and writes back unchanged, spawned ones keep to the
/// install's untracked limits and the orbit ranges the saved ones show, the size class picks the drag cube, an untracked rock runs out and a tracked one does not.
/// </summary>
public class Asteroids688Tests
{
    private readonly ITestOutputHelper _out;

    public Asteroids688Tests(ITestOutputHelper output) => _out = output;

    // ---- the saved asteroids -------------------------------------------------------------------------------------------------------

    private static IEnumerable<string> StockSaves(string root) =>
        Directory.EnumerateFiles(Path.Combine(root, "saves"), "*.sfs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal);

    private static void Collect(IEnumerable<ConfigNode> nodes, List<ConfigNode> found)
    {
        foreach (var n in nodes)
        {
            if (n.Name == "VESSEL" && n.GetValues("type").Any(t => t.Trim() == "SpaceObject"))
                found.Add(n);
            else
                Collect(n.Nodes, found);
        }
    }

    private static readonly BodyRecord[] StockishBodies =
    {
        new(0, 1.1723328e18, 1e30, null),
        new(1, 3.5316e12, 84_159_286.0, 0, 600_000.0),
    };

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Every_saved_asteroid_of_the_installs_saves_reads_and_is_written_back_unchanged()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var files = StockSaves(root).ToList();
        var total = 0;
        var filesWith = 0;
        var stockFiles = 0;
        var loadedModules = 0;
        var tracked = 0;
        var other = 0;
        foreach (var file in files)
        {
            // docs/41's census is of the saves that shipped: the folders a player's own games add to the install (default, test, test2) are read and written too, but not counted.
            var relative = Path.GetRelativePath(Path.Combine(root, "saves"), file).Replace('\\', '/');
            var shipped = !relative.StartsWith("default/", StringComparison.Ordinal) && !relative.StartsWith("test/", StringComparison.Ordinal) && !relative.StartsWith("test2/", StringComparison.Ordinal);
            if (shipped)
                stockFiles++;
            var text = File.ReadAllText(file);
            if (!text.Contains("SpaceObject", StringComparison.Ordinal))
                continue;
            var parsed = ConfigParser.Parse(text);
            Assert.True(parsed.Success, file);
            var original = new List<ConfigNode>();
            Collect(parsed.File!.Nodes, original);
            if (original.Count == 0)
                continue;
            if (!shipped)
            {
                other += original.Count;
            }
            else
            {
                filesWith++;
                total += original.Count;
            }
            foreach (var node in original)
            {
                Assert.True(AsteroidState.TryFromNode(node, out var state), "reads: " + file);
                if (shipped && state!.Module is not null)
                    loadedModules++;
                if (shipped && state!.IsTracked)
                    tracked++;
            }

            // Through the world: loaded as asteroid vessels, saved again, read again: the same nodes.
            var world = SimWorld.FromFlightSave(text, StockishBodies);
            var kept = world.Vessels.Where(v => v.Kind == VesselKind.SpaceObject).ToList();
            Assert.Equal(original.Count, kept.Count + world.SkippedUnknownRef.Count(n => original.Any(o => o.GetValues("name").FirstOrDefault() == n)));
            // The craft of the saves are not what is tested (one stock save has a craft on a parabola the vessel writer refuses): only the asteroids go on.
            for (var i = world.Vessels.Count - 1; i >= 0; i--)
            {
                if (world.Vessels[i].Kind != VesselKind.SpaceObject)
                    world.RemoveVessel(i);
            }
            var written = ConfigParser.Parse(world.ToFlightSaveText());
            Assert.True(written.Success);
            var back = new List<ConfigNode>();
            Collect(written.File!.Nodes, back);
            Assert.Equal(kept.Count, back.Count);
            foreach (var node in back)
            {
                var source = original.First(o => o.GetValues("pid")[0] == node.GetValues("pid")[0] && o.GetValues("name")[0] == node.GetValues("name")[0]);
                Assert.True(ConfigTreeEquality.Equals(source, node), "unchanged: " + node.GetValues("name")[0] + " in " + file);
            }
        }
        _out.WriteLine($"{total} asteroid vessels in {filesWith} of {stockFiles} shipped saves ({files.Count} files in all, {other} more in the player's own folders); {loadedModules} carry module state, {tracked} read as tracked");
        Assert.Equal(269, total);
        Assert.Equal(37, filesWith);
        Assert.Equal(75, stockFiles);
        Assert.Equal(10, loadedModules);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void A_loaded_asteroid_keeps_its_module_numbers()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var file = StockSaves(root).First(f => f.Contains("Hard-", StringComparison.Ordinal) && f.EndsWith("persistent.sfs", StringComparison.Ordinal));
        var parsed = ConfigParser.Parse(File.ReadAllText(file));
        var nodes = new List<ConfigNode>();
        Collect(parsed.File!.Nodes, nodes);
        var jxb = nodes.Select(n => AsteroidState.TryFromNode(n, out var s) ? s! : null).First(s => s is { Name: "Ast. JXB-307" })!;
        Assert.Equal(0, jxb.SizeClass);
        Assert.Equal(39515447, jxb.Module!.Value.Seed);
        Assert.Equal("Procedural/PA_A", jxb.Module.Value.PrefabBaseUrl);
        Assert.Equal(2.0467855930328369, jxb.Module.Value.CurrentMassTonnes, 9);
        Assert.Equal(0.40935707092285156, jxb.Module.Value.MassThresholdTonnes, 9);
        Assert.Equal(0.839999974, jxb.Module.Value.DisplayAbundance, 9);
        Assert.Equal(2.0467855930328369, jxb.MassTonnes, 9);
        Assert.Equal(0.839999974, jxb.OreFraction, 9);
    }

    // ---- spawning ------------------------------------------------------------------------------------------------------------------

    private const double HomeSma = 13_599_840_256.0;

    [Fact]
    public void A_spawned_asteroid_keeps_to_the_ranges_the_saved_ones_show()
    {
        var sizes = new int[SpaceObjectRules.SizeClassCount];
        var names = new HashSet<string>();
        const int n = 6000;
        for (var i = 0; i < n; i++)
        {
            var a = AsteroidGenerator.Generate(20261027, i, 1_000_000.0, 0, HomeSma);
            var o = a.Orbit;
            var ratio = o.SemiMajorAxis / HomeSma;
            Assert.InRange(ratio, SpaceObjectRules.SmaRatioMin, SpaceObjectRules.SmaRatioMax);
            Assert.InRange(o.Eccentricity, 0.0, SpaceObjectRules.EccentricityMax);
            Assert.InRange(o.InclinationDegrees, 0.0, SpaceObjectRules.InclinationMaxDegrees);
            Assert.Equal(0, o.BodyRefId);
            Assert.InRange(a.Lifetime, SpaceObjectRules.LifetimeMinSeconds, SpaceObjectRules.RefTimeSeconds);
            Assert.Equal(SpaceObjectRules.RefTimeSeconds, a.RefTime);
            Assert.Equal(1_000_000.0, a.LastObservedTime);
            Assert.Equal(SpaceObjectRules.StateUntracked, a.DiscoveryState);
            Assert.False(a.IsTracked);
            Assert.Matches(new Regex(@"^Ast\. [A-Z]{3}-\d{3}$"), a.Name);
            Assert.Null(a.Module);
            Assert.Equal(SpaceObjectRules.StubMassTonnes, a.PartMassTonnes);
            sizes[a.SizeClass]++;
            names.Add(a.Pid);
        }
        Assert.Equal(n, names.Count);
        // The classes are drawn by the saved counts (18, 10, 44, 24, 35, 2, 3, 4, 2 of 142): each class's share within 25 % of its weight (small classes: within 0.01 of the share).
        var total = SpaceObjectRules.SizeWeights.Sum();
        for (var c = 0; c < sizes.Length; c++)
        {
            var expected = SpaceObjectRules.SizeWeights[c] / total;
            var actual = sizes[c] / (double)n;
            Assert.True(System.Math.Abs(actual - expected) <= System.Math.Max(0.01, expected * 0.25), $"class {c}: {actual:F3} against {expected:F3}");
        }
        _out.WriteLine("shares " + string.Join(", ", sizes.Select(s => (s / (double)n).ToString("F3"))));
    }

    [Fact]
    public void The_same_game_seed_and_count_make_the_same_asteroid()
    {
        var a = AsteroidGenerator.Generate(77, 5, 12_345.0, 0, HomeSma);
        var b = AsteroidGenerator.Generate(77, 5, 12_345.0, 0, HomeSma);
        Assert.True(ConfigTreeEquality.Equals(a.Node, b.Node));
        var c = AsteroidGenerator.Generate(78, 5, 12_345.0, 0, HomeSma);
        var d = AsteroidGenerator.Generate(77, 6, 12_345.0, 0, HomeSma);
        Assert.False(ConfigTreeEquality.Equals(a.Node, c.Node));
        Assert.False(ConfigTreeEquality.Equals(a.Node, d.Node));
    }

    [Theory]
    [InlineData(0, 0.0, 3)]
    [InlineData(1, 0.0, 2)]
    [InlineData(3, 5_000.0, 0)]
    [InlineData(3, 0.0, 1)]
    [InlineData(9, 0.0, 1)]
    [InlineData(10, 0.0, 0)]
    [InlineData(2, 5_000.0, 1)]
    public void The_spawn_pass_makes_what_the_limits_ask(int untracked, double nextSpawnUt, int expected)
    {
        // The clock is at 1,000: a next spawn time of 5,000 is in the future, 0 has come.
        Assert.Equal(expected, SpaceObjectScenario.SpawnsDue(1_000.0, untracked, nextSpawnUt));
        Assert.True(SpaceObjectRules.HomeMaxUntracked >= untracked + expected);
    }

    [Fact]
    public void The_wait_to_the_next_spawn_lies_in_the_band_the_saves_show()
    {
        for (var i = 0; i < 2000; i++)
            Assert.InRange(SpaceObjectScenario.NextInterval(123, i), SpaceObjectRules.SpawnIntervalMinSeconds, SpaceObjectRules.SpawnIntervalMaxSeconds);
    }

    // ---- size classes --------------------------------------------------------------------------------------------------------------

    [Trait("Tier", "Install")]
    [InstallFact]
    public void The_size_class_picks_the_drag_cube_of_the_installs_part()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var path = Path.Combine(root, "PartDatabase.cfg");
        if (!File.Exists(path))
            return;
        var cubes = DragCubeSet.ParseFile(path);
        var part = cubes.Parts.Single(p => p.Url.EndsWith("/PotatoRoid", StringComparison.Ordinal));
        var comet = cubes.Parts.Single(p => p.Url.EndsWith("/PotatoComet", StringComparison.Ordinal));
        double[] sizes = { 2.5, 6, 13, 20.5, 35, 58.38, 97.3, 162.12, 270.2 };
        Assert.Equal(SpaceObjectRules.SizeClassCount, part.ByLabel.Count);
        for (var size = 0; size < SpaceObjectRules.SizeClassCount; size++)
        {
            var label = SpaceObjectRules.DragCubeLabel(size);
            Assert.Equal("Type" + (char)('A' + size), label);
            Assert.True(part.ByLabel.TryGetValue(label, out var cube), label);
            // The install's PartDatabase.cfg rounds to four figures (the part's own cfg says 162.12 for class H; the database 162.1).
            Assert.InRange(cube!.Extent.X, sizes[size] - 0.05, sizes[size] + 0.05);
            Assert.InRange(cube.Extent.Y, sizes[size] - 0.05, sizes[size] + 0.05);
            Assert.InRange(cube.Extent.Z, sizes[size] - 0.05, sizes[size] + 0.05);
            Assert.True(comet.ByLabel.ContainsKey(label));
        }
        Assert.Equal("TypeA", SpaceObjectRules.DragCubeLabel(-3));
        Assert.Equal("TypeI", SpaceObjectRules.DragCubeLabel(40));
        // Class areas grow with the class (docs/41 §1.1): A < B < ... < I.
        for (var size = 1; size < SpaceObjectRules.SizeClassCount; size++)
            Assert.True(part.ByLabel[SpaceObjectRules.DragCubeLabel(size)].XA.Area > part.ByLabel[SpaceObjectRules.DragCubeLabel(size - 1)].XA.Area);
    }

    [Fact]
    public void The_mass_rule_covers_the_four_loaded_saved_masses()
    {
        // (class, saved mass in tonnes) of the four objects that carry module state (docs/41 §3.3).
        (int Size, double Mass)[] saved = { (0, 2.0467855930328369), (2, 10.451), (2, 30.884), (4, 1192.37) };
        foreach (var (size, mass) in saved)
        {
            var low = SpaceObjectRules.MassTonnes(size, 0.0);
            var high = SpaceObjectRules.MassTonnes(size, 1.0);
            Assert.True(mass >= low && mass <= high, $"class {size}: {mass} t outside {low:F2} to {high:F2} t");
        }
        // A bigger class is bigger and, at the same fill, heavier.
        for (var size = 1; size < SpaceObjectRules.SizeClassCount; size++)
        {
            Assert.True(SpaceObjectRules.Radius(size) > SpaceObjectRules.Radius(size - 1));
            Assert.True(SpaceObjectRules.MassTonnes(size, 0.5) > SpaceObjectRules.MassTonnes(size - 1, 0.5));
        }
        // The ore share of a rock not loaded yet lies between the part's low and high range (80 to 95 percent).
        for (var seed = 0; seed < 500; seed++)
            Assert.InRange(SpaceObjectRules.OreFraction(seed), 0.80, 0.95);
    }

    [Fact]
    public void A_rock_shape_is_closed_unit_sized_and_the_same_for_a_seed()
    {
        var a = RockShape.Build(31337);
        var b = RockShape.Build(31337);
        Assert.Equal(642, a.Positions.Length);
        Assert.Equal(1280 * 3, a.Triangles.Length);
        Assert.Equal(a.Positions, b.Positions);
        Assert.NotEqual(a.Positions, RockShape.Build(31338).Positions);
        Assert.Equal(1.0, a.Positions.Max(p => p.Magnitude), 9);
        // Closed: every edge is used by two triangles (Euler: 642 - 1920 + 1280 = 2).
        var edges = new Dictionary<(int, int), int>();
        for (var t = 0; t < a.Triangles.Length; t += 3)
        {
            for (var k = 0; k < 3; k++)
            {
                int u = a.Triangles[t + k], v = a.Triangles[t + (k + 1) % 3];
                var key = u < v ? (u, v) : (v, u);
                edges[key] = edges.GetValueOrDefault(key) + 1;
            }
        }
        Assert.Equal(1920, edges.Count);
        Assert.All(edges.Values, c => Assert.Equal(2, c));
        // Outward normals, unit length.
        for (var i = 0; i < a.Positions.Length; i++)
        {
            Assert.Equal(1.0, a.Normals[i].Magnitude, 6);
            Assert.True(Vec3.Dot(a.Normals[i], a.Positions[i]) > 0.0);
        }
        // The shape is a rock, not a ball: the farthest point is well beyond the nearest.
        Assert.True(a.Positions.Min(p => p.Magnitude) < 0.85);
    }

    // ---- the state of an asteroid --------------------------------------------------------------------------------------------------

    [Fact]
    public void An_untracked_asteroid_runs_out_and_a_tracked_one_does_not()
    {
        var a = AsteroidGenerator.Generate(5, 1, 100.0, 0, HomeSma);
        Assert.Equal(100.0 + a.Lifetime, a.ExpiresAt, 6);
        Assert.False(a.IsExpired(100.0 + a.Lifetime - 1.0));
        Assert.True(a.IsExpired(100.0 + a.Lifetime));
        var tracked = a.WithDiscovery(SpaceObjectRules.StateTracked, 500.0);
        Assert.True(tracked.IsTracked);
        Assert.False(tracked.IsExpired(1e12));
        Assert.Equal(29, tracked.DiscoveryState);
        Assert.Equal(500.0, tracked.LastObservedTime);
        // Only the discovery state, the observation time and the vessel's lct changed in the node.
        Assert.False(ConfigTreeEquality.Equals(a.Node, tracked.Node));
        Assert.Equal(a.Node.Children.Count, tracked.Node.Children.Count);
        var untracked = tracked.WithDiscovery(SpaceObjectRules.StateUntracked, 900.0);
        Assert.False(untracked.IsTracked);
        Assert.Equal(900.0 + a.Lifetime, untracked.ExpiresAt, 6);
        // The original is untouched.
        Assert.Equal(1, a.DiscoveryState);
        Assert.Equal(100.0, a.LastObservedTime);
        Assert.Equal("Ast. X", a.WithName("Ast. X").Name);
        Assert.Equal("Ast. X", a.WithName("Ast. X").Node.GetValues("name")[0]);
        Assert.True(SpaceObjectRules.IsTracked(-1));
        Assert.False(SpaceObjectRules.IsTracked(0));
        Assert.False(SpaceObjectRules.IsTracked(1));
    }

    // ---- in a session --------------------------------------------------------------------------------------------------------------

    private static DemoFreePlaySession? Orbiter(bool spawning = true)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        var session = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = Path.Combine(root, "Ships", "VAB", "Kerbal X.craft"),
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), SpawnOnPad = true, SpawnSpaceObjects = spawning,
        }).Session;
        session.SetResourceSeed(424242);
        return session;
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void A_game_that_spawns_holds_the_untracked_count_inside_the_limits_for_a_long_time()
    {
        var s = Orbiter();
        if (s is null)
            return;
        s.Step(0.02);
        Assert.Equal(SpaceObjectRules.HomeMinUntracked, s.UntrackedSpaceObjectCount());
        var seen = new HashSet<string>();
        var maxSeen = 0;
        var ut = s.World.UniversalTime;
        var home = s.World.Bodies.First(b => b.Id == s.PadBodyId);
        var homeSma = home.Ephemeris!.Value.Elements.SemiMajorAxis;
        for (var step = 0; step < 400; step++)
        {
            ut += 7_000.0;
            s.World.SetUniversalTime(ut);
            s.Step(0.02);
            var count = s.UntrackedSpaceObjectCount();
            maxSeen = System.Math.Max(maxSeen, count);
            Assert.InRange(count, SpaceObjectRules.HomeMinUntracked, SpaceObjectRules.HomeMaxUntracked);
            for (var i = 0; i < s.World.Vessels.Count; i++)
            {
                if (s.SpaceObjectAt(i) is not { } a)
                    continue;
                seen.Add(a.Pid);
                Assert.False(a.IsExpired(s.World.UniversalTime));
                if (!a.IsComet) // plan 799: a comet's orbit is its type's, not the asteroids' belt
                    Assert.InRange(a.Orbit.SemiMajorAxis / homeSma, SpaceObjectRules.SmaRatioMin, SpaceObjectRules.SmaRatioMax);
                Assert.Equal(home.ParentId, a.Orbit.BodyRefId);
                Assert.Equal(VesselKind.SpaceObject, s.World.Vessels[i].Kind);
            }
        }
        _out.WriteLine($"{seen.Count} distinct asteroids over {400 * 7000 / 21600} days, at most {maxSeen} untracked at once");
        Assert.True(seen.Count > 20);
        Assert.True(maxSeen > SpaceObjectRules.HomeMinUntracked);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void A_game_that_does_not_spawn_has_no_asteroids_and_the_pass_costs_nothing_between_events()
    {
        var s = Orbiter(spawning: false);
        if (s is null)
            return;
        var count = s.World.Vessels.Count;
        for (var i = 0; i < 100; i++)
            s.Step(0.02);
        Assert.Equal(count, s.World.Vessels.Count);
        Assert.Equal(0, s.UntrackedSpaceObjectCount());

        var on = Orbiter();
        on!.Step(0.02);
        var work = on.SpaceObjectWorkUt;
        Assert.True(work > on.World.UniversalTime);
        // Stepping a second does not run the pass again: its time has not come.
        var before = on.World.Vessels.Count;
        for (var i = 0; i < 50; i++)
            on.Step(0.02);
        Assert.Equal(work, on.SpaceObjectWorkUt);
        Assert.Equal(before, on.World.Vessels.Count);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Tracking_keeps_an_asteroid_and_the_station_lists_it_as_an_unknown_object_until_then()
    {
        var s = Orbiter();
        if (s is null)
            return;
        s.Step(0.02);
        var rows = TrackingStationModel.Rows(s.VesselList());
        var asteroids = rows.Where(r => TrackingStationModel.ClassOf(r) == TrackingClass.Asteroid).ToList();
        Assert.Equal(SpaceObjectRules.HomeMinUntracked, asteroids.Count);
        Assert.Equal(asteroids.Count, TrackingStationModel.Counts(rows)[(int)TrackingFilter.Asteroids]);
        Assert.Equal(rows.Count, TrackingStationModel.Counts(rows)[(int)TrackingFilter.All]);
        var first = asteroids[0];
        Assert.Equal("Unknown Object", TrackingStationModel.DisplayName(first));
        Assert.Equal("unknown object", TrackingStationModel.TypeText(first));
        Assert.NotNull(TrackingStationRules.Fly(first));
        Assert.NotNull(TrackingStationRules.Recover(first, s.PadBodyId));
        Assert.NotNull(TrackingStationRules.Terminate(first));
        Assert.Equal("Track", TrackingStationRules.TrackText(first));
        var info = TrackingStationModel.InfoRows(first, s.TrackingInfoFor(first.Index)!);
        Assert.Contains(("Mass", "unknown"), info);
        Assert.Contains(("Speed", "unknown"), info);
        Assert.Contains(info, l => l.Caption == "Size class");
        Assert.Contains(info, l => l.Caption == "Time left");

        var name = s.World.Vessels[first.Index].Vessel.Name;
        Assert.Null(s.SetSpaceObjectTracked(first.Index, true));
        var tracked = TrackingStationModel.Rows(s.VesselList()).First(r => r.Index == first.Index);
        Assert.Equal(name, TrackingStationModel.DisplayName(tracked));
        Assert.Equal("asteroid", TrackingStationModel.TypeText(tracked));
        Assert.Equal("Stop tracking", TrackingStationRules.TrackText(tracked));
        var infoAfter = TrackingStationModel.InfoRows(tracked, s.TrackingInfoFor(first.Index)!);
        Assert.Contains(infoAfter, l => l.Caption == "Mass" && l.Value.EndsWith(" t", StringComparison.Ordinal));
        Assert.Contains(infoAfter, l => l.Caption == "Period");
        Assert.Equal(SpaceObjectRules.HomeMinUntracked - 1, s.UntrackedSpaceObjectCount());
        Assert.NotNull(s.SwitchRefusal(first.Index));

        // A tracked object outlives its lifetime; the pass tops the untracked ones up around it.
        s.World.SetUniversalTime(s.World.UniversalTime + 5_000_000.0);
        s.Step(0.02);
        Assert.NotNull(s.SpaceObjectAt(s.World.Vessels.ToList().FindIndex(v => v.Vessel.Name == name)));
        Assert.Equal(SpaceObjectRules.HomeMinUntracked, s.UntrackedSpaceObjectCount());
        // Rename goes into the saved node.
        var index = s.World.Vessels.ToList().FindIndex(v => v.Vessel.Name == name);
        Assert.Null(s.RenameVesselTo(index, "Big Rock"));
        Assert.Equal("Big Rock", s.SpaceObjectAt(index)!.Name);
        Assert.Contains("Big Rock", s.World.ToFlightSaveText(), StringComparison.Ordinal);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void A_games_asteroids_survive_a_save_and_a_load_and_the_spawner_goes_on_where_it_stopped()
    {
        var s = Orbiter();
        if (s is null)
            return;
        s.Step(0.02);
        s.World.SetUniversalTime(s.World.UniversalTime + 30_000.0);
        s.Step(0.02);
        Assert.Null(s.SetSpaceObjectTracked(s.World.Vessels.ToList().FindIndex(v => v.Kind == VesselKind.SpaceObject), true));
        var text = s.World.ToFlightSaveText();
        var loaded = SimWorld.FromFlightSave(text, s.World.Bodies);
        var before = s.World.Vessels.Where(v => v.Kind == VesselKind.SpaceObject).Select(v => v.SpaceObject!.Node).ToList();
        var after = loaded.Vessels.Where(v => v.Kind == VesselKind.SpaceObject).Select(v => v.SpaceObject!.Node).ToList();
        Assert.Equal(before.Count, after.Count);
        for (var i = 0; i < before.Count; i++)
            Assert.True(ConfigTreeEquality.Equals(before[i], after[i]));
        Assert.Equal(SpaceObjectScenario.ReadSpawnCount(s.World.ResourceScenario), SpaceObjectScenario.ReadSpawnCount(loaded.ResourceScenario));
        Assert.Equal(SpaceObjectScenario.ReadNextSpawn(s.World.ResourceScenario), SpaceObjectScenario.ReadNextSpawn(loaded.ResourceScenario));
        Assert.True(SpaceObjectScenario.ReadSpawnCount(loaded.ResourceScenario) >= SpaceObjectRules.HomeMinUntracked);
        // The clock was not moved by the asteroids' own epochs.
        Assert.Equal(s.World.UniversalTime, loaded.UniversalTime, 3);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void An_asteroid_moves_on_its_orbit_without_stepping_and_never_becomes_the_controlled_vessel()
    {
        var s = Orbiter();
        if (s is null)
            return;
        s.Step(0.02);
        var index = s.World.Vessels.ToList().FindIndex(v => v.Kind == VesselKind.SpaceObject);
        var home = s.World.Bodies.First(b => b.Id == s.World.Vessels[index].Vessel.DominantBodyId);
        var elements = s.World.Vessels[index].Vessel.Elements;
        var ut = s.World.UniversalTime;
        s.World.AdvanceRails(5_000_000.0, 1.0);
        Assert.Equal(ut + 5_000_000.0, s.World.Vessels[index].Vessel.UniversalTime, 3);
        Assert.Equal(elements, s.World.Vessels[index].Vessel.Elements);
        var expected = Periapsis.Sim.Orbit.TwoBody.StateFromElements(home.Mu, elements, ut + 5_000_000.0);
        Assert.Equal(expected.Position.X, s.World.Vessels[index].Vessel.RelativeState(home.Mu).Position.X, 3);
        Assert.Equal(0, DemoFreePlaySession.PrimaryVesselIndex);
        Assert.NotEqual(VesselKind.SpaceObject, s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Kind);
    }
}
