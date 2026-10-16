// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The flight HUD (plan 266): one theme (<see cref="UiTheme"/> through <see cref="UiKit.BuildTheme"/>) over the navball instrument and the
/// flight readouts. Replaces the plan 258 text label. Everything it shows comes from <see cref="FlightHudSnapshot"/>. Plan 267 adds the stage stack,
/// the time-warp bar, the tool rail and the resources panel the rail opens. Plan 268 adds the part windows, the flight messages and the heat indicator. Plan 270 adds the manoeuvre panel the rail opens and the burn bar.
/// </summary>
public partial class Hud : CanvasLayer
{
    private readonly string _installRoot;
    private readonly Action<StabilityHoldMode> _setHoldMode;
    private readonly Action<string> _log;
    private readonly BodyTextureCatalog? _catalog;
    private readonly Action<double> _requestWarp;
    private readonly DemoFreePlaySession _session;

    /// <summary>The navball instrument; null until the node is in the tree.</summary>
    public NavballView? Navball { get; private set; }

    /// <summary>The readouts; null until the node is in the tree.</summary>
    public FlightReadouts? Readouts { get; private set; }

    /// <summary>The stage stack; null until the node is in the tree.</summary>
    public StageStackView? Stack { get; private set; }

    /// <summary>The time-warp bar; null until the node is in the tree.</summary>
    public TimeWarpBar? WarpBar { get; private set; }

    /// <summary>The tool rail; null until the node is in the tree.</summary>
    public ToolRail? Rail { get; private set; }

    /// <summary>The resources panel; null until the node is in the tree.</summary>
    public ResourcesPanel? Resources { get; private set; }

    /// <summary>The crew panel (plan 285); null until the node is in the tree.</summary>
    public CrewPanel? Crew { get; private set; }

    /// <summary>The display name of the go-outside key, for the crew panel's header (the boot node sets it from the bindings).</summary>
    public Func<string> GoOutsideKeyName { get; set; } = () => "O";

    /// <summary>The part windows (plan 268); null until the node is in the tree.</summary>
    public PartWindows? Windows { get; private set; }

    /// <summary>The flight messages (plan 268); null until the node is in the tree.</summary>
    public FlightMessages? Messages { get; private set; }

    /// <summary>The overheat indicator (plan 268); null until the node is in the tree.</summary>
    public HeatIndicatorView? Heat { get; private set; }

    /// <summary>The manoeuvre panel (plan 270); null until the node is in the tree.</summary>
    public ManoeuvrePanel? Manoeuvre { get; private set; }

    /// <summary>The burn bar (plan 270); null until the node is in the tree.</summary>
    public BurnBar? Burn { get; private set; }

    /// <summary>The flight menu (plan 273): Space Centre and Settings; null until the node is in the tree.</summary>
    public FlightMenu? Menu { get; private set; }

    /// <summary>Raised when the flight menu's Space Centre button is pressed (the boot node saves and enters the hub).</summary>
    public event Action? SpaceCentreRequested;

    /// <summary>Raised when the flight menu's Settings button is pressed.</summary>
    public event Action? SettingsRequested;

    /// <summary>True while the manoeuvre panel is open.</summary>
    public bool ManoeuvreOpen => Manoeuvre is { Visible: true };

    /// <summary>True while the crew panel is open.</summary>
    public bool CrewOpen => Crew is { Visible: true };

    /// <summary>True while the resources panel is open.</summary>
    public bool ResourcesOpen => Resources is { Visible: true };

    /// <param name="installRoot">The reference install (the navball ball comes from it).</param>
    /// <param name="setHoldMode">Sets the session's stability hold mode.</param>
    /// <param name="log">Log sink.</param>
    /// <param name="catalog">The install's texture catalogue (the stage icon atlas comes from it).</param>
    /// <param name="requestWarp">Asks for a warp rate (a click on the warp bar); the caller clamps it.</param>
    /// <param name="session">The session the part windows read and command.</param>
    public Hud(string installRoot, Action<StabilityHoldMode> setHoldMode, Action<string> log, BodyTextureCatalog? catalog, Action<double> requestWarp, DemoFreePlaySession session)
    {
        _session = session;
        _installRoot = installRoot;
        _setHoldMode = setHoldMode;
        _log = log;
        _catalog = catalog;
        _requestWarp = requestWarp;
    }

    public override void _Ready()
    {
        var root = new Control { Theme = UiKit.BuildTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        var assets = NavballAssets.Load(_installRoot, new TextureCache(_log), _log);
        Navball = new NavballView(assets);
        root.AddChild(Navball);
        Readouts = new FlightReadouts(_setHoldMode);
        root.AddChild(Readouts);

        Stack = new StageStackView(new StageIconAtlas(_catalog, _log));
        root.AddChild(Stack);
        WarpBar = new TimeWarpBar(_requestWarp);
        root.AddChild(WarpBar);
        Resources = new ResourcesPanel();
        root.AddChild(Resources);
        Crew = new CrewPanel(_session, () => GoOutsideKeyName());
        root.AddChild(Crew);
        Rail = new ToolRail(id =>
        {
            if (id == ToolRail.CrewId)
                ToggleCrew();
            else if (id == ToolRail.ResourcesId)
                ToggleResources();
            else if (id == ToolRail.ManoeuvreId)
                ShowManoeuvre(!ManoeuvreOpen);
        });
        root.AddChild(Rail);
        Heat = new HeatIndicatorView();
        root.AddChild(Heat);
        Menu = new FlightMenu(() => SpaceCentreRequested?.Invoke(), () => SettingsRequested?.Invoke());
        root.AddChild(Menu);
        Messages = new FlightMessages();
        root.AddChild(Messages);
        // Plan 270: the manoeuvre panel the rail opens, and the burn bar left of the navball (it shows while a node is selected).
        Manoeuvre = new ManoeuvrePanel(_session);
        root.AddChild(Manoeuvre);
        Burn = new BurnBar();
        root.AddChild(Burn);
        // Last, so the windows are drawn over everything else.
        Windows = new PartWindows(_session, _log);
        root.AddChild(Windows);

        root.Resized += Place;
        Stack.Resized += Place;
        WarpBar.Resized += Place;
        Rail.Resized += Place;
        Resources.Resized += Place;
        Crew.Resized += Place;
        Heat.Resized += Place;
        Menu.Resized += Place;
        Manoeuvre.Resized += Place;
        Burn.Resized += Place;
        CallDeferred(nameof(Place));
    }

    /// <summary>
    /// The map view is shown or hidden (plan 269). The Unity head hides nothing in its map view, and neither does this one, except the part windows: they
    /// belong to the vessel the map is not showing, and a world click is not routed to the flight scene then.
    /// </summary>
    public void SetMapMode(bool map)
    {
        if (Windows is not null)
            Windows.Visible = !map;
    }

    /// <summary>Opens or closes the manoeuvre panel (the rail's Manoeuvre button, and a node placed in the map).</summary>
    public void ShowManoeuvre(bool open)
    {
        if (Manoeuvre is null || Rail is null)
            return;
        Manoeuvre.Visible = open;
        Rail.SetOpen(ToolRail.ManoeuvreId, open);
        if (!open)
            Manoeuvre.CancelDrag();
    }

    /// <summary>Opens or closes the crew panel (the rail's Crew button).</summary>
    public void ToggleCrew()
    {
        if (Crew is null || Rail is null)
            return;
        Crew.Visible = !Crew.Visible;
        Rail.SetOpen(ToolRail.CrewId, Crew.Visible);
        if (Crew.Visible)
            Crew.Refresh();
        Place();
    }

    /// <summary>Opens or closes the resources panel (the rail's Resources button).</summary>
    public void ToggleResources()
    {
        if (Resources is null || Rail is null)
            return;
        Resources.Visible = !Resources.Visible;
        Rail.SetOpen(ToolRail.ResourcesId, Resources.Visible);
        Place();
    }

    private void Place()
    {
        if (Navball is null || Stack is null || WarpBar is null || Rail is null || Resources is null || Crew is null || Heat is null || Messages is null || Manoeuvre is null || Burn is null || Menu is null)
            return;
        var size = GetViewport().GetVisibleRect().Size;
        var margin = UiTheme.Px(UiTheme.Margin);
        var gap = UiTheme.Px(UiTheme.Gap);
        Navball.Position = new Vector2((size.X - Navball.Size.X) * 0.5f, size.Y - Navball.Size.Y - UiTheme.Px(UiTheme.Margin * 0.5f));
        // Right-hand column: the tool rail at the top right, the warp bar at the bottom right, the stage stack on the bottom left of the rail
        // and above the bar (it grows upward), the resources panel left of the stack, below the altitude readout (so it covers no card).
        Rail.Position = new Vector2(size.X - margin - Rail.Size.X, margin);
        WarpBar.Position = new Vector2(size.X - margin - WarpBar.Size.X, size.Y - margin - WarpBar.Size.Y);
        var stackLeft = size.X - margin - Rail.Size.X - gap - Stack.Size.X;
        var stackBottom = WarpBar.Position.Y - gap;
        Stack.Position = new Vector2(stackLeft, Mathf.Max(margin, stackBottom - Stack.Size.Y));
        Resources.Position = new Vector2(stackLeft - gap - Resources.Size.X, UiTheme.Px(UiTheme.ResourcesPanelTop));
        // Plan 285: the crew panel in the same place, left of the resources panel when both are open.
        var crewLeft = stackLeft - gap - Crew.Size.X - (Resources.Visible ? Resources.Size.X + gap : 0f);
        Crew.Position = new Vector2(crewLeft, UiTheme.Px(UiTheme.ResourcesPanelTop));
        // Plan 268: the messages at the top left under the status readout, the heat line under the altitude readout.
        Messages.Position = new Vector2(margin, UiTheme.Px(UiTheme.ToastTop));
        Heat.Position = new Vector2((size.X - UiTheme.Px(UiTheme.HeatWidth)) * 0.5f, UiTheme.Px(UiTheme.HeatTop));
        // Plan 273: the flight menu at the top, right of the status readout.
        Menu.Position = new Vector2(UiTheme.Px(UiTheme.FlightMenuLeft), margin);
        // Plan 270: the manoeuvre panel at the left, right of the hold-button column; the burn bar left of the navball, on its bottom edge.
        Manoeuvre.Position = new Vector2(UiTheme.Px(UiTheme.MapCaptionLeft), UiTheme.Px(UiTheme.ManoeuvrePanelTop));
        Burn.Position = new Vector2(Navball.Position.X - gap - Burn.Size.X, Navball.Position.Y + Navball.Size.Y - Burn.Size.Y);
    }

    /// <summary>Counts time for the parts that age on their own (the messages' hold and fade, the part windows' refresh).</summary>
    /// <param name="deltaSeconds">Frame time in seconds (the harness passes its fixed step).</param>
    public void Tick(double deltaSeconds)
    {
        Messages?.Tick(deltaSeconds);
        Windows?.Tick(deltaSeconds);
        Manoeuvre?.Tick(deltaSeconds);
    }

    /// <summary>Refreshes every instrument from one snapshot.</summary>
    /// <param name="snapshot">The HUD snapshot (the stage rows are in it).</param>
    /// <param name="stage">The session's current stage.</param>
    /// <param name="universalTime">UT.</param>
    /// <param name="warp">The warp rate in force.</param>
    /// <param name="resources">The resource summary, or null while the panel is closed (it is only needed to draw it).</param>
    /// <param name="refusedWarp">A warp rate the session just refused, or null.</param>
    public void Refresh(in FlightHudSnapshot snapshot, int stage, double universalTime, double warp, ResourceSummary? resources = null, double? refusedWarp = null)
    {
        Navball?.Refresh(snapshot);
        Readouts?.Refresh(snapshot, stage, universalTime, warp);
        Stack?.Refresh(snapshot.StageStack);
        WarpBar?.Refresh(warp, refusedWarp);
        Burn?.Refresh(snapshot);
        if (resources is not null && Resources is { Visible: true })
            Resources.Refresh(resources, universalTime);
        if (Crew is { Visible: true })
            Crew.Refresh();
    }
}
