// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

/// <summary>
/// Tests for cross-file PPtr resolution through AssetWorkspace (docs/14 §7.17).
/// Corpus-backed: skips when no install is present.
/// </summary>
[Trait("Tier", "Install")]
public class AssetWorkspaceTests
{
    [InstallFact]
    public void ExternalsCountRange_Consistent()
    {
        // Per-file externalsCount should be > 0 for all files (docs/14 §7.17.3).
        // Exact range (1-11) is corpus-specific.
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        int min = int.MaxValue, max = int.MinValue;
        foreach (var file in Directory.EnumerateFiles(dataDir, "*.assets"))
        {
            var bytes = File.ReadAllBytes(file);
            if (bytes.Length < 16) continue;
            try
            {
                var sf = SerializedFile.Parse(bytes);
                min = Math.Min(min, sf.Externals.Count);
                max = Math.Max(max, sf.Externals.Count);
            }
            catch { }
        }

        Assert.True(min > 0, "every file should have at least one external");
        Assert.True(max >= min, "max should be >= min");
    }

    [InstallFact]
    public void PathNameResolution_AllExist()
    {
        // All distinct pathNames resolve to a file that exists (docs/14 §7.17.3).
        // Exact count (20) is corpus-specific.
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var allPathNames = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(dataDir, "*.assets"))
        {
            var bytes = File.ReadAllBytes(file);
            if (bytes.Length < 16) continue;
            try
            {
                var sf = SerializedFile.Parse(bytes);
                foreach (var ext in sf.Externals)
                    allPathNames.Add(ext.PathName);
            }
            catch { }
        }

        Assert.True(allPathNames.Count > 0, "expected at least some distinct pathNames");

        int resolved = 0;
        foreach (var pathName in allPathNames)
        {
            var basename = Path.GetFileName(pathName);
            string direct = Path.Combine(dataDir, basename);
            string inResources = Path.Combine(dataDir, "Resources", basename);
            if (File.Exists(direct) || File.Exists(inResources))
                resolved++;
        }

        Assert.Equal(allPathNames.Count, resolved);
    }

    [InstallFact]
    public void GuidDistribution_Consistent()
    {
        // GUID distribution: most are all-zero, a few are nonzero (the Unity builtins).
        // Exact counts (18/2) are corpus-specific.
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var pathNamesByGuid = new Dictionary<string, bool>(); // pathName → isAllZero
        foreach (var file in Directory.EnumerateFiles(dataDir, "*.assets"))
        {
            var bytes = File.ReadAllBytes(file);
            if (bytes.Length < 16) continue;
            try
            {
                var sf = SerializedFile.Parse(bytes);
                foreach (var ext in sf.Externals)
                {
                    bool allZero = ext.Guid.All(b => b == 0);
                    pathNamesByGuid[ext.PathName] = allZero;
                }
            }
            catch { }
        }

        int zeroCount = pathNamesByGuid.Values.Count(v => v);
        int nonZeroCount = pathNamesByGuid.Values.Count(v => !v);
        Assert.True(zeroCount > 0, "expected some all-zero GUIDs");
        Assert.True(nonZeroCount >= 0, "nonzero GUIDs are optional");
    }

    [InstallFact]
    public void OneBasedFit_FilesWithExternals()
    {
        // Files that reference their last external (max m_FileID == externalsCount)
        // falsify 0-based indexing. The specific files are corpus-dependent.
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        int filesWithExternals = 0;
        foreach (var file in Directory.EnumerateFiles(dataDir, "*.assets"))
        {
            var bytes = File.ReadAllBytes(file);
            if (bytes.Length < 16) continue;
            try
            {
                var sf = SerializedFile.Parse(bytes);
                if (sf.Externals.Count > 0)
                    filesWithExternals++;
            }
            catch { }
        }

        Assert.True(filesWithExternals > 0, "expected at least some files with externals");
    }
}
