// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Science;
using Periapsis.Data.Tests;
using Periapsis.Mod.DMagic;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Science;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1476: DMagic Orbital Science's science modules (<see cref="DMagicScienceModules"/>), their situation rules and the census of the modded copy.</summary>
public class DMagicScienceTests
{
    private readonly ITestOutputHelper _out;

    public DMagicScienceTests(ITestOutputHelper output) => _out = output;

    private static string? ModRoot()
    {
        var root = Environment.GetEnvironmentVariable("PERIAPSIS_MOD_CORPUS");
        return root is not null && Directory.Exists(Path.Combine(root, "GameData", "DMagicOrbitalScience")) ? root : null;
    }

    private static bool IsDMagicPart(PartDefinition p) => p.SourceNode.SourceFile is { } f && f.StartsWith("DMagicOrbitalScience/", StringComparison.OrdinalIgnoreCase);

    private const string PartText = """
        PART
        {
            name = dm.test
            title = Test
            category = Science
            mass = 0.1
            MODULE
            {
                name = DMModuleScienceAnimate
                animationName = shutterDeploy
                experimentID = dmRadiometerScan
                customFailMessage = Only from high orbit.
                startEventGUIName = Deploy Scanners
                experimentActionName = Log Irradiance Scan
                rerunnable = True
                xmitDataScalar = 0.5
                dataIsCollectable = True
                usageReqMaskExternal = 8
                interactionRange = 1.2
                experimentLimit = 4
            }
            MODULE
            {
                name = DMReconScope
                experimentID = dmReconScan
            }
            MODULE
            {
                name = DMSoilMoisture
                noScience = True
                experimentID = dmSoilMoisture
            }
            MODULE
            {
                name = DMMagBoomModule
            }
            MODULE
            {
                name = DMEnviroSensor
                sensorType = TEMP
            }
        }
        """;

    [Fact]
    public void The_dmagic_science_modules_are_registered()
    {
        foreach (var name in new[]
                 {
                     "DMModuleScienceAnimate", "DMUniversalStorageScience", "DMSoilMoisture", "DMUniversalStorageSoilMoisture", "DMSolarCollector", "DMUniversalStorageSolarCollector", "DMRoverGooMat",
                     "DMXRayDiffract", "DMBioDrill", "DMBathymetry", "DMReconScope", "DMSIGINT", "DMMagBoomModule", "DMEnviroSensor",
                     "DMAnomalyScanner", "DMAsteroidScanner", "DMSeismicHammer", "DMSeismicSensor",
                 })
            Assert.True(ModuleBehaviourRegistry.TryGet(name, out _), name);
        var catalogue = PartCatalogue.FromText(PartText);
        Assert.Empty(catalogue.Modules.UnsupportedOf(catalogue.ByName["dm_test"]));
    }

    [Fact]
    public void An_animate_module_becomes_a_stock_experiment_with_its_keys_and_a_deploy_clip()
    {
        var part = PartCatalogue.FromText(PartText).ByName["dm_test"];
        var modules = ScienceExperimentModules.ReadPart(part);
        // The animate module and the recon scope make one experiment each; the soil probe flagged noScience makes none.
        Assert.Equal(new[] { "dmRadiometerScan", "dmReconScan" }, modules.Select(m => m.ExperimentId).ToArray());
        var m0 = modules[0];
        Assert.True(m0.Rerunnable);
        Assert.True(m0.DataIsCollectable);
        Assert.Equal(0.5, m0.TransmitScalar!.Value, 9);
        Assert.Equal(8, m0.UsageReqMaskExternal);
        Assert.Equal(-1, m0.UsageReqMaskInternal); // absent: the mod's default lets anyone aboard run it
        Assert.Equal(1.2, m0.InteractionRange!.Value, 9);
        Assert.Equal("Log Irradiance Scan", m0.ExperimentActionName);
        Assert.Equal("Only from high orbit.", m0.CustomFailMessage);
        Assert.Null(m0.Rule);
        Assert.Equal(5.0, ScienceModuleRules.SpaceScale(modules[1].Rule), 9);
        var clip = AnimateGenericDeployClip(part);
        Assert.Equal("shutterDeploy", clip);
    }

    private static string BoomText(string extra) => $$"""
        PART
        {
            name = dm.boom
            title = Boom
            category = Science
            mass = 0.1
            MODULE
            {
                name = DMModuleScienceAnimate
                animationName = magBoom
                experimentID = magScan
                endEventGUIName = Retract Magnetometer
                toggleEventGUIName = Toggle Magnetometer
                {{extra}}
            }
        }
        """;

    /// <summary>Plan 1613: a module's totalScienceLevel (the small recon scope sets 0.5) scales the result it files; absent or 1 leaves it whole.</summary>
    [Fact]
    public void A_total_science_level_becomes_the_result_scale_of_the_stock_experiment()
    {
        var half = ScienceExperimentModules.ReadPart(PartCatalogue.FromText(BoomText("totalScienceLevel = 0.5")).ByName["dm_boom"]);
        Assert.Equal(0.5, Assert.Single(half).ResultScale, 9);
        var whole = ScienceExperimentModules.ReadPart(PartCatalogue.FromText(BoomText("totalScienceLevel = 1")).ByName["dm_boom"]);
        Assert.Equal(1.0, Assert.Single(whole).ResultScale, 9);
        var absent = ScienceExperimentModules.ReadPart(PartCatalogue.FromText(BoomText("")).ByName["dm_boom"]);
        Assert.Equal(1.0, Assert.Single(absent).ResultScale, 9);
    }

    /// <summary>Plan 1548: the boom's config shows only the toggle event; the part still plays back (no A/B cubes needed), by the mod's published rule.</summary>
    [Fact]
    public void An_animate_module_that_shows_a_toggle_or_end_event_can_be_retracted_by_hand()
    {
        var shown = PartCatalogue.FromText(BoomText("showEndEvent = false\nshowStartEvent = false\nshowToggleEvent = true")).ByName["dm_boom"];
        Assert.True(Periapsis.Sim.Craft.AnimateGenericDeploy.IsToggleable(shown, null));
        Assert.Equal("Retract Magnetometer", Periapsis.Sim.Craft.AnimateGenericDeploy.ButtonLabel(shown, atFullTime: true));
        Assert.Equal("Toggle Magnetometer", Periapsis.Sim.Craft.AnimateGenericDeploy.ActionLabel(shown, "x"));
        // The mod's defaults: the end event is shown, the toggle is not.
        Assert.True(Periapsis.Sim.Craft.AnimateGenericDeploy.IsToggleable(PartCatalogue.FromText(BoomText("")).ByName["dm_boom"], null));
        Assert.False(Periapsis.Sim.Craft.AnimateGenericDeploy.IsToggleable(PartCatalogue.FromText(BoomText("showEndEvent = false")).ByName["dm_boom"], null));
    }

    /// <summary>Plan 1571: a one-way or one-shot clip with the Deploy button shown (the SIGINT dishes, the drills) is deployed by hand in flight, once, and is spent after; with showStartEvent off it is not.</summary>
    [Fact]
    public void A_one_shot_animate_module_is_deployed_by_hand_once_and_never_retracted()
    {
        foreach (var rule in new[] { "oneShot = true", "oneWayAnimation = true" })
        {
            var part = PartCatalogue.FromText(BoomText(rule + "\nstartEventGUIName = Deploy Dish")).ByName["dm_boom"];
            Assert.True(Periapsis.Sim.Craft.AnimateGenericDeploy.IsToggleable(part, null), rule);
            Assert.True(Periapsis.Sim.Craft.AnimateGenericDeploy.IsOneShot(part), rule);
            Assert.Equal("Deploy Dish", Periapsis.Sim.Craft.AnimateGenericDeploy.ButtonLabel(part, atFullTime: false));
            var hidden = PartCatalogue.FromText(BoomText(rule + "\nshowStartEvent = false")).ByName["dm_boom"];
            Assert.False(Periapsis.Sim.Craft.AnimateGenericDeploy.IsToggleable(hidden, null), rule);
            Assert.False(Periapsis.Sim.Craft.AnimateGenericDeploy.IsOneShot(hidden), rule);
        }
        // A part that goes both ways is not one-shot.
        Assert.False(Periapsis.Sim.Craft.AnimateGenericDeploy.IsOneShot(PartCatalogue.FromText(BoomText("")).ByName["dm_boom"]));
    }

    private static string DishText(string transmitterExtra) => $$"""
        PART
        {
            name = dm.dish
            title = Dish
            category = Science
            mass = 0.1
            MODULE
            {
                name = DMSIGINT
                animationName = dishDeploy
                oneShot = true
                experimentID = dmSIGINT
            }
            MODULE
            {
                name = ModuleDataTransmitter
                antennaType = RELAY
                packetInterval = 0.1
                packetSize = 2
                packetResourceCost = 25
                {{transmitterExtra}}
            }
        }
        """;

    /// <summary>Plan 1571: an antenna tied to the part's deploy clip (DeployFxModules beside a module that drives the animation) works only while deployed; one with no such key always works.</summary>
    [Fact]
    public void A_transmitter_that_names_a_deploy_module_follows_the_parts_animation()
    {
        Assert.True(ModuleBehaviourRegistry.TransmitterFollowsPartAnimation(PartCatalogue.FromText(DishText("DeployFxModules = 0")).ByName["dm_dish"]));
        Assert.False(ModuleBehaviourRegistry.TransmitterFollowsPartAnimation(PartCatalogue.FromText(DishText("")).ByName["dm_dish"]));
    }

    private static string? AnimateGenericDeployClip(PartDefinition part) =>
        Periapsis.Sim.Craft.AnimateGenericDeploy.FindModule(part)?.GetValues("animationName") is { Count: > 0 } v ? v[0] : null;

    [Fact]
    public void The_situation_rules_read_the_published_numbers()
    {
        Assert.Equal(1.0, ScienceModuleRules.SpaceScale(null), 9);
        Assert.Equal(10.0, ScienceModuleRules.SpaceScale("space-scale:10"), 9);
        Assert.Equal(1.0, ScienceModuleRules.SpaceScale("space-scale:oops"), 9);
        Assert.True(ScienceModuleRules.IsBathymetry("bathymetry"));
        Assert.Null(ScienceModuleRules.BodyRefusal(null, "Anywhere", false));
        Assert.Null(ScienceModuleRules.BodyRefusal(Periapsis.Mod.DMagic.DMagicScienceModules.BioDrillRule, "Anywhere", true));
        Assert.Null(ScienceModuleRules.BodyRefusal(Periapsis.Mod.DMagic.DMagicScienceModules.BioDrillRule, "Bop", false));
        Assert.NotNull(ScienceModuleRules.BodyRefusal(Periapsis.Mod.DMagic.DMagicScienceModules.BioDrillRule, "Mun", false));
    }

    // ---- the modded copy ------------------------------------------------------------------------------------------------------------

    [InstallFact]
    [Trait("Tier", "Install")]
    public void Census_of_the_DMagic_parts_on_the_modded_copy()
    {
        if (ModRoot() is not { } root)
            return;
        var catalogue = PartCatalogue.FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(root)).Catalogue;
        var parts = catalogue.Parts.Where(IsDMagicPart).ToList();
        var broken = parts.Where(p => catalogue.Modules.UnsupportedOf(p).Count > 0).ToList();
        var names = broken.SelectMany(p => catalogue.Modules.UnsupportedOf(p)).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
        var experiments = parts.Sum(p => ScienceExperimentModules.ReadPart(p).Count);
        _out.WriteLine($"DMagic parts {parts.Count}; with an unsupported module {broken.Count} (before: 36); working {parts.Count - broken.Count}; experiment modules {experiments}; unsupported names: {string.Join(", ", names)}");
        Assert.Empty(names);
        // Every experiment module names an experiment the mod defines.
        var defs = ExperimentCatalogue.FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(root));
        foreach (var part in parts)
            foreach (var m in ScienceExperimentModules.ReadPart(part))
                Assert.True(defs.Find(m.ExperimentId) is not null, part.Name + " " + m.ExperimentId);
        Assert.Equal(parts.Count, parts.Count - broken.Count);
    }

    private static string CraftText(string child, bool above) =>
        "ship = DM Test\nversion = periapsis-test\ntype = VAB\n\n"
        + "PART\n{\n\tpart = mk1pod.v2_100\n\tpos = 0,0,0\n\trot = 0,0,0,1\n\tlink = " + child + "_200\n\tattN = " + (above ? "top" : "bottom") + "," + child + "_200_0|0|0\n}\n\n"
        + "PART\n{\n\tpart = " + child + "_200\n\tpos = 0," + (above ? "0.84" : "-1.0") + ",0\n\trot = 0,0,0,1\n\tlink = mk1pod.v2_100\n\tattN = " + (above ? "bottom" : "top") + ",mk1pod.v2_100_0|0|0\n}\n";

    private static readonly object DataGate = new();
    private static BootstrapData? _modData;

    // The install-wide reads of the modded copy, made once for the three flights (a read is over a minute).
    private static BootstrapData ModData(string root)
    {
        lock (DataGate)
            return _modData ??= BootstrapData.Fresh(root, parallel: false);
    }

    private static DemoFreePlaySession? Pad(string child, bool above)
    {
        if (ModRoot() is not { } root)
            return null;
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-dm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craft = Path.Combine(dir, "dm.craft");
        File.WriteAllText(craft, CraftText(child, above));
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = craft, Data = ModData(root), SpawnOnPad = true,
        });
        return result.Session;
    }

    private static void Run(DemoFreePlaySession s, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            s.Step(0.02);
    }

    private static string PartOf(DemoFreePlaySession s, string partName) => s.World.Vessels[0].AssemblyParts!.First(p => p.PartName == partName).PartInstanceId;

    /// <summary>End to end on the modded copy: a magnetometer boom runs on the pad (its own stored data and subject), and a high-orbit-only radiometer refuses with its own message until it is high.</summary>
    [InstallFact]
    [Trait("Tier", "Install")]
    public void Install_a_dmagic_experiment_runs_on_the_pad_and_a_high_orbit_one_waits_for_orbit()
    {
        var mag = Pad("dmmagBoom", above: true);
        if (mag is null)
            return;
        Run(mag, 2);
        var boom = PartOf(mag, "dmmagBoom");
        Assert.Null(mag.ExperimentRunRefusal(0, boom, 0));
        Assert.Null(mag.RunExperiment(0, boom, 0));
        var data = mag.ScienceStateOf(0, boom).Module(0).Data!;
        _out.WriteLine(data.SubjectId + " amount " + data.Amount);
        Assert.StartsWith("magScan@KerbinSrfLandedLaunchPad", data.SubjectId);
        Assert.Equal(ActionText.HoldsResult, mag.ExperimentRunRefusal(0, boom, 0));

        var gore = Pad("dmGoreSat", above: true)!;
        Run(gore, 2);
        var sat = PartOf(gore, "dmGoreSat");
        Assert.Equal("This instrument is only suitable for use from high orbit.", gore.ExperimentRunRefusal(0, sat, 0));
        var home = gore.DebugBodies().First(b => b.Name == "Kerbin");
        Assert.True(gore.DebugSetCircularOrbit(home.Id, 500_000, out var message), message);
        Run(gore, 1);
        Assert.Null(gore.RunExperiment(0, sat, 0));
        Assert.Equal("dmRadiometerScan@KerbinInSpaceHigh", gore.ScienceStateOf(0, sat).Module(0).Data!.SubjectId);
    }

    /// <summary>Plan 1596: on the modded copy the anomaly scanner runs only near an anomaly or named place, and a seismic hammer alone files its base score (0.4 of the full value).</summary>
    [InstallFact]
    [Trait("Tier", "Install")]
    public void Install_the_anomaly_scanner_and_the_seismic_hammer_run_on_the_pad()
    {
        var anomaly = Pad("dmAnomScanner", above: true);
        if (anomaly is null)
            return;
        Run(anomaly, 2);
        var scanner = PartOf(anomaly, "dmAnomScanner");
        var why = anomaly.ExperimentRunRefusal(0, scanner, 0);
        _out.WriteLine("anomaly scanner on the pad: " + (why ?? "runs"));
        // The pad is far from every named place but its own: either the scan runs under a place's name or it refuses for want of a signal.
        if (why is null)
        {
            Assert.Null(anomaly.RunExperiment(0, scanner, 0));
            Assert.StartsWith("AnomalyScan@KerbinSrfLanded", anomaly.ScienceStateOf(0, scanner).Module(0).Data!.SubjectId);
        }
        else
            Assert.Equal("no anomalous signal within range", why);

        var hammer = Pad("dmSeismicHammer", above: true)!;
        Run(hammer, 2);
        var h = PartOf(hammer, "dmSeismicHammer");
        Assert.Null(hammer.RunExperiment(0, h, 0));
        var data = hammer.ScienceStateOf(0, h).Module(0).Data!;
        _out.WriteLine(data.SubjectId + " amount " + data.Amount);
        Assert.StartsWith("dmseismicHammer@KerbinSrfLanded", data.SubjectId);
        Assert.Equal(20.0 * 3.0 * 0.4, data.Amount, 6);
    }

    /// <summary>Plan 1548: the modded copy's magnetometer boom deploys with its experiment and the part window and the action group offer to retract it.</summary>
    [InstallFact]
    [Trait("Tier", "Install")]
    public void Install_the_magnetometer_boom_can_be_retracted_after_it_deployed()
    {
        var s = Pad("dmmagBoom", above: true);
        if (s is null)
            return;
        Run(s, 2);
        var boom = PartOf(s, "dmmagBoom");
        Assert.Null(s.RunExperiment(0, boom, 0));
        Run(s, 6);
        Assert.Equal(Periapsis.Sim.Craft.DeployPhase.Extended, s.World.Vessels[0].DeployStates![boom].Phase);
        var toggle = Assert.Single(s.GetAvailableActions(0, boom), a => a.ActionId == DemoFreePlaySession.ActionToggleAnimation);
        Assert.Equal("Retract Magnetometer", toggle.Label);
        Assert.True(toggle.Enabled);
        Assert.Null(s.ExecuteAction(0, boom, DemoFreePlaySession.ActionToggleAnimation));
        Assert.Equal(Periapsis.Sim.Craft.DeployPhase.Retracting, s.World.Vessels[0].DeployStates![boom].Phase);
        Run(s, 6);
        Assert.Equal(Periapsis.Sim.Craft.DeployPhase.Retracted, s.World.Vessels[0].DeployStates![boom].Phase);
        Assert.Equal("Deploy Magnetometer", Assert.Single(s.GetAvailableActions(0, boom), a => a.ActionId == DemoFreePlaySession.ActionToggleAnimation).Label);
    }

    /// <summary>
    /// Plan 1559: the modded copy's magnetometer boom draws nothing while it is stowed (it took the SCANsat ore scanner's 0.5 EC/s from launch) and offers no scanner Start/Stop; deployed, the scanner's
    /// 0.5 and the boom module's 0.05 EC/s run, the scanner can be stopped, and retracting stops both again.
    /// </summary>
    [InstallFact]
    [Trait("Tier", "Install")]
    public void Install_the_magnetometer_boom_draws_charge_only_while_deployed()
    {
        var s = Pad("dmmagBoom", above: true);
        if (s is null)
            return;
        Run(s, 3);
        var boom = PartOf(s, "dmmagBoom");
        var stowedDraw = s.LastEcDrawRate;
        _out.WriteLine("stowed draw " + stowedDraw);
        Assert.True(stowedDraw < 0.01, "stowed draw " + stowedDraw);
        Assert.DoesNotContain(s.GetAvailableActions(0, boom), a => a.ActionId.StartsWith(DemoFreePlaySession.ActionModulePrefix, StringComparison.Ordinal));

        Assert.Null(s.RunExperiment(0, boom, 0));
        Run(s, 6);
        Assert.Equal(Periapsis.Sim.Craft.DeployPhase.Extended, s.World.Vessels[0].DeployStates![boom].Phase);
        var deployedDraw = s.LastEcDrawRate - stowedDraw;
        _out.WriteLine("deployed draw above the pod's " + deployedDraw);
        Assert.Equal(0.55, deployedDraw, 0.01); // the scanner's 0.5 and the boom module's 0.05
        var stop = Assert.Single(s.GetAvailableActions(0, boom), a => a.ActionId.EndsWith(":StopScan", StringComparison.Ordinal));
        Assert.Null(s.ExecuteAction(0, boom, stop.ActionId));
        Run(s, 1);
        Assert.Equal(0.05, s.LastEcDrawRate - stowedDraw, 0.01); // the boom module alone

        Assert.Null(s.ExecuteAction(0, boom, DemoFreePlaySession.ActionToggleAnimation));
        Run(s, 6);
        Assert.Equal(Periapsis.Sim.Craft.DeployPhase.Retracted, s.World.Vessels[0].DeployStates![boom].Phase);
        Assert.Equal(0.0, s.LastEcDrawRate - stowedDraw, 0.005);
        Assert.DoesNotContain(s.GetAvailableActions(0, boom), a => a.ActionId.StartsWith(DemoFreePlaySession.ActionModulePrefix, StringComparison.Ordinal));
    }

    /// <summary>
    /// Plan 1571: the SIGINT dish (modded copy) offers Deploy Dish in flight; stowed it relays nothing and cannot send; once out it relays, and the one-shot button is spent (no retract).
    /// </summary>
    [InstallFact]
    [Trait("Tier", "Install")]
    public void Install_the_sigint_dish_deploys_in_flight_and_relays_only_when_out()
    {
        var s = Pad("dmSIGINT.Small", above: false);
        if (s is null)
            return;
        Run(s, 2);
        var dish = PartOf(s, "dmSIGINT_Small"); // a part name's dot is an underscore once the craft is built
        var phase = () => s.World.Vessels[0].DeployStates![dish].Phase;
        Assert.Equal(Periapsis.Sim.Craft.DeployPhase.Retracted, phase());
        var stowed = s.AntennaSummaryOf(0);
        var stowedDish = Assert.Single(stowed.Antennas, a => a.PartId == dish);
        _out.WriteLine("stowed: " + stowed.DebugLine + " active " + stowedDish.Active);
        Assert.False(stowedDish.Active);
        Assert.Equal(0, stowed.Relay.Count);
        var data = new Periapsis.Sim.Science.ScienceData("dmSIGINT@KerbinInSpaceLow", "dmSIGINT", "x", 1.0, 1.0, 1.0, "r", "Kerbin", ScienceSituation.InSpaceLow);
        Assert.Equal("the antenna is not extended", s.TransmitRefusal(0, data, dish));

        var toggle = Assert.Single(s.GetAvailableActions(0, dish), a => a.ActionId == DemoFreePlaySession.ActionToggleAnimation);
        Assert.Equal("Deploy Dish", toggle.Label);
        Assert.True(toggle.Enabled);
        Assert.Null(s.ExecuteAction(0, dish, DemoFreePlaySession.ActionToggleAnimation));
        Run(s, 12);
        Assert.Equal(Periapsis.Sim.Craft.DeployPhase.Extended, phase());
        var deployed = s.AntennaSummaryOf(0);
        _out.WriteLine("deployed: " + deployed.DebugLine);
        Assert.True(Assert.Single(deployed.Antennas, a => a.PartId == dish).Active);
        Assert.True(deployed.HasRelay);
        Assert.True(deployed.Relay.CombinedMetres > 1e9);
        var after = Assert.Single(s.GetAvailableActions(0, dish), a => a.ActionId == DemoFreePlaySession.ActionToggleAnimation);
        Assert.False(after.Enabled); // "cannot be retracted"
        Assert.NotNull(s.ExecuteAction(0, dish, DemoFreePlaySession.ActionToggleAnimation));
        Assert.Equal(Periapsis.Sim.Craft.DeployPhase.Extended, phase());
    }

    /// <summary>Plan 1571, the census of the gap: every DMagic part whose Deploy button the mod shows for a one-way clip has a flight toggle now; the three SIGINT dishes also tie their relay to it, and the recon scopes need none (their button is hidden).</summary>
    [InstallFact]
    [Trait("Tier", "Install")]
    public void Install_every_dmagic_one_way_deploy_part_has_a_flight_toggle()
    {
        if (ModRoot() is not { } root)
            return;
        var catalogue = PartCatalogue.FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(root)).Catalogue;
        var oneWay = new List<string>();
        foreach (var part in catalogue.Parts.Where(IsDMagicPart))
        {
            var animate = Periapsis.Sim.Craft.AnimateGenericDeploy.FindModule(part);
            if (animate is null || !Periapsis.Sim.Craft.AnimateGenericDeploy.IsOneShot(part))
                continue;
            oneWay.Add(part.Name);
            Assert.True(Periapsis.Sim.Craft.AnimateGenericDeploy.IsToggleable(part, null), part.Name);
        }
        _out.WriteLine("one-way deploy parts: " + string.Join(", ", oneWay));
        foreach (var name in new[] { "dmSIGINT", "dmSIGINT.End", "dmSIGINT.Small" })
        {
            Assert.Contains(name, oneWay);
            Assert.True(ModuleBehaviourRegistry.TransmitterFollowsPartAnimation(catalogue.ByName[name.Replace('.', '_')]), name);
        }
        Assert.DoesNotContain("dmReconSmall", oneWay);
        Assert.DoesNotContain("dmReconLarge", oneWay);
    }

    /// <summary>The recon scope counts five times the body's space threshold as "in space low": a place that is in space high for any other experiment.</summary>
    [InstallFact]
    [Trait("Tier", "Install")]
    public void Install_the_recon_scope_files_under_in_space_low_up_to_five_thresholds()
    {
        var s = Pad("dmReconSmall", above: false);
        if (s is null)
            return;
        Run(s, 2);
        var recon = PartOf(s, "dmReconSmall");
        Assert.NotNull(s.ExperimentRunRefusal(0, recon, 0)); // on the ground the scan (in space low only) cannot run
        var home = s.DebugBodies().First(b => b.Name == "Kerbin");
        Assert.True(s.DebugSetCircularOrbit(home.Id, 600_000, out var message), message);
        Run(s, 1);
        Assert.Equal(ScienceSituation.InSpaceHigh, s.CurrentScienceSituation()); // 600 km is above Kerbin's 250 km threshold
        Assert.Null(s.RunExperiment(0, recon, 0));
        Assert.Equal("dmReconScan@KerbinInSpaceLow", s.ScienceStateOf(0, recon).Module(0).Data!.SubjectId);
    }
}
