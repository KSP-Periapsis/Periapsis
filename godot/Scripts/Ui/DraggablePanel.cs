// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The base of every movable window (plan 363): a kit panel the player drags by its title bar. The title bar is a <see cref="Handle"/> control the window names, or, when it names
/// none, the top strip of the panel (<see cref="HandleHeight"/>), where a press that lands on no button starts the drag. A window with a <see cref="WindowKey"/> keeps its place:
/// when a drag ends the position is stored in <see cref="WindowLayoutStore"/> as a relative screen anchor (<see cref="WindowLayout"/>), which is written to the game's folder, and
/// the next time the window is built (or the screen changes size) it is put back and clamped on screen. A window never moved is placed by its owner as before
/// (<see cref="Moved"/> is false); "Reset window positions" clears the stored places and every window goes back to where its owner puts it.
/// </summary>
public partial class DraggablePanel : PanelContainer
{
    private bool _dragging;
    private bool _dragMoved;
    private Vector2 _grab;
    private Control? _handle;
    private (double L, double T, double R, double B, double OL, double OT, double OR, double OB, GrowDirection H, GrowDirection V)? _defaultLayout;

    /// <summary>The key the window's place is stored under (empty: the window moves but forgets). A part window uses "part:" plus its part id.</summary>
    public string WindowKey { get; set; } = "";

    /// <summary>The height of the top strip that starts a drag when there is no <see cref="Handle"/>, in pixels.</summary>
    public float HandleHeight { get; set; } = UiTheme.Px(UiTheme.PanelPadding) + UiTheme.Px(UiTheme.FontHeading) * 1.8f;

    /// <summary>True while the player holds the window by its title bar.</summary>
    public bool Dragging => _dragging;

    /// <summary>True when the player has put this window somewhere: its owner then leaves the position to <see cref="ApplyAnchor"/>.</summary>
    public bool Moved { get; private set; }

    /// <summary>The title bar control. Setting it makes a press on it start the drag (the control must take mouse events: a Stop filter).</summary>
    public Control? Handle
    {
        get => _handle;
        set
        {
            if (_handle is not null)
                _handle.GuiInput -= OnHandleInput;
            _handle = value;
            if (_handle is not null)
                _handle.GuiInput += OnHandleInput;
        }
    }

    /// <summary>Raised when a drag ends with the window moved (the place is stored by then).</summary>
    public event Action? DragEnded;

    public DraggablePanel()
    {
        Resized += ApplyAnchor;
        VisibilityChanged += ApplyAnchor;
    }

    public override void _EnterTree()
    {
        WindowLayoutStore.Changed += OnLayoutChanged;
        GetViewport().SizeChanged += ApplyAnchor;
        Moved = WindowKey.Length > 0 && WindowLayoutStore.Layout.Get(WindowKey) is not null;
        if (Moved)
            Callable.From(ApplyAnchor).CallDeferred();
    }

    public override void _ExitTree()
    {
        WindowLayoutStore.Changed -= OnLayoutChanged;
        if (GetViewport() is { } viewport)
            viewport.SizeChanged -= ApplyAnchor;
    }

    /// <summary>
    /// Plan 427: true when Escape closes this window while it is shown (the building windows: the key then does not reach the space centre's own Escape, the pause menu). The window takes the key before the
    /// scene does, so one press closes one window, the topmost first.
    /// </summary>
    public bool CloseOnEscape { get; set; }

    public override void _Input(InputEvent @event)
    {
        if (CloseOnEscape && Visible && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            Visible = false;
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (_handle is null)
            OnDragInput(@event, this, stripOnly: true);
    }

    private void OnHandleInput(InputEvent @event) => OnDragInput(@event, _handle!, stripOnly: false);

    private void OnDragInput(InputEvent @event, Control source, bool stripOnly)
    {
        switch (@event)
        {
            // The cursor in viewport coordinates from the event itself (the control's own transform maps it), so a pushed event drags the same as a real one.
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                if (button.Pressed)
                {
                    if (stripOnly && button.Position.Y > HandleHeight)
                        return;
                    _dragging = true;
                    _dragMoved = false;
                    _grab = source.GetGlobalTransform() * button.Position - GlobalPosition;
                    AcceptEvent();
                }
                else if (_dragging)
                {
                    _dragging = false;
                    if (_dragMoved)
                        Store();
                }
                break;
            case InputEventMouseMotion motion when _dragging:
                var target = source.GetGlobalTransform() * motion.Position - _grab;
                if (!_dragMoved && target.DistanceTo(GlobalPosition) < 0.5f)
                    break;
                _dragMoved = true;
                MoveTo(target);
                break;
        }
    }

    /// <summary>
    /// Plan 427: sizes a building window the one way every career window is sized: <paramref name="desired"/> (each window's own share of the screen and its largest), held to at least <paramref name="minimum"/>
    /// unless the screen is smaller, to the screen less a margin on three sides and less <see cref="UiTheme.WindowTopInset"/> on top (the career bar stays clear), and, unless the player has moved it,
    /// centred on the free area (<paramref name="margin"/> is unscaled pixels). Windows built this way never reach under the bar or off the screen, at 1280x720 and at 3440x1440.
    /// </summary>
    public void FitToScreen(Vector2 desired, Vector2 minimum, float margin = UiTheme.Margin)
    {
        var view = GetViewport().GetVisibleRect().Size;
        margin = UiTheme.Px(margin);
        var top = UiTheme.Px(UiTheme.WindowTopInset);
        var reserve = Mathf.Max(0f, RightReserve);
        var room = new Vector2(Mathf.Max(100f, view.X - 2f * margin - reserve), Mathf.Max(100f, view.Y - top - margin));
        var size = new Vector2(Mathf.Min(Mathf.Max(desired.X, minimum.X), room.X), Mathf.Min(Mathf.Max(desired.Y, minimum.Y), room.Y));
        CustomMinimumSize = size;
        Size = size;
        if (!Moved)
            Position = new Vector2((view.X - reserve - size.X) * 0.5f, top + (room.Y - size.Y) * 0.5f).Round();
    }

    /// <summary>Plan 1488: width at the right edge that a building window leaves free (the hub's right-hand button row), in canvas pixels. Zero elsewhere.</summary>
    public float RightReserve { get; set; }

    /// <summary>Moves the window so its corner is at <paramref name="position"/>, kept inside the viewport.</summary>
    public void MoveTo(Vector2 position)
    {
        NormaliseAnchors();
        var view = GetViewport().GetVisibleRect().Size;
        var max = new Vector2(Mathf.Max(0, view.X - Size.X), Mathf.Max(0, view.Y - Size.Y));
        GlobalPosition = new Vector2(Mathf.Clamp(position.X, 0, max.X), Mathf.Clamp(position.Y, 0, max.Y));
    }

    /// <summary>Stores the window's current place (as an anchor) and writes the game's layout. Marks the window moved.</summary>
    public void Store()
    {
        if (WindowKey.Length == 0)
            return;
        var view = GetViewport().GetVisibleRect().Size;
        var anchor = WindowLayout.AnchorOf(GlobalPosition.X, GlobalPosition.Y, Size.X, Size.Y, view.X, view.Y);
        WindowLayoutStore.Set(WindowKey, anchor);
        Moved = true;
        DragEnded?.Invoke();
    }

    /// <summary>The stored anchor resolved on the current screen, applied (always inside the screen). Nothing for a window never moved or being dragged.</summary>
    public void ApplyAnchor()
    {
        if (!Moved || _dragging || WindowKey.Length == 0 || !IsInsideTree() || WindowLayoutStore.Layout.Get(WindowKey) is not { } anchor)
            return;
        var view = GetViewport().GetVisibleRect().Size;
        var (x, y) = WindowLayout.Resolve(anchor, Size.X, Size.Y, view.X, view.Y);
        NormaliseAnchors();
        var target = new Vector2((float)x, (float)y);
        if (GlobalPosition.DistanceTo(target) > 0.01f)
            GlobalPosition = target;
    }

    /// <summary>The window's place was cleared or the game changed: re-read the stored place; with none, go back to the owner's default.</summary>
    private void OnLayoutChanged()
    {
        var had = Moved;
        Moved = WindowKey.Length > 0 && WindowLayoutStore.Layout.Get(WindowKey) is not null;
        if (Moved)
            ApplyAnchor();
        else if (had)
            RestoreDefaultLayout();
    }

    // A window the owner anchors to an edge (the editor's crew window) is placed by anchors and offsets; a drag needs a plain top-left position, so the first move converts it
    // and keeps the original so that a reset can put it back.
    private void NormaliseAnchors()
    {
        if (_defaultLayout is not null || (AnchorLeft == 0f && AnchorTop == 0f && AnchorRight == 0f && AnchorBottom == 0f))
            return;
        _defaultLayout = (AnchorLeft, AnchorTop, AnchorRight, AnchorBottom, OffsetLeft, OffsetTop, OffsetRight, OffsetBottom, GrowHorizontal, GrowVertical);
        var position = GlobalPosition;
        var size = Size;
        SetAnchorsPreset(LayoutPreset.TopLeft);
        GrowHorizontal = GrowDirection.End;
        GrowVertical = GrowDirection.End;
        GlobalPosition = position;
        Size = size;
    }

    private void RestoreDefaultLayout()
    {
        if (_defaultLayout is not { } d)
            return;
        _defaultLayout = null;
        AnchorLeft = d.L;
        AnchorTop = d.T;
        AnchorRight = d.R;
        AnchorBottom = d.B;
        OffsetLeft = d.OL;
        OffsetTop = d.OT;
        OffsetRight = d.OR;
        OffsetBottom = d.OB;
        GrowHorizontal = d.H;
        GrowVertical = d.V;
    }
}
