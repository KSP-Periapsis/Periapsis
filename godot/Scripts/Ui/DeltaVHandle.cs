// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// One handle of the Δv panel (plan 270): a kit button for one axis and one direction. Pulled along its own screen direction (outwards: the minus handle left, the
/// plus handle right) it reports how far (<see cref="Pull"/>, in pixels) so the panel can turn that into a rate by the shared <c>ManoeuvreEditing.DragRate</c>;
/// a press that never moves past <see cref="UiTheme.DeltaVDragSlopPixels"/> is a click (<see cref="Clicked"/>, with the modifiers of the release). A right press while held
/// cancels (<see cref="DragCancelled"/>). The handle takes over the press: it reports through these events and the button's own <c>Pressed</c> is not used.
/// </summary>
public sealed partial class DeltaVHandle : Button
{
    private Vector2 _start;
    private bool _down;

    /// <summary>The Δv component this handle drives: 0 prograde, 1 normal, 2 radial.</summary>
    public int Component { get; }

    /// <summary>+1 for the handle that adds on its axis, -1 for the one that takes away.</summary>
    public int Sign { get; }

    /// <summary>The unit screen direction a pull counts along.</summary>
    public Vector2 ScreenDirection { get; }

    /// <summary>True while a drag is under way.</summary>
    public bool Dragging { get; private set; }

    /// <summary>How far the pointer is from where it went down, along <see cref="ScreenDirection"/>, in pixels (0 outside a drag).</summary>
    public double Pull { get; private set; }

    /// <summary>The drag began (the press moved past the slop).</summary>
    public event Action<DeltaVHandle>? DragBegan;

    /// <summary>The button was let go after a drag.</summary>
    public event Action<DeltaVHandle>? DragEnded;

    /// <summary>The drag was abandoned (right press or Escape): the panel restores the Δv it captured.</summary>
    public event Action<DeltaVHandle>? DragCancelled;

    /// <summary>A click without a drag; the arguments are Shift and Ctrl at release.</summary>
    public event Action<DeltaVHandle, bool, bool>? Clicked;

    /// <summary>A wheel notch over the handle (plan 413): +1 up, -1 down, then Shift and Ctrl. A fine step of the axis, whichever handle it is over.</summary>
    public event Action<DeltaVHandle, int, bool, bool>? Scrolled;

    public DeltaVHandle(int component, int sign, string text, Color tint)
    {
        Component = component;
        Sign = sign;
        ScreenDirection = new Vector2(sign, 0f);
        Text = text;
        FocusMode = FocusModeEnum.None;
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.DeltaVHandleWidth), UiTheme.Px(UiTheme.DeltaVHandleHeight));
        TooltipText = "Pull out to add " + (sign > 0 ? "" : "negative ") + "delta-v: a little pull is slow, a long pull fast. Click for a step (Shift coarse, Ctrl fine); scroll for 0.1 m/s (Shift 1, Ctrl 0.01)";
        AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        AddThemeColorOverride("font_color", tint);
        AddThemeColorOverride("font_hover_color", tint);
        AddThemeColorOverride("font_pressed_color", tint);
        ActionMode = ActionModeEnum.Release;
    }

    /// <summary>Ends a drag without the ended event (the panel took it over: a node switch, a cancel).</summary>
    public void Reset()
    {
        _down = false;
        Dragging = false;
        Pull = 0.0;
        UiKit.SetButtonLook(this, UiKit.ButtonLook.Idle);
    }

    public override void _GuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                if (button.Pressed)
                {
                    _down = true;
                    Dragging = false;
                    Pull = 0.0;
                    _start = GetGlobalTransform() * button.Position;
                }
                else if (_down)
                {
                    var wasDragging = Dragging;
                    _down = false;
                    Dragging = false;
                    Pull = 0.0;
                    UiKit.SetButtonLook(this, UiKit.ButtonLook.Idle);
                    if (wasDragging)
                        DragEnded?.Invoke(this);
                    else
                        Clicked?.Invoke(this, button.ShiftPressed, button.CtrlPressed);
                }
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } wheel:
                Scrolled?.Invoke(this, wheel.ButtonIndex == MouseButton.WheelUp ? +1 : -1, wheel.ShiftPressed, wheel.CtrlPressed);
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } when Dragging:
                Reset();
                DragCancelled?.Invoke(this);
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when _down:
                var delta = GetGlobalTransform() * motion.Position - _start;
                if (!Dragging && delta.Length() > UiTheme.Px(UiTheme.DeltaVDragSlopPixels))
                {
                    Dragging = true;
                    UiKit.SetButtonLook(this, UiKit.ButtonLook.Active);
                    DragBegan?.Invoke(this);
                }
                if (Dragging)
                    Pull = delta.Dot(ScreenDirection);
                AcceptEvent();
                break;
        }
    }
}
