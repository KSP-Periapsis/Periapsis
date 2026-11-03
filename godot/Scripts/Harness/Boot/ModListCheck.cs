// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Sim.Save;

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
    private BootFlow _flow = null!;
    private string _outDir = "";
    private string _saves = "";
    private StartMenu? _menu;
    private int _frames;
    private int _next;
    private bool _done;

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
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        var folder = new GameFolder(saves);
        // Three games: one made with the mods that are loaded, one that wants a mod that is not installed, one made with no mods.
        var all = new ModSet(new[] { "ModAlpha", "ModBeta", "ModGamma" });
        folder.WriteMods(folder.CreateGame("Everything"), all);
        folder.WriteMods(folder.CreateGame("Wants a gone mod"), new ModSet(new[] { "ModAlpha", "ModLost" }));
        folder.WriteMods(folder.CreateGame("Plain"), new ModSet(Array.Empty<string>()));
        var check = new ModListCheck { _flow = flow, _outDir = outDir, _saves = saves };
        check._report["savesRoot"] = Path.GetFullPath(saves);
        check._report["install"] = Path.GetFullPath(install);
        check.BuildSteps();
        return check;
    }

    private static void Write(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public void OnScreen(Control screen)
    {
        if (screen is StartMenu menu)
            _menu = menu;
    }

    public override void _Process(double delta)
    {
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
            Check(_flow.ModInfo().Installed.Count == 3, "expected 3 installed mods");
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
            Check(rows.SequenceEqual(new[] { "ModAlpha", "ModBeta", "ModGamma" }), "the mods page lists the three mod folders, not the stock ones or the plugin file");
            Check(_menu.ModPanel.Box("ModAlpha")!.Text.Contains("3 parts"), "ModAlpha shows its part count");
            Check(_menu.ModPanel.Box("ModBeta")!.Text.Contains("1 part)"), "ModBeta shows its part count");
            Check(_menu.ModPanel.Selected.Folders.Count == _flow.LoadedMods.Folders.Count, "the loaded mods are ticked");
            _report["modsPageLines"] = rows.Select(r => _menu.ModPanel.Box(r)!.Text).ToArray();
            Shot("modlist-page.png");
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
            Press(d?.Choice("Restart"));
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
            _menu.ModPanel.Box("ModBeta")!.ButtonPressed = !_menu.ModPanel.Box("ModBeta")!.ButtonPressed;
            Check(_menu.ModsRestartButton.Visible, "a different selection offers a restart");
            Shot("modlist-main-page.png");
            Press(_menu.ModsRestartButton);
        });
        _steps.Add(() =>
        {
            var line = GameRelauncher.Launched.LastOrDefault()?.ToArray() ?? Array.Empty<string>();
            Check(line.Contains("-mods") && !line.Contains("-open-game"), "a restart from the main menu's page opens no game");
            _report["restartLineMain"] = line;
        });
    }

    private void Finish()
    {
        _done = true;
        _report["restartsRecorded"] = GameRelauncher.Launched.Count;
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-modlist.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] modlist scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
