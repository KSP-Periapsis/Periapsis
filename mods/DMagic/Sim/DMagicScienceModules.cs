// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Mods;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Science;

namespace Periapsis.Mod.DMagic;

/// <summary>Plan 1522 (ADR-019): DMagic Orbital Science's registration.</summary>
public sealed class DMagicMod : IPeriapsisMod
{
    /// <inheritdoc />
    public string Name => "DMagic Orbital Science";

    /// <inheritdoc />
    public IReadOnlyList<ModuleBehaviourDefinition> Modules => DMagicScienceModules.All;

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModNote> CompatibilityNotes { get; } = new Dictionary<string, ModNote>(StringComparer.OrdinalIgnoreCase)
    {
        ["DMagicOrbitalScience"] = new(ModStatus.WorksWithGaps, "36 of 36 parts work. Gaps `[H]`: animation timing, several stored samples, asteroid reports, bathymetry depth always Shallow, the anomaly scanner's distance hints, seismic pods count whether armed or not, the asteroid scan has no rock type and takes its chord from the distance between two scanners on a craft that holds the rock, DMagic's own contract types.", "1476, 1596"),
    };

    private const string Pack = "DMagic Orbital Science";
    private const string SameKeys = "the DMModuleScienceAnimate keys";

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModuleDocNote> ModuleNotes { get; } = new Dictionary<string, ModuleDocNote>(StringComparer.Ordinal)
    {
        ["DMModuleScienceAnimate"] = new(Pack, "Stock equivalent: a stock experiment (the keys it shares are copied) plus a deploy clip the experiment opens and the reset closes; animation timing, several stored samples and asteroid reports are not read", "experimentID, animationName, xmitDataScalar, dataIsCollectable, rerunnable, usageReqMaskInternal, usageReqMaskExternal, interactionRange, experimentActionName, resetActionName, collectActionName, customFailMessage"),
        ["DMUniversalStorageScience"] = new(Pack, "Same as DMModuleScienceAnimate (the ray transform for the storage rack is cosmetic)", SameKeys),
        ["DMSoilMoisture"] = new(Pack, "Same as DMModuleScienceAnimate (the transmission switch and dish spin are cosmetic); noScience makes it only an antenna", SameKeys + ", noScience"),
        ["DMUniversalStorageSoilMoisture"] = new(Pack, "Same as DMSoilMoisture", SameKeys + ", noScience"),
        ["DMSolarCollector"] = new(Pack, "Same as DMModuleScienceAnimate (the looping clip is not played)", SameKeys),
        ["DMUniversalStorageSolarCollector"] = new(Pack, "Same as DMSolarCollector", SameKeys),
        ["DMRoverGooMat"] = new(Pack, "Same as DMModuleScienceAnimate (the sample clips are not played)", SameKeys),
        ["DMXRayDiffract"] = new(Pack, "Same as DMModuleScienceAnimate; the drill's ground contact is the experiment's landed situation", SameKeys),
        ["DMBioDrill"] = new(Pack, "As DMModuleScienceAnimate, refused over an airless body unless it is one of seven the mod's code names; the doubling of the value at one of them is not applied", SameKeys),
        ["DMBathymetry"] = new(Pack, "As DMModuleScienceAnimate with the mod's situation: splashed in the sea, in space high elsewhere, the biome with a Shallow suffix (part depth is not simulated)", SameKeys),
        ["DMReconScope"] = new(Pack, "As DMModuleScienceAnimate with in space low reaching five times the body's space threshold; the planet scan for contracts is not applied", SameKeys),
        ["DMSIGINT"] = new(Pack, "As DMModuleScienceAnimate with in space low reaching ten times the body's space threshold; the Deploy Dish button works in flight once (a one-shot clip is never retracted, a reset leaves it out) and the part's relay (`DeployFxModules`) works only while it is out; breaking of the dish and the survey contracts are not applied", SameKeys),
        ["DMAnomalyScanner"] = new(Pack, "As DMModuleScienceAnimate; runs only within 250 m of a surface anomaly or named place, filed under its name (the first biome); the distance hints from further out are not given", SameKeys),
        ["DMAsteroidScanner"] = new(Pack, "As DMModuleScienceAnimate; runs on a craft that holds an asteroid with two scanners on it, in space low; the result is the share the distance between the two scanners makes of the rock's size class width (4, 8, 14, 20, 26, 40 m); the rock's type is not simulated", SameKeys),
        ["DMSeismicHammer"] = new(Pack, "As DMModuleScienceAnimate on the ground; the result is scaled by the score of the pods within 15 km (base score, the pod count, near and far pod distance and bearing apart); the arming state and the thump animation timing are not read", SameKeys + ", baseExperimentValue"),
        ["DMSeismicSensor"] = new(Pack, "As DMModuleScienceAnimate on the ground; the result is the best score of the hammers within 15 km (its own base score alone); a pod counts whether armed or not", SameKeys + ", baseExperimentValue"),
        ["DMMagBoomModule"] = new(Pack, "Takes its ElectricCharge RESOURCE rate only while the boom is deployed and runMagnetometer is true; nothing while it is stowed. The field readout has no behaviour here; the boom's experiment is a DMModuleScienceAnimate", "runMagnetometer, RESOURCE (ElectricCharge rate)"),
        ["DMEnviroSensor"] = new(Pack, "Accepted: the gauge needle animation of a stock-style sensor has no behaviour here; the sensor's experiment is a DMModuleScienceAnimate", "sensorType"),
    };
}

/// <summary>
/// Plan 1476 (<b>[P]</b>): DMagic Orbital Science's science modules. Source of the rules: the mod's published code, https://github.com/DMagic1/Orbital-Science (<c>Source/Part Modules</c>), read as
/// text on 2026-11-04; no binary was opened. <c>DMModuleScienceAnimate</c> is a subclass of the stock experiment module (same keys, same stored data, same dialogs) that adds an animation with
/// deploy, retract and toggle events; the mod's other experiment modules (soil moisture, solar collector, X-ray, bio drill, bathymetry, rover goo and mat, recon scope, SIGINT, the Universal
/// Storage variants) are subclasses of it that change only where the vessel counts as being (<c>getSituation</c> / <c>getBiome</c>), a refusal (<c>canConduct</c>) or what the animation does.
/// This definition therefore maps each of them to the stock <c>ModuleScienceExperiment</c> (every key it shares with the stock module is copied) and, when the module names a clip, a
/// <c>ModuleAnimateGeneric</c> (the clip plays when the experiment runs and is closed when it is reset: plan 412), so the stock science run, dialogs, containers, transmission, labs and saves
/// treat the part as the stock thing.
/// <para>
/// What changes the run is written into the stock node as <c>periapsisRule</c> (<see cref="ScienceModuleRules"/>). <b>[H] gaps:</b> the animation timing keys (<c>experimentWaitForAnimation</c>,
/// <c>waitForAnimationTime</c>, <c>keepDeployedMode</c>, <c>oneWayAnimation</c>, <c>animSpeed</c>) are not read: the result is recorded at once and the clip follows the deploy state; several
/// stored samples (<c>experimentLimit</c> above 1) hold one; <c>asteroidReports</c> files nothing under an asteroid; the bio drill's Eve doubling, the bathymetry depth and the part-breaking of
/// the SIGINT dish are not simulated; <c>DMSoilMoisture</c>'s antenna scalar and the Universal Storage ray transform are cosmetic.
/// </para>
/// </summary>
public sealed class DMagicScienceModuleDefinition : ModuleBehaviourDefinition
{
    // The keys the stock experiment module reads (ScienceExperimentModules.Read) that the mod's subclass shares under the same name.
    private static readonly string[] SharedKeys =
    {
        "experimentID", "xmitDataScalar", "dataIsCollectable", "usageReqMaskInternal", "usageReqMaskExternal", "collectActionName", "resettable", "resettableOnEVA",
        "rerunnable", "resetActionName", "experimentActionName", "reviewActionName", "useStaging", "useActionGroups", "hideUIwhenUnavailable", "interactionRange",
        "customFailMessage", "situationMask",
    };

    private readonly string _name;
    private readonly Func<ConfigNode, string?> _rule;

    /// <summary>A definition of <paramref name="name"/> whose stock experiment carries <paramref name="rule"/> (null: the plain run).</summary>
    public DMagicScienceModuleDefinition(string name, string? rule = null)
    {
        _name = name;
        _rule = _ => rule;
    }

    /// <summary>A definition whose rule is made from the module's own node (plan 1596: the seismic base score is the module's <c>baseExperimentValue</c>).</summary>
    public DMagicScienceModuleDefinition(string name, Func<ConfigNode, string?> ruleOf)
    {
        _name = name;
        _rule = ruleOf;
    }

    /// <inheritdoc />
    public override string Name => _name;

    /// <summary>Plan 1559: the module's clip is the deploy state the part's animated modules (a SCANsat scanner, the magnetometer boom module) follow.</summary>
    public override bool DrivesPartAnimation(ConfigNode module) => ModuleBehaviourRegistry.Text(module, "animationName") is not null;

    /// <inheritdoc />
    public override IReadOnlyList<ConfigNode> StockEquivalents(ConfigNode module)
    {
        // A soil moisture probe flagged noScience is only the antenna: no experiment.
        if (ModuleBehaviourRegistry.Bool(module, "noScience", false) || ModuleBehaviourRegistry.Text(module, "experimentID") is null)
            return Array.Empty<ConfigNode>();
        var list = new List<ConfigNode>(2);
        var experiment = new ConfigNode("MODULE");
        experiment.Add(new ConfigPair("name", ScienceExperimentModules.ModuleName));
        foreach (var key in SharedKeys)
        {
            // The mod's field defaults for who may use it are -1 (anyone), inside and outside; the stock reading of an absent key is 0 (nobody).
            var value = ModuleBehaviourRegistry.Text(module, key) ?? (key is "usageReqMaskInternal" or "usageReqMaskExternal" ? "-1" : null);
            if (value is not null)
                experiment.Add(new ConfigPair(key, value));
        }
        if (_rule(module) is { } rule)
            experiment.Add(new ConfigPair(ScienceModuleRules.RuleKey, rule));
        // Plan 1613: the module's totalScienceLevel (the mod's DMModuleScienceAnimate field, default 1) scales the data it files. [P] The mod's published code also caps the subject's
        // cumulative science at level x cap; here only the scaling of each result is applied.
        if (ModuleBehaviourRegistry.Number(module, "totalScienceLevel", 1.0) is var level && Math.Abs(level - 1.0) > 1e-9 && level >= 0.0)
            experiment.Add(new ConfigPair(ScienceModuleRules.ResultScaleKey, level.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        experiment.SourceFile = module.SourceFile;
        list.Add(experiment);
        if (ModuleBehaviourRegistry.Text(module, "animationName") is { } clip)
        {
            var animation = new ConfigNode("MODULE");
            animation.Add(new ConfigPair("name", DMagicScienceModules.AnimateGenericName));
            animation.Add(new ConfigPair("animationName", clip));
            animation.Add(new ConfigPair("startEventGUIName", ModuleBehaviourRegistry.Text(module, "startEventGUIName") ?? "Deploy"));
            animation.Add(new ConfigPair("endEventGUIName", ModuleBehaviourRegistry.Text(module, "endEventGUIName") ?? "Retract"));
            // Plan 1548: the mod's published code lets the clip be played back by hand unless oneWayAnimation or oneShot is set, and shows the button when showEndEvent
            // (default true) or showToggleEvent (default false) is on; its toggle, deploy and retract actions are in the action groups whatever the buttons show.
            var oneWay = ModuleBehaviourRegistry.Bool(module, "oneWayAnimation", false) || ModuleBehaviourRegistry.Bool(module, "oneShot", false);
            var shown = ModuleBehaviourRegistry.Bool(module, "showEndEvent", true) || ModuleBehaviourRegistry.Bool(module, "showToggleEvent", false);
            if (!oneWay && shown)
                animation.Add(new ConfigPair("periapsisManualToggle", "true")); // the key AnimateGenericDeploy.ManualToggleKey reads (the mod project does not reference sim)
            // Plan 1571: a one-way or one-shot clip is still deployed by hand while showStartEvent (default true) shows the Deploy button; it plays once and never reverses
            // (the stock one-shot rule, disableAfterPlaying: the press is spent once the clip is out). The SIGINT dishes, the bio drill, the X-ray drill, DAN and the laser are such parts.
            else if (oneWay && ModuleBehaviourRegistry.Bool(module, "showStartEvent", true))
            {
                animation.Add(new ConfigPair("periapsisManualToggle", "true"));
                animation.Add(new ConfigPair("disableAfterPlaying", "true"));
            }
            if (ModuleBehaviourRegistry.Text(module, "toggleEventGUIName") is { } toggleName)
                animation.Add(new ConfigPair("actionGUIName", toggleName));
            animation.SourceFile = module.SourceFile;
            list.Add(animation);
        }
        return list;
    }
}

/// <summary>
/// Plan 1476: a DMagic module that only shows readings the part window of the original draws on the model (the magnetometer boom's field readout, the environment sensors' needles): known, with
/// no behaviour of its own. Registering it keeps the part out of the unsupported-module report; the experiment the same part carries is a <see cref="DMagicScienceModuleDefinition"/>.
/// </summary>
public sealed class DMagicReadoutModuleDefinition : ModuleBehaviourDefinition
{
    private readonly string _name;

    /// <summary>A readout-only module of <paramref name="name"/>.</summary>
    public DMagicReadoutModuleDefinition(string name) => _name = name;

    /// <inheritdoc />
    public override string Name => _name;
}

/// <summary>
/// Plan 1559 (<b>[P]</b>, from the mod's published <c>DMMagBoomModule</c> code, read as text on 2026-11-07): the magnetometer boom's instrument takes its <c>RESOURCE</c> electric charge only while
/// the boom is deployed and <c>runMagnetometer</c> is true (the key's default is false; the part's file sets it). The module has no start or stop event of its own: retracting the boom is what stops it.
/// The core holds the module while the boom is stowed (<see cref="FollowsPartAnimation"/>), so it draws nothing then.
/// </summary>
public sealed class DMagicMagBoomModuleDefinition : ModuleBehaviourDefinition
{
    /// <summary>The module name (a byte-matched data literal).</summary>
    public const string ModuleName = "DMMagBoomModule";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override bool FollowsPartAnimation => true;

    /// <inheritdoc />
    public override IModuleBehaviour? Create(ConfigNode module)
    {
        if (!ModuleBehaviourRegistry.Bool(module, "runMagnetometer", false))
            return null;
        var rate = 0.0;
        foreach (var child in module.Nodes)
            if (string.Equals(child.Name, "RESOURCE", StringComparison.Ordinal) && string.Equals(ModuleBehaviourRegistry.Text(child, "name"), "ElectricCharge", StringComparison.Ordinal))
                rate += ModuleBehaviourRegistry.Number(child, "rate", 0.0);
        return rate > 0.0 ? new Instance(rate) : null;
    }

    private sealed class Instance : IModuleBehaviour
    {
        private readonly double _rate;

        public Instance(double rate) => _rate = rate;

        public string ModuleName => DMagicMagBoomModuleDefinition.ModuleName;

        public IReadOnlyList<ModuleAction> Actions => Array.Empty<ModuleAction>();

        public ModuleStepOutput Step(IModuleStepContext context) => context.PoolCharge > 0.0 ? new ModuleStepOutput(EcDrawRate: _rate) : ModuleStepOutput.None;

        public IReadOnlyList<ModuleField> Fields(IModuleStepContext context) => Array.Empty<ModuleField>();

        public IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext context) => Array.Empty<FlagChange>();
    }
}

/// <summary>Plan 1476: the DMagic Orbital Science module definitions, registered through <see cref="DMagicMod"/>.</summary>
public static class DMagicScienceModules
{
    /// <summary>The stock animation module the stock equivalent writes (a byte-matched data literal).</summary>
    public const string AnimateGenericName = "ModuleAnimateGeneric";

    /// <summary>The bodies the bio drill's published code names besides any body with an atmosphere. Data literals: the rule matches the body's own name.</summary>
    public static readonly string[] BioDrillBodies = { "Eve", "Kerbin", "Duna", "Laythe", "Bop", "Vall", "Slate" };

    /// <summary>The anomaly scanner's renames of the install's object names to its result keys (the other names map by the rule's own numbering).</summary>
    public const string AnomalyAliases = "MSL=MastCamera,Randolith=RandomMonolith";

    /// <summary>The bio drill's situation rule (an atmosphere or one of <see cref="BioDrillBodies"/>).</summary>
    public static readonly string BioDrillRule = ScienceModuleRules.AtmosphereOrBodies(BioDrillBodies);

    /// <summary>Every definition of the mod's supported modules.</summary>
    public static IReadOnlyList<ModuleBehaviourDefinition> All { get; } = new ModuleBehaviourDefinition[]
    {
        new DMagicScienceModuleDefinition("DMModuleScienceAnimate"),
        new DMagicScienceModuleDefinition("DMUniversalStorageScience"),
        new DMagicScienceModuleDefinition("DMSoilMoisture"),
        new DMagicScienceModuleDefinition("DMUniversalStorageSoilMoisture"),
        new DMagicScienceModuleDefinition("DMSolarCollector"),
        new DMagicScienceModuleDefinition("DMUniversalStorageSolarCollector"),
        new DMagicScienceModuleDefinition("DMRoverGooMat"),
        new DMagicScienceModuleDefinition("DMXRayDiffract"),
        new DMagicScienceModuleDefinition("DMBioDrill", BioDrillRule),
        new DMagicScienceModuleDefinition("DMBathymetry", ScienceModuleRules.Bathymetry),
        new DMagicScienceModuleDefinition("DMReconScope", ScienceModuleRules.SpaceScalePrefix + "5"),
        new DMagicScienceModuleDefinition("DMSIGINT", ScienceModuleRules.SpaceScalePrefix + "10"),
        // Plan 1596 (the rules are in ScienceModuleRules; the numbers are the mod's published code and part files).
        new DMagicScienceModuleDefinition("DMAnomalyScanner", ScienceModuleRules.NearAnomalyPrefix + "250;" + AnomalyAliases),
        new DMagicScienceModuleDefinition("DMAsteroidScanner", ScienceModuleRules.ChordScanPrefix + "4,8,14,20,26,40"),
        new DMagicScienceModuleDefinition("DMSeismicHammer", m => ScienceModuleRules.SeismicHammerPrefix + ModuleBehaviourRegistry.Number(m, "baseExperimentValue", 0.4).ToString(System.Globalization.CultureInfo.InvariantCulture)),
        new DMagicScienceModuleDefinition("DMSeismicSensor", m => ScienceModuleRules.SeismicPodPrefix + ModuleBehaviourRegistry.Number(m, "baseExperimentValue", 0.2).ToString(System.Globalization.CultureInfo.InvariantCulture)),
        new DMagicMagBoomModuleDefinition(),
        new DMagicReadoutModuleDefinition("DMEnviroSensor"),
    };
}
