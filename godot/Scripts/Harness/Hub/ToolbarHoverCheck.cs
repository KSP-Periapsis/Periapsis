// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.ModHost.Native;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2067, the <c>toolbar-hover</c> scenario (native mod layer on: <c>PERIAPSIS_MODHOST_NATIVE=1</c> with the mods named): a game is created from the start
/// menu and the space centre is entered. The tool rail's button of the ToolbarControl mod is found (its owner's name holds <c>ToolbarControl</c>; a
/// button of another owner is taken when none is) and the pointer is moved onto it through the viewport as a player's hand does. The external windows the host
/// holds, and the windows the head drew, are dumped at rest and while hovered, with a picture of each. Arguments: <c>-out &lt;dir&gt;</c>, <c>-tag &lt;name&gt;</c>
/// (names the pictures: <c>toolbar-hover-&lt;tag&gt;-*.png</c>). Writes <c>harness-toolbar-hover-&lt;tag&gt;.json</c>. Exit 1 on a failed check.
/// </summary>
public sealed partial class ToolbarHoverCheck : Node, IBootFlowCheck
{
    public const string Scenario = "toolbar-hover";

    private const string GameName = "Toolbar hover harness game";
    private const string OwnerNeedle = "ToolbarControl";
    private const double Timeout = 900.0; // the 58-mod load and the flight's start took over 400 s on a machine other agents share
    private const double SettleSeconds = 1.5;
    private const double SampleStep = 0.1; // plan 2067: the first 1.5 s of the hover, from its first frame
    private const int SampleCount = 16;
    private const string PreferredKey = "toolbar/2/ToolbarControl_NS.ToolbarControl"; // the Kerbal Alarm Clock icon
    private const double RestSeconds = 0.5;

    private BootFlow _flow = null!;
    private string _outDir = "";
    private string _tag = "run";
    private StartMenu? _menu;
    private bool _created;
    private int _frames;
    private double _total;
    private double _phaseSeconds;
    private double _lastSeconds = -1;
    private int _phase;
    private bool _done;
    private ExternalSceneHost? _host;
    private Button? _button;
    private string _buttonKey = "";
    private int _sample;
    private readonly List<object> _samples = new();
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();

    public static ToolbarHoverCheck? Create(BootFlow flow, string[] args)
    {
        var outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir();
        Directory.CreateDirectory(outDir);
        var tag = FlowCheckInput.Arg(args, "-tag");
        return new ToolbarHoverCheck { _flow = flow, _outDir = outDir, _tag = string.IsNullOrWhiteSpace(tag) ? "run" : tag };
    }

    public void OnScreen(Control screen)
    {
        if (screen is StartMenu menu)
            _menu = menu;
    }

    public override void _Process(double delta)
    {
        if (_done)
            return;
        // Wall clock, not the frame delta: the engine's delta is scaled, and a scaled delta never reached the timeout in the stuck run.
        var nowSeconds = Time.GetTicksMsec() / 1000.0;
        var wall = _lastSeconds < 0 ? 0 : nowSeconds - _lastSeconds;
        _lastSeconds = nowSeconds;
        _total += wall;
        _phaseSeconds += wall;
        if (!_created)
        {
            // The menu's screen callback can come before this check is wired in a slow start; the menu is then looked up in the tree.
            _menu ??= FindMenu(GetTree().Root);
            if (_menu is not null && ++_frames >= 6)
            {
                _created = true;
                _menu.CreateGame(GameName);
            }
            return;
        }
        if (_total > Timeout)
        {
            _failures.Add($"timed out in phase {_phase}");
            Finish();
            return;
        }
        switch (_phase)
        {
            case 0: // the space centre's rail has the mods' buttons, and the hub has settled (the rail rebuilds its buttons while it is built)
                _host = _flow.Flight?.ModSceneHub;
                if (_host is null)
                    return;
                _button = FindButton(_host, out _buttonKey);
                if (_button is null || _phaseSeconds < SettleSeconds)
                    return;
                _report["buttons"] = _host.Buttons.Select(b => (object)new { key = b.Model.Key, owner = b.Model.Owner, texture = b.Model.TextureName, on = b.Model.On, tooltip = b.Button?.TooltipText ?? "" }).ToArray();
                _report["targetKey"] = _buttonKey;
                _report["targetOwner"] = _host.Buttons.First(b => b.Model.Key == _buttonKey).Model.Owner;
                _report["targetRect"] = Rect(_button.GetGlobalRect());
                Move(new Vector2(4, 4)); // a neutral spot first, so the rail sees the pointer leave
                _phase = 1;
                _phaseSeconds = 0;
                break;
            case 1 when _phaseSeconds >= SettleSeconds:
                Capture("rest");
                // A pointer path onto the button, through its edge, as a hand moves: a few motions, then the centre.
                var target = CurrentButton()!.GetGlobalRect();
                for (var k = 0; k <= 4; k++)
                    Move(new Vector2(target.Position.X - 30 + (target.Size.X / 2 + 30) * k / 4, target.GetCenter().Y));
                Move(target.GetCenter());
                _phase = 2;
                _phaseSeconds = 0;
                break;
            case 2:
                // Plan 2067: one sample every 0.1 s from the first hover frame, for 1.5 s (the box the owner saw lasts about a second).
                while (_sample < SampleCount && _phaseSeconds >= _sample * SampleStep)
                {
                    Capture($"hover-{_sample:00}");
                    _sample++;
                }
                if (_sample < SampleCount)
                    break;
                Move(new Vector2(4, 4));
                _phase = 3;
                _phaseSeconds = 0;
                break;
            case 3 when _phaseSeconds >= RestSeconds:
                Capture("after");
                Finish();
                break;
        }
    }

    private static StartMenu? FindMenu(Node node)
    {
        if (node is StartMenu menu)
            return menu;
        foreach (var child in node.GetChildren())
        {
            var found = FindMenu(child);
            if (found is not null)
                return found;
        }
        return null;
    }

    /// <summary>The target's button as the rail holds it now (the rail may rebuild its buttons, which frees the one found before).</summary>
    private Button? CurrentButton()
    {
        var found = _host?.Buttons.FirstOrDefault(b => b.Model.Key == _buttonKey).Button;
        return found is not null && IsInstanceValid(found) ? found : null;
    }

    private static Button? FindButton(ExternalSceneHost host, out string key)
    {
        var all = host.Buttons;
        var pick = all.FirstOrDefault(b => b.Model.Key == PreferredKey);
        if (pick.Button is null)
            pick = all.FirstOrDefault(b => b.Model.Owner.Contains(OwnerNeedle, StringComparison.Ordinal));
        if (pick.Button is null)
            pick = all.FirstOrDefault(b => b.Model.Owner.Contains("Toolbar", StringComparison.Ordinal));
        key = pick.Model?.Key ?? "";
        return pick.Button;
    }

    private void Move(Vector2 at)
    {
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
    }

    private void Capture(string stage)
    {
        var provider = ExternalModules.Provider;
        var drawn = _host?.Gui.Windows ?? Array.Empty<ExternalGuiWindow>();
        var held = provider?.GuiWindows() ?? Array.Empty<ExternalGuiWindow>();
        var image = GetViewport().GetTexture().GetImage();
        image.SavePng(Path.Combine(_outDir, $"toolbar-hover-{_tag}-{stage}.png"));
        _samples.Add(new
        {
            stage,
            seconds = Math.Round(_phaseSeconds, 2),
            hostWindows = Rows(held),
            drawnWindows = Rows(drawn),
            tooltip = CurrentButton()?.TooltipText ?? "", // the rail may have rebuilt the button found first (a disposed one throws)
        });
    }

    private static object[] Rows(IEnumerable<ExternalGuiWindow> windows) => windows.Select(w => (object)new
    {
        owner = w.Owner,
        id = w.Id,
        screen = w.Screen,
        title = w.Title,
        x = Round(w.X),
        y = Round(w.Y),
        width = Round(w.Width),
        height = Round(w.Height),
        elements = w.Elements.Select(e => (object)new
        {
            kind = e.Kind.ToString(),
            text = e.Text,
            x = Round(e.X),
            y = Round(e.Y),
            width = Round(e.Width),
            height = Round(e.Height),
        }).ToArray(),
    }).ToArray();

    private static object Rect(Rect2 r) => new { x = Round(r.Position.X), y = Round(r.Position.Y), w = Round(r.Size.X), h = Round(r.Size.Y) };

    private static double Round(double value) => Math.Round(value, 1);

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        _report["samples"] = _samples.ToArray();
        _report["failures"] = _failures.ToArray();
        File.WriteAllText(Path.Combine(_outDir, $"harness-toolbar-hover-{_tag}.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
