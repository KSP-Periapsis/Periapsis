// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Data.Content;

/// <summary>
/// Plan 1449: the mods (top-level <c>GameData</c> folders) a game uses. The stock folders (<c>Squad</c>, <c>SquadExpansion</c>) are always on and never listed; a file that sits
/// directly in <c>GameData</c> (a patcher DLL) is always on too. A set is an explicit list of mod folder names, compared ignoring case; "everything installed" is <see cref="AllOf"/>.
/// </summary>
public sealed class ModSet : IEquatable<ModSet>
{
    /// <summary>The file a game keeps its list in, beside <c>game.json</c>.</summary>
    public const string FileName = "mods.txt";

    private readonly SortedSet<string> _folders;

    /// <summary>A set holding <paramref name="folders"/>; stock folder names and blanks are dropped.</summary>
    public ModSet(IEnumerable<string> folders)
    {
        _folders = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in folders)
            if (!string.IsNullOrWhiteSpace(f) && !ModFolderReport.IsStockFolder(f.Trim()))
                _folders.Add(f.Trim());
    }

    /// <summary>The enabled mod folders, in name order (never a stock folder).</summary>
    public IReadOnlyCollection<string> Folders => _folders;

    /// <summary>The set of every mod folder in <paramref name="installed"/>.</summary>
    public static ModSet AllOf(IEnumerable<string> installed) => new(installed);

    /// <summary>The set with no mod folder ticked (the stock folders are always read anyway).</summary>
    public static ModSet NoneOf => new(Array.Empty<string>());

    /// <summary>The mod folders installed in <paramref name="gameData"/> (directories other than the stock ones), in name order.</summary>
    public static IReadOnlyList<string> InstalledFolders(string gameData) =>
        ConfigDatabase.TopFolders(gameData).Where(f => !ModFolderReport.IsStockFolder(f)).ToList();

    /// <summary>True when the folder <paramref name="topFolder"/> of <c>GameData</c> is read: a stock folder, or an enabled mod.</summary>
    public bool Includes(string topFolder) => ModFolderReport.IsStockFolder(topFolder) || _folders.Contains(topFolder);

    /// <summary>True when a path relative to <c>GameData</c> ('/'-separated) is read: files directly in <c>GameData</c> are, others by their top folder.</summary>
    public bool IncludesPath(string relativePath)
    {
        var i = relativePath.IndexOf('/');
        return i < 0 || Includes(relativePath[..i]);
    }

    /// <summary>The list as the game stores it: one folder per line.</summary>
    public string ToText()
    {
        var sb = new StringBuilder();
        foreach (var f in _folders)
            sb.Append(f).Append('\n');
        return sb.ToString();
    }

    /// <summary>Reads <see cref="ToText"/>'s output (blank lines and <c>#</c> lines are ignored).</summary>
    public static ModSet Parse(string text) =>
        new(text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#'));

    /// <summary>The game's list from <c>mods.txt</c> in <paramref name="gameDirectory"/>, or null when the game has none (an older game: every installed mod).</summary>
    public static ModSet? Read(string gameDirectory)
    {
        var path = Path.Combine(gameDirectory, FileName);
        try
        {
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Writes the list to <c>mods.txt</c> in <paramref name="gameDirectory"/>.</summary>
    public void Write(string gameDirectory)
    {
        Directory.CreateDirectory(gameDirectory);
        var path = Path.Combine(gameDirectory, FileName);
        var temp = path + ".tmp";
        File.WriteAllText(temp, ToText());
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>The comma-joined form used on the command line (<c>-mods</c>); empty for no mods.</summary>
    public string ToArgument() => string.Join(",", _folders);

    /// <summary>Reads <see cref="ToArgument"/>'s output.</summary>
    public static ModSet ParseArgument(string text) => new(text.Split(',', StringSplitOptions.RemoveEmptyEntries));

    public bool Equals(ModSet? other) => other is not null && _folders.SetEquals(other._folders);

    public override bool Equals(object? obj) => Equals(obj as ModSet);

    public override int GetHashCode()
    {
        var h = 17;
        foreach (var f in _folders)
            h = h * 31 + StringComparer.OrdinalIgnoreCase.GetHashCode(f);
        return h;
    }

    public override string ToString() => _folders.Count == 0 ? "(no mods)" : string.Join(", ", _folders);
}

/// <summary>
/// The mod set this process has loaded (plan 1449). The data of a boot (config database, catalogues) is built once per process, so a different set takes a restart; null means
/// every installed mod (the default, and what a game with no list gets).
/// </summary>
public static class ModSelection
{
    /// <summary>The set the config database is read with; null reads every folder.</summary>
    public static ModSet? Loaded { get; set; }

    /// <summary>
    /// Plan 2008: the loaded set's folders in load order (the resolver's order restricted to the loaded set; empty until a boot sets it). The native host
    /// loads the mods in this order.
    /// </summary>
    public static IReadOnlyList<string> LoadOrder { get; set; } = Array.Empty<string>();

    /// <summary>Plan 2008: the order the player saved on the mods page (null: never placed); what the native host's resolver starts from.</summary>
    public static IReadOnlyList<string>? SavedOrder { get; set; }

    /// <summary>The loaded set as an explicit list for <paramref name="installed"/> (all of them when none was chosen).</summary>
    public static ModSet LoadedOf(IEnumerable<string> installed) => Loaded ?? ModSet.AllOf(installed);
}

/// <summary>What differs between the mods a saved game wants and what is installed and loaded (plan 1449). Folders are compared ignoring case.</summary>
public sealed record ModSetDiff(IReadOnlyList<string> Missing, IReadOnlyList<string> Disabled, IReadOnlyList<string> NotInSave)
{
    /// <summary>Enabled in the save but not installed: its parts are gone, whatever the player does.</summary>
    public bool HasMissing => Missing.Count > 0;

    /// <summary>The loaded set is not the save's set (a restart would load the save's): a mod the save wants that is installed but not loaded, or one loaded that the save does not list.</summary>
    public bool NeedsRestart => Disabled.Count > 0 || NotInSave.Count > 0;

    /// <summary>True when there is nothing to tell the player.</summary>
    public bool IsEmpty => !HasMissing && !NeedsRestart;

    /// <summary>
    /// Compares a game's list with the installed mod folders and the loaded set. <paramref name="saved"/> null (a game with no list) wants whatever is loaded: nothing differs.
    /// <c>Missing</c>: in the save, not installed. <c>Disabled</c>: in the save, installed, not loaded. <c>NotInSave</c>: loaded, not in the save.
    /// </summary>
    public static ModSetDiff Compare(ModSet? saved, IReadOnlyCollection<string> installed, ModSet loaded)
    {
        if (saved is null)
            return new ModSetDiff(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());
        var inst = new HashSet<string>(installed, StringComparer.OrdinalIgnoreCase);
        var missing = saved.Folders.Where(f => !inst.Contains(f)).ToList();
        var disabled = saved.Folders.Where(f => inst.Contains(f) && !loaded.Includes(f)).ToList();
        var notInSave = loaded.Folders.Where(f => !saved.Includes(f)).ToList();
        return new ModSetDiff(missing, disabled, notInSave);
    }
}
