// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2041 (the editor's blue pixel about 5 px from the top-left corner): a readout of everything drawn in the corner square (0..12, 0..12) at a
/// shot. Lists every visible Control whose global rectangle touches the square (zero-size ones included), and every mod window and element the
/// <see cref="ExternalGuiLayer"/> draws there with its owner, so the report says what put the dot on the screen.
/// </summary>
public sealed partial class EditorCheck
{
    private const float CornerSize = 13f;

    private void ReadCorner(string tag)
    {
        var controls = new List<Dictionary<string, object?>>();
        var windows = new List<Dictionary<string, object?>>();
        WalkCorner(GetTree().Root, controls, windows);
        _report["corner-" + tag + "-controls"] = controls;
        _report["corner-" + tag + "-windows"] = windows;
    }

    private static void WalkCorner(Node node, List<Dictionary<string, object?>> controls, List<Dictionary<string, object?>> windows)
    {
        if (node is Control control && control.IsVisibleInTree())
        {
            var r = control.GetGlobalRect();
            if (r.Position.X <= CornerSize && r.End.X >= 0 && r.Position.Y <= CornerSize && r.End.Y >= 0)
                controls.Add(new Dictionary<string, object?>
                {
                    ["type"] = control.GetType().Name,
                    ["path"] = control.GetPath().ToString(),
                    ["x"] = r.Position.X,
                    ["y"] = r.Position.Y,
                    ["width"] = r.Size.X,
                    ["height"] = r.Size.Y,
                });
        }
        if (node is ExternalGuiLayer layer)
            foreach (var w in layer.Windows)
            {
                if (w.Screen || w.X > CornerSize || w.X + w.Width < 0 || w.Y > CornerSize || w.Y + w.Height < 0)
                    continue;
                var elements = new List<string>();
                foreach (var e in w.Elements)
                {
                    var ex = w.X + e.X;
                    var ey = w.Y + e.Y;
                    if (ex <= CornerSize && ex + e.Width >= 0 && ey <= CornerSize && ey + e.Height >= 0)
                        elements.Add($"{e.Kind} key='{e.Key}' text='{e.Text}' tex='{e.TextureName}' at {ex:F1},{ey:F1} {e.Width:F1}x{e.Height:F1} clip={e.ClipIndex}");
                }
                windows.Add(new Dictionary<string, object?>
                {
                    ["owner"] = w.Owner,
                    ["id"] = w.Id,
                    ["title"] = w.Title,
                    ["x"] = w.X,
                    ["y"] = w.Y,
                    ["width"] = w.Width,
                    ["height"] = w.Height,
                    ["elementsInCorner"] = elements,
                });
            }
        foreach (var child in node.GetChildren())
            WalkCorner(child, controls, windows);
    }
}
