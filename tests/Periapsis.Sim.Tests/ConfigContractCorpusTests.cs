// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Content;
using Periapsis.Sim.Contracts.Config;
using Periapsis.Sim.Contracts.Config.Expressions;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1396: the contract-config reader and validator on a real install that has Contract Configurator and the nine packs of plan 1394's corpus (a modded copy of the reference install:
/// <c>PERIAPSIS_MOD_CORPUS</c>, else the install when it holds them). Without those packs (a stock install) the tests are skipped.
/// </summary>
[Trait("Tier", "Install")]
public class ConfigContractCorpusTests
{
    private readonly ITestOutputHelper _output;

    public ConfigContractCorpusTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// The corpus of plan 1394: Contract Configurator and the nine packs (102 contract types, 9 groups); when the modded copy also holds the SCANsat mod, its three contract types and its group are in it too
    /// (plan 1405: <see cref="WithScansat"/>, 105 types, 10 groups).
    /// </summary>
    internal static ConfigContractSet? Read()
    {
        var root = ModTier.Root(Configurator, Packs);
        if (root is null)
            return null;
        var all = ConfigContractLoader.Load(ConfigDatabase.Build(Path.Combine(root, "GameData")));
        return all.Types.Count == 0 ? null : all;
    }

    /// <summary>The two folders the corpus tests need: the mod itself and the folder its packs sit in.</summary>
    internal const string Configurator = "ContractConfigurator";
    internal const string Packs = "ContractPacks";

    /// <summary>The set of a test that is a <c>[ModFact(Configurator, Packs)]</c>: the folders are there, so a set with no contract type is a failure.</summary>
    private static ConfigContractSet Corpus() =>
        Read() ?? throw new InvalidOperationException("no contract type under " + ModTier.RootRequired(Configurator, Packs));

    internal static bool WithScansat => Directory.Exists(Path.Combine(ModTier.RootRequired(Configurator, Packs), "GameData", "SCANsat"));

    internal static int ExpectedTypes => WithScansat ? 105 : 102;

    [ModFact(Configurator, Packs)]
    public void Every_contract_and_group_of_the_corpus_is_read_without_a_reader_problem()
    {
        var set = Corpus();
        foreach (var p in set.Problems)
            _output.WriteLine(p.ToString());
        Assert.Equal(ExpectedTypes, set.Types.Count);
        Assert.Equal(WithScansat ? 10 : 9, set.Groups.Count);
        Assert.Empty(set.Problems);
        Assert.Equal(ExpectedTypes, set.Types.Select(t => t.Name).Distinct().Count());
    }

    [ModFact(Configurator, Packs)]
    public void The_validator_report_on_the_corpus_is_the_progress_meter()
    {
        var set = Corpus();
        var report = ConfigContractValidator.Validate(set, ConfigWorld.Fake());
        _output.WriteLine(report.Summary());
        foreach (var c in report.Contracts.Where(c => !c.Playable))
            _output.WriteLine("BLOCKED " + c.Contract.Pack + " " + c.Contract.Name + ": " + string.Join(", ", c.Pending.Select(p => p.Name)));
        foreach (var c in report.Contracts.Where(c => c.Playable))
            _output.WriteLine("PLAYABLE " + c.Contract.Pack + " " + c.Contract.Name);
        foreach (var c in report.Contracts)
            foreach (var p in c.Problems)
                _output.WriteLine(p.ToString());
        Assert.Equal(ExpectedTypes, report.Contracts.Count);

        // plan 1405: SCANsat's coverage is supported (the method, the parameter and two requirements), so the strict assertions of plan 1396 hold again with SCANsat installed: nothing the corpus uses is unknown to
        // the layer, no type, key, node, function, method, reference or cycle is left unexplained, and every value evaluates against the fake world
        foreach (var kind in new[]
        {
            ConfigProblemKind.UnknownParameterType, ConfigProblemKind.UnknownRequirementType, ConfigProblemKind.UnknownBehaviourType, ConfigProblemKind.UnknownIteratorType, ConfigProblemKind.UnknownDataType,
            ConfigProblemKind.UnknownKey, ConfigProblemKind.UnknownNode, ConfigProblemKind.UnknownFunction, ConfigProblemKind.UnknownMethod, ConfigProblemKind.UnsupportedFunction, ConfigProblemKind.UnsupportedMethod,
            ConfigProblemKind.UnresolvedReference, ConfigProblemKind.ReferenceCycle, ConfigProblemKind.ParseError, ConfigProblemKind.MissingKey, ConfigProblemKind.EvaluationError,
        })
            Assert.Equal(0, report.ContractsWith(kind));
        Assert.Equal(ExpectedTypes, report.Ready);

        // plan 1405: slices 1, 2 and 4 (people) and the SCANsat types have runtime bodies; what is still pending is slice 3 (waypoints, orbits), SpawnKerbal and SpawnVessel/ChangeVesselOwnership, DialogBox, CollectScience, PerformOrbitalSurvey and Monolith
        _output.WriteLine("playable: " + report.Playable + " of " + report.Contracts.Count); // plan 1441: every contract type of the corpus has a runtime body now
        Assert.Equal(ExpectedTypes, report.Playable);
        var pending = report.PendingTypes();
        Assert.Equal(0, pending.Count(p => p.Type.Kind == ConfigNodeKind.Requirement));
        _output.WriteLine("pending: " + string.Join(", ", pending.Select(p => p.Type.Kind + " " + p.Type.Name)));
    }


    /// <summary>
    /// Plan 1415: every <c>pqsCity</c> a pack names resolves to a placed surface object of the install (facilities included), and the longitudes of the packs' fixed waypoints are in the convention of those
    /// objects: the Duna anomaly the AnomalySurveyor pack places at 17.06 and 274.54 is the install's "Face".
    /// </summary>
    [ModFact(Configurator, Packs)]
    public void The_pqs_cities_the_packs_name_are_placed_objects_and_waypoint_longitudes_share_their_convention()
    {
        var set = Corpus();
        var records = Periapsis.Data.Scene.SurfaceObjectCatalogue.ReadInstall(Periapsis.Data.Tests.KspCorpus.InstallRootRequired);
        Assert.NotNull(records);
        var bodies = Periapsis.Data.Scene.StockBodyConfigGenerator.BodyIdByName.Select(kv => new Periapsis.Sim.Bodies.BodyRecord(kv.Value, 1e10, 1e9, null, 600_000) { Name = kv.Key }).ToList();
        var places = Periapsis.Sim.Scanning.AnomalyCatalogue.FromInstall(records, bodies, null, includeFacilities: true);
        var wanted = new List<string>();
        void Visit(ConfigContractNode n)
        {
            if (n.NodeName == "PQS_CITY" && n.Value("pqsCity") is { } city)
                wanted.Add(city);
            foreach (var c in n.Children)
                Visit(c);
        }
        foreach (var t in set.Types)
            Visit(t.Root);
        Assert.NotEmpty(wanted);
        var missing = wanted.Distinct().Where(w => !places.All.Any(p => p.Name == w)).ToList();
        _output.WriteLine($"{wanted.Distinct().Count()} distinct pqsCity names; missing: " + string.Join(", ", missing));
        Assert.Empty(missing);
        var face = places.All.First(p => p.BodyName == "Duna" && p.Name.Contains("Face", System.StringComparison.OrdinalIgnoreCase));
        _output.WriteLine($"{face.Name}: {face.LatitudeDegrees}, {face.GeodeticLongitudeDegrees}");
        Assert.InRange(face.LatitudeDegrees, 16.0, 18.0);
        Assert.InRange(ConfigContractEvaluator.WrapLongitude(face.GeodeticLongitudeDegrees), ConfigContractEvaluator.WrapLongitude(274.54) - 2.0, ConfigContractEvaluator.WrapLongitude(274.54) + 2.0);
    }

    [ModFact(Configurator, Packs)]
    public void Evaluating_a_contract_twice_with_the_same_seed_gives_the_same_values()
    {
        var set = Corpus();
        var type = set.Find("Tourism_Moons");
        if (type is null)
            return;
        object? First() => new ConfigContractEvaluator(type, set, ConfigWorld.Fake(3)).Value("targetBody");
        Assert.Equal(First(), First());
    }
}
