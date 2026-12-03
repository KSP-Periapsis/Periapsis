// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>The outcome of asking whether the in-hand part may mate with a parent's node.</summary>
/// <param name="IsLegal">True when the mate is allowed.</param>
/// <param name="Reason">Why not (empty when legal): the text a head can show.</param>
/// <param name="ChildNode">The in-hand part's node that mates (default when none does).</param>
public readonly record struct EditorMateVerdict(bool IsLegal, string Reason, AttachmentNode ChildNode);

/// <summary>A stack node of a placed part the in-hand part would snap to.</summary>
public readonly record struct EditorStackCandidate(
    string ParentEntryId, AttachmentNode ParentNode, AttachmentNode ChildNode, double DistanceMetres);

/// <summary>The rotation steps of the in-hand part (the editor's WASDQE keys).</summary>
public enum EditorRotationStep
{
    XPositive, XNegative, ZPositive, ZNegative, YPositive, YNegative,
}

/// <summary>What the player holds when the commit happens.</summary>
/// <param name="Part">The part definition.</param>
/// <param name="Subtree">The picked-up or duplicated branch (the held part first, then its descendants), or null for a catalogue pick.</param>
/// <param name="WasRoot">True when the held part is the draft root that was picked off the craft.</param>
public sealed record EditorInHand(PartDefinition Part, IReadOnlyList<EditorAssemblyDraftEntry>? Subtree = null, bool WasRoot = false);

/// <summary>The hover candidate at the moment of the commit, or none (a free placement).</summary>
/// <param name="ParentEntryId">The entry attached to.</param>
/// <param name="ParentNode">The parent's node.</param>
/// <param name="ChildNode">The held part's node.</param>
/// <param name="Surface">True for a surface mount.</param>
public sealed record EditorCandidate(string ParentEntryId, AttachmentNode ParentNode, AttachmentNode ChildNode, bool Surface);

/// <summary>What a commit did.</summary>
/// <param name="RootEntryId">The entry id of the held part in the draft.</param>
/// <param name="LandedRoots">Every copy of the held part that landed (the primary first).</param>
/// <param name="Warnings">Copies or descendants that could not be placed, one line each.</param>
/// <param name="EntryMaps">Plan 751: for a held branch, one map per landed copy (the primary first) from the branch's entry id to the entry it became; null when nothing was held but a part.</param>
public sealed record EditorCommitResult(string RootEntryId, IReadOnlyList<string> LandedRoots, IReadOnlyList<string> Warnings, IReadOnlyList<IReadOnlyDictionary<string, string>>? EntryMaps = null);

/// <summary>
/// The placement rules of the vessel editor, in the assembly frame (plan 274, docs/23 section 1), shared by the Unity and Godot heads: which node of the held part
/// mates with a parent's node, whether the mate is legal and why not, which stack node the held part snaps to, the pose it takes there, rotation steps, and the
/// commit of the held part (with its picked-up branch and its symmetry copies) onto the draft. The head owns only what is drawn: the cursor ray, the hit test
/// and the ghost nodes. Surface mounts are in <see cref="EditorSurfaceAttach"/> and the extra copies in <see cref="EditorSymmetryCopies"/>.
/// </summary>
public static class EditorPlacement
{
    /// <summary>A stack node snaps only when the held part's own node is within this distance of it, in metres.</summary>
    public const double SnapDistanceMetres = 0.5;

    /// <summary>
    /// Plan 353: how far on screen, in pixels, the held part's own node may be from a free node of a placed part for the stack snap (the head projects both through the camera).
    /// About the marker's size times five at 1600 x 900; the cursor chooses between nodes by closeness, not by the 3D position it has on the plane the ghost slides in. [H] our choice.
    /// </summary>
    public const double SnapScreenPixels = 90.0;

    /// <summary>Plan 521: what a pair that would turn the held part round (the two nodes point the same way) is handicapped by in the choice of the nearest pair, in metres and in pixels. [H] our choice, a little over the 5 cm between a bay's outer and inner node.</summary>
    public const double SameFacingBiasMetres = 0.06, SameFacingBiasPixels = 8.0;

    /// <summary>Degrees of one rotation step, and of a step with the flip modifier held.</summary>
    public const double RotationStepDegrees = 90.0;
    public const double RotationFlipDegrees = 180.0;

    // ---- nodes -------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The held part's node that mates with <paramref name="parentNode"/>. A stack parent node mates with the held stack node whose own direction is most
    /// opposed to it (the most negative dot product, both in each part's own frame); a single stack node is taken as it is; none means the part cannot mate
    /// there. A surface parent node mates with the held part's <c>node_attach</c>, if it has one.
    /// Plan 490: the directions are compared as they stand in the assembly frame, with the held part turned by <paramref name="heldRotation"/> and the parent by
    /// <paramref name="parentRotation"/> (both identity when null), so an engine held upside down mates with the node that now faces the parent's node.
    /// </summary>
    public static bool TryGetMatingNode(IReadOnlyList<AttachmentNode> heldNodes, AttachmentNode parentNode, out AttachmentNode childNode, Quat? heldRotation = null, Quat? parentRotation = null)
    {
        childNode = default;
        // Plan 485: a fairing base's interstage nodes (twelve of them, inside the shell) are neither snap points nor the node a base mates with: the first of them (a
        // downward one, listed before the bottom node) used to be chosen as the base's mating node, so a base sat 1.19 m off its stack.
        if (Periapsis.Data.Craft.FairingBuild.IsInterstageNode(parentNode.Key))
            return false;
        if (AttachmentNode.IsStackKey(parentNode.Key))
        {
            var count = 0;
            AttachmentNode single = default;
            foreach (var n in heldNodes)
            {
                if (!AttachmentNode.IsStackKey(n.Key) || Periapsis.Data.Craft.FairingBuild.IsInterstageNode(n.Key))
                    continue;
                if (++count == 1)
                    single = n;
            }
            if (count == 0)
                return false;
            if (count == 1)
            {
                childNode = single;
                return true;
            }
            var parentDir = parentRotation is { } pr ? pr.Rotate(Direction(parentNode)).Normalized : Direction(parentNode).Normalized;
            var best = double.MaxValue;
            var found = false;
            foreach (var n in heldNodes)
            {
                if (!AttachmentNode.IsStackKey(n.Key) || Periapsis.Data.Craft.FairingBuild.IsInterstageNode(n.Key))
                    continue;
                var heldDir = heldRotation is { } hr ? hr.Rotate(Direction(n)).Normalized : Direction(n).Normalized;
                var dot = Vec3.Dot(heldDir, parentDir);
                // Plan 525: nodes that point the same way tie (a bay's inner bottom node and its outer top node both face up): the outer one, farthest along its
                // direction from the part's centre, mates. Config order used to decide, so a held bay mated by its inner node.
                var tie = found && System.Math.Abs(dot - best) < 1e-6 && Vec3.Dot(Position(n), Direction(n).Normalized) > Vec3.Dot(Position(childNode), Direction(childNode).Normalized) + 1e-9;
                if (dot < best - 1e-6 || tie)
                {
                    best = dot;
                    childNode = n;
                    found = true;
                }
            }
            return found;
        }
        foreach (var n in heldNodes)
        {
            if (AttachmentNode.IsSurfaceKey(n.Key))
            {
                childNode = n;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Plan 525: whether the held stack node <paramref name="node"/> is shown as able to mate: it is one of the mating nodes (<paramref name="matingKeys"/>) or points the same
    /// way as one (a bay's outer top and inner bottom node both face up, and either would join the same free node).
    /// </summary>
    public static bool MatesLikeAny(AttachmentNode node, IReadOnlyList<AttachmentNode> heldNodes, ISet<string> matingKeys)
    {
        if (matingKeys.Contains(node.Key))
            return true;
        if (!AttachmentNode.IsStackKey(node.Key))
            return false;
        var dir = Direction(node).Normalized;
        foreach (var other in heldNodes)
            if (matingKeys.Contains(other.Key) && Vec3.Dot(dir, Direction(other).Normalized) > 0.999)
                return true;
        return false;
    }

    /// <summary>
    /// Plan 537: the rotation a placed part has in the hand when picked off the craft. A part that hung on a hull by its surface node got its tilt from that hull's normal, which is not
    /// its own: it comes up upright (as from the catalogue) and takes the next surface's normal where it is mounted. A stack-attached part keeps its rotation.
    /// </summary>
    public static Quat PickupBaseRotation(EditorAssemblyDraftEntry entry) =>
        entry.ChildNodeKey is { } child && AttachmentNode.IsSurfaceKey(child) ? Quat.Identity : entry.AssemblyPose.Rotation;

    /// <summary>The distance, in metres, within which a stack node counts as sitting on the surface node of the same part. [H] our choice.</summary>
    public const double SameNodePointMetres = 0.01;

    /// <summary>
    /// Plan 528: whether the stack node <paramref name="node"/> of a placed part is taken by the part's own surface mount: the part hangs on its parent by its <c>node_attach</c>
    /// and the stack node lies on that same point (an antenna's <c>node_stack_bottom</c> and <c>node_attach</c> are one point, the one pressed against the hull). Such a node is
    /// not free and shows no marker; a stack node elsewhere on a surface-mounted part is shown as usual.
    /// </summary>
    public static bool IsStackNodeUsedBySurfaceMount(EditorAssemblyDraftEntry entry, PartDefinition part, AttachmentNode node)
    {
        if (!AttachmentNode.IsStackKey(node.Key) || entry.ChildNodeKey is not { } child || !AttachmentNode.IsSurfaceKey(child))
            return false;
        if (!TryGetSurfaceNode(part.GetAttachmentNodes(), out var surface))
            return false;
        return (Position(node) - Position(surface)).Magnitude < SameNodePointMetres;
    }

    /// <summary>Plan 528: a stack snap farther than this, in metres, loses to a surface mount under the cursor for a part whose stack nodes all sit on its surface node. [H] our choice (about the radius of a size-0 pod).</summary>
    public const double SurfaceBeatsFarStackMetres = 0.25;

    /// <summary>Plan 557: whether the part carries a cargo-bay module (a service bay).</summary>
    public static bool IsCargoBay(PartDefinition part)
    {
        foreach (var n in part.SourceNode.Nodes)
        {
            if (n.Name == "MODULE" && n.GetValues("name") is { Count: > 0 } v && v[0].Trim() == "ModuleCargoBay")
                return true;
        }
        return false;
    }

    /// <summary>
    /// Plan 528: whether every stack node of <paramref name="part"/> lies on its surface node (an antenna's <c>node_stack_bottom</c> and <c>node_attach</c> are one point): such a part is a
    /// radial part first. With a free node anywhere near on screen it stack-snapped there before it ever lay on the hull under the cursor, so the Communotron 88-88 could hardly be surface mounted.
    /// </summary>
    public static bool IsRadialFirst(PartDefinition part)
    {
        var nodes = part.GetAttachmentNodes();
        if (!TryGetSurfaceNode(nodes, out var surface))
            return false;
        // Plan 595: a solid booster is a radial part first as well. Its stack nodes lie metres from its surface node (a Kickback's are 7.4 m out), so with one in hand a free node of the
        // tank under it was within the screen snap and won over the radial decoupler under the cursor: the booster stack-snapped into the tank.
        if (IsSolidBooster(part))
            return true;
        var stacks = 0;
        foreach (var n in nodes)
        {
            if (!AttachmentNode.IsStackKey(n.Key) || Periapsis.Data.Craft.FairingBuild.IsInterstageNode(n.Key))
                continue;
            stacks++;
            if ((Position(n) - Position(surface)).Magnitude >= SameNodePointMetres)
                return false;
        }
        return stacks > 0;
    }

    /// <summary>Plan 595: whether the part is an engine that burns solid fuel (a module <c>ModuleEngines*</c> with a <c>SolidFuel</c> propellant).</summary>
    public static bool IsSolidBooster(PartDefinition part)
    {
        foreach (var module in part.SourceNode.Nodes)
        {
            if (module.Name != "MODULE" || module.GetValues("name") is not { Count: > 0 } v || !v[0].Trim().StartsWith("ModuleEngines", StringComparison.Ordinal))
                continue;
            foreach (var propellant in module.Nodes)
            {
                if (propellant.Name == "PROPELLANT" && propellant.GetValues("name") is { Count: > 0 } p && p[0].Trim() == "SolidFuel")
                    return true;
            }
        }
        return false;
    }

    /// <summary>The part's surface node (<c>node_attach</c>), if it has one.</summary>
    public static bool TryGetSurfaceNode(IReadOnlyList<AttachmentNode> nodes, out AttachmentNode node)
    {
        foreach (var n in nodes)
        {
            if (AttachmentNode.IsSurfaceKey(n.Key))
            {
                node = n;
                return true;
            }
        }
        node = default;
        return false;
    }

    /// <summary>A node's local position, in the part's own frame and metres.</summary>
    public static Vec3 Position(AttachmentNode node) => new(node.PosX, node.PosY, node.PosZ);

    /// <summary>A node's outward direction in the part's own frame.</summary>
    public static Vec3 Direction(AttachmentNode node) => new(node.DirX, node.DirY, node.DirZ);

    /// <summary>Which entry holds <paramref name="nodeKey"/> of <paramref name="entryId"/> (a stack node), described for a message, or null.</summary>
    public static string? FindOccupant(IReadOnlyList<EditorAssemblyDraftEntry> entries, string entryId, string nodeKey)
    {
        if (AttachmentNode.IsSurfaceKey(nodeKey))
            return null;
        foreach (var e in entries)
        {
            if (e.EntryId == entryId && e.ChildNodeKey == nodeKey)
                return e.EntryId + "(own child node, parent=" + e.ParentEntryId + ")";
            if (e.ParentEntryId == entryId && e.ParentNodeKey == nodeKey)
                return e.EntryId + " " + e.PartName;
        }
        return null;
    }

    /// <summary>An attach-rule array as the characters 0 and 1 (or <c>null</c>).</summary>
    public static string RulesText(bool[]? rules)
    {
        if (rules is null)
            return "null";
        var chars = new char[rules.Length];
        for (var i = 0; i < rules.Length; i++)
            chars[i] = rules[i] ? '1' : '0';
        return new string(chars);
    }

    // ---- legality -----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Whether <paramref name="held"/> may mate with <paramref name="parentNode"/> of <paramref name="parent"/>: the parent's node must be free (stack nodes
    /// are exclusive), the held part needs a node to mate with it, and the shared <see cref="AttachmentCompatibility"/> rule must allow the pair.
    /// </summary>
    /// <param name="occupied">Whether the parent's node is already mated (<see cref="EditorAssemblyDraft.IsNodeOccupied"/>).</param>
    public static EditorMateVerdict EvaluateStackMate(PartDefinition held, PartDefinition parent, AttachmentNode parentNode, bool occupied, Quat? heldRotation = null, Quat? parentRotation = null)
    {
        if (AttachmentNode.IsSurfaceKey(parentNode.Key))
            return new EditorMateVerdict(false, "a surface node is not a snap point", default);
        if (occupied)
            return new EditorMateVerdict(false, $"{parentNode.Key} of {parent.Name} is already occupied", default);
        if (!TryGetMatingNode(held.GetAttachmentNodes(), parentNode, out var child, heldRotation, parentRotation))
            return new EditorMateVerdict(false, $"{held.Name} has no node that mates with {parentNode.Key}", default);
        if (held.AttachRules is not { Length: 5 } || parent.AttachRules is not { Length: 5 })
            return new EditorMateVerdict(false, "attach rules are missing", child);
        var verdict = AttachmentCompatibility.Evaluate(child, held.AttachRules, parentNode, parent.AttachRules);
        return verdict.IsLegal
            ? new EditorMateVerdict(true, "", child)
            : new EditorMateVerdict(false, IllegalReason(verdict, held, child, parent, parentNode), child);
    }

    /// <summary>
    /// A part definition as a placed entry has it (plan 753, plan 380): the nodes of its variant and of its saved mount layout (<see cref="PartDefinition.WithSavedB9"/> binds the
    /// <c>ModuleDynamicNodes</c> choice beside the B9 subtypes). The one rule every reader of a placed part's attach nodes shares.
    /// </summary>
    public static PartDefinition BoundTo(PartDefinition definition, EditorAssemblyDraftEntry entry) =>
        Periapsis.Sim.World.ExternalModules.WithProviderNodes( // plan 2110: a part with no saved nodes yet has the nodes its modules give it at their default size
            definition.WithVariant(entry.LaunchSettings?.SelectedVariant).WithSavedB9(entry.KeptModules).WithSavedAttachNodes(entry.KeptModules), entry.KeptModules);

    /// <summary>Plan 2110: the part in hand as its nodes stand: a picked-up subtree's root as its entry binds it, a catalogue part with the nodes its modules give it.</summary>
    public static PartDefinition BoundForHand(PartDefinition definition, IReadOnlyList<EditorAssemblyDraftEntry>? subtree) =>
        subtree is { Count: > 0 } ? BoundTo(definition, subtree[0]) : Periapsis.Sim.World.ExternalModules.WithProviderNodes(definition, null);

    /// <summary>The text for a rule verdict that said no: the node-kind gate (plan 490: the only gate left; node sizes do not decide).</summary>
    public static string IllegalReason(AttachmentCompatibility verdict, PartDefinition held, AttachmentNode heldNode, PartDefinition parent, AttachmentNode parentNode) =>
        $"attach rules forbid {heldNode.Key} on {parentNode.Key} ({held.Name} {RulesText(held.AttachRules)}, {parent.Name} {RulesText(parent.AttachRules)})";

    /// <summary>
    /// A read-only report of what the hover would decide for every node of <paramref name="parentEntryId"/> with <paramref name="held"/> in hand, one line per node
    /// (key, kind, occupied, mating node, verdict, position in the parent's frame). The Unity head's attach diagnosis, here so both heads say the same thing.
    /// </summary>
    public static string Diagnose(EditorAssemblyDraft draft, Func<string, PartDefinition?> lookup, PartDefinition held, string parentEntryId)
    {
        if (!draft.TryGetEntry(parentEntryId, out var entry))
            return "no entry " + parentEntryId + " (entries=" + draft.Entries.Count + ")";
        if (lookup(entry.PartName) is not { } parentDefinition) // plan 380: the parent's nodes are its variant's
            return "target part not in catalogue: " + entry.PartName;
        var parent = BoundTo(parentDefinition, entry);
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("DiagnoseAttach held=").Append(held.Name).Append(" target=").Append(parentEntryId).Append(' ').Append(entry.PartName)
          .Append(" entries=").Append(draft.Entries.Count)
          .Append(" heldRules=").Append(RulesText(held.AttachRules)).Append(" targetRules=").Append(RulesText(parent.AttachRules)).Append('\n');
        var nodes = parent.GetAttachmentNodes();
        if (nodes.Count == 0)
            sb.Append("  (target part has no attach nodes)\n");
        foreach (var node in nodes)
        {
            var surface = AttachmentNode.IsSurfaceKey(node.Key);
            var occupant = FindOccupant(draft.Entries, entry.EntryId, node.Key);
            sb.Append("  ").Append(node.Key).Append(surface ? " surface" : " stack").Append(" occupied=").Append(occupant ?? (surface ? "n/a" : "no"));
            if (surface)
            {
                sb.Append(" skipped=surface-node\n");
                continue;
            }
            var verdict = EvaluateStackMate(held, parent, node, occupant is not null);
            sb.Append(" mate=").Append(verdict.ChildNode.Key ?? "NONE").Append(" legal=").Append(verdict.IsLegal ? "yes" : "NO");
            if (!verdict.IsLegal && occupant is null)
                sb.Append(" (").Append(verdict.Reason).Append(')');
            sb.Append(string.Format(ci, " local=({0:F3},{1:F3},{2:F3})", node.PosX, node.PosY, node.PosZ));
            sb.Append(" wouldSnap=").Append(verdict.IsLegal ? "yes" : "NO").Append('\n');
        }
        sb.Append("  note: hover also needs the held node within ").Append(SnapDistanceMetres.ToString("F1", ci)).Append(" m of the target node (not evaluated here)\n");
        return sb.ToString();
    }

    // ---- stack snap ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The stack node the held part would snap to. The nearest legal pair over every connected parent wins. On one parent the nearest free,
    /// mating node whose mate (the held part's own node, at its place for the current free rotation) lies within <see cref="SnapDistanceMetres"/> is chosen,
    /// then the rule is run on that pair alone: an illegal nearest node means no candidate on that parent, never the next-nearest.
    /// </summary>
    /// <param name="draft">The draft (occupancy).</param>
    /// <param name="lookup">The catalogue by part name.</param>
    /// <param name="poseOf">The pose a head draws an entry at, in the assembly frame (null skips the entry, as an entry with nothing drawn is skipped).</param>
    /// <param name="held">The held part.</param>
    /// <param name="ghostPosition">Where the ghost is before the snap.</param>
    /// <param name="ghostRotation">The ghost's rotation before the snap (the free rotation).</param>
    /// <param name="project">The head's projection of an assembly-frame point to screen pixels (null when it is behind the camera), or null to measure in metres in the assembly frame.</param>
    /// <param name="isNodeVisible">Plan 754: asked, for a node that is in range, whether the view ray to it is clear of the other placed parts (the head's ray test); a node behind another part is not offered. Null: every node is.</param>
    public static EditorStackCandidate? FindStackCandidate(
        EditorAssemblyDraft draft,
        Func<string, PartDefinition?> lookup,
        Func<string, Pose?> poseOf,
        PartDefinition held,
        Vec3 ghostPosition,
        Quat ghostRotation,
        Func<Vec3, (double X, double Y)?>? project = null,
        Func<string, AttachmentNode, bool>? isNodeVisible = null)
    {
        // Plan 353: with a projection the nearest pair is judged on screen, over every part: a part hanging off the side of the craft (a tank on a fuselage) has free nodes
        // that are nowhere near the plane the ghost slides in, and the first parent with any node in range used to win whatever its distance. Without one, the old 3D rule, but
        // still the nearest pair over all parents (not the first parent in draft order).
        var heldNodes = held.GetAttachmentNodes();
        EditorStackCandidate? best = null;
        var bestMeasure = double.MaxValue;
        foreach (var entry in draft.Entries)
        {
            // Plan 335: a part not connected to the root (parked, drawn see-through) is never a snap target.
            if (!draft.IsConnectedToRoot(entry.EntryId))
                continue;
            if (poseOf(entry.EntryId) is not { } parentPose || lookup(entry.PartName) is not { } parentBase) // plan 380: the parent's nodes are its variant's
                continue;
            var parent = BoundTo(parentBase, entry); // plan 753: and its mount layout's
            var parentNodes = parent.GetAttachmentNodes();
            if (parentNodes.Count == 0)
                continue;

            AttachmentNode? nearest = null;
            var nearestChild = default(AttachmentNode);
            var nearestMeasure = double.MaxValue;
            var nearestMetres = 0.0;
            foreach (var parentNode in parentNodes)
            {
                if (AttachmentNode.IsSurfaceKey(parentNode.Key) || draft.IsNodeOccupied(entry.EntryId, parentNode.Key) || IsStackNodeUsedBySurfaceMount(entry, parent, parentNode))
                    continue;
                if (!TryGetMatingNode(heldNodes, parentNode, out var childNode, ghostRotation, parentPose.Rotation))
                    continue;
                var parentNodeWorld = parentPose.TransformPoint(Position(parentNode));
                var childNodeGuess = ghostPosition + ghostRotation.Rotate(Position(childNode));
                double measure;
                if (project is not null)
                {
                    if (project(parentNodeWorld) is not { } screenParent || project(childNodeGuess) is not { } screenChild)
                        continue;
                    var dx = screenParent.X - screenChild.X;
                    var dy = screenParent.Y - screenChild.Y;
                    measure = System.Math.Sqrt(dx * dx + dy * dy);
                    if (measure > SnapScreenPixels)
                        continue;
                }
                else
                {
                    measure = (parentNodeWorld - childNodeGuess).Magnitude;
                    if (measure > SnapDistanceMetres)
                        continue;
                }
                if (isNodeVisible is not null && !isNodeVisible(entry.EntryId, parentNode))
                    continue; // plan 754: a node hidden behind another part is neither shown nor snapped to
                // Plan 521: a service or cargo bay has an inner node (top2) 5 cm from its outer one (top) pointing the other way. A node whose direction already opposes the held
                // node's wins over one that would turn the part round when the two are nearly as close, so the outer node is not lost to the inner one 2 cm nearer the cursor.
                // Plan 549: not when the held node already lies on the side the parent node points to (a part held inside the bay, past the inner node): there the inner node is the one meant.
                var parentDirWorld = parentPose.Rotation.Rotate(Direction(parentNode)).Normalized;
                // Plan 612: "on the side the node points to" needs a margin (a held node exactly on the node, or a float's width past it, is not inside), or the inner node won the tie.
                var heldInsideOfNode = Vec3.Dot(childNodeGuess - parentNodeWorld, parentDirWorld) > SameNodePointMetres;
                if (!heldInsideOfNode && Vec3.Dot(ghostRotation.Rotate(Direction(childNode)).Normalized, parentDirWorld) > 0.0)
                    measure +=project is not null ? SameFacingBiasPixels : SameFacingBiasMetres;
                // Plan 612: two nodes at one point (the Mk3 cargo ramp's top and top2) tie; the outer one (farthest along its own direction from the part's centre) takes the part, not the one the config lists first.
                var tied = nearest is { } current && System.Math.Abs(measure - nearestMeasure) < 1e-6
                    && Vec3.Dot(Position(parentNode), Direction(parentNode).Normalized) > Vec3.Dot(Position(current), Direction(current).Normalized) + 1e-9;
                if (measure < nearestMeasure - 1e-6 || tied)
                {
                    nearestMeasure = measure;
                    nearestMetres = (parentNodeWorld - childNodeGuess).Magnitude;
                    nearest = parentNode;
                    nearestChild = childNode;
                }
            }
            if (nearest is not { } chosen || nearestMeasure >= bestMeasure)
                continue;
            var verdict = EvaluateStackMate(held, parent, chosen, occupied: false, ghostRotation, parentPose.Rotation);
            if (!verdict.IsLegal)
                continue;
            bestMeasure = nearestMeasure;
            best = new EditorStackCandidate(entry.EntryId, chosen, nearestChild, nearestMetres);
        }
        return best;
    }

    /// <summary>
    /// The pose of the held part with <paramref name="childNode"/> on <paramref name="parentNode"/> of a parent at <paramref name="parentPose"/>: the held node's
    /// direction is turned onto the opposite of the parent node's (the smallest rotation from <paramref name="currentRotation"/>), then the nodes coincide.
    /// </summary>
    public static Pose StackGhostPose(Pose parentPose, AttachmentNode parentNode, AttachmentNode childNode, Quat currentRotation)
    {
        var parentDir = parentPose.Rotation.Rotate(Direction(parentNode)).Normalized;
        var rotation = AlignNodeToDirection(currentRotation, Direction(childNode).Normalized, -parentDir);
        var parentNodeWorld = parentPose.TransformPoint(Position(parentNode));
        return new Pose(parentNodeWorld - rotation.Rotate(Position(childNode)), rotation);
    }

    /// <summary>The smallest rotation that takes <paramref name="nodeLocalDirection"/> under <paramref name="current"/> onto <paramref name="targetDirection"/>.</summary>
    public static Quat AlignNodeToDirection(Quat current, Vec3 nodeLocalDirection, Vec3 targetDirection)
    {
        var currentDir = current.Rotate(nodeLocalDirection);
        if (currentDir.SqrMagnitude < 1e-8 || targetDirection.SqrMagnitude < 1e-8)
            return current;
        return (FromToRotation(currentDir.Normalized, targetDirection.Normalized) * current).Normalized;
    }

    /// <summary>Shortest-arc rotation of unit vector <paramref name="from"/> onto unit vector <paramref name="to"/>.</summary>
    public static Quat FromToRotation(Vec3 from, Vec3 to)
    {
        var dot = Vec3.Dot(from, to);
        if (dot > 1.0 - 1e-9)
            return Quat.Identity;
        if (dot < -1.0 + 1e-9)
        {
            var axis = Vec3.Cross(Vec3.UnitX, from);
            if (axis.SqrMagnitude < 1e-12)
                axis = Vec3.Cross(Vec3.UnitY, from);
            return Quat.FromAxisAngle(axis, System.Math.PI);
        }
        var cross = Vec3.Cross(from, to);
        return new Quat(cross.X, cross.Y, cross.Z, 1.0 + dot).Normalized;
    }

    // ---- rotation steps -----------------------------------------------------------------------------------------------------

    /// <summary>The angle of a rotation step: 90 degrees, 180 with the flip modifier.</summary>
    public static double StepDegrees(bool flip) => flip ? RotationFlipDegrees : RotationStepDegrees;

    /// <summary>The axis a step turns about: W/S the frame's X, A/D its Z, Q/E its Y (the signs of the positive keys).</summary>
    public static Vec3 StepAxis(EditorRotationStep step) => step switch
    {
        EditorRotationStep.XPositive or EditorRotationStep.XNegative => Vec3.UnitX,
        EditorRotationStep.ZPositive or EditorRotationStep.ZNegative => Vec3.UnitZ,
        _ => Vec3.UnitY,
    };

    /// <summary>Whether a step turns the negative way.</summary>
    public static bool StepIsNegative(EditorRotationStep step) =>
        step is EditorRotationStep.XNegative or EditorRotationStep.ZNegative or EditorRotationStep.YNegative;

    /// <summary>The in-hand rotation after a step about the frame's axes (applied on top of what was turned before).</summary>
    public static Quat Rotate(Quat inHand, EditorRotationStep step, bool flip)
    {
        var angle = StepDegrees(flip) * (StepIsNegative(step) ? -1.0 : 1.0) * System.Math.PI / 180.0;
        return (Quat.FromAxisAngle(StepAxis(step), angle) * inHand).Normalized;
    }

    // ---- commit -------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A surface mount's stored pose: the ghost's pose measured against the parent's <i>drawn</i> pose and carried onto the parent's <i>stored</i> one. A head's
    /// drawn frame may be shifted from the stored one (a rendered frame re-origined on the centre of mass moves whenever a part is added); the shift is a
    /// translation applied to every part, so the ghost's displacement from the drawn parent cancels it exactly. Rotation passes through.
    /// </summary>
    public static Pose SurfacePoseRelativeToParent(Pose storedParent, Pose drawnParent, Pose ghost) =>
        new(storedParent.Position + (ghost.Position - drawnParent.Position), ghost.Rotation);

    /// <summary>
    /// Puts the held part (and its picked-up branch and its symmetry copies) on the draft. A held root goes back as the root; a candidate attaches (a stack mate
    /// is recomputed from the two nodes, never taken from the ghost; a surface mount keeps where the player aimed); none is a free placement. Copies and
    /// descendants that cannot be placed are skipped and said in <see cref="EditorCommitResult.Warnings"/>.
    /// </summary>
    /// <param name="draft">The draft.</param>
    /// <param name="lookup">The catalogue by part name.</param>
    /// <param name="hand">What is held.</param>
    /// <param name="candidate">The hover candidate, or null for a free placement.</param>
    /// <param name="ghostPose">The ghost's pose in the assembly frame.</param>
    /// <param name="drawnParentPose">The pose a head draws the candidate's parent at (assembly frame), or null when it draws at the stored poses.</param>
    /// <param name="hangarUp">The assembly-frame direction that is up in the hangar.</param>
    /// <param name="drawnPoseOf">The pose a head draws any entry at, for the copies' preview-consistent hover only; the commit itself uses stored poses. May be null.</param>
    public static EditorCommitResult Commit(
        EditorAssemblyDraft draft,
        Func<string, PartDefinition?> lookup,
        EditorInHand hand,
        EditorCandidate? candidate,
        Pose ghostPose,
        Pose? drawnParentPose,
        Vec3 hangarUp,
        Func<string, Pose?>? drawnPoseOf = null)
    {
        // Plan 1510 (the original's behaviour): a part placed on a member of a Mirror group is placed with Mirror, whatever the tool says (the original does not allow radial symmetry there); the
        // tool's own setting is kept for the next placement.
        var tool = draft.ToolMethod;
        if (candidate is not null && EditorSymmetryCopies.ForcesMirror(draft, candidate.ParentEntryId))
            draft.ToolMethod = EditorSymmetryMethod.Mirror;
        try
        {
            return CommitCore(draft, lookup, hand, candidate, ghostPose, drawnParentPose, hangarUp, drawnPoseOf);
        }
        finally
        {
            draft.ToolMethod = tool;
        }
    }

    private static EditorCommitResult CommitCore(
        EditorAssemblyDraft draft,
        Func<string, PartDefinition?> lookup,
        EditorInHand hand,
        EditorCandidate? candidate,
        Pose ghostPose,
        Pose? drawnParentPose,
        Vec3 hangarUp,
        Func<string, Pose?>? drawnPoseOf)
    {
        hand = hand with { Part = BoundForHand(hand.Part, hand.Subtree) }; // plan 2110
        var warnings = new List<string>();
        // Plan 335: a candidate whose parent is not connected to the root is dropped (the part is placed free), whatever head asked for it.
        if (candidate is not null && !hand.WasRoot && !draft.IsConnectedToRoot(candidate.ParentEntryId))
            candidate = null;
        var subtree = hand.Subtree is { Count: > 0 } ? hand.Subtree : null;
        // Plan 1776: a new part a DLL module sizes (Procedural Parts' tank) weighs what its modules give it at their default size, not the config's mass.
        var mass = subtree?[0].MassTonnes ?? Periapsis.Sim.World.ExternalModules.PartScale(hand.Part, null)?.MassTonnes;

        string newRootId;
        if (hand.WasRoot)
        {
            newRootId = draft.InsertRoot(hand.Part.Name, ghostPose, mass);
        }
        else if (candidate is not null)
        {
            Pose pose;
            if (candidate.Surface)
            {
                pose = drawnParentPose is { } drawn && draft.TryGetEntry(candidate.ParentEntryId, out var storedParent)
                    ? SurfacePoseRelativeToParent(storedParent.AssemblyPose, drawn, ghostPose)
                    : ghostPose;
            }
            else if (draft.TryGetEntry(candidate.ParentEntryId, out var parentEntry))
            {
                // Plan 327: the part's own turn about the node axis (WASD/QE in hand) is kept: the held rotation, aligned onto the stored parent's node. ComputeChildPose alone
                // starts from the part's default orientation, so the turn the ghost showed was lost on the click.
                pose = StackGhostPose(parentEntry.AssemblyPose, candidate.ParentNode, candidate.ChildNode, ghostPose.Rotation);
            }
            else
            {
                pose = ghostPose;
            }
            newRootId = draft.AttachAt(candidate.ParentEntryId, candidate.ParentNode, hand.Part.Name, candidate.ChildNode, pose, mass);
        }
        else
        {
            newRootId = draft.PlaceFree(hand.Part.Name, ghostPose, mass);
        }

        // Plan 1806: the held part keeps its module size (TweakScale's scale, its kept nodes) on the new entry: its nodes, mass and drawn size follow from it.
        if (subtree is not null)
            draft.SetKeptModules(newRootId, subtree[0].KeptModules);
        Dictionary<string, string>? primaryMap = null;
        if (subtree is not null)
            primaryMap = CommitSubtreeOnto(draft, lookup, subtree, newRootId, warnings);

        var landed = CommitSymmetryCopies(draft, lookup, hand, candidate, newRootId, ghostPose, primaryMap, hangarUp, drawnPoseOf, warnings, out var entryMaps);

        // Re-placing creates fresh entries: carry each picked-up part's launch settings over (fanned out to the copies just committed).
        if (primaryMap is not null && subtree is not null)
        {
            foreach (var old in subtree)
            {
                if (old.LaunchSettings is { } settings && !settings.IsEmpty && primaryMap.TryGetValue(old.EntryId, out var newId))
                    draft.SetLaunchSettings(newId, settings);
            }
        }

        return new EditorCommitResult(newRootId, landed, warnings, subtree is null ? null : entryMaps);
    }

    /// <summary>
    /// Re-attaches a branch's descendants under <paramref name="newRootId"/>, each keeping its pose relative to its parent from before the pick-up
    /// (new = newParent composed with oldParent inverse composed with oldChild, from the stored poses). A surface child cannot be re-mated node to node: the
    /// parent's generic surface node gives every radial child the same pose. Returns old entry id to new entry id.
    /// </summary>
    public static Dictionary<string, string> CommitSubtreeOnto(
        EditorAssemblyDraft draft,
        Func<string, PartDefinition?> lookup,
        IReadOnlyList<EditorAssemblyDraftEntry> subtree,
        string newRootId,
        List<string> warnings)
    {
        var idMap = new Dictionary<string, string>();
        if (subtree.Count == 0)
            return idMap;
        idMap[subtree[0].EntryId] = newRootId;
        if (subtree.Count <= 1)
            return idMap;

        var byId = new Dictionary<string, EditorAssemblyDraftEntry>(StringComparer.Ordinal);
        foreach (var e in subtree)
            byId[e.EntryId] = e;
        var pending = new List<EditorAssemblyDraftEntry>();
        for (var i = 1; i < subtree.Count; i++)
            pending.Add(subtree[i]);

        var progressed = true;
        while (progressed && pending.Count > 0)
        {
            progressed = false;
            for (var i = pending.Count - 1; i >= 0; i--)
            {
                var e = pending[i];
                if (e.ParentEntryId is null || !idMap.TryGetValue(e.ParentEntryId, out var newParentId))
                    continue;
                if (!byId.TryGetValue(e.ParentEntryId, out var oldParent)
                    || !TryGetNode(lookup, oldParent.PartName, e.ParentNodeKey, out var parentNode)
                    || !TryGetNode(lookup, e.PartName, e.ChildNodeKey, out var childNode))
                {
                    warnings.Add($"could not re-attach descendant '{e.PartName}'");
                    pending.RemoveAt(i);
                    continue;
                }
                Pose pose;
                if (draft.TryGetEntry(newParentId, out var newParent))
                    pose = newParent.AssemblyPose.Compose(oldParent.AssemblyPose.Inverse.Compose(e.AssemblyPose));
                else
                    pose = e.AssemblyPose;
                idMap[e.EntryId] = draft.AttachAt(newParentId, parentNode, e.PartName, childNode, pose, e.MassTonnes);
                draft.SetKeptModules(idMap[e.EntryId], e.KeptModules); // Plan 1806: a rescaled descendant keeps its module size (and so its nodes and mass)
                pending.RemoveAt(i);
                progressed = true;
            }
        }
        if (pending.Count > 0)
            warnings.Add($"{pending.Count} descendant(s) could not be re-attached");

        // Plan 336: a fuel line or strut that rode along keeps its link when the part it reaches came with it (both moved as one body); when that part stayed behind the line
        // is taken off again (its end would no longer meet it). A line with no target at all keeps what it had.
        for (var i = 1; i < subtree.Count; i++)
        {
            var old = subtree[i];
            if (old.LinkedMesh is not { } link || !idMap.TryGetValue(old.EntryId, out var newId))
                continue;
            if (old.LinkTargetEntryId is { } oldTarget && !idMap.ContainsKey(oldTarget))
            {
                draft.Detach(newId);
                idMap.Remove(old.EntryId);
                warnings.Add($"removed '{old.PartName}': the part it reached stayed behind");
                continue;
            }
            draft.SetLinkedMesh(newId, link);
            if (old.FuelLineTargetEntryId is { } fuelTarget)
                draft.SetFuelLineTarget(newId, idMap[fuelTarget]);
            if (old.StrutTargetEntryId is { } strutTarget)
                draft.SetStrutTarget(newId, idMap[strutTarget]);
        }

        // Plan 755: a symmetry group inside the branch (small tanks round a big one, with their engines) is made again among the new entries: the re-attach gave every part a fresh id, and a group id
        // names the old ids, so without this each member stood alone and hovering or picking one took only that one.
        var innerGroups = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        for (var i = 1; i < subtree.Count; i++)
        {
            if (subtree[i].SymmetryGroupId is { Length: > 0 } oldGid && idMap.TryGetValue(subtree[i].EntryId, out var mappedId))
            {
                if (!innerGroups.TryGetValue(oldGid, out var members))
                    innerGroups[oldGid] = members = new List<string>();
                members.Add(mappedId);
            }
        }
        foreach (var (oldGid, members) in innerGroups)
        {
            if (members.Count >= 2)
                draft.FormGroup(members, draft.TryGetGroupSymmetryMethod(oldGid, out var oldMethod) ? oldMethod : null);
        }
        return idMap;
    }

    private static bool TryGetNode(Func<string, PartDefinition?> lookup, string partName, string? nodeKey, out AttachmentNode node)
    {
        node = default;
        if (string.IsNullOrEmpty(partName) || string.IsNullOrEmpty(nodeKey) || lookup(partName) is not { } part)
            return false;
        foreach (var n in part.GetAttachmentNodes())
        {
            if (string.Equals(n.Key, nodeKey, StringComparison.Ordinal))
            {
                node = n;
                return true;
            }
        }
        // Plan 706: a part with no surface node of its own that took a side-mount was attached to the generic surface node (EditorSurfaceAttach.EvaluateMount); the key is stored, the node is not
        // in the definition, so re-attaching a picked-up branch dropped that child (a wheel on a pod).
        if (AttachmentNode.IsSurfaceKey(nodeKey))
        {
            node = new AttachmentNode("node_attach", 0, 0, 0, 0, 1, 0, null);
            return true;
        }
        return false;
    }

    private static List<string> CommitSymmetryCopies(
        EditorAssemblyDraft draft,
        Func<string, PartDefinition?> lookup,
        EditorInHand hand,
        EditorCandidate? candidate,
        string primaryId,
        Pose primaryPose,
        Dictionary<string, string>? primaryMap,
        Vec3 hangarUp,
        Func<string, Pose?>? drawnPoseOf,
        List<string> warnings,
        out IReadOnlyList<IReadOnlyDictionary<string, string>> entryMaps)
    {
        var landed = new List<string> { primaryId };
        var subtree = hand.Subtree is { Count: > 0 } ? hand.Subtree : null;
        var copyMaps = new List<Dictionary<string, string>>();
        if (primaryMap is { Count: > 0 })
            copyMaps.Add(primaryMap);
        entryMaps = copyMaps;
        if (candidate is null || hand.WasRoot)
            return landed;

        var copies = EditorSymmetryCopies.Collect(draft, candidate.ParentEntryId, candidate.Surface, primaryPose, hangarUp, drawnPoseOf, KeepsForwardWhenMirrored(hand.Part), SurfaceNodeDirection(hand.Part), MirrorNegatedAxis(hand.Part), EditorCompoundLink.IsCompound(hand.Part));
        if (copies.Count == 0 && !candidate.Surface)
            copies = EditorSymmetryCopies.CollectStackNodes(draft, lookup, hand.Part, candidate, primaryPose, drawnPoseOf); // plan 1001: the other free nodes of a multi-node part
        if (draft.RadialCount > 1 && candidate.Surface && copies.Count == 0)
            warnings.Add($"no symmetry copies for count {draft.RadialCount} method {draft.ToolMethod} on {candidate.ParentEntryId}");

        for (var i = 0; i < copies.Count; i++)
        {
            var destParentId = copies[i].DestParentId;
            var destNode = candidate.ParentNode;
            var destChild = candidate.ChildNode;
            if (copies[i].ParentNode is { } nodeParent && copies[i].ChildNode is { } nodeChild)
            {
                destNode = nodeParent;
                destChild = nodeChild;
            }

            // A surface mount's copies mate the way the primary did, on the destination's own surface node when it has one.
            if (draft.RadialCount > 1 && candidate.Surface
                && TryGetSurfaceNode(hand.Part.GetAttachmentNodes(), out var surfaceChild)
                && draft.TryGetEntry(destParentId, out var destEntry)
                && lookup(destEntry.PartName) is { } destPart
                && EditorSurfaceAttach.AcceptsSurfaceMounts(destPart))
            {
                destChild = surfaceChild;
                if (TryGetSurfaceNode(destPart.GetAttachmentNodes(), out var surfaceParent))
                    destNode = surfaceParent;
            }

            if (draft.IsNodeOccupied(destParentId, destNode.Key))
            {
                warnings.Add($"skipped copy {i}: node '{destNode.Key}' on '{destParentId}' is occupied");
                continue;
            }
            // Plan 327: a surface mount on a parent with no node_attach of its own has no node to mate: the node here is the stand-in the surface rule made, whose key is "node_attach",
            // and the node-kind gate would read the PARENT's own surface rule (position 1, "may itself be surface-attached": 0 on the Mk1 Cockpit, a pod) as if it were mated. The
            // primary never goes through that gate (EditorSurfaceAttach); the copies must not either, or every copy on such a parent is skipped.
            var legal = candidate.Surface
                ? SurfaceMountLegal(draft, lookup, hand.Part, destParentId)
                : AttachLegal(draft, lookup, hand.Part, destParentId, destNode, destChild);
            if (!legal)
            {
                warnings.Add($"skipped copy {i}: attach is illegal for node '{destNode.Key}' on '{destParentId}'");
                continue;
            }

            var (pose, flipAxis) = copies[i].ParentNode is not null
                ? (copies[i].Pose, -1)
                : EditorSymmetryCopies.CommitPoseWithFlip(draft, primaryId, candidate.ParentEntryId, destParentId, i, hangarUp, copies[i].Pose, KeepsForwardWhenMirrored(hand.Part), SurfaceNodeDirection(hand.Part), candidate.Surface, MirrorNegatedAxis(hand.Part));
            // A fuel line or strut is drawn from a mount to the part it reaches, in the holder's own axes: it is never drawn flipped.
            var id = draft.AttachAt(destParentId, destNode, hand.Part.Name, destChild, pose, subtree?[0].MassTonnes, EditorCompoundLink.IsCompound(hand.Part) ? -1 : flipAxis);
            draft.SetKeptModules(id, subtree?[0].KeptModules); // Plan 1806: the copy is the held part's size, as its mass already is
            landed.Add(id);
            if (subtree is { Count: > 1 })
                copyMaps.Add(CommitSubtreeOnto(draft, lookup, subtree, id, warnings));
        }

        if (landed.Count >= 2)
            draft.FormGroup(landed);

        // The same descendant on every copy is one symmetric set too.
        if (subtree is not null && copyMaps.Count >= 2)
        {
            // Plan 764: only a group with two or more members INSIDE the branch is made again by CommitSubtreeOnto. A part whose group reaches outside the branch (its twins hung on the
            // removed siblings' branches) must still be grouped here, or its own symmetry copies find no counterpart.
            var inside = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 1; i < subtree.Count; i++)
            {
                if (subtree[i].SymmetryGroupId is { Length: > 0 } g)
                    inside[g] = inside.GetValueOrDefault(g) + 1;
            }
            for (var i = 1; i < subtree.Count; i++)
            {
                if (subtree[i].SymmetryGroupId is { Length: > 0 } og && inside[og] >= 2)
                    continue; // plan 755: a part of a group inside the branch keeps its group in each copy (CommitSubtreeOnto)
                var layer = new List<string>();
                foreach (var map in copyMaps)
                {
                    if (map.TryGetValue(subtree[i].EntryId, out var mapped))
                        layer.Add(mapped);
                }
                if (layer.Count >= 2)
                    draft.FormGroup(layer);
            }
        }
        return landed;
    }

    /// <summary>
    /// Plan 353 (revises plan 327): whether the twin of a part may swap its up and down (true) or must keep standing on the ground (false: wheels, landing gear, legs). Both are the reflection of
    /// the primary's frame and keep the fore/aft direction wherever the part's shape allows it (<see cref="EditorSymmetry.MirrorTwin"/>); plan 327 turned every wheel and leg about the
    /// vertical, which flipped them front to back. Decided from the part's name ([H]: the definition carries no module list here): wheel, gear, leg.
    /// </summary>
    /// <summary>
    /// Plan 585 (owner choice): the turn that leans a landing gear or leg, held on a hull in the spaceplane hangar, toward the floor: its strut, which lies along the surface normal, turns about
    /// the horizontal axis across it toward straight down, up to <paramref name="maxDegrees"/>, so a gear on the side of a fuselage hangs wheels down and one on the belly is not moved.
    /// Identity for any other part, a normal that is already down (or up), and outside the spaceplane hangar.
    /// </summary>
    public static Quat GearLean(PartDefinition part, Vec3 normal, Vec3 hangarUp, bool spaceplaneHangar, double maxDegrees = 45.0)
    {
        var name = part.Name;
        var gear = (name.Contains("gear", StringComparison.OrdinalIgnoreCase) || name.Contains("leg", StringComparison.OrdinalIgnoreCase))
            && !name.Contains("wheel", StringComparison.OrdinalIgnoreCase);
        if (!spaceplaneHangar || !gear || normal.SqrMagnitude < 1e-12)
            return Quat.Identity;
        var n = normal.Normalized;
        var down = -hangarUp.Normalized;
        var axis = Vec3.Cross(n, down);
        if (axis.SqrMagnitude < 1e-8)
            return Quat.Identity;
        var angle = System.Math.Min(System.Math.Acos(System.Math.Clamp(Vec3.Dot(n, down), -1.0, 1.0)), maxDegrees * System.Math.PI / 180.0);
        return Quat.FromAxisAngle(axis.Normalized, angle);
    }

    public static bool KeepsForwardWhenMirrored(PartDefinition part) =>
        !(part.Name.Contains("wheel", StringComparison.OrdinalIgnoreCase) || part.Name.Contains("gear", StringComparison.OrdinalIgnoreCase)
          || part.Name.Contains("leg", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The direction of the part's own surface node in its own numbers (its mount axis), or null when it has none, and for a wheel: a wheel's twin is turned half a turn about the vertical
    /// (it is the same wheel back to front, and it stays upright whatever angle its mount has), where the reflection a gear or leg gets would lean it over at a tilted mount.
    /// </summary>
    public static Vec3? SurfaceNodeDirection(PartDefinition part) =>
        TryGetSurfaceNode(part.GetAttachmentNodes(), out var node) ? Direction(node) : null;

    /// <summary>
    /// Plan 540: the local axis (0 = X, 2 = Z) the original negates when it mirrors a part. A mirrored copy is the reflection of the primary's frame; a reflection is not a rotation, so one of the
    /// part's own axes is negated to keep the frame right-handed, and the choice is the part's: the 786 corpus pairs of 59 stock craft in both buildings all fit one of X or Z (never Y), 701 of 786
    /// by this rule [P]: a part with <c>mirrorRefAxis</c> takes that axis (the landing gear LY-01, winglets: Z); else a part whose surface node points along X (fins, wings, control surfaces, wheels,
    /// fuel cells: Z) negates Z; one pointing along Y or Z, or with no node direction (gear bays, RCS, fuselages, engines, panels), negates X. The remaining misses are parts the corpus itself
    /// splits (a mini fuselage 5 to 8).
    /// </summary>
    public static int MirrorNegatedAxis(PartDefinition part) =>
        HasGearAxle(part) ? EditorSymmetry.Pin(StockMirrorNegatedAxis(part)) : StockMirrorNegatedAxis(part);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PartDefinition, object> GearAxleCache = new();
    private static readonly object YesGear = new();
    private static readonly object NoGear = new();

    /// <summary>
    /// Plans 633 and 633b: a landing gear (a free wheel on a strut: <c>ModuleWheelBase</c> of type FREE; not a rover wheel, which has its own rule, nor a leg). Its negated axis is the original's (the model's own
    /// plane of symmetry: Z for the LY-01, whose wheel hangs off to its X side, measured on the drawn model; X for the others), but pinned: the twin is the exact mirror image at any rotation the player gave
    /// the part, whatever lies along the fuselage (the swap of plan 561 turned it end for end). An earlier reading of the axle as the axis to negate (633) mirrored the LY-01's side-offset wheel to the wrong side.
    /// </summary>
    public static bool HasGearAxle(PartDefinition part)
    {
        var cached = GearAxleCache.GetValue(part, p =>
            !p.Name.Contains("wheel", StringComparison.OrdinalIgnoreCase)
            && Periapsis.Data.Parts.WheelPartData.TryParseWheel(p, out var spec) && spec.Kind == Periapsis.Data.Parts.WheelKind.Free
                ? YesGear : NoGear);
        return ReferenceEquals(cached, YesGear);
    }

    /// <summary>The negated axis the stock craft files show (the rule of plan 540), before plan 633's gear exception.</summary>
    public static int StockMirrorNegatedAxis(PartDefinition part)
    {
        var refAxis = part.SourceNode.GetValues("mirrorRefAxis");
        if (refAxis.Count > 0)
        {
            var c = refAxis[0].Split(',');
            if (c.Length == 3
                && double.TryParse(c[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rx)
                && double.TryParse(c[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ry)
                && double.TryParse(c[2].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rz))
            {
                var ax = System.Math.Abs(rx);
                var ay = System.Math.Abs(ry);
                var az = System.Math.Abs(rz);
                if (ax + ay + az > 1e-9)
                    return ax >= ay && ax >= az ? 0 : ay >= az ? 1 : 2;
            }
        }
        if (TryGetSurfaceNode(part.GetAttachmentNodes(), out var node) && Direction(node) is var d && d.SqrMagnitude > 1e-12)
        {
            var x = System.Math.Abs(d.X);
            return x >= System.Math.Abs(d.Y) && x >= System.Math.Abs(d.Z) ? 2 : 0;
        }
        return 0;
    }

    /// <summary>The surface rule the primary was placed under (<see cref="EditorSurfaceAttach.EvaluateMount"/>) for a copy's parent.</summary>
    private static bool SurfaceMountLegal(EditorAssemblyDraft draft, Func<string, PartDefinition?> lookup, PartDefinition held, string parentEntryId) =>
        draft.TryGetEntry(parentEntryId, out var parentEntry) && lookup(parentEntry.PartName) is { } parent
        && EditorSurfaceAttach.EvaluateMount(held, parent, out _, out _, out _);

    private static bool AttachLegal(EditorAssemblyDraft draft, Func<string, PartDefinition?> lookup, PartDefinition held, string parentEntryId, AttachmentNode parentNode, AttachmentNode childNode)
    {
        if (!draft.TryGetEntry(parentEntryId, out var parentEntry) || lookup(parentEntry.PartName) is not { } parentBase)
            return false;
        var parent = BoundTo(parentBase, parentEntry);
        if (held.AttachRules is not { Length: 5 } || parent.AttachRules is not { Length: 5 })
            return false;
        return AttachmentCompatibility.Evaluate(childNode, held.AttachRules, parentNode, parent.AttachRules).IsLegal;
    }
}
