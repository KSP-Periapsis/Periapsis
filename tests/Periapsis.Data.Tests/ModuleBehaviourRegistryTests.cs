// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Data.Tests;

/// <summary>Plan 1395: the module-behaviour layer on synthetic parts (no install): registry, stock equivalents, B9 data reaching them, the capacitor rule, the unsupported report.</summary>
public class ModuleBehaviourRegistryTests
{
    private const string CurvedPart = @"PART
{
    name = curvedTest
    mass = 0.1
    MODULE
    {
        name = ModuleCurvedSolarPanel
        PanelTransformName = sunCatcher
        TotalEnergyRate = 10
        ResourceName = ElectricCharge
        Deployable = true
        DeployAnimation = PanelsExtend
    }
    MODULE
    {
        name = ModuleB9PartSwitch
        moduleID = cellSwitch
        SUBTYPE
        {
            name = Basic
            MODULE
            {
                IDENTIFIER { name = ModuleCurvedSolarPanel }
                DATA { TotalEnergyRate = 7.5 }
            }
        }
        SUBTYPE
        {
            name = Advanced
            MODULE
            {
                IDENTIFIER { name = ModuleCurvedSolarPanel }
                DATA { TotalEnergyRate = 13 }
            }
        }
    }
}";

    private sealed class Context : IModuleStepContext
    {
        public double DeltaTime { get; set; } = 1.0;
        public string PartInstanceId => "p1";
        public double Stored, CapacityAmount = 100;
        public double PoolCharge { get; set; }
        public HashSet<string> Flags = new();
        public double Amount(string resource) => resource == "StoredCharge" ? Stored : 0;
        public double Capacity(string resource) => resource == "StoredCharge" ? CapacityAmount : 0;
        public bool Flag(string flag) => Flags.Contains(flag);
    }

    [Fact]
    public void A_curved_solar_panel_gets_the_stock_panel_node_and_its_rate()
    {
        var text = CurvedPart.Replace("\r\n", "\n");
        var part = PartDefinition.Parse(text.Substring(0, text.IndexOf("    MODULE\n    {\n        name = ModuleB9", StringComparison.Ordinal)) + "}");
        Assert.True(SolarPanelData.TryRead(part, out var entry));
        Assert.Equal(10.0, entry.GenerationRate, 6);
        Assert.True(entry.IsDeployable);
        Assert.Contains(ModuleSupport.ModuleNamesOf(part), n => n == "ModuleDeployableSolarPanel");
    }

    [Fact]
    public void Part_switch_data_for_the_plugin_module_reaches_the_stock_panel()
    {
        var catalogue = PartCatalogue.FromText(CurvedPart);
        var part = catalogue.ByName["curvedTest"];
        // The default subtype (first) is Basic: 7.5.
        Assert.True(SolarPanelData.TryRead(part, out var basic));
        Assert.Equal(7.5, basic.GenerationRate, 6);
        var advanced = part.WithB9Choices(new Dictionary<string, string> { ["cellSwitch"] = "Advanced" });
        Assert.True(SolarPanelData.TryRead(advanced, out var adv));
        Assert.Equal(13.0, adv.GenerationRate, 6);
    }

    [Fact]
    public void A_registered_module_is_not_reported_unsupported_and_an_unregistered_one_is()
    {
        var catalogue = PartCatalogue.FromText(CurvedPart + "\nPART\n{\n name = other\n mass = 1\n MODULE\n {\n  name = SomeUnknownModule\n }\n}\n");
        foreach (var part in catalogue.Parts)
            part.SourceNode.SourceFile = "SomeMod/Parts/" + part.Name + ".cfg"; // a part of a mod folder: its modules count unless implemented
        var support = ModuleSupport.Build(catalogue.Parts, new[] { "ModuleCommand" });
        Assert.DoesNotContain(support.Unsupported, u => u.Name == "ModuleCurvedSolarPanel");
        Assert.Contains(support.Unsupported, u => u.Name == "SomeUnknownModule");
    }

    private static IModuleBehaviour Capacitor(double chargeRate = 32, double ratio = 1, double discharge = 3200)
    {
        var text = $"PART\n{{\n name = cap\n mass = 1\n MODULE\n {{\n  name = DischargeCapacitor\n  ChargeRate = {chargeRate}\n  ChargeRatio = {ratio}\n  DischargeRate = {discharge}\n  MaximumCharge = 32000\n }}\n}}\n";
        return ModuleBehaviourRegistry.BehavioursOf(PartDefinition.Parse(text)).Single();
    }

    [Fact]
    public void A_capacitor_charges_at_its_rate_from_the_pool_only_when_enabled()
    {
        var cap = Capacitor();
        var c = new Context { Stored = 0, CapacityAmount = 32000, PoolCharge = 1000 };
        Assert.Equal(0.0, cap.Step(c).EcDrawRate); // recharge starts off
        c.Flags.Add("Enabled");
        var o = cap.Step(c);
        Assert.Equal(32.0, o.EcDrawRate, 6);
        Assert.Equal(32.0, o.OwnResourceChanges!.Single().Delta, 6);
        c.PoolCharge = 10; // the pool limits it
        Assert.Equal(10.0, cap.Step(c).EcDrawRate, 6);
    }

    [Fact]
    public void A_capacitor_discharges_one_to_one_and_clears_the_switch_when_empty()
    {
        var cap = Capacitor();
        var c = new Context { Stored = 5000, CapacityAmount = 32000 };
        c.Flags.Add("Discharging");
        var o = cap.Step(c);
        Assert.Equal(3200.0, o.EcGenerationRate, 6);
        Assert.Equal(-3200.0, o.OwnResourceChanges!.Single().Delta, 6);
        c.Stored = 1000; // less than one step of discharge: the rate is what is left
        Assert.Equal(1000.0, cap.Step(c).EcGenerationRate, 6);
        c.Stored = 0;
        var empty = cap.Step(c);
        Assert.Equal(new FlagChange("Discharging", false), empty.FlagChanges!.Single());
    }

    [Fact]
    public void The_discharge_action_needs_a_charge_and_the_toggle_flips_recharge()
    {
        var cap = Capacitor();
        var c = new Context { Stored = 0 };
        Assert.Empty(cap.Invoke("Discharge", c));
        c.Stored = 1;
        Assert.Equal(new FlagChange("Discharging", true), cap.Invoke("Discharge", c).Single());
        Assert.Equal(new FlagChange("Enabled", true), cap.Invoke("ToggleCharging", c).Single());
    }
}
