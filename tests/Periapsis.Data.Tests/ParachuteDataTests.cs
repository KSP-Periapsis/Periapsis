using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// <see cref="ParachuteData"/> over the reference install (plan 050, Block 1).
/// </summary>
public class ParachuteDataTests
{
    private readonly ITestOutputHelper _out;
    public ParachuteDataTests(ITestOutputHelper o) => _out = o;

    [Fact]
    public void Empty_part_list_gives_no_entries()
    {
        var data = ParachuteData.Build(System.Array.Empty<PartDefinition>());
        Assert.Empty(data.Entries);
        Assert.Equal(0, data.TotalModuleParts);
    }

    [Fact]
    public void Corpus_resolves_every_stock_chute()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var partsPath = System.IO.Path.Combine(root, "GameData", "Squad", "Parts");
        if (!System.IO.Directory.Exists(partsPath)) { _out.WriteLine("no parts dir"); return; }

        var (catalogue, _) = PartCatalogue.FromDirectory(partsPath);
        var data = ParachuteData.Build(catalogue.Parts);

        // Denominator: every part carrying a ModuleParachute block at all, parsed or not.
        var withModule = catalogue.Parts.Count(p => p.SourceNode.Nodes.Any(n =>
            n.Name == ParachuteData.ModuleNodeName
            && n.GetValues("name") is { Count: > 0 } names
            && names[0] == ParachuteData.ModuleName));
        _out.WriteLine($"ModuleParachute: {data.Entries.Count} of {withModule} parts parsed "
            + $"({catalogue.Parts.Count} parts in catalogue)");
        foreach (var e in data.Entries)
            _out.WriteLine($"  {e.PartName}: p>={e.MinAirPressureToOpen} h<={e.DeployAltitude} "
                + $"semi={e.SemiDeploymentSpeed} full={e.DeploymentSpeed} cut<{e.AutoCutSpeed}");

        Assert.Equal(withModule, data.Entries.Count);
        var names = data.Entries.Select(e => e.PartName).ToHashSet();
        foreach (var n in new[] { "parachuteSingle", "parachuteLarge", "parachuteRadial", "radialDrogue", "parachuteDrogue" })
            Assert.Contains(n, names);

        var large = data.Entries.Single(e => e.PartName == "parachuteLarge");
        Assert.Equal(0.04, large.MinAirPressureToOpen, 9);
        Assert.Equal(1000, large.DeployAltitude, 9);
        Assert.Equal(0.5, large.SemiDeploymentSpeed, 9);
        Assert.Equal(0.12, large.DeploymentSpeed, 9);
        Assert.Equal(0.5, large.AutoCutSpeed, 9);
    }
}
