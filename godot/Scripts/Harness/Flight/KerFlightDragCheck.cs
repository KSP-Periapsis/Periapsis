// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.ModHost.Native;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2086, harness scenario <c>ker-flight-drag</c> (on the pad, Kerbal Engineer as a native mod, <c>-mods KerbalEngineer -bundled-disable Readouts</c>):
/// the Kerbal Engineer top readout stack (its Apoapsis section, owner <c>KerbalEngineer.Flight.Sections.SectionWindow</c>) is shot where it sits, moved by a
/// scripted drag (the head's drag sends the same <see cref="ExternalGuiInput.Move"/>), shot again, and held to the moved place on the next passes. It also
/// dumps the empty box the stack draws beside its delta-v line (plan 2086's "plain square"): its style, texture and tint.
/// Pictures: <c>ker-flight-before.png</c>, <c>ker-flight-dragged.png</c>. Exit code 1 when a measured value is outside its rule.
/// </summary>
public sealed class KerFlightDragCheck
{
    /// <summary>The scenario's length in simulated seconds.</summary>
    public const double ScenarioSeconds = 6.0;

    private const string Owner = "KerbalEngineer.Flight.Sections.SectionWindow";
    private const float DragX = 60f;
    private const float DragY = 200f;

    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private int _stage;
    private int _id = -1;
    private double _beforeX, _beforeY;

    /// <summary>True when a measured value is outside its rule (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public KerFlightDragCheck(Action finish, Action<string> saveShot, string outDir)
    {
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    /// <summary>A picture into the run's folder (the screenshot takes a full path).</summary>
    private void Shot(string name) => _saveShot(System.IO.Path.Combine(_outDir, name));

    private static NativeModuleProvider? Provider => ExternalModules.Provider as NativeModuleProvider;

    /// <summary>The Kerbal Engineer top stack's windows (the sections), in the last pass.</summary>
    private static List<ExternalGuiWindow> Stack() =>
        (Provider?.GuiWindows() ?? Array.Empty<ExternalGuiWindow>().ToList()).Where(w => !w.Screen && w.Owner == Owner).ToList();

    private void Check(bool ok, string message)
    {
        if (ok)
            return;
        Failed = true;
        _failures.Add(message);
    }

    /// <summary>Called once per frame with the scenario's simulated seconds.</summary>
    public void Sample(double t)
    {
        if (_stage == 0 && t >= 2.0)
        {
            var stack = Stack();
            var first = stack.OrderBy(w => w.X).FirstOrDefault();
            _report["windows"] = stack.Select(w => $"{w.Id} at {w.X:F0},{w.Y:F0} {w.Width:F0}x{w.Height:F0} draggable={w.Draggable}").ToArray();
            _report["allWindows"] = (Provider?.GuiWindows() ?? new List<ExternalGuiWindow>()).Where(w => !w.Screen)
                .Select(w => $"{w.Owner}#{w.Id} at {w.X:F0},{w.Y:F0} {w.Width:F0}x{w.Height:F0} note[{Provider?.WindowNote(w.Owner, w.Id)}]").ToArray();
            Check(first is not null, "the Kerbal Engineer top readout stack is shown on the pad");
            if (first is null)
            {
                _finish();
                return;
            }
            _id = first.Id;
            _beforeX = first.X;
            _beforeY = first.Y;
            // Plan 2102: no move in this run yet, so the stack is at the top, whatever an earlier run (with this scenario's drag) did: the mod is never
            // answered with a dragged place, so it cannot save one (run the scenario twice on one -saves folder).
            Check(stack.All(w => w.Y < 1.0), "the Kerbal Engineer top readout sections start at the top (y 0) in a run with no player move");
            Check(first.Draggable,"the Kerbal Engineer top readout stack is draggable (the head lets the player move it)");
            _report["boxBeside"] = first.Elements.Where(e => e.Kind == ExternalGuiKind.Box && e.Text.Length == 0)
                .Select(e => $"Box at {e.X:F0},{e.Y:F0} {e.Width:F0}x{e.Height:F0} style='{e.Style}' texture='{e.TextureName}' tint=({e.Tint.R:F2},{e.Tint.G:F2},{e.Tint.B:F2},{e.Tint.A:F2}) look={(e.Look is null ? "none" : "set")}")
                .ToArray();
            _report["before"] = $"{_beforeX:F0},{_beforeY:F0}";
            Shot("ker-flight-before.png");
            Provider!.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Move, "", DragX, DragY, WindowId: _id, Owner: Owner));
            _stage = 1;
            return;
        }
        if (_stage == 1 && t >= 3.0)
        {
            var moved = Stack().FirstOrDefault(w => w.Id == _id);
            var ok = moved is not null && Math.Abs(moved.X - (_beforeX + DragX)) < 1.0 && Math.Abs(moved.Y - (_beforeY + DragY)) < 1.0;
            _report["afterDrag"] = moved is null ? "gone" : $"{moved.X:F0},{moved.Y:F0}";
            Check(ok, "the scripted drag moves the stack by the drag (60 px right, 200 px down)");
            Shot("ker-flight-dragged.png");
            _stage = 2;
            return;
        }
        if (_stage == 2 && t >= 4.5)
        {
            // The mod passes its own top place again on every pass: the player's place is kept.
            var kept = Stack().FirstOrDefault(w => w.Id == _id);
            var ok = kept is not null && Math.Abs(kept.X - (_beforeX + DragX)) < 1.0 && Math.Abs(kept.Y - (_beforeY + DragY)) < 1.0;
            _report["keptAfterPasses"] = kept is null ? "gone" : $"{kept.X:F0},{kept.Y:F0}";
            Check(ok, "the moved stack keeps the place the player gave it on later passes");
            _stage = 3;
            _finish();
        }
    }

    /// <summary>The scenario's report (the harness JSON's <c>kerFlightDrag</c> object).</summary>
    public object Report()
    {
        _report["failures"] = _failures;
        return _report;
    }
}
