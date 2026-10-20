// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Contracts;

/// <summary>
/// One <c>CONSTRAINT</c> of a part's <c>ModuleTestSubject</c> (plan 421, <c>docs/36</c> section 4). <see cref="Type"/> is the file's word (<c>ALTITUDE</c>, <c>ALTITUDEENV</c>, <c>SPEED</c>, <c>SPEEDENV</c>, <c>DENSITY</c>,
/// <c>SITUATION</c>, <c>ATMOSPHERE</c>, <c>OXYGEN</c>, <c>REPEATABILITY</c>); <see cref="Test"/> is <c>LT</c> or <c>GT</c> for a numeric bound and null otherwise; <see cref="Prestige"/> restricts it to one
/// prestige (null: every prestige); <see cref="Body"/> restricts it (<c>_Home</c>, <c>_NotHome</c>, <c>_NotSun</c>, or a body name); <see cref="SituationMask"/> restricts it to some situations (null: all).
/// </summary>
public sealed record TestConstraint(string Type, string? Test, string Value, double? Number, string? Prestige, string? Body, int? SituationMask);

/// <summary>The test conditions of one part (plan 421): how it counts as used (staging, an event) and the situations and constraints it can be tested under.</summary>
public sealed record TestSubjectModule(string PartName, bool UseStaging, bool UseEvent, int SituationMask, IReadOnlyList<TestConstraint> Constraints)
{
    /// <summary>The constraints that apply to a prestige: the ones with no prestige and the ones naming it.</summary>
    public IEnumerable<TestConstraint> For(string prestige) =>
        Constraints.Where(c => c.Prestige is null || string.Equals(c.Prestige, prestige, StringComparison.Ordinal));
}

/// <summary>
/// The situation bits of a test subject's mask (<c>docs/36</c> section 4.2, decoded from the data: the launch clamp's mask is 4 and the file's own comment calls 11 "excludes prelaunch"; the ion engine's is 112, the
/// parachutes' 8, the air-breathing engines' 15).
/// </summary>
public static class TestSituationBits
{
    public const int Landed = 1;

    public const int Splashed = 2;

    public const int PreLaunch = 4;

    public const int Flying = 8;

    public const int SubOrbital = 16;

    public const int Orbiting = 32;

    public const int Escaping = 64;

    public const int All = 127;
}

/// <summary>Reads <c>ModuleTestSubject</c> from part definitions (plan 421).</summary>
public static class TestSubjectData
{
    public const string ModuleName = "ModuleTestSubject";

    public static readonly string[] KnownTypes = { "ALTITUDE", "ALTITUDEENV", "SPEED", "SPEEDENV", "DENSITY", "SITUATION", "ATMOSPHERE", "OXYGEN", "REPEATABILITY" };

    /// <summary>Part name to its test module; parts with none are absent.</summary>
    public static IReadOnlyDictionary<string, TestSubjectModule> BuildByPartName(IEnumerable<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);
        var map = new Dictionary<string, TestSubjectModule>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (ReadPart(part) is { } module)
                map[part.Name] = module;
        }
        return map;
    }

    public static TestSubjectModule? ReadPart(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;
            return Read(part.Name, node);
        }
        return null;
    }

    private static TestSubjectModule Read(string partName, ConfigNode node)
    {
        string? Str(ConfigNode n, string key) => n.GetValues(key) is { Count: > 0 } v ? v[v.Count - 1].Trim() : null;
        bool Flag(string key) => Str(node, key) is { } t && bool.TryParse(t, out var b) && b;
        var mask = Str(node, "situationMask") is { } m && double.TryParse(m, NumberStyles.Float, CultureInfo.InvariantCulture, out var mv) ? (int)mv : TestSituationBits.All;
        var constraints = new List<TestConstraint>();
        foreach (var child in node.Nodes)
        {
            if (!string.Equals(child.Name, "CONSTRAINT", StringComparison.Ordinal))
                continue;
            var type = Str(child, "type") ?? "";
            var value = Str(child, "value") ?? "";
            double? number = ContractsCatalogue.TryNumber(value, out var nv) ? nv : null;
            int? situation = Str(child, "situationMask") is { } sm && double.TryParse(sm, NumberStyles.Float, CultureInfo.InvariantCulture, out var sv) ? (int)sv : null;
            constraints.Add(new TestConstraint(type, Str(child, "test"), value, number, Str(child, "prestige"), Str(child, "body"), situation));
        }
        return new TestSubjectModule(partName, Flag("useStaging"), Flag("useEvent"), mask, constraints);
    }
}
