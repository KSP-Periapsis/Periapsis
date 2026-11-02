// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Curves;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1398: the engine modules of Near Future Propulsion (<c>VariableISPEngine</c>, <c>VariablePowerEngine</c>) through the module-behaviour registry, on the modded copy (<c>KspCorpus.RealInstallRoot</c>;
/// returns early without the Near Future Propulsion folder). Thrust, Isp and electric charge draw at several settings are compared with the mod's published formulas (<b>[P]</b>, see the behaviours' summary).
/// </summary>
[Trait("Tier", "Install")]
public class ModuleEngineBehaviourFlightTests
{
    private const double G0 = 9.80665;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly ITestOutputHelper _out;

    public ModuleEngineBehaviourFlightTests(ITestOutputHelper output) => _out = output;

    private static string? Root()
    {
        var real = KspCorpus.RealInstallRoot;
        return real != null && Directory.Exists(Path.Combine(real, "GameData", "NearFuturePropulsion")) ? real : null;
    }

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

    [InstallFact]
    public void The_variable_engines_leave_the_unsupported_report()
    {
        var root = Root();
        if (root == null)
            return;
        var (catalogue, _) = Load(root);
        var support = catalogue.Modules;
        var names = support.Unsupported.Select(u => u.Name).ToHashSet();
        Assert.DoesNotContain("VariableISPEngine", names);
        Assert.DoesNotContain("VariablePowerEngine", names);
        var partsNow = support.Unsupported.SelectMany(u => u.Parts).Distinct().Count();
        var carriers = catalogue.Parts.Where(p => ModuleSupport.ModuleNamesOf(p).Any(n => n is "VariableISPEngine" or "VariablePowerEngine")).ToList();
        var regained = carriers.Count(p => support.UnsupportedOf(p).Count == 0);
        _out.WriteLine($"parts with an unsupported module: {partsNow} now, {partsNow + regained} before; the 6 engine parts: {carriers.Count} carry the modules, {regained} left the report entirely; unsupported module names {support.Unsupported.Count} now, {support.Unsupported.Count + 2} before");
        Assert.Equal(6, carriers.Count);
    }

    /// <summary>Each engine part at several settings: the bound definition's thrust, vacuum Isp and electric charge per second at full flow equal the mod's formulas.</summary>
    [InstallFact]
    public void Each_variable_engine_gives_the_thrust_Isp_and_power_of_the_published_formulas()
    {
        var root = Root();
        if (root == null)
            return;
        var (catalogue, densities) = Load(root);
        foreach (var level in new[] { 0.0, 25.0, 50.0, 75.0, 100.0 })
        {
            foreach (var name in IspEngines)
            {
                var part = catalogue.ByName[name];
                var module = Module(part, "VariableISPEngine");
                var energy = double.Parse(module.GetValues("EnergyUsage")[0], Inv);
                var tuned = part.WithSavedB9(ModuleEngineTuning.WithSetting(null, "VariableISPEngine", "CurThrustSetting", level));
                var modes = module.Nodes.Where(n => n.Name == "VARIABLEISPMODE").ToList();
                for (var mode = 0; mode < modes.Count; mode++)
                {
                    var curve = Curve(modes[mode], "IspThrustCurve");
                    var keys = CurveNode.Parse(modes[mode].Nodes.First(n => n.Name == "IspThrustCurve"));
                    var isp = keys[0].Time + (keys[^1].Time - keys[0].Time) * level / 100.0;
                    Assert.True(DemoEngineModule.TryParseStockEngine(tuned, runningSecondary: mode == 1, out var spec) && spec is not null);
                    Assert.Equal(isp, spec!.VacuumIspSeconds, 6);
                    Assert.Equal(curve.Evaluate(isp), spec.MaxThrustKiloNewtons, 6);
                    var ec = spec.MaxThrustNewtons / (spec.VacuumIspSeconds * G0) * DemoEngineModule.ElectricChargePerKg(spec, densities);
                    Assert.Equal(energy, ec, 6);
                    _out.WriteLine($"{name} mode {mode} setting {level,3:F0}: Isp {spec.VacuumIspSeconds,7:F1} s, thrust {spec.MaxThrustKiloNewtons,7:F2} kN, EC at full {ec,8:F2}/s (EnergyUsage {energy})");
                }
            }
            foreach (var name in PowerEngines)
            {
                var part = catalogue.ByName[name];
                var module = Module(part, "VariablePowerEngine");
                var x = level / 100.0;
                var tuned = part.WithSavedB9(ModuleEngineTuning.WithSetting(null, "VariablePowerEngine", "CurPowerSetting", level));
                Assert.True(DemoEngineModule.TryParseStockEngine(tuned, out var spec) && spec is not null);
                var thrust = double.Parse(module.GetValues("ConstantThrust")[0], Inv);
                Assert.Equal(thrust, spec!.MaxThrustKiloNewtons, 6);
                Assert.Equal(Curve(module, "IspCurve").Evaluate(x), spec.VacuumIspSeconds, 6);
                var ec = spec.MaxThrustNewtons / (spec.VacuumIspSeconds * G0) * DemoEngineModule.ElectricChargePerKg(spec, densities);
                Assert.Equal(Curve(module, "PowerCurve").Evaluate(x), ec, 6);
                _out.WriteLine($"{name} setting {level,3:F0}: Isp {spec.VacuumIspSeconds,7:F1} s, thrust {spec.MaxThrustKiloNewtons,6:F2} kN, EC at full {ec,8:F2}/s");
            }
        }
    }

    /// <summary>With no saved setting the shipped engine node stands: its propellant ratios already give the default setting's draw (VASIMR 50 %: EnergyUsage; PIT 0 %: PowerCurve(0)).</summary>
    [InstallFact]
    public void The_shipped_engine_numbers_equal_the_formulas_at_the_default_setting()
    {
        var root = Root();
        if (root == null)
            return;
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

    private static string WriteCraft(PartCatalogue catalogue, string title, params string[] names)
    {
        static AttachmentNode Node(PartDefinition part, string key) => part.GetAttachmentNodes().First(n => n.Key == key);
        var draft = new EditorAssemblyDraft();
        var parts = names.Select(n => catalogue.ByName[n]).ToList();
        var parent = draft.InsertRoot(parts[0].Name, Pose.Identity, massTonnes: parts[0].MassTonnes);
        for (var i = 1; i < parts.Count; i++)
            parent = draft.Attach(parent, Node(parts[i - 1], "node_stack_bottom"), parts[i].Name, Node(parts[i], "node_stack_top"), parts[i].MassTonnes);
        var folder = Path.Combine(Path.GetTempPath(), "periapsis-1398-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, title + ".craft");
        File.WriteAllText(path, EditorAssemblyDraftCraftWriter.Write(draft, catalogue, title).ToConfigString());
        return path;
    }

    /// <summary>
    /// A VASIMR on a probe, a battery and an argon tank on the pad: the part window offers the setting and raising it changes the flown propellant flow and electric charge draw to the formulas' (the thrust
    /// in air is throttled by the Isp curve and is not compared); a second flown burn after two raises (50 to 70 %) reads the new numbers.
    /// </summary>
    [InstallFact]
    public void A_flown_VASIMR_burns_argon_and_charge_at_its_setting()
    {
        var root = Root();
        if (root == null)
            return;
        var (catalogue, densities) = Load(root);
        var craft = WriteCraft(catalogue, "nf-vasimr-probe", "nfex-probe-chfr-1", "battery-125", "argon-125-1", "vasimr-0625");
        var part = catalogue.ByName["vasimr-0625"];
        var module = Module(part, "VariableISPEngine");
        var energy = double.Parse(module.GetValues("EnergyUsage")[0], Inv);
        var mode0 = module.Nodes.First(n => n.Name == "VARIABLEISPMODE");
        var keys = CurveNode.Parse(mode0.Nodes.First(n => n.Name == "IspThrustCurve"));
        var curve = new HermiteCurve(keys);

        var session = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), CraftPath = craft, RequestRunway = false, SpawnOnPad = true,
        }).Session;
        const double dt = 1.0 / 60.0;
        for (var i = 0; i < 30; i++)
            session.Step(dt);
        var vessel = DemoFreePlaySession.PrimaryVesselIndex;
        var id = session.World.Vessels[vessel].AssemblyParts!.First(p => p.PartName == "vasimr-0625").PartInstanceId;
        double Ec() => session.PrimaryInventory!.Tanks.Where(t => t.Definition.Name == "ElectricCharge").Sum(t => t.Amount);
        double Argon() => session.PrimaryInventory!.PropellantMass("ArgonGas");

        var statuses = session.GetModuleStatuses(vessel, id).Single(s => s.Module == "VariableISPEngine");
        _out.WriteLine("fields: " + string.Join("; ", statuses.Fields.Select(f => f.Label + " " + f.Value)) + " | actions: " + string.Join("; ", statuses.Actions.Select(a => a.Label)));
        Assert.Contains(statuses.Fields, f => f.Label == "Setting" && f.Value.StartsWith("50", StringComparison.Ordinal));

        (double Flow, double EcPerS) Burn(double seconds)
        {
            var e0 = Ec();
            var a0 = Argon();
            for (var i = 0; i < (int)(seconds * 60); i++)
            {
                session.SetControls(new FlightControls(1.0, session.CurrentControls.Attitude, 0, 0, 0, StageRequested: false));
                session.Step(dt);
            }
            return ((a0 - Argon()) / seconds, (e0 - Ec()) / seconds);
        }

        // Light the engine, then measure the second second onwards at the default 50 %.
        session.SetControls(new FlightControls(1.0, session.CurrentControls.Attitude, 0, 0, 0, StageRequested: true));
        session.Step(dt);
        Burn(1.0);
        var atDefault = Burn(2.0);
        var thrust50 = curve.Evaluate(keys[0].Time + (keys[^1].Time - keys[0].Time) * 0.5);
        var isp50 = keys[0].Time + (keys[^1].Time - keys[0].Time) * 0.5;
        _out.WriteLine($"50 %: flow {atDefault.Flow:G5} kg/s (formula {thrust50 * 1000 / (isp50 * G0):G5}), EC {atDefault.EcPerS:F2}/s (EnergyUsage {energy})");
        Assert.InRange(atDefault.Flow, thrust50 * 1000 / (isp50 * G0) * 0.95, thrust50 * 1000 / (isp50 * G0) * 1.05);
        Assert.InRange(atDefault.EcPerS, energy * 0.9, energy * 1.1);

        // Two raises: 50 -> 70 %.
        Assert.Null(session.ExecuteAction(vessel, id, "Module:VariableISPEngine:SettingUp"));
        Assert.Null(session.ExecuteAction(vessel, id, "Module:VariableISPEngine:SettingUp"));
        Assert.Contains(session.GetModuleStatuses(vessel, id).Single(s => s.Module == "VariableISPEngine").Fields, f => f.Label == "Setting" && f.Value.StartsWith("70", StringComparison.Ordinal));
        session.SetControls(new FlightControls(1.0, session.CurrentControls.Attitude, 0, 0, 0, StageRequested: false));
        Burn(1.0);
        var at70 = Burn(2.0);
        var isp70 = keys[0].Time + (keys[^1].Time - keys[0].Time) * 0.7;
        var thrust70 = curve.Evaluate(isp70);
        _out.WriteLine($"70 %: Isp {isp70:F0} s, thrust {thrust70:F2} kN, flow {at70.Flow:G5} kg/s (formula {thrust70 * 1000 / (isp70 * G0):G5}), EC {at70.EcPerS:F2}/s");
        Assert.InRange(at70.Flow, thrust70 * 1000 / (isp70 * G0) * 0.95, thrust70 * 1000 / (isp70 * G0) * 1.05);
        Assert.InRange(at70.EcPerS, energy * 0.9, energy * 1.1);
        Assert.True(at70.Flow < atDefault.Flow, "a higher Isp setting burns less propellant for the thrust it gives");
    }
}
