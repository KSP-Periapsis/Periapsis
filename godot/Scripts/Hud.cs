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

    /// <summary>The docking tool's panel (plan 286); null until the node is in the tree.</summary>
    public DockingPanel? Docking { get; private set; }

    /// <summary>The vessels tool's panel (plan 286); null until the node is in the tree.</summary>
    public VesselsPanel? Vessels { get; private set; }

    /// <summary>The transfer tool's panel (plan 286); null until the node is in the tree.</summary>
    public TransferPanel? Transfer { get; private set; }

    /// <summary>The note shown while the force-vector overlay is on (the arrows are log-scaled); null until the node is in the tree.</summary>
    public Label? ForceNote { get; private set; }

    /// <summary>The display name of the go-outside key, for the crew panel's header (the boot node sets it from the bindings).</summary>
    public Func<string> GoOutsideKeyName { get; set; } = () => "O";

    /// <summary>The display name of the board key, for the on-screen Board prompt (the boot node sets it from the bindings).</summary>
    public Func<string> BoardKeyName { get; set; } = () => "B";

    /// <summary>Plan 323: the "B Board" prompt, shown while the controlled person could board something now (the sim's own rule); null until the node is in the tree.</summary>
    public Label? BoardPrompt { get; private set; }

    /// <summary>The display name of the take-control key, for the vessels panel (the boot node sets it from the bindings).</summary>
    public Func<string> TakeControlKeyName { get; set; } = () => "P";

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
        Docking = new DockingPanel(_session);
        root.AddChild(Docking);
        Vessels = new VesselsPanel(_session, () => TakeControlKeyName());
        root.AddChild(Vessels);
        Transfer = new TransferPanel(_session);
        root.AddChild(Transfer);
        Rail = new ToolRail(id =>
        {
            if (id == ToolRail.DockingId)
                TogglePanel(Docking, id);
            else if (id == ToolRail.VesselsId)
                TogglePanel(Vessels, id);
            else if (id == ToolRail.TransferId)
                TogglePanel(Transfer, id);
            else if (id == ToolRail.CrewId)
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
        BoardPrompt = UiKit.Text("B  Board", UiTheme.FontHeading, UiTheme.Text);
        BoardPrompt.Name = "BoardPrompt";
        BoardPrompt.Visible = false;
        root.AddChild(BoardPrompt);
        ForceNote = UiKit.Text("Force vectors: arrow lengths are log-scaled, not proportional to the magnitude", UiTheme.FontCaption, UiTheme.TextDim);
        ForceNote.Name = "ForceNote";
        ForceNote.Visible = false;
        root.AddChild(ForceNote);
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
        Docking.Resized += Place;
        Vessels.Resized += Place;
        Transfer.Resized += Place;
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

    /// <summary>Opens or closes one of the plan 286 tool panels (the rail's Docking, Vessels and Transfer buttons).</summary>
    public void TogglePanel(Control? panel, string railId)
    {
        if (panel is null || Rail is null)
            return;
        panel.Visible = !panel.Visible;
        Rail.SetOpen(railId, panel.Visible);
        if (panel.Visible)
            RefreshPanel(panel, 0.0);
        Place();
    }

    private void RefreshPanel(Control panel, double deltaSeconds)
    {
        switch (panel)
        {
            case DockingPanel docking:
                docking.Refresh();
                break;
            case VesselsPanel vessels:
                vessels.Refresh();
                break;
            case TransferPanel transfer:
                transfer.Refresh(deltaSeconds);
                break;
        }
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
        if (Navball is null || Stack is null || WarpBar is null || Rail is null || Resources is null || Crew is null || Docking is null || Vessels is null || Transfer is null || Heat is null || Messages is null || Manoeuvre is null || Burn is null || Menu is null)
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
        // Plans 285 and 286: the crew, docking, vessels and transfer panels in the same place, each left of the ones that are open before it.
        var panelRight = stackLeft - gap - (Resources.Visible ? Resources.Size.X + gap : 0f);
        foreach (var panel in new Control[] { Crew, Docking, Vessels, Transfer })
        {
            panel.Position = new Vector2(panelRight - panel.Size.X, UiTheme.Px(UiTheme.ResourcesPanelTop));
            if (panel.Visible)
                panelRight -= panel.Size.X + gap;
        }
        // Plan 268: the messages at the top left under the status readout, the heat line under the altitude readout.
        Messages.Position = new Vector2(margin, UiTheme.Px(UiTheme.ToastTop));
        // Plan 308: the data panel sits under the altitude readout, so the heat line goes under it.
        Readouts?.PlacePanels();
        var heatTop = Readouts is null ? UiTheme.Px(UiTheme.HeatTop) : Mathf.Max(UiTheme.Px(UiTheme.HeatTop), Readouts.DataPanel.Position.Y + Readouts.DataPanel.Size.Y + gap);
        Heat.Position = new Vector2((size.X - UiTheme.Px(UiTheme.HeatWidth)) * 0.5f, heatTop);
        // Plan 323: the board prompt, centred above the navball.
        if (BoardPrompt is not null)
            BoardPrompt.Position = new Vector2((size.X - BoardPrompt.Size.X) * 0.5f, Navball.Position.Y - BoardPrompt.Size.Y - gap);
        // Plan 286: the force overlay's note, bottom left.
        if (ForceNote is not null)
            ForceNote.Position = new Vector2(margin, size.Y - margin - UiTheme.Px(UiTheme.FontCaption) * 1.6f);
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
        if (Transfer is { Visible: true })
            Transfer.Refresh(deltaSeconds);
        Manoeuvre?.Tick(deltaSeconds);
    }

    private int _boardFrames;

    /// <summary>Plan 323: shows or hides the board prompt from the sim's rule (null from <c>WhyCannotBoard</c> means the key would board), a few times a second.</summary>
    private void RefreshBoardPrompt()
    {
        if (BoardPrompt is null)
            return;
        if (_session.PrimaryKind != Periapsis.Sim.World.VesselKind.Eva)
        {
            BoardPrompt.Visible = false;
            _boardFrames = 0;
            return;
        }
        if (_boardFrames++ % 6 != 0)
            return;
        var can = _session.WhyCannotBoard() is null;
        if (can)
            BoardPrompt.Text = BoardKeyName() + "  Board";
        if (can != BoardPrompt.Visible)
        {
            BoardPrompt.Visible = can;
            Place();
        }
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
        RefreshBoardPrompt();
        Readouts?.Refresh(snapshot, stage, universalTime, warp);
        Stack?.Refresh(snapshot.StageStack);
        WarpBar?.Refresh(warp, refusedWarp);
        Burn?.Refresh(snapshot);
        if (resources is not null && Resources is { Visible: true })
            Resources.Refresh(resources, universalTime);
        if (Crew is { Visible: true })
            Crew.Refresh();
        if (Docking is { Visible: true })
            Docking.Refresh();
        if (Vessels is { Visible: true })
            Vessels.Refresh();
    }
}
