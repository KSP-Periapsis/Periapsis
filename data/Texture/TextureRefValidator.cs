// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;

namespace Periapsis.Data.Texture;

/// <summary>
/// Corpus walk for texture reference resolution (docs/03 §3, docs/13 tex-ref module).
/// </summary>
public static class TextureRefValidator
{
    public const int DefaultUnresolvedListLimit = 20;

    public static TextureRefReport Validate(
        string installRoot,
        string gameData,
        int unresolvedListLimit = DefaultUnresolvedListLimit)
    {
        Guard.ThrowIfNullOrEmpty(installRoot);
        Guard.ThrowIfNullOrEmpty(gameData);

        var muFiles = Directory.EnumerateFiles(gameData, "*.mu", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var report = new TextureRefReport
        {
            MuFileCount = muFiles.Count,
        };

        // Ambiguity: distinct (directory, stem) → candidate extensions present on disk.
        var stemCandidates = new Dictionary<(string Dir, string Stem), HashSet<string>>(
            new DirStemComparer());

        foreach (var muPath in muFiles)
        {
            var relMu = Rel(installRoot, muPath);
            var modelDir = Path.GetDirectoryName(muPath) ?? gameData;

            MuTextureTableResult table;
            try
            {
                table = MuTextureTableReader.ReadFile(muPath);
            }
            catch (Exception ex)
            {
                report.MuExtractFailures++;
                report.ExtractFailureSamples.Add($"{relMu}: exception: {ex.Message}");
                continue;
            }

            if (!table.Success)
            {
                report.MuExtractFailures++;
                if (report.ExtractFailureSamples.Count < unresolvedListLimit)
                    report.ExtractFailureSamples.Add($"{relMu}: {table.Error ?? "extract failed"}");
                continue;
            }

            report.MuFilesWithTable++;
            if (table.Method == "eof-scan")
                report.MuFilesViaEofScan++;
            else if (table.Method == "file-level")
                report.MuFilesViaFileLevel++;
            else if (table.Method is "no-table" or "empty")
                report.MuFilesWithNoTable++;

            foreach (var entry in table.Entries)
            {
                report.TotalReferences++;
                var result = TextureResolver.Resolve(modelDir, entry.FileName);

                // Track candidates for the stem under the model directory (and subdir if any).
                RecordStemCandidates(stemCandidates, modelDir, entry.FileName);

                switch (result.Kind)
                {
                    case TextureResolveKind.Literal:
                        report.ResolvedLiteral++;
                        break;
                    case TextureResolveKind.ExtensionSubstituted:
                        report.ResolvedExtensionSubstituted++;
                        var fromExt = Path.GetExtension(entry.FileName);
                        var toExt = result.SubstitutedExtension ?? "";
                        var key = $"{fromExt.ToLowerInvariant()} → {toExt.ToLowerInvariant()}";
                        report.SubstitutionCounts.TryGetValue(key, out var n);
                        report.SubstitutionCounts[key] = n + 1;
                        break;
                    default:
                        report.Unresolved++;
                        if (report.UnresolvedSamples.Count < unresolvedListLimit)
                        {
                            report.UnresolvedSamples.Add(
                                $"{relMu}: ref=\"{entry.FileName}\"");
                        }

                        break;
                }
            }
        }

        foreach (var kv in stemCandidates)
        {
            if (kv.Value.Count > 1)
            {
                report.AmbiguousStems.Add(new AmbiguousStem(
                    Rel(installRoot, kv.Key.Dir),
                    kv.Key.Stem,
                    kv.Value.OrderBy(e => e, StringComparer.OrdinalIgnoreCase).ToList()));
            }
        }

        return report;
    }

    private static void RecordStemCandidates(
        Dictionary<(string Dir, string Stem), HashSet<string>> map,
        string modelDir,
        string reference)
    {
        var normalised = reference.Replace('\\', '/');
        var fileName = Path.GetFileName(normalised);
        var relativeDir = Path.GetDirectoryName(normalised.Replace('/', Path.DirectorySeparatorChar));
        var searchDir = string.IsNullOrEmpty(relativeDir)
            ? modelDir
            : Path.Combine(modelDir, relativeDir);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (string.IsNullOrEmpty(stem) || !Directory.Exists(searchDir))
            return;

        var key = (Path.GetFullPath(searchDir), stem);
        if (!map.TryGetValue(key, out var set))
        {
            set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            map[key] = set;
            foreach (var ext in TextureResolver.FallbackExtensions)
            {
                if (File.Exists(Path.Combine(searchDir, stem + ext)))
                    set.Add(ext);
            }
        }
    }

    private static string Rel(string root, string path)
    {
        var full = Path.GetFullPath(path);
        var fullRoot = Path.GetFullPath(root)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            return full[fullRoot.Length..].Replace('\\', '/');
        return full.Replace('\\', '/');
    }

    private sealed class DirStemComparer : IEqualityComparer<(string Dir, string Stem)>
    {
        public bool Equals((string Dir, string Stem) x, (string Dir, string Stem) y) =>
            StringComparer.OrdinalIgnoreCase.Equals(x.Dir, y.Dir)
            && StringComparer.OrdinalIgnoreCase.Equals(x.Stem, y.Stem);

        public int GetHashCode((string Dir, string Stem) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Dir),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Stem));
    }
}

public sealed class TextureRefReport
{
    public int MuFileCount { get; set; }
    public int MuFilesWithTable { get; set; }
    public int MuFilesViaFileLevel { get; set; }
    public int MuFilesViaEofScan { get; set; }
    /// <summary>Files with a valid header but no tag-12 texture table (0 references).</summary>
    public int MuFilesWithNoTable { get; set; }
    public int MuExtractFailures { get; set; }
    public int TotalReferences { get; set; }
    public int ResolvedLiteral { get; set; }
    public int ResolvedExtensionSubstituted { get; set; }
    public int Unresolved { get; set; }
    public Dictionary<string, int> SubstitutionCounts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> UnresolvedSamples { get; } = new();
    public List<string> ExtractFailureSamples { get; } = new();
    public List<AmbiguousStem> AmbiguousStems { get; } = new();

    public int ResolvedTotal => ResolvedLiteral + ResolvedExtensionSubstituted;

    /// <summary>Pass when every found reference resolves and every .mu yielded a table.</summary>
    public bool IsPass => Unresolved == 0 && MuExtractFailures == 0;
}

public sealed record AmbiguousStem(string Directory, string Stem, IReadOnlyList<string> Extensions);
