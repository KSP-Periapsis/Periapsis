// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Concurrent;
using Periapsis.Data.Texture;

namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 629 (phase 3 of plan 623): the one place a head asks where a part's picture files are, for the stock folders and for any other folder under <c>GameData</c>. The model path is
/// <see cref="PartModelPathResolver"/> (a <c>model</c> key, a <c>MODEL { model }</c> block or a legacy <c>mesh</c>); a model's texture name is looked for, in order:
/// <list type="number">
/// <item>beside the model, through the part's <c>texture = old, new</c> overrides first (<see cref="PartTextureMap.Resolve"/>, docs/03 section 3: the extension is advisory);</item>
/// <item>as a <c>GameData</c>-rooted URL (<c>Mod/Folder/name</c>, any of the picture extensions, the case of the path ignored), which is how a pack's models and configs name a texture kept in a shared folder;</item>
/// <item>by its stem alone, over every picture file of <c>GameData</c>: a file in the same top-level folder as the model first, else the one file of that name when there is exactly one [H] (two
/// different files of one name in different folders are ambiguous and stay unresolved rather than guessed).</item>
/// </list>
/// The picture extensions are <c>.dds .png .tga .jpg .jpeg .mbm</c> (the first four through <see cref="TextureResolver"/> beside the model; all of them through the index). The index of a
/// <c>GameData</c> folder is built the first time a texture is not found beside its model, and kept for the process.
/// </summary>
public static class PartAssetResolver
{
    /// <summary>The picture extensions the index holds, in the order a URL without an extension tries them.</summary>
    public static readonly string[] PictureExtensions = [".dds", ".png", ".tga", ".jpg", ".jpeg", ".mbm"];

    private static readonly ConcurrentDictionary<string, GameDataPictureIndex> Indices = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The <c>GameData</c> folder a path sits under (the nearest ancestor named <c>GameData</c>), or null.</summary>
    public static string? GameDataRootOf(string path)
    {
        var dir = Path.GetFullPath(path);
        while (!string.IsNullOrEmpty(dir))
        {
            if (string.Equals(Path.GetFileName(dir), "GameData", StringComparison.OrdinalIgnoreCase))
                return dir;
            dir = Path.GetDirectoryName(dir) ?? "";
        }
        return null;
    }

    /// <summary>Forgets the kept indices (a test, or an install that changed on disk).</summary>
    public static void Reset() => Indices.Clear();

    /// <summary>The picture index of a <c>GameData</c> folder (built on first use).</summary>
    public static GameDataPictureIndex IndexOf(string gameData) => Indices.GetOrAdd(Path.GetFullPath(gameData), root => new GameDataPictureIndex(root));

    /// <summary>
    /// Resolves a model's texture reference by the rules in the type remarks. <paramref name="modelDirectory"/> is the folder the model sits in (its <c>GameData</c> is found by walking up; a model outside any
    /// <c>GameData</c> only gets the first rule).
    /// </summary>
    public static TextureResolveResult ResolveTexture(string modelDirectory, string reference, IReadOnlyDictionary<string, string>? map)
    {
        var beside = PartTextureMap.Resolve(modelDirectory, reference, map);
        if (beside.Success || string.IsNullOrWhiteSpace(reference) || GameDataRootOf(modelDirectory) is not { } gameData)
            return beside;
        // The stock folders keep the beside-the-model rule alone: their results do not change with a mod installed, and a texture they leave unresolved stays so.
        var top = TopFolderOf(gameData, modelDirectory);
        if (string.Equals(top, "Squad", StringComparison.OrdinalIgnoreCase) || string.Equals(top, "SquadExpansion", StringComparison.OrdinalIgnoreCase))
            return beside;
        var index = IndexOf(gameData);
        var normalised = reference.Replace('\\', '/').Trim();

        // A replacement the part names that is not beside the model: its path is a GameData URL.
        if (map is { Count: > 0 } && map.TryGetValue(Path.GetFileNameWithoutExtension(normalised), out var replacement)
            && Path.GetRelativePath(gameData, replacement).Replace('\\', '/') is { } rel && !rel.StartsWith("..", StringComparison.Ordinal)
            && index.FindByUrl(rel) is { } replaced)
            return TextureResolveResult.ExtensionSubstituted(reference, replaced, Path.GetExtension(replaced));

        if (index.FindByUrl(normalised) is { } byUrl)
            return TextureResolveResult.ExtensionSubstituted(reference, byUrl, Path.GetExtension(byUrl));
        var stem = Path.GetFileNameWithoutExtension(normalised);
        if (stem.Length > 0 && index.FindByStem(stem, top) is { } byStem)
            return TextureResolveResult.ExtensionSubstituted(reference, byStem, Path.GetExtension(byStem));
        return beside;
    }

    private static string? TopFolderOf(string gameData, string path)
    {
        var rel = Path.GetRelativePath(gameData, path).Replace('\\', '/');
        if (rel.StartsWith("..", StringComparison.Ordinal))
            return null;
        var slash = rel.IndexOf('/');
        return slash > 0 ? rel[..slash] : rel;
    }
}

/// <summary>Every picture file under one <c>GameData</c>: by URL (the path below <c>GameData</c>, no extension, case ignored) and by stem (see <see cref="PartAssetResolver"/>).</summary>
public sealed class GameDataPictureIndex
{
    private readonly Dictionary<string, string> _byUrl = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _byStem = new(StringComparer.OrdinalIgnoreCase);

    internal GameDataPictureIndex(string gameData)
    {
        GameData = gameData;
        if (!Directory.Exists(gameData))
            return;
        var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < PartAssetResolver.PictureExtensions.Length; i++)
            rank[PartAssetResolver.PictureExtensions[i]] = i;
        var files = Directory.EnumerateFiles(gameData, "*", SearchOption.AllDirectories)
            .Where(f => rank.ContainsKey(Path.GetExtension(f)))
            .OrderBy(f => rank[Path.GetExtension(f)])
            .ThenBy(f => f, StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            var rel = Path.GetRelativePath(gameData, file).Replace('\\', '/');
            var url = rel[..^Path.GetExtension(rel).Length];
            _byUrl.TryAdd(url, file); // the first extension in rank order wins
            var stem = Path.GetFileNameWithoutExtension(file);
            if (!_byStem.TryGetValue(stem, out var list))
                _byStem[stem] = list = new List<string>();
            list.Add(file);
            Count++;
        }
    }

    /// <summary>The folder indexed.</summary>
    public string GameData { get; }

    /// <summary>The number of picture files indexed.</summary>
    public int Count { get; }

    /// <summary>The file for a <c>GameData</c>-rooted URL (an extension on it is ignored), or null.</summary>
    public string? FindByUrl(string url)
    {
        var u = url.Replace('\\', '/').Trim().TrimStart('/');
        if (_byUrl.TryGetValue(u, out var found))
            return found;
        var ext = Path.GetExtension(u);
        return ext.Length > 0 && _byUrl.TryGetValue(u[..^ext.Length], out found) ? found : null;
    }

    /// <summary>The file called <paramref name="stem"/>: one in <paramref name="preferredTopFolder"/> first (the first by path), else the only one in <c>GameData</c> (several files of the name in several top folders: none).</summary>
    public string? FindByStem(string stem, string? preferredTopFolder)
    {
        if (!_byStem.TryGetValue(stem, out var list))
            return null;
        if (preferredTopFolder is not null)
        {
            var prefix = Path.GetFullPath(Path.Combine(GameData, preferredTopFolder)) + Path.DirectorySeparatorChar;
            var inFolder = list.FirstOrDefault(f => f.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            if (inFolder is not null)
                return inFolder;
        }
        var distinctFiles = list.Select(f => Path.ChangeExtension(f, null)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        return distinctFiles == 1 ? list[0] : null;
    }
}
