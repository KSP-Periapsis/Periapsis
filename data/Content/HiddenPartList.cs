// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>
/// Plan 1452: the parts one game hides from its editor (the file <c>hidden-parts.txt</c> beside the game's <c>mods.txt</c>, one part name per line; blank lines and <c>#</c> lines are ignored). The list
/// only keeps a part out of the part catalogue of the vehicle and plane editors: a craft that already has the part still loads and flies, and another game is not affected.
/// </summary>
public static class HiddenPartList
{
    /// <summary>The file's name in the game's folder.</summary>
    public const string FileName = "hidden-parts.txt";

    /// <summary>The names in <paramref name="text"/> (compared exactly: a part name is matched byte for byte).</summary>
    public static HashSet<string> Parse(string text) =>
        new(text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#'), StringComparer.Ordinal);

    /// <summary>The text of a list, sorted, one name per line.</summary>
    public static string ToText(IEnumerable<string> names) =>
        string.Concat(names.Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).Select(n => n + "\n"));

    /// <summary>The game's hidden parts, empty when it has no list.</summary>
    public static HashSet<string> Read(string gameDirectory)
    {
        var path = Path.Combine(gameDirectory, FileName);
        try
        {
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : new HashSet<string>(StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }
    }

    /// <summary>Writes the list (an empty list removes the file).</summary>
    public static void Write(string gameDirectory, IReadOnlyCollection<string> names)
    {
        var path = Path.Combine(gameDirectory, FileName);
        if (names.Count == 0)
        {
            if (File.Exists(path))
                File.Delete(path);
            return;
        }
        Directory.CreateDirectory(gameDirectory);
        var temp = path + ".tmp";
        File.WriteAllText(temp, ToText(names));
        File.Move(temp, path, overwrite: true);
    }
}
