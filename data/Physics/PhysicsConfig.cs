using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Sim.Curves;

namespace Periapsis.Data.Physics;

/// <summary>
/// One named lifting-surface curve set from <c>LIFTING_SURFACE_CURVES</c> (docs/09
/// -simulation-core.md §1.4.3): a <c>LIFTING_SURFACE</c> node keyed by its <c>name</c> pair, holding
/// four child curve nodes. Confirmed directly against the reference install's <c>Physics.cfg</c>
/// (not inferred from the plan text): each <c>LIFTING_SURFACE</c> node has a flat <c>name = ...</c>
/// pair followed by four child curve nodes named <c>lift</c>, <c>liftMach</c>, <c>drag</c>,
/// <c>dragMach</c> — no further nesting.
/// </summary>
public sealed class LiftingSurfaceCurveSet
{
    public LiftingSurfaceCurveSet(
        string name,
        IReadOnlyList<Keyframe> lift,
        IReadOnlyList<Keyframe> liftMach,
        IReadOnlyList<Keyframe> drag,
        IReadOnlyList<Keyframe> dragMach)
    {
        Guard.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Lift = lift ?? throw new ArgumentNullException(nameof(lift));
        LiftMach = liftMach ?? throw new ArgumentNullException(nameof(liftMach));
        Drag = drag ?? throw new ArgumentNullException(nameof(drag));
        DragMach = dragMach ?? throw new ArgumentNullException(nameof(dragMach));
    }

    /// <summary>One of <c>Default</c>, <c>BodyLift</c>, <c>CapsuleBottom</c>, <c>SpeedBrake</c> in the
    /// reference install (docs/09 §1.4.3); a loader must not assume this closed set for mods.</summary>
    public string Name { get; }

    /// <summary>Converts Sin(AoA) into a lift coefficient (Cl); shipped-comment role summary.</summary>
    public IReadOnlyList<Keyframe> Lift { get; }

    /// <summary>Converts mach number into a multiplier to Cl.</summary>
    public IReadOnlyList<Keyframe> LiftMach { get; }

    /// <summary>Converts Sin(AoA) into a drag coefficient (Cd).</summary>
    public IReadOnlyList<Keyframe> Drag { get; }

    /// <summary>Converts mach number into a multiplier to Cd.</summary>
    public IReadOnlyList<Keyframe> DragMach { get; }
}

/// <summary>
/// Parsed <c>Physics.cfg</c> (docs/09-simulation-core.md §1.4). Global aero scalars are plain
/// top-level <c>key = value</c> pairs at file scope — not nested in any node — confirmed directly
/// against the reference install's <c>Physics.cfg</c>. The seven <c>DRAG_*</c> nodes are likewise
/// top-level nodes, each holding <c>key = mach value inTangent outTangent</c> lines (always 4-field
/// in the reference file; §1.4.2 documents the roles). <c>LIFTING_SURFACE_CURVES</c> is a single
/// top-level node containing exactly four <c>LIFTING_SURFACE</c> child nodes (§1.4.3).
/// </summary>
public sealed class PhysicsConfig
{
    public const string DragTipNode = "DRAG_TIP";
    public const string DragSurfaceNode = "DRAG_SURFACE";
    public const string DragTailNode = "DRAG_TAIL";
    public const string DragMultiplierNode = "DRAG_MULTIPLIER";
    public const string DragCdNode = "DRAG_CD";
    public const string DragCdPowerNode = "DRAG_CD_POWER";
    public const string DragPseudoReynoldsNode = "DRAG_PSEUDOREYNOLDS";
    public const string LiftingSurfaceCurvesNode = "LIFTING_SURFACE_CURVES";
    public const string LiftingSurfaceNode = "LIFTING_SURFACE";

    public PhysicsConfig(
        double dragMultiplier,
        double dragCubeMultiplier,
        double angularDragMultiplier,
        double liftMultiplier,
        double liftDragMultiplier,
        double bodyLiftMultiplier,
        double partRBMassMin,
        IReadOnlyList<Keyframe> dragTip,
        IReadOnlyList<Keyframe> dragSurface,
        IReadOnlyList<Keyframe> dragTail,
        IReadOnlyList<Keyframe> dragMultiplierCurve,
        IReadOnlyList<Keyframe> dragCd,
        IReadOnlyList<Keyframe> dragCdPower,
        IReadOnlyList<Keyframe> dragPseudoReynolds,
        IReadOnlyDictionary<string, LiftingSurfaceCurveSet> liftingSurfaceCurves)
    {
        DragMultiplier = dragMultiplier;
        DragCubeMultiplier = dragCubeMultiplier;
        AngularDragMultiplier = angularDragMultiplier;
        LiftMultiplier = liftMultiplier;
        LiftDragMultiplier = liftDragMultiplier;
        BodyLiftMultiplier = bodyLiftMultiplier;
        PartRBMassMin = partRBMassMin;
        DragTip = dragTip ?? throw new ArgumentNullException(nameof(dragTip));
        DragSurface = dragSurface ?? throw new ArgumentNullException(nameof(dragSurface));
        DragTail = dragTail ?? throw new ArgumentNullException(nameof(dragTail));
        DragMultiplierCurve = dragMultiplierCurve ?? throw new ArgumentNullException(nameof(dragMultiplierCurve));
        DragCd = dragCd ?? throw new ArgumentNullException(nameof(dragCd));
        DragCdPower = dragCdPower ?? throw new ArgumentNullException(nameof(dragCdPower));
        DragPseudoReynolds = dragPseudoReynolds ?? throw new ArgumentNullException(nameof(dragPseudoReynolds));
        LiftingSurfaceCurves = liftingSurfaceCurves ?? throw new ArgumentNullException(nameof(liftingSurfaceCurves));
    }

    // --- §1.4.1 aerodynamic force scalars ---------------------------------------------------

    /// <summary>Global multiplier to drag.</summary>
    public double DragMultiplier { get; }

    /// <summary>Multiplier to drag from drag cubes.</summary>
    public double DragCubeMultiplier { get; }

    /// <summary>Global multiplier to angular drag.</summary>
    public double AngularDragMultiplier { get; }

    /// <summary>Multiplier to lift from lifting/control surfaces.</summary>
    public double LiftMultiplier { get; }

    /// <summary>Multiplier to drag from lifting/control surfaces.</summary>
    public double LiftDragMultiplier { get; }

    /// <summary>Multiplier to lift from non-lifting/control-surface parts.</summary>
    public double BodyLiftMultiplier { get; }

    /// <summary>Minimum mass a part's RigidBody can have.</summary>
    public double PartRBMassMin { get; }

    // --- §1.4.2 mach-indexed drag curves -----------------------------------------------------

    /// <summary>Multiplier to dragcube drag when the face points towards the velocity vector.</summary>
    public IReadOnlyList<Keyframe> DragTip { get; }

    /// <summary>Multiplier to dragcube drag when the face points orthogonal to the velocity vector.</summary>
    public IReadOnlyList<Keyframe> DragSurface { get; }

    /// <summary>Multiplier to dragcube drag when the face points away from the velocity vector.</summary>
    public IReadOnlyList<Keyframe> DragTail { get; }

    /// <summary>Overall multiplier to drag based on mach.</summary>
    public IReadOnlyList<Keyframe> DragMultiplierCurve { get; }

    /// <summary>The final Cd of a given facing, evaluated on this curve.</summary>
    public IReadOnlyList<Keyframe> DragCd { get; }

    /// <summary>Power the final Cd of a given facing is raised to, indexed by mach.</summary>
    public IReadOnlyList<Keyframe> DragCdPower { get; }

    /// <summary>Converts a pseudo-Reynolds number (density * velocity) into a Cd multiplier.</summary>
    public IReadOnlyList<Keyframe> DragPseudoReynolds { get; }

    // --- §1.4.3 lifting-surface curve sets ---------------------------------------------------

    /// <summary>Keyed by <c>name</c> (<c>Default</c>, <c>BodyLift</c>, <c>CapsuleBottom</c>,
    /// <c>SpeedBrake</c> in the reference install).</summary>
    public IReadOnlyDictionary<string, LiftingSurfaceCurveSet> LiftingSurfaceCurves { get; }

    /// <summary>Parse a raw <c>Physics.cfg</c> text via <see cref="ConfigParser"/>.</summary>
    public static PhysicsConfig Parse(string configText)
    {
        var result = ConfigParser.Parse(configText);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                "Physics.cfg parse failed: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        return FromFile(result.File);
    }

    /// <summary>Parse <c>Physics.cfg</c> from disk via <see cref="ConfigParser.ParseFile"/>.</summary>
    public static PhysicsConfig ParseFile(string path)
    {
        Guard.ThrowIfNullOrWhiteSpace(path);
        var result = ConfigParser.ParseFile(path);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                $"Physics.cfg parse failed for '{path}': " +
                string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        return FromFile(result.File);
    }

    /// <summary>
    /// Build a <see cref="PhysicsConfig"/> from an already-parsed <see cref="ConfigFile"/>. The scalar
    /// keys and the seven <c>DRAG_*</c>/<c>LIFTING_SURFACE_CURVES</c> nodes are all file-scope
    /// (docs/09 §1.4), so this reads directly off <paramref name="file"/>'s pairs and nodes rather than
    /// searching a wrapping node.
    /// </summary>
    public static PhysicsConfig FromFile(ConfigFile file)
    {
        Guard.ThrowIfNull(file);

        var dragMultiplier = RequireDouble(file, "dragMultiplier");
        var dragCubeMultiplier = RequireDouble(file, "dragCubeMultiplier");
        var angularDragMultiplier = RequireDouble(file, "angularDragMultiplier");
        var liftMultiplier = RequireDouble(file, "liftMultiplier");
        var liftDragMultiplier = RequireDouble(file, "liftDragMultiplier");
        var bodyLiftMultiplier = RequireDouble(file, "bodyLiftMultiplier");
        var partRBMassMin = RequireDouble(file, "partRBMassMin");

        var dragTip = CurveNode.Parse(RequireNode(file, DragTipNode));
        var dragSurface = CurveNode.Parse(RequireNode(file, DragSurfaceNode));
        var dragTail = CurveNode.Parse(RequireNode(file, DragTailNode));
        var dragMultiplierCurve = CurveNode.Parse(RequireNode(file, DragMultiplierNode));
        var dragCd = CurveNode.Parse(RequireNode(file, DragCdNode));
        var dragCdPower = CurveNode.Parse(RequireNode(file, DragCdPowerNode));
        var dragPseudoReynolds = CurveNode.Parse(RequireNode(file, DragPseudoReynoldsNode));

        var liftingSurfaceCurves = ParseLiftingSurfaceCurves(RequireNode(file, LiftingSurfaceCurvesNode));

        return new PhysicsConfig(
            dragMultiplier,
            dragCubeMultiplier,
            angularDragMultiplier,
            liftMultiplier,
            liftDragMultiplier,
            bodyLiftMultiplier,
            partRBMassMin,
            dragTip,
            dragSurface,
            dragTail,
            dragMultiplierCurve,
            dragCd,
            dragCdPower,
            dragPseudoReynolds,
            liftingSurfaceCurves);
    }

    private static IReadOnlyDictionary<string, LiftingSurfaceCurveSet> ParseLiftingSurfaceCurves(ConfigNode node)
    {
        var sets = new Dictionary<string, LiftingSurfaceCurveSet>(StringComparer.Ordinal);
        foreach (var child in node.Nodes)
        {
            if (!string.Equals(child.Name, LiftingSurfaceNode, StringComparison.Ordinal))
                continue;

            var names = child.GetValues("name");
            if (names.Count == 0 || string.IsNullOrWhiteSpace(names[0]))
                throw new InvalidOperationException(
                    $"{LiftingSurfaceCurvesNode}/{LiftingSurfaceNode}: missing required 'name' key.");
            var name = names[0];

            var lift = CurveNode.Parse(RequireChildNode(child, "lift"));
            var liftMach = CurveNode.Parse(RequireChildNode(child, "liftMach"));
            var drag = CurveNode.Parse(RequireChildNode(child, "drag"));
            var dragMach = CurveNode.Parse(RequireChildNode(child, "dragMach"));

            if (!sets.TryAdd(name, new LiftingSurfaceCurveSet(name, lift, liftMach, drag, dragMach)))
                throw new InvalidOperationException(
                    $"{LiftingSurfaceCurvesNode}: duplicate {LiftingSurfaceNode} name '{name}'.");
        }

        return sets;
    }

    private static ConfigNode RequireChildNode(ConfigNode parent, string name)
    {
        var match = parent.Nodes.FirstOrDefault(n => string.Equals(n.Name, name, StringComparison.Ordinal));
        if (match is null)
            throw new InvalidOperationException($"{parent.Name}: missing required child node '{name}'.");
        return match;
    }

    private static ConfigNode RequireNode(ConfigFile file, string name)
    {
        var match = file.Nodes.FirstOrDefault(n => string.Equals(n.Name, name, StringComparison.Ordinal));
        if (match is null)
            throw new InvalidOperationException($"Physics.cfg: missing required top-level node '{name}'.");
        return match;
    }

    private static double RequireDouble(ConfigFile file, string key)
    {
        var values = file.Pairs.Where(p => p.Key == key).ToList();
        if (values.Count == 0)
            throw new InvalidOperationException($"Physics.cfg: missing required top-level key '{key}'.");
        var raw = values[0].Value;
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            throw new InvalidOperationException($"Physics.cfg key '{key}' is not a number: '{raw}'.");
        return value;
    }
}
