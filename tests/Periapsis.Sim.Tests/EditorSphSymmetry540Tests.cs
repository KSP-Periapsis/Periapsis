// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 540: symmetry copies of surface-mounted parts on a fuselage in both buildings. A radial copy is the primary turned about the parent's axis; a mirror copy is the reflection of the
/// primary's frame with the part's own axis (<see cref="EditorPlacement.MirrorNegatedAxis"/>) negated, which the stock craft files fit (<see cref="Stock_mirror_pairs_follow_the_negated_axis_rule"/>).
/// </summary>
[Trait("Tier", "Install")]
public class EditorSphSymmetry540Tests
{
    private readonly ITestOutputHelper _out;

    public EditorSphSymmetry540Tests(ITestOutputHelper output) => _out = output;

    private static readonly string[] PartNames =
        { "GearFixed", "StandardCtrlSrf", "basicFin", "structuralWing", "RCSBlock_v2", "radialDecoupler", "ladder1", "solarPanels1", "smallRadialEngine", "GearSmall", "roverWheel1" };

    private static PartCatalogue Catalogue()
    {
        var root = KspCorpus.InstallRoot!;
        return InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
    }

    private static Vec3 Reflect(Vec3 v, Vec3 n) => v - n * (2.0 * Vec3.Dot(v, n));

    private static string Fmt(Vec3 v) => FormattableString.Invariant($"({v.X:F2},{v.Y:F2},{v.Z:F2})");

    /// <summary>Runs one case; returns null when it holds, else what failed.</summary>
    private static string? Check(EditorFacility facility, EditorSymmetryMethod method, int count, PartDefinition part, Vec3 normal, bool withRule, out int copyCount)
    {
        copyCount = 0;
        if (!EditorPlacement.TryGetSurfaceNode(part.GetAttachmentNodes(), out var node))
            return null;
        var draft = new EditorAssemblyDraft(facility);
        var tank = draft.PlaceRoot("fuselage");
        draft.ToolMethod = method;
        draft.RadialCount = count;
        var up = EditorFacilityFrame.SphRoot.Inverse.Rotate(Vec3.UnitY);
        if (facility == EditorFacility.VAB)
            up = Vec3.UnitY;
        var hit = new EditorSurfaceHit(normal * 0.625 + new Vec3(0, 0.2, 0), normal);
        var primary = EditorSurfaceAttach.GhostPose(Pose.Identity, hit, node, null, 0, Quat.Identity);
        var negatedCode = EditorPlacement.MirrorNegatedAxis(part);
        var negated = EditorSymmetry.AxisOf(negatedCode);
        var copies = EditorSymmetryCopies.Collect(draft, tank, true, primary, up, null, EditorPlacement.KeepsForwardWhenMirrored(part), EditorPlacement.SurfaceNodeDirection(part), withRule ? negatedCode : null);
        copyCount = copies.Count;
        if (method == EditorSymmetryMethod.Mirror && count > 2)
        {
            if (copies.Count != count - 1)
                return $"{copies.Count} copies, expected {count - 1}";
            for (var k = 1; k < count; k++)
            {
                var turn = Quat.FromAxisAngle(Vec3.UnitY, -2.0 * System.Math.PI * k / count);
                var want = new Pose(turn.Rotate(primary.Position), (turn * primary.Rotation).Normalized);
                var got = copies[k - 1].Pose;
                if ((got.Position - want.Position).Magnitude > 1e-6)
                    return $"copy {k} at {Fmt(got.Position)}, expected {Fmt(want.Position)}";
                foreach (var axis in new[] { Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ })
                {
                    if ((got.Rotation.Rotate(axis) - want.Rotation.Rotate(axis)).Magnitude > 1e-6)
                        return $"copy {k} axis {Fmt(axis)} to {Fmt(got.Rotation.Rotate(axis))}, expected {Fmt(want.Rotation.Rotate(axis))}";
                }
            }
            return null;
        }

        // Plan 560: Radial 2x is plan 558's fixed reflection plane: the SPH's vertical plane along the craft (normal across the fuselage's lateral axis), the VAB's vertical plane through the rocket's axis (normal X).
        // Mirror puts the twin on the opposite side of the axis (the half turn's position), its frame the primary's reflected across the plane perpendicular to the girth offset.
        var plane = facility == EditorFacility.SPH ? Vec3.Cross(Vec3.UnitY, up).Normalized : Vec3.UnitX;
        var wantPos0 = new Vec3(primary.Position.X, primary.Position.Y, primary.Position.Z);
        // Plan 633b: in the spaceplane hangar Mirror 2x is the same vertical-plane reflection as Radial 2x; the opposite-side rule is the assembly building's.
        if (method == EditorSymmetryMethod.Mirror && facility == EditorFacility.VAB)
        {
            var axis = facility == EditorFacility.SPH ? Vec3.UnitY : up;
            var girth = primary.Position - axis * Vec3.Dot(primary.Position, axis);
            if (girth.SqrMagnitude < 1e-12)
                return copies.Count == 0 ? null : "copy on the axis";
            plane = girth.Normalized;
            wantPos0 = primary.Position - girth * 2.0;
            if (copies.Count != 1)
                return $"{copies.Count} copies, expected 1";
            var t = copies[0].Pose;
            if ((t.Position - wantPos0).Magnitude > 1e-6)
                return $"mirror twin at {Fmt(t.Position)}, expected {Fmt(wantPos0)}";
            for (var i = 0; i < 3; i++)
            {
                var local = i == 0 ? Vec3.UnitX : i == 1 ? Vec3.UnitY : Vec3.UnitZ;
                var image = primary.Rotation.Rotate(local);
                if (i == negated)
                    image = -image;
                var want = Reflect(image, plane);
                if ((t.Rotation.Rotate(local) - want).Magnitude > 1e-6)
                    return $"mirror twin axis {"XYZ"[i]} to {Fmt(t.Rotation.Rotate(local))}, expected {Fmt(want)}";
            }
            return null;
        }
        if (copies.Count == 0)
            return System.Math.Abs(Vec3.Dot(primary.Position, plane)) < 1e-4 ? null : "no copy";
        var twin = copies[0].Pose;
        var wantPos = new Vec3(primary.Position.X, primary.Position.Y, primary.Position.Z);
        wantPos = wantPos - plane * (2.0 * Vec3.Dot(wantPos, plane));
        if ((twin.Position - wantPos).Magnitude > 1e-6)
            return $"twin at {Fmt(twin.Position)}, expected {Fmt(wantPos)}";
        // The twin's frame is the primary's reflected, with the part's own axis negated.
        for (var i = 0; i < 3; i++)
        {
            var local = i == 0 ? Vec3.UnitX : i == 1 ? Vec3.UnitY : Vec3.UnitZ;
            var image = primary.Rotation.Rotate(local);
            if (i == negated)
                image = -image;
            var want = Reflect(image, plane);
            var got = twin.Rotation.Rotate(local);
            if ((got - want).Magnitude > 1e-6)
                return $"twin axis {"XYZ"[i]} to {Fmt(got)}, expected {Fmt(want)}";
        }
        return null;
    }

    private static IEnumerable<(EditorFacility, EditorSymmetryMethod, int, string, Vec3)> Cases(PartCatalogue cat)
    {
        var normals = new Dictionary<string, Vec3>
        {
            ["side"] = new Vec3(1, 0, 0),
            ["top"] = new Vec3(0, 0, -1),
            ["45deg"] = new Vec3(1, 0, -1).Normalized,
        };
        foreach (var facility in new[] { EditorFacility.VAB, EditorFacility.SPH })
        foreach (var (method, counts) in new[] { (EditorSymmetryMethod.Radial, new[] { 2 }), (EditorSymmetryMethod.Mirror, new[] { 2, 3, 4 }) })
        foreach (var count in counts)
        foreach (var name in PartNames)
        foreach (var (label, n) in normals)
            if (cat.ByName.ContainsKey(name))
                yield return (facility, method, count, $"{name} {label}", n);
    }

    private (int Total, List<string> Failures) Sweep(bool withRule)
    {
        var cat = Catalogue();
        var failures = new List<string>();
        var total = 0;
        foreach (var (facility, method, count, label, normal) in Cases(cat))
        {
            var part = cat.ByName[label.Split(' ')[0]];
            total++;
            var why = Check(facility, method, count, part, normal, withRule, out _);
            if (why != null)
                failures.Add($"| {facility} | {method} {count}x | {label} | {why} |");
        }
        return (total, failures);
    }

    [InstallFact]
    public void Sweep_of_radial_and_mirror_copies_in_both_buildings()
    {
        if (KspCorpus.InstallRoot == null)
            return;
        var before = Sweep(false);
        _out.WriteLine($"BEFORE (no per-part negated axis): {before.Failures.Count} of {before.Total} fail");
        foreach (var f in before.Failures)
            _out.WriteLine("BEFORE " + f);
        var after = Sweep(true);
        _out.WriteLine($"AFTER: {after.Failures.Count} of {after.Total} fail");
        foreach (var f in after.Failures)
            _out.WriteLine("AFTER " + f);
        Assert.Empty(after.Failures);
    }

    [InstallFact]
    public void Stock_mirror_pairs_follow_the_negated_axis_rule()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        int total = 0, hit = 0;
        foreach (var file in Directory.EnumerateFiles(root, "*.craft", SearchOption.AllDirectories))
        {
            var load = EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(File.ReadAllText(file)), catalogue);
            if (load is not EditorAssemblyDraftCraftLoader.LoadResult.Success ok)
                continue;
            var d = ok.Draft;
            var seen = new HashSet<string>();
            foreach (var e in d.Entries)
            {
                if (e.SymmetryGroupId is not { Length: > 0 } g || !seen.Add(g) || !d.TryGetGroupSymmetryMethod(g, out var m) || m != EditorSymmetryMethod.Mirror)
                    continue;
                var mem = d.GetGroupMembers(e.EntryId);
                if (mem.Count != 2 || !catalogue.ByName.TryGetValue(mem[0].PartName, out var def))
                    continue;
                var p = mem[0].AssemblyPose;
                var q = mem[1].AssemblyPose;
                var n = q.Position - p.Position;
                if (n.SqrMagnitude < 1e-6)
                    continue;
                total++;
                // The bare rule (plan 561 adds a guard for a part rolled so the negated axis lies along the fuselage, which this corpus fit must not see): the reflected frame with the part's axis negated.
                var negatedByRule = EditorPlacement.StockMirrorNegatedAxis(def); // the original's pairs, before plan 633's gear exception
                var nn = n.Normalized;
                var axesOf = new[] { Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ };
                var cols = new Vec3[3];
                for (var a = 0; a < 3; a++)
                {
                    var image = p.Rotation.Rotate(axesOf[a]);
                    if (a == negatedByRule)
                        image = -image;
                    cols[a] = Reflect(image, nn);
                }
                var predicted = EditorSymmetry.FromBasis(cols[0], cols[1], cols[2]);
                var dot = System.Math.Abs(predicted.X * q.Rotation.X + predicted.Y * q.Rotation.Y + predicted.Z * q.Rotation.Z + predicted.W * q.Rotation.W);
                if (dot > 0.999)
                    hit++;
            }
        }
        _out.WriteLine($"STOCK mirror pairs fitting the rule: {hit} of {total}");
        Assert.True(total > 500);
        Assert.True(hit >= 0.85 * total, $"{hit} of {total}");
    }
}
