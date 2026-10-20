// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>What a part's sound is for. The engine roles are driven by the engine's state (plan 315, <c>docs/29</c> sections 2.5 and 4.2).</summary>
public enum SoundRole
{
    /// <summary>The loop that plays while the engine burns (<c>runningEffectName</c>, legacy group <c>running</c>).</summary>
    Running,
    /// <summary>A second burn loop (<c>powerEffectName</c>), driven by power the same way as <see cref="Running"/>.</summary>
    Power,
    /// <summary>A spool loop (<c>spoolEffectName</c>), driven by power the same way as <see cref="Running"/>.</summary>
    Spool,
    /// <summary>One-shot at ignition (<c>engageEffectName</c>, legacy <c>engage</c>).</summary>
    Engage,
    /// <summary>One-shot at shutdown (<c>disengageEffectName</c>, legacy <c>disengage</c>).</summary>
    Disengage,
    /// <summary>One-shot when the engine stops with the throttle still up (<c>flameoutEffectName</c>, legacy <c>flameout</c>).</summary>
    Flameout,
    /// <summary>One-shot when a decoupler fires (legacy <c>decouple</c>).</summary>
    Decouple,
    /// <summary>One-shot when a chute opens to its first stage (legacy <c>deploy</c>, plan 399).</summary>
    Deploy,
    /// <summary>One-shot when a chute opens fully (legacy <c>activate</c>, plan 399).</summary>
    Activate,
    /// <summary>Any other group (welding, placement, ...): parsed, not driven.</summary>
    Other,
}

/// <summary>One curve keyframe: an input in 0..1 and the output there.</summary>
public readonly record struct SoundCurvePoint(double X, double Y);

/// <summary>
/// One sound a part can make. <see cref="Volume"/> and <see cref="Pitch"/> are control curves over a 0..1 input (docs/29 section 2.4: the input is not in
/// the data; the engine rules feed the engine's power). An empty list means the key was absent (volume 1 and pitch 1 apply); a constant is a one-point
/// list whose <see cref="SoundCurvePoint.X"/> is ignored.
/// </summary>
public sealed record SoundVoice(
    SoundRole Role,
    string Clip,
    bool Loop,
    IReadOnlyList<SoundCurvePoint> Volume,
    IReadOnlyList<SoundCurvePoint> Pitch,
    double? MaxVolumeDistance,
    bool FromEffects,
    string Group);

/// <summary>All sounds of a part, in config order.</summary>
public sealed record PartSoundSpec(string PartName, IReadOnlyList<SoundVoice> Voices)
{
    /// <summary>The voices with <paramref name="role"/>.</summary>
    public IEnumerable<SoundVoice> OfRole(SoundRole role) => Voices.Where(v => v.Role == role);

    /// <summary>True when any voice has a looping engine role (running, power or spool).</summary>
    public bool HasEngineLoop => Voices.Any(v => v.Loop && IsLoopRole(v.Role));

    /// <summary>True for the roles driven as a throttle-following loop.</summary>
    public static bool IsLoopRole(SoundRole role) => role is SoundRole.Running or SoundRole.Power or SoundRole.Spool;
}

/// <summary>
/// Reads a part config's sounds (plan 315, <c>docs/29</c>): the <c>EFFECTS</c> node's <c>AUDIO</c>, <c>AUDIO_LOOP</c> and <c>AUDIO_MULTI_POOL</c> nodes for the
/// groups an engine or RCS module names (<c>runningEffectName</c> and its siblings, <c>docs/29</c> section 2.5), and the legacy <c>sound_&lt;clip&gt; = &lt;group&gt;</c>
/// keys (section 4.2). A group no module names is not played (<c>docs/29</c> section 8 question 2 is open: nothing in the data says what triggers it). Where
/// an <c>EFFECTS</c> group supplies a role, the legacy keys of the same role are dropped.
/// </summary>
public static class PartSoundData
{
    private static readonly string[] AudioNodeNames = { "AUDIO", "AUDIO_LOOP", "AUDIO_MULTI_POOL" };

    private static readonly (string Key, SoundRole Role)[] ModuleBindings =
    {
        ("runningEffectName", SoundRole.Running),
        ("powerEffectName", SoundRole.Power),
        ("spoolEffectName", SoundRole.Spool),
        ("engageEffectName", SoundRole.Engage),
        ("disengageEffectName", SoundRole.Disengage),
        ("flameoutEffectName", SoundRole.Flameout),
    };

    /// <summary>The role a legacy group name stands for (<c>docs/29</c> section 4.2).</summary>
    public static SoundRole LegacyRole(string group) => group.Trim() switch
    {
        "running" => SoundRole.Running,
        "engage" => SoundRole.Engage,
        "disengage" => SoundRole.Disengage,
        "flameout" => SoundRole.Flameout,
        "decouple" => SoundRole.Decouple,
        "deploy" => SoundRole.Deploy,
        "activate" => SoundRole.Activate,
        _ => SoundRole.Other,
    };

    /// <summary>The part's sounds, or null when it has none.</summary>
    public static PartSoundSpec? TryParse(PartDefinition definition)
    {
        Guard.ThrowIfNull(definition);
        var voices = new List<SoundVoice>();
        var node = definition.SourceNode;

        // EFFECTS groups, bound to a role by a module key.
        var effects = node.Nodes.FirstOrDefault(n => n.Name == "EFFECTS");
        var bound = new List<(string Group, SoundRole Role)>();
        foreach (var module in node.Nodes.Where(n => n.Name == "MODULE"))
        {
            foreach (var (key, role) in ModuleBindings)
            {
                foreach (var value in module.GetValues(key))
                {
                    var group = value.Trim();
                    if (group.Length > 0)
                        bound.Add((group, role));
                }
            }
        }
        if (effects is not null)
        {
            foreach (var (group, role) in bound)
            {
                var groupNode = effects.Nodes.FirstOrDefault(n => n.Name == group);
                if (groupNode is null)
                    continue;
                foreach (var audio in groupNode.Nodes.Where(n => Array.IndexOf(AudioNodeNames, n.Name) >= 0))
                    if (ParseAudio(audio, role, group) is { } voice)
                        voices.Add(voice);
            }
        }

        // Legacy keys, for roles the EFFECTS groups did not supply.
        var supplied = new HashSet<SoundRole>(voices.Select(v => v.Role));
        foreach (var pair in node.Pairs)
        {
            if (!pair.Key.StartsWith("sound_", StringComparison.Ordinal))
                continue;
            var role = LegacyRole(pair.Value);
            if (supplied.Contains(role) && role != SoundRole.Other)
                continue;
            var loop = role == SoundRole.Running;
            voices.Add(new SoundVoice(role, pair.Key, loop, Array.Empty<SoundCurvePoint>(), Array.Empty<SoundCurvePoint>(), null, false, pair.Value.Trim()));
        }
        return voices.Count == 0 ? null : new PartSoundSpec(definition.Name, voices);
    }

    /// <summary>
    /// The first <c>AUDIO</c> voice of the named <c>EFFECTS</c> group of a part, for a sound the game plays by name (the repair kit's <c>repair1</c> and <c>repair2</c>, plan 452) rather than one a
    /// module key binds. Null when the part has no such group or it names no clip.
    /// </summary>
    public static SoundVoice? TryEffectVoice(PartDefinition definition, string group)
    {
        Guard.ThrowIfNull(definition);
        var groupNode = definition.SourceNode.Nodes.FirstOrDefault(n => n.Name == "EFFECTS")?.Nodes.FirstOrDefault(n => n.Name == group);
        var audio = groupNode?.Nodes.FirstOrDefault(n => Array.IndexOf(AudioNodeNames, n.Name) >= 0);
        return audio is null ? null : ParseAudio(audio, SoundRole.Other, group);
    }

    private static SoundVoice? ParseAudio(ConfigNode audio, SoundRole role, string group)
    {
        var clips = audio.GetValues("clip");
        if (clips.Count == 0 || string.IsNullOrWhiteSpace(clips[0]))
            return null;
        var loop = audio.Name != "AUDIO";
        var loopValues = audio.GetValues("loop");
        if (loopValues.Count > 0 && bool.TryParse(loopValues[0].Trim(), out var parsed))
            loop = parsed;
        double? distance = null;
        var distances = audio.GetValues("maxVolumeDistance");
        if (distances.Count > 0 && TryNumber(distances[0], out var d))
            distance = d;
        return new SoundVoice(role, clips[0].Trim(), loop, Curve(audio.GetValues("volume")), Curve(audio.GetValues("pitch")), distance, true, group);
    }

    /// <summary>A repeated <c>x y</c> key as a curve; a single number as a constant; nothing as an empty list.</summary>
    public static IReadOnlyList<SoundCurvePoint> Curve(IReadOnlyList<string> values)
    {
        var points = new List<SoundCurvePoint>();
        foreach (var raw in values)
        {
            var parts = raw.Split(new[] { ' ', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && TryNumber(parts[0], out var x) && TryNumber(parts[1], out var y))
                points.Add(new SoundCurvePoint(x, y));
            else if (parts.Length == 1 && TryNumber(parts[0], out var constant))
                points.Add(new SoundCurvePoint(0.0, constant));
        }
        return points;
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
