// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The tool rail (plan 267): a vertical pill of icon-over-label buttons. Resources opens its panel, (plan 270) Manoeuvre opens the manoeuvre panel, (plan 285) Crew the crew panel and
/// (plan 286) Transfer, Docking and Vessels theirs.
/// </summary>
public sealed partial class ToolRail : VBoxContainer
{
    /// <summary>The id of the resources tool.</summary>
    public const string ResourcesId = "resources";

    /// <summary>The id of the manoeuvre tool (plan 270).</summary>
    public const string ManoeuvreId = "manoeuvre";

    /// <summary>The id of the crew tool (plan 285).</summary>
    public const string CrewId = "crew";

    /// <summary>The id of the transfer tool (plan 286).</summary>
    public const string TransferId = "transfer";

    /// <summary>The id of the docking tool (plan 286).</summary>
    public const string DockingId = "docking";

    /// <summary>The id of the vessels tool (plan 286).</summary>
    public const string VesselsId = "vessels";

    /// <summary>The id of the overlays tool (plan 689): the map's overlay switches, one registration each.</summary>
    public const string OverlaysId = "overlays";

    /// <summary>The id of the scan map tool (plan 1404).</summary>
    public const string ScanMapId = "scanmap";

    /// <summary>The id of the small scan map tool (plan 1443).</summary>
    public const string ScanSmallMapId = "scansmallmap";

    /// <summary>The id of the scan instruments tool (plan 1416).</summary>
    public const string ScanInstrumentsId = "scaninstruments";

    /// <summary>The id of the messages tool (plan 364).</summary>
    public const string MessagesId = "messages";

    /// <summary>The id of the alarm clock tool (plan 1391).</summary>
    public const string AlarmsId = "alarms";

    /// <summary>Plan 422: the contract tracker's tool; present only in a career game (<see cref="ToolRail"/>'s <c>contracts</c> argument), so <see cref="ToolIds"/> does not list it.</summary>
    public const string ContractsId = "contracts";

    private const string ContractsTooltip = "Contracts: the active contracts with their parameters and how far each has got";

    private readonly record struct Tool(string Id, string Label, string Icon, string Tooltip, bool Enabled);

    private static readonly Tool[] Tools =
    {
        new(ResourcesId, "Resources", ToolIcons.Resources, "Resources: fuel and charge on board", true),
        new(ManoeuvreId, "Manoeuvre", ToolIcons.Manoeuvre, "Manoeuvre: the plan's nodes and their delta-v (place a node by clicking the orbit in the map, M)", true),
        new(TransferId, "Transfer", ToolIcons.Transfer, "Transfer: plan a transfer to a sibling body (adds the departure burn to the manoeuvre plan)", true),
        new(DockingId, "Docking", ToolIcons.Docking, "Docking: the target, its distance and closing speed, and dock (Enter); Y cycles the target", true),
        new(CrewId, "Crew", ToolIcons.Crew, "Crew: who is aboard, go outside (O) and board again (;)", true),
        new(VesselsId, "Vessels", ToolIcons.Vessels, "Vessels: every vessel of the flight; switch control to one or target it ([ and ] focus the camera)", true),
        new(OverlaysId, "Overlays", ToolIcons.Overlays, "Overlays: what the map draws over the bodies and the network (resource abundance, communication links); a new overlay is listed here", true),
        new(ScanMapId, "Scan map", ToolIcons.ScanMap, "Scan map: what the scanners have covered of a body, per layer (altimetry, slope, biome, resource), with the vessels and the ground track", true),
        new(ScanSmallMapId, "Mini map", ToolIcons.ScanSmallMap, "Small scan map: a compact map of the body under the vessel, per layer, that stays in a corner", true),
        new(ScanInstrumentsId, "Scan data", ToolIcons.ScanInstruments, "Scan instruments: what the scans have revealed about the ground under the vessel (terrain, slope, biome, resources, the nearest anomaly)", true),
        new(AlarmsId, "Alarms", ToolIcons.Alarm, "Alarm clock: alarms for a time, a manoeuvre node, a sphere-of-influence change or an apsis of any vessel; the warp stops at one", true),
        new(MessagesId, "Messages", ToolIcons.Message, "Messages: what the game reports (vessels recovered or lost, crew); the badge counts the unread ones", true),
    };

    private readonly Dictionary<string, (Button Button, TextureRect Icon)> _buttons = new();
    private (PanelContainer Badge, Label Label)? _messageBadge;

    /// <summary>Builds the rail; <paramref name="onPressed"/> gets the id of a tool when its button is clicked (a disabled one never fires).</summary>
    public ToolRail(Action<string> onPressed, bool contracts = false)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var tool in Tools)
        {
            var (button, icon) = UiKit.RailButton(ToolIcons.Get(tool.Icon), tool.Label, tool.Tooltip);
            button.Name = tool.Id;
            var id = tool.Id;
            button.Pressed += () => onPressed(id);
            UiKit.SetButtonLook(button, tool.Enabled ? UiKit.ButtonLook.Idle : UiKit.ButtonLook.Disabled);
            icon.Modulate = tool.Enabled ? UiTheme.IconTint : UiTheme.TextDisabled;
            _buttons[tool.Id] = (button, icon);
            column.AddChild(button);
            if (tool.Id == MessagesId)
                _messageBadge = UiKit.AttachBadge(button);
        }
        if (contracts)
        {
            var (button, icon) = UiKit.RailButton(ToolIcons.Get(ToolIcons.Contract), "Contracts", ContractsTooltip);
            button.Name = ContractsId;
            button.Pressed += () => onPressed(ContractsId);
            UiKit.SetButtonLook(button, UiKit.ButtonLook.Idle);
            icon.Modulate = UiTheme.IconTint;
            _buttons[ContractsId] = (button, icon);
            column.AddChild(button);
        }
        // Plan 327: the rail is a column of square buttons; the full pill radius made a fat capsule, so it takes the same corner radius as the other panels.
        AddChild(UiKit.PillPanel(column, UiTheme.CornerRadius));
    }

    /// <summary>The ids of the tools, top to bottom.</summary>
    public static IEnumerable<string> ToolIds()
    {
        foreach (var tool in Tools)
            yield return tool.Id;
    }

    /// <summary>The tooltip of a tool.</summary>
    public static string TooltipOf(string id)
    {
        foreach (var tool in Tools)
        {
            if (tool.Id == id)
                return tool.Tooltip;
        }
        return "";
    }

    /// <summary>The button of a tool (the harness reads its state and presses it).</summary>
    public Button ButtonFor(string id) => _buttons[id].Button;

    /// <summary>Plan 364: the unread count on the messages button (the badge is hidden at 0).</summary>
    public void SetMessageBadge(int unread)
    {
        if (_messageBadge is { } badge)
            UiKit.SetBadge(badge, unread);
    }

    /// <summary>Plan 364: the messages button's badge text, or null while it is hidden (the harness reads it).</summary>
    public string? MessageBadgeText => _messageBadge is { } badge && badge.Badge.Visible ? badge.Label.Text : null;

    /// <summary>Lights the tool's button while its panel is open.</summary>
    public void SetOpen(string id, bool open) =>
        UiKit.SetButtonLook(_buttons[id].Button, open ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
}
