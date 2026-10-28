// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>loadlist</c> scenario (plan 724): the Load Game list with games of every mode and long and short names. Fails when a mode tag is not inside its box or the rows'
/// columns (name button, tag, delete button) do not start at the same x. Writes <c>harness-loadlist.json</c> and <c>loadlist.png</c>. Arguments: <c>-install</c>, <c>-saves</c>,
/// <c>-content-settings</c> (required), <c>-out</c>; the window size is <c>PERIAPSIS_WINDOW_SIZE</c> or <c>--resolution</c>.
/// </summary>
public sealed partial class LoadListCheck : Node, IBootFlowCheck
{
    public const string Scenario = "loadlist";

    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private BootFlow _flow = null!;
    private string _outDir = "";
    private StartMenu? _menu;
    private int _frames;
    private bool _done;

    public static LoadListCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness loadlist needs -install <dir>, -saves <dir> and -content-settings <file>.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        Directory.CreateDirectory(saves);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        var folder = new GameFolder(saves);
        folder.CreateGame("Alpha", "Sandbox");
        folder.CreateGame("Science run with a rather long name", "Science");
        folder.CreateGame("Career", "Career");
        folder.CreateGame("My very long career game name that cannot possibly fit in the list row at all", "Career");
        folder.CreateGame("B", "Science");
        var outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir();
        Directory.CreateDirectory(outDir);
        return new LoadListCheck { _flow = flow, _outDir = outDir };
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
        if (_frames == 5)
            _menu.OpenLoad();
        if (_frames < 15)
            return;
        try
        {
            Inspect();
        }
        catch (Exception ex)
        {
            _failures.Add($"threw {ex.GetType().Name}: {ex.Message}");
        }
        Finish();
    }

    private void Inspect()
    {
        var rows = new List<Control>();
        foreach (var node in _menu!.FindChildren("Game_*", "HBoxContainer", true, false))
            rows.Add((Control)node);
        _report["rows"] = rows.Count;
        if (rows.Count < 5)
            _failures.Add($"expected 5 game rows, found {rows.Count}");
        var firstX = new double[4];
        var first = true;
        var lines = new List<string>();
        foreach (var row in rows)
        {
            var slug = row.Name.ToString()["Game_".Length..];
            var name = row.GetChild<Control>(0);
            var tag = row.FindChild("ModeTag_" + slug, true, false) as Control;
            var del = row.FindChild("Delete_" + slug, true, false) as Control;
            if (tag is null || del is null)
            {
                _failures.Add($"{slug}: tag or delete button missing");
                continue;
            }
            // the tag's box is the control that draws its background; the label inside must sit within it
            var box = tag.GetParent() as Control ?? tag;
            if (!ReferenceEquals(box, name))
                _failures.Add($"{slug}: the mode tag must sit inside the name button's box");
            var text = tag as Label ?? tag.FindChild("*", true, false) as Label;
            var textRect = text?.GetGlobalRect() ?? tag.GetGlobalRect();
            var boxRect = box.GetGlobalRect();
            var rowRect = row.GetGlobalRect();
            lines.Add($"{slug}: name x={name.GetGlobalRect().Position.X:0.#} w={name.Size.X:0.#} tag x={boxRect.Position.X:0.#} w={boxRect.Size.X:0.#} del x={del.GetGlobalRect().Position.X:0.#}");
            if (textRect.Position.X < boxRect.Position.X - 0.5f || textRect.End.X > boxRect.End.X + 0.5f)
                _failures.Add($"{slug}: the mode tag text ({textRect.Position.X:0.#}..{textRect.End.X:0.#}) is outside its box ({boxRect.Position.X:0.#}..{boxRect.End.X:0.#})");
            if (text is not null && text.GetMinimumSize().X > text.Size.X + 0.5f)
                _failures.Add($"{slug}: the mode tag text is wider than its label");
            if (boxRect.End.X > rowRect.End.X + 0.5f)
                _failures.Add($"{slug}: the tag box leaves the row");
            // columns: name button, tag box, delete button, right edge of the tag text
            var xs = new double[] { name.GetGlobalRect().Position.X, boxRect.Position.X, del.GetGlobalRect().Position.X, textRect.End.X };
            if (first)
            {
                xs.CopyTo(firstX, 0);
                first = false;
            }
            else
            {
                for (var i = 0; i < 4; i++)
                    if (Math.Abs(xs[i] - firstX[i]) > 0.5f)
                        _failures.Add($"{slug}: column {i} starts at x={xs[i]:0.#}, the first row's at {firstX[i]:0.#}");
            }
        }
        _report["rowsDetail"] = lines;
        _flow.SaveShot(Path.Combine(_outDir, "loadlist.png"));
    }

    private void Finish()
    {
        _done = true;
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-loadlist.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] loadlist scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
