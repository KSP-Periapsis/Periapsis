// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Scene;

namespace Periapsis.Sim.Presentation;

/// <summary>What a click on a facility in the space-centre hub asks the head to do.</summary>
public enum HubClickKind
{
    /// <summary>Nothing: the building is not a click target.</summary>
    None,

    /// <summary>Leave the hub and go on with the flight in progress (the pad, when a vessel is in the world).</summary>
    ResumeFlight,

    /// <summary>Open the craft picker for <see cref="HubClick.Facility"/>'s craft; the pick launches at <see cref="HubClick.Site"/>.</summary>
    OpenCraftPicker,

    /// <summary>Open the vessel editor of <see cref="HubClick.Facility"/> (roadmap step 7 in the Godot head).</summary>
    OpenVesselEditor,

    /// <summary>The tracking station (plan 334): the map with no active flight, a list of every vessel, and the actions on them.</summary>
    EnterTrackingStation,

    /// <summary>The science archive window (plan 406); the research building's screen has a button for it (plan 407).</summary>
    OpenScienceArchive,

    /// <summary>The research building (plan 407): the tech tree screen (a sandbox game shows a notice instead).</summary>
    OpenTechTree,

    /// <summary>The Astronaut Complex (plan 408): the roster, levels, hiring and dismissal window.</summary>
    OpenAstronautComplex,

    /// <summary>Mission Control (plan 422): the contracts screen (a game without contracts shows a notice instead).</summary>
    OpenMissionControl,

    /// <summary>The Administration (plan 424): the strategies window (a game mode with no strategies shows a notice instead).</summary>
    OpenAdministration,

    /// <summary>Show <see cref="HubClick.Notice"/>.</summary>
    ShowNotice,
}

/// <summary>What a hub click resolves to.</summary>
/// <param name="Kind">The request.</param>
/// <param name="Facility">The craft folder the picker lists, or the editor opened (meaningful for the two kinds that name a building).</param>
/// <param name="Site">The surface site a picked craft is launched at (meaningful for <see cref="HubClickKind.OpenCraftPicker"/>).</param>
/// <param name="Notice">The line to show (<see cref="HubClickKind.ShowNotice"/>), else null.</param>
public readonly record struct HubClick(HubClickKind Kind, CraftFacility Facility, SpawnSite Site, string? Notice);

/// <summary>
/// The click rules of the space-centre hub (plan 273), one place for every head: which facility does what (the shared <see cref="FacilitySelection"/> map
/// says which are targets; this says what a target asks for), and the facilities' plain names. The pad launches a vehicle-assembly craft on the pad, or goes on
/// with the flight when a vessel is in the world (the Unity head's behaviour); the runway launches a spaceplane-hangar craft on the runway.
/// </summary>
public static class HubFacilityRules
{
    /// <summary>The roster name of the runway facility.</summary>
    public const string RunwayNodeName = "Runway";

    /// <summary>What a click on the roster node named <paramref name="nodeName"/> asks for.</summary>
    /// <param name="nodeName">The roster node's name (<c>LaunchPad</c>, <c>Runway</c>, …).</param>
    /// <param name="vesselInWorld">True when the session holds a vessel (the hub was entered from a flight that is kept).</param>
    public static HubClick Resolve(string nodeName, bool vesselInWorld)
    {
        if (nodeName == RunwayNodeName)
            return new HubClick(HubClickKind.OpenCraftPicker, CraftFacility.Sph, SpawnSite.Runway, null);

        switch (FacilitySelection.ActionFor(nodeName))
        {
            case FacilityAction.LaunchPad:
                return vesselInWorld
                    ? new HubClick(HubClickKind.ResumeFlight, CraftFacility.Vab, SpawnSite.Pad, null)
                    : new HubClick(HubClickKind.OpenCraftPicker, CraftFacility.Vab, SpawnSite.Pad, null);
            case FacilityAction.VesselEditor:
                return new HubClick(
                    HubClickKind.OpenVesselEditor,
                    nodeName == "SpaceplaneHangar" ? CraftFacility.Sph : CraftFacility.Vab,
                    SpawnSite.Pad,
                    null);
            case FacilityAction.TrackingStation:
                // Plan 334: the station is a scene of its own and always opens, with an empty list when nothing is in flight.
                return new HubClick(HubClickKind.EnterTrackingStation, CraftFacility.Vab, SpawnSite.Pad, null);
            case FacilityAction.ScienceArchive:
                return new HubClick(HubClickKind.OpenTechTree, CraftFacility.Vab, SpawnSite.Pad, null);
            case FacilityAction.AstronautComplex:
                return new HubClick(HubClickKind.OpenAstronautComplex, CraftFacility.Vab, SpawnSite.Pad, null);
            case FacilityAction.MissionControl:
                return new HubClick(HubClickKind.OpenMissionControl, CraftFacility.Vab, SpawnSite.Pad, null);
            case FacilityAction.Administration:
                return new HubClick(HubClickKind.OpenAdministration, CraftFacility.Vab, SpawnSite.Pad, null);
            case FacilityAction.Notice:
                return new HubClick(HubClickKind.ShowNotice, CraftFacility.Vab, SpawnSite.Pad, DisplayName(nodeName) + " is not implemented yet.");
            default:
                return new HubClick(HubClickKind.None, CraftFacility.Vab, SpawnSite.Pad, null);
        }
    }

    /// <summary>The notice a pick of a vessel-editor click shows in a head that has no editor yet.</summary>
    public static string EditorNotice(string nodeName) => Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_fac_editor_notice", DisplayName(nodeName));

    /// <summary>A facility's plain name for a label (the node name when there is no better one).</summary>
    public static string DisplayName(string nodeName) => nodeName switch
    {
        "LaunchPad" => Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_fac_launch_pad"),
        "Runway" => Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_fac_runway"),
        "VehicleAssemblyBuilding" => Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_fac_vab"),
        "SpaceplaneHangar" => Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_fac_hangar"),
        "TrackingStation" => Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_fac_tracking"),
        "MissionControl" => Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_fac_mission_control"),
        "ResearchAndDevelopment" => Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_fac_rnd"),
        "Administration" => Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_fac_administration"),
        "AstronautComplex" => Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_fac_astronaut_complex"),
        _ => nodeName,
    };
}
