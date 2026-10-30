// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 214 M1 (docs/28): census of every object tagged <c>Ladder</c> in the install's part models, the parts that carry
/// <c>RetractableLadder</c>, and how many ladder parts each stock craft has. Corpus test: returns early when no install is
/// present. It prints the evidence docs/28 quotes and asserts what the spec states as confirmed.
/// </summary>
[Trait("Tier", "Install")]
public class LadderCensus214Tests
{
    private readonly ITestOutputHelper _out;
    public LadderCensus214Tests(ITestOutputHelper o) => _out = o;

    private sealed record Hit(string Rel, string Path, ObjectNode Node);

    private static void Walk(ObjectNode n, string path, string rel, List<Hit> ladders, List<ObjectNode> all)
    {
        var p = path.Length == 0 ? n.Name : path + "/" + n.Name;
        all.Add(n);
        if (n.GameObjectTag == "Ladder") ladders.Add(new Hit(rel, p, n));
        foreach (var c in n.Children) Walk(c, p, rel, ladders, all);
    }

    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Rel(string root, string f) =>
        f.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, '/').Replace(Path.DirectorySeparatorChar, '/');

    private static string Dist<T>(IEnumerable<T> values) where T : notnull =>
        string.Join(", ", values.GroupBy(v => v).OrderBy(g => g.Key.ToString(), StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}"));

    [InstallFact]
    public void Census_of_ladder_objects()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var files = Directory.GetFiles(Path.Combine(root, "GameData"), "*.mu", SearchOption.AllDirectories);
        var ladders = new List<Hit>();
        var all = new List<ObjectNode>();
        var extracted = 0;
        foreach (var f in files)
        {
            ModelExtract e;
            try { e = MuMeshExtractor.ExtractFile(f); } catch { continue; }
            extracted++;
            if (e.RootObject != null) Walk(e.RootObject, "", Rel(root, f), ladders, all);
        }
        _out.WriteLine($"{files.Length} .mu files, {extracted} extracted; {all.Count} objects; tag strings: {Dist(all.Select(n => n.GameObjectTag))}");
        Assert.Equal(files.Length, extracted);

        // The extractor against an independent byte scan: tag 24 (18 00 00 00), string length 6, 'Ladder'.
        var needle = new byte[] { 0x18, 0, 0, 0, 0x06, (byte)'L', (byte)'a', (byte)'d', (byte)'d', (byte)'e', (byte)'r' };
        int raw = 0, rawFiles = 0;
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var c = 0;
            for (var i = 0; i + needle.Length <= b.Length; i++)
            {
                var ok = true;
                for (var k = 0; k < needle.Length && ok; k++) ok = b[i + k] == needle[k];
                if (ok) c++;
            }
            raw += c;
            if (c > 0) rawFiles++;
        }
        var ladderFiles = ladders.Select(h => h.Rel).Distinct().Count();
        _out.WriteLine($"Ladder-tagged objects: {ladders.Count} in {ladderFiles} of {files.Length} files; independent byte scan: {raw} in {rawFiles}");
        Assert.Equal(raw, ladders.Count);
        Assert.Equal(rawFiles, ladderFiles);

        // What colliders they carry.
        _out.WriteLine($"ladder objects with a render mesh: {ladders.Count(h => h.Node.Meshes.Any(m => !m.IsCollision))} of {ladders.Count}; "
            + $"with a collision mesh (tag 25): {ladders.Count(h => h.Node.Meshes.Any(m => m.IsCollision))}; with a box (tag 6): {ladders.Count(h => h.Node.BoxCollider != null)}; "
            + $"active: {ladders.Count(h => h.Node.IsActive)}");
        _out.WriteLine($"small collider chunks per ladder object: {Dist(ladders.Select(h => h.Node.RawChunks.Count))}");
        _out.WriteLine($"chunk tags on ladder objects: {Dist(ladders.SelectMany(h => h.Node.RawChunks).Select(r => r.Tag))}; layer: {Dist(ladders.Select(h => h.Node.GameObjectLayer))}");
        Assert.All(ladders, h => Assert.Single(h.Node.RawChunks));
        Assert.All(ladders, h => Assert.InRange(h.Node.RawChunks[0].Tag, 26u, 28u));
        Assert.All(ladders, h => Assert.DoesNotContain(h.Node.Meshes, m => m.IsCollision));

        // First byte of the small collider chunks, ladders against everything else.
        var others = all.Where(n => n.GameObjectTag != "Ladder").SelectMany(n => n.RawChunks).Where(r => r.Tag is 26 or 27 or 28).ToList();
        _out.WriteLine($"first payload byte, ladder chunks: {Dist(ladders.Select(h => h.Node.RawChunks[0].Payload[0]))}; other objects' tag-26..28 chunks: {Dist(others.Select(r => r.Payload[0]))} of {others.Count}");

        // The three layouts against every such chunk in the corpus, not only the ladders': finite values, positive sizes, a direction
        // that is one of Unity's three.
        var allSmall = all.SelectMany(n => n.RawChunks).Where(r => r.Tag is 26 or 27 or 28).ToList();
        int goodSphere = 0, goodCapsule = 0, goodBox = 0, nSphere = 0, nCapsule = 0, nBox = 0;
        var directions = new List<int>();
        foreach (var r in allSmall)
        {
            var p = r.Payload;
            static bool Fin(byte[] b, int o, int n) { for (var i = 0; i < n; i++) if (!float.IsFinite(BitConverter.ToSingle(b, o + 4 * i))) return false; return true; }
            if (r.Tag == 26) { nSphere++; if (p.Length == 17 && Fin(p, 1, 4) && BitConverter.ToSingle(p, 1) > 0) goodSphere++; }
            else if (r.Tag == 27)
            {
                nCapsule++;
                var dir = BitConverter.ToInt32(p, 9);
                directions.Add(dir);
                if (p.Length == 25 && Fin(p, 1, 2) && Fin(p, 13, 3) && BitConverter.ToSingle(p, 1) > 0 && BitConverter.ToSingle(p, 5) > 0 && dir is >= 0 and <= 2) goodCapsule++;
            }
            else { nBox++; if (p.Length == 25 && Fin(p, 1, 6) && BitConverter.ToSingle(p, 1) > 0 && BitConverter.ToSingle(p, 5) > 0 && BitConverter.ToSingle(p, 9) > 0) goodBox++; }
        }
        _out.WriteLine($"all tag-26..28 chunks in the corpus: {allSmall.Count}; sphere layout fits {goodSphere} of {nSphere}, capsule layout fits {goodCapsule} of {nCapsule} (directions {Dist(directions)}), box layout fits {goodBox} of {nBox}");
        Assert.Equal(nSphere, goodSphere);
        Assert.Equal(nCapsule, goodCapsule);
        Assert.Equal(nBox, goodBox);

        // Capsule / box / sphere fields and the climb axis.
        int capsules = 0, boxes = 0, spheres = 0, capsuleY = 0, boxYLongest = 0, boxYTie = 0, boxOther = 0, scaled = 0;
        foreach (var h in ladders)
        {
            var c = h.Node.RawChunks[0];
            var p = c.Payload;
            var s = h.Node.Scale;
            if (Math.Abs(s[0] - 1) > 1e-3 || Math.Abs(s[1] - 1) > 1e-3 || Math.Abs(s[2] - 1) > 1e-3) scaled++;
            var line = $"{h.Rel} :: {h.Path}";
            switch (c.Tag)
            {
                case 26:
                    spheres++;
                    line += $" sphere r {F(BitConverter.ToSingle(p, 1))} centre ({F(BitConverter.ToSingle(p, 5))}, {F(BitConverter.ToSingle(p, 9))}, {F(BitConverter.ToSingle(p, 13))})";
                    break;
                case 27:
                {
                    capsules++;
                    var dir = BitConverter.ToInt32(p, 9);
                    if (dir == 1) capsuleY++;
                    line += $" capsule r {F(BitConverter.ToSingle(p, 1))} h {F(BitConverter.ToSingle(p, 5))} dir {dir} centre ({F(BitConverter.ToSingle(p, 13))}, {F(BitConverter.ToSingle(p, 17))}, {F(BitConverter.ToSingle(p, 21))})";
                    break;
                }
                case 28:
                {
                    boxes++;
                    double x = BitConverter.ToSingle(p, 1), y = BitConverter.ToSingle(p, 5), z = BitConverter.ToSingle(p, 9);
                    if (y > x + 1e-4 && y > z + 1e-4) boxYLongest++;
                    else if (Math.Abs(y - Math.Max(x, z)) <= 1e-4) boxYTie++;
                    else boxOther++;
                    line += $" box size ({F(x)}, {F(y)}, {F(z)}) centre ({F(BitConverter.ToSingle(p, 13))}, {F(BitConverter.ToSingle(p, 17))}, {F(BitConverter.ToSingle(p, 21))})";
                    break;
                }
            }
            line += $" node scale ({F(s[0])}, {F(s[1])}, {F(s[2])})";
            _out.WriteLine(line);
        }
        _out.WriteLine($"shapes: capsule {capsules}, box {boxes}, sphere {spheres}; capsule direction Y: {capsuleY} of {capsules}; "
            + $"box local Y longest {boxYLongest}, tied with another axis {boxYTie}, another axis longest {boxOther} of {boxes}; nodes with non-unit scale {scaled}");
        Assert.Equal(capsules, capsuleY);
        Assert.Equal(ladders.Count, capsules + boxes + spheres);
    }

    [InstallFact]
    public void Census_of_parts_and_craft()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, errors) = InstallCache.PartCatalogueFrom(gameData);
        var parts = catalogue.Parts;
        _out.WriteLine($"{parts.Count} parts, {errors.Count} cfg errors");

        var byPart = LadderData.BuildByPartName(parts, root);
        _out.WriteLine($"parts with ladder boxes: {byPart.Count} of {parts.Count}; boxes {byPart.Values.Sum(p => p.Boxes.Count)}");
        foreach (var kv in byPart.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            _out.WriteLine($"  {kv.Key}: {kv.Value.Boxes.Count} deprecated {catalogue.IsDeprecated(kv.Key)}");
            foreach (var b in kv.Value.Boxes)
                _out.WriteLine($"      {b.ObjectName} {b.Shape} centre ({F(b.Centre.X)}, {F(b.Centre.Y)}, {F(b.Centre.Z)}) climb ({F(b.Climb.X)}, {F(b.Climb.Y)}, {F(b.Climb.Z)}) half L {F(b.HalfLength)} A {F(b.HalfWidthA)} B {F(b.HalfWidthB)} retractable {b.Retractable}");
        }
        // End-to-end gaps between the boxes of one part (the transfer rule joins two ladders whose ends touch).
        static LadderVector Pt(LadderBoxSpec b, int sign) => new(b.Centre.X + sign * b.HalfLength * b.Climb.X, b.Centre.Y + sign * b.HalfLength * b.Climb.Y, b.Centre.Z + sign * b.HalfLength * b.Climb.Z);
        static double Dst(LadderVector a, LadderVector c) => Math.Sqrt((a.X - c.X) * (a.X - c.X) + (a.Y - c.Y) * (a.Y - c.Y) + (a.Z - c.Z) * (a.Z - c.Z));
        foreach (var kv in byPart.Where(k => k.Value.Boxes.Count > 1).OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            var bx = kv.Value.Boxes;
            var gaps = new List<string>();
            for (var i = 0; i < bx.Count; i++)
                for (var j = i + 1; j < bx.Count; j++)
                {
                    var best = new[] { -1, 1 }.SelectMany(a => new[] { -1, 1 }.Select(b2 => Dst(Pt(bx[i], a), Pt(bx[j], b2)))).Min();
                    gaps.Add($"{bx[i].ObjectName}/{bx[j].ObjectName} {F(best)} m");
                }
            _out.WriteLine($"  end-to-end gaps in {kv.Key}: {string.Join("; ", gaps)}");
        }
        Assert.All(byPart.Values.SelectMany(p => p.Boxes), b =>
        {
            Assert.InRange(b.HalfLength, 0.0, 5.0);
            Assert.InRange(Math.Sqrt(b.Climb.X * b.Climb.X + b.Climb.Y * b.Climb.Y + b.Climb.Z * b.Climb.Z), 0.999, 1.001);
        });

        var retractable = parts.Where(LadderData.IsRetractable).ToList();
        _out.WriteLine($"parts with RetractableLadder: {retractable.Count}: {string.Join(", ", retractable.Select(p => p.Name))}");
        foreach (var p in retractable)
        {
            var module = p.SourceNode.Nodes.First(n => n.Name == "MODULE" && n.GetValues("name") is { Count: > 0 } v && v[0].Trim() == LadderData.RetractableModuleName);
            byPart.TryGetValue(p.JoinKey, out var pl);
            _out.WriteLine($"  {p.Name}: collider '{module.GetValues(LadderData.ColliderNameKey).FirstOrDefault()}' clip '{module.GetValues(LadderData.ClipNameKey).FirstOrDefault()}' root '{module.GetValues(LadderData.AnimationRootKey).FirstOrDefault()}'; "
                + $"flagged boxes {pl?.Boxes.Count(b => b.Retractable) ?? 0} of {pl?.Boxes.Count ?? 0}");
            Assert.True(pl is not null && pl.Boxes.Any(b => b.Retractable));
        }

        // The cube labels of the telescopic ladders (the drag-cube deploy blend only acts on gear and extendable families).
        var cubesPath = Path.Combine(root, "PartDatabase.cfg");
        if (File.Exists(cubesPath))
        {
            var cubeSet = DragCubeSet.ParseFile(cubesPath);
            foreach (var p in retractable)
            {
                var pc = cubeSet.Parts.FirstOrDefault(c => c.Url.EndsWith("/" + p.Name, StringComparison.Ordinal));
                _out.WriteLine($"  cube labels of {p.Name}: {(pc is null ? "none" : string.Join(", ", pc.Cubes.Select(c => c.Label)))}");
            }
        }

        // The Retract clip does not animate the collider object itself.
        foreach (var rel in new[] { "Squad/Parts/Utility/ladderTelescopic/model.mu", "Squad/Parts/Utility/ladderTelescopicBay/model.mu" })
        {
            var e = MuMeshExtractor.ExtractFile(Path.Combine(gameData, rel.Replace('/', Path.DirectorySeparatorChar)));
            foreach (var a in e.Animations)
                foreach (var c in a.Clips)
                    _out.WriteLine($"{rel}: clip '{c.Name}' owner '{a.OwnerPath}' duration {F(c.Duration)} s, {c.Curves.Count} curves, "
                        + $"{c.Curves.Count(cv => cv.TargetPath.Contains("ladderCollider", StringComparison.Ordinal))} target the collider object");
        }

        var files = new List<string>();
        foreach (var sub in new[] { "VAB", "SPH" })
        {
            var d = Path.Combine(root, "Ships", sub);
            if (Directory.Exists(d)) files.AddRange(Directory.GetFiles(d, "*.craft", SearchOption.AllDirectories));
        }
        int parsed = 0, withLadder = 0;
        var hist = new SortedDictionary<int, int>();
        var perPart = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var savedState = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var withList = new List<string>();
        foreach (var f in files.OrderBy(f => f, StringComparer.Ordinal))
        {
            CraftDocument doc;
            try { doc = CraftDocument.Parse(File.ReadAllText(f)); } catch { continue; }
            parsed++;
            var n = 0;
            var names = new List<string>();
            foreach (var part in doc.Parts)
            {
                var nm = part.GetPartName();
                if (byPart.ContainsKey(nm.Replace('.', '_'))) { n++; perPart[nm] = perPart.GetValueOrDefault(nm) + 1; names.Add(nm); }
                foreach (var m in part.ChildNodes.Where(c => c.Name == "MODULE" && c.GetValues("name") is { Count: > 0 } v && v[0].Trim() == LadderData.RetractableModuleName))
                {
                    var st = m.GetValues("StateName").FirstOrDefault() ?? "(none)";
                    savedState[st] = savedState.GetValueOrDefault(st) + 1;
                }
            }
            if (n > 0) withLadder++;
            hist[n] = hist.GetValueOrDefault(n) + 1;
            if (n > 0) withList.Add($"{Path.GetFileNameWithoutExtension(f)} ({string.Join("+", names.GroupBy(x => x).Select(g => g.Key + "x" + g.Count()))})");
        }
        _out.WriteLine($"stock craft: {parsed} parsed of {files.Count}; with at least one ladder part {withLadder}; ladder parts per craft: " + string.Join(", ", hist.Select(k => $"{k.Key}:{k.Value}")));
        _out.WriteLine("ladder parts across craft: " + string.Join(", ", perPart.Select(k => $"{k.Key}={k.Value}")));
        _out.WriteLine("RetractableLadder saved StateName: " + string.Join(", ", savedState.Select(k => $"{k.Key}={k.Value}")));
        foreach (var w in withList) _out.WriteLine("  craft: " + w);
        Assert.Equal(files.Count, parsed);
    }
}
