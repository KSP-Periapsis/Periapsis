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
            if (names.Count == 0 || !string.Equals(names[0], ModuleName, StringComparison.Ordinal))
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

            // Curve-set: not specified in any inspected module; always defaults to "Default".
            entry = new LiftingSurfaceEntry(
                PartName: part.JoinKey,
                Area: area,
                CurveSetName: DefaultCurveSet);
            return true;
        }

        entry = null;
        return false;
    }

    /// <summary>Module name confirmed against the reference install.</summary>
    public const string ModuleName = "ModuleLiftingSurface";

    /// <summary>
    /// Literal node name every part module is wrapped in (<c>MODULE { name = ... }</c>).
    /// </summary>
    public const string ModuleNodeName = "MODULE";

    /// <summary>Default lifting-surface curve-set when the module does not specify one.</summary>
    public const string DefaultCurveSet = "Default";

    /// <summary>All parts that carry a <c>ModuleLiftingSurface</c> module.</summary>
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
    /// Which <c>LIFTING_SURFACE_CURVES</c> set from <c>Physics.cfg</c> to evaluate.
    /// Defaults to <c>"Default"</c> since no module in the stock corpus specifies one.
    /// </summary>
    string CurveSetName);
