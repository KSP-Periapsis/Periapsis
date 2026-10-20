// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The Astronaut Complex (plan 408, career step 11): the roster with each person's trait, level stars and status, and, in a career game, the applicants with a Hire button and a Dismiss
/// button on an idle member. A movable window (<see cref="DraggablePanel"/>, key <c>astronaut-complex</c>). It decides nothing: rows, words and refusals are <see cref="AstronautComplexModel"/>'s.
/// </summary>
public sealed partial class AstronautComplexWindow : DraggablePanel
{
    /// <summary>Unscaled width of the window. [H] our choice.</summary>
    public const float Width = 560f;

    /// <summary>Tallest a list grows before it scrolls, in unscaled pixels. [H] our choice.</summary>
    public const float MaxListHeight = 150f;

    /// <summary>Unscaled width reserved for a row's text and for its button, so the buttons line up. [H] our choice.</summary>
    private const float RowTextWidth = 390f, ButtonWidth = 90f;

    private readonly DemoFreePlaySession _session;
    private readonly Label _header;
    private readonly VBoxContainer _crewRows;
    private readonly VBoxContainer _applicantRows;
    private readonly Label _applicantHeading;
    private readonly ScrollContainer _applicantScroll;
    private readonly Label _status;
    private string _shown = "";
    private readonly List<string> _crewTexts = new();
    private readonly List<string> _applicantTexts = new();

    public AstronautComplexWindow(DemoFreePlaySession session)
    {
        _session = session;
        WindowKey = "astronaut-complex";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Name = "AstronautComplexWindow";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle(active: true));
        CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        var bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
        var heading = UiKit.Text("ASTRONAUT COMPLEX", UiTheme.FontHeading, UiTheme.Text);
        heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bar.AddChild(heading);
        var close = new Button { Text = "X", TooltipText = "Close", FocusMode = FocusModeEnum.None, Name = "Close", CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TitleButtonWidth), UiTheme.Px(UiTheme.WarpButtonHeight)) };
        close.Pressed += () => Visible = false;
        bar.AddChild(close);
        Handle = bar;
        column.AddChild(bar);

        _header = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _header.Name = "Header";
        column.AddChild(_header);
        column.AddChild(UiKit.Section("Crew"));
        _crewRows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "CrewRows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var crewScroll = UiKit.Scroll(_crewRows);
        crewScroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        crewScroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(MaxListHeight));
        column.AddChild(crewScroll);
        _applicantHeading = UiKit.Section("Applicants");
        column.AddChild(_applicantHeading);
        _applicantRows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "ApplicantRows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _applicantScroll = UiKit.Scroll(_applicantRows);
        _applicantScroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _applicantScroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(MaxListHeight * 0.55f));
        column.AddChild(_applicantScroll);
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _status.Name = "Status";
        column.AddChild(_status);
        AddChild(column);
        VisibilityChanged += () =>
        {
            if (Visible)
                Refresh();
        };
    }

    /// <summary>The headline as drawn.</summary>
    public string HeaderText => _header.Text;

    /// <summary>The crew rows as drawn, in order.</summary>
    public IReadOnlyList<string> CrewTexts => _crewTexts;

    /// <summary>The applicant rows as drawn, in order.</summary>
    public IReadOnlyList<string> ApplicantTexts => _applicantTexts;

    /// <summary>The last action's result line.</summary>
    public string StatusText => _status.Text;

    /// <summary>The Hire button of applicant <paramref name="index"/>, or null.</summary>
    public Button? HireButton(int index) => _applicantRows.FindChild("Hire_" + index.ToString(CultureInfo.InvariantCulture), true, false) as Button;

    /// <summary>The Dismiss button of the person called <paramref name="name"/>, or null.</summary>
    public Button? DismissButton(string name) => _crewRows.FindChild("Dismiss_" + name, true, false) as Button;

    /// <summary>Opens or closes the window (refreshing it when it opens).</summary>
    public void Toggle(bool? open = null)
    {
        Visible = open ?? !Visible;
        if (Visible)
            Refresh();
    }

    /// <summary>Redraws from the session when something changed.</summary>
    public void Refresh()
    {
        var model = AstronautComplexModel.Build(_session);
        _header.Text = model.Header;
        _applicantHeading.Visible = model.Hires;
        _applicantScroll.Visible = model.Hires;
        if (model.Signature == _shown)
            return;
        _shown = model.Signature;
        Clear(_crewRows);
        Clear(_applicantRows);
        _crewTexts.Clear();
        _applicantTexts.Clear();
        foreach (var row in model.Crew)
        {
            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass, Name = "Crew_" + row.Name, TooltipText = row.Detail };
            var text = row.Name + "  " + row.Role + "  " + row.Stars + "  " + row.Status;
            var label = UiKit.Text(text, UiTheme.FontBody, row.Status == "Available" ? UiTheme.Text : UiTheme.TextDim);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.CustomMinimumSize = new Vector2(UiTheme.Px(RowTextWidth), 0);
            line.AddChild(label);
            if (model.Hires)
            {
                var dismiss = UiKit.ActionButton("Dismiss", row.FireRefusal ?? "Remove this person from the roster");
                dismiss.Name = "Dismiss_" + row.Name;
                dismiss.Disabled = row.FireRefusal is not null;
                dismiss.CustomMinimumSize = new Vector2(UiTheme.Px(ButtonWidth), 0);
                var name = row.Name;
                dismiss.Pressed += () =>
                {
                    _status.Text = _session.Fire(name) ?? (name + " dismissed");
                    _shown = "";
                    Refresh();
                };
                line.AddChild(dismiss);
            }
            _crewRows.AddChild(line);
            _crewTexts.Add(text);
        }
        foreach (var row in model.Applicants)
        {
            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass, Name = "Applicant_" + row.Index };
            var text = row.Name + "  " + row.Role + "  " + row.Traits;
            var label = UiKit.Text(text, UiTheme.FontBody, UiTheme.Text);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.CustomMinimumSize = new Vector2(UiTheme.Px(RowTextWidth), 0);
            line.AddChild(label);
            var price = _session.Hiring.NextCost.ToString("#,##0", CultureInfo.InvariantCulture);
            var hire = UiKit.ActionButton("Hire", row.HireRefusal ?? "Hire for " + price + " funds");
            hire.Name = "Hire_" + row.Index.ToString(CultureInfo.InvariantCulture);
            hire.Disabled = row.HireRefusal is not null;
            hire.CustomMinimumSize = new Vector2(UiTheme.Px(ButtonWidth), 0);
            var index = row.Index;
            hire.Pressed += () =>
            {
                _status.Text = _session.Hire(index) ?? "Hired";
                _shown = "";
                Refresh();
            };
            line.AddChild(hire);
            _applicantRows.AddChild(line);
            _applicantTexts.Add(text);
        }
        CallDeferred(Control.MethodName.ResetSize);
    }

    private static void Clear(Control box)
    {
        foreach (var child in box.GetChildren())
        {
            box.RemoveChild(child);
            child.QueueFree();
        }
    }
}
