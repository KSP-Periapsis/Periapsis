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
/// Plan 1396: the contract-config reader and validator on a real install that has Contract Configurator and the nine packs of plan 1394's corpus (a modded copy of the reference install;
/// set <c>PERIAPSIS_KSP_INSTALL</c> to it for this test's own run). Without those packs (a stock install) the test has nothing to read and passes.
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
        var root = Periapsis.Data.Tests.KspCorpus.RealInstallRoot;
        if (root is null)
            return null;
        var all = ConfigContractLoader.Load(ConfigDatabase.Build(Path.Combine(root, "GameData")));
        return all.Types.Count == 0 ? null : all;
    }

    internal static bool WithScansat => Directory.Exists(Path.Combine(Periapsis.Data.Tests.KspCorpus.RealInstallRoot!, "GameData", "SCANsat"));

    internal static int ExpectedTypes => WithScansat ? 105 : 102;

    [InstallFact]
    public void Every_contract_and_group_of_the_corpus_is_read_without_a_reader_problem()
    {
        if (Read() is not { } set)
            return;
        foreach (var p in set.Problems)
            _output.WriteLine(p.ToString());
        Assert.Equal(ExpectedTypes, set.Types.Count);
        Assert.Equal(WithScansat ? 10 : 9, set.Groups.Count);
        Assert.Empty(set.Problems);
        Assert.Equal(ExpectedTypes, set.Types.Select(t => t.Name).Distinct().Count());
    }

    [InstallFact]
    public void The_validator_report_on_the_corpus_is_the_progress_meter()
    {
        if (Read() is not { } set)
            return;
        var report = ConfigContractValidator.Validate(set, ConfigWorld.Fake());
        _output.WriteLine(report.Summary());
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
        Assert.InRange(report.Playable, PlayableAfterPeopleAndScan, ExpectedTypes);
        var pending = report.PendingTypes();
        Assert.Equal(0, pending.Count(p => p.Type.Kind == ConfigNodeKind.Requirement));
        _output.WriteLine("pending: " + string.Join(", ", pending.Select(p => p.Type.Kind + " " + p.Type.Name)));
    }

    /// <summary>The playable count the registry gives after plan 1405 (plan 1399 left 43 on the nine packs, 42 with SCANsat; plan 1394 estimated 55 to 60 for the people slice).</summary>
    private const int PlayableAfterPeopleAndScan = 55;

    [InstallFact]
    public void Evaluating_a_contract_twice_with_the_same_seed_gives_the_same_values()
    {
        if (Read() is not { } set)
            return;
        var type = set.Find("Tourism_Moons");
        if (type is null)
            return;
        object? First() => new ConfigContractEvaluator(type, set, ConfigWorld.Fake(3)).Value("targetBody");
        Assert.Equal(First(), First());
    }
}
