// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Config;

/// <summary>
/// Maps save-shaped <c>ORBIT</c> config nodes ↔ <see cref="OrbitalElements"/>
/// (docs/09 §1.3, docs/01 §12.5). Uses <see cref="ConfigParser"/> / <see cref="ConfigWriter"/>;
/// does not fork a second parser.
/// </summary>
public static class OrbitConfigMap
{
    public const string NodeName = "ORBIT";

    /// <summary>Emission order per docs/01 §12.5.</summary>
    public static readonly string[] FieldOrder =
    [
        "SMA", "ECC", "INC", "LPE", "LAN", "MNA", "EPH", "REF"
    ];

    /// <summary>
    /// Read an <c>ORBIT</c> node into elements.
    /// Wire units: INC/LPE/LAN degrees → internal radians; MNA stays radians.
    /// </summary>
    public static OrbitalElements FromNode(ConfigNode orbitNode)
    {
        Guard.ThrowIfNull(orbitNode);
        if (!string.Equals(orbitNode.Name, NodeName, StringComparison.Ordinal))
            throw new ArgumentException($"Expected node name '{NodeName}', got '{orbitNode.Name}'.", nameof(orbitNode));

        return OrbitalElements.FromSaveDegrees(
            smaMetres: RequireDouble(orbitNode, "SMA"),
            eccentricity: RequireDouble(orbitNode, "ECC"),
            inclinationDegrees: RequireDouble(orbitNode, "INC"),
            argumentOfPeriapsisDegrees: RequireDouble(orbitNode, "LPE"),
            lanDegrees: RequireDouble(orbitNode, "LAN"),
            meanAnomalyRadians: RequireDouble(orbitNode, "MNA"),
            epochSeconds: RequireDouble(orbitNode, "EPH"),
            bodyRefId: RequireInt(orbitNode, "REF"));
    }

    /// <summary>
    /// Find the first <c>ORBIT</c> child under a parent node, or a top-level <c>ORBIT</c> in a file.
    /// </summary>
    public static OrbitalElements FromTree(ConfigFile file)
    {
        Guard.ThrowIfNull(file);
        var node = FindOrbitNode(file)
            ?? throw new InvalidOperationException("No ORBIT node found in config tree.");
        return FromNode(node);
    }

    public static OrbitalElements FromTree(ConfigNode parentOrOrbit)
    {
        Guard.ThrowIfNull(parentOrOrbit);
        if (string.Equals(parentOrOrbit.Name, NodeName, StringComparison.Ordinal))
            return FromNode(parentOrOrbit);

        var child = parentOrOrbit.Nodes.FirstOrDefault(n =>
            string.Equals(n.Name, NodeName, StringComparison.Ordinal));
        if (child is null)
            throw new InvalidOperationException($"No ORBIT child under node '{parentOrOrbit.Name}'.");
        return FromNode(child);
    }

    /// <summary>Parse a text snippet and map its first <c>ORBIT</c> node.</summary>
    public static OrbitalElements Parse(string configText)
    {
        var result = ConfigParser.Parse(configText);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                "Config parse failed: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        return FromTree(result.File);
    }

    /// <summary>
    /// Build an <c>ORBIT</c> node with the eight keys in §12.5 order.
    /// INC/LPE/LAN written as degrees; MNA as radians.
    /// </summary>
    public static ConfigNode ToNode(OrbitalElements elements)
    {
        var wire = elements.ToSaveDegrees();
        return new ConfigNode(NodeName, new ConfigElement[]
        {
            new ConfigPair("SMA", ConfigWriter.FormatFloat(wire.Sma)),
            new ConfigPair("ECC", ConfigWriter.FormatFloat(wire.Ecc)),
            new ConfigPair("INC", ConfigWriter.FormatFloat(wire.IncDeg)),
            new ConfigPair("LPE", ConfigWriter.FormatFloat(wire.AopDeg)),
            new ConfigPair("LAN", ConfigWriter.FormatFloat(wire.LanDeg)),
            new ConfigPair("MNA", ConfigWriter.FormatFloat(wire.MnaRad)),
            new ConfigPair("EPH", ConfigWriter.FormatFloat(wire.Eph)),
            new ConfigPair("REF", ConfigWriter.FormatInt(wire.Ref)),
        });
    }

    /// <summary>Write a standalone <c>ORBIT</c> document string (CRLF, UTF-8 style via <see cref="ConfigWriter"/>).</summary>
    public static string ToString(OrbitalElements elements)
    {
        var file = new ConfigFile(new ConfigElement[] { ToNode(elements) });
        return ConfigWriter.WriteToString(file);
    }

    public static ConfigNode? FindOrbitNode(ConfigFile file)
    {
        Guard.ThrowIfNull(file);
        foreach (var n in file.Nodes)
        {
            if (string.Equals(n.Name, NodeName, StringComparison.Ordinal))
                return n;
            var nested = FindOrbitNodeRecursive(n);
            if (nested is not null)
                return nested;
        }

        return null;
    }

    private static ConfigNode? FindOrbitNodeRecursive(ConfigNode node)
    {
        foreach (var child in node.Nodes)
        {
            if (string.Equals(child.Name, NodeName, StringComparison.Ordinal))
                return child;
            var nested = FindOrbitNodeRecursive(child);
            if (nested is not null)
                return nested;
        }

        return null;
    }

    private static string RequireRaw(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        if (values.Count == 0)
            throw new InvalidOperationException($"ORBIT node missing required key '{key}'.");
        return values[0];
    }

    private static double RequireDouble(ConfigNode node, string key)
    {
        var raw = RequireRaw(node, key);
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
            throw new InvalidOperationException($"ORBIT key '{key}' is not a number: '{raw}'.");
        return v;
    }

    private static int RequireInt(ConfigNode node, string key)
    {
        var raw = RequireRaw(node, key);
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
        {
            // Tolerate integer-valued floats like "1.0"
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
                && System.Math.Abs(d - System.Math.Round(d)) < 1e-9)
                return (int)System.Math.Round(d);
            throw new InvalidOperationException($"ORBIT key '{key}' is not an integer: '{raw}'.");
        }

        return v;
    }
}
