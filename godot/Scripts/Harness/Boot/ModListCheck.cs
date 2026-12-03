// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Data.Settings;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Save;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>modlist</c> scenario (plan 1449): per-game mod lists on the start menu. It builds its own small install under <c>-out</c> (a <c>GameData</c> with the two stock folders, two mod
/// folders, one with a patch, and a plugin file), so it never touches the real install, and three games with different mod lists in the temp <c>-saves</c> folder. Steps: the New Game page's mods
/// button and the mods page (rows, part counts), a game that wants a mod that is not installed (the warning lists it; Restart builds the command line, nothing is started), Load anyway enters it,
/// a game with the loaded mods loads without a question, a new game made with other mods asks for a restart (Cancel creates nothing; Restart creates the game with its list and builds the
/// restart line), the main menu's mods page offers a restart. Arguments: <c>-saves</c>, <c>-content-settings</c> (required), <c>-out</c>, <c>-mods</c> (optional: the loaded set, default every installed
/// mod). Writes <c>harness-modlist.json</c> and <c>modlist-*.png</c>. Exit 1 on a failed check.
/// </summary>
public sealed partial class ModListCheck : Node, IBootFlowCheck
{
    public const string Scenario = "modlist";

    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private readonly List<Action> _steps = new();
    private int _opened;
    private string _expected = "";
    private BootFlow _flow = null!;
    private string _outDir = "";
    private string _saves = "";
    private StartMenu? _menu;
    private int _frames;
    private int _next;
    private bool _done;
    private int _filler;

    public static ModListCheck? Create(BootFlow flow, string[] args)
    {
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness modlist needs -saves <dir> and -content-settings <file> (temp folders only).");
            return null;
        }
        var outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir();
        Directory.CreateDirectory(outDir);
        Directory.CreateDirectory(saves);
        // Plan 1452: the process a real restart started (the parent set the variable before it started it): the install and the games are already there; it only reports what it came up with.
        if (System.Environment.GetEnvironmentVariable(RestartChildVariable) == "1")
        {
            var child = new ModListCheck { _flow = flow, _outDir = outDir, _saves = saves, _child = true };
            flow.RestartOpenHook = child.WriteChildReport;
            return child;
        }
        var install = Path.Combine(outDir, "modlist-install");
        var gameData = Path.Combine(install, "GameData");
        static string Part(string name) => "PART\n{\n    name = " + name + "\n}\n";
        Write(gameData, "Squad/Parts/stock.cfg", Part("stockPod"));
        Write(gameData, "SquadExpansion/Parts/exp.cfg", Part("expPart"));
        Write(gameData, "ModAlpha/Parts/a.cfg", Part("alphaOne") + Part("alphaTwo") + Part("alphaThree"));
        Write(gameData, "ModBeta/Parts/b.cfg", Part("betaOne"));
        Write(gameData, "ModBeta/Patch.cfg", "@PART[stockPod]:NEEDS[ModBeta]\n{\n    %beta = 1\n}\n");
        Write(gameData, "ModGamma/Parts/g.cfg", Part("gammaOne") + Part("gammaTwo"));
        Write(gameData, "Patcher.dll", "");
        // Plan 1731: the install check (InstallValidator) needs Physics.cfg and a data folder beside GameData; without them the boot shows the install picker instead of the mods page.
        Write(install, "Physics.cfg", "");
        Directory.CreateDirectory(Path.Combine(install, "KSP_x64_Data"));
        // Plan 1470: -mod-filler <n> adds n more mod folders and ends the scenario after the mods page (its size at this window size is what is looked at).
        var filler = int.TryParse(FlowCheckInput.Arg(args, "-mod-filler"), out var fillerCount) ? Math.Max(0, fillerCount) : 0;
        for (var i = 1; i <= filler; i++)
            Write(gameData, $"ZFill{i:00}/Parts/f.cfg", Part("fill" + i));
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        // Plan 1746: -remember first|second runs twice on one -game-settings folder; -remember-add-mod (second run) adds a mod the saved set does not know.
        var remember = FlowCheckInput.Arg(args, "-remember");
        if (remember is not null && args.Contains("-remember-add-mod"))
            Write(gameData, "ModDelta/Parts/d.cfg", Part("deltaOne"));
        var folder = new GameFolder(saves);
        // Three games: one made with the mods that are loaded, one that wants a mod that is not installed, one made with no mods.
        var all = new ModSet(new[] { "ModAlpha", "ModBeta", "ModGamma" });
        folder.WriteMods(folder.CreateGame("Everything"), all);
        folder.WriteMods(folder.CreateGame("Wants a gone mod"), new ModSet(new[] { "ModAlpha", "ModLost" }));
        folder.WriteMods(folder.CreateGame("Plain"), new ModSet(Array.Empty<string>()));
        // Plan 1805: -last-mods first|second: a game whose save lists ModAlpha and ModBeta (the restart it asks for, then the start after it).
        var lastMods = FlowCheckInput.Arg(args, "-last-mods");
        if (lastMods is not null && folder.FindGameByName("Two mods") is null)
            folder.WriteMods(folder.CreateGame("Two mods"), new ModSet(new[] { "ModAlpha", "ModBeta" }));
        var check = new ModListCheck { _flow = flow, _outDir = outDir, _saves = saves, _filler = filler };
        check._report["savesRoot"] = Path.GetFullPath(saves);
        check._report["install"] = Path.GetFullPath(install);
        if (remember is not null)
        {
            check._remember = remember;
            check._addedMod = args.Contains("-remember-add-mod");
            check.BuildRememberSteps();
            return check;
        }
        if (lastMods is not null)
        {
            check._lastModsRun = lastMods;
            check.BuildLastModsSteps();
            return check;
        }
        // Plan 2008: -modorder: the main menu's mods page moves ModBeta up, the saved order and the restart question follow, the reset glyph drops the saved order.
        if (args.Contains("-modorder"))
        {
            check.BuildModOrderSteps();
            return check;
        }
        check.BuildSteps();
        return check;
    }

    /// <summary>Plan 2008: the order arrows on the main menu's mods page, checked against the settings file (the restart itself is checked by a second launch's log).</summary>
    private void BuildModOrderSteps()
    {
        _steps.Add(() =>
        {
            _report["loadOrder"] = string.Join(",", ModSelection.LoadOrder);
            Check(ModSelection.LoadOrder.SequenceEqual(new[] { "ModAlpha", "ModBeta", "ModGamma" }), "the first start loads the folders in name order: " + string.Join(",", ModSelection.LoadOrder));
            _menu!.OpenMods(false);
        });
        _steps.Add(() =>
        {
            Check(_menu!.ModsPageVisible, "the mods page opens from the main menu");
            Check(_menu.ModPanel.Order.SequenceEqual(new[] { "ModAlpha", "ModBeta", "ModGamma" }), "the default order is name order: " + string.Join(",", _menu.ModPanel.Order));
            Check(_menu.ModPanel.UpButton("ModAlpha")!.Disabled && _menu.ModPanel.DownButton("ModGamma")!.Disabled, "the first row's up arrow and the last row's down arrow are disabled");
            Press(_menu.ModPanel.UpButton("ModBeta"));
        });
        _steps.Add(() =>
        {
            var saved = ModLoadOrderSettings.Read(_flow.SettingsNow);
            _report["savedOrder"] = saved is null ? null : string.Join(",", saved);
            Check(saved is not null && saved.SequenceEqual(new[] { "ModBeta", "ModAlpha", "ModGamma" }), "the arrow saves the order: " + (saved is null ? "no key" : string.Join(",", saved)));
            Check(_menu!.ModPanel.Order.SequenceEqual(new[] { "ModBeta", "ModAlpha", "ModGamma" }), "the page shows the moved order");
            Check(_menu.ModsRestartButton.Visible, "an order that differs from the loaded one offers the restart");
            Shot("modlist-order.png");
            Press(_menu.ModPanel.ResetOrderButton);
        });
        _steps.Add(() =>
        {
            Check(ModLoadOrderSettings.Read(_flow.SettingsNow) is null, "the reset glyph drops the saved order");
            Check(_menu!.ModPanel.Order.SequenceEqual(new[] { "ModAlpha", "ModBeta", "ModGamma" }), "the reset page shows the default order");
            Check(!_menu.ModsRestartButton.Visible, "a reset to the loaded order offers no restart");
        });
        // Plan 2009: a drag. The grip of ModGamma is dragged, with the button held, into the upper half of ModAlpha's row: the engine asks the row, the line shows
        // on its top edge, and the release moves the row through the arrows' path (the order is saved and the restart is offered).
        _steps.Add(() =>
        {
            var panel = _menu!.ModPanel;
            Check(panel.Order.All(f => panel.GripOf(f) is not null), "every listed row has a drag grip");
            var from = panel.GripOf("ModGamma")!.GetGlobalRect().GetCenter();
            var row = panel.RowOf("ModAlpha")!.GetGlobalRect();
            _dragTo = new Vector2(row.GetCenter().X, row.Position.Y + UiTheme.Px(2));
            _dragStarts = ModOrderGrip.DragsStarted;
            DragMove(_menu.GetViewport(), from, _dragTo, 8);
        });
        _steps.Add(() =>
        {
            var panel = _menu!.ModPanel;
            Check(ModOrderGrip.DragsStarted == _dragStarts + 1, "the grip starts a drag (the engine asked it for its drag data)");
            // The hover reaches ModAlpha's row (the engine asks the row, which shows a line on one edge). The pointer then goes to an empty spot of the window and lets go:
            // nothing lands. (In a harness run the window is off-screen, so the position a real drag reports is not the pointer's: the edge is checked below by the handlers.)
            Check(panel.DropLineOf("ModAlpha") != 0, "the drag reaches ModAlpha's row (a line shows on it)");
            _report["dragReachedLine"] = panel.DropLineOf("ModAlpha");
            DragLeaveTo(_menu.GetViewport(), new Vector2(4, 4));
            DragRelease(_menu.GetViewport(), new Vector2(4, 4));
        });
        _steps.Add(() =>
        {
            var panel = _menu!.ModPanel;
            Check(panel.Order.SequenceEqual(new[] { "ModAlpha", "ModBeta", "ModGamma" }) && ModLoadOrderSettings.Read(_flow.SettingsNow) is null, "a drag that lands nowhere changes nothing");
            Check(panel.Order.All(f => panel.DropLineOf(f) == 0), "no line is left after the drag ended");
            // The engine's handlers on the rows, called as the staging and inventory checks call them: a grip over the lower half of its own row changes nothing,
            // and a grip over ModAlpha's upper half is accepted and the line shows on its top edge.
            var top = new Vector2(20, 2);
            Check(!panel.RowOf("ModGamma")!._CanDropData(top, "ModGamma") && panel.DropLineOf("ModGamma") == 0, "a grip dropped where it is changes nothing and shows no line");
            Check(panel.RowOf("ModAlpha")!._CanDropData(top, "ModGamma") && panel.DropLineOf("ModAlpha") == -1, "a grip over ModAlpha's upper half is accepted and the line shows on its top edge, got " + panel.DropLineOf("ModAlpha"));
            Check(panel.DropLineOf("ModBeta") == 0 && panel.DropLineOf("ModGamma") == 0, "no other row shows a line");
            _report["dragLine"] = panel.DropLineOf("ModAlpha");
        });
        // A screenshot is taken a frame after the change it shows (the step's own frame is not drawn yet).
        _steps.Add(() => Shot("modlist-drag.png"));
        _steps.Add(() =>
        {
            var panel = _menu!.ModPanel;
            // The drop, through the engine's drop handler on ModAlpha's row: the same path the arrows take.
            panel.RowOf("ModAlpha")!._DropData(new Vector2(20, 2), "ModGamma");
            var saved = ModLoadOrderSettings.Read(_flow.SettingsNow);
            _report["draggedSavedOrder"] = saved is null ? null : string.Join(",", saved);
            Check(saved is not null && saved.SequenceEqual(new[] { "ModGamma", "ModAlpha", "ModBeta" }), "the drop saves the order: " + (saved is null ? "no key" : string.Join(",", saved)));
            Check(panel.Order.SequenceEqual(new[] { "ModGamma", "ModAlpha", "ModBeta" }), "the page shows the dropped order: " + string.Join(",", panel.Order));
            Check(panel.DropLineOf("ModAlpha") == 0, "the line goes when the drop ends");
            Check(_menu.ModsRestartButton.Visible, "a drop offers the restart, as an arrow does");
            Check(panel.UpButton("ModGamma")!.Disabled && panel.DownButton("ModBeta")!.Disabled, "the arrows follow the dropped order");
        });
        _steps.Add(() => Shot("modlist-drag-dropped.png"));
    }

    private Vector2 _dragTo;
    private int _dragStarts;

    /// <summary>Plan 2009: a left press at <paramref name="from"/> and motion in steps to <paramref name="to"/> with the button held (the engine starts a drag once the pointer has moved far enough).</summary>
    private static void DragMove(Viewport view, Vector2 from, Vector2 to, int steps)
    {
        FlowCheckInput.Motion(view, from);
        view.PushInput(new InputEventMouseButton { Position = from, GlobalPosition = from, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left });
        var previous = from;
        for (var i = 1; i <= steps; i++)
        {
            var at = from.Lerp(to, i / (float)steps);
            view.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = at - previous, ButtonMask = MouseButtonMask.Left });
            previous = at;
        }
    }

    /// <summary>Plan 2009: the held pointer moves to <paramref name="at"/> in one motion (a drag that is over nothing, or a new spot).</summary>
    private static void DragLeaveTo(Viewport view, Vector2 at) =>
        view.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left });

    /// <summary>Plan 2009: the button comes up at <paramref name="at"/>, which drops the dragged row there (nothing when nothing accepts it).</summary>
    private static void DragRelease(Viewport view, Vector2 at) =>
        view.PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = false });

    private static void Write(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>Plan 2079: this check answers the mod dialog itself (<see cref="BootFlow.ModDialogNow"/>), so a dialog in its run is not a hang.</summary>
    public bool AnswersDialogs => true;

    public void OnScreen(Control screen)
    {
        if (screen is StartMenu menu)
            _menu = menu;
    }

    /// <summary>Plan 1452: set to 1 by <c>PERIAPSIS_REAL_RESTART</c> runs just before the restart is really started; the new process reads it and writes <c>harness-modlist-child.json</c>.</summary>
    public const string RestartChildVariable = "PERIAPSIS_RESTART_CHILD";

    private bool _child;
    private bool _waitChild;
    private double _childWait;
    private string _childFile => Path.Combine(_outDir, "harness-modlist-child.json");

    // The restarted process: it has no steps; after the start menu has had time to act on -open-game it writes what it loaded and quits.
    private void ChildFrame()
    {
        _frames++;
        // Early on purpose: the start menu has asked for the game by then (the request is a deferred call), and the heavy load of the game itself, minutes on a busy machine, is not what is checked.
        if (!_flow.RestartOpenRequested)
            return;
        WriteChildReport();
    }

    private void WriteChildReport()
    {
        if (_done)
            return;
        _done = true;
        var loaded = _flow.LoadedMods;
        var report = new Dictionary<string, object?>
        {
            ["child"] = true,
            ["processId"] = System.Environment.ProcessId,
            ["arguments"] = OS.GetCmdlineArgs(),
            ["loadedMods"] = loaded.Folders.ToArray(),
            ["loadedPartsInDatabase"] = ConfigDatabase.ForInstall(_flow.InstallRoot).TopLevel("PART").Count(),
            ["savedEnabledMods"] = EnabledModsSettings.Read(GameSettingsStore.Load(_flow.Settings.Path))?.ToArgument(),
            ["openGameNamed"] = _flow.RestartOpenedSlug,
            ["openGameRequested"] = _flow.RestartOpenRequested,
            ["backgroundWindow"] = BackgroundWindow.Report(),
        };
        File.WriteAllText(_childFile, HarnessJson.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print("[Periapsis.Godot] modlist restarted process wrote " + _childFile);
        _flow.GetTree().Quit(0);
    }

    public override void _Process(double delta)
    {
        if (_child)
        {
            if (!_done)
                ChildFrame();
            return;
        }
        if (_waitChild)
        {
            _childWait += delta;
            if (File.Exists(_childFile) || _childWait > 90.0)
                FinishNow();
            return;
        }
        if (_done || _menu is null)
            return;
        _frames++;
        if (_frames < 10 || _frames % 6 != 0)
            return;
        try
        {
            if (_next < _steps.Count)
                _steps[_next++]();
            else
                Finish();
        }
        catch (Exception ex)
        {
            _failures.Add($"step {_next} threw {ex.GetType().Name}: {ex.Message}");
            Finish();
        }
    }

    private void Check(bool ok, string what)
    {
        if (!ok)
            _failures.Add(what);
    }

    private void Shot(string name) => _flow.SaveShot(Path.Combine(_outDir, name));

    private static void Press(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>Plan 1479: a real left click (move, press, release through the viewport) at the centre of the control, as a player's mouse does; whatever covers the control eats it.</summary>
    private void RealClick(Control? control)
    {
        if (control is null)
            return;
        FlowCheckInput.Click(control.GetViewport(), control.GetGlobalRect().GetCenter());
    }

    private ModChoiceDialog? Dialog => _flow.ModDialogNow;

    private static string[] Lines(ModChoiceDialog? d) => d?.Lines.ToArray() ?? Array.Empty<string>();

    private void BuildSteps()
    {
        var folder = new GameFolder(_saves);
        string SlugOf(string name) => folder.FindGameByName(name)!.Slug;

        _steps.Add(() =>
        {
            var loaded = _flow.LoadedMods;
            _report["loaded"] = loaded.ToString();
            Check(loaded.Folders.Count > 0, "the loaded set is empty (run without -mods or with some)");
            _report["installedMods"] = _flow.ModInfo().Installed.Select(i => $"{i.Folder}:{i.PartCount}").ToArray();
            Check(_flow.ModInfo().Installed.Count == 3 + _filler, "expected 3 installed mods (plus the filler ones)");
            _menu!.OpenNewGame();
        });
        _steps.Add(() =>
        {
            Check(_menu!.ModsButton.Text.StartsWith("Mods:", StringComparison.Ordinal), "the New Game page has a mods button");
            Press(_menu.ModsButton);
        });
        _steps.Add(() =>
        {
            Check(_menu!.ModsPageVisible, "the mods page opens from New Game");
            var rows = _menu.ModPanel.Folders;
            Check(rows.Take(3).SequenceEqual(new[] { "ModAlpha", "ModBeta", "ModGamma" }) && rows.Count == 3 + _filler, "the mods page lists the mod folders, not the stock ones or the plugin file");
            Check(_menu.ModPanel.Box("ModAlpha")!.Text.Contains("3 parts"), "ModAlpha shows its part count");
            Check(_menu.ModPanel.Box("ModBeta")!.Text.Contains("1 part)"), "ModBeta shows its part count");
            Check(_menu.ModPanel.Selected.Folders.Count == _flow.LoadedMods.Folders.Count, "the loaded mods are ticked");
            _report["modsPageLines"] = rows.Select(r => _menu.ModPanel.Box(r)!.Text).ToArray();
            // Plan 1470: the page grows with the window: column and list sizes, and the page stays inside the window and clear of the version strip.
            var view = _flow.GetViewport().GetVisibleRect().Size;
            var page = _menu.ModsPageBounds;
            _report["window"] = new[] { view.X, view.Y };
            _report["columnMinWidth"] = _menu.ColumnMinWidth;
            _report["listHeight"] = _menu.ModListHeight;
            _report["modsPageRect"] = new[] { page.Position.X, page.Position.Y, page.End.X, page.End.Y };
            Check(page.Position.Y >= -1 && page.End.Y <= view.Y - UiTheme.Px(20f) + 1, $"the mods page ({page}) stays inside the window and clear of the version strip ({view.Y})");
            if (_filler > 0)
                Check(_menu.ColumnMinWidth >= view.X * 0.5f - 1f, "the mods column is at least half the window wide");
            Shot("modlist-page.png");
            // Plan 1474: the install help is folded, shows the GameData folder the mods are read from, and its button opens that folder (stubbed here).
            var expected = Path.GetFullPath(Path.Combine(_flow.InstallRoot, "GameData"));
            Check(_menu.ModsHelpHeader is not null && _menu.ModsHelpBody is { Visible: false }, "the install help is folded at first");
            Check(_menu.ModsGameDataField?.Text == expected && _menu.ModsGameDataField is { Editable: false }, "the help shows the GameData folder in a read-only field");
            var help = _menu.ModsHelpLines;
            _report["helpLines"] = help.ToArray();
            Check(help.Count == 5 && help.All(l => l.Length > 10 && !l.StartsWith("#PERI", StringComparison.Ordinal)), "the help has its five text lines, all translated");
            Check(_menu.ModsOpenFolderButton is not null, "the help has an Open mods folder button");
            var opened = ExternalOpen.Opened.Count;
            _report["helpHeaderRect"] = new[] { _menu.ModsHelpHeader!.GetGlobalRect().Position.X, _menu.ModsHelpHeader.GetGlobalRect().Position.Y, _menu.ModsHelpHeader.GetGlobalRect().Size.X, _menu.ModsHelpHeader.GetGlobalRect().Size.Y };
            _opened = opened;
            _expected = expected;
            // A player's mouse rests on the header for a while (the tooltip shows) before the click: hover for three steps.
            FlowCheckInput.Motion(_menu.GetViewport(), _menu.ModsHelpHeader.GetGlobalRect().GetCenter());
        });
        _steps.Add(() => FlowCheckInput.Motion(_menu!.GetViewport(), _menu.ModsHelpHeader!.GetGlobalRect().GetCenter()));
        _steps.Add(() =>
        {
            var hover = _menu!.GetViewport().GuiGetHoveredControl()?.GetPath().ToString() ?? "none";
            _report["hoverOnHeader"] = hover;
            Check(hover.EndsWith("ModsHelpHeader", StringComparison.Ordinal), "the control under the pointer on the header is the header, not " + hover);
            RealClick(_menu.ModsHelpHeader);
            Check(_menu.ModsHelpBody is { Visible: true }, "a real mouse click on the header unfolds the help (control under the pointer: " + hover + ")");
        });
        _steps.Add(() =>
        {
            // A click sound that throws must not keep the section shut: fold it again with a failing sound, then restore.
            var savedClicked = UiKit.Clicked;
            UiKit.Clicked = () => throw new InvalidOperationException("sound player stopped");
            RealClick(_menu!.ModsHelpHeader);
            var foldedWithBadSound = _menu.ModsHelpBody is { Visible: false };
            RealClick(_menu.ModsHelpHeader);
            UiKit.Clicked = savedClicked;
            Check(foldedWithBadSound && _menu.ModsHelpBody is { Visible: true }, "the header folds and unfolds even when the click sound throws");
            RealClick(_menu.ModsOpenFolderButton);
            Check(ExternalOpen.Stub && ExternalOpen.Opened.Count == _opened + 1 && ExternalOpen.Opened[^1] == _expected, "a real click on the button hands the GameData folder to ExternalOpen (stubbed: nothing opened)");
        });
        _steps.Add(() =>
        {
            var view = _flow.GetViewport().GetVisibleRect().Size;
            var page = _menu!.ModsPageBounds;
            _report["modsPageRectHelpOpen"] = new[] { page.Position.X, page.Position.Y, page.End.X, page.End.Y };
            _report["listHeightHelpOpen"] = _menu.ModListHeight;
            Check(page.Position.Y >= -1 && page.End.Y <= view.Y - UiTheme.Px(20f) + 1, $"the mods page with the help open ({page}) stays inside the window and clear of the version strip ({view.Y})");
            Shot("modlist-page-help.png");
            if (_filler > 0)
            {
                Finish();
                return;
            }
            RealClick(_menu.ModsHelpHeader);
            Check(_menu.ModsHelpBody is { Visible: false }, "a real click on the header again folds the help");
        });
        _steps.Add(() =>
        {
            // Plan 1731: the toolbar's select none and select all are real clicks; they tick and untick every mod and end with all ticked (the default the next steps expect).
            Check(_menu!.ModPanel.SelectAllButton is not null && _menu.ModPanel.SelectNoneButton is not null, "the mods page has select all and select none buttons");
            RealClick(_menu.ModPanel.SelectNoneButton);
            Check(_menu.ModPanel.Selected.Folders.Count == 0 && _menu.ModsNoteText.Length > 0, "select none unticks every mod");
            RealClick(_menu.ModPanel.SelectAllButton);
            Check(_menu.ModPanel.Selected.Folders.Count == _menu.ModPanel.Folders.Count, "select all ticks every mod");
        });
        _steps.Add(() =>
        {
            // Untick one mod: the page says the new game needs a restart; Done goes back with the choice kept.
            _menu!.ModPanel.Box("ModGamma")!.ButtonPressed = false;
            Check(_menu.ModsNoteText.Contains("restart", StringComparison.OrdinalIgnoreCase), "unticking a mod says a restart is needed");
            Check(!_menu.NewGameMods.Includes("ModGamma") && _menu.NewGameMods.Includes("ModAlpha"), "the new game's mods follow the ticks");
        });
        _steps.Add(() =>
        {
            Shot("modlist-page-edited.png");
            Press(_menu!.FindChild("ModsBack", true, false) as BaseButton);
        });
        _steps.Add(() =>
        {
            Check(_menu!.NewGamePageVisible, "Done returns to the New Game page");
            Check(_menu.ModsButton.Text.Contains("2 of 3"), "the mods button reads 2 of 3");
            _menu.CreateGame("Restarted game");
        });
        _steps.Add(() =>
        {
            var d = Dialog;
            Check(d is not null, "creating a game with other mods asks for a restart");
            Check(folder.FindGameByName("Restarted game") is null, "the game is not created before the player agrees");
            _report["restartQuestion"] = Lines(d);
            Shot("modlist-new-game-restart.png");
            Press(d?.Choice("Cancel"));
        });
        _steps.Add(() =>
        {
            Check(Dialog is null, "Cancel closes the question");
            Check(folder.FindGameByName("Restarted game") is null, "Cancel creates nothing");
            _menu!.CreateGame("Restarted game");
        });
        _steps.Add(() => Press(Dialog?.Choice("Restart")));
        _steps.Add(() =>
        {
            var game = folder.FindGameByName("Restarted game");
            Check(game is not null, "Restart creates the game");
            var list = game is null ? null : folder.ReadMods(game.Slug);
            Check(list is not null && list.Equals(new ModSet(new[] { "ModAlpha", "ModBeta" })), "the new game keeps its own mod list");
            var line = GameRelauncher.Launched.LastOrDefault()?.ToArray() ?? Array.Empty<string>();
            _report["restartLine"] = line;
            Check(line.Contains("-mods") && line[Array.IndexOf(line, "-mods") + 1] == "ModAlpha,ModBeta", "the restart line loads ModAlpha and ModBeta");
            Check(game is not null && line.Contains("-open-game") && line[Array.IndexOf(line, "-open-game") + 1] == game.Slug, "the restart line opens the new game");
            Check(line.Contains("--"), "the user arguments follow a --");
        });
        _steps.Add(() =>
        {
            // A game made with the loaded mods has nothing to say (a load of it would enter flight, which this hollow install cannot, so the rule is read off the same comparison).
            var info = _flow.ModInfo();
            var installed = info.Installed.Select(i => i.Folder).ToList();
            Check(ModSetDiff.Compare(folder.ReadMods(SlugOf("Everything")), installed, info.Loaded).IsEmpty, "a game made with the loaded mods differs in nothing");
            Check(ModSetDiff.Compare(folder.ReadMods(SlugOf("Plain")), installed, info.Loaded).NeedsRestart, "a game made with no mods needs a restart");
            _menu!.StartUnsaved(SlugOf("Wants a gone mod"));
        });
        _steps.Add(() =>
        {
            var d = Dialog;
            Check(d is not null, "a game that wants a missing mod gets the warning");
            var lines = Lines(d);
            _report["warning"] = lines;
            Check(lines.Any(l => l.StartsWith("MISSING", StringComparison.Ordinal) && l.Contains("ModLost")), "the warning names the missing mod");
            Check(lines.Any(l => l.StartsWith("NOT IN THIS GAME", StringComparison.Ordinal) && l.Contains("ModBeta") && l.Contains("ModGamma")), "the warning names the loaded mods the game does not use");
            Check(d?.Choice("LoadAnyway") is not null && d.Choice("Restart") is not null && d.Choice("Cancel") is not null, "the warning offers Load anyway, Restart and Cancel");
            Shot("modlist-warning.png");
            // Plan 1452: PERIAPSIS_REAL_RESTART=1 really starts the new process (background mode, from this run's own arguments); it reports in harness-modlist-child.json.
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_REAL_RESTART") == "1")
            {
                GameRelauncher.Stub = false;
                System.Environment.SetEnvironmentVariable(RestartChildVariable, "1");
                _realRestart = true;
                _restartSlug = SlugOf("Wants a gone mod");
                File.Delete(_childFile);
            }
            Press(d?.Choice("Restart"));
            GameRelauncher.Stub = true;
        });
        _steps.Add(() =>
        {
            var line = GameRelauncher.Launched.LastOrDefault()?.ToArray() ?? Array.Empty<string>();
            _report["restartLineLoad"] = line;
            Check(line.Contains("-mods") && line[Array.IndexOf(line, "-mods") + 1] == "ModAlpha","the restart loads the installed mods the game uses (ModAlpha), not the missing one");
            Check(line.Contains("-open-game") && line[Array.IndexOf(line, "-open-game") + 1] == SlugOf("Wants a gone mod"), "the restart opens the game");
            _menu!.OpenMods(false);
        });
        _steps.Add(() =>
        {
            Check(_menu!.ModsPageVisible && !_menu.ModsRestartButton.Visible, "the main menu's mods page offers no restart while the ticks are the loaded set");
            RealClick(_menu.ModsHelpHeader);
            var hover = _menu.GetViewport().GuiGetHoveredControl()?.GetPath().ToString() ?? "none";
            _report["hoverAfterMainPageClick"] = hover;
            Check(_menu.ModsHelpBody is { Visible: true }, "from the main menu's mods page a real click on the header unfolds the help (control under the pointer: " + hover + ")");
            RealClick(_menu.ModsHelpHeader);
            Check(_menu.ModsHelpBody is { Visible: false }, "and folds it again");
            _menu.ModPanel.Box("ModBeta")!.ButtonPressed = !_menu.ModPanel.Box("ModBeta")!.ButtonPressed;
            Check(_menu.ModsRestartButton.Visible, "a different selection offers a restart");
        });
        // Plan 2048: the picture is taken a frame after the toggle, when the layout has the button (the frame of the step itself still shows the old page).
        _steps.Add(() =>
        {
            Check(_menu!.ModsRestartButton.Visible && _menu.ModsRestartButton.Text == Txt.Get("#PERI_menu_mods_apply_restart"), "the button reads Apply and restart");
            Shot("modlist-main-page.png");
            Press(_menu.ModsRestartButton);
        });
        _steps.Add(() =>
        {
            var line = GameRelauncher.Launched.LastOrDefault()?.ToArray() ?? Array.Empty<string>();
            Check(line.Contains("-mods") && !line.Contains("-open-game"), "a restart from the main menu's page opens no game");
            _report["restartLineMain"] = line;
        });
        // Plan 2048: a bundled mod's switch alone offers the restart; the picture is taken once it shows; the press saves the switch for the next start.
        _steps.Add(() =>
        {
            RealClick(_menu!.ModPanel.Box("ModBeta"));
            Check(!_menu.ModsRestartButton.Visible, "with the ticks back on the loaded set no restart is offered");
            RealClick(_menu.ModPanel.BundledBox("ScanMap"));
            Check(_menu.ModsRestartButton.Visible, "a bundled mod switched off offers the restart");
        });
        _steps.Add(() =>
        {
            Check(_menu!.ModsRestartButton.Visible && _menu.ModsRestartButton.Text == Txt.Get("#PERI_menu_mods_apply_restart"), "the bundled switch shows the button reading Apply and restart");
            Shot("modlist-bundled-restart.png");
            Press(_menu.ModsRestartButton);
        });
        _steps.Add(() =>
        {
            var saved = BundledModsSettings.Read(_flow.SettingsNow);
            var line = GameRelauncher.Launched.LastOrDefault()?.ToArray() ?? Array.Empty<string>();
            Check(saved.Contains("ScanMap") && !saved.Contains("AlarmClock"), "the switched-off bundled mod is saved for the next start");
            Check(line.Contains("-mods"), "the restart of the bundled switch is recorded");
            _report["restartLineBundled"] = line;
            _report["bundledSavedOff"] = saved.OrderBy(s => s, StringComparer.Ordinal).ToArray();
        });
    }

    private bool _realRestart;
    private string? _restartSlug;
    private string? _remember;
    private bool _addedMod;

    /// <summary>
    /// Plan 1746: the remembered mod set across two runs on one settings folder. First run (no saved set): every mod starts disabled, all three are ticked,
    /// ModGamma is unticked, the main menu's Mods button reads 2/3 and the settings file keeps ModAlpha,ModBeta. Second run: that set loads, ModGamma stays unticked,
    /// and a mod added since (ModDelta, <c>-remember-add-mod</c>) starts disabled.
    /// </summary>
    private void BuildRememberSteps()
    {
        var installed = _addedMod ? 4 : 3;
        Func<BaseButton?> back = () => _menu!.FindChild("ModsBack", true, false) as BaseButton;
        if (_remember == "first")
        {
            _steps.Add(() =>
            {
                Check(_flow.LoadedMods.Folders.Count == 0, "a first run (no saved set) loads no mod: " + _flow.LoadedMods);
                var text = _menu!.MainModsButton.Text;
                _report["mainButtonFirst"] = text;
                Check(text.Contains("0/3"), "the main menu's Mods button reads 0/3 on a first run, not " + text);
                Shot("modlist-remember-first-main.png");
                Press(_menu.MainModsButton);
            });
            _steps.Add(() =>
            {
                Check(_menu!.ModsPageVisible, "the main menu's Mods button opens the mods page");
                Check(_menu.ModPanel.Selected.Folders.Count == 0, "a first run starts with every mod disabled");
                RealClick(_menu.ModPanel.SelectAllButton);
                Check(_menu.ModPanel.Selected.Folders.Count == 3, "select all ticks the three mods");
            });
            _steps.Add(() =>
            {
                _menu!.ModPanel.Box("ModGamma")!.ButtonPressed = false;
                Check(_menu.ModPanel.Selected.Folders.Count == 2, "unticking ModGamma leaves two ticked");
                Shot("modlist-remember-first-page.png");
                Press(back());
            });
            _steps.Add(() =>
            {
                var text = _menu!.MainModsButton.Text;
                _report["mainButtonAfterEdit"] = text;
                Check(text.Contains("2/3"), "closing the mods page: the Mods button reads 2/3, not " + text);
                Shot("modlist-remember-first-after.png");
                var saved = GameSettingsStore.Load(_flow.Settings.Path).HeadSection(GodotGraphicsSettings.HeadName)?.Get(EnabledModsSettings.Key);
                _report["savedEnabledMods"] = saved;
                Check(saved == "ModAlpha,ModBeta", "the settings file keeps the enabled set ModAlpha,ModBeta: " + saved);
                Press(_menu.MainModsButton); // Plan 1802: reopen the page in the same run
            });
            _steps.Add(() =>
            {
                Check(_menu!.ModsPageVisible, "the Mods button reopens the mods page");
                var reopened = _menu.ModPanel.Selected;
                _report["reopenedSelection"] = reopened.ToString();
                Check(reopened.Folders.SequenceEqual(new[] { "ModAlpha", "ModBeta" }), "reopening the page shows the set left ticked (ModAlpha, ModBeta), not " + reopened);
                Press(back());
            });
            _steps.Add(() =>
            {
                Check(_menu!.MainModsButton.Text.Contains("2/3"), "after reopening, the Mods button still reads 2/3, not " + _menu.MainModsButton.Text);
                Finish();
            });
            return;
        }
        _steps.Add(() =>
        {
            Check(_flow.LoadedMods.Folders.SequenceEqual(new[] { "ModAlpha", "ModBeta" }), "the second run loads the mods left enabled: " + _flow.LoadedMods);
            var text = _menu!.MainModsButton.Text;
            _report["mainButtonSecond"] = text;
            Check(text.Contains("2/" + installed), $"the Mods button reads 2/{installed} at start, not {text}");
            Shot("modlist-remember-second-main.png");
            Press(_menu.MainModsButton);
        });
        _steps.Add(() =>
        {
            var panel = _menu!.ModPanel;
            Check(panel.Box("ModAlpha")!.ButtonPressed && panel.Box("ModBeta")!.ButtonPressed, "ModAlpha and ModBeta are still ticked");
            Check(!panel.Box("ModGamma")!.ButtonPressed, "ModGamma stays unticked");
            if (_addedMod)
                Check(!panel.Box("ModDelta")!.ButtonPressed, "a mod not in the saved set (ModDelta) starts disabled");
            Shot("modlist-remember-second-page.png");
            Press(back());
        });
        _steps.Add(() => Finish());
    }

    private string? _lastModsRun;

    /// <summary>
    /// Plan 1805: the start after a restart. <c>first</c> (no saved set): the game whose save lists ModAlpha and ModBeta asks for a restart; the real restart
    /// (<c>PERIAPSIS_REAL_RESTART=1</c>) starts the process that loads them, and that process saves them as the enabled set. <c>second</c> (the same settings file):
    /// the start loads ModAlpha and ModBeta, the Mods button reads 2/3, and the game needs no restart (Continue).
    /// </summary>
    private void BuildLastModsSteps()
    {
        var folder = new GameFolder(_saves);
        string SlugOf(string name) => folder.FindGameByName(name)!.Slug;
        var ab = new[] { "ModAlpha", "ModBeta" };
        if (_lastModsRun == "first")
        {
            _steps.Add(() =>
            {
                Check(_flow.LoadedMods.Folders.Count == 0, "a first start (no saved set) loads no mod: " + _flow.LoadedMods);
                Check(_menu!.MainModsButton.Text.Contains("0/3"), "the Mods button reads 0/3 on a first start, not " + _menu.MainModsButton.Text);
                _menu.StartUnsaved(SlugOf("Two mods"));
            });
            _steps.Add(() =>
            {
                var d = Dialog;
                Check(d is not null, "a game whose save lists ModAlpha and ModBeta asks before it loads (none is loaded)");
                Check(d?.Choice("Restart") is not null, "the question offers Restart");
                Shot("modlist-last-first-warning.png");
                _restartSlug = SlugOf("Two mods");
                if (System.Environment.GetEnvironmentVariable("PERIAPSIS_REAL_RESTART") == "1")
                {
                    GameRelauncher.Stub = false;
                    System.Environment.SetEnvironmentVariable(RestartChildVariable, "1");
                    _realRestart = true;
                    File.Delete(_childFile);
                }
                Press(d?.Choice("Restart"));
                GameRelauncher.Stub = true;
            });
            _steps.Add(() =>
            {
                var line = GameRelauncher.Launched.LastOrDefault()?.ToArray() ?? Array.Empty<string>();
                _report["restartLine"] = line;
                Check(line.Contains("-mods") && line[Array.IndexOf(line, "-mods") + 1] == string.Join(",", ab), "the restart line loads ModAlpha and ModBeta");
                Check(line.Contains("-open-game") && line[Array.IndexOf(line, "-open-game") + 1] == _restartSlug, "the restart line opens the game");
                Finish();
            });
            return;
        }
        _steps.Add(() =>
        {
            Check(_flow.LoadedMods.Folders.SequenceEqual(ab), "the second start loads the mods left enabled: " + _flow.LoadedMods);
            var text = _menu!.MainModsButton.Text;
            _report["mainButtonSecond"] = text;
            Check(text.Contains("2/3"), "the Mods button reads 2/3 at the second start, not " + text);
            var saved = EnabledModsSettings.Read(GameSettingsStore.Load(_flow.Settings.Path));
            _report["savedEnabledModsSecond"] = saved?.ToArgument();
            Check(saved is not null && saved.Equals(new ModSet(ab)), "the settings file keeps ModAlpha,ModBeta: " + saved?.ToArgument());
            Shot("modlist-last-second-main.png");
            var info = _flow.ModInfo();
            var installed = info.Installed.Select(i => i.Folder).ToList();
            Check(ModSetDiff.Compare(folder.ReadMods(SlugOf("Two mods")), installed, info.Loaded).IsEmpty, "Continue on the game with ModAlpha and ModBeta needs no restart");
            Check(GameRelauncher.Launched.Count == 0, "the second start started no restart: " + GameRelauncher.Launched.Count);
            Finish();
        });
    }

    private void Finish()
    {
        _done = true;
        if (_realRestart)
        {
            _waitChild = true; // the restarted process reports; wait for it (up to 90 s) before this one quits
            return;
        }
        FinishNow();
    }

    private void FinishNow()
    {
        _waitChild = false;
        _done = true;
        if (_realRestart)
        {
            var came = File.Exists(_childFile);
            Check(came, "the really restarted process wrote its report");
            if (came)
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(_childFile));
                var root = doc.RootElement;
                var mods = root.GetProperty("loadedMods").EnumerateArray().Select(e => e.GetString()).ToArray();
                _report["child"] = JsonSerializer.Deserialize<object>(root.GetRawText());
                if (_lastModsRun is not null)
                {
                    Check(mods.SequenceEqual(new[] { "ModAlpha", "ModBeta" }), "the restarted process loaded ModAlpha and ModBeta: " + string.Join(",", mods));
                    Check(root.GetProperty("savedEnabledMods").GetString() == "ModAlpha,ModBeta", "the restarted process saved them as the enabled set: " + root.GetProperty("savedEnabledMods").GetString());
                    Check(root.GetProperty("loadedPartsInDatabase").GetInt32() == 2 + 3 + 1, "the restarted process read stock (2), ModAlpha (3) and ModBeta (1) parts: " + root.GetProperty("loadedPartsInDatabase").GetInt32());
                }
                else
                {
                    Check(mods.SequenceEqual(new[] { "ModAlpha" }), "the restarted process loaded exactly ModAlpha: " + string.Join(",", mods));
                    Check(root.GetProperty("loadedPartsInDatabase").GetInt32() == 2 + 3, "the restarted process read stock (2) and ModAlpha (3) parts only: " + root.GetProperty("loadedPartsInDatabase").GetInt32());
                }
                Check(root.GetProperty("openGameNamed").GetString() == _restartSlug && root.GetProperty("openGameRequested").GetBoolean(), "the restarted process was told to open the game and asked the start menu to");
                var bg = root.GetProperty("backgroundWindow");
                Check(bg.TryGetProperty("foregroundSamples", out var fg) && fg.GetInt32() == 0, "the restarted process never took the foreground");
            }
        }
        _report["restartsRecorded"] = GameRelauncher.Launched.Count;
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-modlist.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] modlist scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
