// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Geometry;

namespace Periapsis.Data.Parts;

/// <summary>
/// One face record of a drag cube: fields <c>(area, coefficient, length)</c> of a triple in the
/// 24-number <c>cube =</c> payload (docs/09-simulation-core.md §1.5.1, Result 2 <c>[C]</c>).
/// </summary>
/// <remarks>
/// <see cref="Length"/> is deliberately not called <c>depth</c>: §1.5.1 Result 3 <b>refutes</b> the
/// depth reading (the value is not bounded by the axis extent — 81.6% fit, a refutation by this
/// project's standard). What is established is only that it is a length in metres that scales with
/// the part and is direction-dependent. <see cref="Coefficient"/> is a normalised drag coefficient in
/// <c>(0,1]</c> on 870 of 870 verified face records.
/// </remarks>
public readonly struct DragCubeFace : IEquatable<DragCubeFace>
{
    public DragCubeFace(double area, double coefficient, double length)
    {
        Area = area;
        Coefficient = coefficient;
        Length = length;
    }

    /// <summary>Projected silhouette area normal to this face's axis, m² (§1.5.1 Result 2).</summary>
    public double Area { get; }

    /// <summary>Normalised drag coefficient, <c>(0,1]</c> on every verified face record (§1.5.1).</summary>
    public double Coefficient { get; }

    /// <summary>A length in metres of unestablished meaning (§1.5.1 Result 3 — <b>not</b> a depth).</summary>
    public double Length { get; }

    public bool Equals(DragCubeFace other) =>
        Area.Equals(other.Area) && Coefficient.Equals(other.Coefficient) && Length.Equals(other.Length);

    public override bool Equals(object? obj) => obj is DragCubeFace other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Area, Coefficient, Length);
    public override string ToString() =>
        string.Format(CultureInfo.InvariantCulture, "(A={0}, Cd={1}, L={2})", Area, Coefficient, Length);
}

/// <summary>
/// One labelled drag cube: the decoded 24-number payload of a single <c>cube =</c> line
/// (docs/09-simulation-core.md §1.5.1).
/// </summary>
/// <remarks>
/// <para>
/// Layout <c>[C]</c>: fields 0–17 are six <c>(area, coefficient, length)</c> triples grouped into
/// three opposite-face pairs, one pair per part-frame axis, in axis order X, Y, Z with <b>no
/// permutation and no sign flip</b>; fields 18–20 are the bounds centre and 21–23 the bounds extent,
/// in the part frame.
/// </para>
/// <para>
/// <b>Which member of a pair is the <c>+</c> face is unresolved</b> (§1.5.1 Result 3 / open question
/// Q5a — the centroid-skew probe scored 63 of 98, inconclusive). This type therefore exposes each
/// axis as an <i>unordered pair</i> (<see cref="XA"/>/<see cref="XB"/> and so on) and makes no claim
/// about polarity. A consumer that needs a polarity must state the convention it adopts at its own
/// boundary — see <c>sim/Aero/DragCubeSampler.cs</c>, which documents an interim convention.
/// </para>
/// <para>
/// <see cref="Centre"/>/<see cref="Extent"/> use <see cref="Vec3d"/> rather than
/// <c>Periapsis.Sim.Math.Vec3</c> because the dependency direction is sim → data, never the reverse
/// (see <see cref="Vec3d"/>'s own note); <c>sim/Aero/DragCubeSampler.cs</c> converts at its boundary.
/// </para>
/// </remarks>
public sealed class DragCube
{
    /// <summary>Number of comma-separated numbers required after the label (docs/09 §1.5.1).</summary>
    public const int PayloadLength = 24;

    public DragCube(string label, IReadOnlyList<DragCubeFace> faces, Vec3d centre, Vec3d extent)
    {
        Guard.ThrowIfNull(label);
        Guard.ThrowIfNull(faces);
        if (faces.Count != 6)
            throw new ArgumentException($"A drag cube has exactly 6 faces, got {faces.Count}.", nameof(faces));

        Label = label;
        Faces = faces;
        Centre = centre;
        Extent = extent;
    }

    /// <summary>
    /// The variant label as written, kept as an opaque string. 36 distinct labels appear in the
    /// reference install and the vocabulary is <b>not</b> a closed enum a loader may validate against
    /// (docs/09 §1.5.1, "What a loader should do", point 4).
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// The six faces in stored order: indices 0,1 are the X pair, 2,3 the Y pair, 4,5 the Z pair. The
    /// order <i>within</i> each pair carries no established meaning (Q5a).
    /// </summary>
    public IReadOnlyList<DragCubeFace> Faces { get; }

    /// <summary>First stored member of the X pair (polarity unresolved).</summary>
    public DragCubeFace XA => Faces[0];

    /// <summary>Second stored member of the X pair (polarity unresolved).</summary>
    public DragCubeFace XB => Faces[1];

    /// <summary>First stored member of the Y pair (polarity unresolved).</summary>
    public DragCubeFace YA => Faces[2];

    /// <summary>Second stored member of the Y pair (polarity unresolved).</summary>
    public DragCubeFace YB => Faces[3];

    /// <summary>First stored member of the Z pair (polarity unresolved).</summary>
    public DragCubeFace ZA => Faces[4];

    /// <summary>Second stored member of the Z pair (polarity unresolved).</summary>
    public DragCubeFace ZB => Faces[5];

    /// <summary>Bounding-box centre in the part frame, metres (fields 18–20, §1.5.1 Result 1).</summary>
    public Vec3d Centre { get; }

    /// <summary>Bounding-box extent in the part frame, metres (fields 21–23, §1.5.1 Result 1).</summary>
    public Vec3d Extent { get; }

    /// <summary>
    /// Decode a <c>cube =</c> line's value (label first, then exactly 24 comma-separated numbers).
    /// Returns <c>false</c> — never throws — on any other arity or a non-numeric field, per §1.5.1's
    /// explicit loader guidance ("reject any other arity rather than padding").
    /// </summary>
    public static bool TryParseLine(string value, out DragCube? cube, out string? rejection)
    {
        cube = null;
        rejection = null;
        if (value is null)
        {
            rejection = "null value";
            return false;
        }

        var fields = value.Split(',');
        if (fields.Length != PayloadLength + 1)
        {
            rejection = $"expected label + {PayloadLength} numbers, got {fields.Length} comma-separated fields";
            return false;
        }

        var label = fields[0].Trim();
        if (label.Length == 0)
        {
            rejection = "empty variant label";
            return false;
        }

        var numbers = new double[PayloadLength];
        for (var i = 0; i < PayloadLength; i++)
        {
            if (!double.TryParse(
                    fields[i + 1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]))
            {
                rejection = $"field {i} is not a number: '{fields[i + 1].Trim()}'";
                return false;
            }
        }

        var faces = new DragCubeFace[6];
        for (var f = 0; f < 6; f++)
            faces[f] = new DragCubeFace(numbers[f * 3], numbers[f * 3 + 1], numbers[f * 3 + 2]);

        cube = new DragCube(
            label,
            faces,
            new Vec3d(numbers[18], numbers[19], numbers[20]),
            new Vec3d(numbers[21], numbers[22], numbers[23]));
        return true;
    }
}

/// <summary>
/// Every drag-cube variant of one <c>PART</c> entry in <c>PartDatabase.cfg</c>, keyed by label.
/// </summary>
/// <remarks>
/// Several cubes per part is the normal case, not an edge case: 341 of 497 parts ship exactly one and
/// the rest run to nine (docs/09 §1.5.1 point 4). One part lists the label <c>Default</c> twice; the
/// first occurrence wins in <see cref="ByLabel"/> while <see cref="Cubes"/> keeps both in document
/// order, so no data is silently dropped.
/// </remarks>
public sealed class PartDragCubes
{
    public PartDragCubes(string url, IReadOnlyList<DragCube> cubes)
    {
        Guard.ThrowIfNull(url);
        Guard.ThrowIfNull(cubes);
        Url = url;
        Cubes = cubes;

        var byLabel = new Dictionary<string, DragCube>(StringComparer.Ordinal);
        foreach (var c in cubes)
            byLabel.TryAdd(c.Label, c);
        ByLabel = byLabel;
    }

    /// <summary>
    /// The part's identity as written in the file. <c>PartDatabase.cfg</c>'s <c>PART</c> nodes carry a
    /// <c>url</c> key and no <c>name</c> key — confirmed by direct inspection of the reference
    /// install's file, not assumed from the plan text.
    /// </summary>
    public string Url { get; }

    /// <summary>All variants in document order, duplicates included.</summary>
    public IReadOnlyList<DragCube> Cubes { get; }

    /// <summary>Variants keyed by label; first occurrence wins on a duplicate label.</summary>
    public IReadOnlyDictionary<string, DragCube> ByLabel { get; }
}

/// <summary>
/// The parsed contents of <c>PartDatabase.cfg</c> — a shipped cache of precomputed drag cubes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Outer node shape, confirmed against the reference install's file</b> (docs/09 §1.5.1 documents
/// the payload but not the file's outer structure): the file opens with an empty
/// <c>PART_DATABASE { }</c> wrapper, which carries nothing and is ignored, followed by a flat sequence
/// of top-level <c>PART</c> nodes. Each <c>PART</c> has a <c>url = &lt;path&gt;/&lt;partName&gt;</c>
/// pair and, in the common case, one <c>DRAG_CUBE</c> child node holding one or more
/// <c>cube = &lt;label&gt;,&lt;24 numbers&gt;</c> pairs. A <c>PART</c> with no <c>DRAG_CUBE</c> child
/// does occur and is not an error — such a part simply contributes no entry.
/// </para>
/// <para>
/// <b>Two brace malformations in the shipped file, measured not assumed.</b> A naive
/// "PART → DRAG_CUBE → cube" walk finds only <b>783 of the file's 787</b> <c>cube =</c> lines. The
/// four missing lines are not a parser bug; the reference install's own <c>PartDatabase.cfg</c> is
/// malformed in two places, and the config parser reports the second as a surplus-closing-brace
/// warning:
/// </para>
/// <list type="number">
///   <item><description>One entry (<c>.../SP-10C/solarPanelSP10C</c>) has lost its <c>PART</c> header
///   and opening brace, so its <c>url</c> pair and its 3-cube <c>DRAG_CUBE</c> node sit at file scope,
///   followed by a surplus <c>}</c>. This loader adopts an orphaned <c>DRAG_CUBE</c> into the last
///   <c>url</c> seen at the same scope — recovering 3 lines.</description></item>
///   <item><description>One flag-decal entry (<c>.../Size5Flag/FlagDecal_5_0/size5_flagPart</c>) is
///   missing its closing brace, so the next <c>PART</c> (<c>.../MpoProbe</c>, 1 cube) parses as its
///   child. This loader recurses into a <c>PART</c>'s non-<c>DRAG_CUBE</c> children — recovering the
///   4th line. That swallowed entry repeats a url that also appears well-formed elsewhere in the file
///   (the file's only duplicated url), so the recovered totals are 787 cube lines over <b>498</b>
///   entries with <b>497</b> distinct urls — §1.5.1's published part count.</description></item>
/// </list>
/// <para>
/// Both recoveries are structural, not heuristic guesses at content: each recovered part keeps the
/// <c>url</c> that is literally adjacent to its own cubes in the file.
/// </para>
/// <para>
/// Per §1.5.1 point 5 this table is a generated cache and at least 9 of 155 clean entries are
/// demonstrably stale by a uniform scale factor. Treat it as a fixture set, not ground truth.
/// </para>
/// </remarks>
public sealed class DragCubeSet
{
    /// <summary>Node name wrapping a part's cube lines.</summary>
    public const string DragCubeNode = "DRAG_CUBE";

    /// <summary>Node name of a part entry.</summary>
    public const string PartNode = "PART";

    /// <summary>Key holding a cube payload.</summary>
    public const string CubeKey = "cube";

    /// <summary>Key identifying the owning part.</summary>
    public const string UrlKey = "url";

    public DragCubeSet(
        IReadOnlyList<PartDragCubes> parts,
        int totalCubeLines,
        IReadOnlyList<string> rejections)
    {
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(rejections);
        Parts = parts;
        TotalCubeLines = totalCubeLines;
        Rejections = rejections;

        var byUrl = new Dictionary<string, PartDragCubes>(StringComparer.Ordinal);
        foreach (var p in parts)
            byUrl.TryAdd(p.Url, p);
        ByUrl = byUrl;
    }

    /// <summary>Parts carrying at least one successfully decoded cube, document order.</summary>
    public IReadOnlyList<PartDragCubes> Parts { get; }

    /// <summary>Parts keyed by their <c>url</c>; first occurrence wins on a duplicate url.</summary>
    public IReadOnlyDictionary<string, PartDragCubes> ByUrl { get; }

    /// <summary>Every <c>cube =</c> line seen, decoded or not — the denominator to report.</summary>
    public int TotalCubeLines { get; }

    /// <summary>Successfully decoded <c>cube =</c> lines — the numerator to report.</summary>
    public int ParsedCubeLines => Parts.Sum(p => p.Cubes.Count);

    /// <summary>One human-readable line per rejected <c>cube =</c> line (never thrown, always counted).</summary>
    public IReadOnlyList<string> Rejections { get; }

    /// <summary>Parse a raw <c>PartDatabase.cfg</c> text via <see cref="ConfigParser"/>.</summary>
    public static DragCubeSet Parse(string configText)
    {
        var result = ConfigParser.Parse(configText);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                "PartDatabase.cfg parse failed: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        return FromFile(result.File);
    }

    /// <summary>Parse <c>PartDatabase.cfg</c> from disk via <see cref="ConfigParser.ParseFile"/>.</summary>
    public static DragCubeSet ParseFile(string path)
    {
        Guard.ThrowIfNullOrWhiteSpace(path);
        var result = ConfigParser.ParseFile(path);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                $"PartDatabase.cfg parse failed for '{path}': " +
                string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        return FromFile(result.File);
    }

    /// <summary>
    /// Build from an already-parsed config file. <c>PART</c> nodes are collected at any depth so an
    /// install that nests them differently still reads; the reference install has them at file scope.
    /// </summary>
    public static DragCubeSet FromFile(ConfigFile file)
    {
        Guard.ThrowIfNull(file);

        var parts = new List<PartDragCubes>();
        var rejections = new List<string>();
        var total = 0;
        Collect(file.Elements, parts, rejections, ref total);
        return new DragCubeSet(parts, total, rejections);
    }

    /// <summary>
    /// Walk one scope's ordered elements. Ordering matters because of the two brace malformations the
    /// reference install's own file contains (see the type's remarks): a scope may carry a stray
    /// <c>url</c> pair followed by an orphaned <c>DRAG_CUBE</c> node, and a <c>PART</c> may contain a
    /// nested <c>PART</c>. Both are handled rather than dropped — without this, 4 of the file's 787
    /// <c>cube =</c> lines are silently lost.
    /// </summary>
    private static void Collect(
        IEnumerable<ConfigElement> elements,
        List<PartDragCubes> parts,
        List<string> rejections,
        ref int total)
    {
        // The most recent url = ... seen at this scope, used only to adopt an orphaned DRAG_CUBE.
        var pendingUrl = string.Empty;

        foreach (var element in elements)
        {
            if (element is ConfigPair pair)
            {
                if (string.Equals(pair.Key, UrlKey, StringComparison.Ordinal))
                    pendingUrl = pair.Value.Trim();
                continue;
            }

            if (element is not ConfigNode node)
                continue;

            if (string.Equals(node.Name, PartNode, StringComparison.Ordinal))
            {
                var urls = node.GetValues(UrlKey);
                var url = urls.Count > 0 ? urls[0].Trim() : string.Empty;
                var cubes = new List<DragCube>();

                foreach (var cubeNode in node.Nodes)
                {
                    if (string.Equals(cubeNode.Name, DragCubeNode, StringComparison.Ordinal))
                        ReadCubes(cubeNode, url, cubes, rejections, ref total);
                }

                AddPart(url, cubes, parts, rejections);

                // Recurse into everything that is not this part's own DRAG_CUBE, so a PART that
                // swallowed the next one through a missing brace still yields both.
                Collect(
                    node.Children.Where(c =>
                        c is not ConfigNode child ||
                        !string.Equals(child.Name, DragCubeNode, StringComparison.Ordinal)),
                    parts,
                    rejections,
                    ref total);
                continue;
            }

            if (string.Equals(node.Name, DragCubeNode, StringComparison.Ordinal))
            {
                // An orphaned DRAG_CUBE outside any PART: adopt the last url seen at this scope.
                var cubes = new List<DragCube>();
                ReadCubes(node, pendingUrl, cubes, rejections, ref total);
                AddPart(pendingUrl, cubes, parts, rejections);
                continue;
            }

            Collect(node.Children, parts, rejections, ref total);
        }
    }

    private static void ReadCubes(
        ConfigNode cubeNode,
        string url,
        List<DragCube> cubes,
        List<string> rejections,
        ref int total)
    {
        foreach (var pair in cubeNode.Pairs)
        {
            if (!string.Equals(pair.Key, CubeKey, StringComparison.Ordinal))
                continue;

            total++;
            if (DragCube.TryParseLine(pair.Value, out var cube, out var rejection) && cube is not null)
                cubes.Add(cube);
            else
                rejections.Add($"{(url.Length == 0 ? "<no url>" : url)}: {rejection}");
        }
    }

    private static void AddPart(
        string url,
        List<DragCube> cubes,
        List<PartDragCubes> parts,
        List<string> rejections)
    {
        if (cubes.Count == 0)
            return;

        if (url.Length == 0)
            rejections.Add("Drag cubes found with no owning 'url' key; entry skipped.");
        else
            parts.Add(new PartDragCubes(url, cubes));
    }
}
