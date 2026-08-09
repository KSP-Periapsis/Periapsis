using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Sim.Config;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Save;

/// <summary>
/// Partial extract of <c>VESSEL</c> nodes from save-shaped config text (docs/01 §12.4).
/// Vessels may sit under <c>FLIGHTSTATE</c> / <c>GAME</c> or at file scope.
/// Vessels without a parseable <c>ORBIT</c> child are <b>skipped</b> (not thrown).
/// </summary>
public static class FlightSave
{
    public const string VesselNodeName = "VESSEL";
    public const string PartNodeName = "PART";

    /// <summary>Parse text and return all vessels that have a valid ORBIT child.</summary>
    public static IReadOnlyList<FlightVesselSnapshot> FindVessels(string configText)
    {
        var result = ConfigParser.Parse(configText);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                "Config parse failed: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        return FindVessels(result.File);
    }

    /// <summary>Walk the tree for <c>VESSEL</c> nodes; skip those without ORBIT.</summary>
    public static IReadOnlyList<FlightVesselSnapshot> FindVessels(ConfigFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var list = new List<FlightVesselSnapshot>();
        Collect(file.Nodes, list);
        return list;
    }

    /// <summary>Also accept a single parent node (e.g. FLIGHTSTATE) as search root.</summary>
    public static IReadOnlyList<FlightVesselSnapshot> FindVessels(ConfigNode root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var list = new List<FlightVesselSnapshot>();
        if (string.Equals(root.Name, VesselNodeName, StringComparison.Ordinal))
        {
            if (TryMapVessel(root, out var snap) && snap is not null)
                list.Add(snap);
        }
        else
        {
            Collect(root.Nodes, list);
        }

        return list;
    }

    private static void Collect(IEnumerable<ConfigNode> nodes, List<FlightVesselSnapshot> list)
    {
        foreach (var n in nodes)
        {
            if (string.Equals(n.Name, VesselNodeName, StringComparison.Ordinal))
            {
                if (TryMapVessel(n, out var snap) && snap is not null)
                    list.Add(snap);
            }
            else
            {
                Collect(n.Nodes, list);
            }
        }
    }

    private static bool TryMapVessel(ConfigNode vessel, out FlightVesselSnapshot? snapshot)
    {
        snapshot = null;
        ConfigNode? orbitNode = null;
        foreach (var child in vessel.Nodes)
        {
            if (string.Equals(child.Name, OrbitConfigMap.NodeName, StringComparison.Ordinal))
            {
                orbitNode = child;
                break;
            }
        }

        if (orbitNode is null)
            return false;

        OrbitalElements orbit;
        try
        {
            orbit = OrbitConfigMap.FromNode(orbitNode);
        }
        catch
        {
            // Malformed ORBIT → skip vessel
            return false;
        }

        var name = FirstPair(vessel, "name");
        var sit = FirstPair(vessel, "sit");
        var partNames = ExtractPartNames(vessel);
        snapshot = new FlightVesselSnapshot(name, sit, orbit, partNames);
        return true;
    }

    private static IReadOnlyList<string> ExtractPartNames(ConfigNode vessel)
    {
        var names = new List<string>();
        foreach (var child in vessel.Nodes)
        {
            if (!string.Equals(child.Name, PartNodeName, StringComparison.Ordinal))
                continue;

            // Save PART: name = typeId
            var saveName = child.GetValues("name");
            if (saveName.Count > 0 && !string.IsNullOrWhiteSpace(saveName[0]))
            {
                names.Add(saveName[0].Trim());
                continue;
            }

            // Fallback: craft-style part = type_id
            var craftPart = child.GetValues("part");
            if (craftPart.Count > 0 && !string.IsNullOrWhiteSpace(craftPart[0]))
                names.Add(CraftDocument.GetPartName(craftPart[0].Trim()));
        }

        return names;
    }

    private static string? FirstPair(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 ? v[0] : null;
    }
}

// need OrbitalElements import - it's in Orbit namespace
// Fix file - add using