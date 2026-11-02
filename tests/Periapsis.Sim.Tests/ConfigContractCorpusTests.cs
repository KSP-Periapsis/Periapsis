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
    /// The corpus of plan 1394: Contract Configurator and the nine packs. The modded copy may also hold the SCANsat mod (its own contract files, plan 1394 queue item 2), which is another mod's content and is left out
    /// of these counts.
    /// </summary>
    internal static ConfigContractSet? Read()
    {
        var root = Periapsis.Data.Tests.KspCorpus.RealInstallRoot;
        if (root is null)
            return null;
        var all = ConfigContractLoader.Load(ConfigDatabase.Build(Path.Combine(root, "GameData")));
        var set = new ConfigContractSet(
            all.Types.Where(t => t.Pack != "SCANsat").ToList(),
            all.Groups.Values.Where(g => g.Pack != "SCANsat").ToList(),
            all.Problems.Where(p => !p.File.StartsWith("SCANsat/", System.StringComparison.Ordinal)).ToList());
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
        foreach (var c in report.Contracts.Where(c => c.Playable))
            _output.WriteLine("PLAYABLE " + c.Contract.Pack + " " + c.Contract.Name);
        foreach (var c in report.Contracts)
            foreach (var p in c.Problems)
                _output.WriteLine(p.ToString());
        Assert.Equal(102, report.Contracts.Count);

        // The modded copy may also hold SCANsat (follow-up G of plan 1394): its patches add requirement types and references of its own to the packs' contracts, which this layer lists as unknown on purpose.
        var withScansat = Directory.Exists(Path.Combine(Periapsis.Data.Tests.KspCorpus.RealInstallRoot!, "GameData", "SCANsat"));
        if (!withScansat)
        {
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
        }

        // plan 1399: slices 1 and 2 have runtime bodies (19 parameter types, all 23 requirement types, the Expression behaviour); 7 parameter and 10 behaviour types are still pending (slices 3 to 7)
        // 43 on the nine packs alone; 42 when the copy also holds SCANsat, whose patches add a requirement type of its own to BaseRover (follow-up G); never below plan 1394's 38
        Assert.InRange(report.Playable, 38, PlayableAfterSlices1And2);
        var pending = report.PendingTypes();
        Assert.InRange(pending.Count(p => p.Type.Kind == ConfigNodeKind.Parameter), 6, 7); // PerformOrbitalSurvey is in the SCANsat contract files only, which this count leaves out
        Assert.Equal(0, pending.Count(p => p.Type.Kind == ConfigNodeKind.Requirement));
        Assert.Equal(10, pending.Count(p => p.Type.Kind == ConfigNodeKind.Behaviour));
    }

    /// <summary>
    /// Contracts whose every parameter, requirement and behaviour type has a runtime body, of 102 (plan 1394's ranking counted 38 for slices 1 and 2; its slice assignment put a few contracts that only need slice 1 and 2
    /// types in later slices, so the registry's own count is higher).
    /// </summary>
    private const int PlayableAfterSlices1And2 = 43;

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
