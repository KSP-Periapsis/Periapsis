using Periapsis.Data.Config;
using Periapsis.Data.Geometry;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Parts;

/// <summary>
/// Parsed RCS thruster data from a part's MODULE children (plan 021d).
/// Same corpus-validated discipline as <see cref="LiftingSurfaceData"/> and
/// <see cref="ReactionWheelData"/>.
/// </summary>
/// <remarks>
/// Confirmed against the reference install:
/// <list type="bullet">
///   <item><description><b>Module node shape:</b> <c>MODULE { name = ModuleRCSFX }</c> — the node's
///   own name is the literal <c>MODULE</c>. No plain <c>ModuleRCS</c> instances found in the stock
///   corpus. See <see cref="LiftingSurfaceData"/>'s note on the reader defect this corrects.</description></item>
///   <item><description><b>Thrust key:</b> <c>thrusterPower</c> — force in <b>kN</b> (e.g.
///   <c>rcsBlockRV-105</c> declares <c>thrusterPower = 1</c>, i.e. 1 kN per nozzle).
///   <see cref="RcsEntry.ThrustNewtons"/> holds newtons.</description></item>
///   <item><description><b>Resource key:</b> <c>resourceName</c> — propellant resource name,
///   confirmed to be <c>MonoPropellant</c> on every instance.</description></item>
///   <item><description><b>Specific impulse:</b> nested <c>atmosphereCurve</c>, keyed by ambient
///   pressure in atmospheres — <c>key = 0 240</c> gives the vacuum figure. This reader takes the
///   vacuum (pressure-zero) key as a single scalar; a pressure-dependent curve is a documented
///   simplification, matching how 021d scopes RCS generally.</description></item>
/// </list>
/// </remarks>
public static class RcsData
{
    /// <summary>Module name confirmed against stock parts.</summary>
    public const string ModuleName = "ModuleRCSFX";

    /// <summary>Literal node name every part module is wrapped in.</summary>
    public const string ModuleNodeName = LiftingSurfaceData.ModuleNodeName;

    /// <summary>Config thrust values are kN; <see cref="RcsEntry.ThrustNewtons"/> is N.</summary>
    public const double KiloNewtonsToNewtons = 1000.0;

    /// <summary>Fallback vacuum Isp (s) when a module declares no <c>atmosphereCurve</c>.</summary>
    public const double DefaultVacuumIspSeconds = 240.0;

    /// <summary>
    /// Per-part RCS data, keyed by <see cref="PartDefinition.JoinKey"/> so a caller can join against the
    /// parts a specific vessel is actually built from. A part with several RCS modules is summed into
    /// one entry. Parts with no RCS module are absent from the result.
    /// </summary>
    public static IReadOnlyDictionary<string, RcsEntry> BuildByPartName(IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var byName = new Dictionary<string, RcsEntry>(StringComparer.Ordinal);

        foreach (var def in parts)
        {
            var thrust = 0.0;
            string? resource = null;
            var isp = 0.0;
            var found = false;
            string? thrusterTransformName = null;

            foreach (var node in def.SourceNode.Nodes)
            {
                if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                    continue;

                var names = node.GetValues("name");
                if (names.Count == 0 || !string.Equals(names[0], ModuleName, StringComparison.Ordinal))
                    continue;

                var powerVals = node.GetValues("thrusterPower");
                if (powerVals.Count == 0 || !double.TryParse(
                        powerVals[0],
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out var power))
                    continue;

                found = true;
                thrust += power * KiloNewtonsToNewtons;

                var resourceVals = node.GetValues("resourceName");
                resource ??= resourceVals.Count > 0 ? resourceVals[0] : "MonoPropellant";

                if (isp == 0)
                    isp = ReadVacuumIsp(node);

                // Block 1: parse the thruster transform name from the module node.
                thrusterTransformName ??= FirstValue(node, "thrusterTransformName");
            }

            if (found)
            {
                // Block 1: parse the model path from the PART node itself.
                // Plan 144: current stock parts name the model inside a MODEL child node
                // (`MODEL { model = Squad/Parts/... }`), not as a key on the PART node. Reading only the PART key
                // found no model for 6 of the 8 stock RCS parts, so no directions resolved and every nozzle fell back
                // to the omnidirectional pool. The three legacy parts that use `mesh = x.mu` (relative to the config
                // file's directory, which a PartDefinition does not carry) still resolve nothing.
                var modelPath = FirstValue(def.SourceNode, "model");
                if (string.IsNullOrEmpty(modelPath))
                {
                    foreach (var child in def.SourceNode.Nodes)
                    {
                        if (string.Equals(child.Name, "MODEL", StringComparison.Ordinal)
                            && FirstValue(child, "model") is { Length: > 0 } inner)
                        {
                            modelPath = inner;
                            break;
                        }
                    }
                }

                byName[def.JoinKey] = new RcsEntry(
                    def.JoinKey,
                    thrust,
                    resource ?? "MonoPropellant",
                    isp > 0 ? isp : DefaultVacuumIspSeconds,
                    ThrusterTransformName: thrusterTransformName,
                    ModelPath: modelPath,
                    ModelScale: def.ModelScale);
            }
        }

        return byName;
    }

    /// <summary>First value for a key from a config node, or null when absent.</summary>
    private static string? FirstValue(ConfigNode node, string key)
    {
        var vals = node.GetValues(key);
        return vals.Count > 0 ? vals[0] : null;
    }

    /// <summary>
    /// Vacuum Isp from a module's <c>atmosphereCurve</c>: the value of the key at pressure 0.
    /// Returns 0 when the curve is absent or unparseable, letting the caller apply its own default.
    /// </summary>
    private static double ReadVacuumIsp(ConfigNode module)
    {
        foreach (var child in module.Nodes)
        {
            if (!string.Equals(child.Name, "atmosphereCurve", StringComparison.Ordinal))
                continue;

            foreach (var key in child.GetValues("key"))
            {
                var parts = key.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2)
                    continue;
                if (!double.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var pressure)
                    || pressure != 0)
                    continue;
                if (double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var isp))
                    return isp;
            }
        }

        return 0;
    }

    /// <summary>
    /// Resolve per-nozzle push directions from .mu models (plan 029, Block 2).
    /// Returns a new dictionary with the same keys but with <see cref="RcsEntry.Directions"/>
    /// populated for entries whose models could be loaded and whose transforms were found.
    /// Entries without both <see cref="RcsEntry.ModelPath"/> and
    /// <see cref="RcsEntry.ThrusterTransformName"/> are returned unchanged (empty directions).
    /// Missing model files or missing transforms are handled gracefully — the entry's directions
    /// remain empty, and the caller falls back to omnidirectional behaviour.
    /// </summary>
    /// <param name="entries">The dictionary from <see cref="BuildByPartName"/>.</param>
    /// <param name="installRoot">
    /// Root of the game install (e.g. from PERIAPSIS_KSP_INSTALL env var).
    /// The .mu file path is <c>Path.Combine(installRoot, "GameData", modelPath)</c>.
    /// </param>
    public static IReadOnlyDictionary<string, RcsEntry> ResolveDirections(
        IReadOnlyDictionary<string, RcsEntry> entries,
        string installRoot)
    {
        Guard.ThrowIfNull(entries);
        Guard.ThrowIfNullOrEmpty(installRoot);

        var result = new Dictionary<string, RcsEntry>(entries.Count, StringComparer.Ordinal);

        foreach (var kvp in entries)
        {
            var entry = kvp.Value;
            var directions = TryResolveDirections(entry, installRoot);
            if (directions is { Count: > 0 })
            {
                result[kvp.Key] = entry with { Directions = directions, Positions = TryResolvePositions(entry, installRoot, directions.Count) };
            }
            else
            {
                result[kvp.Key] = entry;
            }
        }

        return result;
    }

    /// <summary>
    /// Try to resolve directions for a single entry. Returns null when the model cannot be loaded
    /// or the transform is not found.
    /// </summary>
    private static IReadOnlyList<Vec3d>? TryResolveDirections(RcsEntry entry, string installRoot)
    {
        if (string.IsNullOrEmpty(entry.ModelPath) || string.IsNullOrEmpty(entry.ThrusterTransformName))
            return null;

        // Build the full .mu file path. The model key may or may not include the .mu extension.
        var modelPath = entry.ModelPath!;
        if (!modelPath.EndsWith(".mu", StringComparison.OrdinalIgnoreCase))
            modelPath += ".mu";
        var fullPath = Path.Combine(installRoot, "GameData", modelPath);

        if (!File.Exists(fullPath))
            return null;

        ModelExtract extract;
        try
        {
            extract = MuMeshExtractor.ExtractFile(fullPath);
        }
        catch
        {
            return null;
        }

        if (extract.RootObject is null)
            return null;

        // Find the named transform in the hierarchy.
        var found = FindTransform(extract.RootObject, entry.ThrusterTransformName!);
        if (found is null)
            return null;

        // Collect directions from the transform and its children.
        // The accumulated rotation from root to the found transform is computed during the search.
        var accumRot = AccumulateRotation(extract.RootObject, entry.ThrusterTransformName!);

        var directions = new List<Vec3d>();
        CollectDirections(found, accumRot, directions);

        if (directions.Count == 0)
        {
            // If the named transform itself has no children, use its own forward direction.
            var localForward = new Vec3d(0, 0, 1);
            var worldDir = RotateByQuaternion(accumRot, localForward);
            directions.Add(ConvertAssemblyToBodyFrame(worldDir));
        }

        return directions;
    }

    /// <summary>Nozzle positions parallel to the directions, or null when the count does not line up.</summary>
    private static IReadOnlyList<Vec3d>? TryResolvePositions(RcsEntry entry, string installRoot, int expectedCount)
    {
        var modelPath = entry.ModelPath!;
        if (!modelPath.EndsWith(".mu", StringComparison.OrdinalIgnoreCase))
            modelPath += ".mu";
        try
        {
            var extract = MuMeshExtractor.ExtractFile(Path.Combine(installRoot, "GameData", modelPath));
            if (extract.RootObject is null)
                return null;
            var list = CollectPositions(extract.RootObject, entry.ThrusterTransformName!, entry.ModelScale);
            return list is { Count: > 0 } && list.Count == expectedCount ? list : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Find a named transform in the hierarchy. Returns the node or null.
    /// </summary>
    private static ObjectNode? FindTransform(ObjectNode root, string name)
    {
        if (string.Equals(root.Name, name, StringComparison.Ordinal))
            return root;
        foreach (var child in root.Children)
        {
            var found = FindTransform(child, name);
            if (found != null)
                return found;
        }
        return null;
    }

    /// <summary>
    /// Accumulate rotation (as quaternion xyzw doubles) from root to the named transform.
    /// Returns the accumulated rotation as (x, y, z, w).
    /// </summary>
    private static (double x, double y, double z, double w) AccumulateRotation(
        ObjectNode root, string targetName)
    {
        // BFS/DFS to find the path from root to target, accumulating rotations.
        return AccumulateRotationRecursive(root, targetName, (0, 0, 0, 1));
    }

    private static (double x, double y, double z, double w) AccumulateRotationRecursive(
        ObjectNode node, string targetName, (double x, double y, double z, double w) parentRot)
    {
        // Combine parent rotation with this node's local rotation.
        var localRot = NodeToQuaternion(node);
        var combined = MultiplyQuaternions(parentRot, localRot);

        if (string.Equals(node.Name, targetName, StringComparison.Ordinal))
            return combined;

        foreach (var child in node.Children)
        {
            var result = AccumulateRotationRecursive(child, targetName, combined);
            // If we found the target, the result will differ from identity-only propagation.
            // We can't easily signal "not found" with a quaternion, so we use a different approach.
            if (ContainsTarget(child, targetName))
                return result;
        }

        // Target not in this subtree — return identity (caller will ignore this).
        return (0, 0, 0, 1);
    }

    private static bool ContainsTarget(ObjectNode node, string name)
    {
        if (string.Equals(node.Name, name, StringComparison.Ordinal))
            return true;
        foreach (var child in node.Children)
            if (ContainsTarget(child, name))
                return true;
        return false;
    }

    /// <summary>
    /// Collect push directions from a transform and its children recursively.
    /// If the node has children, collect from children (not from the node itself).
    /// If the node has no children, use its own forward direction.
    /// </summary>
    private static void CollectDirections(
        ObjectNode node,
        (double x, double y, double z, double w) parentRotation,
        List<Vec3d> directions)
    {
        if (node.Children.Count > 0)
        {
            // Accumulate this node's rotation and recurse into children.
            var localRot = NodeToQuaternion(node);
            var combined = MultiplyQuaternions(parentRotation, localRot);
            foreach (var child in node.Children)
                CollectDirections(child, combined, directions);
        }
        else
        {
            // Leaf node: extract its forward direction.
            var localRot = NodeToQuaternion(node);
            var worldRot = MultiplyQuaternions(parentRotation, localRot);
            var localForward = new Vec3d(0, 0, 1);
            var worldDir = RotateByQuaternion(worldRot, localForward);
            directions.Add(ConvertAssemblyToBodyFrame(worldDir));
        }
    }

    /// <summary>
    /// Plan 145: model-frame positions of the nozzle transforms, in the same order as the directions
    /// <see cref="CollectDirections"/> yields. Each is the chain of local transforms from the model root (the root's own
    /// scale included, as the loader applies it) times <paramref name="modelScale"/> (the part's rescaleFactor, the same
    /// factor <see cref="PartDefinition.ModelScale"/> gives the drawn model). Assembly frame converted to body frame.
    /// </summary>
    private static List<Vec3d>? CollectPositions(ObjectNode root, string targetName, double modelScale)
    {
        var result = new List<Vec3d>();
        var found = WalkToTarget(root, targetName, (0, 0, 0, 1), new Vec3d(0, 0, 0), new Vec3d(1, 1, 1), modelScale, result);
        return found ? result : null;
    }

    private static bool WalkToTarget(
        ObjectNode node, string targetName,
        (double x, double y, double z, double w) parentRot, Vec3d parentPos, Vec3d parentScale,
        double modelScale, List<Vec3d> output)
    {
        var rot = MultiplyQuaternions(parentRot, NodeToQuaternion(node));
        var pos = ChildOrigin(node, parentRot, parentPos, parentScale);
        var scale = new Vec3d(parentScale.X * Component(node.Scale, 0, 1), parentScale.Y * Component(node.Scale, 1, 1),
            parentScale.Z * Component(node.Scale, 2, 1));

        if (string.Equals(node.Name, targetName, StringComparison.Ordinal))
        {
            CollectLeafPositions(node, rot, pos, scale, modelScale, output);
            return true;
        }

        foreach (var child in node.Children)
            if (WalkToTarget(child, targetName, rot, pos, scale, modelScale, output))
                return true;
        return false;
    }

    private static void CollectLeafPositions(
        ObjectNode node, (double x, double y, double z, double w) rot, Vec3d pos, Vec3d scale,
        double modelScale, List<Vec3d> output)
    {
        if (node.Children.Count == 0)
        {
            output.Add(ConvertAssemblyToBodyFrame(pos * modelScale));
            return;
        }
        foreach (var child in node.Children)
        {
            var childPos = ChildOrigin(child, rot, pos, scale);
            var childRot = MultiplyQuaternions(rot, NodeToQuaternion(child));
            var childScale = new Vec3d(scale.X * Component(child.Scale, 0, 1), scale.Y * Component(child.Scale, 1, 1),
                scale.Z * Component(child.Scale, 2, 1));
            CollectLeafPositions(child, childRot, childPos, childScale, modelScale, output);
        }
    }

    /// <summary>Origin of <paramref name="node"/> in the model root's space, given its parent's accumulated transform.</summary>
    private static Vec3d ChildOrigin(ObjectNode node, (double x, double y, double z, double w) parentRot, Vec3d parentPos, Vec3d parentScale)
    {
        var local = new Vec3d(Component(node.Position, 0) * parentScale.X, Component(node.Position, 1) * parentScale.Y,
            Component(node.Position, 2) * parentScale.Z);
        return parentPos + RotateByQuaternion(parentRot, local);
    }

    private static double Component(float[] v, int i, double fallback = 0) => v.Length > i ? v[i] : fallback;

    /// <summary>Convert an ObjectNode's float rotation (xyzw) to a double quaternion tuple.</summary>
    private static (double x, double y, double z, double w) NodeToQuaternion(ObjectNode node)
    {
        var r = node.Rotation;
        if (r.Length >= 4)
            return (r[0], r[1], r[2], r[3]);
        return (0, 0, 0, 1); // identity
    }

    /// <summary>Hamilton product of two quaternions (a * b): apply b first, then a.</summary>
    private static (double x, double y, double z, double w) MultiplyQuaternions(
        (double x, double y, double z, double w) a,
        (double x, double y, double z, double w) b)
    {
        return (
            a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
            a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
            a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
            a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
    }

    /// <summary>Rotate a vector by a quaternion (xyzw tuple).</summary>
    private static Vec3d RotateByQuaternion((double x, double y, double z, double w) q, Vec3d v)
    {
        // t = 2 * cross(q.xyz, v); v' = v + q.w * t + cross(q.xyz, t)
        var qv = new Vec3d(q.x, q.y, q.z);
        var t = qv.Cross(v) * 2.0;
        return v + t * q.w + qv.Cross(t);
    }

    /// <summary>
    /// Convert a direction from assembly frame (.mu root space) to body frame.
    /// Same conversion as CraftAssembly.AssemblyToBodyPosition: 90° rotation about +X.
    /// Assembly +Y → body +Z, assembly +Z → body −Y, assembly +X → body +X.
    /// </summary>
    private static Vec3d ConvertAssemblyToBodyFrame(Vec3d assemblyDir)
    {
        // 90° about +X: (x, y, z) → (x, -z, y)
        return new Vec3d(assemblyDir.X, -assemblyDir.Z, assemblyDir.Y);
    }

    /// <summary>RCS thruster data for a single part.</summary>
    public readonly record struct RcsEntry(
        /// <summary>Part name — used to join with CraftAssemblyPart.PartName at runtime.</summary>
        string PartName,
        /// <summary>Total thrust in newtons from this part's RCS module(s).</summary>
        double ThrustNewtons,
        /// <summary>Propellant resource name, e.g. <c>MonoPropellant</c>.</summary>
        string ResourceName,
        /// <summary>Vacuum specific impulse in seconds, for the propellant-drain mass flow.</summary>
        double VacuumIspSeconds,
        /// <summary>
        /// Name of the transform in the .mu model that holds the nozzle direction(s)
        /// (from <c>thrusterTransformName</c> in the ModuleRCSFX node). Null when not parsed.
        /// </summary>
        string? ThrusterTransformName = null,
        /// <summary>
        /// Path to the .mu model file (from the <c>model</c> key on the PART node).
        /// Null when not parsed.
        /// </summary>
        string? ModelPath = null,
        /// <summary>
        /// Per-nozzle push directions resolved from the .mu model (plan 029).
        /// Empty when the model could not be loaded or the transform was not found;
        /// the caller falls back to omnidirectional behaviour in that case.
        /// Directions are in the BODY frame (same as ComRelativePosition), after
        /// handedness conversion from the .mu (Unity left-handed) model.
        /// </summary>
        IReadOnlyList<Vec3d>? Directions = null,
        /// <summary>
        /// Plan 145: the rescaleFactor-scaled factor from model units to metres (<see cref="PartDefinition.ModelScale"/>).
        /// </summary>
        double ModelScale = 1.0,
        /// <summary>
        /// Plan 145: per-nozzle positions (metres, part's body frame, relative to the part origin), parallel to
        /// <see cref="Directions"/>. Null when not resolved; the caller then uses the part origin.
        /// </summary>
        IReadOnlyList<Vec3d>? Positions = null)
    {
        /// <summary>Directions, never null — empty list when unresolved.</summary>
        public IReadOnlyList<Vec3d> ResolvedDirections => Directions ?? EmptyDirections;
    }

    /// <summary>Shared empty list for entries with no resolved directions.</summary>
    private static readonly IReadOnlyList<Vec3d> EmptyDirections = Array.Empty<Vec3d>();
}
