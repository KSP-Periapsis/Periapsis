// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 1620: an external module provider (the native mod DLL layer, experimental) in a scene that has no flight step: the space centre and the editor.
/// <see cref="Activate"/> tells the provider the scene (its addons, toolbar and scenario modules start), each frame ticks it at most 30 times a second
/// (<see cref="IExternalModuleProvider.SceneStep"/>), its immediate-mode windows are drawn by an <see cref="ExternalGuiLayer"/>, and its toolbar buttons
/// are a column of rail buttons at the right edge, below the career bar, with the mods' pictures; the pointer over one runs its hover callbacks. Nothing
/// happens when no provider is set (the layer is off by default).
/// </summary>
public sealed partial class ExternalSceneHost : Control
{
    /// <summary>
    /// Plan 2015: the rail the toolbar buttons are in. A space centre's layer shares the hub's rail (its stock buttons and the mods' in one layout); a layer
    /// without one (the editor, the tracking station, the main menu) owns a rail of its own, at the top right under the career bar.
    /// </summary>
    private readonly ToolRail _rail;
    private readonly bool _ownsRail;
    private IReadOnlyList<ExternalToolbarButton>? _shown;
    private double _sinceStep;
    private bool _active;

    /// <summary>The seconds between two provider ticks (30 a second: the windows' input and the mods' timers do not need the frame rate).</summary>
    public const double StepSeconds = 1.0 / 30.0;

    /// <summary>A layer that owns its toolbar rail (the top right, under the career bar).</summary>
    public ExternalSceneHost() : this(null, false)
    {
    }

    /// <summary>Plan 2015: a layer whose toolbar buttons go into <paramref name="rail"/>, the rail the scene already shows (null: the layer's own rail).</summary>
    /// <param name="horizontalRail">Plan 2068: the layer's own rail is a row of buttons, placed by its scene (<see cref="RailPlacement"/>).</param>
    public ExternalSceneHost(ToolRail? rail, bool horizontalRail = false)
    {
        Name = "ExternalSceneHost";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Gui = new ExternalGuiLayer();
        AddChild(Gui);
        _ownsRail = rail is null;
        _rail = rail ?? new ToolRail(_ => { }, stock: false, horizontal: horizontalRail) { Name = "ModToolbar" };
        if (_ownsRail)
        {
            AddChild(_rail); // placed from the layer's width when it is fitted (FitOwnRail)
            // Plan 2069: the editor's mod rail is a head panel a mod window first shown or moved over is placed off (as the flight's tool rail is, plan 2043).
            Periapsis.GodotHead.Ui.ModReservedHud.Add(_rail);
        }
        Visible = false;
    }

    /// <summary>The windows layer (for the harness).</summary>
    public ExternalGuiLayer Gui { get; }

    /// <summary>Plan 1642: the scene's own clock button (the bundled alarm clock's), hidden while a mod has turned the stock clock off.</summary>
    public Control? StockClockButton { get; set; }

    /// <summary>The toolbar buttons shown now (for the harness): the provider's key and the button.</summary>
    public IReadOnlyList<(ExternalToolbarButton Model, Button Button)> Buttons => _rail.ExternalButtons;

    /// <summary>Plan 2015: the rail the layer's buttons are in (the space centre's own, or the layer's).</summary>
    public ToolRail Rail => _rail;

    /// <summary>
    /// Plan 2068: places and fits the layer's own rail (called each frame the layer is shown). The editor puts its row at the bottom, the tracking station its row at
    /// the top; null keeps the layer's default (a column at the top right, under the career bar).
    /// </summary>
    public Action<ToolRail>? RailPlacement { get; set; }

    /// <summary>Starts <paramref name="scene"/> in the provider (if any) and shows the layer.</summary>
    public void Activate(ExternalScene scene)
    {
        var provider = ExternalModules.Provider;
        _active = provider is not null;
        Visible = _active;
        if (provider is null)
            return;
        SupplyCareer(provider, 0, force: true); // plan 1639: the new scene's mods read the career from their first frame
        try
        {
            provider.EnterScene(scene);
        }
        catch (Exception e)
        {
            GD.PushWarning("[modhost-native] scene " + scene + ": " + e.Message);
        }
        _sinceStep = 0;
        _craftVersion = null; // plan 1626: a new scene gives the craft again
        _sinceCraft = double.PositiveInfinity;
        Refresh(provider);
    }

    /// <summary>Hides the layer (the scene was left; the provider ends it when the next one starts).</summary>
    public void Deactivate()
    {
        _active = false;
        Visible = false;
        // Plan 2015: the scene's buttons leave the rail with it (a shared rail stays, with its stock buttons).
        _rail.SetExternalButtons(Array.Empty<ExternalToolbarButton>(), _ => { });
        _shown = null;
    }

    /// <summary>
    /// Plan 1626: where the editor's craft comes from (a version that changes with it, and the craft), or null outside the editor. A changed craft is given
    /// to the provider at most every <see cref="CraftSupplySeconds"/> (a part dragged changes the draft every frame).
    /// </summary>
    public (Func<long> Version, Func<ExternalEditorCraft?> Build)? CraftSource { get; set; }

    /// <summary>Plan 1626: the shortest time between two craft rebuilds in the provider [H: twice a second is quick enough for a mod's readouts].</summary>
    public const double CraftSupplySeconds = 0.5;

    private long? _craftVersion;
    private double _sinceCraft = double.PositiveInfinity;

    /// <summary>How many times the craft was given to the provider (for the harness).</summary>
    public int CraftSupplies { get; private set; }

    private void SupplyCraft(IExternalModuleProvider provider, double delta)
    {
        _sinceCraft += delta;
        if (CraftSource is not { } source || _sinceCraft < CraftSupplySeconds)
            return;
        var version = source.Version();
        if (version == _craftVersion)
            return;
        _craftVersion = version;
        _sinceCraft = 0;
        CraftSupplies++;
        try
        {
            ExternalEditorCraft? built;
            using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("mod.build-craft"))
                built = source.Build();
            using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("mod.supply-editor-craft"))
                provider.SupplyEditorCraft(built);
        }
        catch (Exception e)
        {
            GD.PushWarning("[modhost-native] editor craft: " + e.Message);
        }
    }

    /// <summary>
    /// Plan 1639: where the career comes from (null: no game). Given to the provider when the scene starts and then whenever it changes (checked every
    /// <see cref="CareerCheckSeconds"/>), so a contract pack's tiers unlock as the game reaches them.
    /// </summary>
    public Func<ExternalCareer?>? CareerSource { get; set; }

    /// <summary>Plan 1639: the seconds between two looks at the career and at the mods' offered contracts.</summary>
    public const double CareerCheckSeconds = 0.5;

    private long? _careerSignature;
    private double _sinceCareer = double.PositiveInfinity;

    /// <summary>How many times the career was given to the provider (for the harness).</summary>
    public int CareerSupplies { get; private set; }

    private void SupplyCareer(IExternalModuleProvider provider, double delta, bool force = false)
    {
        _sinceCareer += delta;
        if (!force && _sinceCareer < CareerCheckSeconds)
            return;
        _sinceCareer = 0;
        try
        {
            if (CareerSource?.Invoke() is { } career && (force || career.Signature() != _careerSignature))
            {
                _careerSignature = career.Signature();
                CareerSupplies++;
                provider.SupplyCareer(career);
            }
        }
        catch (Exception e)
        {
            GD.PushWarning("[modhost-native] career: " + e.Message);
        }
    }

    public override void _Process(double delta)
    {
        if (!_active || ExternalModules.Provider is not { } provider)
            return;
        using var whole = Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ext.scene-host"); // plan 2076: the layer's own per-frame work
        using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ext.supply-craft"))
            SupplyCraft(provider, delta); // plan 1626
        using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ext.supply-career"))
            SupplyCareer(provider, delta); // plan 1639
        if (StockClockButton is not null)
            StockClockButton.Visible = !provider.StockClockDisabled; // plan 1642
        _sinceStep += delta;
        if (_sinceStep >= StepSeconds)
        {
            using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ext.scene-step"))
                provider.SceneStep(Math.Min(_sinceStep, 0.1));
            _sinceStep = 0;
        }
        if (_ownsRail)
        {
            using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ext.fit-rail"))
                FitOwnRail();
        }
        using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ext.refresh"))
            Refresh(provider);
        using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ext.rail-rects"))
            _rail.ReportExternalRects(); // plan 2033: where the rail draws each mod button (a mod anchors its window to it)
    }

    /// <summary>
    /// Plan 2015: the layer's own rail fits the window under its top (it wraps or shrinks when the window is short, as the flight's rail does). A
    /// shared rail is fitted by the scene that owns it.
    /// </summary>
    private void FitOwnRail()
    {
        if (RailPlacement is { } place)
        {
            place(_rail);
            return;
        }
        var top = UiTheme.Px(UiTheme.WindowTopInset + 8f);
        _rail.FitTo((float)Math.Max(0.0, Size.Y - top - UiTheme.Px(UiTheme.Margin)));
        // The top right, 12 px in from the edge (the rail's width is known only after the fit).
        _rail.Position = new Vector2((float)(Size.X - _rail.Size.X) - UiTheme.Px(12f), top);
    }

    /// <summary>Plan 2015: the mods' toolbar buttons go into the rail (its layout and tile style), in the provider's order.</summary>
    private void Refresh(IExternalModuleProvider provider)
    {
        var now = provider.ToolbarButtons();
        if (ReferenceEquals(now, _shown))
            return;
        _shown = now;
        _rail.SetExternalButtons(now, key => ExternalModules.Provider?.ToolbarPress(key), (key, over) => ExternalModules.Provider?.ToolbarHover(key, over));
    }
}
