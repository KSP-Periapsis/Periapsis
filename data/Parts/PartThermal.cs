// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Thermal properties of a part, read from PART config keys.
/// Per-part thermal model (plan 070 §B): limit, skin limit if present, emissivity,
/// thermal mass modifier, conductivity, heat production. Missing or unparseable
/// keys fall back to named constants.
/// </summary>
public readonly record struct PartThermalKeys(
    double LimitKelvin,
    double Emissivity,
    double ThermalMassModifier,
    double Conductivity,
    double HeatProduction,
    bool LimitIsFallback,
    double InternalLimitKelvin = 0,
    double SkinLimitKelvin = 0,
    double SkinInternalConductionMult = 1.0);

/// <summary>
/// Reads thermal properties from a <see cref="PartDefinition"/> (plan 070 §B).
/// </summary>
public static class PartThermal
{
    /// <summary>
    /// Fallback temperature limit in Kelvin (absolute). Applied when a part has no
    /// <c>maxTemp</c> key or the value is unparseable. Labelled [H] — the corpus's most
    /// common maxTemp value (313 of 565 PART nodes in a preliminary file-level grep).
    /// </summary>
    public const double FallbackLimitKelvin = 2000.0;

    /// <summary>
    /// Fallback emissivity constant (0–1). Applied when a part has no <c>emissiveConstant</c>
    /// key or the value is unparseable. Labelled [H] — a design constant.
    /// </summary>
    public const double FallbackEmissivity = 0.4;

    /// <summary>
    /// Fallback thermal mass modifier (multiplier to part mass). Applied when a part has
    /// no <c>thermalMassModifier</c> key or the value is unparseable. Labelled [H] — the
    /// default modifier (scale is 1.0).
    /// </summary>
    public const double FallbackThermalMassModifier = 1.0;

    /// <summary>
    /// Fallback thermal conductivity (scale). Applied when a part has no <c>heatConductivity</c>
    /// key or the value is unparseable. Labelled [P] — half the default value (from corpus comments
    /// saying "half default", implying the default is 0.12; see plan 070 corpus facts).
    /// </summary>
    public const double FallbackConductivity = 0.12;

    /// <summary>
    /// Fallback heat production in kW. Applied when a part has no <c>heatProduction</c> key
    /// in its active MODULE children (ModuleEngines or ModuleEnginesFX) or the value is
    /// unparseable/negative. Labelled [H] — engines that do not specify heat production add zero.
    /// </summary>
    public const double FallbackHeatProduction = 0.0;

    /// <summary>
    /// Return the thermal properties for the given part definition.
    /// Missing or unparseable keys fall back to their named constants.
    /// The effective limit is the minimum of maxTemp and skinMaxTemp when both parse and are &gt; 0;
    /// otherwise whichever parses; otherwise the fallback.
    /// heatProduction is read from the first MODULE child node whose name is ModuleEngines
    /// or ModuleEnginesFX and which contains a heatProduction key; missing/unparseable → fallback.
    /// Negative heatProduction values are clamped to zero.
    /// </summary>
    public static PartThermalKeys Read(PartDefinition? definition)
    {
        if (definition is null)
            return new PartThermalKeys(
                FallbackLimitKelvin,
                FallbackEmissivity,
                FallbackThermalMassModifier,
                FallbackConductivity,
                FallbackHeatProduction,
                LimitIsFallback: true,
                InternalLimitKelvin: FallbackLimitKelvin,
                SkinLimitKelvin: FallbackLimitKelvin);

        var maxTemp = ReadDoubleKey(definition, "maxTemp");
        var skinMaxTemp = ReadDoubleKey(definition, "skinMaxTemp");

        // Effective limit: the minimum of maxTemp and skinMaxTemp when both are positive,
        // else whichever is positive, else fallback.
        double limitKelvin;
        bool limitIsFallback;

        if (maxTemp > 0 && skinMaxTemp > 0)
        {
            limitKelvin = System.Math.Min(maxTemp, skinMaxTemp);
            limitIsFallback = false;
        }
        else if (maxTemp > 0)
        {
            limitKelvin = maxTemp;
            limitIsFallback = false;
        }
        else if (skinMaxTemp > 0)
        {
            limitKelvin = skinMaxTemp;
            limitIsFallback = false;
        }
        else
        {
            limitKelvin = FallbackLimitKelvin;
            limitIsFallback = true;
        }

        var emissivity = ReadDoubleKeyOrFallback(definition, "emissiveConstant", FallbackEmissivity);
        var thermalMassModifier = ReadDoubleKeyOrFallback(definition, "thermalMassModifier", FallbackThermalMassModifier);
        var conductivity = ReadDoubleKeyOrFallback(definition, "heatConductivity", FallbackConductivity);
        var heatProduction = ReadHeatProduction(definition);

        // Plan 578: the interior's limit is maxTemp and the skin's is skinMaxTemp (each falls back to the other, then to the fallback).
        var internalLimit = maxTemp > 0 ? maxTemp : skinMaxTemp > 0 ? skinMaxTemp : FallbackLimitKelvin;
        var skinLimit = skinMaxTemp > 0 ? skinMaxTemp : internalLimit;
        var skinInternalMult = ReadDoubleKeyOrFallback(definition, "skinInternalConductionMult", 1.0);

        return new PartThermalKeys(
            limitKelvin,
            emissivity,
            thermalMassModifier,
            conductivity,
            heatProduction,
            limitIsFallback,
            internalLimit,
            skinLimit,
            skinInternalMult);
    }

    /// <summary>
    /// Read a double key from the PART node, returning the value if present and parseable and &gt; 0,
    /// else 0 (signals absence to the caller).
    /// </summary>
    private static double ReadDoubleKey(PartDefinition definition, string key)
    {
        var values = definition.SourceNode.GetValues(key);
        if (values.Count == 0)
            return 0;

        if (double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && v > 0)
            return v;

        return 0;
    }

    /// <summary>
    /// Read a double key from the PART node, returning the value if present and parseable and &gt; 0,
    /// else the fallback.
    /// </summary>
    private static double ReadDoubleKeyOrFallback(PartDefinition definition, string key, double fallback)
    {
        var values = definition.SourceNode.GetValues(key);
        if (values.Count == 0)
            return fallback;

        if (double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && v > 0)
            return v;

        return fallback;
    }

    /// <summary>
    /// Read heatProduction from the first MODULE child node whose name is ModuleEngines or
    /// ModuleEnginesFX and which has a heatProduction key. Returns the parsed value if
    /// present, or fallback if not found / unparseable / negative. Negative values are
    /// clamped to zero.
    /// </summary>
    private static double ReadHeatProduction(PartDefinition definition)
    {
        const string ModuleEnginesName = "ModuleEngines";
        const string ModuleEnginesFxName = "ModuleEnginesFX";
        const string HeatProductionKey = "heatProduction";

        foreach (var child in definition.SourceNode.Nodes)
        {
            if (!string.Equals(child.Name, "MODULE", StringComparison.Ordinal))
                continue;

            var moduleNames = child.GetValues("name");
            if (moduleNames.Count == 0)
                continue;

            var moduleName = moduleNames[0];
            if (!string.Equals(moduleName, ModuleEnginesName, StringComparison.Ordinal)
                && !string.Equals(moduleName, ModuleEnginesFxName, StringComparison.Ordinal))
                continue;

            // Found a ModuleEngines or ModuleEnginesFX; check for heatProduction.
            var heatProdValues = child.GetValues(HeatProductionKey);
            if (heatProdValues.Count == 0)
                continue;

            if (double.TryParse(heatProdValues[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
            {
                // Negative → zero; otherwise use the parsed value.
                return System.Math.Max(0, v);
            }

            // Found the key but it did not parse; treat as fallback.
            return FallbackHeatProduction;
        }

        // No matching MODULE found.
        return FallbackHeatProduction;
    }
}
