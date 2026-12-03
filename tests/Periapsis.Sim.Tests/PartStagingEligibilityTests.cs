// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

public class PartStagingEligibilityTests
{
    private static PartDefinition Part(string moduleBlock) => PartDefinition.Parse(
        "PART\n{\n"
        + "name = test_part\n"
        + "mass = 1.0\n"
        + moduleBlock
        + "\n}\n");

    [Theory]
    [InlineData("ModuleEngines")]
    [InlineData("ModuleEnginesFX")]
    [InlineData("MultiModeEngine")]
    [InlineData("ModuleDecouple")]
    [InlineData("ModuleAnchoredDecoupler")]
    [InlineData("LaunchClamp")]
    [InlineData("ModuleParachute")]
    [InlineData("ModuleProceduralFairing")]
    [InlineData("ModuleServiceModule")]
    public void HasStageAction_true_for_every_stage_action_module(string moduleName)
    {
        var part = Part($"MODULE\n{{\nname = {moduleName}\n}}\n");
        Assert.True(PartStagingEligibility.HasStageAction(part));
    }

    [Theory]
    [InlineData("ModuleDeployableSolarPanel")] // action-group candidate, not staging
    [InlineData("ModuleWheelDeployment")]
    [InlineData("ModuleDeployableAntenna")]
    [InlineData("ModuleLight")] // noise — appears on command pods for cabin lighting
    [InlineData("ModuleGimbal")] // engine satellite, never independently staged
    [InlineData("ModuleAlternator")]
    [InlineData("ModuleCommand")] // dead mass for staging purposes
    public void HasStageAction_false_for_non_staging_modules(string moduleName)
    {
        var part = Part($"MODULE\n{{\nname = {moduleName}\nstagingEnabled = True\n}}\n");
        Assert.False(PartStagingEligibility.HasStageAction(part));
    }

    [Fact]
    public void HasStageAction_false_when_part_has_no_modules()
    {
        var part = Part(string.Empty);
        Assert.False(PartStagingEligibility.HasStageAction(part));
    }

    [Fact]
    public void HasStageAction_true_when_any_of_several_modules_qualifies()
    {
        var part = Part(
            "MODULE\n{\nname = ModuleGimbal\n}\n"
            + "MODULE\n{\nname = ModuleEngines\n}\n"
            + "MODULE\n{\nname = ModuleAlternator\n}\n");
        Assert.True(PartStagingEligibility.HasStageAction(part));
    }

    [Theory]
    [InlineData("ModuleDeployableSolarPanel")]
    [InlineData("ModuleDeployableAntenna")]
    public void IsActionGroupCandidate_true_for_animated_deploy_modules_with_animationName(string moduleName)
    {
        // Matches every genuinely deployable panel/antenna checked in the reference install
        // (Gigantor, 1x6SolarPanels, commsAntennaDTS-M1, HG-5, ...): an animationName key.
        var part = Part($"MODULE\n{{\nname = {moduleName}\nanimationName = Deploy\n}}\n");
        Assert.True(PartStagingEligibility.IsActionGroupCandidate(part));
    }

    [Theory]
    [InlineData("ModuleDeployableSolarPanel")] // OX-STAT: "no sun-tracking or deployment mechanics"
    [InlineData("ModuleDeployableAntenna")]
    public void IsActionGroupCandidate_false_for_static_variant_without_animationName(string moduleName)
    {
        // radialFlatSolarPanel.cfg (OX-STAT) carries ModuleDeployableSolarPanel with no
        // animationName key at all — confirmed directly in the reference install's stock
        // GameData (11 ModuleDeployableSolarPanel parts total, 2 without animationName).
        var part = Part($"MODULE\n{{\nname = {moduleName}\nisTracking = false\nisBreakable = false\n}}\n");
        Assert.False(PartStagingEligibility.IsActionGroupCandidate(part));
    }

    [Fact]
    public void IsDeployableRadiator_requires_animationName()
    {
        // Plan 074: radiators deploy like antennas (docs/21 §2.1); the same animationName test.
        Assert.True(PartStagingEligibility.IsDeployableRadiator(
            Part("MODULE\n{\nname = ModuleDeployableRadiator\nanimationName = Deploy\n}\n")));
        Assert.False(PartStagingEligibility.IsDeployableRadiator(
            Part("MODULE\n{\nname = ModuleDeployableRadiator\n}\n")));
        Assert.False(PartStagingEligibility.IsDeployableRadiator(
            Part("MODULE\n{\nname = ModuleDeployableAntenna\nanimationName = Deploy\n}\n")));
    }

    [Fact]
    public void IsActionGroupCandidate_true_for_wheel_deployment_module_alone()
    {
        // Unlike solar panels/antennas, ModuleWheelDeployment presence alone is the whole
        // signal — confirmed present on landingLegLT-1/2/5, absent from GearFixed/GearFree.
        var part = Part("MODULE\n{\nname = ModuleWheelDeployment\n}\n");
        Assert.True(PartStagingEligibility.IsActionGroupCandidate(part));
    }

    [Theory]
    [InlineData("ModuleEngines")] // primary, not a secondary/action-group candidate
    [InlineData("ModuleDecouple")]
    [InlineData("ModuleParachute")]
    [InlineData("ModuleGimbal")] // neither set
    [InlineData("ModuleCommand")]
    [InlineData("ModuleLight")] // noise — appears on command pods for cabin lighting, dropped
    [InlineData("ModuleGenerator")] // not animated/deployed — dropped from the narrowed set
    [InlineData("ModuleRCS")]
    [InlineData("ModuleReactionWheel")]
    [InlineData("ModuleLiftingSurface")]
    [InlineData("ModuleAnimateGeneric")] // too broad/cosmetic on its own — dropped
    [InlineData("ModuleWheelBase")] // shared by every wheel/leg, static or not — not the signal
    [InlineData("ModuleWheelSuspension")]
    public void IsActionGroupCandidate_false_for_primary_and_dead_mass_modules(string moduleName)
    {
        var part = Part($"MODULE\n{{\nname = {moduleName}\n}}\n");
        Assert.False(PartStagingEligibility.IsActionGroupCandidate(part));
    }

    [Fact]
    public void IsActionGroupCandidate_false_when_part_has_no_modules()
    {
        var part = Part(string.Empty);
        Assert.False(PartStagingEligibility.IsActionGroupCandidate(part));
    }

    [Theory]
    [InlineData("ModuleEngines")]
    [InlineData("ModuleEnginesFX")]
    [InlineData("MultiModeEngine")]
    public void IsEngine_true_for_engine_modules(string moduleName)
    {
        var part = Part($"MODULE\n{{\nname = {moduleName}\n}}\n");
        Assert.True(PartStagingEligibility.IsEngine(part));
        Assert.False(PartStagingEligibility.IsDecouplerOrClamp(part));
    }

    [Theory]
    [InlineData("ModuleDecouple")]
    [InlineData("ModuleAnchoredDecoupler")]
    [InlineData("LaunchClamp")]
    public void IsDecouplerOrClamp_true_for_decoupler_modules(string moduleName)
    {
        var part = Part($"MODULE\n{{\nname = {moduleName}\n}}\n");
        Assert.True(PartStagingEligibility.IsDecouplerOrClamp(part));
        Assert.False(PartStagingEligibility.IsEngine(part));
    }

    [Fact]
    public void IsEngine_and_IsDecouplerOrClamp_false_for_unrelated_modules()
    {
        var part = Part("MODULE\n{\nname = ModuleParachute\n}\n");
        Assert.False(PartStagingEligibility.IsEngine(part));
        Assert.False(PartStagingEligibility.IsDecouplerOrClamp(part));
    }

    [Fact]
    public void IsParachute_true_for_parachute_module()
    {
        var part = Part("MODULE\n{\nname = ModuleParachute\n}\n");
        Assert.True(PartStagingEligibility.IsParachute(part));
        Assert.False(PartStagingEligibility.IsEngine(part));
        Assert.False(PartStagingEligibility.IsDecouplerOrClamp(part));
    }

    [Theory]
    [InlineData("ModuleEngines")]
    [InlineData("ModuleDecouple")]
    [InlineData("ModuleGimbal")]
    public void IsParachute_false_for_non_parachute_modules(string moduleName)
    {
        var part = Part($"MODULE\n{{\nname = {moduleName}\n}}\n");
        Assert.False(PartStagingEligibility.IsParachute(part));
    }

    [Fact]
    public void Renamed_launch_clamp_stages_like_the_stock_one()
    {
        // Plan 1844: a part-replacement mod renames the clamp module (ModuleRestockLaunchClamp) but keeps the tower transforms; it releases on its stage.
        var renamed = Part("MODULE\n{\nname = ModuleRestockLaunchClamp\ntrf_towerStretch_name = obj_stretch\ntrf_anchor_name = obj_ground\n}\n");
        var stock = Part("MODULE\n{\nname = LaunchClamp\n}\n");
        Assert.True(PartStagingEligibility.IsDecouplerOrClamp(renamed));
        Assert.True(PartStagingEligibility.IsStagedDecouplerOrClamp(renamed));
        Assert.True(PartStagingEligibility.HasStageAction(renamed));
        Assert.Equal(PartStagingEligibility.IsDecouplerOrClamp(stock), PartStagingEligibility.IsDecouplerOrClamp(renamed));
    }

    [Fact]
    public void Renamed_launch_clamp_with_staging_off_is_not_staged_by_default()
    {
        var part = Part("MODULE\n{\nname = ModuleRestockLaunchClamp\ntrf_towerStretch_name = obj_stretch\ntrf_anchor_name = obj_ground\nstagingEnabled = False\n}\n");
        Assert.True(PartStagingEligibility.IsDecouplerOrClamp(part));
        Assert.False(PartStagingEligibility.IsStagedDecouplerOrClamp(part));
        Assert.False(PartStagingEligibility.HasStageAction(part));
    }
}
