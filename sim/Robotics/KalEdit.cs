// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Robotics;

/// <summary>
/// The edits the KAL window makes to a program (plan 459), pure and bounded: each returns a new program, or the same one when the edit is refused (a full track, a track that exists, an index out of range). The window
/// and the tests share them, so "values round trip" is checked on the model, not on drawn controls. A track settles its keys' tangents when it is made, so a key added or moved updates its neighbours' straight lines.
/// </summary>
public static class KalEdit
{
    /// <summary>Two key times closer than this are the same time (a key added there replaces the one that stands).</summary>
    public const double SameTime = 1e-6;

    /// <summary>The program with a track for <paramref name="field"/> of <paramref name="partId"/>, holding one key at time 0 of <paramref name="initial"/>. Refused when the track exists or the program is full.</summary>
    public static KalProgram AddTrack(KalProgram program, string partId, KalField field, double initial)
    {
        if (program.Tracks.Count >= KalConstants.MaxTracks || program.Tracks.Any(t => t.PartId == partId && t.Field == field))
            return program;
        var track = new KalTrack(partId, field, new[] { new KalKey(0.0, initial, Mode: KalConstants.DefaultTangents(field)) });
        return program.WithTracks(program.Tracks.Append(track));
    }

    /// <summary>The program without track <paramref name="index"/>.</summary>
    public static KalProgram RemoveTrack(KalProgram program, int index) =>
        index < 0 || index >= program.Tracks.Count ? program : program.WithTracks(program.Tracks.Where((_, i) => i != index));

    /// <summary>The program with a key frame in track <paramref name="trackIndex"/> at <paramref name="time"/> (not below 0). A key already there is replaced (it keeps its tangent mode); a full track refuses.</summary>
    public static KalProgram AddKey(KalProgram program, int trackIndex, double time, double value, KalTangents? mode = null)
    {
        if (trackIndex < 0 || trackIndex >= program.Tracks.Count)
            return program;
        var track = program.Tracks[trackIndex];
        time = System.Math.Max(0.0, time);
        var keys = track.Keys.ToList();
        var at = keys.FindIndex(k => System.Math.Abs(k.Time - time) < SameTime);
        if (at >= 0)
            keys[at] = keys[at] with { Time = time, Value = value, Mode = mode ?? keys[at].Mode };
        else if (keys.Count >= KalConstants.MaxKeysPerTrack)
            return program;
        else
            keys.Add(new KalKey(time, value, Mode: mode ?? KalConstants.DefaultTangents(track.Field)));
        return Replace(program, trackIndex, track.WithKeys(keys));
    }

    /// <summary>The program without key <paramref name="keyIndex"/> of track <paramref name="trackIndex"/>.</summary>
    public static KalProgram RemoveKey(KalProgram program, int trackIndex, int keyIndex)
    {
        if (trackIndex < 0 || trackIndex >= program.Tracks.Count || keyIndex < 0 || keyIndex >= program.Tracks[trackIndex].Keys.Count)
            return program;
        var track = program.Tracks[trackIndex];
        return Replace(program, trackIndex, track.WithKeys(track.Keys.Where((_, i) => i != keyIndex)));
    }

    /// <summary>The program with key <paramref name="keyIndex"/> of the track replaced by <paramref name="key"/> (its time not below 0). The keys are put in time order again; <paramref name="newIndex"/> is where the key ended up.</summary>
    public static KalProgram SetKey(KalProgram program, int trackIndex, int keyIndex, KalKey key, out int newIndex)
    {
        newIndex = keyIndex;
        if (trackIndex < 0 || trackIndex >= program.Tracks.Count || keyIndex < 0 || keyIndex >= program.Tracks[trackIndex].Keys.Count)
            return program;
        var track = program.Tracks[trackIndex];
        key = key with { Time = System.Math.Max(0.0, key.Time) };
        var keys = track.Keys.ToList();
        keys[keyIndex] = key;
        var next = track.WithKeys(keys);
        // Where the key stands now: the one at its time (its tangents may have been settled).
        newIndex = next.Keys.ToList().FindIndex(k => System.Math.Abs(k.Time - key.Time) < 1e-12 && System.Math.Abs(k.Value - key.Value) < 1e-12);
        return Replace(program, trackIndex, next);
    }

    /// <summary>The key with its tangent mode changed: <see cref="KalTangents.Free"/> keeps the tangents it has now.</summary>
    public static KalKey WithMode(KalKey key, KalTangents mode) => key with { Mode = mode };

    /// <summary>
    /// A key pasted into track <paramref name="trackIndex"/> at <paramref name="time"/>: the copy's value and tangent mode (a free key, whose tangents belong to its old neighbours, pastes as a straight-line key; a value
    /// outside the new track's range is the caller's to clamp).
    /// </summary>
    public static KalProgram PasteKey(KalProgram program, int trackIndex, KalKey copied, double time) =>
        AddKey(program, trackIndex, time, copied.Value, copied.Mode == KalTangents.Free ? KalTangents.Auto : copied.Mode);

    private static KalProgram Replace(KalProgram program, int index, KalTrack track) =>
        program.WithTracks(program.Tracks.Select((t, i) => i == index ? track : t));
}
