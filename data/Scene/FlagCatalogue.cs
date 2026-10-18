// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>One flag image the picker offers: its url (what saves and crafts store), a display name and the file it is read from.</summary>
public sealed record FlagEntry(string Url, string DisplayName, string FilePath, bool IsUser);

/// <summary>
/// The flag images (plan 350, docs/31). A flag is named by a url relative to <c>GameData</c> without the file extension (<c>Squad/Flags/default</c>),
/// the form the save's <c>flag</c>, the craft's <c>missionFlag</c> and a part's <c>flag</c> use. The catalogue lists the images of the
/// folders named <c>Flags</c> directly under each <c>GameData/&lt;mod&gt;</c> (what the original's flag browser lists) and the images of a
/// project-owned user folder (urls <see cref="UserPrefix"/> + file name), and resolves any url, listed or not (a save can name a flag
/// under <c>Agencies</c> or <c>FlagsAgency</c>), to a file. Files are read at run time by the head; nothing is copied.
/// </summary>
public sealed class FlagCatalogue
{
    /// <summary>The flag a new game and a new craft start with (the install's stock default).</summary>
    public const string DefaultUrl = "Squad/Flags/default";

    /// <summary>Urls that start with this name an image of the user folder.</summary>
    public const string UserPrefix = "User/";

    /// <summary>Image extensions a flag file may have, in the order they are tried.</summary>
    public static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".tga", ".dds" };

    private readonly string? _gameData;
    private readonly string? _userFolder;

    private FlagCatalogue(string? gameData, string? userFolder, IReadOnlyList<FlagEntry> entries)
    {
        _gameData = gameData;
        _userFolder = userFolder;
        Entries = entries;
    }

    /// <summary>The listed flags: <see cref="DefaultUrl"/> first, then the install's by url, then the user's by name.</summary>
    public IReadOnlyList<FlagEntry> Entries { get; }

    /// <summary>The folder user flags are read from (may not exist), or null.</summary>
    public string? UserFolder => _userFolder;

    /// <summary>Lists the flags of <paramref name="gameDataDirectory"/> and <paramref name="userFolder"/> (either may be null or missing).</summary>
    public static FlagCatalogue Scan(string? gameDataDirectory, string? userFolder)
    {
        var entries = new List<FlagEntry>();
        if (!string.IsNullOrEmpty(gameDataDirectory) && Directory.Exists(gameDataDirectory))
        {
            foreach (var mod in Directory.EnumerateDirectories(gameDataDirectory!).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                foreach (var flags in Directory.EnumerateDirectories(mod))
                {
                    if (!string.Equals(Path.GetFileName(flags), "Flags", StringComparison.OrdinalIgnoreCase))
                        continue;
                    foreach (var file in ImagesIn(flags))
                    {
                        var url = string.Join("/", Path.GetFileName(mod), Path.GetFileName(flags), Path.GetFileNameWithoutExtension(file));
                        entries.Add(new FlagEntry(url, Path.GetFileNameWithoutExtension(file), file, false));
                    }
                }
            }
        }
        entries.Sort((a, b) => string.Compare(a.Url, b.Url, StringComparison.OrdinalIgnoreCase));
        var defaultAt = entries.FindIndex(e => string.Equals(e.Url, DefaultUrl, StringComparison.OrdinalIgnoreCase));
        if (defaultAt > 0)
        {
            var first = entries[defaultAt];
            entries.RemoveAt(defaultAt);
            entries.Insert(0, first);
        }
        if (!string.IsNullOrEmpty(userFolder) && Directory.Exists(userFolder))
        {
            foreach (var file in ImagesIn(userFolder!).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                entries.Add(new FlagEntry(UserPrefix + Path.GetFileNameWithoutExtension(file), Path.GetFileNameWithoutExtension(file), file, true));
        }
        return new FlagCatalogue(gameDataDirectory, userFolder, entries);
    }

    private static IEnumerable<string> ImagesIn(string folder)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(folder).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            if (Array.IndexOf(Extensions, Path.GetExtension(file).ToLowerInvariant()) >= 0 && seen.Add(Path.GetFileNameWithoutExtension(file)))
                yield return file;
        }
    }

    /// <summary>The file a flag url names, or null when the url is empty, unsafe or names no file.</summary>
    public string? Resolve(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;
        var clean = url!.Trim().Replace('\\', '/');
        if (clean.StartsWith("/", StringComparison.Ordinal)
            || clean.Split('/').Any(s => s.Length == 0 || s == ".." || s == "." || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            return null;
        string? root;
        if (clean.StartsWith(UserPrefix, StringComparison.OrdinalIgnoreCase))
        {
            root = _userFolder;
            clean = clean.Substring(UserPrefix.Length);
            if (clean.Contains('/'))
                return null;
        }
        else
        {
            root = _gameData;
        }
        if (string.IsNullOrEmpty(root))
            return null;
        foreach (var ext in Extensions)
        {
            var path = Path.Combine(root!, clean.Replace('/', Path.DirectorySeparatorChar) + ext);
            if (File.Exists(path))
                return path;
        }
        return null;
    }

    /// <summary>The url to draw for <paramref name="url"/>: itself when it resolves, else <see cref="DefaultUrl"/> (a user flag that was deleted falls back).</summary>
    public string UrlOrDefault(string? url) => Resolve(url) is not null ? url!.Trim() : DefaultUrl;
}
