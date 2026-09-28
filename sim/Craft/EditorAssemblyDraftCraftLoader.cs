using Periapsis.Data.Scene;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Maps a <see cref="CraftDocument"/> back to an <see cref="EditorAssemblyDraft"/>,
/// implementing the inverse of <see cref="EditorAssemblyDraftCraftWriter"/>.
/// Resolves part attachments, symmetry groups, and stages per
/// docs/01-config-container-format.md §12.6 and docs/plans/018d-craft-load.md.
/// </summary>
public static class EditorAssemblyDraftCraftLoader
{
    /// <summary>
    /// Result type distinguishing a successful load (populated draft) from failure
    /// (unresolved part names or parent links). Callers use this to render error
    /// messages to the user without exceptions for expected "catalogue mismatch" cases.
    /// </summary>
    public abstract record LoadResult
    {
        /// <summary>Successful load: the draft is fully populated and ready for editing.</summary>
        public sealed record Success(EditorAssemblyDraft Draft) : LoadResult;

        /// <summary>Load failed: an ordered list of problems (missing parts, unresolved links).</summary>
        public sealed record Failure(IReadOnlyList<string> Problems) : LoadResult;
    }

    /// <summary>
    /// Load a <see cref="CraftDocument"/> into an <see cref="EditorAssemblyDraft"/>,
    /// validating parts against a catalogue and reconstructing all parent/child links,
    /// symmetry groups, and stages. Returns success with a fully-populated draft, or
    /// failure with an ordered list of human-readable problem strings (missing part names,
    /// unresolved parent links). No exceptions are thrown for these expected failure modes.
    /// </summary>
    /// <param name="craft">The craft document to load. Throws <see cref="ArgumentNullException"/> if null.</param>
    /// <param name="catalogue">Part catalogue for validation and attachment-node lookups.
    /// Throws <see cref="ArgumentNullException"/> if null.</param>
    /// <returns>A <see cref="LoadResult"/> indicating success or failure.</returns>
    public static LoadResult Load(CraftDocument craft, PartCatalogue catalogue)
    {
        if (craft is null)
            throw new ArgumentNullException(nameof(craft));
        if (catalogue is null)
            throw new ArgumentNullException(nameof(catalogue));

        // Parse facility type from craft header
        var facility = ParseFacility(craft.Type);

        if (craft.Parts.Count == 0)
            return new LoadResult.Success(new EditorAssemblyDraft(facility));

        // Pass 1: Validate all part names exist in the catalogue.
        var missingParts = new HashSet<string>(StringComparer.Ordinal);
        var partNameByIndex = new Dictionary<int, string>();
        for (var i = 0; i < craft.Parts.Count; i++)
        {
            var partName = craft.Parts[i].GetPartName();
            partNameByIndex[i] = partName;
            if (!catalogue.TryGet(partName, out var def) || def is null)
                missingParts.Add(partName);
        }

        if (missingParts.Count > 0)
        {
            var problems = new List<string>(missingParts.Count);
            foreach (var name in missingParts.OrderBy(x => x, StringComparer.Ordinal))
                problems.Add($"Missing part: {name}");
            return new LoadResult.Failure(problems);
        }

        var draft = new EditorAssemblyDraft(facility);
        var entryIdByPartValue = new Dictionary<string, string>(StringComparer.Ordinal);
        var entryIdByPartIndex = new Dictionary<int, string>();
        var unresolvedProblems = new List<string>();

        // Pass 2: Place the root (first PART in file order).
        var rootPart = craft.Parts[0];
        var rootPartName = partNameByIndex[0];
        var rootPose = ReadPose(rootPart);
        var rootMass = GetPartMass(catalogue, rootPartName);
        var rootEntryId = draft.PlaceRoot(rootPartName, rootPose, rootMass);
        entryIdByPartValue[rootPart.PartValue] = rootEntryId;
        entryIdByPartIndex[0] = rootEntryId;

        // Pass 3: Attach remaining parts in file order.
        // Each part's parent is already visited (file-order guarantee), so we can resolve it.
        for (var i = 1; i < craft.Parts.Count; i++)
        {
            var part = craft.Parts[i];
            var partName = partNameByIndex[i];
            var partPose = ReadPose(part);
            var partMass = GetPartMass(catalogue, partName);

            // Determine parent and parent node key via attN/srfN/attm.
            var (parentEntryId, parentNodeKey) = ResolveParent(part, craft, entryIdByPartValue);
            if (parentEntryId is null || parentNodeKey is null)
            {
                unresolvedProblems.Add($"Part '{part.PartValue}': unresolved parent attachment.");
                continue;
            }

            // Look up parent entry and its part definition.
            if (!draft.TryGetEntry(parentEntryId, out var parentEntry))
            {
                unresolvedProblems.Add($"Part '{part.PartValue}': parent entry '{parentEntryId}' not found in draft.");
                continue;
            }

            if (!catalogue.TryGet(parentEntry.PartName, out var parentDef) || parentDef is null)
            {
                unresolvedProblems.Add($"Part '{part.PartValue}': parent part '{parentEntry.PartName}' not in catalogue.");
                continue;
            }

            // Get parent's attach nodes and find the matching parent node by key.
            var parentAttachNodes = AttachmentNode.ParseAll(parentDef);
            AttachmentNode parentNodeValue = default;
            var foundParentNode = false;
            foreach (var n in parentAttachNodes)
            {
                if (string.Equals(n.Key, parentNodeKey, StringComparison.Ordinal))
                {
                    parentNodeValue = n;
                    foundParentNode = true;
                    break;
                }
            }

            // Plan 057: a surface attachment needs no node_attach on the parent (a pod accepts
            // radial parts on its collider). Synthesise the same placeholder surface node the
            // editor mates against; the saved pose, not this node, places the part.
            if (!foundParentNode && AttachmentNode.IsSurfaceKey(parentNodeKey))
            {
                parentNodeValue = new AttachmentNode(parentNodeKey, 0, 0, 0, 0, 1, 0, null);
                foundParentNode = true;
            }

            if (!foundParentNode)
            {
                unresolvedProblems.Add($"Part '{part.PartValue}': parent node '{parentNodeKey}' not found on parent '{parentEntry.PartName}'.");
                continue;
            }

            // Get child's attach nodes for node inference.
            if (!catalogue.TryGet(partName, out var childDef) || childDef is null)
            {
                unresolvedProblems.Add($"Part '{part.PartValue}': part definition not found in catalogue.");
                continue;
            }

            var childAttachNodes = AttachmentNode.ParseAll(childDef);

            // For surface attachments, the child node is always node_attach — don't
            // infer it from proximity, because node_stack_bottom might be closer to
            // the parent's mate point and would incorrectly claim the stack node.
            AttachmentNode childNode;
            if (AttachmentNode.IsSurfaceKey(parentNodeKey))
            {
                var found = false;
                childNode = default;
                foreach (var n in childAttachNodes)
                {
                    if (AttachmentNode.IsSurfaceKey(n.Key))
                    {
                        childNode = n;
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    unresolvedProblems.Add($"Part '{part.PartValue}': surface attachment requires node_attach on child part.");
                    continue;
                }
            }
            else if (!InferChildNode(parentEntry, parentNodeValue, partPose, childAttachNodes, out childNode))
            {
                unresolvedProblems.Add($"Part '{part.PartValue}': no suitable attach node found on child part.");
                continue;
            }

            var entryId = draft.AttachAt(parentEntryId, parentNodeValue, partName, childNode, partPose, partMass);
            entryIdByPartValue[part.PartValue] = entryId;
            entryIdByPartIndex[i] = entryId;
        }

        if (unresolvedProblems.Count > 0)
            return new LoadResult.Failure(unresolvedProblems);

        // Pass 4: Reconstruct symmetry groups.
        ReconstructSymmetry(craft, draft, entryIdByPartIndex);

        // Pass 5: Reconstruct stages.
        ReconstructStages(craft, draft, entryIdByPartIndex);

        return new LoadResult.Success(draft);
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

    private static double? GetPartMass(PartCatalogue catalogue, string partName)
    {
        if (catalogue.TryGet(partName, out var def) && def is not null && def.MassTonnes is double m && m > 0)
            return m;
        return null;
    }

    private static (string? ParentEntryId, string? ParentNodeKey) ResolveParent(
        CraftPart part,
        CraftDocument craft,
        Dictionary<string, string> entryIdByPartValue)
    {
        var srfN = part.GetFirst("srfN");
        var attmRaw = part.GetFirst("attm");
        var attm = int.TryParse(attmRaw, out var a) ? a : 0;

        if (attm == 1 && srfN is not null)
        {
            // Surface attachment: srfN is always "srfAttach,<parentPartValue>"
            return Lookup(ParseAttachmentPartValue(srfN), "node_attach", entryIdByPartValue);
        }

        // Node attachment. attN is "<own node>,<other part>" and a part lists one per occupied
        // stack node: its parent's and its children's. The parent is the one already placed
        // (file order puts parents first). The parent's node is read from the parent's own attN
        // entry that points back at this part (the stock convention); a file written before 051
        // named the parent's node in the child's attN and has no back-pointer, so that value is
        // the fallback.
        foreach (var raw in part.GetValues("attN"))
        {
            var (nodeName, otherValue) = ParseAttachmentPair(raw);
            if (otherValue is null || !entryIdByPartValue.ContainsKey(otherValue))
                continue;

            var parentNodeName = FindBackPointerNode(craft, otherValue, part.PartValue) ?? nodeName;
            return Lookup(otherValue, NormalizeStackKey(parentNodeName), entryIdByPartValue);
        }

        if (srfN is not null)
            return Lookup(ParseAttachmentPartValue(srfN), "node_attach", entryIdByPartValue);

        return (null, null);
    }

    private static (string? ParentEntryId, string? ParentNodeKey) Lookup(
        string? parentPartValue,
        string? parentNodeKey,
        Dictionary<string, string> entryIdByPartValue)
    {
        if (parentPartValue is null || !entryIdByPartValue.TryGetValue(parentPartValue, out var entryId))
            return (null, null);
        return (entryId, parentNodeKey);
    }

    /// <summary>
    /// The node name in <paramref name="parentPartValue"/>'s <c>attN</c> list whose other part is
    /// <paramref name="childPartValue"/>, or null when the parent has no such entry.
    /// </summary>
    private static string? FindBackPointerNode(CraftDocument craft, string parentPartValue, string childPartValue)
    {
        foreach (var candidate in craft.Parts)
        {
            if (!string.Equals(candidate.PartValue, parentPartValue, StringComparison.Ordinal))
                continue;
            foreach (var raw in candidate.GetValues("attN"))
            {
                var (nodeName, otherValue) = ParseAttachmentPair(raw);
                if (string.Equals(otherValue, childPartValue, StringComparison.Ordinal))
                    return nodeName;
            }
            return null;
        }
        return null;
    }

    /// <summary>
    /// Stock files name stack nodes without the <c>node_stack_</c> prefix (<c>bottom</c>); part
    /// definitions key them with it. Older Periapsis files already carry the prefix.
    /// </summary>
    private static string? NormalizeStackKey(string? nodeName)
    {
        if (string.IsNullOrEmpty(nodeName) || AttachmentNode.IsAttachmentKey(nodeName))
            return nodeName;
        return "node_stack_" + nodeName;
    }

    private static (string? NodeKey, string? PartValue) ParseAttachmentPair(string raw)
    {
        var parts = raw.Split(',');
        if (parts.Length < 2)
            return (null, null);
        return (parts[0].Trim(), parts[1].Trim());
    }

    private static string? ParseAttachmentPartValue(string raw)
    {
        var parts = raw.Split(',');
        if (parts.Length < 2)
            return null;
        return parts[1].Trim();
    }

    /// <summary>
    /// Infer which of the child part's attach nodes is mated to the parent.
    /// This is a nearest-match heuristic: compute the parent node's mate point in
    /// assembly space, then find which child node's transformed position (under the
    /// child's given assembly pose) is closest to that mate point. When a part has
    /// no attach nodes at all (unlikely), returns a degenerate synthesized node with
    /// just the correct Key. Returns true on success, false only when the logic itself fails
    /// (which should not happen in normal operation).
    /// </summary>
    private static bool InferChildNode(
        EditorAssemblyDraftEntry parentEntry,
        AttachmentNode parentNode,
        Pose childAssemblyPose,
        IReadOnlyList<AttachmentNode> childAttachNodes,
        out AttachmentNode childNode)
    {
        // Compute parent node's mate point in assembly space.
        var parentNodeLocalPos = new Vec3(parentNode.PosX, parentNode.PosY, parentNode.PosZ);
        var parentMatePoint = parentEntry.AssemblyPose.TransformPoint(parentNodeLocalPos);

        // If child has no attach nodes, synthesize a degenerate one.
        // This is highly unusual (a part with no defined attach points) but must not crash the loader.
        if (childAttachNodes.Count == 0)
        {
            childNode = new AttachmentNode("synthetic", 0, 0, 0, 0, 0, 0, null);
            return true;
        }

        // Find the child node closest to the parent's mate point.
        AttachmentNode bestNode = childAttachNodes[0];
        double bestDistance = double.MaxValue;

        foreach (var node in childAttachNodes)
        {
            var childNodeLocalPos = new Vec3(node.PosX, node.PosY, node.PosZ);
            var childNodeWorldPos = childAssemblyPose.TransformPoint(childNodeLocalPos);
            var distance = (childNodeWorldPos - parentMatePoint).Magnitude;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestNode = node;
            }
        }

        childNode = bestNode;
        return true;
    }

    private static void ReconstructSymmetry(
        CraftDocument craft,
        EditorAssemblyDraft draft,
        Dictionary<int, string> entryIdByPartIndex)
    {
        // Build fully-connected reference sets: each part lists every OTHER member
        // of its group (not itself).
        var symmetryMembers = new Dictionary<int, HashSet<int>>(craft.Parts.Count);
        for (var i = 0; i < craft.Parts.Count; i++)
            symmetryMembers[i] = new HashSet<int>();

        for (var i = 0; i < craft.Parts.Count; i++)
        {
            var part = craft.Parts[i];
            var symValues = part.GetValues("sym");
            foreach (var symPartValue in symValues)
            {
                // Find the index of the part with this PartValue.
                for (var j = 0; j < craft.Parts.Count; j++)
                {
                    if (string.Equals(craft.Parts[j].PartValue, symPartValue, StringComparison.Ordinal))
                    {
                        symmetryMembers[i].Add(j);
                        break;
                    }
                }
            }
        }

        // Union-find to build disjoint groups from the fully-connected reference sets.
        var groupId = new Dictionary<int, int>();
        var nextGroupId = 0;

        for (var i = 0; i < craft.Parts.Count; i++)
        {
            if (groupId.ContainsKey(i))
                continue;

            // Do a BFS from this part to find all transitively connected parts.
            var visited = new HashSet<int>();
            var queue = new Queue<int>();
            queue.Enqueue(i);
            visited.Add(i);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var neighbor in symmetryMembers[current])
                {
                    if (visited.Add(neighbor))
                        queue.Enqueue(neighbor);
                }
            }

            // Assign all visited parts to this group.
            if (visited.Count >= 2)
            {
                foreach (var partIdx in visited)
                    groupId[partIdx] = nextGroupId;
                nextGroupId++;
            }
        }

        // Reconstruct groups from the part indices.
        var groupIds = new HashSet<int>();
        foreach (var gid in groupId.Values)
            groupIds.Add(gid);

        foreach (var gid in groupIds)
        {
            var entryIds = new List<string>();
            var firstPartIdx = -1;
            for (var partIdx = 0; partIdx < craft.Parts.Count; partIdx++)
            {
                if (groupId.TryGetValue(partIdx, out var g) && g == gid)
                {
                    if (firstPartIdx < 0)
                        firstPartIdx = partIdx;
                    if (entryIdByPartIndex.TryGetValue(partIdx, out var eid))
                        entryIds.Add(eid);
                }
            }

            if (entryIds.Count >= 2)
            {
                // Get the symmetry method from any member of the group.
                EditorSymmetryMethod? method = null;
                if (firstPartIdx >= 0)
                {
                    var symMethodStr = craft.Parts[firstPartIdx].GetFirst("symMethod");
                    if (symMethodStr is not null && Enum.TryParse<EditorSymmetryMethod>(symMethodStr, out var m))
                        method = m;
                }

                draft.FormGroup(entryIds, method ?? EditorSymmetryMethod.Mirror);
            }
        }
    }

    private static void ReconstructStages(
        CraftDocument craft,
        EditorAssemblyDraft draft,
        Dictionary<int, string> entryIdByPartIndex)
    {
        // Track the highest istg value.
        int maxIstg = -1;
        for (var i = 0; i < craft.Parts.Count; i++)
        {
            var istgRaw = craft.Parts[i].GetFirst("istg");
            if (istgRaw is not null && int.TryParse(istgRaw, out var istg))
            {
                if (istg >= 0 && istg > maxIstg)
                    maxIstg = istg;
            }
        }

        // Add stage slots (0 through maxIstg).
        if (maxIstg >= 0)
        {
            for (var stage = 0; stage <= maxIstg; stage++)
                draft.AddStage();

            // Assign parts to their stages.
            for (var partIdx = 0; partIdx < craft.Parts.Count; partIdx++)
            {
                var istgRaw = craft.Parts[partIdx].GetFirst("istg");
                if (istgRaw is not null && int.TryParse(istgRaw, out var istg) && istg >= 0)
                {
                    if (entryIdByPartIndex.TryGetValue(partIdx, out var entryId))
                        draft.AssignStage(entryId, istg);
                }
            }
        }
    }

    /// <summary>
    /// Parse the craft document's type header field into an EditorFacility.
    /// Returns VAB as the default if the type is null or not recognized.
    /// </summary>
    private static EditorFacility ParseFacility(string? typeValue)
    {
        if (string.Equals(typeValue, "SPH", StringComparison.Ordinal))
            return EditorFacility.SPH;
        return EditorFacility.VAB;
    }
}
