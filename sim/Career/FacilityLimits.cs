// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Sim.Career;

/// <summary>The nine upgradable buildings of the space centre, by their roster node names (docs/17 section 5.1), and the level range every one has.</summary>
public static class FacilityBuildings
{
    public const string Vab = "VehicleAssemblyBuilding";
    public const string Sph = "SpaceplaneHangar";
    public const string LaunchPad = "LaunchPad";
    public const string Runway = "Runway";
    public const string TrackingStation = "TrackingStation";
    public const string ResearchAndDevelopment = "ResearchAndDevelopment";
    public const string MissionControl = "MissionControl";
    public const string AstronautComplex = "AstronautComplex";
    public const string Administration = "Administration";

    /// <summary>The roster node names of the structures that are not upgradable and are drawn at a level of another building (plan 417, <c>[H]</c>).</summary>
    public const string FlagPole = "FlagPole";

    /// <summary>See <see cref="FlagPole"/>.</summary>
    public const string Crawlerway = "Crawlerway";

    /// <summary>The lowest and the highest level (every building has three, docs/17 section 5.1).</summary>
    public const int MinLevel = 1, MaxLevel = 3;

    /// <summary>The nine buildings in the order the hub lists them.</summary>
    public static readonly IReadOnlyList<string> All = new[]
    {
        Vab, Sph, LaunchPad, Runway, TrackingStation, ResearchAndDevelopment, MissionControl, AstronautComplex, Administration,
    };

    /// <summary>True for one of the nine.</summary>
    public static bool IsUpgradable(string? name)
    {
        foreach (var building in All)
        {
            if (building == name)
                return true;
        }
        return false;
    }

    /// <summary>
    /// The building whose level a roster node is drawn at: itself when it is upgradable, otherwise the launch pad (the crawlerway and the flag pole follow no building in the install;
    /// <c>[H]</c>, owner observation: which building each follows). Null for a node that has no level (a connector).
    /// </summary>
    public static string? LevelSourceOf(string nodeName)
    {
        if (IsUpgradable(nodeName))
            return nodeName;
        return nodeName is FlagPole or Crawlerway ? LaunchPad : null;
    }
}

/// <summary>The keys of the numbers a building level limits (plan 417). Each one is a stat the install names in the building's upgrade tooltip (<c>[CraftParts]</c>, <c>[CrewCount]</c>, ...).</summary>
public static class FacilityLimitKeys
{
    /// <summary>Vessel assembly buildings: how many parts a craft may hold (tag <c>CraftParts</c>).</summary>
    public const string MaxParts = "maxParts";

    /// <summary>Vessel assembly buildings: whether actions can be assigned to the basic groups (tag <c>ActionGroups</c>); 1 yes, 0 no. The basic groups' default actions always work (plan 423).</summary>
    public const string ActionGroups = "actionGroups";

    /// <summary>Vessel assembly buildings: whether the ten custom groups are available (the same tag, third level; plan 423); 1 yes, 0 no.</summary>
    public const string CustomActionGroups = "customActionGroups";

    /// <summary>Launch pad and runway: the heaviest craft, tonnes (tag <c>CraftMass</c>).</summary>
    public const string MaxMassTonnes = "maxMassTonnes";

    /// <summary>Launch pad and runway: the tallest craft, metres (tags <c>CraftSizeHgtDiam</c>, <c>CraftSize</c>).</summary>
    public const string MaxHeightMetres = "maxHeightMetres";

    /// <summary>Launch pad: the widest craft (diameter), metres. Runway: the widest craft (the wing span), metres.</summary>
    public const string MaxWidthMetres = "maxWidthMetres";

    /// <summary>Runway: the longest craft, metres (tag <c>CraftSize</c>).</summary>
    public const string MaxLengthMetres = "maxLengthMetres";

    /// <summary>Tracking station: the map draws patched conics (tag <c>MapMode</c>); 1 patched conics, 0 orbits only.</summary>
    public const string PatchedConics = "patchedConics";

    /// <summary>Tracking station: the map places manoeuvre nodes (tag <c>ManeuverTool</c>); 1 yes.</summary>
    public const string ManeuverNodes = "maneuverNodes";

    /// <summary>Tracking station: the deep space network's power (tag <c>DSNRange</c>), a hook for the communications step.</summary>
    public const string DsnPower = "dsnPower";

    /// <summary>Tracking station: the smallest class of unowned object that is tracked (tag <c>UnownedObjects</c>), a hook for asteroids.</summary>
    public const string TrackedObjectClass = "trackedObjectClass";

    /// <summary>Mission control: active contracts at once (tag <c>ContractCount</c>), a hook for the contracts step.</summary>
    public const string MaxContracts = "maxContracts";

    /// <summary>Mission control: flight planning available (tag <c>FlightPlanning</c>), a hook; 1 yes.</summary>
    public const string FlightPlanning = "flightPlanning";

    /// <summary>Astronaut complex: how many active crew (tag <c>CrewCount</c>).</summary>
    public const string MaxCrew = "maxCrew";

    /// <summary>Astronaut complex: crew may go outside (tag <c>EVA</c>); 1 yes.</summary>
    public const string Eva = "eva";

    /// <summary>Astronaut complex: a person outside may plant flags (tag <c>EVAFlags</c>); 1 yes.</summary>
    public const string EvaFlags = "evaFlags";

    /// <summary>Research building: the dearest tech node that can be researched, science points (tag <c>ScienceCost</c>).</summary>
    public const string ScienceLimit = "scienceLimit";

    /// <summary>Research building: a person outside may collect surface samples (tag <c>EVASrfSample</c>); 1 yes.</summary>
    public const string EvaSurfaceSamples = "evaSurfaceSamples";

    /// <summary>Research building: resources can be moved between vessels (tag <c>FuelTransfer</c>); 1 yes.</summary>
    public const string ResourceTransfer = "resourceTransfer";

    /// <summary>Administration: strategies in force at once (tag <c>StrategyCount</c>), a hook for step 12.</summary>
    public const string MaxStrategies = "maxStrategies";

    /// <summary>Administration: the largest commitment on one strategy, percent (tag <c>StrategyRange</c>), a hook for step 12.</summary>
    public const string MaxCommitmentPercent = "maxCommitmentPercent";

    /// <summary>The keys a building has (the stat tags the install lists for it), in tooltip order.</summary>
    public static IReadOnlyList<string> For(string building) => building switch
    {
        FacilityBuildings.Vab or FacilityBuildings.Sph => new[] { MaxParts, ActionGroups, CustomActionGroups },
        FacilityBuildings.LaunchPad => new[] { MaxMassTonnes, MaxHeightMetres, MaxWidthMetres },
        FacilityBuildings.Runway => new[] { MaxMassTonnes, MaxHeightMetres, MaxWidthMetres, MaxLengthMetres },
        FacilityBuildings.TrackingStation => new[] { PatchedConics, DsnPower, TrackedObjectClass, ManeuverNodes },
        FacilityBuildings.ResearchAndDevelopment => new[] { ScienceLimit, EvaSurfaceSamples, ResourceTransfer },
        FacilityBuildings.AstronautComplex => new[] { MaxCrew, Eva, EvaFlags },
        FacilityBuildings.MissionControl => new[] { MaxContracts, FlightPlanning },
        FacilityBuildings.Administration => new[] { MaxStrategies, MaxCommitmentPercent },
        _ => System.Array.Empty<string>(),
    };

    /// <summary>True for a key that holds a yes or a no.</summary>
    public static bool IsFlag(string key) => key is ActionGroups or CustomActionGroups or PatchedConics or ManeuverNodes or FlightPlanning or Eva or EvaFlags or EvaSurfaceSamples or ResourceTransfer;

    /// <summary>The label of a key (the project's own words; the head may show the install's text for the same stat instead).</summary>
    public static string Label(string key) => key switch
    {
        MaxParts => Txt.Get("#PERI_fl_label_maxparts"),
        ActionGroups => Txt.Get("#PERI_fl_label_actiongroups"),
        CustomActionGroups => Txt.Get("#PERI_fl_label_customgroups"),
        MaxMassTonnes => Txt.Get("#PERI_fl_label_maxmass"),
        MaxHeightMetres => Txt.Get("#PERI_fl_label_maxheight"),
        MaxWidthMetres => Txt.Get("#PERI_fl_label_maxwidth"),
        MaxLengthMetres => Txt.Get("#PERI_fl_label_maxlength"),
        PatchedConics => Txt.Get("#PERI_fl_label_conics"),
        ManeuverNodes => Txt.Get("#PERI_fl_label_nodes"),
        DsnPower => Txt.Get("#PERI_fl_label_dsn"),
        TrackedObjectClass => Txt.Get("#PERI_fl_label_tracking"),
        MaxContracts => Txt.Get("#PERI_fl_label_contracts"),
        FlightPlanning => Txt.Get("#PERI_fl_label_planning"),
        MaxCrew => Txt.Get("#PERI_fl_label_crew"),
        Eva => Txt.Get("#PERI_fl_label_eva"),
        EvaFlags => Txt.Get("#PERI_fl_label_flags"),
        ScienceLimit => Txt.Get("#PERI_fl_label_science"),
        EvaSurfaceSamples => Txt.Get("#PERI_fl_label_samples"),
        ResourceTransfer => Txt.Get("#PERI_fl_label_transfer"),
        MaxStrategies => Txt.Get("#PERI_fl_label_strategies"),
        MaxCommitmentPercent => Txt.Get("#PERI_fl_label_commitment"),
        _ => key,
    };

    /// <summary>The unit text that follows a value of <paramref name="key"/>.</summary>
    public static string Unit(string key) => key switch
    {
        MaxMassTonnes => " t",
        MaxHeightMetres or MaxWidthMetres or MaxLengthMetres => " m",
        MaxCommitmentPercent => "%",
        _ => "",
    };
}

/// <summary>
/// What one building level allows (plan 417). Every number is nullable: <c>null</c> means "no limit" (the level is unrestricted) or, in the default table, "not recorded yet" (the install
/// does not hold the figure and no owner observation has been entered, <see cref="FacilityLimitsTable"/>). A flag that is <c>null</c> reads as allowed. The enforcement code asks only through
/// this record, so a figure entered later takes effect with no code change.
/// </summary>
public sealed record FacilityLimits
{
    /// <summary>No limit anywhere: sandbox and science, a level whose figures are not recorded.</summary>
    public static readonly FacilityLimits None = new();

    public int? MaxParts { get; init; }
    public bool? ActionGroups { get; init; }
    public bool? CustomActionGroups { get; init; }
    public double? MaxMassTonnes { get; init; }
    public double? MaxHeightMetres { get; init; }
    public double? MaxWidthMetres { get; init; }
    public double? MaxLengthMetres { get; init; }
    public bool? PatchedConics { get; init; }
    public bool? ManeuverNodes { get; init; }
    public double? DsnPower { get; init; }
    public double? TrackedObjectClass { get; init; }
    public int? MaxContracts { get; init; }
    public bool? FlightPlanning { get; init; }
    public int? MaxCrew { get; init; }
    public bool? Eva { get; init; }
    public bool? EvaFlags { get; init; }
    public double? ScienceLimit { get; init; }
    public bool? EvaSurfaceSamples { get; init; }
    public bool? ResourceTransfer { get; init; }
    public int? MaxStrategies { get; init; }
    public double? MaxCommitmentPercent { get; init; }

    /// <summary>The value of <paramref name="key"/> as a number (a flag is 1 or 0), or null when it is not limited or not recorded.</summary>
    public double? Value(string key) => key switch
    {
        FacilityLimitKeys.MaxParts => MaxParts,
        FacilityLimitKeys.ActionGroups => Flag(ActionGroups),
        FacilityLimitKeys.CustomActionGroups => Flag(CustomActionGroups),
        FacilityLimitKeys.MaxMassTonnes => MaxMassTonnes,
        FacilityLimitKeys.MaxHeightMetres => MaxHeightMetres,
        FacilityLimitKeys.MaxWidthMetres => MaxWidthMetres,
        FacilityLimitKeys.MaxLengthMetres => MaxLengthMetres,
        FacilityLimitKeys.PatchedConics => Flag(PatchedConics),
        FacilityLimitKeys.ManeuverNodes => Flag(ManeuverNodes),
        FacilityLimitKeys.DsnPower => DsnPower,
        FacilityLimitKeys.TrackedObjectClass => TrackedObjectClass,
        FacilityLimitKeys.MaxContracts => MaxContracts,
        FacilityLimitKeys.FlightPlanning => Flag(FlightPlanning),
        FacilityLimitKeys.MaxCrew => MaxCrew,
        FacilityLimitKeys.Eva => Flag(Eva),
        FacilityLimitKeys.EvaFlags => Flag(EvaFlags),
        FacilityLimitKeys.ScienceLimit => ScienceLimit,
        FacilityLimitKeys.EvaSurfaceSamples => Flag(EvaSurfaceSamples),
        FacilityLimitKeys.ResourceTransfer => Flag(ResourceTransfer),
        FacilityLimitKeys.MaxStrategies => MaxStrategies,
        FacilityLimitKeys.MaxCommitmentPercent => MaxCommitmentPercent,
        _ => null,
    };

    private static double? Flag(bool? flag) => flag is { } f ? (f ? 1.0 : 0.0) : null;

    /// <summary>This record with <paramref name="key"/> set to <paramref name="value"/> (a flag: non-zero is yes).</summary>
    public FacilityLimits With(string key, double value) => key switch
    {
        FacilityLimitKeys.MaxParts => this with { MaxParts = (int)System.Math.Round(value) },
        FacilityLimitKeys.ActionGroups => this with { ActionGroups = value != 0.0 },
        FacilityLimitKeys.CustomActionGroups => this with { CustomActionGroups = value != 0.0 },
        FacilityLimitKeys.MaxMassTonnes => this with { MaxMassTonnes = value },
        FacilityLimitKeys.MaxHeightMetres => this with { MaxHeightMetres = value },
        FacilityLimitKeys.MaxWidthMetres => this with { MaxWidthMetres = value },
        FacilityLimitKeys.MaxLengthMetres => this with { MaxLengthMetres = value },
        FacilityLimitKeys.PatchedConics => this with { PatchedConics = value != 0.0 },
        FacilityLimitKeys.ManeuverNodes => this with { ManeuverNodes = value != 0.0 },
        FacilityLimitKeys.DsnPower => this with { DsnPower = value },
        FacilityLimitKeys.TrackedObjectClass => this with { TrackedObjectClass = value },
        FacilityLimitKeys.MaxContracts => this with { MaxContracts = (int)System.Math.Round(value) },
        FacilityLimitKeys.FlightPlanning => this with { FlightPlanning = value != 0.0 },
        FacilityLimitKeys.MaxCrew => this with { MaxCrew = (int)System.Math.Round(value) },
        FacilityLimitKeys.Eva => this with { Eva = value != 0.0 },
        FacilityLimitKeys.EvaFlags => this with { EvaFlags = value != 0.0 },
        FacilityLimitKeys.ScienceLimit => this with { ScienceLimit = value },
        FacilityLimitKeys.EvaSurfaceSamples => this with { EvaSurfaceSamples = value != 0.0 },
        FacilityLimitKeys.ResourceTransfer => this with { ResourceTransfer = value != 0.0 },
        FacilityLimitKeys.MaxStrategies => this with { MaxStrategies = (int)System.Math.Round(value) },
        FacilityLimitKeys.MaxCommitmentPercent => this with { MaxCommitmentPercent = value },
        _ => this,
    };

    /// <summary>
    /// The tooltip lines of a building's level: one "label: value" line per stat the building has, "not recorded" where the figure is not known (never a made-up number), and a yes or no
    /// for a flag whose value is known.
    /// </summary>
    public IReadOnlyList<string> Lines(string building)
    {
        var lines = new List<string>();
        foreach (var key in FacilityLimitKeys.For(building))
        {
            var value = Value(key);
            string text;
            if (value is null)
                text = Txt.Get("#PERI_fl_not_recorded");
            else if (FacilityLimitKeys.IsFlag(key))
                text = Txt.Get(value.Value != 0.0 ? "#PERI_fl_yes" : "#PERI_fl_no");
            else if (key == FacilityLimitKeys.DsnPower)
                text = Periapsis.Sim.CommNet.AntennaUnits.Format(value.Value); // plan 429: the tooltip shows the DSN range as an antenna range ("2 Gm"), once a figure is recorded
            else
                text = value.Value.ToString("0.###", CultureInfo.InvariantCulture) + FacilityLimitKeys.Unit(key);
            lines.Add(FacilityLimitKeys.Label(key) + ": " + text);
        }
        return lines;
    }
}
