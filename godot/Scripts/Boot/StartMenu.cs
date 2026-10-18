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
/// lists and asks: what a choice does (create the game, enter flight, delete a game) is <see cref="BootFlow"/>'s. Plan 310: a game in the Load list has a delete button, and both deleting a
/// game and giving a new game the name of an existing one ask first (a confirm page with the question and a Delete or Overwrite button); nothing is raised until the player confirms.
/// </summary>
public sealed partial class StartMenu : Control
{
    private readonly GameFolder _folder;
    private readonly Label _message = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
    private readonly VBoxContainer _mainPage = new();
    private readonly VBoxContainer _newPage = new();
    private readonly VBoxContainer _loadPage = new();
    private readonly VBoxContainer _confirmPage = new();
    private readonly Label _confirmText = UiKit.Text("", UiTheme.FontBody);
    private Button _confirmYes = null!;
    private Control _confirmBack = null!;
    private Action? _confirmed;
    private readonly LineEdit _newName = new();
    private readonly VBoxContainer _gameList = new();
    private readonly VBoxContainer _pointList = new();
    private readonly Label _pointCaption = UiKit.Section("Save points");
    private readonly List<string> _listedGames = new();
    private readonly List<string> _listedPoints = new();
    private Button _continue = null!;
    private Button _flagButton = null!;
    private Ui.FlagPicker? _flagPicker;

    public StartMenu(GameFolder folder) => _folder = folder;

    /// <summary>Raised with the name the player typed when New Game is confirmed; the second argument is true when a game of that name exists and the player agreed to replace it.</summary>
    public event Action<string, bool>? NewGameRequested;

    /// <summary>Raised with the slug of the game the player confirmed deleting (the flow deletes it, then calls <see cref="RefreshGames"/>).</summary>
    public event Action<string>? DeleteGameConfirmed;

    /// <summary>Raised with the game and save point to enter.</summary>
    public event Action<string, string>? ResumeRequested;

    /// <summary>Plan 328: raised with the slug of a game that has no save point yet, when the player starts it from the Load page (it opens at the space-centre hub).</summary>
    public event Action<string>? StartUnsavedRequested;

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

    /// <summary>The question the confirm page is asking, or null when no confirmation is pending.</summary>
    public string? PendingConfirmation => _confirmPage.Visible ? _confirmText.Text : null;

    /// <summary>The caption of the confirm page's yes button (Delete or Overwrite), or null when no confirmation is pending.</summary>
    public string? PendingConfirmationButton => _confirmPage.Visible ? _confirmYes.Text : null;

    /// <summary>
    /// The agency flag the new game starts with (plan 350): the default until the player picks another in the flag picker. <see cref="BootFlow"/> writes it into the game it creates.
    /// </summary>
    public string NewGameFlag { get; private set; } = Periapsis.Data.Scene.FlagCatalogue.DefaultUrl;

    /// <summary>The New Game page's flag button (shows the flag; pressing it opens the picker).</summary>
    public Button FlagButton => _flagButton;

    /// <summary>The flag picker while it is open, or null.</summary>
    public Ui.FlagPicker? FlagPickerOpen => _flagPicker;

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
        BuildConfirm();
        column.AddChild(_mainPage);
        column.AddChild(_newPage);
        column.AddChild(_loadPage);
        column.AddChild(_confirmPage);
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
        RefreshGameList();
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
        {
            _pointList.AddChild(UiKit.Text("No save yet: this game was created but never saved.", UiTheme.FontBody, UiTheme.TextDim));
            var start = UiKit.ActionButton("Start this game");
            start.Name = "StartUnsaved_" + slug;
            start.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
            start.Pressed += () => StartUnsavedRequested?.Invoke(slug);
            _pointList.AddChild(start);
        }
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

    /// <summary>Sets the agency flag the new game starts with and shows it on the flag button.</summary>
    public void SetNewGameFlag(string url)
    {
        NewGameFlag = FlagLibrary.UrlOrDefault(url);
        _flagButton.Icon = FlagLibrary.PreviewTexture(NewGameFlag);
        _flagButton.Text = "";
        _flagButton.TooltipText = "Change flag";
        _flagButton.SetMeta("flagName", FlagLibrary.DisplayName(NewGameFlag));
    }

    /// <summary>Opens the flag picker over the menu (what the flag button does).</summary>
    public void OpenFlagPicker()
    {
        if (_flagPicker is not null)
            return;
        FlagLibrary.EnsureUserFolder();
        FlagLibrary.Rescan();
        var picker = new Ui.FlagPicker("Agency flag", NewGameFlag);
        picker.Chosen += url =>
        {
            SetNewGameFlag(url);
            CloseFlagPicker();
        };
        picker.Cancelled += CloseFlagPicker;
        _flagPicker = picker;
        AddChild(picker);
    }

    private void CloseFlagPicker()
    {
        if (_flagPicker is null)
            return;
        RemoveChild(_flagPicker);
        _flagPicker.QueueFree();
        _flagPicker = null;
    }

    /// <summary>Opens the New Game page.</summary>
    public void OpenNewGame()
    {
        _newName.Text = "";
        SetNewGameFlag(Periapsis.Data.Scene.FlagCatalogue.DefaultUrl);
        ShowPage(_newPage);
        _newName.GrabFocus();
    }

    /// <summary>
    /// Confirms New Game with <paramref name="name"/> (blank is refused with a message). When a game of that name already exists (the shared
    /// <see cref="GameFolder.FindGameByName"/> rule) the menu asks before replacing it and raises <see cref="NewGameRequested"/> only on Overwrite.
    /// </summary>
    public void CreateGame(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            ShowMessage("Give the game a name.", true);
            return;
        }
        name = name.Trim();
        if (_folder.FindGameByName(name) is { } existing)
        {
            var captured = name;
            Ask($"A game named '{existing.Info.Name}' already exists. Overwrite it? Its saves are deleted.", "Overwrite", _newPage, () => NewGameRequested?.Invoke(captured, true));
            return;
        }
        NewGameRequested?.Invoke(name, false);
    }

    /// <summary>The delete button of a game in the Load list: asks first, and raises <see cref="DeleteGameConfirmed"/> only on Delete.</summary>
    public void RequestDeleteGame(string slug)
    {
        var game = _folder.TryGetGame(slug);
        var points = _folder.ListSavePoints(slug).Count;
        var name = game?.Info.Name ?? slug;
        Ask($"Delete the game '{name}' and its {points} save point(s)? This cannot be undone.", "Delete", _loadPage, () => DeleteGameConfirmed?.Invoke(slug));
    }

    /// <summary>The confirm page's yes button (Delete or Overwrite): runs what was asked.</summary>
    public void ConfirmPending()
    {
        var action = _confirmed;
        if (action is null)
            return;
        _confirmed = null;
        action();
    }

    /// <summary>The confirm page's Cancel: nothing happens, the page it came from is shown again.</summary>
    public void CancelPending()
    {
        if (_confirmed is null)
            return;
        _confirmed = null;
        ShowPage(_confirmBack);
    }

    /// <summary>Lists the games again and returns to the Load page (after the flow deleted one).</summary>
    public void RefreshGames()
    {
        RefreshGameList();
        ClearList(_pointList);
        _listedPoints.Clear();
        _pointCaption.Text = "SAVE POINTS";
        ShowPage(_loadPage);
    }

    private void Ask(string question, string yesText, Control back, Action onYes)
    {
        _message.Text = "";
        _confirmText.Text = question;
        _confirmYes.Text = yesText;
        _confirmBack = back;
        _confirmed = onYes;
        ShowPage(_confirmPage);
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
        _flagButton = new Button
        {
            Name = "AgencyFlag",
            ExpandIcon = true,
            IconAlignment = HorizontalAlignment.Left,
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight + 22f)),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
            ClipText = true,
        };
        _flagButton.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        _flagButton.Pressed += () =>
        {
            UiKit.Clicked?.Invoke();
            OpenFlagPicker();
        };
        _newPage.AddChild(UiKit.FormRow("Agency flag", _flagButton));
        SetNewGameFlag(NewGameFlag);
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

    private void BuildConfirm()
    {
        _confirmPage.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _confirmPage.AddChild(UiKit.Section("Are you sure?"));
        _confirmText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _confirmPage.AddChild(_confirmText);
        _confirmYes = MenuButton("Delete", ConfirmPending);
        _confirmYes.AddThemeColorOverride("font_color", UiTheme.Danger);
        _confirmYes.AddThemeColorOverride("font_hover_color", UiTheme.Danger);
        _confirmPage.AddChild(_confirmYes);
        _confirmPage.AddChild(MenuButton("Cancel", CancelPending));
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

    private void RefreshGameList()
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
            var button = UiKit.ActionButton(_folder.HasSave(slug) ? game.Info.Name : game.Info.Name + " (no save yet)");
            button.Alignment = HorizontalAlignment.Left;
            button.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
            button.Pressed += () => SelectGame(slug);
            var delete = UiKit.ActionButton("x", "Delete this game");
            delete.Name = "Delete_" + slug;
            delete.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            delete.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.MenuButtonHeight), UiTheme.Px(UiTheme.MenuButtonHeight));
            delete.AddThemeColorOverride("font_color", UiTheme.Danger);
            delete.AddThemeColorOverride("font_hover_color", UiTheme.Danger);
            delete.Pressed += () => RequestDeleteGame(slug);
            var row = new HBoxContainer { Name = "Game_" + slug };
            row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
            row.AddChild(button);
            row.AddChild(delete);
            _gameList.AddChild(row);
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
        _confirmPage.Visible = page == _confirmPage;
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
