// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// Keys of the per-module switch state a vessel keeps (<c>WorldVessel.ConverterStates</c>, plan 208). A part id alone names
/// module 0 of its converters, so a plan 195 save (part id to true) loads unchanged; module <c>k</c> above 0 is
/// <c>partId#k</c>, and the first (only) surface-drill module of a part is <c>partId#h0</c>. The part id owns the key,
/// whatever follows the <c>#</c>, which is how staging, decoupling and docking partition and rename these maps.
/// </summary>
public static class ConverterKey
{
    /// <summary>Separator between a part id and its module suffix.</summary>
    public const char Separator = '#';

    /// <summary>The key of converter module <paramref name="moduleIndex"/> of a part: the bare part id for module 0.</summary>
    public static string Converter(string partInstanceId, int moduleIndex) =>
        moduleIndex <= 0 ? partInstanceId : partInstanceId + Separator + moduleIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The key of harvester module <paramref name="moduleIndex"/> of a part.</summary>
    public static string Harvester(string partInstanceId, int moduleIndex) =>
        partInstanceId + Separator + "h" + moduleIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The key of the asteroid drill of a part (plan 697): <c>id#a0</c>.</summary>
    public static string AsteroidDrill(string partInstanceId) => partInstanceId + Separator + "a0";

    /// <summary>The key of a switch of a registered plugin module (plan 1395): <c>id#m:Module:Flag</c>. The part id owns it, as for the other keys.</summary>
    public static string ModuleFlag(string partInstanceId, string moduleName, string flag) =>
        partInstanceId + Separator + "m:" + moduleName + ":" + flag;

    /// <summary>The part id a key belongs to: everything before the last separator, or the whole key when it has none.</summary>
    public static string PartOf(string key)
    {
        var i = key.LastIndexOf(Separator);
        return i < 0 ? key : key.Substring(0, i);
    }

    /// <summary>The suffix after the separator ("" for a bare part id), used to rebuild a key under a renamed part.</summary>
    public static string SuffixOf(string key)
    {
        var i = key.LastIndexOf(Separator);
        return i < 0 ? "" : key.Substring(i);
    }
}
