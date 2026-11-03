// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Periapsis.Data.Config;

namespace Periapsis.Sim.Scanning;

/// <summary>An opaque colour of the scan map.</summary>
public readonly record struct ScanRgb(byte R, byte G, byte B);

/// <summary>
/// The palettes of the scanner mod's map (plan 1443, S8 of plan 1400): groups of colour lists (<c>SCANpalettes.cfg</c>: types Fixed, Sequential, Qualitative, Diverging; each group has palettes of different
/// colour counts, the count being its "size"). Read from the modded game's config as text <b>[P]</b>; the names and colours are the mod's data, nothing is shipped here.
/// </summary>
public sealed class ScanPaletteLibrary
{
    private readonly Dictionary<string, List<ScanRgb[]>> _groups = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _order = new();

    /// <summary>The name of the built-in palette (our own look, <see cref="ScanMapPalette.Altitude"/>); always listed first.</summary>
    public const string DefaultName = "Default";

    /// <summary>The group names in the file's order (not including <see cref="DefaultName"/>).</summary>
    public IReadOnlyList<string> GroupNames => _order;

    /// <summary>The colour counts a group has palettes of, ascending.</summary>
    public IReadOnlyList<int> SizesOf(string group) => _groups.TryGetValue(group, out var list) ? list.Select(p => p.Length).Distinct().OrderBy(n => n).ToList() : Array.Empty<int>();

    /// <summary>The palette of a group with exactly <paramref name="size"/> colours, else the one with the nearest count; null for an unknown group.</summary>
    public ScanRgb[]? Find(string group, int size)
    {
        if (!_groups.TryGetValue(group, out var list) || list.Count == 0)
            return null;
        return list.OrderBy(p => System.Math.Abs(p.Length - size)).ThenByDescending(p => p.Length).First();
    }

    /// <summary>Parses the palette file's text. A malformed colour or a group without palettes is skipped; an unreadable file gives an empty library.</summary>
    public static ScanPaletteLibrary Parse(string text)
    {
        var library = new ScanPaletteLibrary();
        var result = ConfigParser.Parse(text);
        if (result.File is null)
            return library;
        foreach (var root in result.File.Nodes.Where(n => n.Name == "SCAN_Palette_Config"))
            foreach (var types in root.Nodes.Where(n => n.Name == "PaletteTypes"))
                foreach (var type in types.Nodes.Where(n => n.Name == "Item"))
                    foreach (var groups in type.Nodes.Where(n => n.Name == "PaletteGroups"))
                        foreach (var group in groups.Nodes.Where(n => n.Name == "Item"))
                        {
                            var name = group.GetValues("name").FirstOrDefault();
                            if (string.IsNullOrWhiteSpace(name))
                                continue;
                            var palettes = new List<ScanRgb[]>();
                            foreach (var list in group.Nodes.Where(n => n.Name == "Palettes"))
                                foreach (var item in list.Nodes.Where(n => n.Name == "Item"))
                                    if (item.GetValues("Colors").FirstOrDefault() is { } colours && ParseColours(colours) is { Length: > 0 } parsed)
                                        palettes.Add(parsed);
                            if (palettes.Count == 0)
                                continue;
                            if (!library._groups.ContainsKey(name))
                                library._order.Add(name);
                            library._groups[name] = palettes;
                        }
        return library;
    }

    /// <summary><c>r,g,b,a|r,g,b,a|...</c> (bytes) to colours; null when an entry is malformed.</summary>
    public static ScanRgb[]? ParseColours(string text)
    {
        var parts = text.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var colours = new ScanRgb[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            var c = parts[i].Split(',', StringSplitOptions.TrimEntries);
            if (c.Length < 3 || !byte.TryParse(c[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var r) || !byte.TryParse(c[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var g)
                || !byte.TryParse(c[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var b))
                return null;
            colours[i] = new ScanRgb(r, g, b);
        }
        return colours;
    }

    /// <summary>
    /// The colour at <paramref name="t"/> (0 to 1) of a palette: continuous blends the two neighbouring colours, discrete takes the colour of the band <c>t</c> falls in (as many equal bands as colours);
    /// <paramref name="reverse"/> turns the palette round. Continuous colour spreads the colours evenly, the first at 0 and the last at 1 <b>[H]</b>.
    /// </summary>
    public static ScanRgb Sample(IReadOnlyList<ScanRgb> colours, double t, bool reverse, bool discrete)
    {
        if (colours.Count == 0)
            return default;
        t = double.IsNaN(t) ? 0.0 : System.Math.Clamp(t, 0.0, 1.0);
        if (reverse)
            t = 1.0 - t;
        if (colours.Count == 1)
            return colours[0];
        if (discrete)
            return colours[System.Math.Min(colours.Count - 1, (int)System.Math.Floor(t * colours.Count))];
        var position = t * (colours.Count - 1);
        var i = System.Math.Min(colours.Count - 2, (int)System.Math.Floor(position));
        var f = position - i;
        byte Mix(byte a, byte b) => (byte)System.Math.Round(a + (b - a) * f);
        return new ScanRgb(Mix(colours[i].R, colours[i + 1].R), Mix(colours[i].G, colours[i + 1].G), Mix(colours[i].B, colours[i + 1].B));
    }
}

/// <summary>One body's height-colour setup from <c>SCANcolors.cfg</c>: the height range the palette spans, the optional clamp height, and which palette.</summary>
public sealed record ScanBodyColours(string Body, double MinHeight, double MaxHeight, double? ClampHeight, string Palette, int Size, bool Reverse, bool Discrete);

/// <summary>One resource's colours from <c>SCANcolors.cfg</c>: the low and high ends of its ramp.</summary>
public sealed record ScanResourceColours(string Resource, ScanRgb Low, ScanRgb High);

/// <summary>The mod's colour configuration (<c>SCANcolors.cfg</c>, read as text <b>[P]</b>): default height range and palette, per-body altimetry setups and per-resource colours.</summary>
public sealed class ScanColourConfig
{
    public double DefaultMinHeight { get; init; } = -1000.0;
    public double DefaultMaxHeight { get; init; } = 8000.0;
    public string DefaultPalette { get; init; } = ScanPaletteLibrary.DefaultName;
    public IReadOnlyDictionary<string, ScanBodyColours> Bodies { get; init; } = new Dictionary<string, ScanBodyColours>(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, ScanResourceColours> Resources { get; init; } = new Dictionary<string, ScanResourceColours>(StringComparer.Ordinal);

    /// <summary>The config with nothing in it (no mod): every body uses the built-in palette.</summary>
    public static ScanColourConfig Empty { get; } = new();

    private static double Number(string? text, double fallback) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private static bool Flag(string? text) => string.Equals(text?.Trim(), "True", StringComparison.OrdinalIgnoreCase);

    /// <summary>Parses the colour file's text; a missing or malformed part falls back to the defaults.</summary>
    public static ScanColourConfig Parse(string text)
    {
        var result = ConfigParser.Parse(text);
        if (result.File?.Nodes.FirstOrDefault(n => n.Name == "SCAN_Color_Config") is not { } root)
            return Empty;
        var minDefault = Number(root.GetValues("defaultMinHeightRange").FirstOrDefault(), -1000.0);
        var maxDefault = Number(root.GetValues("defaultMaxHeightRange").FirstOrDefault(), 8000.0);
        var bodies = new Dictionary<string, ScanBodyColours>(StringComparer.Ordinal);
        foreach (var section in root.Nodes.Where(n => n.Name == "SCANsat_Altimetry"))
            foreach (var item in section.Nodes.Where(n => n.Name == "Item"))
            {
                var name = item.GetValues("name").FirstOrDefault();
                if (string.IsNullOrWhiteSpace(name))
                    continue;
                var clampText = item.GetValues("clampHeight").FirstOrDefault();
                double? clamp = double.TryParse(clampText, NumberStyles.Float, CultureInfo.InvariantCulture, out var c) ? c : null;
                bodies[name] = new ScanBodyColours(name, Number(item.GetValues("minHeightRange").FirstOrDefault(), minDefault), Number(item.GetValues("maxHeightRange").FirstOrDefault(), maxDefault), clamp,
                    item.GetValues("paletteName").FirstOrDefault() ?? ScanPaletteLibrary.DefaultName, (int)Number(item.GetValues("paletteSize").FirstOrDefault(), 7),
                    Flag(item.GetValues("paletteReverse").FirstOrDefault()), Flag(item.GetValues("paletteDiscrete").FirstOrDefault()));
            }
        var resources = new Dictionary<string, ScanResourceColours>(StringComparer.Ordinal);
        foreach (var section in root.Nodes.Where(n => n.Name == "SCANsat_Resources"))
            foreach (var item in section.Nodes.Where(n => n.Name == "Item"))
            {
                var name = item.GetValues("name").FirstOrDefault();
                if (string.IsNullOrWhiteSpace(name) || ParseFloatColour(item.GetValues("lowResourceColor").FirstOrDefault()) is not { } low || ParseFloatColour(item.GetValues("highResourceColor").FirstOrDefault()) is not { } high)
                    continue;
                resources[name] = new ScanResourceColours(name, low, high);
            }
        return new ScanColourConfig
        {
            DefaultMinHeight = minDefault,
            DefaultMaxHeight = maxDefault,
            DefaultPalette = root.GetValues("defaultPalette").FirstOrDefault() ?? ScanPaletteLibrary.DefaultName,
            Bodies = bodies,
            Resources = resources,
        };
    }

    /// <summary><c>r,g,b,a</c> as floats 0 to 1 (the file's own form) to a colour; null when malformed.</summary>
    public static ScanRgb? ParseFloatColour(string? text)
    {
        if (text is null)
            return null;
        var p = text.Split(',', StringSplitOptions.TrimEntries);
        if (p.Length < 3)
            return null;
        var v = new double[3];
        for (var i = 0; i < 3; i++)
            if (!double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]))
                return null;
        byte B(double x) => (byte)System.Math.Round(System.Math.Clamp(x, 0.0, 1.0) * 255.0);
        return new ScanRgb(B(v[0]), B(v[1]), B(v[2]));
    }
}

/// <summary>What the player chose for the height colours of a map: a palette group (or the built-in <see cref="ScanPaletteLibrary.DefaultName"/>), a colour count, reversed, discrete.</summary>
public readonly record struct ScanPaletteChoice(string Group, int Size, bool Reverse, bool Discrete)
{
    /// <summary>The built-in palette.</summary>
    public static ScanPaletteChoice Builtin => new(ScanPaletteLibrary.DefaultName, 0, false, false);

    /// <summary>The choice the config makes for a body, or the config's default palette (size 7) for a body it does not list.</summary>
    public static ScanPaletteChoice For(ScanColourConfig config, string body) => config.Bodies.TryGetValue(body, out var b) ? new ScanPaletteChoice(b.Palette, b.Size, b.Reverse, b.Discrete) : new ScanPaletteChoice(config.DefaultPalette, 7, false, false);
}

/// <summary>
/// How a map colours its heights and resources (plan 1443): the palette choice resolved against the library and the body's height range. Immutable, thread-safe (the renderer reads it on a worker).
/// A body the config does not list spans the measured heights of the body. With the clamp height set, every height below it takes the colour at the clamp <b>[H]</b> (a flat sea).
/// </summary>
public sealed class ScanMapStyle
{
    private readonly ScanRgb[]? _colours;
    private readonly ScanBodyColours? _body;
    private readonly ScanColourConfig _config;

    public ScanPaletteChoice Choice { get; }

    public ScanMapStyle(ScanPaletteLibrary library, ScanColourConfig config, ScanPaletteChoice choice, string body)
    {
        _config = config;
        Choice = choice;
        _colours = string.Equals(choice.Group, ScanPaletteLibrary.DefaultName, StringComparison.OrdinalIgnoreCase) ? null : library.Find(choice.Group, choice.Size);
        _body = config.Bodies.GetValueOrDefault(body);
    }

    /// <summary>The colour of a height; <paramref name="groundMin"/> and <paramref name="groundMax"/> are the body's measured range (used by the built-in palette and by a body without config).</summary>
    public ScanRgb Altitude(double height, double groundMin, double groundMax)
    {
        if (_colours is null)
        {
            var (r, g, b) = ScanMapPalette.Altitude(height, groundMin, groundMax);
            return new ScanRgb(r, g, b);
        }
        var min = _body?.MinHeight ?? groundMin;
        var max = _body?.MaxHeight ?? groundMax;
        if (_body?.ClampHeight is { } clamp && height < clamp)
            height = clamp;
        var t = max - min <= 1e-9 ? 0.5 : (height - min) / (max - min);
        return ScanPaletteLibrary.Sample(_colours, t, Choice.Reverse, Choice.Discrete);
    }

    /// <summary>The colour of a resource at <paramref name="t"/> (0 low to 1 high): the config's low-to-high blend, or null for a resource the config does not colour (the caller uses its own ramp).</summary>
    public ScanRgb? Resource(string resource, double t)
    {
        if (!_config.Resources.TryGetValue(resource, out var c))
            return null;
        t = System.Math.Clamp(t, 0.0, 1.0);
        byte Mix(byte a, byte b) => (byte)System.Math.Round(a + (b - a) * t);
        return new ScanRgb(Mix(c.Low.R, c.High.R), Mix(c.Low.G, c.High.G), Mix(c.Low.B, c.High.B));
    }
}
