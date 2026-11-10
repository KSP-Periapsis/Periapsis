// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Crew;

namespace Periapsis.Sim.Crew;

/// <summary>
/// What a trait does at a level (plan 408, career step 11). The effect names and the numbers the install states (<c>Traits.cfg</c>: the parachute level, the science return and g tolerance
/// modifier lists) come from <see cref="TraitCatalogue"/>; the abilities the owner described in play (repacking, leg and wheel repair, stability assist) are the constants below, each with its
/// source. Consumers ask here and never test a level themselves.
/// </summary>
public static class CrewTraits
{
    /// <summary>The effect name of the personal parachute's level (a pilot 0, an engineer and a scientist 1 in the install).</summary>
    public const string EvaChuteSkill = "EVAChuteSkill";

    /// <summary>The effect name of the scientist's bonus on science brought home by the vessel.</summary>
    public const string VesselScienceReturn = "VesselScienceReturn";

    /// <summary>The effect name of the g tolerance (a modifier list in every trait; plan 668 reads it as the person's endurance).</summary>
    public const string GeeForceTolerance = "GeeForceTolerance";

    /// <summary>The effect name of the pilot's stability-assist skill (no level in the file).</summary>
    public const string AutopilotSkill = "AutopilotSkill";

    /// <summary>The level every crew member needs to repack a used parachute [P]: owner observation (plan 408).</summary>
    public const int RepackMinLevel = 1;

    /// <summary>The level an engineer needs to repair a landing leg [P]: owner observation.</summary>
    public const int LegRepairMinLevel = 2;

    /// <summary>The level an engineer needs to repair a wheel [P]: owner observation.</summary>
    public const int WheelRepairMinLevel = 3;

    /// <summary>The level an engineer needs to repair a broken solar panel: an owner design choice (a project addition, not the original's); level 4 in plan 408, level 5 from plan 433.</summary>
    public const int SolarRepairMinLevel = 5;

    /// <summary>The level an engineer needs to repair a broken deployable antenna: an owner design choice (plan 433, an improvement on the original, which tears antennas off whole).</summary>
    public const int AntennaRepairMinLevel = 4;

    /// <summary>The level an engineer needs to repair a broken deployable radiator (cooling panel): an owner design choice (plan 433).</summary>
    public const int RadiatorRepairMinLevel = 4;

    /// <summary>The trait name of a role as the install spells it.</summary>
    public static string TraitName(CrewRole role) => role switch
    {
        CrewRole.Pilot => "Pilot",
        CrewRole.Engineer => "Engineer",
        CrewRole.Scientist => "Scientist",
        _ => "Tourist",
    };

    /// <summary>The word for a role in the player's language (the install's trait name is <see cref="TraitName"/>, which stays English for lookups).</summary>
    public static string RoleWord(CrewRole role) => role switch
    {
        CrewRole.Pilot => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_role_pilot"),
        CrewRole.Engineer => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_role_engineer"),
        CrewRole.Scientist => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_role_scientist"),
        _ => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_role_tourist"),
    };

    /// <summary>The level at which a person of <paramref name="role"/> may use their personal parachute: the effect's <c>level</c> in the install (pilot 0, engineer and scientist 1); 1 when no catalogue is loaded.</summary>
    public static int EvaChuteLevel(TraitCatalogue? catalogue, CrewRole role)
    {
        if (catalogue?.Find(TraitName(role))?.Find(EvaChuteSkill) is { Level: int level })
            return level;
        return role == CrewRole.Pilot ? 0 : 1;
    }

    /// <summary>The effect name of a scientist's skill at resetting a spent experiment (Mystery Goo, the materials bay) from outside.</summary>
    public const string ScienceResetSkill = "ScienceResetSkill";

    /// <summary>The level a scientist needs to reset a spent single-use experiment (plan 575): the install's <c>ScienceResetSkill</c> level of the Scientist trait; 1 when no catalogue is loaded.</summary>
    public static int ScienceResetLevel(TraitCatalogue? catalogue) =>
        catalogue?.Find(TraitName(CrewRole.Scientist))?.Find(ScienceResetSkill) is { Level: int level } ? level : 1;

    /// <summary>Why a person cannot reset a spent experiment, or null when they can (a scientist of the install's level); the text names the level.</summary>
    public static string? ScienceResetRefusal(TraitCatalogue? catalogue, CrewRole role, int level)
    {
        var need = ScienceResetLevel(catalogue);
        return role == CrewRole.Scientist && level >= need ? null : Periapsis.Data.Localization.OwnText.Get("#PERI_crew_need_scientist", need.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// The modifier of an effect at a level: the entry <c>level - 1</c> of the effect's list (level 0 and an effect with no list give 1, no bonus). The mapping of five values to six levels is
    /// ours <c>[H]</c> (see <see cref="CrewExperienceRules.Sources"/>); a level above the list takes its last value.
    /// </summary>
    public static double Modifier(TraitCatalogue? catalogue, CrewRole role, string effect, int level)
    {
        var list = catalogue?.Find(TraitName(role))?.Find(effect)?.Modifiers;
        if (list is null || list.Count == 0 || level <= 0)
            return 1.0;
        return list[System.Math.Min(level, list.Count) - 1];
    }

    /// <summary>Why a person cannot repack a parachute, or null when they can.</summary>
    public static string? RepackRefusal(int level) => level >= RepackMinLevel ? null : Periapsis.Data.Localization.OwnText.Get("#PERI_crew_need_level", RepackMinLevel.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Why a person cannot repair a landing leg, or null when they can (an engineer of level 2).</summary>
    public static string? LegRepairRefusal(CrewRole role, int level) =>
        role != CrewRole.Engineer ? Periapsis.Data.Localization.OwnText.Get("#PERI_crew_only_engineer") : level >= LegRepairMinLevel ? null : NeedEngineer(LegRepairMinLevel);

    /// <summary>Why a person cannot repair a deployable antenna, or null when they can (an engineer of level 4; an owner design choice, plan 433).</summary>
    public static string? AntennaRepairRefusal(CrewRole role, int level) =>
        role != CrewRole.Engineer ? Periapsis.Data.Localization.OwnText.Get("#PERI_crew_only_engineer") : level >= AntennaRepairMinLevel ? null : NeedEngineer(AntennaRepairMinLevel);

    /// <summary>Why a person cannot repair a deployable radiator, or null when they can (an engineer of level 4; an owner design choice, plan 433).</summary>
    public static string? RadiatorRepairRefusal(CrewRole role, int level) =>
        role != CrewRole.Engineer ? Periapsis.Data.Localization.OwnText.Get("#PERI_crew_only_engineer") : level >= RadiatorRepairMinLevel ? null : NeedEngineer(RadiatorRepairMinLevel);

    /// <summary>Why a person cannot repair a solar panel, or null when they can (an engineer of level 5; an owner design choice).</summary>
    public static string? SolarRepairRefusal(CrewRole role, int level) =>
        role != CrewRole.Engineer ? Periapsis.Data.Localization.OwnText.Get("#PERI_crew_only_engineer") : level >= SolarRepairMinLevel ? null : NeedEngineer(SolarRepairMinLevel);

    /// <summary>Why a person cannot repair a wheel, or null when they can (an engineer of level 3).</summary>
    public static string? WheelRepairRefusal(CrewRole role, int level) =>
        role != CrewRole.Engineer ? Periapsis.Data.Localization.OwnText.Get("#PERI_crew_only_engineer") : level >= WheelRepairMinLevel ? null : NeedEngineer(WheelRepairMinLevel);

    private static string NeedEngineer(int level) => Periapsis.Data.Localization.OwnText.Get("#PERI_crew_need_engineer", level.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
