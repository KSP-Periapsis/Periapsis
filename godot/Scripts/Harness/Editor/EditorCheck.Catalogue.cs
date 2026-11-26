// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-catalogue</c> scenario (plan 317): the assembly building's part catalogue as a grid. For every category the icon bar offers: its icon is clicked (a real mouse event), the grid
/// must show that category with as many tiles as <see cref="PartCatalogueQuery"/> lists, and every tile must get a rendered preview that is not a uniform colour (coverage and distinct colours),
/// within a time limit. Then a tile is clicked and the part must be in hand, and a search must list what the shared filter lists with pictures. Frame times are recorded while pictures generate
/// (mean, 95th percentile, maximum, and the longest stage set-up of the renderer). Arguments as for <c>editor</c>. Writes <c>harness-editor-catalogue.json</c>, <c>editor-catalogue-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The part catalogue grid scenario (plan 317, <c>EditorCheck.Catalogue.cs</c>).</summary>
    public const string CatalogueScenario = "editor-catalogue";

    private const double PreviewTimeoutSeconds = 90.0;

    private bool _catalogueMode;
    private Func<IReadOnlySet<string>?>? _iconRowHidden;
    private readonly List<double> _generatingFrames = new();
    private readonly List<double> _idleFrames = new();
    private readonly Dictionary<string, object?> _categoryReport = new();

    private void CatalogueFrame(double delta)
    {
        if (_catalogueMode && Flight?.ActiveEditor is { } ed)
            (ed.Previews.Pending > 0 ? _generatingFrames : _idleFrames).Add(delta * 1000.0);
    }

    private void AddCatalogueScript()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() =>
        {
            Editor.Previews.ResetStats();
            var categories = Editor.Catalogue.Categories;
            Check(categories.SequenceEqual(PartCatalogueQuery.CategoriesWithParts(Editor.PartCatalogue.ListedParts)), "the icon bar must offer the categories that have parts, in the shared order");
            _report["categories"] = categories.ToArray();
            _report["columns"] = Editor.Catalogue.TileColumns;
            _report["categoriesWithInstallGlyph"] = categories.Count(c => Editor.Catalogue.CategoryHasGlyph(c));
            _report["perCategory"] = _categoryReport;
            Shot("editor-catalogue-first.png");
        });
        // Plan 1479: the sort row is icons (direction arrow, hidden-parts eye with tooltips) and a wing's hover card lists its lift number.
        Do(() =>
        {
            var catalogue = Editor.Catalogue;
            var direction = catalogue.FindChild("SortDirection", true, false) as Button;
            Check(direction is { Text: "" } && !string.IsNullOrEmpty(direction.TooltipText) && direction.GetNodeOrNull<Control>("Glyph") is not null, "the sort direction is an icon button with a tooltip and no text");
            var eye = catalogue.FindChild("ShowHidden", true, false) as Button;
            Check(eye is { Text: "" } && !string.IsNullOrEmpty(eye.TooltipText), "the show-hidden toggle is an icon button with a tooltip and no text");
            if (eye is not null && direction is not null)
                Check(eye.GetParent() == direction.GetParent(), "the show-hidden toggle sits in the sort row, not on a row of its own");
            var wing = Editor.PartCatalogue.ListedParts.FirstOrDefault(p => p.SourceNode.Nodes.Any(n => n.Name == "MODULE" && n.GetValues("name").Contains("ModuleLiftingSurface")));
            Check(wing is not null, "the install lists a wing");
            if (wing is not null)
            {
                var card = PartInfoLines.Card(wing, wing.Name);
                Check(card.Rows.Any(r => r.Label == Txt.Get("#PERI_pi_wing_area")), "a wing's info card lists its relative wing area");
                _report["wingCard"] = card.Rows.Select(r => r.Label + " " + r.Value).ToArray();
                var layer = new CanvasLayer { Layer = 150, Name = "WingCardShot" };
                var holder = new Control { Position = new Vector2(420, 120) };
                holder.AddChild(Periapsis.GodotHead.Ui.PartInfoCardView.Build(card));
                layer.AddChild(holder);
                _flow.AddChild(layer);
            }
        });
        Do(() =>
        {
            var catalogue = Editor.Catalogue;
            catalogue.SelectCategory("Aero");
            _iconRowHidden = catalogue.HiddenParts;
            var victim = catalogue.ListedPartNames[0];
            catalogue.HiddenParts = () => new HashSet<string>(StringComparer.Ordinal) { victim };
            catalogue.RefreshAvailability();
            catalogue.SetShowHidden(true);
        });
        Do(() =>
        {
            Shot("editor-catalogue-icons.png");
            _flow.GetNodeOrNull("WingCardShot")?.QueueFree();
            Editor.Catalogue.SetShowHidden(false);
            Editor.Catalogue.HiddenParts = _iconRowHidden;
            Editor.Catalogue.RefreshAvailability();
        });
        // Plan 1452: a game's hidden-parts list keeps a part out of the grid; "Show hidden parts" lists it again, dimmed; a right click asks to hide or show it.
        Do(() =>
        {
            var catalogue = Editor.Catalogue;
            catalogue.SelectCategory("FuelTank");
            var before = catalogue.ListedPartNames.ToList();
            var victim = before[0];
            var previous = catalogue.HiddenParts;
            var hidden = new HashSet<string>(StringComparer.Ordinal) { victim };
            catalogue.HiddenParts = () => hidden;
            catalogue.RefreshAvailability();
            Check(!catalogue.ListedPartNames.Contains(victim) && catalogue.ListedPartNames.Count == before.Count - 1, $"a hidden part is not listed: {catalogue.ListedPartNames.Count} of {before.Count} left");
            Check(catalogue.ShowHiddenButton is { Visible: true }, "the 'show hidden parts' toggle is visible while a part is hidden");
            catalogue.SetShowHidden(true);
            Check(catalogue.ListedPartNames.Contains(victim) && catalogue.HiddenTilesShown.SequenceEqual(new[] { victim }), "with the toggle on the hidden part is listed, dimmed");
            catalogue.SetShowHidden(false);
            (string Name, bool Hide)? asked = null;
            void OnAsk(PartDefinition p, bool h) => asked = (p.Name, h);
            catalogue.HideRequested += OnAsk;
            catalogue.ToggleHidden(Editor.PartCatalogue.ListedParts.First(p => p.Name == victim));
            Check(asked == (victim, false), "a right click on a hidden part asks to show it");
            catalogue.HiddenParts = () => new HashSet<string>(StringComparer.Ordinal);
            catalogue.ToggleHidden(Editor.PartCatalogue.ListedParts.First(p => p.Name == victim));
            Check(asked == (victim, true), "a right click on a shown part asks to hide it");
            catalogue.RefreshAvailability();
            asked = null;
            catalogue.ButtonFor(victim)!.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true });
            Check(asked == (victim, true), "a real right-click event on the tile asks to hide the part");
            catalogue.HideRequested -= OnAsk;
            catalogue.HiddenParts = previous;
            catalogue.RefreshAvailability();
            // The editor of this run is the hub's: the real right click went through its handler into the game's hidden-parts.txt.
            var persisted = previous?.Invoke()?.Contains(victim) == true;
            _report["hiddenPartsPersisted"] = persisted;
            if (persisted)
            {
                Check(!catalogue.ListedPartNames.Contains(victim) && catalogue.ListedPartNames.Count == before.Count - 1, "the right click hid the part in the game's own list, so the grid dropped it");
                catalogue.SetShowHidden(true);
                catalogue.ToggleHidden(Editor.PartCatalogue.ListedParts.First(p => p.Name == victim));
                catalogue.SetShowHidden(false);
            }
            Check(catalogue.ListedPartNames.Count == before.Count, $"the list is whole again once nothing is hidden: {catalogue.ListedPartNames.Count} of {before.Count}");
            _report["hiddenPartsCheck"] = $"{victim}: {before.Count} listed, {before.Count - 1} with it hidden";
        });
        // Plan 412: the size chips. A click on a chip narrows the category to parts of that size, two chips show the union, a chip off restores it; they combine with the search.
        Do(() =>
        {
            var catalogue = Editor.Catalogue;
            catalogue.SelectCategory("FuelTank");
            var all = catalogue.ListedPartNames.Count;
            _report["chipIds"] = catalogue.SizeChips.Select(c => c.Id).ToArray();
            Check(catalogue.SizeChips.Count >= 9 && catalogue.SizeChips.Any(c => c.Id == "size1p5") && catalogue.SizeChips.Any(c => c.Id == "srf"), "the chip row lists the install's bulkhead profiles: " + string.Join(",", catalogue.SizeChips.Select(c => c.Id)));
            Check(catalogue.SizeDropdown is { } drop && drop.IsVisibleInTree() && drop.GetItemText(drop.Selected) == "All sizes", "the size dropdown is on screen showing All sizes");
            _report["fuelTanksAll"] = all;
            catalogue.SetSizeSelected("size1", true);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var catalogue = Editor.Catalogue;
            var one = catalogue.ListedPartNames.Count;
            Check(catalogue.SelectedSizes.Contains("size1"), "the click switches the 1.25 m chip on");
            var expected = Editor.PartCatalogue.ListedParts.Count(p => PartCatalogueQuery.CategoryOf(p) == "FuelTank" && PartSizeRules.ProfilesOf(p).Contains("size1"));
            Check(one == expected && one > 0 && one < (int)_report["fuelTanksAll"]!, $"the grid lists the {expected} 1.25 m fuel tanks, listed {one} of {_report["fuelTanksAll"]}");
            _report["fuelTanksSize1"] = one;
            Shot("editor-catalogue-size1.png");
            catalogue.SetSizeSelected("size2", true);
            var two = catalogue.ListedPartNames.Count;
            Check(catalogue.SelectedSizes.Count == 1 && catalogue.SelectedSizes.Contains("size2") && catalogue.SizeDropdown!.GetItemText(catalogue.SizeDropdown.Selected).Contains("2"), $"picking another size replaces the first and the dropdown names it: {two} parts");
            _report["fuelTanksSize1or2"] = two;
            catalogue.SetSearch("fl");
            var searched = catalogue.ListedPartNames.Count;
            Check(searched <= two, $"the search narrows what the chips left: {searched}");
            catalogue.SetSearch("");
            catalogue.ClearSizes();
            Check(catalogue.ListedPartNames.Count == (int)_report["fuelTanksAll"]! && catalogue.SelectedSizes.Count == 0, "all sizes restores the whole category");
        });
        // Plan 1230: the sort control. For every key the listed order must be monotonic in that key, and the direction toggle must reverse it exactly.
        Do(() =>
        {
            var catalogue = Editor.Catalogue;
            catalogue.SelectCategory("Structural");
            var byName = Editor.PartCatalogue.ListedParts.ToDictionary(p => p.Name, StringComparer.Ordinal);
            Check(catalogue.SortDropdown is { } sd && sd.IsVisibleInTree() && sd.ItemCount == 4, "the sort dropdown is on screen with four keys");
            var sortReport = new Dictionary<string, object?>();
            // Plan 2074: the engine keys are offered only where engines are listed (checked below in Engines).
            foreach (var key in Enum.GetValues<PartSortKey>().Where(k => !CataloguePanel.IsEngineSortKey(k)))
            {
                double Key(PartDefinition p) => key switch
                {
                    PartSortKey.Mass => p.MassTonnes ?? 0.0,
                    PartSortKey.Cost => p.Cost ?? 0.0,
                    PartSortKey.Size => PartSizeRules.SizeRank(p),
                    _ => 0.0,
                };
                catalogue.SetSort(key, false);
                var up = catalogue.ListedPartNames.ToList();
                catalogue.SetSort(key, true);
                var down = catalogue.ListedPartNames.ToList();
                var upParts = up.Select(n => byName[n]).ToList();
                bool Monotonic(IList<PartDefinition> l, int sign)
                {
                    for (var i = 1; i < l.Count; i++)
                        if (sign * (Key(l[i]) - Key(l[i - 1])) < 0.0)
                            return false;
                    return true;
                }
                var downParts = down.Select(n => byName[n]).ToList();
                if (key != PartSortKey.Name)
                    Check(up.Count > 1 && Monotonic(upParts, 1) && Monotonic(downParts, -1), $"sort by {key}: ascending and descending are monotonic over {up.Count} parts");
                Check(up.Count == down.Count && up.AsEnumerable().Reverse().SequenceEqual(down), $"sort by {key}: the toggle reverses the order exactly");
                sortReport[key.ToString()] = new { up.Count, first = up[0], last = up[^1] };
            }
            _report["sortChecks"] = sortReport;
            catalogue.SetSort(PartSortKey.Mass, true);
        });
        Add(() => _stepSeconds > 1.0);
        Do(() =>
        {
            Shot("editor-catalogue-sort.png");
            Editor.Catalogue.SetSort(PartSortKey.Name, false);
        });
        // Plan 2074: thrust and Isp are offered in Engines only; the listed order puts the engines with the value first, in order both ways, and the rest last.
        Do(() =>
        {
            var catalogue = Editor.Catalogue;
            var byName = Editor.PartCatalogue.ListedParts.ToDictionary(p => p.Name, StringComparer.Ordinal);
            catalogue.SelectCategory("Engine");
            Check(catalogue.SortDropdown is { } sd && sd.ItemCount == 6 && catalogue.SortKeys.Contains(PartSortKey.Thrust) && catalogue.SortKeys.Contains(PartSortKey.Isp),
                "in Engines the sort dropdown offers thrust and Isp as two more keys (six in all)");
            var engineReport = new Dictionary<string, object?>();
            foreach (var key in new[] { PartSortKey.Thrust, PartSortKey.Isp })
            {
                double? Value(PartDefinition p) => key == PartSortKey.Thrust ? PartInfoLines.EngineMaxThrustKn(p) : PartInfoLines.EngineVacuumIsp(p);
                bool Ordered(IList<PartDefinition> list, int sign)
                {
                    double? previous = null;
                    var seenWithout = false;
                    foreach (var part in list)
                    {
                        var value = Value(part);
                        if (value is null)
                        {
                            seenWithout = true;
                            continue;
                        }
                        if (seenWithout || (previous is { } p0 && sign * (value.Value - p0) < -1e-9))
                            return false;
                        previous = value;
                    }
                    return true;
                }
                catalogue.SetSort(key, false);
                var up = catalogue.ListedPartNames.Select(n => byName[n]).ToList();
                catalogue.SetSort(key, true);
                var down = catalogue.ListedPartNames.Select(n => byName[n]).ToList();
                Check(up.Count > 1 && Ordered(up, 1) && Ordered(down, -1) && up.Count == down.Count,
                    $"sort by {key} in Engines: the engines with the value run in order both ways, the rest last, over {up.Count} parts");
                engineReport[key.ToString()] = new { count = up.Count, valued = up.Count(p => Value(p) is not null), firstUp = up[0].Name, lastUp = up[^1].Name };
            }
            _report["engineSortChecks"] = engineReport;
            catalogue.SetSort(PartSortKey.Thrust, false);
        });
        Add(() => _stepSeconds > 1.0);
        Do(() =>
        {
            Shot("editor-catalogue-sort-thrust.png");
            Editor.Catalogue.SetSort(PartSortKey.Name, false);
        });
        // Each category through its icon.
        for (var index = 0; index < 20; index++)
        {
            var i = index;
            Do(() =>
            {
                if (i >= Editor.Catalogue.Categories.Count)
                    return;
                // Go to another category first when this is the one shown, so the click is a switch.
                var name = Editor.Catalogue.Categories[i];
                var other = Editor.Catalogue.Categories[(i + 1) % Editor.Catalogue.Categories.Count];
                if (Editor.Catalogue.Category == name && other != name)
                    Editor.Catalogue.SelectCategory(other);
                Editor.Catalogue.ScrollCategoryIntoView(name);
            });
            // The scroll takes effect on the next layout pass: click the button where it is after it, not where it was.
            Add(() => _stepSeconds > 0.2);
            Do(() =>
            {
                if (i >= Editor.Catalogue.Categories.Count)
                    return;
                var name = Editor.Catalogue.Categories[i];
                FlowCheckInput.Click(View, Editor.Catalogue.CategoryButton(name)!.GetGlobalRect().GetCenter());
            });
            Add(() =>
            {
                if (i >= Editor.Catalogue.Categories.Count)
                    return true;
                var name = Editor.Catalogue.Categories[i];
                if (Editor.Catalogue.Category != name)
                    return _stepSeconds > 2 && FailOnce($"the icon of {name} must switch the grid to it");
                var expected = PartCatalogueQuery.GroupByCategory(Editor.PartCatalogue.ListedParts, p => p.Name)[name].Count;
                var tiles = Editor.Catalogue.ListedPartNames;
                if (tiles.Count != expected)
                    return FailOnce($"{name}: {tiles.Count} tiles, the shared query lists {expected}");
                var missingParts = tiles.Where(t => Editor.Catalogue.TilePicture(t) is null).ToArray();
                var missing = missingParts.Length;
                if (missing > 0)
                    return _stepSeconds > PreviewTimeoutSeconds && FailOnce($"{name}: {missing} of {tiles.Count} previews not ready after {PreviewTimeoutSeconds} s ({string.Join(", ", missingParts.Take(6))})");
                var flatStats = new Dictionary<string, string>();
                var flat = tiles.Where(t =>
                {
                    if (PictureLooksRendered(Editor.Catalogue.TilePicture(t)!, out var stats))
                        return false;
                    flatStats[t] = stats;
                    return true;
                }).ToArray();
                foreach (var part in flat)
                    Editor.Catalogue.TilePicture(part)!.GetImage().SavePng(System.IO.Path.Combine(_outDir, $"flat-{part}.png"));
                foreach (var part in flat)
                    Check(false, $"{name}/{part}: the preview is empty or one colour ({flatStats[part]})");
                _categoryReport[name] = new Dictionary<string, object?> { ["tiles"] = tiles.Count, ["secondsToAllPreviews"] = Math.Round(_stepSeconds, 2), ["flat"] = flat };
                return true;
            });
            Do(() =>
            {
                if (i is 0 or 2 or 3 or 5)
                    Shot($"editor-catalogue-{i}.png");
            });
        }
        // A tile click holds that part.
        Do(() => Editor.Catalogue.SelectCategory(Editor.Catalogue.Categories[0]));
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var name = Editor.Catalogue.ListedPartNames[0];
            _report["clickedTile"] = name;
            FlowCheckInput.Click(View, Editor.Catalogue.ButtonFor(name)!.GetGlobalRect().GetCenter());
        });
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            // The first part of an empty draft is the root: it is placed at once, as a click on the old list did.
            Check(Editor.Draft.Entries.Count == 1 && Editor.Draft.Entries[0].PartName == (string?)_report["clickedTile"], "a click on a tile in an empty draft must place that part as the root");
            // Plan 1517: placing the root frames the camera on it: the target is the middle of its box, the distance the framing distance of the box's half-diagonal.
            if (Editor.Scene.CraftBounds() is { } rootBox)
            {
                var expected = Math.Clamp(Periapsis.Data.Scene.EditorRootFraming.Distance(rootBox.Size.Length() * 0.5, Editor.Scene.Camera.Fov), Editor.Scene.Camera.DistanceLimits.Min, Editor.Scene.Camera.DistanceLimits.Max);
                _report["rootFraming"] = new Dictionary<string, object?> { ["boxSize"] = new[] { rootBox.Size.X, rootBox.Size.Y, rootBox.Size.Z }, ["expectedDistance"] = Math.Round(expected, 3), ["distance"] = Math.Round(Editor.Scene.Camera.Distance, 3), ["targetToCentre"] = Math.Round(Editor.Scene.Camera.Target.DistanceTo(rootBox.GetCenter()), 3) };
                Check(Math.Abs(Editor.Scene.Camera.Distance - expected) < 0.01, "placing the root must set the camera distance from the part's bounds");
                Check(Editor.Scene.Camera.Target.DistanceTo(rootBox.GetCenter()) < 0.05, "placing the root must put the orbit target at the part's centre");
            }
            else
                Check(false, "the placed root must have bounds");
            var name = Editor.Catalogue.ListedPartNames[1];
            _report["clickedTileInHand"] = name;
            FlowCheckInput.Click(View, Editor.Catalogue.ButtonFor(name)!.GetGlobalRect().GetCenter());
        });
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            Check(Editor.Placement.Placing && Editor.Placement.Hand?.Name == (string?)_report["clickedTileInHand"], "a click on a tile must put that part in hand");
            Shot("editor-catalogue-holding.png");
            // Plan 327: a click on another tile while a part is in hand drops the held part and picks nothing.
            _report["entriesBeforeDrop"] = Editor.Draft.Entries.Count;
            FlowCheckInput.Click(View, Editor.Catalogue.ButtonFor(Editor.Catalogue.ListedPartNames[2])!.GetGlobalRect().GetCenter());
        });
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            Check(!Editor.Placement.Placing && Editor.Placement.Hand is null, "a click on a tile while a part is in hand must drop the held part, not pick the tile's part");
            Check(Editor.Draft.Entries.Count == (int)_report["entriesBeforeDrop"]!, "dropping the held part must leave the craft as it was");
            Shot("editor-catalogue-dropped.png");
            Editor.Placement.Cancel();
        });
        // Plan 554: hovering a tile shows the part's info (mass, crash tolerance, temperature limits, module lines).
        Do(() => Editor.Catalogue.SelectCategory(Editor.Catalogue.Categories.FirstOrDefault(c => c.Contains("ngine", StringComparison.OrdinalIgnoreCase)) ?? Editor.Catalogue.Categories[0]));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var button = Editor.Catalogue.ButtonFor(Editor.Catalogue.ListedPartNames[0])!;
            _report["hoverTooltip"] = button.TooltipText;
            Check(button.TooltipText.Contains("Crash tolerance") && button.TooltipText.Contains("Mass "), "a tile's tooltip must list mass and crash tolerance");
            // Plan 1517: the tooltip carries the part's localised description.
            if (_catalogue.TryGet(Editor.Catalogue.ListedPartNames[0], out var described) && Editor.Catalogue.Description?.Invoke(described) is { Length: > 0 } text)
                Check(button.TooltipText.Contains(text), "a tile's tooltip must include the part's description: " + text);
            else
                Check(false, "the first engine part must have a resolvable description");
            FlowCheckInput.Motion(View, button.GetGlobalRect().GetCenter());
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => FlowCheckInput.Motion(View, Editor.Catalogue.ButtonFor(Editor.Catalogue.ListedPartNames[4])!.GetGlobalRect().GetCenter() + new Vector2(3, 2)));
        Add(() => _stepSeconds > 2.5);
        Do(() => Shot("editor-catalogue-hover.png"));
        // Plan 1471: PERIAPSIS_HOVER_PARTS=a,b hovers each named part's tile (searched by its display name) and takes a picture of the card: the mod line, the rows.
        foreach (var hoverPart in (System.Environment.GetEnvironmentVariable("PERIAPSIS_HOVER_PARTS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var partName = hoverPart;
            Do(() =>
            {
                Editor.Catalogue.ClearSizes();
                Editor.Catalogue.SetSearch(Editor.DisplayName(_catalogue.TryGet(partName, out var found) ? found : _catalogue.Parts[0]));
                FlowCheckInput.Motion(View, new Vector2(5, 5));
            });
            Add(() => _stepSeconds > 0.5);
            Do(() =>
            {
                var tile = Editor.Catalogue.ButtonFor(partName);
                _report["hoverSearch_" + partName] = new { found = _catalogue.TryGet(partName, out var dbg), name = dbg is null ? null : Editor.DisplayName(dbg), listed = Editor.Catalogue.ListedPartNames.Take(6).ToArray() };
                Check(tile is not null,"the searched part must have a tile: " + partName);
                if (tile is not null)
                {
                    _report["hoverCard_" + partName] = tile.TooltipText;
                    FlowCheckInput.Motion(View, tile.GetGlobalRect().GetCenter());
                }
            });
            Add(() => _stepSeconds > 0.3);
            Do(() => FlowCheckInput.Motion(View, Editor.Catalogue.ButtonFor(partName)!.GetGlobalRect().GetCenter() + new Vector2(3, 2)));
            Add(() => _stepSeconds > 2.5);
            Do(() => Shot("editor-catalogue-hover-" + partName + ".png"));
        }
        // Plan 327: a long part name wraps to two lines at the tile's own size and ends in an ellipsis; the tile does not grow.
        Do(() => Editor.Catalogue.SetSearch("Advanced Nose"));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var tile = Editor.Catalogue.ButtonFor(Editor.Catalogue.ListedPartNames[0])!;
            var label = tile.FindChildren("*", "Label", true, false).OfType<Label>().First();
            _report["longNameTile"] = new Dictionary<string, object?> { ["text"] = label.Text, ["tileSize"] = new[] { tile.Size.X, tile.Size.Y }, ["lines"] = label.GetLineCount(), ["labelHeight"] = label.Size.Y };
            Check(label.GetLineCount() >= 2 && label.MaxLinesVisible == 2, $"a long part name must wrap to two lines ({label.GetLineCount()} lines) and end in an ellipsis");
            Check(tile.Size.X <= Ui.UiTheme.Px(Ui.UiTheme.EditorTileWidth) * 1.6f, "the tile must keep its size");
            Shot("editor-catalogue-longname.png");
        });
        // A search lists the shared filter's parts with pictures.
        Do(() => Editor.Catalogue.SetSearch("tank"));
        Add(() => Editor.Catalogue.ListedPartNames.All(t => Editor.Catalogue.TilePicture(t) is not null) || (_stepSeconds > PreviewTimeoutSeconds && FailOnce("search previews not ready")));
        Do(() =>
        {
            var tiles = Editor.Catalogue.ListedPartNames;
            var expected = PartCatalogueQuery.Filter(Editor.PartCatalogue.ListedParts, Editor.DisplayName, "tank").Count; // plan 1529: the panel searches the display name, a mod's part name need not say "tank"
            _report["searchTank"] = new Dictionary<string, int> { ["tiles"] = tiles.Count, ["expected"] = expected };
            Check(tiles.Count > 0 && tiles.Count == expected, "searching tank must list what the shared filter lists");
            Shot("editor-catalogue-search.png");
        });
        Do(() =>
        {
            Editor.Catalogue.SetSearch("");
            _report["previewsRendered"] = Editor.Previews.Rendered;
            var frames = _generatingFrames.OrderBy(x => x).ToArray();
            if (frames.Length > 0)
            {
                _report["generatingFrames"] = frames.Length;
                _report["frameMsMean"] = Math.Round(frames.Average(), 1);
                _report["frameMsP95"] = Math.Round(frames[(int)(frames.Length * 0.95)], 1);
                _report["frameMsMax"] = Math.Round(frames[^1], 1);
            }
            var idle = _idleFrames.Skip(30).OrderBy(x => x).ToArray();
            if (idle.Length > 0)
            {
                _report["idleFrames"] = idle.Length;
                _report["idleFrameMsMean"] = Math.Round(idle.Average(), 1);
                _report["idleFrameMsP95"] = Math.Round(idle[(int)(idle.Length * 0.95)], 1);
            }
            var setup = Editor.Previews.SetupSamples.OrderBy(x => x).ToArray();
            if (setup.Length > 0)
            {
                _report["setupFrames"] = setup.Length;
                _report["setupMsMean"] = Math.Round(setup.Average(), 1);
                _report["setupMsP95"] = Math.Round(setup[(int)(setup.Length * 0.95)], 1);
            }
            _report["stageSetupMsMax"] = Math.Round(Editor.Previews.MaxSetupMilliseconds, 1);
        });
    }

    private bool FailOnce(string what)
    {
        Check(false, what);
        return true;
    }

    /// <summary>
    /// True when the picture has opaque coverage and more than a handful of distinct colours (not blank, not one flat colour). Plan 1529: colours are counted in 64 steps a channel
    /// (a near-black solar panel or a grey fuel rod is a few shades of 16 but many of 64) and a thin arm may cover under 3 % of the tile: 0.5 % of it counts.
    /// <paramref name="stats"/> says the numbers behind the answer.
    /// </summary>
    private static bool PictureLooksRendered(Texture2D texture, out string stats)
    {
        stats = "empty";
        var image = texture.GetImage();
        if (image is null || image.IsEmpty())
            return false;
        var opaque = 0;
        var colours = new HashSet<int>();
        float maxChannel = 0f, alphaSum = 0f;
        for (var y = 0; y < image.GetHeight(); y += 2)
        {
            for (var x = 0; x < image.GetWidth(); x += 2)
            {
                var c = image.GetPixel(x, y);
                if (c.A < 0.12f)
                    continue;
                opaque++;
                maxChannel = Math.Max(maxChannel, Math.Max(c.R, Math.Max(c.G, c.B)));
                alphaSum += c.A;
                colours.Add(((int)(c.R * 63) << 12) | ((int)(c.G * 63) << 6) | (int)(c.B * 63));
            }
        }
        var total = (image.GetWidth() / 2) * (image.GetHeight() / 2);
        stats = $"opaque {opaque} of {total} samples, {colours.Count} colours, brightest channel {maxChannel:0.000}, mean alpha {(opaque > 0 ? alphaSum / opaque : 0f):0.00}";
        return opaque > total * 0.005 && colours.Count >= 6;
    }
}
