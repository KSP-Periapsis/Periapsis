using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

/// <summary>
/// Tests for the facility divergence report and skinned mesh renderer (docs/17 §7.2, §14 §7.19.9).
/// </summary>
public class FacilityDivergenceTests
{
    [Fact]
    public void DivergenceReport_Built()
    {
        // The divergence report can be built from the 0C1973EC direction vector.
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        if (!File.Exists(path)) return;

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);

        // Use placeholder stock values — the report measures divergence, not correctness
        var report = FacilityDivergenceReport.Build(sf, 600000.0, 0.0, 0.0, 0.0);

        // The report should be built (we have at least one 0C1973EC with a direction vector)
        Assert.NotNull(report);
    }

    [Fact]
    public void DivergenceReport_HasSeparation()
    {
        // The divergence report computes a separation in metres.
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        if (!File.Exists(path)) return;

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);

        var report = FacilityDivergenceReport.Build(sf, 600000.0, 0.0, 0.0, 0.0);
        if (report == null) return;

        // Separation should be a finite non-negative number
        Assert.True(double.IsFinite(report.SeparationMetres));
        Assert.True(report.SeparationMetres >= 0);
    }

    [Fact]
    public void SkinnedMeshRenderer_Found()
    {
        // SkinnedMeshRenderer (classId 137) objects exist in the corpus (docs/14 §7.19.9).
        // The 12 facility ones are in sharedassets9.assets.
        // Note: the full parse requires the Renderer shared prefix which is not yet implemented.
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        if (!File.Exists(path)) return;

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);

        int total = 0;
        foreach (var (obj, _) in sf.EnumerateByClassId(137))
            total++;

        // There should be at least 12 classId 137 objects (the facility cohort)
        Assert.True(total >= 12, $"expected >=12 classId 137 objects, got {total}");
    }

    [Fact]
    public void SkinnedMeshRenderer_ClassIdExists()
    {
        // classId 137 (SkinnedMeshRenderer) objects exist in the corpus.
        // Full parse of m_Mesh requires the Renderer shared prefix (not yet implemented).
        // This test just confirms the objects are present.
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;

        var path = Path.Combine(dataDir, "sharedassets9.assets");
        if (!File.Exists(path)) return;

        var bytes = File.ReadAllBytes(path);
        var sf = SerializedFile.Parse(bytes);

        int total = 0;
        foreach (var (obj, _) in sf.EnumerateByClassId(137))
            total++;

        Assert.True(total >= 12, $"expected >=12 classId 137 objects, got {total}");
    }
}
