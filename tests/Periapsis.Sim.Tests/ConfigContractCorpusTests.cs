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

    private static ConfigContractSet? Read()
    {
        var root = Periapsis.Data.Tests.KspCorpus.RealInstallRoot;
        if (root is null)
            return null;
        var set = ConfigContractLoader.Load(ConfigDatabase.Build(Path.Combine(root, "GameData")));
        return set.Types.Count == 0 ? null : set;
    }

    [InstallFact]
    public void Every_contract_and_group_of_the_corpus_is_read_without_a_reader_problem()
    {
        if (Read() is not { } set)
            return;
        foreach (var p in set.Problems)
            _output.WriteLine(p.ToString());
        Assert.Equal(102, set.Types.Count);
        Assert.Equal(9, set.Groups.Count);
        Assert.Empty(set.Problems);
        Assert.Equal(102, set.Types.Select(t => t.Name).Distinct().Count());
    }

    [InstallFact]
    public void The_validator_report_on_the_corpus_is_the_progress_meter()
    {
        if (Read() is not { } set)
            return;
        var report = ConfigContractValidator.Validate(set, ConfigWorld.Fake());
        _output.WriteLine(report.Summary());
        foreach (var c in report.Contracts)
            foreach (var p in c.Problems)
                _output.WriteLine(p.ToString());
        Assert.Equal(102, report.Contracts.Count);

        // nothing the corpus uses is unknown to the layer: no type, key, node, function, method, reference or cycle is left unexplained, and every value evaluates against the fake world
        foreach (var kind in new[]
        {
            ConfigProblemKind.UnknownParameterType, ConfigProblemKind.UnknownRequirementType, ConfigProblemKind.UnknownBehaviourType, ConfigProblemKind.UnknownIteratorType, ConfigProblemKind.UnknownDataType,
            ConfigProblemKind.UnknownKey, ConfigProblemKind.UnknownNode, ConfigProblemKind.UnknownFunction, ConfigProblemKind.UnknownMethod, ConfigProblemKind.UnsupportedFunction,
            ConfigProblemKind.UnresolvedReference, ConfigProblemKind.ReferenceCycle, ConfigProblemKind.ParseError, ConfigProblemKind.MissingKey, ConfigProblemKind.EvaluationError,
        })
            Assert.Equal(0, report.ContractsWith(kind));

        // the one library name still unsupported is SCANsat's coverage (another mod), in the 8 contracts of the FieldResearch group
        var unsupported = Assert.Single(report.Names(ConfigProblemKind.UnsupportedMethod));
        Assert.Equal((".SCANsatCoverage()", 8), (unsupported.Name, unsupported.Contracts));
        Assert.Equal(94, report.Ready);

        // no parameter, requirement or behaviour has a runtime body yet (follow-up B): 26 parameter, 22 requirement (Expression has one) and 10 behaviour types are pending
        Assert.Equal(0, report.Playable);
        var pending = report.PendingTypes();
        Assert.Equal(26, pending.Count(p => p.Type.Kind == ConfigNodeKind.Parameter));
        Assert.Equal(22, pending.Count(p => p.Type.Kind == ConfigNodeKind.Requirement));
        Assert.Equal(10, pending.Count(p => p.Type.Kind == ConfigNodeKind.Behaviour));
    }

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
