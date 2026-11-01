// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 554: the info lines a catalogue tile shows on hover, read from the part's config alone (the editor has no
/// flight session to ask). Values are the config's own, in the units the original shows: tonnes, kelvin, m/s, kN, s.
/// </summary>
public static class PartInfoLines
{
    /// <summary>Fallback for a part with no <c>skinMaxTemp</c> key is to print no skin line [H]; the key is not defaulted here.</summary>
    public static IReadOnlyList<string> For(PartDefinition part, string title, string? costText = null)
    {
        var lines = new List<string> { title };
        var node = part.SourceNode;
        if (costText is not null)
            lines.Add(costText);
        else if (part.Cost is { } cost)
            lines.Add("Cost " + F(cost, 0));
        if (part.MassTonnes is { } mass)
            lines.Add("Mass " + F(mass, 3) + " t");
        var size = Size(node);
        if (size is not null)
            lines.Add("Size " + size);
        lines.Add("Crash tolerance " + F(PartCrashTolerance.Read(part), 1) + " m/s");
        if (Number(node, "maxTemp") is { } maxTemp)
            lines.Add("Max temperature " + F(maxTemp, 0) + " K");
        if (Number(node, "skinMaxTemp") is { } skin)
            lines.Add("Skin max temperature " + F(skin, 0) + " K");
        if (Number(node, "CrewCapacity") is { } crew and > 0)
            lines.Add("Crew capacity " + F(crew, 0));

        foreach (var resource in node.Nodes.Where(n => n.Name == "RESOURCE"))
        {
            var name = First(resource, "name");
            if (name is not null && Number(resource, "maxAmount") is { } max)
                lines.Add(name + " " + F(max, 2) + " units");
        }

        foreach (var module in node.Nodes.Where(n => n.Name == "MODULE"))
            AddModule(lines, module);
        return lines;
    }

    /// <summary>The lines as one block of text.</summary>
    public static string Text(PartDefinition part, string title, string? costText = null) => string.Join("\n", For(part, title, costText));

    private static void AddModule(List<string> lines, ConfigNode module)
    {
        switch (First(module, "name"))
        {
            case "ModuleEngines":
            case "ModuleEnginesFX":
                if (Number(module, "maxThrust") is { } thrust)
                    lines.Add("Thrust " + F(thrust, 1) + " kN");
                var curve = module.Nodes.FirstOrDefault(n => n.Name == "atmosphereCurve");
                if (curve is not null)
                {
                    var asl = CurveAt(curve, 1);
                    var vac = CurveAt(curve, 0);
                    if (vac is not null)
                        lines.Add("Isp " + F(vac.Value, 0) + " s vacuum" + (asl is null ? "" : ", " + F(asl.Value, 0) + " s sea level"));
                }
                var props = module.Nodes.Where(n => n.Name == "PROPELLANT").Select(p => First(p, "name")).Where(n => n is not null).ToList();
                if (props.Count > 0)
                    lines.Add("Burns " + string.Join(", ", props));
                break;
            case "ModuleReactionWheel":
                var torque = Number(module, "PitchTorque");
                if (torque is not null)
                    lines.Add("Reaction wheel torque " + F(torque.Value, 1) + " kN m");
                break;
            case "ModuleDeployableSolarPanel":
                if (Number(module, "chargeRate") is { } rate)
                    lines.Add("Solar panel " + F(rate, 2) + " EC/s");
                break;
            case "ModuleDataTransmitter":
                // The configs carry no gain field; the original shows the rating (antennaPower), the type and the combining.
                if (First(module, "antennaType") is { } type)
                {
                    var t = type.ToUpperInvariant();
                    lines.Add("Antenna type " + (t == "RELAY" ? "Relay" : t == "DIRECT" ? "Direct" : t == "INTERNAL" ? "Internal" : type));
                    if (t == "RELAY")
                        lines.Add("Can act as a relay");
                }
                if (Number(module, "antennaPower") is { } rating)
                    lines.Add("Antenna Rating " + Rating(rating));
                if (First(module, "antennaCombinable") is { } comb)
                {
                    var yes = comb.Equals("true", StringComparison.OrdinalIgnoreCase);
                    lines.Add("Combinable " + (yes ? "yes" : "no"));
                    if (yes && Number(module, "antennaCombinableExponent") is { } exp)
                        lines.Add("Combinable exponent " + F(exp, 2));
                }
                break;
            case "ModuleGenerator":
            case "ModuleAlternator":
                foreach (var output in module.Nodes.Where(n => n.Name is "OUTPUT_RESOURCE" or "RESOURCE"))
                    if (First(output, "name") is { } n && Number(output, "rate") is { } r)
                        lines.Add(First(module, "name") == "ModuleAlternator" ? "Alternator " + F(r, 2) + " " + n + "/s" : "Generates " + F(r, 2) + " " + n + "/s");
                break;
        }
    }

    private static string Rating(double v) =>
        v >= 1e9 ? F(v / 1e9, 2) + "G" : v >= 1e6 ? F(v / 1e6, 2) + "M" : v >= 1e3 ? F(v / 1e3, 2) + "k" : F(v, 2);

    private static double? CurveAt(ConfigNode curve, double x)
    {
        foreach (var key in curve.GetValues("key"))
        {
            var parts = key.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2
                && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var kx)
                && System.Math.Abs(kx - x) < 1e-9
                && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var ky))
                return ky;
        }
        return null;
    }

    private static string? Size(ConfigNode node)
    {
        var profiles = First(node, "bulkheadProfiles");
        if (profiles is null)
            return null;
        var first = profiles.Split(',')[0].Trim();
        return first.StartsWith("size", StringComparison.OrdinalIgnoreCase) && first.Length > 4 ? first.Substring(4) : first.Equals("srf", StringComparison.OrdinalIgnoreCase) ? "surface-mounted" : first;
    }

    private static string? First(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count == 0 ? null : values[0].Trim();
    }

    private static double? Number(ConfigNode node, string key) =>
        First(node, key) is { } text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    private static string F(double value, int decimals)
    {
        var text = value.ToString("N" + decimals, CultureInfo.InvariantCulture);
        return text.Contains('.') ? text.TrimEnd('0').TrimEnd('.') : text;
    }
}
