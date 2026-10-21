// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Parts;

/// <summary>
/// Parsed lifting-surface data from a <see cref="PartDefinition"/> — read from its <c>MODULE</c> child
/// nodes in <see cref="PartDefinition.SourceNode"/>. Mirrors the existing <see cref="DragCubeSet"/> shape:
/// a container with a <c>Parts</c> list and an optional <c>ByUrl</c> lookup keyed by part name.
/// </summary>
/// <remarks>
/// Confirmed against the reference install before writing this parser (not guessed):
/// <list type="bullet">
///   <item><description><b>Module name:</b> <c>ModuleLiftingSurface</c> — confirmed on multiple parts
///   (<c>MainWing.cfg</c>, <c>delta.cfg</c>, <c>basicFin.cfg</c>).</description></item>
///   <item><description><b>Area key:</b> <c>deflectionLiftCoeff</c> — a plain numeric value representing
///   the wing surface area in m². The .cfg files carry the exact area in a comment (e.g. <c>// 27,41m^2</c>)
///   which we do not parse.</description></item>
///   <item><description><b>Curve-set:</b> none specified in any module inspected; all parts default to
///   <c>"Default"</c>, matching the <c>LIFTING_SURFACE_CURVES["Default"]</c> set in <c>Physics.cfg</c>.</description></item>
///   <item><description><b>Orientation:</b> no explicit normal/axis key on the module. The surface normal
///   is inferred from the part's own pose in the craft assembly at runtime (the same convention drag cubes
///   already use for force direction).</description></item>
///   <item><description><b>Optional keys:</b> <c>dragAtMaxAoA</c> / <c>dragAtMinAoA</c> exist but are
///   commented-out or absent on several parts; omitted from this record (handled by Physics.cfg defaults).</description></item>
/// </list>
/// </remarks>
public sealed class LiftingSurfaceData
{
    /// <summary>
    /// Build a part-name-keyed join over all given part definitions. Each definition is inspected for
    /// a <c>MODULE</c> node whose <c>name</c> matches <see cref="ModuleName"/>; if found, the part's
    /// <c>deflectionLiftCoeff</c> (reference area) and resolved curve-set name are extracted.
    /// Returns the joined data plus a corpus count of matched vs total parts with MODULE nodes.
    /// </summary>
    /// <summary>
    /// Lift "area" per unit of <c>deflectionLiftCoeff</c> (plan 170, <c>[P]</c>; was 3.51 m2 in plan 049). The coefficient
    /// is a lift rating; with <c>liftMultiplier</c> (0.036) applied to lift, 1000 per rating reproduces the lone-wing
    /// reference lift (88.1 kN against 87.5 kN) and induced drag (1,111 N, same scale on <c>liftDragMultiplier</c>):
    /// OBS-2026-10-11-wing-lift-reconstruction.md, <c>[P]</c> ceiling. Not a geometric area.
    /// </summary>
    public const double AreaPerLiftRating = 1000.0;

    public static LiftingSurfaceData Build(IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var entries = new List<LiftingSurfaceEntry>();
        var totalModules = 0;

        foreach (var def in parts)
        {
            if (TryParse(def, out var entry) && entry is not null)
                entries.Add(entry.Value);
        }

        // Count how many PARTs have at least one MODULE node (denominator for corpus-wide reporting).
        foreach (var def in parts)
        {
            foreach (var node in def.SourceNode.Nodes)
            {
                if (string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                {
                    totalModules++;
                    break;
                }
            }
        }

        return new LiftingSurfaceData(entries, totalModules);
    }

    private static string? First(Config.ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count > 0 && !string.IsNullOrWhiteSpace(values[0]) ? values[0].Trim() : null;
    }

    private static double? ParseOptional(string? text) =>
        text is not null && double.TryParse(text, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;

    private static double[]? ParseVector(string? text)
    {
        if (text is null)
            return null;
        var parts = text.Split(',');
        if (parts.Length != 3)
            return null;
        var v = new double[3];
        for (var i = 0; i < 3; i++)
        {
            if (!double.TryParse(parts[i].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i]))
                return null;
        }
        return v;
    }

    private static InlineLiftCurves? ParseInline(Config.ConfigNode module)
    {
        IReadOnlyList<Periapsis.Sim.Curves.Keyframe>? Get(string name)
        {
            var n = module.Nodes.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal));
            return n is null ? null : Config.CurveNode.Parse(n);
        }
        var lift = Get("liftCurve"); var liftMach = Get("liftMachCurve"); var drag = Get("dragCurve"); var dragMach = Get("dragMachCurve");
        return lift is null && liftMach is null && drag is null && dragMach is null
            ? null : new InlineLiftCurves(lift, liftMach, drag, dragMach);
    }

    /// <summary>Plan 282: the lifting-surface entry of one part, or false when it has no surface module (what a head asks before posing a control surface).</summary>
    public static bool TryReadEntry(PartDefinition part, out LiftingSurfaceEntry entry)
    {
        if (TryParse(part, out var parsed) && parsed is { } value)
        {
            entry = value;
            return true;
        }
        entry = default;
        return false;
    }

    private static bool TryParse(PartDefinition part, out LiftingSurfaceEntry? entry)
    {
        Guard.ThrowIfNull(part);

        foreach (var node in part.SourceNode.Nodes)
        {
            // A part's modules are `MODULE { name = <ModuleType> }` nodes: the node's own Name is
            // always the literal "MODULE", and the module type is the node's `name` value. Matching
            // ConfigNode.Name against the module type instead was the 021b/021d reader defect —
            // it made every reader in this family resolve zero parts corpus-wide while still
            // "succeeding", because nothing downstream distinguished empty from absent.
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;

            var names = node.GetValues("name");
            if (names.Count == 0)
                continue;
            var isAirbrake = string.Equals(names[0], AeroSurfaceModuleName, StringComparison.Ordinal);
            var isControl = isAirbrake || string.Equals(names[0], ControlModuleName, StringComparison.Ordinal);
            if (!isControl && !string.Equals(names[0], ModuleName, StringComparison.Ordinal))
                continue;

            // Reference area: deflectionLiftCoeff key. Present on every ModuleLiftingSurface instance
            // in the stock corpus.
            var areaValues = node.GetValues("deflectionLiftCoeff");
            if (areaValues.Count == 0)
            {
                entry = null;
                return false;
            }

            if (!double.TryParse(areaValues[0], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var area))
            {
                entry = null;
                return false;
            }

            var curve = First(node, "liftingSurfaceCurve") ?? DefaultCurveSet;
            var axis = 'Z';
            var dir = First(node, "transformDir");
            if (dir is { Length: 1 } && "XYZ".IndexOf(char.ToUpperInvariant(dir[0])) >= 0)
                axis = char.ToUpperInvariant(dir[0]);
            var sign = 1;
            if (int.TryParse(First(node, "transformSign"), System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var parsedSign) && parsedSign < 0)
                sign = -1;
            string? requiredFreeNode = null;
            if (string.Equals(First(node, "nodeEnabled"), "True", StringComparison.OrdinalIgnoreCase)
                && First(node, "attachNodeName") is { Length: > 0 } nodeName)
                requiredFreeNode = nodeName.StartsWith("node_", StringComparison.Ordinal) ? nodeName : "node_stack_" + nodeName;

            double? range = null, areaFraction = null, actuatorSpeed = null;
            string? controlTransform = null;
            if (isControl)
            {
                range = ParseOptional(First(node, "ctrlSurfaceRange"));
                areaFraction = ParseOptional(First(node, "ctrlSurfaceArea"));
                actuatorSpeed = ParseOptional(First(node, "actuatorSpeed"));
                controlTransform = First(node, "transformName");
            }
            static bool Flag(string? text) => string.Equals(text, "True", StringComparison.OrdinalIgnoreCase);

            entry = new LiftingSurfaceEntry(
                PartName: part.JoinKey,
                Area: area * AreaPerLiftRating,
                CurveSetName: curve,
                NormalAxis: axis,
                NormalSign: sign,
                RequiredFreeNodeKey: requiredFreeNode,
                ControlRangeDegrees: range,
                ControlAreaFraction: areaFraction,
                ActuatorSpeedDegreesPerSecond: actuatorSpeed,
                ControlTransformName: controlTransform,
                IsAirbrake: isAirbrake,
                IgnorePitch: isControl && Flag(First(node, "ignorePitch")),
                IgnoreYaw: isControl && Flag(First(node, "ignoreYaw")),
                IgnoreRoll: isControl && Flag(First(node, "ignoreRoll")),
                UseInternalDragModel: Flag(First(node, "useInternalDragModel")),
                InlineCurves: ParseInline(node),
                DisplaceVelocity: Flag(First(node, "displaceVelocity")),
                VelocityOffset: ParseVector(First(node, "velocityOffset")),
                AuthorityLimiter: isControl ? ParseOptional(First(node, "authorityLimiter")) : null);
            return true;
        }

        entry = null;
        return false;
    }

    /// <summary>Module name confirmed against the reference install.</summary>
    public const string ModuleName = "ModuleLiftingSurface";

    /// <summary>
    /// Control-surface module (plan 112): a lifting surface that also deflects. 15 stock parts carry it
    /// and none of them also carries <see cref="ModuleName"/>; the first matching module wins.
    /// </summary>
    public const string ControlModuleName = "ModuleControlSurface";

    /// <summary>
    /// Airbrake module (plan 125): <c>airbrake1</c> is the only stock part with it. It carries the same keys as
    /// <see cref="ControlModuleName"/> and becomes a control-surface entry with <see cref="LiftingSurfaceEntry.IsAirbrake"/>.
    /// </summary>
    public const string AeroSurfaceModuleName = "ModuleAeroSurface";

    /// <summary>
    /// Literal node name every part module is wrapped in (<c>MODULE { name = ... }</c>).
    /// </summary>
    public const string ModuleNodeName = "MODULE";

    /// <summary>Default lifting-surface curve-set when the module does not specify one.</summary>
    public const string DefaultCurveSet = "Default";

    /// <summary>All parts that carry a <c>ModuleLiftingSurface</c> or <c>ModuleControlSurface</c> module.</summary>
    public IReadOnlyList<LiftingSurfaceEntry> Entries => _entries;

    /// <summary>Total PARTs inspected that carry at least one <c>MODULE</c> node.</summary>
    public int TotalModuleParts => _totalModuleParts;

    private readonly List<LiftingSurfaceEntry> _entries;
    private readonly int _totalModuleParts;

    private LiftingSurfaceData(IReadOnlyList<LiftingSurfaceEntry> entries, int totalModuleParts)
    {
        _entries = entries.ToList();
        _totalModuleParts = totalModuleParts;
    }
}

/// <summary>Parsed lifting-surface data for a single part.</summary>
public readonly record struct LiftingSurfaceEntry(
    /// <summary>Part name — keyed exactly like <see cref="CraftAssemblyPart.PartName"/>.</summary>
    string PartName,
    /// <summary>Reference (wing) area in m², from <c>deflectionLiftCoeff</c>.</summary>
    double Area,
    /// <summary>
    /// Which <c>LIFTING_SURFACE_CURVES</c> set from <c>Physics.cfg</c> to evaluate: the module's
    /// <c>liftingSurfaceCurve</c>, else <c>"Default"</c>. (Corrected in plan 049: this used to say
    /// no stock module names one and was always <c>"Default"</c>. 9 stock parts name
    /// <c>CapsuleBottom</c> and 6 rotor blades name <c>Custom</c>; the earlier check only looked at
    /// wings.)
    /// </summary>
    string CurveSetName,
    /// <summary>
    /// Part-local axis of the surface normal, <c>'X'</c>/<c>'Y'</c>/<c>'Z'</c>: the module's
    /// <c>transformDir</c>, else <c>'Z'</c> (plan 049: wings declare none, and their broad drag-cube
    /// face is Z for 58 of 58).
    /// </summary>
    char NormalAxis = 'Z',
    /// <summary>The module's <c>transformSign</c> (±1), else +1.</summary>
    int NormalSign = 1,
    /// <summary>
    /// Part-definition key of a node that must be free for the surface to act (module
    /// <c>nodeEnabled = True</c> + <c>attachNodeName</c>), else null. <c>[H]</c> on meaning: a capsule
    /// bottom or heat shield only meets the air while nothing is attached below it.
    /// </summary>
    string? RequiredFreeNodeKey = null,
    /// <summary>Control surfaces only: <c>ctrlSurfaceRange</c>, the full deflection in degrees (else null).</summary>
    double? ControlRangeDegrees = null,
    /// <summary>Control surfaces only: <c>ctrlSurfaceArea</c>, the deflecting fraction of the area (else null).</summary>
    double? ControlAreaFraction = null,
    /// <summary>Control surfaces only: <c>actuatorSpeed</c>, degrees per second <c>[H]</c> (else null).</summary>
    double? ActuatorSpeedDegreesPerSecond = null,
    /// <summary>Control surfaces only: <c>transformName</c>, the deflecting transform (else null; 13 of 15 name one).</summary>
    string? ControlTransformName = null,
    /// <summary>Plan 125: the entry came from <c>ModuleAeroSurface</c> (an airbrake: deflects on the brake input, not on steering).</summary>
    bool IsAirbrake = false,
    /// <summary>Plan 125: the module's <c>ignorePitch</c> (control surfaces and airbrakes only; false otherwise).</summary>
    bool IgnorePitch = false,
    /// <summary>Plan 125: the module's <c>ignoreYaw</c>.</summary>
    bool IgnoreYaw = false,
    /// <summary>Plan 125: the module's <c>ignoreRoll</c>.</summary>
    bool IgnoreRoll = false,
    /// <summary>
    /// Plan 154: the module's <c>useInternalDragModel</c> (absent = false). <c>[P]</c>: the surface's own curve drag
    /// replaces the part's drag cube. Stock: True on all 45 wing-like parts, False on all 37 body parts.
    /// </summary>
    bool UseInternalDragModel = false,
    /// <summary>Plan 215: curves the module carries inline (child nodes <c>liftCurve</c>, <c>liftMachCurve</c>, <c>dragCurve</c>, <c>dragMachCurve</c>: the same four curves as a <c>Physics.cfg</c> set, under different names), else null.</summary>
    InlineLiftCurves? InlineCurves = null,
    /// <summary>Plan 432 (robotics step 1): the module's <c>displaceVelocity</c> (true on the 9 blade parts; parsed, not used until robotics step 6).</summary>
    bool DisplaceVelocity = false,
    /// <summary>Plan 432: the module's <c>velocityOffset</c> (x, y, z; <c>-4.8, 0, 0</c> on <c>smallPropeller</c>), else null. Parsed, not used until robotics step 6.</summary>
    double[]? VelocityOffset = null,
    /// <summary>Plan 470: the control surface module's <c>authorityLimiter</c>, a percent of <c>ctrlSurfaceRange</c> the surface's control deflection may use (3 on the 9 install blades: 5 on the six fan and propeller blades, 20 on the three heli blades; <c>[H]</c> that it scales the range). Null when the module has none.</summary>
    double? AuthorityLimiter = null);

/// <summary>Plan 215: inline curve nodes of a surface module; each is null when the module does not define it.</summary>
public sealed record InlineLiftCurves(
    IReadOnlyList<Periapsis.Sim.Curves.Keyframe>? Lift,
    IReadOnlyList<Periapsis.Sim.Curves.Keyframe>? LiftMach,
    IReadOnlyList<Periapsis.Sim.Curves.Keyframe>? Drag,
    IReadOnlyList<Periapsis.Sim.Curves.Keyframe>? DragMach);
