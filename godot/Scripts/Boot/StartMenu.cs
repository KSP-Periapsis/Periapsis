// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The start menu (plan 272): Continue (the newest save point of the most recently played game), New Game, Load Game (the games, then the save
/// points of the chosen one) and a way back to the install folder. The Godot counterpart of the Unity <c>StartMenuUI</c>, in the kit style only. It
/// lists and asks: what a choice does (create the game, enter flight) is <see cref="BootFlow"/>'s.
/// </summary>
public sealed partial class StartMenu : Control
{
    private readonly GameFolder _folder;
    private readonly Label _message = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
    private readonly VBoxContainer _mainPage = new();
    private readonly VBoxContainer _newPage = new();
    private readonly VBoxContainer _loadPage = new();
    private readonly LineEdit _newName = new();
    private readonly VBoxContainer _gameList = new();
    private readonly VBoxContainer _pointList = new();
    private readonly Label _pointCaption = UiKit.Section("Save points");
    private readonly List<string> _listedGames = new();
    private readonly List<string> _listedPoints = new();
    private Button _continue = null!;

    public StartMenu(GameFolder folder) => _folder = folder;

    /// <summary>Raised with the name the player typed when New Game is confirmed.</summary>
    public event Action<string>? NewGameRequested;

    /// <summary>Raised with the game and save point to enter.</summary>
    public event Action<string, string>? ResumeRequested;

    /// <summary>Raised when the player asks to pick the install folder again.</summary>
    public event Action? ChangeInstallRequested;

    /// <summary>Raised when the player asks to leave.</summary>
    public event Action? ExitRequested;

    /// <summary>The games listed in the Load page, newest first (display names), as of the last refresh.</summary>
    public IReadOnlyList<string> ListedGames => _listedGames;

    /// <summary>The save points listed for the selected game (names), as of the last selection.</summary>
    public IReadOnlyList<string> ListedSavePoints => _listedPoints;

    /// <summary>The text of the message line (an error from a failed load, or empty).</summary>
    public string MessageText => _message.Text;

    /// <summary>The caption of the Continue button.</summary>
    public string ContinueText => _continue.Text;

    /// <summary>True while Continue is clickable (some game has a save point).</summary>
    public bool CanContinue => !_continue.Disabled;

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var back = new ColorRect { Color = new Color(0.01f, 0.01f, 0.03f), MouseFilter = MouseFilterEnum.Ignore };
        back.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(back);
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);

        var column = new VBoxContainer { CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.MenuWidth), 0) };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 1.5f));
        var title = UiKit.Text("PERIAPSIS", UiTheme.FontTitle);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);
        var subtitle = UiKit.Text("Godot head, experimental", UiTheme.FontCaption, UiTheme.TextDim);
        subtitle.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(subtitle);
        column.AddChild(UiKit.HorizontalDivider());

        BuildMain();
        BuildNew();
        BuildLoad();
        column.AddChild(_mainPage);
        column.AddChild(_newPage);
        column.AddChild(_loadPage);
        _message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_message);
        centre.AddChild(UiKit.Panel(column, active: true));
        ShowPage(_mainPage);
    }

    /// <summary>Shows a line under the pages (a failed load); <paramref name="error"/> colours it as one.</summary>
    public void ShowMessage(string text, bool error)
    {
        _message.Text = text;
        _message.AddThemeColorOverride("font_color", error ? UiTheme.Danger : UiTheme.TextDim);
    }

    /// <summary>Continue: enters the newest save point of the most recently played game (what the button does).</summary>
    public void Continue()
    {
        if (FindContinue() is { } found)
            ResumeRequested?.Invoke(found.Slug, found.Point.Name);
    }

    /// <summary>Opens the Load page with the games listed.</summary>
    public void OpenLoad()
    {
        RefreshGames();
        ClearList(_pointList);
        _listedPoints.Clear();
        _pointCaption.Text = "SAVE POINTS";
        ShowPage(_loadPage);
    }

    /// <summary>Selects a game in the Load page: lists its save points.</summary>
    public void SelectGame(string slug)
    {
        ClearList(_pointList);
        _listedPoints.Clear();
        var game = _folder.TryGetGame(slug);
        _pointCaption.Text = ("Save points of " + (game?.Info.Name ?? slug)).ToUpperInvariant();
        var points = _folder.ListSavePoints(slug);
        if (points.Count == 0)
            _pointList.AddChild(UiKit.Text("No save points", UiTheme.FontBody, UiTheme.TextDim));
        foreach (var point in points)
        {
            _listedPoints.Add(point.Name);
            var captured = point.Name;
            var button = UiKit.ActionButton(Describe(point));
            button.Alignment = HorizontalAlignment.Left;
            button.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
            button.Pressed += () => ResumeRequested?.Invoke(slug, captured);
            _pointList.AddChild(button);
        }
    }

    /// <summary>Enters a save point (what clicking it in the list does).</summary>
    public void Load(string slug, string point) => ResumeRequested?.Invoke(slug, point);

    /// <summary>Opens the New Game page.</summary>
    public void OpenNewGame()
    {
        _newName.Text = "";
        ShowPage(_newPage);
        _newName.GrabFocus();
    }

    /// <summary>Confirms New Game with <paramref name="name"/> (blank is refused with a message).</summary>
    public void CreateGame(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            ShowMessage("Give the game a name.", true);
            return;
        }
        NewGameRequested?.Invoke(name.Trim());
    }

    private void BuildMain()
    {
        _mainPage.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _continue = MenuButton("Continue", Continue);
        _mainPage.AddChild(_continue);
        _mainPage.AddChild(MenuButton("New Game", OpenNewGame));
        _mainPage.AddChild(MenuButton("Load Game", OpenLoad));
        _mainPage.AddChild(MenuButton("Change install folder", () => ChangeInstallRequested?.Invoke()));
        _mainPage.AddChild(MenuButton("Exit", () => ExitRequested?.Invoke()));
    }

    private void BuildNew()
    {
        _newPage.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _newPage.AddChild(UiKit.Section("New game"));
        _newName.PlaceholderText = "Name of the game";
        _newName.TextSubmitted += CreateGame;
        _newPage.AddChild(_newName);
        _newPage.AddChild(MenuButton("Create and launch", () => CreateGame(_newName.Text)));
        _newPage.AddChild(MenuButton("Back", () => ShowPage(_mainPage)));
    }

    private void BuildLoad()
    {
        _loadPage.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 2f));
        columns.AddChild(ListColumn(UiKit.Section("Games"), _gameList));
        columns.AddChild(ListColumn(_pointCaption, _pointList));
        _loadPage.AddChild(columns);
        _loadPage.AddChild(MenuButton("Back", () => ShowPage(_mainPage)));
    }

    private static Button MenuButton(string text, Action pressed)
    {
        var button = UiKit.ActionButton(text);
        button.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        button.Pressed += pressed;
        return button;
    }

    private static VBoxContainer ListColumn(Label caption, VBoxContainer list)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        box.AddChild(caption);
        list.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var scroll = UiKit.Scroll(list);
        scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuListHeight));
        box.AddChild(scroll);
        return box;
    }

    private void RefreshGames()
    {
        ClearList(_gameList);
        _listedGames.Clear();
        var games = _folder.EnumerateGames();
        if (games.Count == 0)
            _gameList.AddChild(UiKit.Text("No saved games", UiTheme.FontBody, UiTheme.TextDim));
        foreach (var game in games)
        {
            _listedGames.Add(game.Info.Name);
            var slug = game.Slug;
            var button = UiKit.ActionButton(game.Info.Name);
            button.Alignment = HorizontalAlignment.Left;
            button.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
            button.Pressed += () => SelectGame(slug);
            _gameList.AddChild(button);
        }
    }

    private void RefreshContinue()
    {
        var found = FindContinue();
        _continue.Disabled = found is null;
        _continue.Text = found is { } f ? $"Continue: {f.Name}, {f.Point.Name}" : "Continue (no saved game)";
    }

    private (string Slug, string Name, SavePointEntry Point)? FindContinue()
    {
        foreach (var game in _folder.EnumerateGames())
        {
            var points = _folder.ListSavePoints(game.Slug);
            if (points.Count > 0)
                return (game.Slug, game.Info.Name, points[0]);
        }
        return null;
    }

    private void ShowPage(Control page)
    {
        _mainPage.Visible = page == _mainPage;
        _newPage.Visible = page == _newPage;
        _loadPage.Visible = page == _loadPage;
        if (page == _mainPage)
            RefreshContinue();
    }

    private static void ClearList(Control list)
    {
        foreach (var child in list.GetChildren())
        {
            list.RemoveChild(child);
            child.QueueFree();
        }
    }

    private static string Describe(SavePointEntry point) =>
        string.Format(CultureInfo.InvariantCulture, "{0}   UT {1:F0} s   {2} vessel(s)", point.Name, point.Meta.UniversalTime, point.Meta.VesselCount);
}
