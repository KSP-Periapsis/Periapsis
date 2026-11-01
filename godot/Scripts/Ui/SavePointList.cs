// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 850: the list of a game's save points, one button each (label, vessel count, time, scene and the picture the save wrote beside it), newest first. The start menu's Load page and the
/// pause menu's Load page both fill their list through <see cref="Fill"/>, so the listing, the order and the wording are one piece of code.
/// </summary>
public static class SavePointList
{
    /// <summary>The width of a row's picture.</summary>
    public const float ThumbnailWidth = 128f;

    /// <summary>What a row shows as the name: the autosaves by rank, the quicksave, else the name the player typed.</summary>
    public static string Label(string name) => name switch
    {
        GameFolder.PersistentName => "Autosave",
        GameFolder.Autosave2Name => "Autosave 2",
        GameFolder.Autosave3Name => "Autosave 3",
        GameFolder.QuicksaveName => "Quicksave",
        _ => name,
    };

    /// <summary>The scene a save returns to, as words ("Space Centre" in the hub, else "Flight").</summary>
    public static string SceneLabel(string? worldMode) =>
        string.Equals(worldMode, FlightSavePoint.SpaceCentreMode, StringComparison.Ordinal) ? "Space Centre" : "Flight";

    /// <summary>Two lines (the label and the vessel count, then the time and the scene), so the time is never cut off beside the picture (plan 707).</summary>
    public static string Describe(SavePointEntry point, string? worldMode) =>
        string.Format(CultureInfo.InvariantCulture, "{0}   {2} vessel(s)\n{1}   {3}", Label(point.Name),
            TrackingStationModel.FormatUniversalTime(point.Meta.UniversalTime), point.Meta.VesselCount, SceneLabel(worldMode));

    /// <summary>
    /// Adds a button for each save point of <paramref name="slug"/> to <paramref name="list"/>. <paramref name="chosen"/> gets the point's name when one is pressed. The names of the rows
    /// go into <paramref name="names"/> and those that carry a picture into <paramref name="pictures"/>. Returns the buttons by point name (the harness presses them; a caller may disable one).
    /// </summary>
    public static IReadOnlyDictionary<string, Button> Fill(
        Container list, GameFolder folder, string slug, Action<string> chosen, List<string> names, List<string> pictures)
    {
        var buttons = new Dictionary<string, Button>(StringComparer.Ordinal);
        foreach (var point in folder.ListSavePoints(slug))
        {
            names.Add(point.Name);
            var captured = point.Name;
            var button = UiKit.ActionButton(Describe(point, folder.ReadSavePointWorldMode(slug, point.Name)));
            button.Name = "Point_" + point.Name;
            button.Alignment = HorizontalAlignment.Left;
            button.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
            // Plan 649: the picture the save wrote beside it (no interface in it), when there is one.
            if (ThumbnailCapture.Load(folder.SavePointThumbnailPath(slug, point.Name)) is { } picture)
            {
                button.Icon = picture;
                button.ExpandIcon = true;
                button.IconAlignment = HorizontalAlignment.Left;
                button.AddThemeConstantOverride("icon_max_width", UiTheme.PxI(ThumbnailWidth));
                button.CustomMinimumSize = new Vector2(0, UiTheme.Px(ThumbnailWidth * 9f / 16f + 8f));
                pictures.Add(point.Name);
            }
            button.Pressed += () => chosen(captured);
            list.AddChild(button);
            buttons[point.Name] = button;
        }
        return buttons;
    }
}
