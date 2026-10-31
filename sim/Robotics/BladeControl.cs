// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Runtime.CompilerServices;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Robotics;

/// <summary>
/// plan 470: what a craft saves on one rotor blade's <c>ModuleControlSurface</c> that differs from the blade's part config: which of pitch, yaw and roll the blade ignores (<c>ignorePitch</c>, <c>ignoreYaw</c>, <c>ignoreRoll</c>),
/// the share of its control range it may deflect for steering (<c>authorityLimiter</c>, percent) and <c>deployInvert</c>, the blade's pitch the other way round. The stock Val-Thopter saves <c>False</c> on all three ignore flags on
/// its 12 fan blades (the part config says <c>true</c>: a plain fan's blades) and <c>authorityLimiter = 3</c> (the config's 5), and <c>deployInvert = True</c> on the two blades of its second rear rotor, which turns the other way: the
/// two rear rotors then push against each other and the craft's lift is the side rotors' (a thrust centre at the side rotors, where its centre of mass is). <c>precessionControl</c> (plan 784 <c>[H]</c>; saved True on the first rear
/// rotor's blades, no part config sets it) makes the blade take its steering signs from the pose a quarter turn ahead of it along the spin (the phase advance a gyroscopic rotor needs). A null field is the part's own.
/// </summary>
public sealed record BladeControl(bool? IgnorePitch, bool? IgnoreYaw, bool? IgnoreRoll, double? AuthorityLimiterPercent, bool? DeployInvert = null, bool? PrecessionControl = null)
{
    private static readonly ConditionalWeakTable<string, BladeControl?> Cache = new();

    /// <summary>The kept-text keys this record reads.</summary>
    public static readonly string[] Keys = { "ignorePitch", "ignoreYaw", "ignoreRoll", "authorityLimiter", "deployInvert", "precessionControl" };

    /// <summary>The override a blade's kept config text holds (the keys of <see cref="Keys"/> as pairs), or null when it holds none. Cached per text instance.</summary>
    public static BladeControl? Parse(string? text)
    {
        if (string.IsNullOrEmpty(text) || (!text!.Contains("ignore", StringComparison.Ordinal) && !text.Contains("authorityLimiter", StringComparison.Ordinal) && !text.Contains("deployInvert", StringComparison.Ordinal) && !text.Contains("precessionControl", StringComparison.Ordinal)))
            return null;
        if (Cache.TryGetValue(text, out var cached))
            return cached;
        BladeControl? result = null;
        if (ConfigParser.Parse(text).File is { } file)
        {
            bool? Flag(string key) => file.Elements.OfType<ConfigPair>().FirstOrDefault(p => p.Key == key) is { } p ? ReadBool(p.Value) : null;
            double? Number(string key) => file.Elements.OfType<ConfigPair>().FirstOrDefault(p => p.Key == key) is { } p
                && double.TryParse(p.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !double.IsNaN(d) && !double.IsInfinity(d) ? d : null;
            var read = new BladeControl(Flag("ignorePitch"), Flag("ignoreYaw"), Flag("ignoreRoll"), Number("authorityLimiter"), Flag("deployInvert"), Flag("precessionControl"));
            result = read.IsEmpty ? null : read;
        }
        Cache.Add(text, result);
        return result;
    }

    private static bool? ReadBool(string value) =>
        bool.TryParse(value.Trim(), out var b) ? b : null;

    /// <summary>True when nothing is overridden.</summary>
    public bool IsEmpty => IgnorePitch is null && IgnoreYaw is null && IgnoreRoll is null && AuthorityLimiterPercent is null && DeployInvert is null && PrecessionControl is null;

    /// <summary>The part config's <c>ModuleControlSurface</c> node of a rotor blade (the one with <c>displaceVelocity</c>), or null for any other part.</summary>
    public static ConfigNode? ConfigNodeOf(PartDefinition def)
    {
        foreach (var node in def.SourceNode.Nodes)
        {
            if (string.Equals(node.Name, "MODULE", StringComparison.Ordinal) && node.GetValues("name") is { Count: > 0 } names && names[0].Trim() == ModuleName
                && node.GetValues("displaceVelocity") is { Count: > 0 } displace && string.Equals(displace[0].Trim(), "true", StringComparison.OrdinalIgnoreCase))
                return node;
        }
        return null;
    }

    /// <summary>The module's name.</summary>
    public const string ModuleName = "ModuleControlSurface";

    /// <summary>
    /// What a saved module of a blade part keeps (plan 470 with plan 467's axis binding): the record the servo states hold for a blade, its kept text the pairs that differ from the part config (<see cref="Keys"/>) and the module's
    /// <c>AXISGROUPS</c> node when the deploy angle is bound to a control axis, the saved deploy angle as <see cref="RoboticSettings.Target"/> then. Null when the module is none of that.
    /// </summary>
    public static RoboticSettings? SettingsFromModule(ConfigNode module, PartDefinition def)
    {
        string? axisText = null;
        foreach (var binding in AxisBindings.Read(module))
        {
            if (binding.Field == KalAxisNames.DeployAngle)
                axisText = AxisBindings.AxisGroupsText(module);
        }
        var steer = module.GetValues("name") is { Count: > 0 } names && names[0].Trim() == ModuleName && ConfigNodeOf(def) is { } config ? DifferingPairs(module, config) : null;
        if (axisText is null && steer is null)
            return null;
        var text = steer is null ? string.Empty : ConfigWriter.WriteToString(new ConfigFile(steer)).Replace("\r\n", "\n");
        if (axisText is not null)
            text += axisText;
        double? saved = axisText is not null && module.GetValues("deployAngle") is { Count: > 0 } v
            && double.TryParse(v[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
        return new RoboticSettings { Extra = text, Target = saved };
    }

    /// <summary>The module a craft file saves for <paramref name="settings"/> of a blade (the kept text as the module's own pairs and nodes), or null when it keeps none.</summary>
    public static ConfigNode? ModuleOf(RoboticSettings? settings)
    {
        if (settings is null || string.IsNullOrEmpty(settings.Extra))
            return null;
        var elements = new List<ConfigElement> { new ConfigPair("name", ModuleName) };
        if (settings.Target is { } angle)
            elements.Add(new ConfigPair("deployAngle", angle.ToString("R", CultureInfo.InvariantCulture)));
        if (ConfigParser.Parse(settings.Extra!).File is { } file)
            elements.AddRange(file.Elements);
        return new ConfigNode("MODULE", elements);
    }

    /// <summary>
    /// The pairs a blade's <c>ModuleControlSurface</c> saves that differ from its config: <paramref name="config"/> is the part config's own module node. Null when none differs (the blade is the part's own).
    /// </summary>
    public static IReadOnlyList<ConfigElement>? DifferingPairs(ConfigNode saved, ConfigNode config)
    {
        List<ConfigElement>? list = null;
        foreach (var key in Keys)
        {
            if (saved.GetValues(key) is not { Count: > 0 } now)
                continue;
            var was = config.GetValues(key) is { Count: > 0 } c ? c[0] : null;
            var same = key == "authorityLimiter"
                ? double.TryParse(now[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && was is not null
                    && double.TryParse(was.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && System.Math.Abs(a - b) < 1e-9
                : ReadBool(now[0]) is { } nowFlag && (ReadBool(was ?? "False") ?? false) == nowFlag;
            if (!same)
                (list ??= new List<ConfigElement>()).Add(new ConfigPair(key, now[0].Trim()));
        }
        return list;
    }
}
