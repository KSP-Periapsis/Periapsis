// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Robotics;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Robotics;

/// <summary>
/// The saved form of a KAL (plan 459, robotics step 7), the original's own, read from the install's crafts (5 of the 220 hold a <c>ModuleRoboticController</c>: 8 modules, 24 axes). A craft part's <c>MODULE</c> keeps
/// <c>sequencePosition</c>, <c>sequencePlaySpeed</c> (a percent), <c>sequenceLength</c>, <c>sequenceIsPlaying</c>, <c>sequenceDirection</c>, <c>sequenceLoopMode</c> <c>[C]</c>, and <c>CONTROLLEDAXES</c> of <c>AXIS</c> nodes:
/// <c>persistentId</c> (the driven part's <c>persistentId</c> in the <c>PART</c> node), <c>moduleId</c>, <c>partNickName</c>, <c>rowIndex</c>, <c>axisName</c>, a <c>SYMPARTS</c> node of <c>symPersistentId</c> lines (the part's mirrors, driven by
/// the same row), and a <c>timeValueCurve</c> of <c>key = time value inTangent outTangent</c> <c>[C]</c>. Not understood and kept as read: every other field and node of the module (window place, <c>AXISGROUPS</c>,
/// <c>CONTROLLEDACTIONS</c>, <c>EVENTS</c>); the module's <c>ACTIONS</c> are the action groups' (plan 375). Our own additions, <c>[H]</c>: the names of the loop modes other than <c>Once</c> (<c>Repeat</c>, <c>PingPong</c>), the
/// switches' axis names, <c>kalField</c> (the field by our name, so a reader needs no part to know it) and, in a flight record, <c>kalRun</c> and <c>kalWriteDue</c>. Numbers are written round trip ("R"): a program reads back equal to the bit.
/// </summary>
public static class KalCodec
{
    public const string PositionKey = "sequencePosition";
    public const string PlaySpeedKey = "sequencePlaySpeed";
    public const string LengthKey = "sequenceLength";
    public const string IsPlayingKey = "sequenceIsPlaying";
    public const string DirectionKey = "sequenceDirection";
    public const string LoopModeKey = "sequenceLoopMode";
    public const string AxesNode = "CONTROLLEDAXES";
    public const string AxisNode = "AXIS";
    public const string SymPartsNode = "SYMPARTS";
    public const string SymKey = "symPersistentId";
    public const string CurveNode = "timeValueCurve";
    public const string StateNode = "KAL";

    private static readonly string[] KnownPairs = { "name", PositionKey, PlaySpeedKey, LengthKey, IsPlayingKey, DirectionKey, LoopModeKey };

    /// <summary>The module's elements for <paramref name="program"/> and <paramref name="state"/> (null: stopped at 0, forward): the sequence fields, what was kept as read, then the axes. A track whose part <paramref name="fileId"/> maps to null is dropped.</summary>
    /// <param name="fileId">The id a track's part has in the file (the craft's <c>persistentId</c>); null drops the track.</param>
    /// <param name="axisName">The axis name of a track (it depends on the part's kind).</param>
    /// <param name="flightRecord">Also write <c>kalRun</c> and <c>kalWriteDue</c> (our flight record keeps a pause apart from a stop).</param>
    public static List<ConfigElement> ModuleElements(KalProgram program, KalState? state, Func<string, string?> fileId, Func<KalTrack, string> axisName, bool flightRecord = false)
    {
        Guard.ThrowIfNull(program);
        var ci = CultureInfo.InvariantCulture;
        var elements = new List<ConfigElement>();
        if (!string.IsNullOrEmpty(program.Extra))
            elements.AddRange(TextToElements(program.Extra!));
        elements.Add(new ConfigPair(PositionKey, (state?.PlayHead ?? 0.0).ToString("R", ci)));
        elements.Add(new ConfigPair(PlaySpeedKey, (program.Speed * 100.0).ToString("R", ci)));
        elements.Add(new ConfigPair(LengthKey, program.Length.ToString("R", ci)));
        elements.Add(new ConfigPair(IsPlayingKey, state?.Run == KalRun.Playing ? "True" : "False"));
        elements.Add(new ConfigPair(DirectionKey, (state?.Direction ?? 1) < 0 ? "Reverse" : "Forward"));
        elements.Add(new ConfigPair(LoopModeKey, ModeName(program.Mode)));
        if (flightRecord)
        {
            elements.Add(new ConfigPair("kalRun", (state?.Run ?? KalRun.Stopped).ToString()));
            if (state?.WriteDue == true)
                elements.Add(new ConfigPair("kalWriteDue", "True"));
        }
        var axes = new List<ConfigElement>();
        foreach (var track in program.Tracks)
        {
            if (fileId(track.PartId) is not { } id)
                continue;
            var curve = new List<ConfigElement>();
            foreach (var k in track.Keys)
                curve.Add(new ConfigPair("key", Join(k.Time, k.Value, k.InTangent, k.OutTangent)));
            axes.Add(new ConfigNode(AxisNode, new ConfigElement[]
            {
                new ConfigPair("persistentId", id),
                new ConfigPair("moduleId", "0"),
                new ConfigPair("rowIndex", axes.Count.ToString(ci)),
                new ConfigPair("axisName", axisName(track)),
                new ConfigPair("kalField", track.Field.ToString()),
                new ConfigNode(SymPartsNode, Array.Empty<ConfigElement>()),
                new ConfigNode(CurveNode, curve),
            }));
        }
        elements.Add(new ConfigNode(AxesNode, axes));
        return elements;
    }

    private static string Join(params double[] values) => string.Join(" ", values.Select(v => v.ToString("R", CultureInfo.InvariantCulture)));

    private static string ModeName(KalMode mode) => mode switch { KalMode.Loop => "Repeat", KalMode.PingPong => "PingPong", _ => "Once" };

    private static KalMode ParseMode(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "repeat" or "loop" => KalMode.Loop,
        "pingpong" or "ping-pong" or "ping pong" => KalMode.PingPong,
        _ => KalMode.Once,
    };

    /// <summary>
    /// The program and play state a module node holds. <paramref name="internalId"/> turns a file id (a <c>persistentId</c>) into the id the vessel gives the part, or null; an axis whose part cannot be found, or whose name this
    /// build does not drive, is dropped and counted in <paramref name="dropped"/>; the part's mirrors named in <c>SYMPARTS</c> each get a track of their own.
    /// </summary>
    public static (KalProgram Program, KalState State) ReadModule(ConfigNode module, Func<string, string?> internalId, out int dropped)
    {
        Guard.ThrowIfNull(module);
        dropped = 0;
        var ci = CultureInfo.InvariantCulture;
        double? Number(ConfigNode node, string key) => node.GetValues(key) is { Count: > 0 } v
            && double.TryParse(v[0].Trim(), NumberStyles.Float, ci, out var d) && !double.IsNaN(d) ? d : null;
        string? Text(ConfigNode node, string key) => node.GetValues(key) is { Count: > 0 } v ? v[0].Trim() : null;

        var tracks = new List<KalTrack>();
        var axes = module.Nodes.FirstOrDefault(n => n.Name == AxesNode);
        foreach (var axis in axes?.Nodes ?? Enumerable.Empty<ConfigNode>())
        {
            if (!string.Equals(axis.Name, AxisNode, StringComparison.Ordinal))
                continue;
            var field = Text(axis, "kalField") is { } own && Enum.TryParse<KalField>(own, true, out var parsed) ? parsed : KalField.Target;
            if (Text(axis, "kalField") is null && !KalAxisNames.TryField(Text(axis, "axisName"), out field))
            {
                dropped++;
                continue;
            }
            var keys = ReadKeys(axis.Nodes.FirstOrDefault(n => n.Name == CurveNode));
            var ids = new List<string?> { Text(axis, "persistentId") };
            ids.AddRange((axis.Nodes.FirstOrDefault(n => n.Name == SymPartsNode)?.GetValues(SymKey) ?? Array.Empty<string>()).Select(s => (string?)s.Trim()));
            foreach (var file in ids)
            {
                if (file is null || internalId(file) is not { } id)
                {
                    dropped++;
                    continue;
                }
                if (tracks.Any(t => t.PartId == id && t.Field == field))
                    continue;
                tracks.Add(new KalTrack(id, field, keys));
            }
        }

        var extra = new List<ConfigElement>();
        foreach (var element in module.Children)
        {
            if (element is ConfigPair pair && (KnownPairs.Contains(pair.Key, StringComparer.Ordinal) || pair.Key is "kalRun" or "kalWriteDue"))
                continue;
            if (element is ConfigNode node && node.Name is AxesNode or "ACTIONS")
                continue;
            extra.Add(element);
        }
        var length = Number(module, LengthKey) ?? KalConstants.DefaultLength;
        var program = new KalProgram(tracks, ParseMode(Text(module, LoopModeKey)), (Number(module, PlaySpeedKey) ?? 100.0) / 100.0, length, extra.Count == 0 ? null : ElementsToText(extra));
        var direction = string.Equals(Text(module, DirectionKey), "Reverse", StringComparison.OrdinalIgnoreCase) ? -1 : 1;
        var playing = CraftDeployStates.TryReadBool(module, IsPlayingKey) == true;
        var run = Text(module, "kalRun") is { } r && Enum.TryParse<KalRun>(r, true, out var rr) ? rr : playing ? KalRun.Playing : KalRun.Stopped;
        var state = new KalState(program, System.Math.Clamp(Number(module, PositionKey) ?? 0.0, 0.0, program.Duration), run, direction, CraftDeployStates.TryReadBool(module, "kalWriteDue") == true);
        return (program, state);
    }

    private static List<KalKey> ReadKeys(ConfigNode? curve)
    {
        var raw = new List<KalKey>();
        foreach (var line in curve?.GetValues("key") ?? Array.Empty<string>())
        {
            var parts = line.Split(new[] { ' ', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            var n = new double[4];
            var ok = parts.Length >= 2;
            for (var i = 0; i < System.Math.Min(parts.Length, 4) && ok; i++)
                ok = double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]) && !double.IsNaN(n[i]);
            if (!ok)
                continue;
            raw.Add(new KalKey(n[0], n[1], parts.Length > 2 ? n[2] : 0.0, parts.Length > 3 ? n[3] : 0.0, KalTangents.Free));
        }
        // The keys in time order; each key's mode is read from its tangents (straight lines, flat, a step, or as given).
        var sorted = raw.Select((k, i) => (k, i)).OrderBy(p => p.k.Time).ThenBy(p => p.i).Select(p => p.k).ToArray();
        for (var i = 0; i < sorted.Length; i++)
            sorted[i] = sorted[i] with { Mode = KalTrack.Classify(sorted, i) };
        return sorted.ToList();
    }

    /// <summary>The <c>MODULE</c> node a craft part saves for its KAL, or null when there is nothing to save (a craft that never programmed a KAL is unchanged).</summary>
    public static ConfigNode? WriteModule(KalProgram? program, Func<string, string?> fileId, Func<KalTrack, string> axisName)
    {
        if (program is null || program.IsDefault)
            return null;
        var elements = new List<ConfigElement> { new ConfigPair("name", RoboticReader.ControllerModule) };
        elements.AddRange(ModuleElements(program, null, fileId, axisName));
        return new ConfigNode("MODULE", elements);
    }

    /// <summary>The program and play state a craft part's KAL <c>MODULE</c> holds, or null when the part has no such module.</summary>
    public static (KalProgram Program, KalState State)? ReadPart(CraftPart part, Func<string, string?> internalId, out int dropped)
    {
        dropped = 0;
        foreach (var node in part.ChildNodes)
        {
            if (string.Equals(node.Name, "MODULE", StringComparison.Ordinal) && node.GetValues("name") is { Count: > 0 } names
                && string.Equals(names[0].Trim(), RoboticReader.ControllerModule, StringComparison.Ordinal))
                return ReadModule(node, internalId, out dropped);
        }
        return null;
    }

    /// <summary>The <c>KAL</c> node of a flight save: the program, the play head, whether it runs and which way. Part ids are the vessel's own.</summary>
    public static ConfigNode WriteState(KalState state)
    {
        Guard.ThrowIfNull(state);
        return new ConfigNode(StateNode, ModuleElements(state.Program, state, id => id, t => KalAxisNames.For(t.Field, null), flightRecord: true));
    }

    /// <summary>The state a <c>KAL</c> node holds.</summary>
    public static KalState ReadState(ConfigNode node) => ReadModule(node, id => id, out _).State;

    private static string ElementsToText(IReadOnlyList<ConfigElement> elements) =>
        ConfigWriter.WriteToString(new ConfigFile(elements)).Replace("\r\n", "\n");

    private static IEnumerable<ConfigElement> TextToElements(string text)
    {
        var parsed = ConfigParser.Parse(text);
        return parsed.File is { } file ? file.Elements : Enumerable.Empty<ConfigElement>();
    }
}
