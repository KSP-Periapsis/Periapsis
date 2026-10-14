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

    public FairingShell(IReadOnlyList<FairingSection> profile)
    {
        Guard.ThrowIfNull(profile);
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
        return new FairingShell(sections);
    }
}
