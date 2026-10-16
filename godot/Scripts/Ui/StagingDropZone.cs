// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// A place in the staging column something can be dropped on (plan 275): a stage card or the unstaged row. It decides nothing: <see cref="Dropped"/> is raised with the
/// payload of the <see cref="StagingDragSource"/> (the column applies it through the shared <c>EditorStaging.DropPart</c> and <c>DropStage</c>). It glows while a
/// payload that can land here is over it.
/// </summary>
public sealed partial class StagingDropZone : PanelContainer
{
    /// <summary>How many times a drag asked a zone whether it accepts, and how many drops landed (the harness reads them).</summary>
    public static int Asked { get; private set; }
    public static int DropsLanded { get; private set; }

    private readonly StyleBoxFlat _rest;
    private readonly StyleBoxFlat _over;

    /// <param name="rest">The zone's look at rest.</param>
    /// <param name="over">The zone's look while a payload is over it.</param>
    public StagingDropZone(StyleBoxFlat rest, StyleBoxFlat over)
    {
        _rest = rest;
        _over = over;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", rest);
    }

    /// <summary>Raised with the payload text of a drop.</summary>
    public event Action<string>? Dropped;

    /// <summary>Whether a payload can land here (the column's rule).</summary>
    public Func<string, bool>? Accepts { get; set; }

    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        Asked++;
        var ok = data.VariantType == Variant.Type.String && (Accepts?.Invoke(data.AsString()) ?? true);
        AddThemeStyleboxOverride("panel", ok ? _over : _rest);
        return ok;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        DropsLanded++;
        AddThemeStyleboxOverride("panel", _rest);
        Dropped?.Invoke(data.AsString());
    }

    public override void _Notification(int what)
    {
        // The drag ended or left: back to the resting look.
        if (what == NotificationDragEnd || what == NotificationMouseExit)
            AddThemeStyleboxOverride("panel", _rest);
    }
}
