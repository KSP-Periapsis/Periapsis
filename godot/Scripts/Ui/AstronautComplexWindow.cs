// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The Astronaut Complex (plan 408, career step 11): the roster with each person's trait, level stars and status, and, in a career game, the applicants with a Hire button and a Dismiss
/// button on an idle member. A movable window (<see cref="DraggablePanel"/>, key <c>astronaut-complex</c>). It decides nothing: rows, words and refusals are <see cref="AstronautComplexModel"/>'s.
/// </summary>
public sealed partial class AstronautComplexWindow : DraggablePanel
{
    /// <summary>Smallest unscaled width of the window. [H] our choice.</summary>
    public const float Width = 760f;

    /// <summary>Largest unscaled width and height (plan 412: about two thirds of the screen up to this). [H] our choice.</summary>
    public const float MaxWidth = 1400f, MaxHeight = 1000f;

    /// <summary>Share of the screen the window takes. [H] the owner asked for 60 to 70 percent.</summary>
    public const float ScreenShare = 0.65f;

    /// <summary>Unscaled side of a row's portrait.</summary>
    public const float PortraitSide = 56f;

    /// <summary>Unscaled width reserved for a row's text and for its button, so the buttons line up. [H] our choice.</summary>
    private const float RowTextWidth = 560f, ButtonWidth = 90f;

    private readonly string? _dataDirectory;
    private ScrollContainer _crewScroll = null!;
    private string _portraitSignature = "";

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

    public AstronautComplexWindow(DemoFreePlaySession session, string? dataDirectory = null)
    {
        _session = session;
        _dataDirectory = dataDirectory;
        WindowKey = "astronaut-complex";
        CloseOnEscape = true;
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Name = "AstronautComplexWindow";
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        column.AddChild(UiKit.TitleBar(this, Txt.Get("#PERI_l4_acw_title"), out _));

        _header = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _header.Name = "Header";
        column.AddChild(_header);
        column.AddChild(UiKit.Section(Txt.Get("#PERI_ed_crew")));
        _crewRows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "CrewRows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var crewScroll = UiKit.Scroll(_crewRows);
        crewScroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        crewScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        crewScroll.SizeFlagsStretchRatio = 2f;
        _crewScroll = crewScroll;
        crewScroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(180f));
        column.AddChild(crewScroll);
        _applicantHeading = UiKit.Section(Txt.Get("#PERI_l4_acw_applicants"));
        column.AddChild(_applicantHeading);
        _applicantRows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "ApplicantRows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _applicantScroll = UiKit.Scroll(_applicantRows);
        _applicantScroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _applicantScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        _applicantScroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(120f));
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
        {
            SizeToViewport();
            Refresh();
        }
    }

    /// <summary>Sizes the window to about two thirds of the screen (within the maximum) and, unless the player has moved it, centres it.</summary>
    public void SizeToViewport()
    {
        var view = GetViewport().GetVisibleRect().Size;
        FitToScreen(new Vector2(Mathf.Clamp(view.X * ScreenShare, UiTheme.Px(Width), UiTheme.Px(MaxWidth)), Mathf.Clamp(view.Y * ScreenShare, UiTheme.Px(420f), UiTheme.Px(MaxHeight))), new Vector2(UiTheme.Px(Width), UiTheme.Px(420f)));
    }

    /// <summary>The portraits of the rows (crew and applicants), for the harness.</summary>
    public IReadOnlyList<CrewPortraitTile> Portraits
    {
        get
        {
            var list = new List<CrewPortraitTile>();
            foreach (var box in new[] { _crewRows, _applicantRows })
                foreach (var row in box.GetChildren())
                    foreach (var child in row.GetChildren())
                        if (child is CrewPortraitTile tile)
                            list.Add(tile);
            return list;
        }
    }

    private Control? Portrait(string name, bool female, string level, bool slim = false)
    {
        if (_dataDirectory is null)
            return null;
        var side = UiTheme.Px(PortraitSide);
        var tile = new CrewPortraitTile(name, "", female, _dataDirectory, () => CrewMood.Calm, _ => { }, slim)
        {
            StaticSnapshot = true, Compact = true, SnapshotKey = name + "|" + (female ? "f" : "m") + (slim ? "s" : "") + "|" + level,
        };
        tile.CustomMinimumSize = new Vector2(side, side);
        tile.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        return tile;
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
            if (Portrait(row.Name, _session.Roster.Find(row.Name)?.Female == true, row.Stars, CrewFigureLibrary.IsSlim(_session.Roster.Find(row.Name))) is { } crewFace)
                line.AddChild(crewFace);
            var text = row.Name + "  " + row.Role + "  " + row.Stars + "  " + row.Status;
            var label = UiKit.Text(text, UiTheme.FontBody, row.Status == AstronautComplexModel.StatusWord(CrewStatus.Available) ? UiTheme.Text : UiTheme.TextDim);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.CustomMinimumSize = new Vector2(UiTheme.Px(RowTextWidth), 0);
            line.AddChild(label);
            if (model.Hires)
            {
                var dismiss = UiKit.ActionButton(Txt.Get("#PERI_l4_acw_dismiss"), row.FireRefusal ?? Txt.Get("#PERI_l4_acw_tip_dismiss"));
                dismiss.Name = "Dismiss_" + row.Name;
                dismiss.Disabled = row.FireRefusal is not null;
                dismiss.CustomMinimumSize = new Vector2(UiTheme.Px(ButtonWidth), 0);
                dismiss.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
                dismiss.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                var name = row.Name;
                dismiss.Pressed += () =>
                {
                    _status.Text = _session.Fire(name) ?? Txt.Get("#PERI_l4_acw_dismissed", name);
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
            if (Portrait(row.Name, _session.Applicants()[row.Index].Female, "applicant") is { } applicantFace)
                line.AddChild(applicantFace);
            var text = row.Name + "  " + row.Role + "  " + row.Traits;
            var label = UiKit.Text(text, UiTheme.FontBody, UiTheme.Text);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.CustomMinimumSize = new Vector2(UiTheme.Px(RowTextWidth), 0);
            line.AddChild(label);
            var price = _session.Hiring.NextCost.ToString("#,##0", CultureInfo.InvariantCulture);
            var hire = UiKit.ActionButton(Txt.Get("#PERI_l4_acw_hire"), row.HireRefusal ?? Txt.Get("#PERI_l4_acw_tip_hire", price));
            hire.Name = "Hire_" + row.Index.ToString(CultureInfo.InvariantCulture);
            hire.Disabled = row.HireRefusal is not null;
            hire.CustomMinimumSize = new Vector2(UiTheme.Px(ButtonWidth), 0);
            hire.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            hire.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var index = row.Index;
            hire.Pressed += () =>
            {
                _status.Text = _session.Hire(index) ?? Txt.Get("#PERI_l4_acw_hired");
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
