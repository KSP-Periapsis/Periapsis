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

    /// <summary>
    /// Plan 494: where a payload lands relative to this zone when it is an insertion and not a join: -1 the dragged item goes just above this zone, +1 just below, 0 it
    /// joins this zone (the zone glows), null for a payload that joins. An insertion draws a line on that edge and never glows the zone.
    /// </summary>
    public Func<string, int?>? Insertion { get; set; }

    /// <summary>The edge an insertion line is drawn on now: -1 top, +1 bottom, 0 none (the harness reads it).</summary>
    public int LineEdge { get; private set; }

    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        Asked++;
        var ok = data.VariantType == Variant.Type.String && (Accepts?.Invoke(data.AsString()) ?? true);
        var side = ok ? Insertion?.Invoke(data.AsString()) : null;
        var insertion = side is { } s && s != 0;
        SetLine(insertion ? side!.Value : 0);
        // An insertion shows its line only: the stage under the cursor is not where the drop lands, so it does not glow. A stage dropped on itself shows nothing.
        // Plan 707: a join (a part chip) gets the box highlight, distinct from the between-stages line.
        AddThemeStyleboxOverride("panel", ok && side is null ? _over : _rest);
        _joining = ok && side is null;
        QueueRedraw();
        return ok;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        DropsLanded++;
        AddThemeStyleboxOverride("panel", _rest);
        SetLine(0);
        _joining = false;
        QueueRedraw();
        Dropped?.Invoke(data.AsString());
    }

    public override void _Notification(int what)
    {
        // The drag ended or left: back to the resting look.
        if (what == NotificationDragEnd || what == NotificationMouseExit)
        {
            AddThemeStyleboxOverride("panel", _rest);
            SetLine(0);
            _joining = false;
            QueueRedraw();
        }
    }

    private void SetLine(int edge)
    {
        if (LineEdge == edge)
            return;
        LineEdge = edge;
        QueueRedraw();
    }

    private bool _joining;

    public override void _Draw()
    {
        if (_joining)
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(UiTheme.Accent.R, UiTheme.Accent.G, UiTheme.Accent.B, 0.18f));
        if (LineEdge == 0)
            return;
        var thick = UiTheme.Px(3);
        var gap = UiTheme.Px(UiTheme.StageCardGap) * 0.5f;
        // The line sits in the gap between this card and its neighbour, so it reads as "between two stages". Above the first card there is no gap and the
        // scroll area clips what is outside it (plan 707): the line is drawn on the card's own top edge then.
        var y = LineEdge < 0 ? (GetIndex() == 0 ? thick * 0.5f : -gap) : Size.Y + gap;
        DrawRect(new Rect2(0, y - thick * 0.5f, Size.X, thick), UiTheme.Accent);
    }
}
