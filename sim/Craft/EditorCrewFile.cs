// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;
using Periapsis.Data.Scene;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 1270: the crew the player chose in a building, kept beside the building's autosave (<c>autosave-VAB.crew</c>) so it survives a restart of the game.
/// The craft file does not hold a crew (the original keeps none there either); this file is written with the autosave and read back with it, so the seats
/// (by part index in the autosave's draft) always belong to that craft. One line per crewed part: <c>part3=Name,(empty),(default)</c>.
/// </summary>
public static class EditorCrewFile
{
    /// <summary>The crew file of a building: the autosave's path with the extension <c>.crew</c>.</summary>
    public static string PathFor(string editorDirectory, EditorFacility facility) =>
        Path.ChangeExtension(EditorCraftFiles.AutosavePath(editorDirectory, facility), ".crew");

    /// <summary>The manifest as the file's text.</summary>
    public static string ToText(IReadOnlyDictionary<int, IReadOnlyList<string>> manifest)
    {
        var sb = new StringBuilder();
        foreach (var pair in manifest.OrderBy(p => p.Key))
            sb.Append("part").Append(pair.Key.ToString(CultureInfo.InvariantCulture)).Append('=').AppendLine(string.Join(",", pair.Value));
        return sb.ToString();
    }

    /// <summary>The manifest in the file's text; null when it holds no usable line.</summary>
    public static IReadOnlyDictionary<int, IReadOnlyList<string>>? FromText(string text)
    {
        var manifest = new Dictionary<int, IReadOnlyList<string>>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 4 || !line.StartsWith("part", StringComparison.Ordinal)
                || !int.TryParse(line.AsSpan(4, eq - 4), NumberStyles.None, CultureInfo.InvariantCulture, out var index))
                continue;
            manifest[index] = line[(eq + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
        }
        return manifest.Count == 0 ? null : manifest;
    }

    /// <summary>
    /// Writes the building's file, or deletes it when there is nothing to keep: <paramref name="manifest"/> null (every seat is the default fill) and no saved identity.
    /// <paramref name="savedPath"/> and <paramref name="savedName"/> are the file the craft on the floor was loaded from or last saved as, and the name it was saved under: a Save
    /// after a restart then writes over that file without the overwrite question.
    /// </summary>
    public static void Write(string editorDirectory, EditorFacility facility, IReadOnlyDictionary<int, IReadOnlyList<string>>? manifest, string? savedPath = null, string? savedName = null)
    {
        var path = PathFor(editorDirectory, facility);
        var hasManifest = manifest is { Count: > 0 };
        if (!hasManifest && string.IsNullOrEmpty(savedPath))
        {
            if (File.Exists(path))
                File.Delete(path);
            return;
        }
        Directory.CreateDirectory(editorDirectory);
        var text = hasManifest ? ToText(manifest!) : "";
        if (!string.IsNullOrEmpty(savedPath))
            text += "savedPath=" + savedPath + "\nsavedName=" + (savedName ?? "") + "\n";
        File.WriteAllText(path, text);
    }

    /// <summary>The saved identity in the building's file: the path and the name, or null when none was kept.</summary>
    public static (string Path, string Name)? ReadSaved(string editorDirectory, EditorFacility facility)
    {
        var file = PathFor(editorDirectory, facility);
        if (!File.Exists(file))
            return null;
        string? path = null, name = null;
        foreach (var raw in File.ReadAllText(file).Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("savedPath=", StringComparison.Ordinal))
                path = line["savedPath=".Length..];
            else if (line.StartsWith("savedName=", StringComparison.Ordinal))
                name = line["savedName=".Length..];
        }
        return string.IsNullOrEmpty(path) ? null : (path, name ?? "");
    }

    /// <summary>Reads the building's crew file; null when there is none or it holds nothing.</summary>
    public static IReadOnlyDictionary<int, IReadOnlyList<string>>? Read(string editorDirectory, EditorFacility facility)
    {
        var path = PathFor(editorDirectory, facility);
        return File.Exists(path) ? FromText(File.ReadAllText(path)) : null;
    }
}
