// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>One part instance in a rigid craft assembly snapshot (editor/assembly space).</summary>
public readonly record struct CraftAssemblyPart(
    string PartInstanceId,
    string PartName,
    Pose LocalPose,
    double? MassKg,
    int? Stage = null,
    double? AftExtentBelowOrigin = null,
    string? ParentInstanceId = null,
    IReadOnlyList<CraftAttachLink>? AttachLinks = null,
    string? FuelLineTargetInstanceId = null,
    FairingShell? Fairing = null,
    LinkedMeshAttachment? LinkedMesh = null);

/// <summary>
/// One occupied attachment node of a part (plan 048): which of this part's nodes touches which
/// other part. Read from the craft's <c>attN</c> (stack) and <c>srfN</c> (surface) values. A craft
/// writes node ids short (<c>bottom</c>, <c>srfAttach</c>); <see cref="NodeKey"/> holds the
/// part-definition key they name (<c>node_stack_bottom</c>, <c>node_attach</c>) so it can be looked
/// up in <see cref="PartDefinition.GetAttachmentNodes"/> directly.
/// </summary>
public readonly record struct CraftAttachLink(string NodeKey, string OtherInstanceId, bool IsSurface);

/// <summary>
/// Rigid bookkeeping snapshot of a craft: per-part poses from craft <c>pos</c>/<c>rot</c>
/// and mass-weighted centre of mass. No joint solver.
/// </summary>
public sealed class CraftAssembly
{
    public CraftAssembly(
        int rootIndex,
        IReadOnlyList<CraftAssemblyPart> parts,
        Vec3 centreOfMass,
        IReadOnlyList<string> unresolvedLinks)
    {
        RootIndex = rootIndex;
        Parts = parts ?? throw new ArgumentNullException(nameof(parts));
        CentreOfMass = centreOfMass;
        UnresolvedLinks = unresolvedLinks ?? Array.Empty<string>();
        AftClearance = AftClearanceFromCentreOfMass(Parts, CentreOfMass);
    }

    /// <summary>Index of the first PART (document order); treated as root for bookkeeping.</summary>
    public int RootIndex { get; }

    public IReadOnlyList<CraftAssemblyPart> Parts { get; }

    /// <summary>
    /// Mass-weighted CoM over parts with known positive catalogue mass.
    /// If no positive masses: average of part positions; if no parts: origin.
    /// </summary>
    public Vec3 CentreOfMass { get; }

    /// <summary>Link tokens that did not match any part instance id (warnings only).</summary>
    public IReadOnlyList<string> UnresolvedLinks { get; }

    /// <summary>
    /// Distance, along the assembly's own nose axis (assembly +Y, per
    /// <see cref="AssemblyToBodyBasis"/>), from <see cref="CentreOfMass"/> back to the aft-most
    /// (lowest-Y, engine-end) part origin. See <see cref="AftClearanceFromCentreOfMass"/> for the
    /// formula and the approximation it makes.
    /// </summary>
    public double AftClearance { get; }

    /// <summary>
    /// Build assembly from craft file poses. Catalogue optional (masses null when absent).
    /// Missing pos → origin; missing/invalid rot → identity (0,0,0,1).
    /// </summary>
    /// <param name="resourceDensities">
    /// Resource name → density (kg/unit), the same map already threaded through
    /// <c>CraftSpawn</c>/<c>DemoFreePlaySession</c>/<c>tools/Headless</c> and consumed by
    /// <c>CraftMassEstimate.EstimateWetMass</c>. When <c>null</c> (the default), every
    /// <see cref="CraftAssemblyPart.MassKg"/> is dry (catalogue) mass only — <b>byte-identical</b> to
    /// this method's behaviour before this parameter existed (docs/plans/020-vessel-attitude-
    /// dynamics-task.md, Block 7: this is a strictly additive, opt-in change).
    /// <para>
    /// When non-null (including an empty dictionary — see below), each part's weighted mass becomes
    /// <c>dry mass (as above) + Σ density × amount</c> over that part instance's resources, resolved
    /// via <see cref="CraftResourceBuilder.ResourcesForInstance"/> (instance <c>RESOURCE</c> nodes,
    /// falling back to the catalogue definition's). This fixes both <see cref="CentreOfMass"/> (dry-
    /// mass-only weighting pulls CoM toward dry-heavy parts like engines, away from mostly-fuel-mass
    /// tanks) and <c>MomentOfInertia.Compute</c>, which weights by the same <c>MassKg</c> field.
    /// </para>
    /// <para>
    /// A resource name absent from <paramref name="resourceDensities"/> is skipped (contributes 0),
    /// mirroring <c>CraftMassEstimate.EstimateWetMass</c> exactly — it does not fall back to
    /// <see cref="CraftResourceBuilder.DefaultUnknownDensity"/> (that default is a
    /// <c>CraftResourceBuilder.BuildInventory</c>-only convention, not shared here). An
    /// <b>empty</b> dictionary therefore treats every resource as unknown and contributes zero
    /// resource mass everywhere — i.e. it behaves exactly like dry-mass-only weighting for the
    /// resource term, which is why "null" and "empty" both collapse to the pre-Block-7 numbers.
    /// </para>
    /// <para>
    /// Edge case: a part whose catalogue mass is absent/non-positive (dry mass excluded, as today)
    /// but whose resources resolve to a positive mass now still <em>contributes</em> to the weighted
    /// sum, using resource mass alone — it is only excluded when its total resolvable mass (dry +
    /// resource) is exactly zero or entirely unresolvable, matching <see cref="ComputeCom"/>'s
    /// "positive total mass" test.
    /// </para>
    /// <para>
    /// This is the <em>spawn</em> mass distribution only: <c>MassKg</c> holds the initial propellant. Plan 232: once
    /// the vessel flies, <c>LiveMassRefresh</c> rewrites each owning part's mass as its dry mass plus the contents its
    /// tanks hold now, so the centre of mass and moment of inertia follow the propellant left. Do not add current
    /// contents to a part list that came from here.
    /// </para>
    /// </param>
    public static CraftAssembly Build(
        CraftDocument craft,
        IReadOnlyDictionary<string, PartDefinition>? catalogue = null,
        IReadOnlyDictionary<string, double>? resourceDensities = null)
    {
        Guard.ThrowIfNull(craft);
        if (craft.Parts.Count == 0)
            return new CraftAssembly(0, Array.Empty<CraftAssemblyPart>(), Vec3.Zero, Array.Empty<string>());

        var idSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in craft.Parts)
            idSet.Add(p.PartValue);

        // The parent is the part whose `link` lists this one. attN alone cannot say which occupied
        // node faces the parent: a root part lists its children there too (the stock Aeris 3A root
        // cockpit has `attN = bottom,<child>`), so reading attN[0] made a child the root's parent.
        // attN stays the fallback for documents that carry no `link` values; when links exist, a
        // part no one links to is a root.
        var parentByChild = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in craft.Parts)
        {
            foreach (var link in p.Links)
            {
                if (idSet.Contains(link) && !parentByChild.ContainsKey(link))
                    parentByChild[link] = p.PartValue;
            }
        }

        // A fuel line names its target by the numeric id suffix of the target's part value
        // (docs/01 §12.6.5), so index parts by that suffix.
        var instanceBySuffix = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in craft.Parts)
        {
            var us = p.PartValue.LastIndexOf('_');
            if (us >= 0 && us < p.PartValue.Length - 1)
                instanceBySuffix.TryAdd(p.PartValue.Substring(us + 1), p.PartValue);
        }

        var parts = new List<CraftAssemblyPart>(craft.Parts.Count);
        var unresolved = new List<string>();
        var unresolvedSet = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < craft.Parts.Count; i++)
        {
            var cp = craft.Parts[i];
            var pose = ReadPose(cp);

            PartDefinition? def = null;
            double? dryMassKg = null;
            if (catalogue is not null && catalogue.TryGetValue(cp.GetPartName(), out var foundDef))
            {
                def = foundDef;
                if (foundDef.MassTonnes is double m && m > 0)
                {
                    // Plan 209: the selected variant's mass delta (tonnes) rides on the part's own mass.
                    var variantDelta = PartVariantsData.ReadPart(foundDef) is { } variants
                        ? PartVariantsData.MassDeltaTonnes(variants, cp) : 0.0;
                    dryMassKg = Units.MassUnits.TonnesToKg(System.Math.Max(0.0, m + variantDelta));
                }
            }

            double? mass = dryMassKg;
            if (resourceDensities is not null)
            {
                var resourceMass = ResourceMassForPart(cp, def, resourceDensities);
                var total = (dryMassKg ?? 0) + resourceMass;
                mass = total > 0 ? total : null;
            }

            parts.Add(new CraftAssemblyPart(
                cp.PartValue, cp.GetPartName(), pose, mass, ReadStage(cp),
                AftExtentBelowOrigin(def),
                ParentInstanceId: parentByChild.TryGetValue(cp.PartValue, out var linkedParent)
                    ? linkedParent
                    : parentByChild.Count > 0 ? null : ReadParentInstanceId(cp),
                AttachLinks: ReadAttachLinks(cp, idSet),
                FuelLineTargetInstanceId: cp.FuelLineTarget is { } tgt
                    && IsFuelLine(def, cp.GetPartName())
                    && instanceBySuffix.TryGetValue(tgt, out var tgtInstance)
                    ? tgtInstance
                    : null,
                Fairing: FairingShell.FromCraftPart(cp),
                LinkedMesh: LinkedMeshAttachment.FromCraftPart(cp, def)));

            foreach (var link in cp.Links)
            {
                if (!idSet.Contains(link) && unresolvedSet.Add(link))
                    unresolved.Add(link);
            }
        }

        var com = ComputeCom(parts);
        return new CraftAssembly(rootIndex: 0, parts, com, unresolved);
    }

    public static CraftAssembly Build(
        CraftDocument craft,
        PartCatalogue catalogue,
        IReadOnlyDictionary<string, double>? resourceDensities = null) =>
        Build(craft, catalogue.ByName, resourceDensities);

    /// <summary>
    /// Sum <c>density × amount</c> over a craft part instance's resources (instance <c>RESOURCE</c>
    /// nodes, falling back to <paramref name="definition"/>'s when absent — see
    /// <see cref="CraftResourceBuilder.ResourcesForInstance"/>). A resource name not present in
    /// <paramref name="resourceDensities"/> is skipped (contributes 0), mirroring
    /// <c>CraftMassEstimate.EstimateWetMass</c> exactly rather than
    /// <see cref="CraftResourceBuilder.DefaultUnknownDensity"/>.
    /// </summary>
    private static double ResourceMassForPart(
        CraftPart craftPart,
        PartDefinition? definition,
        IReadOnlyDictionary<string, double> resourceDensities)
    {
        double resourceMass = 0;
        foreach (var spec in CraftResourceBuilder.ResourcesForInstance(craftPart, definition))
        {
            if (resourceDensities.TryGetValue(spec.Name, out var density) && density > 0 && spec.Amount > 0)
                resourceMass += density * spec.Amount;
        }
        return resourceMass;
    }

    private static Pose ReadPose(CraftPart part)
    {
        var posArr = part.Position;
        var pos = posArr is { Length: 3 }
            ? new Vec3(posArr[0], posArr[1], posArr[2])
            : Vec3.Zero;

        var rotArr = part.Rotation;
        Quat rot;
        if (rotArr is { Length: 4 })
            rot = new Quat(rotArr[0], rotArr[1], rotArr[2], rotArr[3]);
        else
            rot = Quat.Identity;

        return new Pose(pos, rot);
    }

    /// <summary>
    /// Rebase a part list so every <see cref="CraftAssemblyPart.LocalPose"/> position is
    /// expressed relative to <paramref name="centreOfMass"/>, in ASSEMBLY FRAME.
    /// </summary>
    /// <remarks>
    /// <paramref name="centreOfMass"/> (typically <see cref="CentreOfMass"/>, via
    /// <see cref="ComputeCom"/>) is computed from raw assembly-frame
    /// <see cref="CraftAssemblyPart.LocalPose"/> positions, before any change of basis. This
    /// method must run on that same assembly-frame data — subtracting a position expressed in
    /// one frame from a CoM expressed in another produces a plausible-looking but wrong pivot,
    /// with no runtime error to catch it. Callers that need vessel-body-frame output (e.g.
    /// <c>Periapsis.Sim.Presentation.SimPresentationAdapter.BuildRenderParts</c>) must call this
    /// method first and apply <see cref="AssemblyToBodyPose"/> to the rebased list afterwards,
    /// not the reverse.
    /// Only the position component changes; <see cref="Pose.Rotation"/> is untouched — a part's
    /// orientation does not depend on where the assembly's origin sits.
    /// </remarks>
    /// <param name="parts">Assembly-frame parts (e.g. <see cref="Parts"/>).</param>
    /// <param name="centreOfMass">Assembly-frame centre of mass to rebase against.</param>
    /// <returns>A new list with each part's position shifted by <c>-centreOfMass</c>.</returns>
    /// <summary>
    /// How far a part's geometry reaches <b>below its own origin</b>, in metres (never negative),
    /// taken as the lowest of its <c>node_stack_*</c> attachment points. Null when there is no
    /// definition for the part or it declares no node below the origin.
    /// <para>
    /// This exists because a part's origin is not its bottom. The stock LV-T45's origin <i>is</i> its
    /// top attach node (<c>node_stack_top = 0,0,0</c>) and its bell reaches to
    /// <c>node_stack_bottom = 0,-1.63,0</c> — so treating the origin as the aft end of the craft put
    /// the whole engine 1.63 m below the pad. Attachment nodes are the geometry information the part
    /// configs actually carry; there is no bounding box in the part data to use instead.
    /// </para>
    /// </summary>
    internal static double? AftExtentBelowOrigin(PartDefinition? definition)
    {
        if (definition is null)
            return null;

        var lowest = 0.0;
        foreach (var node in definition.GetAttachmentNodes())
        {
            // Only stack nodes describe the fore/aft extent of the stack; surface nodes are radial
            // attachment points and say nothing about how far down the part reaches.
            if (!AttachmentNode.IsStackKey(node.Key))
                continue;
            if (node.PosY < lowest)
                lowest = node.PosY;
        }

        return lowest < 0 ? -lowest : (double?)null;
    }

    /// <summary>
    /// The stock part name of a fuel line, a data literal: the craft writes it as the part value's name
    /// (<c>fuelLine_&lt;id&gt;</c>).
    /// </summary>
    public const string FuelLinePartName = "fuelLine";

    /// <summary>
    /// True when a part is a fuel line (plan 084): its definition carries the <c>CModuleFuelLine</c> module, or,
    /// with no definition at hand, it has the stock fuel line's part name. <c>PARTDATA tgt</c> is also written by
    /// struts, which carry no fuel, so the target is only read from parts this accepts (docs/01 §12.6.5).
    /// </summary>
    public static bool IsFuelLine(PartDefinition? definition, string partName)
    {
        if (definition is null)
            return string.Equals(partName, FuelLinePartName, StringComparison.Ordinal);

        foreach (var node in definition.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count > 0 && string.Equals(names[0], "CModuleFuelLine", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Stage index (<c>istg</c>) of one craft part instance, or <c>null</c> when the key is absent or
    /// negative. <c>istg = -1</c> is the <c>.craft</c> convention for an unstaged part, so only
    /// non-negative values count — the same validation
    /// <see cref="EditorAssemblyDraftCraftLoader"/>'s <c>ReconstructStages</c> applies, kept in one
    /// place so the assembly, the resource builder, and spawn cannot drift apart on it.
    /// </summary>
    internal static int? ReadStage(CraftPart craftPart)
    {
        Guard.ThrowIfNull(craftPart);
        var raw = craftPart.GetFirst("istg");
        if (raw is null)
            return null;
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var istg))
            return null;
        return istg >= 0 ? istg : (int?)null;
    }

    /// <summary>
    /// Read the parent part instance id from the <c>attN</c> field.
    /// Format: <c>node_name,parent_instance_id</c> (e.g. <c>node_stack_bottom,fuelTankSmall_123</c>).
    /// The root part has no <c>attN</c> and returns null.
    /// </summary>
    internal static string? ReadParentInstanceId(CraftPart craftPart)
    {
        Guard.ThrowIfNull(craftPart);
        // Stack parts name their parent in attN. Surface-attached parts (radial decouplers, the
        // boosters on them) name it in srfN instead, with the same "node,parentId" shape. Reading
        // only attN left every surface part parentless, so a radial decoupler had no edge to cut
        // and staging it separated nothing.
        var attNValues = craftPart.AttachmentNodes;
        if (attNValues.Count == 0)
            attNValues = craftPart.GetValues("srfN");
        if (attNValues.Count == 0)
            return null;
        var raw = attNValues[0];
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var comma = raw.IndexOf(',');
        if (comma < 0 || comma >= raw.Length - 1)
            return null;
        var parentId = raw.Substring(comma + 1).Trim();
        return string.IsNullOrEmpty(parentId) ? null : parentId;
    }

    /// <summary>
    /// Read every occupied attachment node from <c>attN</c> (stack) and <c>srfN</c> (surface), each
    /// <c>node,otherInstanceId</c>. Entries whose other id is empty or <c>Null</c> are skipped. Null
    /// when the part has none.
    /// </summary>
    internal static IReadOnlyList<CraftAttachLink>? ReadAttachLinks(CraftPart craftPart, ISet<string>? knownIds = null)
    {
        Guard.ThrowIfNull(craftPart);
        List<CraftAttachLink>? links = null;
        void Add(IReadOnlyList<string> values, bool surface)
        {
            foreach (var raw in values)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;
                var comma = raw.IndexOf(',');
                if (comma <= 0 || comma >= raw.Length - 1)
                    continue;
                var node = raw.Substring(0, comma).Trim();
                var other = OtherInstanceId(raw.Substring(comma + 1).Trim(), knownIds);
                if (node.Length == 0 || other.Length == 0 || string.Equals(other, "Null", StringComparison.Ordinal)
                    || other.StartsWith("Null_", StringComparison.Ordinal))
                    continue;
                (links ??= new List<CraftAttachLink>()).Add(
                    new CraftAttachLink(ToDefinitionNodeKey(node, surface), other, surface));
            }
        }
        Add(craftPart.AttachmentNodes, surface: false);
        Add(craftPart.GetValues("srfN"), surface: true);
        return links;
    }

    /// <summary>
    /// The other part's instance id from the text after the comma of an <c>attN</c>/<c>srfN</c> value.
    /// Stock craft append the node geometry: <c>HeatShield1_4294567862_0|-0.405|0</c>, or
    /// <c>LiquidEngineKE-1_4293172702_-1.77|-1.3|1.77</c> — 8,540 of the 8,900 <c>attN</c> values in the
    /// reference install's craft carry a <c>|</c>. The id is the part name and the first all-digit
    /// <c>_</c>-separated token after it (craft part names carry no <c>_</c>; they write <c>.</c>).
    /// Plan 070 found this: the whole tail was being kept as the id, so no stock craft link matched
    /// a part and plan 048's occlusion never applied to stock craft.
    /// </summary>
    public static string OtherInstanceId(string text)
    {
        var match = OtherIdPattern.Match(text);
        return match.Success ? match.Groups[1].Value : text;
    }

    /// <summary>
    /// As <see cref="OtherInstanceId(string)"/>, but when <paramref name="knownIds"/> (the document's own part
    /// values) is given, the longest known id that the text equals or starts with (followed by <c>_</c> or
    /// <c>|</c>) wins. Plan 134: the pattern alone cannot tell the part <c>Decoupler_1_758808388</c> (a name
    /// with a <c>_1</c> in it, as the project's own writer emits for a catalogue name like <c>Decoupler_1</c>)
    /// from <c>HeatShield1_4294567862_0|...</c> (an id plus a geometry tail), and read the first as
    /// <c>Decoupler_1</c>, which names no part. Falls back to the pattern when no known id fits.
    /// </summary>
    public static string OtherInstanceId(string text, ISet<string>? knownIds)
    {
        if (knownIds is not null && knownIds.Count > 0)
        {
            if (knownIds.Contains(text))
                return text;
            for (var i = text.Length - 1; i > 0; i--)
            {
                if ((text[i] == '_' || text[i] == '|') && knownIds.Contains(text.Substring(0, i)))
                    return text.Substring(0, i);
            }
        }
        return OtherInstanceId(text);
    }

    private static readonly System.Text.RegularExpressions.Regex OtherIdPattern =
        new(@"^(.+?_\d+)(?:_|\||$)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Map a craft-file node id to the part-definition key it names: <c>srfAttach</c> (and any
    /// <c>srfN</c> entry) → <c>node_attach</c>; <c>bottom</c> → <c>node_stack_bottom</c>; a value
    /// already carrying the <c>node_</c> prefix is kept.
    /// </summary>
    public static string ToDefinitionNodeKey(string craftNodeId, bool surface)
    {
        Guard.ThrowIfNull(craftNodeId);
        if (surface || string.Equals(craftNodeId, "srfAttach", StringComparison.Ordinal))
            return "node_attach";
        return craftNodeId.StartsWith("node_", StringComparison.Ordinal)
            ? craftNodeId
            : "node_stack_" + craftNodeId;
    }

    public static IReadOnlyList<CraftAssemblyPart> RebaseToCentreOfMass(
        IReadOnlyList<CraftAssemblyPart> parts,
        Vec3 centreOfMass)
    {
        Guard.ThrowIfNull(parts);

        var rebased = new List<CraftAssemblyPart>(parts.Count);
        foreach (var p in parts)
        {
            var rebasedPose = new Pose(p.LocalPose.Position - centreOfMass, p.LocalPose.Rotation);
            // `with` keeps every other field, including ParentInstanceId: a positional copy
            // silently dropped it, so nothing downstream of a rebase could see the part tree.
            rebased.Add(p with { LocalPose = rebasedPose });
        }
        return rebased;
    }

    /// <summary>
    /// Distance, along the assembly's own nose axis (assembly +Y, per
    /// <see cref="AssemblyToBodyBasis"/>), from <paramref name="centreOfMass"/> back to the
    /// aft-most (lowest-Y, engine-end) part origin. Used by <c>CraftSpawn.ToSurface</c>
    /// (docs/plans/020-vessel-attitude-dynamics-task.md, Block 6) to correct pad placement so the
    /// craft's aft end — not its centre of mass — sits at the intended ground-clearance point.
    /// </summary>
    /// <remarks>
    /// Point-mass-origin approximation: this uses each <see cref="CraftAssemblyPart.LocalPose"/>
    /// position, not real mesh/collider bounds — <c>sim</c>/<c>data</c> has no mesh geometry to
    /// measure against, unlike Unity's renderer-bounds-based ground offset
    /// (<c>PartVesselRenderer.ComputeGroundOffset</c>). This is a deliberate, documented
    /// simplification, in the same spirit as <c>MomentOfInertia</c>'s point-mass moment-of-inertia
    /// approximation — not a precision claim.
    /// Computed in ASSEMBLY frame (the same frame <see cref="ComputeCom"/> operates in) — do NOT
    /// convert to body frame first; the caller only ever consumes this as a scalar length along an
    /// already-established world direction, so no frame conversion is needed downstream either.
    /// </remarks>
    /// <param name="parts">Assembly-frame parts (e.g. <see cref="Parts"/>).</param>
    /// <param name="centreOfMass">Assembly-frame centre of mass (e.g. <see cref="CentreOfMass"/>).</param>
    /// <returns>
    /// <c>centreOfMass.Y - min(part.LocalPose.Position.Y)</c> over all parts; 0 when
    /// <paramref name="parts"/> is empty.
    /// </returns>
    public static double AftClearanceFromCentreOfMass(
        IReadOnlyList<CraftAssemblyPart> parts,
        Vec3 centreOfMass)
    {
        Guard.ThrowIfNull(parts);
        if (parts.Count == 0)
            return 0;

        // The aft end of the craft, not the lowest part *origin*: a part's origin is frequently its
        // top attach node, so its geometry hangs below it (see AftExtentBelowOrigin). Measuring to
        // origins under-reports the clearance and spawns the craft partly inside the pad.
        var minY = double.PositiveInfinity;
        foreach (var p in parts)
        {
            var aft = p.LocalPose.Position.Y - (p.AftExtentBelowOrigin ?? 0.0);
            if (aft < minY)
                minY = aft;
        }

        return centreOfMass.Y - minY;
    }

    // --- Assembly frame → vessel body frame mapping ---
    // Assembly +Y (stack/nose) → body +Z (forward/nose).
    // B is the fixed quaternion for this change of basis: 90° about +X.
    // Positions: p' = B.Rotate(p).  Orientations: q' = B * q * B.Inverse (conjugation).
    // See docs/09-simulation-core.md §1.1.1.

    /// <summary>
    /// Change-of-basis quaternion: assembly +Y → body +Z.
    /// 90° about +X. Only assembly +Y is pinned by corpus evidence; the other
    /// two axes follow from this single constraint (assembly +Z → body −Y, +X → +X).
    /// </summary>
    public static Quat AssemblyToBodyBasis { get; } =
        Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI / 2.0);

    /// <summary>Map an assembly-frame position to vessel-body frame.</summary>
    public static Vec3 AssemblyToBodyPosition(Vec3 assemblyPos) =>
        AssemblyToBodyBasis.Rotate(assemblyPos);

    /// <summary>
    /// Map an assembly-frame offset to a vessel-body offset <b>as drawn</b>: <see cref="AssemblyToBodyPosition"/>
    /// followed by negating X. The vessel root on screen is the body frame with X mirrored
    /// (<c>docs/23</c> §1.2), so a part the player sees at root-local +x sits at body −x once the
    /// attitude is applied. Use this only to place something in inertial space that must appear where
    /// the parts were drawn (split pieces, broken-off parts, the CoM shift of a merged vessel).
    /// Never use it for torque lever arms, CoM maths, docking alignment or collision spheres: those
    /// stay inside the sim's own consistent model and keep <see cref="AssemblyToBodyPosition"/>.
    /// </summary>
    public static Vec3 AssemblyOffsetToDrawnBody(Vec3 assemblyOffset)
    {
        var body = AssemblyToBodyPosition(assemblyOffset);
        return new Vec3(-body.X, body.Y, body.Z);
    }

    /// <summary>
    /// Map an assembly-frame orientation to vessel-body frame via conjugation
    /// (<c>q' = B * q * B.Inverse</c>), not composition. Identity in → identity out.
    /// </summary>
    public static Quat AssemblyToBodyOrientation(Quat assemblyRot) =>
        (AssemblyToBodyBasis * assemblyRot * AssemblyToBodyBasis.Inverse).Normalized;

    /// <summary>Map a full assembly-frame pose to vessel-body frame.</summary>
    public static Pose AssemblyToBodyPose(Pose assemblyPose) =>
        new(AssemblyToBodyPosition(assemblyPose.Position),
            AssemblyToBodyOrientation(assemblyPose.Rotation));

    /// <summary>
    /// Inverse of <see cref="AssemblyToBodyPosition"/>: vessel-body frame back to assembly frame.
    /// </summary>
    public static Vec3 BodyToAssemblyPosition(Vec3 bodyPos) =>
        AssemblyToBodyBasis.Inverse.Rotate(bodyPos);

    /// <summary>
    /// Inverse of <see cref="AssemblyToBodyOrientation"/> (<c>q = B.Inverse * q' * B</c>).
    /// Needed because attach-node mating done directly against a placed part's *rendered* (body)
    /// transform — using each node's raw, un-B-converted local vectors — does not survive a
    /// forward re-conversion of the resulting pose back through <c>AssemblyToBodyPose</c> for a
    /// second part related to it by geometry rather than by an authored <c>.craft</c> value: a
    /// node's local position/direction are not themselves reinterpreted through <c>B</c>, so
    /// <c>AssemblyToBodyOrientation</c>'s conjugation only preserves a node-to-node "touching"
    /// relationship when both sides are already expressed in the same frame it was computed in.
    /// Computing the attach pose directly in body space (matching the parent's actual rendered
    /// transform) and converting *that* back to assembly space with this method — rather than
    /// mating in assembly space and converting forward — keeps the two frames from disagreeing
    /// about where the node ends up.
    /// </summary>
    public static Quat BodyToAssemblyOrientation(Quat bodyRot) =>
        (AssemblyToBodyBasis.Inverse * bodyRot * AssemblyToBodyBasis).Normalized;

    /// <summary>Map a full vessel-body-frame pose back to assembly frame.</summary>
    public static Pose BodyToAssemblyPose(Pose bodyPose) =>
        new(BodyToAssemblyPosition(bodyPose.Position),
            BodyToAssemblyOrientation(bodyPose.Rotation));

    /// <summary>
    /// Mass-weighted CoM rule shared with <c>EditorAssemblyDraft.Snapshot</c>
    /// (docs/plans/017-editor-catalogue-and-attach.md Block 2) — <c>internal</c>, not
    /// <c>private</c>, purely so that in-assembly reuse does not need a second copy of this
    /// formula. Not part of the public surface.
    /// </summary>
    internal static Vec3 ComputeCom(IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (parts.Count == 0)
            return Vec3.Zero;

        double massSum = 0;
        var weighted = Vec3.Zero;
        foreach (var p in parts)
        {
            if (p.MassKg is double m && m > 0)
            {
                massSum += m;
                weighted += p.LocalPose.Position * m;
            }
        }

        if (massSum > 0)
            return weighted / massSum;

        // No known positive mass: average of positions
        var sum = Vec3.Zero;
        foreach (var p in parts)
            sum += p.LocalPose.Position;
        return sum / parts.Count;
    }
}
