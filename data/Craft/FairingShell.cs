// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Craft;

/// <summary>One cross-section of a fairing's shell: height above the fairing base and radius, metres.</summary>
public readonly record struct FairingSection(double Height, double Radius);

/// <summary>
/// The shell of a payload fairing, read from the craft part's <c>ModuleProceduralFairing</c> module (plan 131).
/// The module stores the profile as an ordered list of <c>XSECTION</c> nodes, each with <c>h</c> (height above the
/// fairing base) and <c>r</c> (radius). The shell is a body of revolution about the fairing part's own +Y axis, with
/// the base at the part origin. Stock census (plan 131): the profile is a list of (h, r) with h non-decreasing from 0.
/// </summary>
/// <remarks>
/// The meaning of the axis (+Y, base at the origin, h growing toward the payload) is [P]: on the stock Ariane-class
/// craft the payload parts sit 0.3 m to 4.5 m above the fairing part origin along its +Y, and the radii shrink toward
/// the top as a nose does.
/// </remarks>
public sealed class FairingShell
{
    /// <summary>The module's name in a craft part and a part config.</summary>
    public const string ModuleName = "ModuleProceduralFairing";

    /// <summary>The profile node's name inside the module.</summary>
    public const string SectionNodeName = "XSECTION";

    /// <summary>Panels a shell splits into when the craft says nothing (the stock config's <c>nArcs</c>).</summary>
    public const int DefaultArcCount = 2;

    /// <summary>Ejection force when the craft says nothing (the stock value for the 2.5 m shell).</summary>
    public const double DefaultEjectionForce = 100.0;

    /// <summary>Mass of the shell per square metre of its side area, tonnes, when the part config says nothing (the stock config's <c>UnitAreaMass</c>).</summary>
    public const double DefaultUnitAreaMassTonnes = 0.012;

    public FairingShell(IReadOnlyList<FairingSection> profile, int arcCount = DefaultArcCount, double ejectionForce = DefaultEjectionForce)
    {
        Guard.ThrowIfNull(profile);
        ArcCount = System.Math.Max(1, arcCount);
        EjectionForce = ejectionForce;
        if (profile.Count < 2)
            throw new ArgumentException("A fairing profile needs at least two sections.", nameof(profile));
        Profile = profile;
        MaxHeight = profile[^1].Height;
        var max = 0.0;
        foreach (var s in profile)
        {
            if (s.Radius > max)
                max = s.Radius;
        }
        MaxRadius = max;
    }

    /// <summary>How many panels the shell splits into (the module's <c>nArcs</c>); each covers an equal sweep and leaves outward on deploy.</summary>
    public int ArcCount { get; }

    /// <summary>The module's <c>ejectionForce</c>: how hard the panels are pushed away on deploy (the presentation turns it into a speed [H]).</summary>
    public double EjectionForce { get; }

    /// <summary>
    /// The mass of the panels, tonnes: the shell's side area times the part config's unit area mass (plan 378). It rides on the part while the shell is closed and leaves
    /// with the panels on deploy. Stock check: the Ariane 5's shell is 47.2 m2, so 0.567 t against the craft file's saved 0.575 t.
    /// </summary>
    public double ShellMassTonnes(double unitAreaMassTonnes = DefaultUnitAreaMassTonnes) => SurfaceArea() * unitAreaMassTonnes;

    /// <summary>The sections in module order (height non-decreasing).</summary>
    public IReadOnlyList<FairingSection> Profile { get; }

    /// <summary>Height of the last section above the base, m.</summary>
    public double MaxHeight { get; }

    /// <summary>Largest section radius, m.</summary>
    public double MaxRadius { get; }

    /// <summary>
    /// The shell's radius at <paramref name="height"/> above the base, linearly interpolated between sections; null when
    /// the height is outside <c>[0, MaxHeight]</c> (the first section is taken as the base even when its <c>h</c> is above 0).
    /// </summary>
    public double? RadiusAt(double height)
    {
        var first = Profile[0].Height;
        if (height < first || height > MaxHeight)
            return null;
        for (var i = 1; i < Profile.Count; i++)
        {
            var a = Profile[i - 1];
            var b = Profile[i];
            if (height > b.Height)
                continue;
            var span = b.Height - a.Height;
            if (span <= 1e-12)
                return b.Radius;
            var t = (height - a.Height) / span;
            return a.Radius + (b.Radius - a.Radius) * t;
        }
        return Profile[^1].Radius;
    }

    /// <summary>
    /// The shell's side area, m²: the area of revolution of the profile (frusta between sections), the outside surface the
    /// flow runs along.
    /// </summary>
    public double SurfaceArea()
    {
        var area = 0.0;
        for (var i = 1; i < Profile.Count; i++)
        {
            var a = Profile[i - 1];
            var b = Profile[i];
            var dh = b.Height - a.Height;
            var slant = System.Math.Sqrt(dh * dh + (b.Radius - a.Radius) * (b.Radius - a.Radius));
            area += System.Math.PI * (a.Radius + b.Radius) * slant;
        }
        return area;
    }

    /// <summary>
    /// The side area projected onto a plane that contains the axis, m²: the profile's silhouette,
    /// <c>2 * integral r dh</c> (trapezoids between sections).
    /// </summary>
    public double SideProjectedArea()
    {
        var area = 0.0;
        for (var i = 1; i < Profile.Count; i++)
        {
            var a = Profile[i - 1];
            var b = Profile[i];
            area += (a.Radius + b.Radius) * (b.Height - a.Height);
        }
        return area;
    }

    /// <summary>Radius of the last section, m: the blunt end the taper leaves (near zero for a fully pointed shell).</summary>
    public double TopRadius => Profile[^1].Radius;

    /// <summary>
    /// Read the shell from a craft part's <c>ModuleProceduralFairing</c> module. Null when the part has no such module,
    /// or its <c>XSECTION</c> nodes are fewer than two or malformed.
    /// </summary>
    public static FairingShell? FromCraftPart(CraftPart part)
    {
        Guard.ThrowIfNull(part);
        foreach (var module in part.ChildNodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = module.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;
            return FromModule(module);
        }
        return null;
    }

    /// <summary>Read the shell from a <c>ModuleProceduralFairing</c> <c>MODULE</c> node; null when it has no usable profile.</summary>
    public static FairingShell? FromModule(ConfigNode module)
    {
        Guard.ThrowIfNull(module);
        var sections = new List<FairingSection>();
        foreach (var node in module.Nodes)
        {
            if (!string.Equals(node.Name, SectionNodeName, StringComparison.Ordinal))
                continue;
            var hs = node.GetValues("h");
            var rs = node.GetValues("r");
            if (hs.Count == 0 || rs.Count == 0
                || !double.TryParse(hs[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var h)
                || !double.TryParse(rs[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var r)
                || double.IsNaN(h) || double.IsNaN(r) || r < 0)
                return null;
            sections.Add(new FairingSection(h, r));
        }
        if (sections.Count < 2)
            return null;
        for (var i = 1; i < sections.Count; i++)
        {
            if (sections[i].Height < sections[i - 1].Height)
                return null;
        }
        var arcs = DefaultArcCount;
        var arcValues = module.GetValues("nArcs");
        if (arcValues.Count > 0 && int.TryParse(arcValues[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedArcs) && parsedArcs >= 1 && parsedArcs <= 16)
            arcs = parsedArcs;
        var force = DefaultEjectionForce;
        var forceValues = module.GetValues("ejectionForce");
        if (forceValues.Count > 0 && double.TryParse(forceValues[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedForce) && parsedForce >= 0)
            force = parsedForce;
        return new FairingShell(sections, arcs, force);
    }

    /// <summary>The unit area mass (tonnes per m2 of shell) a part config's <c>ModuleProceduralFairing</c> declares, else the stock default.</summary>
    public static double UnitAreaMassOf(Periapsis.Data.Parts.PartDefinition definition)
    {
        Guard.ThrowIfNull(definition);
        foreach (var module in definition.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = module.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;
            var values = module.GetValues("UnitAreaMass");
            if (values.Count > 0 && double.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0)
                return v;
        }
        return DefaultUnitAreaMassTonnes;
    }

    /// <summary>
    /// The shell of a part config's own default (the editor's freshly placed fairing, plan 378): a cylinder at the base radius for two thirds of the stock 3 m run,
    /// then a taper to the config's <c>capRadius</c>. Null when the part has no fairing module.
    /// </summary>
    public static FairingShell? DefaultFor(Periapsis.Data.Parts.PartDefinition definition)
    {
        Guard.ThrowIfNull(definition);
        foreach (var module in definition.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = module.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;
            double Read(string key, double fallback) =>
                module.GetValues(key) is { Count: > 0 } v && double.TryParse(v[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : fallback;
            var baseRadius = Read("baseRadius", 1.25);
            var cap = System.Math.Min(Read("capRadius", baseRadius * 0.3), baseRadius);
            var arcs = (int)Read("nArcs", DefaultArcCount);
            return new FairingShell(new[]
            {
                new FairingSection(0, baseRadius),
                new FairingSection(2.0, baseRadius),
                new FairingSection(2.6, baseRadius * 0.8),
                new FairingSection(3.2, (baseRadius * 0.8 + cap) * 0.5),
                new FairingSection(3.8, cap),
            }, System.Math.Clamp(arcs, 1, 16));
        }
        return null;
    }
}
