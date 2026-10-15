// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// The settings one presentation head keeps for itself (plan 273): a flat map of string keys to string values under the head's name
/// (<see cref="GodotGraphicsSettings.HeadName"/>) in the shared settings file. What a value means is that head's business, so the file stays readable
/// by every head and a head only ever reads and writes its own section. A key this build does not know is carried across a save untouched.
/// </summary>
/// <remarks>
/// The split in <see cref="GameSettingsFile"/>: <b>shared</b> categories mean the same in every head (<see cref="GameSettingsFile.Controls"/>,
/// <see cref="GameSettingsFile.Ui"/>'s scale and tool, and the install path in the content-root file); <b>head-specific</b> ones do not, so they live here
/// or, for the Unity head, in the long-standing <see cref="GameSettingsFile.Graphics"/> category (its resolution and quality indices mean Unity things).
/// </remarks>
public sealed class HeadSettings
{
    private readonly Dictionary<string, string> _values;

    /// <summary>No values.</summary>
    public static HeadSettings Empty { get; } = new();

    public HeadSettings()
        : this(null)
    {
    }

    private HeadSettings(Dictionary<string, string>? values) =>
        _values = values ?? new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>A copy of <paramref name="values"/>; null, empty and whitespace-only keys are dropped.</summary>
    public static HeadSettings FromValues(IReadOnlyDictionary<string, string>? values)
    {
        if (values is null || values.Count == 0)
            return Empty;
        var copy = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in values)
        {
            if (!string.IsNullOrWhiteSpace(pair.Key) && pair.Value is not null)
                copy[pair.Key.Trim()] = pair.Value;
        }
        return copy.Count == 0 ? Empty : new HeadSettings(copy);
    }

    /// <summary>The values as a read-only map.</summary>
    public IReadOnlyDictionary<string, string> Values => _values;

    /// <summary>The value of a key, or null.</summary>
    public string? Get(string key) => _values.TryGetValue(key, out var value) ? value : null;

    /// <summary>A copy with one key set. The original is unchanged.</summary>
    public HeadSettings With(string key, string value)
    {
        Guard.ThrowIfNullOrWhiteSpace(key);
        Guard.ThrowIfNull(value);
        var copy = new Dictionary<string, string>(_values, StringComparer.Ordinal) { [key.Trim()] = value };
        return new HeadSettings(copy);
    }
}
