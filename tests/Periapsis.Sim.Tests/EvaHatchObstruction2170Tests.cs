// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 2170: with the reference install (stock, or the modded install through the native host), a person cannot go outside through a hatch with a Modular Girder Segment (`trussPiece1x`) radially
/// attached over it, for every crewed part that has a hatch; and the same parts' hatches read clear with nothing attached (the rule must not close a clear hatch).
/// </summary>
[Trait("Tier", "Install")]
[Trait("Tier", "Slow")]
public class EvaHatchObstruction2170Tests
{
    private const string Girder = "trussPiece1x";
    private readonly ITestOutputHelper _out;

    public EvaHatchObstruction2170Tests(ITestOutputHelper output) => _out = output;

    private static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    private static Vec3 BodyToAssembly(Vec3 body)
    {
        var result = Vec3.Zero;
        foreach (var axis in new[] { Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ })
            result += axis * Vec3.Dot(body, CraftAssembly.AssemblyToBodyPosition(axis));
        return result;
    }

    private static Quat TurnYTo(Vec3 a)
    {
        a = a.Normalized;
        var cross = Vec3.Cross(Vec3.UnitY, a);
        if (cross.SqrMagnitude < 1e-12)
            return Vec3.Dot(Vec3.UnitY, a) > 0 ? Quat.Identity : Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI);
        return Quat.FromAxisAngle(cross.Normalized, System.Math.Acos(System.Math.Clamp(Vec3.Dot(Vec3.UnitY, a), -1.0, 1.0)));
    }

    private static string CraftText(string pod, Vec3? girderPos, Quat girderRot)
    {
        var text = "ship = T\nversion = 1.6.0\ntype = VAB\nPART\n{\n\tpart = " + pod + "_1\n\tpos = 0,0,0\n\trot = 0,0,0,1\n\tmir = 1,1,1\n}\n";
        if (girderPos is { } p)
            text += "PART\n{\n\tpart = " + Girder + "_2\n\tpos = " + F(p.X) + "," + F(p.Y) + "," + F(p.Z) + "\n\trot = " + F(girderRot.X) + "," + F(girderRot.Y) + "," + F(girderRot.Z) + "," + F(girderRot.W) + "\n\tmir = 1,1,1\n}\n";
        return text;
    }

    private static DemoFreePlaySession Session(string root, string craftText, BootstrapData data)
    {
        var dir = Path.Combine(TestTemp.Root, "periapsis-hatch2170-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "t.craft");
        File.WriteAllText(path, craftText);
        return FlightSessionBootstrap.Create(new FlightSessionRequest { InstallRoot = root, CraftPath = path, SpawnOnPad = true, Data = data }).Session;
    }

    [InstallFact]
    public void A_girder_over_a_hatch_blocks_it_and_a_hatch_with_nothing_over_it_is_clear()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot!;
        var data = BootstrapData.Fresh(root, parallel: true);
        var probe = Session(root, CraftText("mk1pod.v2", null, Quat.Identity), data);
        var airlocks = probe.AirlocksByPartName!;
        var catalogue = data.Parts.Value!.Parts;
        var crewed = catalogue.Where(p => probe.CrewCapacityOf(p.Name) > 0 && airlocks.ContainsKey(p.Name.Replace('.', '_'))).Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
        _out.WriteLine($"crewed parts with a hatch: {crewed.Count}");
        Assert.True(crewed.Count >= 10, "too few crewed parts with a hatch to mean anything");

        var clearBlocked = new List<string>();
        var girderClear = new List<string>();
        var girderRefusedEva = 0;
        foreach (var name in crewed)
        {
            var hatch = airlocks[name.Replace('.', '_')];
            var outward = new Vec3(hatch.Outward.X, hatch.Outward.Y, hatch.Outward.Z).Normalized;
            var point = new Vec3(hatch.Position.X, hatch.Position.Y, hatch.Position.Z);

            var alone = Session(root, CraftText(name, null, Quat.Identity), data);
            var podId = alone.World.Vessels[0].AssemblyParts!.Single(p => p.PartName == name).PartInstanceId;
            if (alone.HatchBlocker(0, podId) is { } by)
                clearBlocked.Add(name + " <- " + by);

            // The girder's end (its attach node, 0.559 m from its middle along its Y) on the hull at the hatch, its length along the way out: radially attached over the hatch.
            var along = BodyToAssembly(outward);
            var middle = BodyToAssembly(point) + along * 0.5593;
            var with = Session(root, CraftText(name, middle, TurnYTo(along)), data);
            var id = with.World.Vessels[0].AssemblyParts!.Single(p => p.PartName == name).PartInstanceId;
            var blocker = with.HatchBlocker(0, id);
            _out.WriteLine($"{name}: hatch ({F(point.X)},{F(point.Y)},{F(point.Z)}) out ({F(outward.X)},{F(outward.Y)},{F(outward.Z)}) girder blocks={blocker is not null}");
            if (blocker is null)
                girderClear.Add(name);
            else if (with.GoEva(with.PrimaryCrew.Values.First(n => n.Count > 0)[0]) == ActionText.HatchObstructed)
                girderRefusedEva++;
        }
        _out.WriteLine($"hatches read blocked with nothing attached: {clearBlocked.Count} of {crewed.Count}: {string.Join("; ", clearBlocked)}");
        _out.WriteLine($"hatches a girder over them does not block: {girderClear.Count} of {crewed.Count}: {string.Join(", ", girderClear)}");
        _out.WriteLine($"Go EVA refused with a girder over the hatch: {girderRefusedEva}");
        Assert.Empty(clearBlocked);
        Assert.Empty(girderClear);
        Assert.Equal(crewed.Count, girderRefusedEva);
    }

    /// <summary>The install's own crafts: how many crewed hatches read blocked (the rule must not close the clear hatches of the stock designs).</summary>
    [InstallFact]
    public void Few_hatches_of_the_installs_own_crafts_read_blocked()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot!;
        var data = BootstrapData.Fresh(root, parallel: true);
        var hatches = 0;
        var blocked = new List<string>();
        var crafts = 0;
        foreach (var folder in new[] { "VAB", "SPH" })
        {
            var dir = Path.Combine(root, "Ships", folder);
            if (!Directory.Exists(dir))
                continue;
            foreach (var path in Directory.EnumerateFiles(dir, "*.craft").OrderBy(p => p, StringComparer.Ordinal))
            {
                var session = FlightSessionBootstrap.Create(new FlightSessionRequest { InstallRoot = root, CraftPath = path, SpawnOnPad = true, Data = data }).Session;
                crafts++;
                foreach (var part in session.World.Vessels[0].AssemblyParts!.Where(p => session.CrewCapacityOf(p.PartName) > 0 && session.AirlocksByPartName!.ContainsKey(p.PartName.Replace('.', '_'))))
                {
                    hatches++;
                    if (session.HatchBlocker(0, part.PartInstanceId) is { } by2)
                        blocked.Add($"{Path.GetFileNameWithoutExtension(path)}: {part.PartName} <- {session.World.Vessels[0].AssemblyParts!.First(p => p.PartInstanceId == by2).PartName}");
                }
            }
        }
        _out.WriteLine($"stock crafts {crafts}, crewed hatches {hatches}, read blocked {blocked.Count}");
        foreach (var line in blocked)
            _out.WriteLine("  " + line);
        Assert.True(hatches >= 10);
        Assert.True(blocked.Count <= hatches / 10, $"{blocked.Count} of {hatches} hatches read blocked");
    }

    /// <summary>Prints the craft file of a pod with one girder over its hatch (for a harness run); not an assertion.</summary>
    [InstallTheory]
    [InlineData("mk1pod.v2")]
    [InlineData("landerCabinSmall")]
    public void The_craft_text_with_a_girder_over_the_hatch(string pod)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot!;
        var data = BootstrapData.Fresh(root, parallel: true);
        var probe = Session(root, CraftText("mk1pod.v2", null, Quat.Identity), data);
        var hatch = probe.AirlocksByPartName![pod.Replace('.', '_')];
        var outward = new Vec3(hatch.Outward.X, hatch.Outward.Y, hatch.Outward.Z).Normalized;
        var along = BodyToAssembly(outward);
        var middle = BodyToAssembly(new Vec3(hatch.Position.X, hatch.Position.Y, hatch.Position.Z)) + along * 0.5593;
        _out.WriteLine("CRAFT-BEGIN\n" + CraftText(pod, middle, TurnYTo(along)) + "CRAFT-END");
    }
}
