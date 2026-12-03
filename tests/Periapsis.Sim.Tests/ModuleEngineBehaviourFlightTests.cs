// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Curves;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1398: the engine parts of Near Future Propulsion that carry <c>VariableISPEngine</c> or <c>VariablePowerEngine</c>, on the modded copy (<c>ModTier.Root</c>; skipped without the
/// Near Future Propulsion folder). What the engine reads from the part's own engine node is compared with the mod's published formulas at the default setting (<b>[P]</b>). The settings
/// themselves were run by the hand-written behaviours that plan 1728 removed; their tests went with plan 2091.
/// </summary>
[Trait("Tier", "Install")]
public class ModuleEngineBehaviourFlightTests
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly ITestOutputHelper _out;

    public ModuleEngineBehaviourFlightTests(ITestOutputHelper output) => _out = output;

    private const string Propulsion = "NearFuturePropulsion";

    private static string Root() => ModTier.RootRequired(Propulsion);

    private static readonly string[] IspEngines = { "vasimr-0625", "vasimr-125", "vasimr-25" };
    private static readonly string[] PowerEngines = { "pit-0625", "pit-125", "pit-25" };

    private static (PartCatalogue Catalogue, IReadOnlyDictionary<string, double> Densities) Load(string root)
    {
        var database = ConfigDatabase.ForInstall(root);
        return (PartCatalogue.FromDatabase(database).Catalogue, Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnit(database));
    }

    private static ConfigNode Module(PartDefinition part, string name) =>
        part.SourceNode.Nodes.First(n => n.Name == "MODULE" && n.GetValues("name")[0].Trim() == name);

    private static HermiteCurve Curve(ConfigNode node, string name) => new(CurveNode.Parse(node.Nodes.First(n => n.Name == name)));

    /// <summary>With no saved setting the shipped engine node stands: its propellant ratios already give the default setting's draw (VASIMR 50 %: EnergyUsage; PIT 0 %: PowerCurve(0)).</summary>
    [ModFact(Propulsion)]
    public void The_shipped_engine_numbers_equal_the_formulas_at_the_default_setting()
    {
        var root = Root();
        var (catalogue, densities) = Load(root);
        foreach (var name in IspEngines.Concat(PowerEngines))
        {
            var part = catalogue.ByName[name];
            Assert.True(DemoEngineModule.TryParseStockEngine(part, out var spec) && spec is not null);
            var ec = DemoEngineModule.ElectricChargeRateAtFullThrust(part, densities);
            double expected;
            if (name.StartsWith("vasimr", StringComparison.Ordinal))
                expected = double.Parse(Module(part, "VariableISPEngine").GetValues("EnergyUsage")[0], Inv);
            else
                expected = Curve(Module(part, "VariablePowerEngine"), "PowerCurve").Evaluate(0.0);
            _out.WriteLine($"{name}: shipped thrust {spec!.MaxThrustKiloNewtons} kN, Isp {spec.VacuumIspSeconds}, EC at full {ec:F2}/s, formula {expected:F2}/s");
            Assert.InRange(ec, expected * 0.99, expected * 1.01);
        }
    }
}
