using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// One input or output of a resource converter module: a resource and its rate in units per second at full
/// output (plan 195 M1/M2, <c>INPUT_RESOURCE</c> / <c>OUTPUT_RESOURCE</c> nodes).
/// </summary>
public readonly record struct ConverterFlow(
    /// <summary>Resource name (<c>ResourceName</c>).</summary>
    string ResourceName,
    /// <summary>Units per second at full output (<c>Ratio</c>) [P].</summary>
    double Ratio,
    /// <summary>The raw <c>FlowMode</c> token of an input (<c>STAGE_PRIORITY_FLOW</c> on both fuel cells), or null.</summary>
    string? FlowModeToken,
    /// <summary>Whether an output's excess is dumped (<c>DumpExcess</c>); false on both fuel cells.</summary>
    bool DumpExcess);

/// <summary>
/// The modelled part of one <c>ModuleResourceConverter</c> (plan 195): its inputs, its outputs and the fraction of
/// an output's storage it fills (<c>FillAmount</c>, 0.95 on both fuel cells).
/// </summary>
public sealed record ResourceConverterEntry(
    IReadOnlyList<ConverterFlow> Inputs,
    IReadOnlyList<ConverterFlow> Outputs,
    double FillAmount);

/// <summary>
/// Reads <c>ModuleResourceConverter</c> from part definitions (docs/22 §1.3, plan 195 M1 census: 4 of 516 parts).
/// A module is modelled when it generates no heat and no input is <c>ElectricCharge</c> and every output is
/// <c>ElectricCharge</c>: the two fuel cells. The ore processors (heat, temperature curves, ore) stay out.
/// </summary>
public static class ResourceConverterData
{
    public const string ModuleNodeName = "MODULE";
    public const string ModuleName = "ModuleResourceConverter";
    public const string InputNodeName = "INPUT_RESOURCE";
    public const string OutputNodeName = "OUTPUT_RESOURCE";
    public const string ElectricCharge = "ElectricCharge";

    /// <summary>Stock default of <c>FillAmount</c> when a module does not name one.</summary>
    public const double DefaultFillAmount = 0.95;

    /// <summary>Part join key to its modelled converter modules. Parts with none are absent.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<ResourceConverterEntry>> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);
        var dict = new Dictionary<string, IReadOnlyList<ResourceConverterEntry>>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            var entries = ReadPart(part);
            if (entries.Count > 0)
                dict[part.JoinKey] = entries;
        }
        return dict;
    }

    /// <summary>The modelled converter modules of one part, in module order.</summary>
    public static IReadOnlyList<ResourceConverterEntry> ReadPart(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var result = new List<ResourceConverterEntry>();
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;
            if (TryReadModule(node, out var entry))
                result.Add(entry);
        }
        return result;
    }

    private static bool TryReadModule(ConfigNode module, out ResourceConverterEntry entry)
    {
        entry = null!;
        var heat = module.GetValues("GeneratesHeat");
        if (heat.Count > 0 && string.Equals(heat[0].Trim(), "true", StringComparison.OrdinalIgnoreCase))
            return false;

        var inputs = new List<ConverterFlow>();
        var outputs = new List<ConverterFlow>();
        foreach (var child in module.Nodes)
        {
            var isInput = string.Equals(child.Name, InputNodeName, StringComparison.Ordinal);
            var isOutput = string.Equals(child.Name, OutputNodeName, StringComparison.Ordinal);
            if (!isInput && !isOutput)
                continue;
            if (!TryReadFlow(child, out var flow))
                return false; // a flow we cannot read means the module is not modelled whole
            (isInput ? inputs : outputs).Add(flow);
        }

        if (inputs.Count == 0 || outputs.Count == 0)
            return false;
        foreach (var input in inputs)
            if (string.Equals(input.ResourceName, ElectricCharge, StringComparison.Ordinal))
                return false;
        foreach (var output in outputs)
            if (!string.Equals(output.ResourceName, ElectricCharge, StringComparison.Ordinal))
                return false;

        var fill = DefaultFillAmount;
        var fillValues = module.GetValues("FillAmount");
        if (fillValues.Count > 0 && TryDouble(fillValues[0], out var f) && f > 0)
            fill = System.Math.Min(f, 1.0);

        entry = new ResourceConverterEntry(inputs, outputs, fill);
        return true;
    }

    private static bool TryReadFlow(ConfigNode node, out ConverterFlow flow)
    {
        flow = default;
        var name = node.GetValues("ResourceName");
        var ratio = node.GetValues("Ratio");
        if (name.Count == 0 || string.IsNullOrWhiteSpace(name[0])
            || ratio.Count == 0 || !TryDouble(ratio[0], out var r) || r <= 0)
            return false;
        var mode = node.GetValues("FlowMode");
        var dump = node.GetValues("DumpExcess");
        flow = new ConverterFlow(
            name[0].Trim(),
            r,
            mode.Count > 0 && !string.IsNullOrWhiteSpace(mode[0]) ? mode[0].Trim() : null,
            dump.Count > 0 && string.Equals(dump[0].Trim(), "true", StringComparison.OrdinalIgnoreCase));
        return true;
    }

    private static bool TryDouble(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
        && !double.IsNaN(value) && !double.IsInfinity(value);
}
