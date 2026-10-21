// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Robotics;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Robotics;

/// <summary>
/// Reads and writes the saved form of a servo or rotor module (plan 432, robotics step 2): a <c>MODULE</c> node of the part in a <c>.craft</c>, named like the part config's module, carrying the values the player set
/// (<see cref="RoboticSettings"/>) under the working names of <see cref="RoboticFieldNames"/> (<c>[H]</c>). A value equal to the part config's own is not written, so an untouched servo has no module and a craft that
/// never had one is unchanged. Everything in a module that is not one of those fields (and not its <c>ACTIONS</c>, which are the action groups') is kept as config text in <see cref="RoboticSettings.Extra"/> and written back as read:
/// an original-game craft edited here keeps what this plan does not understand.
/// </summary>
public static class RoboticModuleCodec
{
    private const double SameAs = 1e-9;

    /// <summary>The settings a saved module holds for a part with <paramref name="spec"/>; values equal to the config's are dropped, unknown fields and nodes go to <see cref="RoboticSettings.Extra"/>.</summary>
    public static RoboticSettings Read(ConfigNode module, RoboticServoSpec spec)
    {
        Guard.ThrowIfNull(module);
        Guard.ThrowIfNull(spec);
        var kind = spec.Kind;
        double? Number(string key) => module.GetValues(key) is { Count: > 0 } v
            && double.TryParse(v[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !double.IsNaN(d) && !double.IsInfinity(d) ? d : null;
        bool? Flag(string key) => CraftDeployStates.TryReadBool(module, key);

        // A rotor reads the names the install's own crafts use (rpmLimit, servoMotorLimit in percent, rotateCounterClockwise), and still reads the names an earlier build wrote (targetRpm, torqueLimit, servoIsInverted).
        double? target = Number(RoboticFieldNames.TargetKey(kind)) ?? (kind == RoboticKind.Rotor ? Number(RoboticFieldNames.TargetRpm) : null);
        if (target is { } t && spec.IsPositionServo && System.Math.Abs(t - spec.DefaultTarget) < SameAs)
            target = null;
        // (A full torque share is the part's own: it is not kept as a setting.)
        var torque = kind == RoboticKind.Rotor && Number(RoboticFieldNames.RotorTorquePercent) is { } percent
            ? (percent / 100.0 >= 1.0 - SameAs ? (double?)null : percent / 100.0)
            : Number(RoboticFieldNames.TorqueLimit);
        var inverted = kind == RoboticKind.Rotor && Flag(RoboticFieldNames.RotorCounterClockwise) is { } counter ? counter || Flag(RoboticFieldNames.Inverted) == true : Flag(RoboticFieldNames.Inverted) == true;
        double? softMin = null, softMax = null;
        if (kind != RoboticKind.Rotor && module.GetValues(RoboticFieldNames.SoftKey(kind)) is { Count: > 0 } soft)
        {
            // The install's own crafts save it in brackets, "softMinMaxAngles = (-75, -15)" (plan 467 [C]: the one saved soft limit in the install's 220 crafts, the Val-Thopter's hinge); one this build wrote has none.
            var parts = soft[0].Trim().Trim('(', ')').Split(',');
            if (parts.Length == 2
                && double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var lo)
                && double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var hi))
            {
                if (spec.SoftMin is not { } sm || System.Math.Abs(lo - sm) >= SameAs)
                    softMin = lo;
                if (spec.SoftMax is not { } sx || System.Math.Abs(hi - sx) >= SameAs)
                    softMax = hi;
            }
        }
        var springKey = kind == RoboticKind.Piston ? RoboticFieldNames.PositionSpring : RoboticFieldNames.DriveSpring;
        var dampingKey = kind == RoboticKind.Piston ? RoboticFieldNames.PositionDamping : RoboticFieldNames.DriveDamping;
        double? DifferingFrom(double? read, double? config) => read is { } r && (config is not { } c || System.Math.Abs(r - c) >= SameAs) ? r : null;
        var extra = new List<ConfigElement>();
        foreach (var element in module.Children)
        {
            if (element is ConfigPair pair && RoboticFieldNames.IsKnown(kind, pair.Key))
                continue;
            if (element is ConfigNode node && node.Name == RoboticFieldNames.ActionsNode)
                continue;
            extra.Add(element);
        }
        return new RoboticSettings
        {
            Target = target,
            Speed = Number(RoboticFieldNames.TraverseVelocity),
            SoftMin = softMin,
            SoftMax = softMax,
            Locked = Flag(RoboticFieldNames.Locked) == true,
            MotorOn = Flag(RoboticFieldNames.MotorEngaged) != false,
            Inverted = inverted,
            Spring = DifferingFrom(Number(springKey), spec.SpringMultiplier),
            Damping = DifferingFrom(Number(dampingKey), spec.DampingMultiplier),
            Increment = Number(RoboticFieldNames.Increment),
            TorqueLimit = torque,
            Pitch = DifferingFrom(Number(RoboticFieldNames.BladePitch), kind == RoboticKind.Rotor ? (double?)RotorConstants.DefaultPitch : null),
            Extra = extra.Count == 0 ? null : ElementsToText(extra),
        };
    }

    /// <summary>
    /// The module node a part with <paramref name="spec"/> saves for <paramref name="settings"/>, or null when they are the part's own. Fields in the module's order: name, the known fields, then the kept extras.
    /// </summary>
    public static ConfigNode? Write(RoboticServoSpec spec, RoboticSettings? settings)
    {
        Guard.ThrowIfNull(spec);
        if (settings is null || settings.IsDefault)
            return null;
        var kind = spec.Kind;
        var ci = CultureInfo.InvariantCulture;
        var elements = new List<ConfigElement> { new ConfigPair("name", spec.ModuleName) };
        void Number(string key, double? value)
        {
            if (value is { } v)
                elements.Add(new ConfigPair(key, v.ToString("R", ci)));
        }
        Number(RoboticFieldNames.TargetKey(kind), settings.Target);
        Number(RoboticFieldNames.TraverseVelocity, settings.Speed);
        if (kind != RoboticKind.Rotor && (settings.SoftMin is not null || settings.SoftMax is not null))
        {
            var lo = settings.SoftMin ?? spec.SoftMin ?? spec.HardMin ?? 0.0;
            var hi = settings.SoftMax ?? spec.SoftMax ?? spec.HardMax ?? 0.0;
            elements.Add(new ConfigPair(RoboticFieldNames.SoftKey(kind), lo.ToString("R", ci) + ", " + hi.ToString("R", ci)));
        }
        if (settings.Locked)
            elements.Add(new ConfigPair(RoboticFieldNames.Locked, "True"));
        if (!settings.MotorOn)
            elements.Add(new ConfigPair(RoboticFieldNames.MotorEngaged, "False"));
        if (settings.Inverted)
            elements.Add(new ConfigPair(kind == RoboticKind.Rotor ? RoboticFieldNames.RotorCounterClockwise : RoboticFieldNames.Inverted, "True"));
        Number(kind == RoboticKind.Piston ? RoboticFieldNames.PositionSpring : RoboticFieldNames.DriveSpring, settings.Spring);
        Number(kind == RoboticKind.Piston ? RoboticFieldNames.PositionDamping : RoboticFieldNames.DriveDamping, settings.Damping);
        Number(RoboticFieldNames.Increment, settings.Increment);
        if (kind == RoboticKind.Rotor)
            Number(RoboticFieldNames.RotorTorquePercent, settings.TorqueLimit * 100.0);
        else
            Number(RoboticFieldNames.TorqueLimit, settings.TorqueLimit);
        Number(RoboticFieldNames.BladePitch, settings.Pitch);
        if (!string.IsNullOrEmpty(settings.Extra))
            elements.AddRange(TextToElements(settings.Extra!));
        return new ConfigNode("MODULE", elements);
    }

    /// <summary>The settings of one craft part, or null when it has no servo or rotor module (or the part is not one).</summary>
    public static RoboticSettings? ReadPart(CraftPart part, PartDefinition? definition)
    {
        if (definition?.Robotics?.Servo is not { } spec)
            return null;
        foreach (var node in part.ChildNodes)
        {
            if (string.Equals(node.Name, "MODULE", StringComparison.Ordinal)
                && node.GetValues("name") is { Count: > 0 } names
                && string.Equals(names[0].Trim(), spec.ModuleName, StringComparison.Ordinal))
            {
                var settings = Read(node, spec);
                return settings.IsDefault ? null : settings;
            }
        }
        return null;
    }

    /// <summary>The settings of every servo or rotor part of a craft with any, by part instance id (the part value).</summary>
    public static IReadOnlyDictionary<string, RoboticSettings> Read(CraftDocument craft, IReadOnlyDictionary<string, PartDefinition> catalogue)
    {
        var map = new Dictionary<string, RoboticSettings>(StringComparer.Ordinal);
        foreach (var part in craft.Parts)
        {
            catalogue.TryGetValue(part.GetPartName(), out var def);
            if (ReadPart(part, def) is { } s)
                map[part.PartValue] = s;
        }
        return map;
    }

    private static string ElementsToText(IReadOnlyList<ConfigElement> elements) =>
        ConfigWriter.WriteToString(new ConfigFile(elements)).Replace("\r\n", "\n");

    private static IEnumerable<ConfigElement> TextToElements(string text)
    {
        var parsed = ConfigParser.Parse(text);
        return parsed.File is { } file ? file.Elements : Enumerable.Empty<ConfigElement>();
    }

    // The flight save keeps the whole state of a servo in one node (plan 432: PERIAPSIS_ROBOTICS, a Periapsis-only namespace until the owner's sample says otherwise).

    /// <summary>The node a flight save keeps servo states under.</summary>
    public const string StatesNode = "PERIAPSIS_ROBOTICS";

    /// <summary>The version of the node: 1. A change of the working field names is a new version and a migration (plan 432 risks).</summary>
    public const int StatesVersion = 1;

    /// <summary>The <c>PERIAPSIS_ROBOTICS</c> node of a vessel's servos, or null when it has none. Every field is written in full under generic keys (no part config is needed to read it back).</summary>
    public static ConfigNode? WriteStates(IReadOnlyDictionary<string, ServoState>? states)
    {
        if (states is null || states.Count == 0)
            return null;
        var ci = CultureInfo.InvariantCulture;
        var kids = new List<ConfigElement> { new ConfigPair("version", StatesVersion.ToString(ci)) };
        foreach (var kv in states.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            var s = kv.Value.Settings;
            var servo = new List<ConfigElement>
            {
                new ConfigPair("partId", kv.Key),
                new ConfigPair("coordinate", kv.Value.Coordinate.ToString("R", ci)),
            };
            void Number(string key, double? value)
            {
                if (value is { } v)
                    servo.Add(new ConfigPair(key, v.ToString("R", ci)));
            }
            Number("posed", kv.Value.Posed);
            if (System.Math.Abs(kv.Value.Rate) > 0.0)
                Number("rate", kv.Value.Rate);
            Number("command", kv.Value.Command);
            if (kv.Value.Overloaded)
                servo.Add(new ConfigPair("overloaded", "True"));
            Number("target", s.Target);
            Number("speed", s.Speed);
            Number("softMin", s.SoftMin);
            Number("softMax", s.SoftMax);
            Number("spring", s.Spring);
            Number("damping", s.Damping);
            Number("increment", s.Increment);
            Number("torqueLimit", s.TorqueLimit);
            Number("pitch", s.Pitch);
            // plan 458: a rotor's spin (rad/s), its angle (rad) and where its blades' pitch has got to (a share of the range); an older save has none and loads at rest.
            if (System.Math.Abs(kv.Value.Omega) > 0.0)
                Number("omega", kv.Value.Omega);
            if (System.Math.Abs(kv.Value.Angle) > 0.0)
                Number("angle", kv.Value.Angle);
            Number("pitchNow", kv.Value.PitchNow);
            if (s.Locked)
                servo.Add(new ConfigPair("locked", "True"));
            if (!s.MotorOn)
                servo.Add(new ConfigPair("motorOn", "False"));
            if (s.Inverted)
                servo.Add(new ConfigPair("inverted", "True"));
            if (kv.Value.PowerCut)
                servo.Add(new ConfigPair("powerCut", "True"));
            if (!string.IsNullOrEmpty(s.Extra))
                servo.Add(new ConfigNode("EXTRA", TextToElements(s.Extra!)));
            // plan 459: a KAL's program and play head.
            if (kv.Value.Kal is { } kal)
                servo.Add(KalCodec.WriteState(kal));
            kids.Add(new ConfigNode("SERVO", servo));
        }
        return new ConfigNode(StatesNode, kids);
    }

    /// <summary>The servo states a <c>PERIAPSIS_ROBOTICS</c> node holds, by part instance id, or null.</summary>
    public static IReadOnlyDictionary<string, ServoState>? ReadStates(ConfigNode? node)
    {
        if (node is null)
            return null;
        var map = new Dictionary<string, ServoState>(StringComparer.Ordinal);
        foreach (var servo in node.Nodes)
        {
            if (!string.Equals(servo.Name, "SERVO", StringComparison.Ordinal) || servo.GetValues("partId") is not { Count: > 0 } ids)
                continue;
            double? Number(string key) => servo.GetValues(key) is { Count: > 0 } v
                && double.TryParse(v[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !double.IsNaN(d) && !double.IsInfinity(d) ? d : null;
            var extra = servo.Nodes.FirstOrDefault(n => n.Name == "EXTRA");
            var settings = new RoboticSettings
            {
                Target = Number("target"),
                Speed = Number("speed"),
                SoftMin = Number("softMin"),
                SoftMax = Number("softMax"),
                Spring = Number("spring"),
                Damping = Number("damping"),
                Increment = Number("increment"),
                TorqueLimit = Number("torqueLimit"),
                Pitch = Number("pitch"),
                Locked = CraftDeployStates.TryReadBool(servo, "locked") == true,
                MotorOn = CraftDeployStates.TryReadBool(servo, "motorOn") != false,
                Inverted = CraftDeployStates.TryReadBool(servo, "inverted") == true,
                Extra = extra is null || extra.Children.Count == 0 ? null : ElementsToText(extra.Children),
            };
            map[ids[0].Trim()] = new ServoState(settings, Number("coordinate") ?? 0.0, CraftDeployStates.TryReadBool(servo, "powerCut") == true, Number("posed"),
                Number("rate") ?? 0.0, Number("command"), CraftDeployStates.TryReadBool(servo, "overloaded") == true,
                Number("omega") ?? 0.0, Number("angle") ?? 0.0, Number("pitchNow"),
                servo.Nodes.FirstOrDefault(n => n.Name == KalCodec.StateNode) is { } kalNode ? KalCodec.ReadState(kalNode) : null);
        }
        return map.Count == 0 ? null : map;
    }

    /// <summary>The same extras text a module round trip keeps, for a test or a tool that wants to compare.</summary>
    public static string NormalisedText(IEnumerable<ConfigElement> elements) =>
        new StringBuilder().Append(ElementsToText(elements.ToList())).ToString();
}
