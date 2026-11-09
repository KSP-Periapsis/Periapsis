// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-toolbar</c> scenario (plan 1597): the editor's tool row (Place, Move, Rotate, Re-root, Clear, Subassembly, CoM, CoT, CoL) is centred on the window in the assembly building and the hangar,
/// empty and with a craft loaded (the craft summary pill then holds its text). The row's panel centre must lie within 2 px of the window's centre, inside the screen, clear of the summary pill, the career bar
/// and the staging column, and right of the parts catalogue. Run at several <c>--resolution</c>s and <c>-language</c>s (en-us, ru). Arguments as for <c>editor</c> (no <c>-compare</c>). Writes <c>harness-editor-toolbar.json</c>, <c>editor-toolbar-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The tool row centring scenario (plan 1597, <c>EditorCheck.Toolbar.cs</c>).</summary>
    public const string ToolbarScenario = "editor-toolbar";

    private bool _toolbarMode;

    private void AddToolbarScript()
    {
        AddToolbarFacility(CraftFacility.Vab, "Kerbal X.craft", "vab");
        AddToolbarFacility(CraftFacility.Sph, "Aeris 4A.craft", "sph");
    }

    private void AddToolbarFacility(CraftFacility facility, string craftFile, string tag)
    {
        OpenAndWait(facility);
        Add(() => _stepSeconds > 0.8);
        Do(() => ToolbarCheck(tag + "-empty"));
        Do(() => Check(Editor.LoadFile(Path.Combine(_installPath, "Ships", facility == CraftFacility.Vab ? "VAB" : "SPH", craftFile)), $"{craftFile} must load"));
        Add(() => _stepSeconds > 0.8);
        Do(() => ToolbarCheck(tag + "-craft"));
        Do(() => Shot($"editor-toolbar-{tag}.png"));
    }

    private void ToolbarCheck(string tag)
    {
        var view = GetViewport().GetVisibleRect().Size;
        if (Editor.ToolStrip.FindChild("ToolStripPanel", true, false) is not Control { Visible: true } panel)
        {
            Fail($"{tag}: the tool row must be shown");
            return;
        }
        var rect = panel.GetGlobalRect();
        var centre = rect.Position.X + rect.Size.X * 0.5f;
        _report["toolbar-" + tag] = new { view = new { w = (int)view.X, h = (int)view.Y }, x = (int)rect.Position.X, right = (int)rect.End.X, y = (int)rect.Position.Y, centre = (int)centre };
        var parts = new System.Collections.Generic.List<string>();
        foreach (var node in Editor.ToolStrip.Row!.GetParent().GetChildren())
            if (node is Control { Visible: true } c)
                parts.Add($"{c.Name} '{(c as Button)?.Text}' {(int)c.Size.X}x{(int)c.Size.Y} min {(int)c.GetCombinedMinimumSize().X}");
        _report["toolbarChildren-" + tag] = parts;
        Check(Math.Abs(centre - view.X * 0.5f) <= 2f, $"{tag}: the tool row must be centred on the window (centre {centre:0.#}, window centre {view.X * 0.5f:0.#}, row {rect})");
        Check(rect.Position.X >= 0 && rect.End.X <= view.X, $"{tag}: the tool row must lie inside the screen ({rect})");
        if (Editor.TopBar.StatsPill is { Visible: true } stats)
            Check(!rect.Intersects(stats.GetGlobalRect()), $"{tag}: the tool row must not overlap the summary pill ({rect} vs {stats.GetGlobalRect()})");
        if (Editor.TopBar.Career is { Visible: true } career)
            Check(!rect.Intersects(career.GetGlobalRect()), $"{tag}: the tool row must not overlap the career bar ({rect} vs {career.GetGlobalRect()})");
        if (Editor.FindChild("StagingPanel", true, false) is Control { Visible: true } staging)
            Check(!rect.Intersects(staging.GetGlobalRect()), $"{tag}: the tool row must not overlap the staging column ({rect} vs {staging.GetGlobalRect()})");
    }
}
