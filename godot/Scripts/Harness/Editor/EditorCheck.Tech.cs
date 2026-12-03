// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>tech</c> scenario (plan 407, career step 07): the tech tree and part research through the player's input. A sandbox game first (the research building shows a notice and no tree, the editor's grid
/// lists every part and has no lock toggle, no part is gated). Then the same game as a science game: the research building opens the tree window, which must hold the file's 63 nodes less the two empty ones it hides, with their icons drawn
/// (a fit view paints every tile) and the start node researched; a click on a tile selects it and the side panel fills with its title, cost and parts (with pictures); Research with no points does nothing and
/// says so; with the cost in hand it researches the node, spends the points and the header follows; the wheel zooms and a drag pans. In the assembly building only the researched parts are listed (the shared
/// rule), the toggle adds the locked ones greyed with a lock and a click on one picks nothing; a loaded stock craft is flagged, Launch refuses it with the parts named, and so does the craft picker's launch;
/// researching everything lets the same craft launch. Pictures <c>tech-*.png</c>. Arguments as for <c>editor</c>. Writes <c>harness-tech.json</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The tech tree and part research scenario (plan 407, <c>EditorCheck.Tech.cs</c>).</summary>
    public const string TechScenario = "tech";

    private bool _techMode;

    /// <summary>Plan 1393: true when the loaded tree is the stock file (63 nodes), so the stock counts apply; a tree mod brings its own.</summary>
    private bool _techStock = true;

    private DemoFreePlaySession TechSession => Flight!.Session!;

    private TechTreeWindow? TechWindow => Flight?.Hub?.View.TechTree;

    /// <summary>
    /// Plan 1892: closes the mod popups that cover the research tree (Kerbal Changelog's update notice, Kopernicus's load warning) through their own OK
    /// button, so the tree's clicks reach the tree. Every window the layer draws is logged with its owner and buttons, so a run shows what it matched.
    /// Returns how many were closed.
    /// </summary>
    private static int CloseModPopups()
    {
        var provider = NativeProvider;
        if (provider is null)
            return 0;
        var closed = 0;
        for (var round = 0; round < 6; round++)
        {
            var windows = provider.GuiWindows().ToList();
            foreach (var w in windows)
                GD.Print($"[Periapsis.Godot] harness popup check: window owner={w.Owner} title={w.Title} buttons={string.Join("|", w.Elements.Where(e => e.Kind == ExternalGuiKind.Button).Select(e => e.Text))}");
            var popup = windows.FirstOrDefault(IsModPopup);
            var button = popup?.Elements.FirstOrDefault(e => e.Kind == ExternalGuiKind.Button && (e.Text == "OK" || e.Text == "Close" || e.Text.StartsWith("Cancel", StringComparison.Ordinal)));
            if (button is null)
                break;
            GD.Print($"[Periapsis.Godot] harness closes the mod popup '{popup!.Title}' of {popup.Owner}");
            provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, button.Key));
            closed++;
        }
        return closed;
    }

    /// <summary>Plan 1892: a mod's notice that is not a working window: the changelog's, or the planet pack's load failure.</summary>
    private static bool IsModPopup(ExternalGuiWindow window) =>
        window.Owner.Contains("Changelog", StringComparison.OrdinalIgnoreCase) || window.Owner.Contains("Kopernicus", StringComparison.OrdinalIgnoreCase)
        || window.Title.Contains("Changelog", StringComparison.OrdinalIgnoreCase) || window.Title.Contains("Kopernicus", StringComparison.OrdinalIgnoreCase);

    private int ListedInGrid()
    {
        var total = 0;
        foreach (var category in Editor.Catalogue.Categories)
        {
            Editor.Catalogue.SelectCategory(category);
            total += Editor.Catalogue.ListedPartNames.Count;
        }
        return total;
    }

    /// <summary>
    /// Plan 1488: a zoom sweep about one tile. At each zoom the screen is read: the "ink" of the tile's top border (the border's pixels, in whole-pixel equivalents) must be the same at every zoom
    /// (a constant, snapped width: it varied with the zoom before, which made the lines shimmer), and every title keeps the lines it had at the first zoom (the labels flickered between one and two lines).
    /// </summary>
    private void AddTechZoomSweep()
    {
        var zooms = new[] { 0.7, 0.8, 0.9, 1.0, 1.1, 1.25, 1.4, 1.6, 1.9 };
        var k = 0;
        var phase = 0;
        var ink = new List<double>();
        var lineCounts = new List<int[]>();
        Add(() =>
        {
            var w = TechWindow!;
            var c = w.Canvas;
            if (k >= zooms.Length)
            {
                _report["zoomSweepInk"] = ink.ToArray();
                _report["zoomSweepTitleLines"] = lineCounts.Select(l => string.Join(",", l)).ToArray();
                if (ink.Count > 0)
                    Check(ink.Max() - ink.Min() < 0.5, $"the border's width on screen must not change with the zoom: ink {string.Join(", ", ink.Select(v => v.ToString("0.00")))}");
                Check(lineCounts.Count > 0 && lineCounts.All(l => l.SequenceEqual(lineCounts[0])), "every title must keep its number of lines at every zoom");
                return true;
            }
            var id = "basicRocketry";
            if (phase == 0)
            {
                var centre = c.TileCentre(id) ?? c.Size * 0.5f;
                c.ZoomAt(centre, zooms[k] / c.ZoomTarget);
                phase = 1;
                return false;
            }
            if (phase < 4)
            {
                phase++;
                return false;
            }
            phase = 0;
            lineCounts.Add(c.Model.Nodes.Select(n => c.TitleLines(n.Title).Length).ToArray());
            if (c.TileRect(id) is { } tile && tile.Size.X > 60)
            {
                var image = c.GetViewport().GetTexture().GetImage();
                var x = (int)Math.Round(c.GlobalPosition.X + tile.Position.X + tile.Size.X * 0.5f + 7f);
                var y0 = (int)Math.Round(c.GlobalPosition.Y + tile.Position.Y);
                if (x >= 0 && x < image.GetWidth() && y0 - 6 >= 0 && y0 + 6 < image.GetHeight())
                {
                    double Lum(int y) => image.GetPixel(x, y).Luminance;
                    var outside = Lum(y0 - 6);
                    var peak = 0.0;
                    for (var y = y0 - 4; y <= y0 + 4; y++)
                        peak = Math.Max(peak, Lum(y));
                    double sum = 0;
                    for (var y = y0 - 4; y <= y0 + 4; y++)
                        sum += Math.Max(0.0, Lum(y) - outside);
                    ink.Add(peak - outside > 0.05 ? Math.Round(sum / (peak - outside), 3) : double.NaN);
                }
            }
            k++;
            return false;
        });
    }

    private void AddTechScript()
    {
        // 1. Sandbox: everything is available and the tree is hidden.
        Do(() =>
        {
            var s = TechSession;
            Check(s.GameMode == "Sandbox", "the harness game starts as a sandbox game");
            Check(!s.PartAvailability.Gated && !s.TechEnabled, "sandbox gates no part and uses no tree");
            Check(s.TechTree is { All.Count: > 0 }, $"the session has loaded the tree's nodes ({s.TechTree?.All.Count}; the stock file has 63, a tree mod has its own)");
            _techStock = s.TechTree?.All.Count == 63;
            Check(s.BuildTechTree() is { Enabled: false }, "sandbox: the tree model is disabled");
            Flight!.ClickFacility("ResearchAndDevelopment");
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => Check(TechWindow is null || !TechWindow.Visible, "sandbox: the research building opens no tree"));
        OpenAndWait(CraftFacility.Vab);
        Do(() =>
        {
            Check(Editor.Catalogue.ShowLockedButton is { Visible: false }, "sandbox: the editor has no 'show locked' toggle");
            var listed = ListedInGrid();
            _report["sandboxGridParts"] = listed;
            Check(listed == Editor.PartCatalogue.ListedParts.Count, $"sandbox: the grid lists every part ({listed} of {Editor.PartCatalogue.ListedParts.Count})");
            Check(Editor.LockedPartsInDraft().Count == 0, "sandbox: no part of a draft is locked");
            Flight!.CloseEditor();
        });

        // 2. The same game as a science game: the research building is the tree.
        Do(() =>
        {
            var s = TechSession;
            s.GameMode = "Science";
            Check(s.Tech.Nodes.SequenceEqual(new[] { "start" }), "a new science game starts with the start node researched and nothing else");
            Check(s.TechEnabled && s.PartAvailability.Gated, "science gates parts through the tree");
            CloseModPopups(); // plan 1892: a mod's popup covers the tree and takes its clicks
            Flight!.ClickFacility("ResearchAndDevelopment");
        });
        Add(() => TechWindow is { Visible: true } && TechWindow.Canvas.Model.Nodes.Count > 0 && _stepSeconds > 0.8);
        Do(() =>
        {
            var w = TechWindow!;
            var model = w.Canvas.Model;
            _report["treeHeader"] = w.HeaderText;
            var nodeCount = model.Nodes.Count;
            _techStock = nodeCount == 61;
            _report["treeNodes"] = nodeCount;
            _report["treeEdges"] = model.Edges.Count;
            Check(!_techStock || (nodeCount == 61 && model.Edges.Count == 79), $"the tree window holds 61 nodes and 79 links on the stock tree (the file has 63 and 81; two nodes that unlock no part are hidden), got {nodeCount} and {model.Edges.Count}");
            Check(nodeCount > 0, "the tree window holds nodes");
            Check(model.ResearchedCount == 1 && model.Find("start")!.Status == TechNodeStatus.Researched, "only the start node is researched");
            Check(model.Find("basicRocketry")!.Status == TechNodeStatus.Researchable && model.Find("heavyRocketry")!.Status == TechNodeStatus.Locked, "a child of start is researchable and a deep node is locked");
            Check(w.HeaderText.Contains($"1 of {nodeCount}"), "the headline counts the researched nodes: " + w.HeaderText);
            var view = w.GetViewportRect().Size;
            Check(w.GlobalPosition.X >= 0 && w.GlobalPosition.Y >= 0 && w.GlobalPosition.X + w.Size.X <= view.X + 1 && w.GlobalPosition.Y + w.Size.Y <= view.Y + 1, $"the window is on screen: {w.GlobalPosition} {w.Size} in {view}");
            Check(w.Canvas.Size.X > 400 && w.Canvas.Size.Y > 250, $"the canvas has room: {w.Canvas.Size}");
            // Plan 412: the window fills the screen inside its margin, and the tree opens zoomed to fit (every tile painted at once).
            var margin = UiTheme.Px(TechTreeWindow.ScreenMargin);
            Check(Math.Abs(w.Size.X - (view.X - 2f * margin - w.RightReserve)) < 2f && Math.Abs(w.Size.Y - (view.Y - UiTheme.Px(UiTheme.WindowTopInset) - margin)) < 2f, $"the tree window fills the screen less the margin and the career bar's strip on top: {w.Size} in {view}");
            Check((w.Canvas.DrawnTiles == nodeCount || w.Canvas.Zoom >= TechTreeCanvas.ReadableZoom - 1e-3f) && w.Canvas.DrawnEdges > 0, $"the tree opens zoomed to fit: {w.Canvas.DrawnTiles} tiles and {w.Canvas.DrawnEdges} links painted");
            _report["openZoom"] = w.Canvas.Zoom;
            _report["indexCells"] = new[] { w.Canvas.IndexCells.NodeCells, w.Canvas.IndexCells.EdgeCells };
            _report["windowSize"] = new[] { w.Size.X, w.Size.Y };
            _report["canvasSize"] = new[] { w.Canvas.Size.X, w.Canvas.Size.Y };
            Shot("tech-tree-start.png");
            w.Canvas.FitAll();
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var w = TechWindow!;
            // The fit view paints every tile, so every icon has been asked for.
            _report["tilesDrawnInFit"] = w.Canvas.DrawnTiles;
            Check(w.Canvas.DrawnTiles == w.Canvas.Model.Nodes.Count, $"the fit view paints all {w.Canvas.Model.Nodes.Count} tiles, painted {w.Canvas.DrawnTiles}");
            var icons = Flight!.TechIconsInUse;
            _report["iconsFound"] = icons?.Found;
            _report["iconsMissing"] = icons?.Missing;
            Check(icons is { Found: > 0 }, "the node icons load from the install's textures");
            Check(icons is { Missing: 0 }, $"every node icon is found in the install, {icons?.Missing} missing");
            Shot("tech-tree-fit.png");
            // Zoomed far in, tiles outside the view are not painted.
            w.Canvas.ZoomAt(w.Canvas.Size * 0.5f, 6f);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var w = TechWindow!;
            _report["tilesDrawnZoomedIn"] = w.Canvas.DrawnTiles;
            Check(w.Canvas.Zoom > 1.5f && w.Canvas.DrawnTiles < w.Canvas.Model.Nodes.Count, $"zoomed in (x{w.Canvas.Zoom}), only the tiles in view are painted ({w.Canvas.DrawnTiles})");
            w.Canvas.ShowStart();
        });
        Add(() => _stepSeconds > 0.3);
        AddTechZoomSweep();
        // Plan 553: a hard flick carries the view only a short way, inside the limits, and it stops within half a second.
        Do(() =>
        {
            var c = TechWindow!.Canvas;
            var before = c.Pan;
            c.Fling(new Vector2(-30000, 0));
            _report["flingStartPan"] = new[] { before.X, before.Y };
        });
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            var c = TechWindow!.Canvas;
            var p = c.Pan;
            _report["flingEndPan"] = new[] { p.X, p.Y };
            Check(!c.Animating, "the glide has stopped within 0.5 s of a hard flick");
            Check(p.X > -TechTreeCanvas.FlingMaxSpeed * TechTreeCanvas.FlingSeconds - 200, $"a hard flick moved the view only a short way: pan x {p.X}");
            c.Fling(new Vector2(-300, 0));
            Check(!c.Animating, "a slow release does not glide");
            for (var i = 0; i < 20; i++)
                c.Fling(new Vector2(-30000, 0));
            c.PanBy(new Vector2(-100000, 0));
            // Plan 1892: the limit is the tree's own extent at this zoom (TechTreeCanvas.ClampPan), not a multiple of the view's width: a huge pan stops there.
            var atLimit = c.Pan.X;
            c.PanBy(new Vector2(-100000, 0));
            Check(Math.Abs(c.Pan.X - atLimit) < 0.5 && atLimit < 0 && c.Pan.X < c.Size.X, $"pan stops at the tree's limit after repeated flings and a huge pan: {atLimit} then {c.Pan.X}");
            c.ShowStart();
        });
        Add(() => _stepSeconds > 0.3);

        // 3. A click on a tile selects it.
        Do(() => CloseModPopups()); // plan 1892: a popup the mods raised after the tree opened
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var w = TechWindow!;
            var at = w.Canvas.GlobalPosition + w.Canvas.TileCentre("basicRocketry")!.Value;
            _report["clickAt"] = new[] { at.X, at.Y };
            FlowCheckInput.Click(View, at);
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var w = TechWindow!;
            Check(w.SelectedId == "basicRocketry", $"a click on the Basic Rocketry tile selects it, selected {w.SelectedId}");
            var panel = w.PanelText;
            _report["panel"] = new[] { panel.Title, panel.Status };
            Check(panel.Title == "Basic Rocketry", "the panel shows the title: " + panel.Title);
            Check(panel.Status.Contains("Costs 5") && panel.Status.Contains("not enough"), "the panel shows the cost and that there is not enough science: " + panel.Status);
            Check(w.ResearchButton.Disabled, "Research is disabled without the science");
            var expected = TechSession.TechParts!.ListedParts.Count(p => p.TechRequired == "basicRocketry");
            _report["basicRocketryParts"] = expected;
            Check(expected > 0 && w.PartRows.Count == expected, $"the panel lists the node's {expected} parts, listed {w.PartRows.Count}");
        });
        Add(() => TechWindow!.PartPicturesShown == TechWindow.PartRows.Count || (_stepSeconds > 120 && FailOnce("the part pictures did not render in 120 s")));
        Do(() =>
        {
            Shot("tech-node-details.png");
            // Research without points: nothing happens, with the reason.
            var w = TechWindow!;
            var result = w.ResearchSelected();
            Check(result == ResearchResult.NotEnoughScience && !TechSession.Tech.Has("basicRocketry"), $"research with no science does nothing, got {result}");
            Check(w.PanelText.Feedback.Contains("Not enough"), "the panel says why: " + w.PanelText.Feedback);
            // The cost in hand: the button is live.
            TechSession.AddSciencePoints(5);
            w.Refresh();
            Check(!w.ResearchButton.Disabled, "with the cost in hand Research is enabled");
            FlowCheckInput.Click(View, w.ResearchButton.GetGlobalRect().GetCenter());
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var w = TechWindow!;
            Check(TechSession.Tech.Has("basicRocketry"), "a click on Research buys the node");
            Check(Math.Abs(TechSession.ScienceBalance) < 1e-9, $"the cost was spent exactly, balance {TechSession.ScienceBalance}");
            Check(w.HeaderText.Contains($"2 of {w.Canvas.Model.Nodes.Count}"), "the headline follows: " + w.HeaderText);
            Check(w.Canvas.Model.Find("basicRocketry")!.Status == TechNodeStatus.Researched && w.Canvas.Model.Find("generalRocketry")!.Status == TechNodeStatus.Researchable, "the node is researched and its child opens");
            Check(w.ResearchButton.Disabled && w.ResearchButton.Text == "Researched", "the button reads Researched and is off");
            Check(TechStore.FilePath is { } path && File.Exists(path) && File.ReadAllText(path).Contains("basicRocketry"), "tech.cfg in the game's folder holds the research");
            Shot("tech-researched.png");
            // The wheel zooms around the pointer and a drag pans (real events).
            var centre = w.Canvas.GlobalPosition + w.Canvas.Size * 0.5f;
            _report["zoomBefore"] = w.Canvas.Zoom;
            Input.ParseInputEvent(new InputEventMouseMotion { Position = centre, GlobalPosition = centre });
            Input.ParseInputEvent(new InputEventMouseButton { Position = centre, GlobalPosition = centre, ButtonIndex = MouseButton.WheelUp, Pressed = true });
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var w = TechWindow!;
            Check(w.Canvas.Zoom > TechTreeCanvas.StartZoom, $"the wheel zooms in, zoom now {w.Canvas.Zoom}");
            _report["zoomAfter"] = w.Canvas.Zoom;
            // Plan 412: the search lights the matching nodes, dims the rest and steps through them.
            w.SearchBox.Text = "rocketry";
            w.SearchBox.EmitSignal(LineEdit.SignalName.TextChanged, "rocketry");
            Check(w.SearchMatches.Count >= 3 && w.Canvas.Matches is { Count: >= 3 }, $"a search for 'rocketry' finds the rocketry nodes: {w.SearchMatches.Count}");
            Check(w.SelectedId == w.SearchMatches[0], "the first match is selected");
            w.SearchBox.EmitSignal(LineEdit.SignalName.TextChanged, "flea");
            _report["fleaMatches"] = w.SearchMatches.ToArray();
            Check(w.SearchMatches.Count >= 1 && w.SearchMatches.Contains("start"), "a part name (the Flea booster, a start-node part) finds the node that unlocks it: " + string.Join(",", w.SearchMatches));
            Check(w.Canvas.Zoom > 0 && w.Canvas.ZoomTarget >= 0.8f, "the search zooms in to read the match");
            w.SearchBox.EmitSignal(LineEdit.SignalName.TextChanged, "zzzzz");
            Check(w.SearchMatches.Count == 0 && w.SearchCountText == "no match", "no match says so");
            w.SearchBox.EmitSignal(LineEdit.SignalName.TextChanged, "");
            Check(w.Canvas.Matches is null, "an empty search ends the highlight");
            TechWindow!.Toggle(false);
        });

        // 4. The editor lists what is researched.
        OpenAndWait(CraftFacility.Vab);
        Do(() =>
        {
            var s = TechSession;
            var catalogue = Editor.Catalogue;
            Check(catalogue.ShowLockedButton is { Visible: true }, "science: the editor has the 'show locked' toggle");
            var available = Editor.PartCatalogue.ListedParts.Count(s.PartAvailability.IsAvailable);
            var listed = ListedInGrid();
            _report["scienceGridParts"] = listed;
            _report["scienceAvailableParts"] = available;
            Check(listed == available && available < Editor.PartCatalogue.ListedParts.Count, $"the grid lists the {available} researched parts of {Editor.PartCatalogue.ListedParts.Count}, listed {listed}");
            Check(catalogue.LockedPartNames.Count == 0, "no locked tile is shown by default");
            catalogue.SelectCategory(catalogue.Categories.First(c => PartCatalogueQuery.GroupByCategory(Editor.PartCatalogue.ListedParts.Where(s.PartAvailability.IsAvailable), p => p.Name).ContainsKey(c) && c != "Other"));
        });
        Add(() => _stepSeconds > 1.5);
        Do(() =>
        {
            Shot("tech-editor-available.png");
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var catalogue = Editor.Catalogue;
            catalogue.SetShowLocked(true);
            var withLocked = ListedInGrid();
            Check(withLocked == Editor.PartCatalogue.ListedParts.Count, $"with the toggle on the grid lists every part, listed {withLocked}");
            // Pick a category that holds both, to see the greyed tiles beside the live ones.
            var mixed = catalogue.Categories.First(c => { catalogue.SelectCategory(c); return catalogue.LockedPartNames.Count > 0 && catalogue.ListedPartNames.Count > catalogue.LockedPartNames.Count; });
            catalogue.SelectCategory(mixed);
            _report["mixedCategory"] = mixed;
            _report["lockedInMixed"] = catalogue.LockedPartNames.Count;
            var tile = catalogue.ButtonFor(catalogue.LockedPartNames.First())!;
            Check(tile.TooltipText.Contains("Research"), "a locked tile's tooltip says what unlocks it: " + tile.TooltipText);
            Check(tile.FindChild("Lock", true, false) is not null, "a locked tile carries a lock");
        });
        Add(() => _stepSeconds > 1.5);
        Do(() =>
        {
            Shot("tech-editor-locked.png");
            var tile = Editor.Catalogue.ButtonFor(Editor.Catalogue.LockedPartNames.First())!;
            FlowCheckInput.Click(View, tile.GetGlobalRect().GetCenter());
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(!Editor.Placement.Placing && Editor.Draft.Entries.Count == 0, "a click on a locked tile picks nothing");
            Editor.Catalogue.SetShowLocked(false);
        });

        // 5. A craft with locked parts is flagged and does not launch.
        Do(() =>
        {
            var path = Path.Combine(_installPath, "Ships", "VAB", "Kerbal X.craft");
            Check(Editor.LoadFile(path), "the stock craft loads into the editor");
            var locked = Editor.LockedPartsInDraft();
            _report["lockedInStockCraft"] = locked.Count;
            Check(locked.Count > 0, "the stock craft holds parts the new game has not unlocked");
            var refusal = Editor.LaunchRefusal();
            _report["refusal"] = refusal;
            Check(refusal is not null && refusal.StartsWith("Cannot launch:") && locked.All(p => refusal.Contains(Editor.DisplayName(p))), "the refusal names every locked part");
            Check(Editor.Launch() is null, "Launch refuses a craft with locked parts");
            Shot("tech-editor-refused.png");
            Flight!.CloseEditor();
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            // The hub's craft picker refuses it too: the world stays empty and the message log says why.
            var path = Path.Combine(_installPath, "Ships", "VAB", "Kerbal X.craft");
            Flight!.LaunchCraft(new CraftListEntry("Kerbal X", path, CraftSource.Install, CraftFacility.Vab, DateTime.UtcNow), SpawnSite.Pad);
            Check(TechSession.VesselCount == 0 && Flight.HubActive, "the craft picker's launch is refused: no vessel, still at the space centre");
            Check(TechSession.Messages.NewestFirst().Any(m => m.Title.StartsWith("Launch refused")), "the message log says the launch was refused");
        });
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            var path = Path.Combine(_installPath, "Ships", "VAB", "Kerbal X.craft");
            Shot("tech-launch-refused.png");
            // Everything researched: the same craft is let through.
            TechSession.UnlockAllTech();
            Check(TechSession.LaunchRefusalForCraftFile(path, TechSession.TechParts!) is null, "with every node researched the refusal is gone");
        });
        OpenAndWait(CraftFacility.Vab);
        Do(() =>
        {
            Check(Editor.LockedPartsInDraft().Count == 0 && Editor.LaunchRefusal() is null, "with every node researched no part of the draft is locked");
            var shownNow = Editor.Catalogue.ListedPartNames.Count;
            var all = ListedInGrid();
            // Every part but the ones no node unlocks (the tree's Unresearcheable marker: the two space-rock bodies).
            var researchable = Editor.PartCatalogue.ListedParts.Count(p => p.TechRequired != Periapsis.Data.Science.TechTreeCatalogue.Unresearchable);
            _report["gridPartsAllResearched"] = all;
            _report["unresearchableParts"] = Editor.PartCatalogue.ListedParts.Count - researchable;
            // The two space-rock bodies have category none, so the catalogue does not list them at all (HiddenFromCatalogue): every listed part is researchable and the grid shows each.
            var unlisted = Editor.PartCatalogue.Parts.Count(p => p.TechRequired == Periapsis.Data.Science.TechTreeCatalogue.Unresearchable);
            _report["unresearchablePartsUnlisted"] = unlisted;
            Check(shownNow > 0 && all == researchable && unlisted > 0, $"and the grid lists every part a node unlocks: {shownNow} in the category shown, {all} of {researchable} over all ({unlisted} unresearchable parts, none listed)");
            Check(Editor.Launch() is not null, "and the craft launches");
            _report["techState"] = TechSession.Tech.Nodes.Count;
        });
    }
}
