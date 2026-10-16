// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The tool rail (plan 267): a vertical pill of icon-over-label buttons. Resources opens its panel, (plan 270) Manoeuvre opens the manoeuvre panel and (plan 285) Crew the crew panel; the others
/// (Transfer, Docking, Vessels) are drawn disabled with a tooltip naming the roadmap step that brings them (<c>docs/plans/godot/README.md</c>).
/// </summary>
public sealed partial class ToolRail : VBoxContainer
{
    /// <summary>The id of the resources tool.</summary>
    public const string ResourcesId = "resources";

    /// <summary>The id of the manoeuvre tool (plan 270).</summary>
    public const string ManoeuvreId = "manoeuvre";

    /// <summary>The id of the crew tool (plan 285).</summary>
    public const string CrewId = "crew";

    private readonly record struct Tool(string Id, string Label, string Icon, string Tooltip, bool Enabled);

    private static readonly Tool[] Tools =
    {
        new(ResourcesId, "Resources", ToolIcons.Resources, "Resources: fuel and charge on board", true),
        new(ManoeuvreId, "Manoeuvre", ToolIcons.Manoeuvre, "Manoeuvre: the plan's nodes and their delta-v (place a node by clicking the orbit in the map, M)", true),
        new("transfer", "Transfer", ToolIcons.Transfer, "Transfer: arrives with roadmap step 9 (crew, EVA and the rest of flight)", false),
        new("docking", "Docking", ToolIcons.Docking, "Docking: arrives with roadmap step 9 (crew, EVA and the rest of flight)", false),
        new(CrewId, "Crew", ToolIcons.Crew, "Crew: who is aboard, go outside (O) and board again (B)", true),
        new("vessels", "Vessels", ToolIcons.Vessels, "Vessels: arrives with roadmap step 9 (crew, EVA and the rest of flight)", false),
    };

    private readonly Dictionary<string, (Button Button, TextureRect Icon)> _buttons = new();

    /// <summary>Builds the rail; <paramref name="onPressed"/> gets the id of a tool when its button is clicked (a disabled one never fires).</summary>
    public ToolRail(Action<string> onPressed)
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
        }
        AddChild(UiKit.PillPanel(column));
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

    /// <summary>Lights the tool's button while its panel is open.</summary>
    public void SetOpen(string id, bool open) =>
        UiKit.SetButtonLook(_buttons[id].Button, open ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
}
