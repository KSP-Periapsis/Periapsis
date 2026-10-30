// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Concurrent;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Data.Tests;

namespace Periapsis.Testing;

/// <summary>
/// Plan 759: the loads of the reference install that hundreds of install-tier tests repeated, done once per test run
/// and shared. Everything returned is read-only by convention: a test that wants to change a catalogue builds its own
/// from text. A path outside the install (a test's own temp folder) is never cached, so a test that writes configs and
/// loads them gets what it wrote.
/// </summary>
public static class InstallCache
{
    private static readonly ConcurrentDictionary<string, Lazy<(PartCatalogue Catalogue, IReadOnlyList<PartCatalogueFileError> Errors)>> Parts = new();
    private static readonly ConcurrentDictionary<string, Lazy<BodyCatalogue>> Bodies_ = new();
    private static readonly ConcurrentDictionary<string, Lazy<string>> BodyText = new();

    /// <summary><see cref="PartCatalogue.FromDirectory"/>, loaded once per run when <paramref name="directory"/> is inside the install.</summary>
    public static (PartCatalogue Catalogue, IReadOnlyList<PartCatalogueFileError> Errors) PartCatalogueFrom(
        string directory, SearchOption searchOption = SearchOption.AllDirectories)
    {
        if (!InsideInstall(directory))
            return PartCatalogue.FromDirectory(directory, searchOption);
        var key = Path.GetFullPath(directory) + "|" + searchOption;
        return Parts.GetOrAdd(key, _ => new(() => PartCatalogue.FromDirectory(directory, searchOption))).Value;
    }

    /// <summary><see cref="BodyCatalogue.BuildFromInstall"/>, built once per run per data directory.</summary>
    public static BodyCatalogue BodiesFromInstall(string kspDataDirectory) =>
        Bodies_.GetOrAdd(Path.GetFullPath(kspDataDirectory), _ => new(() => BodyCatalogue.BuildFromInstall(kspDataDirectory))).Value;

    /// <summary>The stock body config text generated from the install, once per run per data directory.</summary>
    public static string StockBodiesText(string kspDataDirectory) =>
        BodyText.GetOrAdd(Path.GetFullPath(kspDataDirectory),
            _ => new(() => StockBodyConfigGenerator.Generate(BodiesFromInstall(kspDataDirectory), kspDataDirectory))).Value;

    private static readonly ConcurrentDictionary<string, Lazy<(Periapsis.Data.Model.ModelExtract? Extract, System.Runtime.ExceptionServices.ExceptionDispatchInfo? Error)>> Mu = new();

    /// <summary>
    /// <see cref="Periapsis.Data.Model.MuMeshExtractor.ExtractFile"/>, parsed once per run for a file inside the install (a sweep of all 702 models was repeated by about 40 tests). The extract is read-only;
    /// a failure is kept and thrown again. A path outside the install (a test's own temp file) is read fresh.
    /// </summary>
    public static Periapsis.Data.Model.ModelExtract MuExtract(string path)
    {
        if (!InsideInstall(path))
            return Periapsis.Data.Model.MuMeshExtractor.ExtractFile(path);
        var entry = Mu.GetOrAdd(Path.GetFullPath(path), p => new(() =>
        {
            try { return (Periapsis.Data.Model.MuMeshExtractor.ExtractFile(p), null); }
            catch (Exception ex) { return (null, System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex)); }
        })).Value;
        entry.Error?.Throw();
        return entry.Extract!;
    }

    private static bool InsideInstall(string path)
    {
        var full = Path.GetFullPath(path);
        foreach (var root in new[] { KspCorpus.InstallRoot, KspCorpus.RealInstallRoot })
        {
            if (root == null)
                continue;
            var r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (full.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(full, r, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
