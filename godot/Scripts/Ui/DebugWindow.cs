// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>What the debug window asks of the flight: the bodies it lists, the two placements, and a line on the active craft (plan 332).</summary>
/// <param name="Bodies">The bodies a placement can go to (id and name), in the world's order.</param>
/// <param name="SetOrbit">Puts the active craft in a circular orbit: body id, altitude in metres, allow dangerous (skip the atmosphere check). Returns whether it worked and the line to show.</param>
/// <param name="Land">Lands the active craft: body id, latitude and longitude in degrees. Returns whether it worked and the line to show.</param>
/// <param name="Craft">One line on the active craft (its name and where it is), or "no craft in flight".</param>
/// <param name="CurrentBody">The id of the body the active craft is at (the pickers start on it), or -1.</param>
/// <param name="Sites">
/// Plan 346: the placed sites the window can go to (launch sites, installations and anomalies on every body): a label, the body and the geodetic latitude and
/// longitude, in degrees, of a spot beside the object to land at. Null: no list.
/// </param>
/// <param name="Science">Plan 404: the science subject text for an experiment id (null or empty: the situation and biome only). Null: no science section.</param>
/// <param name="Experiments">Plan 404: the experiments the science section offers (id and title). Null or empty: no section.</param>
/// <param name="Career">Plan 407: the research cheats (add science, unlock every technology), offered in a science or career game. Null: no section.</param>
/// <param name="CommNet">Plan 425 (commnet steps 01 and 02): the active craft's antenna power, the DSN power and the ground stations, as lines of text. Null: no section.</param>
public sealed record DebugActions(
    Func<IReadOnlyList<(int Id, string Name)>> Bodies,
    Func<int, double, bool, (bool Ok, string Message)> SetOrbit,
    Func<int, double, double, (bool Ok, string Message)> Land,
    Func<string> Craft,
    Func<int> CurrentBody,
    Func<IReadOnlyList<(string Label, int BodyId, double Latitude, double Longitude)>>? Sites = null,
    Func<string?, string>? Science = null,
    Func<IReadOnlyList<(string Id, string Title)>>? Experiments = null,
    DebugCareerActions? Career = null,
    Func<IReadOnlyList<string>>? CommNet = null);

/// <summary>The research cheats of the debug window (plan 407, career README rule 5): they are also the harness's scenario setup.</summary>
/// <param name="Enabled">True in a science or career game (the section is shown only then).</param>
/// <param name="AddScience">Adds science points to the balance.</param>
/// <param name="UnlockAll">Researches every technology without spending anything.</param>
/// <param name="AddFunds">Plan 415: adds funds to the balance (a career game); null: no such button.</param>
/// <param name="UpgradeFacilities">Plan 417: raises every building to the top level (a career game); null: no such button.</param>
/// <param name="AddReputation">Plan 421: adds reputation, undiminished by the difficulty (a career game); null: no such button.</param>
/// <param name="RefreshContracts">Plan 421: throws the unaccepted contract offers away and makes new ones (a career game); null: no such button.</param>
public sealed record DebugCareerActions(Func<bool> Enabled, Action<double> AddScience, Action UnlockAll, Action<double>? AddFunds = null, Action? UpgradeFacilities = null, Action<double>? AddReputation = null, Action? RefreshContracts = null);

/// <summary>
/// The debug window (plan 332): opened with Alt+F12 or from the settings window, a small panel over the flight that moves the active craft without flying there.
/// <b>Set orbit</b> puts it in a circular orbit at an altitude (kilometres) round a chosen body; <b>Land</b> puts it at rest on the surface of a chosen body at a latitude and
/// longitude (degrees). It acts on the active craft only, through <see cref="DebugActions"/>. It is not modal: the flight stays visible and keeps running behind it,
/// except that the flight keys are not read while a number is being typed (<see cref="TypingInField"/>).
/// </summary>
public sealed partial class DebugWindow : DraggablePanel
{
    private readonly DebugActions _actions;
    private readonly List<int> _bodyIds = new();
    private OptionButton _orbitBody = null!;
    private OptionButton _landBody = null!;
    private LineEdit _altitude = null!;
    private LineEdit _latitude = null!;
    private LineEdit _longitude = null!;
    private OptionButton? _siteChoice;
    private IReadOnlyList<(string Label, int BodyId, double Latitude, double Longitude)> _sites = Array.Empty<(string, int, double, double)>();
    private Label _craft = null!;
    private VBoxContainer _column = null!;
    private ScrollContainer _scroll = null!;
    private Label? _science;
    private Label? _commNet;
    private OptionButton? _experimentChoice;
    private IReadOnlyList<(string Id, string Title)> _experiments = Array.Empty<(string, string)>();
    private Label _status = null!;
    private double _refresh;

    public DebugWindow(DebugActions actions)
    {
        _actions = actions;
        Name = "DebugWindow";
        MouseFilter = MouseFilterEnum.Stop;
        WindowKey = "debug"; // plan 363: movable, the place kept per game
    }

    /// <summary>Raised when the window asks to be closed.</summary>
    public event Action? CloseRequested;

    /// <summary>The altitude field (kilometres).</summary>
    public LineEdit AltitudeField => _altitude;
    private CheckBox _allowDangerous = null!;
    /// <summary>Plan 374: the checkbox that lets Set orbit place a craft inside the atmosphere.</summary>
    public CheckBox AllowDangerous => _allowDangerous;

    /// <summary>The latitude field (degrees).</summary>
    public LineEdit LatitudeField => _latitude;

    /// <summary>The longitude field (degrees).</summary>
    public LineEdit LongitudeField => _longitude;

    /// <summary>The body choice of the orbit row.</summary>
    public OptionButton OrbitBody => _orbitBody;

    /// <summary>The body choice of the landing row.</summary>
    public OptionButton LandBody => _landBody;

    /// <summary>The site choice of the "Go to site" row (plan 346), or null when no sites are offered.</summary>
    public OptionButton? SiteChoice => _siteChoice;

    /// <summary>The last result line.</summary>
    public string Status => _status.Text;

    /// <summary>Plan 404: the science subject label (situation, biome, the chosen experiment's subject id), or null when the section is not offered.</summary>
    public Label? ScienceLabel => _science;

    /// <summary>Plan 404: the experiment choice of the science section, or null.</summary>
    public OptionButton? ExperimentChoice => _experimentChoice;

    /// <summary>The line on the active craft.</summary>
    public string CraftLine => _craft.Text;

    /// <summary>Plan 425: the communication readout label (antennas, DSN power, ground stations), or null when the section is not offered.</summary>
    public Label? CommNetLabel => _commNet;

    /// <summary>True while a text field has the keyboard (the flight keys must not be read then: a typed full stop would warp).</summary>
    public bool TypingInField => IsInsideTree() && GetViewport().GuiGetFocusOwner() is LineEdit;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle(true));
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.DebugWindowWidth), 0) };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        // Plan 404: the window scrolls when its rows are taller than the screen (the science section made it so at 1152x648).
        _column = column;
        _scroll = UiKit.Scroll(column);
        _scroll.Name = "DebugScroll";
        AddChild(_scroll);

        var header = new HBoxContainer();
        var title = UiKit.Text("Debug", UiTheme.FontHeading);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(title);
        var close = UiKit.ActionButton("Close");
        close.Name = "Close";
        close.Pressed += () => CloseRequested?.Invoke();
        header.AddChild(close);
        column.AddChild(header);
        _craft = UiKit.Text(_actions.Craft(), UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_craft);
        column.AddChild(UiKit.HorizontalDivider());

        if (_actions.Science is not null && _actions.Experiments is { } experimentList && experimentList() is { Count: > 0 } experiments)
        {
            _experiments = experiments;
            column.AddChild(UiKit.Section("Science subject"));
            _experimentChoice = new OptionButton
            {
                Name = "Experiment", FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(UiTheme.Px(220), UiTheme.Px(UiTheme.SettingsRowHeight)),
                SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
            };
            foreach (var experiment in experiments)
                _experimentChoice.AddItem(experiment.Title);
            _experimentChoice.Select(0);
            _experimentChoice.ItemSelected += _ => RefreshScience();
            column.AddChild(UiKit.FormRow("Experiment", _experimentChoice));
            _science = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
            _science.Name = "ScienceSubject";
            _science.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _science.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.DebugWindowWidth), 0);
            column.AddChild(_science);
            RefreshScience();
        }
        if (_actions.CommNet is { } commNet)
        {
            column.AddChild(UiKit.Section("Communication"));
            _commNet = UiKit.Text(string.Join("\n", commNet()), UiTheme.FontCaption, UiTheme.TextDim);
            _commNet.Name = "CommNetReadout";
            _commNet.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _commNet.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.DebugWindowWidth), 0);
            column.AddChild(_commNet);
            column.AddChild(UiKit.HorizontalDivider());
        }
        if (_science is not null)
            column.AddChild(UiKit.HorizontalDivider());


        if (_actions.Career is { } career && career.Enabled())
        {
            column.AddChild(UiKit.Section("Research"));
            var science = UiKit.ActionButton("Add 100 science", "Adds 100 science points to the balance");
            science.Name = "AddScience";
            science.Pressed += () => career.AddScience(100.0);
            column.AddChild(science);
            var unlock = UiKit.ActionButton("Unlock all technologies", "Researches every technology without spending science");
            unlock.Name = "UnlockAllTech";
            unlock.Pressed += () => career.UnlockAll();
            column.AddChild(unlock);
            if (career.AddFunds is { } addFunds)
            {
                var funds = UiKit.ActionButton("Add 10,000 funds", "Adds 10,000 funds to the balance (a career game)");
                funds.Name = "AddFunds";
                funds.Pressed += () => addFunds(10000.0);
                column.AddChild(funds);
            }
            if (career.UpgradeFacilities is { } upgradeFacilities)
            {
                var upgrade = UiKit.ActionButton("Upgrade all buildings", "Raises every building to its top level without paying (a career game)");
                upgrade.Name = "UpgradeFacilities";
                upgrade.Pressed += () => upgradeFacilities();
                column.AddChild(upgrade);
            }
            if (career.AddReputation is { } addReputation)
            {
                var reputation = UiKit.ActionButton("Add 50 reputation", "Adds 50 reputation (a career game)");
                reputation.Name = "AddReputation";
                reputation.Pressed += () => addReputation(50.0);
                column.AddChild(reputation);
            }
            if (career.RefreshContracts is { } refreshContracts)
            {
                var refresh = UiKit.ActionButton("Refresh contract offers", "Throws the unaccepted offers away and makes new ones (a career game)");
                refresh.Name = "RefreshContracts";
                refresh.Pressed += () => refreshContracts();
                column.AddChild(refresh);
            }
            column.AddChild(UiKit.HorizontalDivider());
        }

        var bodies = _actions.Bodies();
        foreach (var body in bodies)
            _bodyIds.Add(body.Id);

        column.AddChild(UiKit.Section("Set orbit"));
        _orbitBody = BodyPicker("OrbitBody", bodies);
        var start = _bodyIds.IndexOf(_actions.CurrentBody());
        if (start >= 0)
            _orbitBody.Select(start);
        column.AddChild(UiKit.FormRow("Body", _orbitBody));
        _altitude = Field("Altitude", "100");
        column.AddChild(UiKit.FormRow("Altitude (km)", _altitude));
        var orbit = UiKit.ActionButton("Set circular orbit");
        orbit.Name = "SetOrbit";
        orbit.Pressed += SetOrbit;
        _allowDangerous = new CheckBox { Text = "Allow dangerous", ButtonPressed = false, Name = "AllowDangerous" };
        column.AddChild(UiKit.FormRow("", _allowDangerous));
        column.AddChild(UiKit.FormRow("", orbit));

        column.AddChild(UiKit.HorizontalDivider());
        column.AddChild(UiKit.Section("Land on surface"));
        _landBody = BodyPicker("LandBody", bodies);
        if (start >= 0)
            _landBody.Select(start);
        column.AddChild(UiKit.FormRow("Body", _landBody));
        _latitude = Field("Latitude", "0");
        column.AddChild(UiKit.FormRow("Latitude (deg)", _latitude));
        _longitude = Field("Longitude", "0");
        column.AddChild(UiKit.FormRow("Longitude (deg)", _longitude));
        var land = UiKit.ActionButton("Land here");
        land.Name = "Land";
        land.Pressed += Land;
        column.AddChild(UiKit.FormRow("", land));

        if (_actions.Sites is { } siteList && siteList() is { Count: > 0 } sites)
        {
            _sites = sites;
            column.AddChild(UiKit.HorizontalDivider());
            column.AddChild(UiKit.Section("Go to site"));
            _siteChoice = new OptionButton
            {
                Name = "Site", FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(UiTheme.Px(220), UiTheme.Px(UiTheme.SettingsRowHeight)),
                SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
            };
            foreach (var site in sites)
                _siteChoice.AddItem(site.Label);
            _siteChoice.Select(0);
            column.AddChild(UiKit.FormRow("Site", _siteChoice));
            var go = UiKit.ActionButton("Go to site");
            go.Name = "GoToSite";
            go.Pressed += GoToSite;
            column.AddChild(UiKit.FormRow("", go));
        }

        column.AddChild(UiKit.HorizontalDivider());
        _status = UiKit.Text("Acts on the active craft only.", UiTheme.FontCaption, UiTheme.TextDim);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.DebugWindowWidth), 0);
        column.AddChild(_status);
        FitToScreen();
    }

    /// <summary>Plan 404: caps the window's height at what the screen holds (less the margins); the rows scroll beyond it.</summary>
    private void FitToScreen()
    {
        var limit = GetViewportRect().Size.Y - UiTheme.Px(UiTheme.Margin * 6);
        _scroll.CustomMinimumSize = new Vector2(0, Mathf.Min(_column.GetCombinedMinimumSize().Y, Mathf.Max(limit, UiTheme.Px(200))));
    }

    public override void _Process(double delta)
    {
        _refresh -= delta;
        if (_refresh > 0)
            return;
        _refresh = 0.5;
        if (_commNet is not null)
            _commNet.Text = string.Join("\n", _actions.CommNet!());
        _craft.Text = _actions.Craft();
        RefreshScience();
        FitToScreen();
    }

    /// <summary>Plan 404: rewrites the science subject label from the flight (the chosen experiment's subject).</summary>
    public void RefreshScience()
    {
        if (_science is null || _actions.Science is not { } text)
            return;
        var index = _experimentChoice is { Selected: >= 0 } choice ? choice.Selected : -1;
        _science.Text = text(index >= 0 && index < _experiments.Count ? _experiments[index].Id : null);
    }

    public override void _Input(InputEvent @event)
    {
        // Plan 340: a click outside the field being edited, like Enter in it, gives the keyboard back to the game.
        if (@event is InputEventMouseButton { Pressed: true } && GetViewport().GuiGetFocusOwner() is LineEdit edit
            && !edit.GetGlobalRect().HasPoint(edit.GetGlobalMousePosition()))
            edit.ReleaseFocus();
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && TypingInField)
        {
            // Escape leaves the field first; the window stays.
            GetViewport().GuiReleaseFocus();
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>The Set orbit button: reads the body and the altitude and asks the flight.</summary>
    public void SetOrbit()
    {
        if (!TryNumber(_altitude, "altitude", out var kilometres))
            return;
        var (_, message) = _actions.SetOrbit(BodyId(_orbitBody), kilometres * 1000.0, _allowDangerous.ButtonPressed);
        _status.Text = message;
        _craft.Text = _actions.Craft();
    }

    /// <summary>The Land button: reads the body, latitude and longitude and asks the flight.</summary>
    public void Land()
    {
        if (!TryNumber(_latitude, "latitude", out var latitude) || !TryNumber(_longitude, "longitude", out var longitude))
            return;
        var (_, message) = _actions.Land(BodyId(_landBody), latitude, longitude);
        _status.Text = message;
        _craft.Text = _actions.Craft();
    }

    /// <summary>The Go to site button (plan 346): lands the active craft beside the chosen object, by the same action as Land.</summary>
    public void GoToSite() => GoToSite(_siteChoice is { Selected: >= 0 } choice ? choice.Selected : -1);

    /// <summary>Goes to the site at an index of the list.</summary>
    public void GoToSite(int index)
    {
        if (index < 0 || index >= _sites.Count)
            return;
        var site = _sites[index];
        _siteChoice?.Select(index);
        // The landing row shows where it went.
        var bodyIndex = _bodyIds.IndexOf(site.BodyId);
        if (bodyIndex >= 0)
            _landBody.Select(bodyIndex);
        _latitude.Text = site.Latitude.ToString("F5", CultureInfo.InvariantCulture);
        _longitude.Text = site.Longitude.ToString("F5", CultureInfo.InvariantCulture);
        var (_, message) = _actions.Land(site.BodyId, site.Latitude, site.Longitude);
        _status.Text = message;
        _craft.Text = _actions.Craft();
    }

    private int BodyId(OptionButton picker) => picker.Selected >= 0 && picker.Selected < _bodyIds.Count ? _bodyIds[picker.Selected] : -1;

    private bool TryNumber(LineEdit field, string what, out double value)
    {
        var text = field.Text.Trim().Replace(',', '.');
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !double.IsNaN(value) && !double.IsInfinity(value))
            return true;
        _status.Text = $"The {what} is not a number.";
        return false;
    }

    private static OptionButton BodyPicker(string name, IReadOnlyList<(int Id, string Name)> bodies)
    {
        var picker = new OptionButton
        {
            Name = name, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(UiTheme.Px(160), UiTheme.Px(UiTheme.SettingsRowHeight)),
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
        };
        foreach (var body in bodies)
            picker.AddItem(body.Name);
        if (bodies.Count > 0)
            picker.Select(0);
        return picker;
    }

    private static LineEdit Field(string name, string text)
    {
        var field = new LineEdit
        {
            Name = name, Text = text, CustomMinimumSize = new Vector2(UiTheme.Px(120), UiTheme.Px(UiTheme.SettingsRowHeight)),
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
        };
        // Plan 340: Enter leaves the field, so the flight keys work again.
        field.TextSubmitted += _ => field.ReleaseFocus();
        return field;
    }
}
