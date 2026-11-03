// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.GodotHead.Map;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1426: the <c>typefilters</c> scenario (<c>-site orbit</c>, Space Station Core or Kerbal X). A second vessel is made a flag; the Vessels window lists it and the flight map marks it;
/// the flag button of the window's type row hides it from both and a second press shows it again; the Tracking Station's single choice (Craft) hides it too, since the set is shared.
/// Pictures: the window with the row and the map with the flag marked.
/// </summary>
public sealed partial class VesselsCheck
{
    public const string TypeFiltersScenario = "typefilters";

    private IEnumerator<int> TypeFiltersScript()
    {
        yield return 30;
        var spawned = _boot.SpawnDockingPair(_craftPath);
        yield return 10;
        Session.World.SetKind(1, VesselKind.Flag);
        Session.ClearTarget(); // the target is drawn whatever the filter says, and the pair's second craft starts as the target
        VesselTypeFilterStore.Filter.ShowAll();
        Press(Hud.Rail!.ButtonFor(ToolRail.VesselsId));
        var map = _boot.MapViewNode!;
        map.Toggle();
        yield return 20;
        var panel = Hud.Vessels!;
        var flagButton = panel.TypeRow.ButtonFor(TrackingClass.Flag);
        var onMap = map.Markers.Screen.ContainsKey(MapView.OtherVesselKey(1));
        Step("flagShown", new Dictionary<string, object?>
        {
            ["spawned"] = spawned, ["rows"] = panel.RowCount, ["buttons"] = VesselTypeFilter.Classes.Count, ["flagTooltip"] = flagButton.TooltipText, ["flagOnMap"] = onMap,
        }, spawned && panel.RowCount == 2 && onMap && VesselTypeFilterStore.Filter.IsAll);
        Shot("typefilters-flag-shown.png");
        yield return 5;

        Press(flagButton);
        yield return 20;
        var hiddenOnMap = !map.Markers.Screen.ContainsKey(MapView.OtherVesselKey(1));
        Step("flagHidden", new Dictionary<string, object?>
        {
            ["rows"] = panel.RowCount, ["flagOnMap"] = !hiddenOnMap, ["flagTooltip"] = flagButton.TooltipText, ["target"] = Session.TargetVesselIndex, ["kind"] = Session.World.Vessels[1].Kind.ToString(),
            ["mapActive"] = map.Active, ["keys"] = string.Join(";", map.Markers.Screen.Keys),
        }, panel.RowCount == 1 && hiddenOnMap && !VesselTypeFilterStore.Filter.Shows(TrackingClass.Flag));
        Shot("typefilters-flag-hidden.png");

        Press(flagButton);
        yield return 20;
        var backOnMap = map.Markers.Screen.ContainsKey(MapView.OtherVesselKey(1));
        Step("flagShownAgain", new Dictionary<string, object?> { ["rows"] = panel.RowCount, ["flagOnMap"] = backOnMap }, panel.RowCount == 2 && backOnMap);

        // The Tracking Station's single choice writes the same set: Craft only hides the flag everywhere.
        VesselTypeFilterStore.Filter.SetFromTrackingFilter(TrackingFilter.Craft);
        yield return 20;
        Step("sharedWithStation", new Dictionary<string, object?> { ["rows"] = panel.RowCount, ["flagOnMap"] = map.Markers.Screen.ContainsKey(MapView.OtherVesselKey(1)) },
            panel.RowCount == 1 && !map.Markers.Screen.ContainsKey(MapView.OtherVesselKey(1)));
        VesselTypeFilterStore.Filter.ShowAll();
        yield return 5;
    }
}
