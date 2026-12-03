// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Data.Craft;
using Periapsis.Data.Scene;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>facilities</c> scenario (plan 417, career step 03): a new Career game, played through the controls. Every building starts at level 1 and the hub draws each at its own level (the
/// level-1 prefab of each: the picture <c>facilities-hub-L1</c>). The limits are a harness fixture (its own figures, written in the report as such: the wiki's real limits (plan 423) are far above the craft it loads, so the over-limit refusals need figures the craft exceeds), and with
/// them the assembly building shows its limits line, a launch over the pad's mass is refused with the reason, a placement past the part limit is allowed, shows over and is refused only at launch (plan 1483), custom action groups are
/// refused. A right click on a building opens its info panel; with the funds short the Upgrade button is off and says why; with the price in hand it upgrades, takes exactly the price, saves
/// the level in <c>career.json</c> and draws that one building at level 2 (<c>facilities-hub-vab2</c>). Every building at level 2 and then at level 3 are drawn again (<c>facilities-hub-L2</c>,
/// <c>facilities-hub-L3</c>) with the prefab each level chooses and the pad's marker moving the site. Last, everything back at level 1, a craft launched from the runway starts on the
/// level-1 strip (the tier 1 and 2 stand-off of known-bugs). Writes <c>harness-facilities.json</c>. Arguments: <c>-install</c>, <c>-saves</c> and <c>-content-settings</c> are required
/// (never the player's own), <c>-out</c>. Run it at 1600x900 and 1280x720.
/// </summary>
public sealed partial class FacilitiesCheck : Node, IBootFlowCheck
{
    public const string Scenario = "facilities";

    private const string GameName = "Facilities harness career";
    private const double Timeout = 1500.0;

    private readonly List<Func<bool>> _steps = new();
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private BootFlow _flow = null!;
    private string _outDir = "";
    private StartMenu? _menu;
    private int _index;
    private int _frames;
    private double _stepSeconds;
    private double _seconds;
    private bool _done;
    private bool _stepStarted;
    private GameFolder _folder = null!;
    private string _slug = "";
    private string _sizeTag = "";
    private FacilityCatalogue _catalogue = null!;
    private int _partsAtStart;
    private double _vabPrice;

    private Boot Flight => _flow.Flight!;

    public static FacilitiesCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness facilities needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new FacilitiesCheck { _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
        Directory.CreateDirectory(check._outDir);
        Directory.CreateDirectory(saves);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        check._report["savesRoot"] = Path.GetFullPath(saves);
        check._report["contentSettingsFile"] = Path.GetFullPath(settings);
        check.BuildSteps();
        return check;
    }

    public void OnScreen(Control screen)
    {
        if (screen is StartMenu menu)
            _menu = menu;
    }

    public override void _Process(double delta)
    {
        if (_done)
            return;
        _frames++;
        _seconds += delta;
        _stepSeconds += delta;
        try
        {
            if (_seconds > Timeout)
            {
                Fail($"the scenario timed out at step {_index}");
                return;
            }
            if (_index >= _steps.Count)
            {
                Finish();
                return;
            }
            if (_steps[_index]())
            {
                _index++;
                _frames = 0;
                _stepSeconds = 0;
                _stepStarted = false;
            }
        }
        catch (Exception ex)
        {
            GD.PushError($"[Periapsis.Godot] facilities scenario step {_index} failed: {ex}");
            Fail($"step {_index} threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void Do(Action action) => _steps.Add(() =>
    {
        action();
        return true;
    });

    private void DoThenWait(Action action, int frames = 3) => _steps.Add(() =>
    {
        if (!_stepStarted)
        {
            _stepStarted = true;
            action();
            return false;
        }
        return _frames >= frames;
    });

    private void WaitSeconds(double seconds) => _steps.Add(() => _stepSeconds >= seconds);

    private void WaitUntil(Func<bool> ready, double timeoutSeconds, string what) => _steps.Add(() =>
    {
        if (ready())
            return true;
        if (_stepSeconds > timeoutSeconds)
        {
            Fail($"timed out waiting for {what}");
            return true;
        }
        return false;
    });

    private void Check(bool ok, string what)
    {
        if (!ok)
            _failures.Add(what);
    }

    private void Shot(string name) => _flow.SaveShot(Path.Combine(_outDir, name.Replace(".png", "-" + _sizeTag + ".png")));

    private static void Press(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private static string Money(double amount) => amount.ToString("N0", CultureInfo.InvariantCulture);

    private string InstallCraft(string folder, string name) => Path.Combine(_flow.InstallRoot, "Ships", folder, name + ".craft");

    private FacilityLevels Levels => Flight.Session!.Facilities!;

    private static (int FileId, long PathId) TierRef(FacilityNode node, int level) =>
        level == 1 ? node.Tiers!.Tier1 : level == 2 ? node.Tiers!.Tier2 : node.Tiers!.Tier3;

    /// <summary>Checks that every building is drawn at <paramref name="level"/> (the level's prefab, by the roster's own tier array) and reports the prefab names.</summary>
    private void CheckBuiltAt(int level, string label)
    {
        var site = Flight.Site!;
        var built = new List<string>();
        foreach (var node in _catalogue.Nodes.Where(n => n.Tiers is not null))
        {
            var drawnLevel = FacilityBuildings.LevelSourceOf(node.Name) is { } source ? Levels.LevelOf(source) : level;
            if (!site.ChosenTierPrefabs.TryGetValue(node.Name, out var chosen))
            {
                Check(false, $"{label}: {node.Name} was not drawn");
                continue;
            }
            Check(chosen == TierRef(node, drawnLevel), $"{label}: {node.Name} must be drawn with its level-{drawnLevel} prefab");
            built.Add(node.Name + "@" + drawnLevel);
        }
        _report[label + "Built"] = built.ToArray();
    }

    private void SetEveryLevel(int level)
    {
        foreach (var building in FacilityBuildings.All)
            Levels.SetLevel(building, level);
    }

    private void FrameShot()
    {
        // Close enough that a building's level shows in the picture.
        Flight.FlightCamera!.Distance = 420.0;
    }

    /// <summary>
    /// Plan 517: raises <paramref name="building"/> one level and samples every frame until the site is done again: frames in which a building that was drawn is not,
    /// frames in which a building other than the upgraded one (and the ones that follow it) is hidden, and how far the site root moved (metres, Godot body-local).
    /// </summary>
    private void ProbeUpgrade(string building, string label)
    {
        string[] baseline = Array.Empty<string>();
        var start = Godot.Vector3.Zero;
        var samples = 0;
        var framesAnyMissing = 0;
        var framesUnrelatedMissing = 0;
        var framesFacilityHidden = 0;
        var maxShift = 0.0;
        var done = 0;
        var missingNames = new HashSet<string>();
        bool Related(string name) => FacilityBuildings.LevelSourceOf(name) == building || name.StartsWith(building, StringComparison.Ordinal);
        _steps.Add(() =>
        {
            if (!_stepStarted)
            {
                _stepStarted = true;
                var site = Flight.Site!;
                baseline = site.BuiltFacilityNames.ToArray();
                start = site.SiteRoot.Position;
                Levels.SetLevel(building, Levels.LevelOf(building) + 1);
                _report[label + "Baseline"] = baseline.Length;
                return false;
            }
            var s = Flight.Site!;
            samples++;
            var missing = baseline.Where(n => !s.IsDrawn(n)).ToArray();
            if (missing.Length > 0)
                framesAnyMissing++;
            if (missing.Any(n => !Related(n)))
                framesUnrelatedMissing++;
            foreach (var n in missing)
                missingNames.Add(n);
            if (baseline.Any(n => s.Facility(n) is { } h && !h.IsVisibleInTree()))
                framesFacilityHidden++;
            maxShift = Math.Max(maxShift, (s.SiteRoot.Position - start).Length());
            if (s.Done)
                done++;
            else
                done = 0;
            return done >= 3 && samples >= 5;
        });
        Do(() =>
        {
            _report[label + "Frames"] = samples;
            _report[label + "FramesAnyBuildingMissing"] = framesAnyMissing;
            _report[label + "FramesUnrelatedBuildingMissing"] = framesUnrelatedMissing;
            _report[label + "FramesBuildingHidden"] = framesFacilityHidden;
            _report[label + "MissingNames"] = missingNames.ToArray();
            _report[label + "SiteRootMaxShiftMetres"] = maxShift;
            Check(framesAnyMissing == 0, $"{label}: every building must stay drawn through the upgrade, the old model until the new one is done ({framesAnyMissing} frames without one: {string.Join(", ", missingNames)})");
            Check(maxShift < 0.01, $"{label}: the site must not move on an upgrade (moved {maxShift:F4} m)");
        });
    }

    private void BuildSteps()
    {
        // A. A new Career game: every building at level 1.
        Do(() => { });
        _steps.Add(() => _menu is not null && _frames >= 6);
        DoThenWait(() =>
        {
            _folder = new GameFolder(_flow.SavesRoot);
            var size = _menu!.GetViewport().GetVisibleRect().Size;
            _sizeTag = ((int)size.X) + "x" + ((int)size.Y);
            _report["windowSize"] = _sizeTag;
            _menu.OpenNewGame();
            Press(_menu.ModeButton("Career"));
        }, 3);
        DoThenWait(() => _menu!.Proceed(GameName), 3);
        DoThenWait(() => _menu!.CreateGame(GameName), 2);
        WaitUntil(() => _flow.Flight is { HubActive: true, Site.Done: true, TerrainSettled: true }, 420, "the hub");
        WaitSeconds(1.0);
        Do(() =>
        {
            _slug = _folder.FindGameByName(GameName)?.Slug ?? "";
            _catalogue = FacilitySiteSource.Open(_flow.InstallRoot)!.Catalogue;
            var saved = CareerStore.Load(_folder.GameDirectoryPath(_slug));
            Check(saved.FacilityLevels is { Count: 9 } && saved.FacilityLevels.Values.All(v => v == 1), "a new career game must be written with every building at level 1");
            Check(Flight.Session!.Facilities is { Leveled: true }, "a career game must have levelled buildings");
            foreach (var building in FacilityBuildings.All)
                Check(Levels.LevelOf(building) == 1, $"{building} must start at level 1");
            CheckBuiltAt(1, "level1");
            _report["levelOneRunwayEnds"] = Flight.RunwayEndsSiteOffset;
            Check(Flight.RunwayEndsSiteOffset is { } ends && Math.Abs(ends.End09.X - -1153.096) < 0.5, "the level-1 site has the level-1 runway markers (End09 at x = -1153)");
            Check(Flight.Session.RunwayMarkers is not null, "a game below level 3 launches from the strip its levels have");
            // Plan 1898: the tracking station has the install's own level count (OPM's patch makes four), read from the career, not a fixed three.
            Check(Flight.Hub!.LevelLineOf?.Invoke(FacilityBuildings.TrackingStation) == $"Level 1 of {Levels.MaxLevelOf(FacilityBuildings.TrackingStation)}", "the hover of a building says its level");
            Flight.Session.UnlockAllTech();
            Flight.Session.Funds!.SetBalance(1000.0, FundsReason.Cheat);
            FrameShot();
        });
        WaitSeconds(1.0);
        Do(() => Shot("facilities-hub-L1.png"));

        // Plan 510: R&D at level 1 seated on the terrain, framed close, and the hub's rail button for contracts (the left-hand one is gone).
        Do(() =>
        {
            Check(Flight.Hub!.View.ContractsButton.Visible, "a career game's hub must show the Contracts icon in the right-hand rail");
            Check(Flight.Hub.View.FindChild("Contracts", true, false) == Flight.Hub.View.ContractsButton, "the hub has one Contracts button, the rail's");
        });
        // Plan 533: the contracts window opens beside the rail (left of it), inside the screen and under the career bar.
        Do(() =>
        {
            Flight.Hub!.View.ToggleContracts(Flight.Session!, true);
        });
        WaitSeconds(0.5);
        Do(() =>
        {
            var view = Flight.Hub!.View;
            var win = view.ContractsPanel;
            if (win is null) { Check(false, "contracts window exists"); return; }
            var rail = view.ContractsButton.GetParent().GetParent<Control>();
            var wr = win.GetGlobalRect();
            var rr = rail.GetGlobalRect();
            GD.Print($"[plan533] contractsWindowRect={wr} railRect={rr}");
            var screen = view.GetViewport().GetVisibleRect();
            Check(wr.End.X <= rr.Position.X + 1f, "the contracts window is left of the rail");
            // The mod branch's rail starts 2 px below the window's top inset (80 against 78): the window must not start higher than that.
            Check(wr.Position.Y >= rr.Position.Y - 4f, "the contracts window starts at the rail's top");
            Check(screen.Encloses(wr), "the contracts window is inside the screen");
            FrameShot();
        });
        WaitSeconds(0.5);
        Do(() => Shot("facilities-hub-contracts.png"));
        Do(() => Flight.Hub!.View.ToggleContracts(Flight.Session!, false));

        // B. The limits, with the harness's own figures, in the assembly building at level 1.
        DoThenWait(() => Flight.OpenEditor(CraftFacility.Vab)?.LoadFile(InstallCraft("VAB", "Science Jr")), 2);
        WaitUntil(() => Flight.ActiveEditor?.InteriorReady == true, 120, "the assembly building interior");
        WaitSeconds(1.0);
        Do(() =>
        {
            var editor = Flight.ActiveEditor!;
            _partsAtStart = editor.Draft.Entries.Count;
            var stats = editor.LimitStats();
            _report["craftParts"] = stats.Parts;
            _report["craftMassTonnes"] = stats.MassTonnes;
            _report["craftSize"] = stats.Size is { } s ? new[] { s.Width, s.Height, s.Length } : null;
            Check(stats.Parts == _partsAtStart && stats.MassTonnes > 0.5 && stats.Size is not null, "the editor must measure the craft: parts, mass and size");
            // The fixture: level 1 holds exactly this many parts and a little less mass than the craft has; level 2 holds more of both.
            var text = string.Join("\n",
                $"VehicleAssemblyBuilding 1 maxParts {_partsAtStart}",
                $"VehicleAssemblyBuilding 2 maxParts {_partsAtStart + 10}",
                $"VehicleAssemblyBuilding 1 actionGroups no",
                $"VehicleAssemblyBuilding 2 actionGroups yes",
                $"LaunchPad 1 maxMassTonnes {(stats.MassTonnes - 0.05).ToString("R", CultureInfo.InvariantCulture)}",
                $"LaunchPad 2 maxMassTonnes {(stats.MassTonnes + 5.0).ToString("R", CultureInfo.InvariantCulture)}",
                "TrackingStation 1 patchedConics no", "TrackingStation 2 patchedConics yes", "MissionControl 1 flightPlanning no", "MissionControl 2 flightPlanning yes",
                "AstronautComplex 1 eva no", "AstronautComplex 2 eva yes", "AstronautComplex 1 evaFlags no", "AstronautComplex 2 evaFlags yes", "AstronautComplex 1 maxCrew 1", "AstronautComplex 2 maxCrew 5",
                "ResearchAndDevelopment 1 scienceLimit 45", "ResearchAndDevelopment 2 scienceLimit 300");
            File.WriteAllText(Path.Combine(_outDir, "facility-limits-fixture.txt"), "# harness fixture: invented figures, not the original's\n" + text + "\n");
            FacilityLimitsTable.Current = FacilityLimitsTable.Parse(text, "[harness fixture]", out var problems);
            Check(problems.Count == 0, "the fixture must parse: " + string.Join("; ", problems));
            _report["limitsSource"] = "[harness fixture] facility-limits-fixture.txt (invented figures; the real ones need an owner observation)";
            editor.RefreshLimits();
            var line = editor.TopBar.LimitsText;
            _report["limitsLineLevel1"] = line;
            var tip = editor.TopBar.LimitsTooltip;
            _report["limitsTooltipLevel1"] = tip;
            Check(line.Contains($"Parts {_partsAtStart}/{_partsAtStart}", StringComparison.Ordinal) && !line.Contains("Vehicle Assembly", StringComparison.Ordinal), $"the limits line must show the part count against the limit without the building (read '{line}')");
            Check(tip.Contains("Vehicle Assembly Building 1", StringComparison.Ordinal), $"the tooltip must keep the building and level (read '{tip}')");
            Check(editor.TopBar.LimitsOver && tip.Contains("over:", StringComparison.Ordinal) && tip.Contains("Launch Pad (level 1)", StringComparison.Ordinal), $"the mass over the pad's limit must show red with the reason in the tooltip (read '{tip}')");
        });
        WaitSeconds(0.4);
        Do(() => Shot("facilities-editor-over.png"));
        Do(() =>
        {
            var editor = Flight.ActiveEditor!;
            var stats = editor.LimitStats();
            // Launch is refused with the reason and nothing spawns.
            Check(editor.Launch() is null, "Launch must be refused over the pad's mass limit");
            var refusal = editor.TopBar.StatusText;
            _report["editorRefusal"] = refusal;
            Check(refusal.Contains("Cannot launch: mass ", StringComparison.Ordinal) && refusal.Contains("the Launch Pad (level 1)", StringComparison.Ordinal), $"the refusal must name the mass and the building (read '{refusal}')");
            Check(Flight.Session!.VesselCount == 0, "a refused launch must spawn nothing");
            // The hub's own launch refuses the same craft (parts and mass are what a file shows).
            var hubRefusal = Flight.Session.LaunchFacilityRefusalForCraftFile(InstallCraft("VAB", "Science Jr"), CraftFacility.Vab, SpawnSite.Pad);
            _report["hubRefusal"] = hubRefusal;
            Check(hubRefusal is not null && hubRefusal.Contains("mass ", StringComparison.Ordinal), "the hub's launch must refuse the craft over the pad's mass as well");
            // Plan 1483: the part count is built over like the mass: the placement is allowed, the count shows in the danger colour, and only the launch is refused.
            var part = editor.Models.Definition("fuelTankSmall") ?? editor.Models.Definition("fuelTank");
            Check(part is not null, "a tank must be in the catalogue");
            // Since plan 1488 the limit counts the parts attached to the craft, so the extra tank is attached to the root (a loose one, as the hand's click leaves it with no target, would not count).
            var root = editor.Draft.Entries.First(e => e.EntryId == editor.Draft.RootEntryId);
            var tankNode = new Periapsis.Data.Parts.AttachmentNode("node_attach", 0, 0, 0, 0, 0, 1, null);
            string? attachedId = null;
            try
            {
                attachedId = editor.Draft.AttachAt(root.EntryId, tankNode, part!.Name, tankNode,
                    new Periapsis.Sim.Math.Pose(root.AssemblyPose.Position + new Periapsis.Sim.Math.Vec3(4.0, 0, 0), Periapsis.Sim.Math.Quat.Identity), part.MassTonnes);
            }
            catch (InvalidOperationException) { }
            _report["placementAtLimit"] = attachedId is null ? "refused" : "attached";
            Check(attachedId is not null && editor.Draft.IsConnectedToRoot(attachedId) && editor.Draft.Entries.Count > _partsAtStart, $"an attached part past the part limit must be allowed ({editor.Draft.Entries.Count} parts, {_partsAtStart} at the limit)");
            editor.Placement.DraftEdited();
            editor.RefreshLimits();
            var overLine = editor.TopBar.LimitsText;
            _report["limitsLineOverParts"] = overLine;
            Check(overLine.Contains($"Parts {editor.Draft.Entries.Count}/{_partsAtStart}", StringComparison.Ordinal) && editor.TopBar.LimitsOver, $"the part count must show over its limit (read '{overLine}')");
            Check(editor.Launch() is null, "Launch must be refused over the part limit");
            var partsRefusal = editor.TopBar.StatusText;
            _report["partsRefusal"] = partsRefusal;
            Check(partsRefusal.Contains($"Cannot launch: {editor.Draft.Entries.Count} parts: the Vehicle Assembly Building (level 1) supports {_partsAtStart}.", StringComparison.Ordinal), $"the launch refusal must name the part limit (read '{partsRefusal}')");
            Check(Flight.Session!.VesselCount == 0, "a launch refused for the part count must spawn nothing");
            // Custom action groups are the building's level too.
            // Plan 806 changed this: the mode opens at level 1 and the panel shows the lock (the groups refuse an assignment: ActionGroupRefusal), it is not refused with a note.
            editor.SetActionGroupsMode(true);
            Check(editor.ActionGroupsMode, "the action groups mode must open at level 1 (plan 806: the groups show their lock)");
            editor.SetActionGroupsMode(false);
        });

        // C. What the other buildings gate, at level 1.
        Do(() =>
        {
            var s = Flight.Session!;
            _report["gatesLevel1"] = new Dictionary<string, object?>
            {
                ["maneuver"] = s.ManeuverFacilityRefusal(), ["patchedConics"] = s.PatchedConicsAllowed, ["eva"] = s.EvaFacilityRefusal(), ["flags"] = s.FlagFacilityRefusal(),
                ["crewCapacity"] = s.EffectiveCrewCapacity, ["scienceLimit"] = s.ScienceLimit, ["contractLimit"] = s.ActiveContractLimit, ["dsn"] = s.DsnPower,
            };
            Check(s.ManeuverFacilityRefusal() is not null && !s.PatchedConicsAllowed && (s.EvaFacilityRefusal() is null) == s.OnHomeBodySurface() && (s.FlagFacilityRefusal() is null) == s.OnHomeBodySurface(), "level 1 of the fixture gates nodes and patched conics, and EVA and flags only away from the home body's surface");
            Check(s.EffectiveCrewCapacity == 1 && s.TechOverResearchLimit(46.0) && !s.TechOverResearchLimit(45.0), "the complex's capacity and the research limit follow the fixture");
        });
        DoThenWait(() => Flight.CloseEditor(), 3);

        // C2. Plan 2100: the pad's craft picker checks before anything loads. The craft is over the fixture's pad mass (and may hold parts this game has not researched): picking it opens the
        // launch check window with every failed check, no loading screen starts, nothing spawns.
        DoThenWait(() => Flight.ClickFacility(FacilityBuildings.LaunchPad), 3);
        Do(() =>
        {
            var picker = Flight.OpenCraftPickerWindow;
            Check(picker is not null, "a click on the pad must open the craft picker");
            picker?.SelectTab(CraftSource.Install);
        });
        DoThenWait(() => Press(Flight.OpenCraftPickerWindow?.ButtonFor("Science Jr")), 3);
        Do(() =>
        {
            var window = Flight.LaunchCheck;
            Check(window is not null, "a craft over the pad's limit must open the launch check window");
            Check(!Flight.TransitionBusy, "no loading screen may start for a refused launch");
            Check(Flight.Session!.VesselCount == 0, "a refused launch must spawn nothing");
            Check(Flight.OpenCraftPickerWindow is not null, "the picker stays open under the window, to pick another craft");
            var rows = window?.RowTexts.ToArray() ?? Array.Empty<string>();
            _report["launchCheckRows"] = rows;
            Check(rows.Any(r => r.Contains("Mass", StringComparison.Ordinal) && r.Contains("Launch Pad (level 1)", StringComparison.Ordinal)), "the window lists the mass against the pad's limit");
            Check(rows.Any(r => r.Contains("Part count", StringComparison.Ordinal)) == (Flight.Session.LaunchFacilityRefusalForCraftFile(InstallCraft("VAB", "Science Jr"), CraftFacility.Vab, SpawnSite.Pad)?.Contains(" parts: ", StringComparison.Ordinal) ?? false), "the window lists the part count exactly when the part limit is over");
            Check(Flight.Session.Messages.NewestFirst().Any(m => m.Title.Contains("Science Jr", StringComparison.Ordinal)), "the refusal is posted to the message log");
            Shot("facilities-launch-check.png");
        });
        DoThenWait(() => Press(Flight.LaunchCheck?.CloseButton), 3);
        Do(() =>
        {
            Check(Flight.LaunchCheck is null, "Close must close the launch check window");
            Flight.CloseCraftPickerForHarness();
        });

        // D. The info panel: with the funds short the button is off and says why.
        DoThenWait(() =>
        {
            var centre = Flight.Site!.FacilityCentre("VehicleAssemblyBuilding");
            Check(centre is not null, "the assembly building must be drawn");
            var screen = Flight.FlightCamera!.UnprojectPosition(centre!.Value);
            _report["rightClickAt"] = new[] { screen.X, screen.Y };
            Flight.Hub!.Picker.RightClickAt(screen);
        }, 3);
        Do(() =>
        {
            var panel = Flight.Hub!.View.FacilityInfo;
            _report["rightClickOpenedPanelFor"] = panel?.Building;
            if (panel is not { Visible: true, Building: "VehicleAssemblyBuilding" })
            {
                // Something stood in front of it: ask for the same panel by name (the report says the right click did not land).
                panel = Flight.OpenFacilityInfo("VehicleAssemblyBuilding");
            }
            _vabPrice = Levels.UpgradeCost(FacilityBuildings.Vab) ?? -1;
            Check(panel is not null && _vabPrice > 0, "the info panel must open with a price from the install");
            _report["panelPoor"] = panel!.ShownText;
            Check(panel.LevelText == "Level 1 of 3", "the panel must say the level: " + panel.LevelText);
            Check(panel.CostText == "Upgrade cost: " + Money(_vabPrice) + " funds", $"the panel must show the install's price (read '{panel.CostText}')");
            Check(panel.NowLines.Count == 3 && panel.NextLines.Count == 3, "the panel lists this level's limits and the next one's");
            Check(panel.UpgradeButton.Disabled && panel.StatusText.StartsWith("Not enough funds to upgrade Vehicle Assembly Building", StringComparison.Ordinal), $"with the funds short the button is off and says why (read '{panel.StatusText}')");
            Shot("facilities-panel-poor.png");
        });
        // Plan 1898: the prices and level counts the career holds (the install's, or a host's mod's where it re-prices a building). Each building's
        // upgrade to level n is the price of level n (index n - 1), as the install stores it; level 1's base value is never charged.
        Do(() =>
        {
            var table = new Dictionary<string, object?>();
            foreach (var building in FacilityBuildings.All)
            {
                var count = Levels.Prices.LevelCount(building);
                var upgrades = new List<double?>();
                for (var level = 2; level <= count; level++)
                    upgrades.Add(Levels.Prices.UpgradeCost(building, level));
                table[building] = new Dictionary<string, object?> { ["levels"] = count, ["upgradeToLevel"] = upgrades };
            }
            _report["facilityPrices"] = table;
            _report["facilityPriceSource"] = Levels.Prices.LevelCounts.Count == 0 ? "install (stock)" : "install with a host's re-pricing";
            Check(Levels.Prices.UpgradeCost(FacilityBuildings.Vab, 2) is > 0, "the assembly building's upgrade to level 2 must have a price");
        });
        // Plan 2160: the limits a host's mod answers (its career variables) are in the career's table; the launch check refuses a craft by the limit the table holds at
        // the assembly building's level now and allows one at the limit. With no host rows the stock figure is in use and the probe only reports it.
        Do(() =>
        {
            var host = Levels.HostLimitRows;
            var limit = Levels.LimitsOf(FacilityBuildings.Vab).MaxParts;
            _report["facilityLimitSource"] = host is null ? "the career's table (stock)" : "the career's table with " + host.Count + " figures from a host's mod";
            if (host is not null)
            {
                var rows = new Dictionary<string, object?>();
                foreach (var row in host.Where(r => r.Level <= 3 && (r.Key is FacilityLimitKeys.MaxParts or FacilityLimitKeys.MaxMassTonnes or FacilityLimitKeys.MaxCrew or FacilityLimitKeys.MaxContracts or FacilityLimitKeys.MaxLengthMetres)))
                    rows[row.Building + " " + row.Key + " L" + row.Level] = row.Value;
                _report["facilityHostLimits"] = rows;
            }
            _report["vabPartLimitNow"] = limit;
            if (limit is not { } n)
                return;
            var atLimit = Periapsis.Sim.Career.FacilityLimitRules.LaunchRefusal(Levels, FacilityBuildings.Vab, FacilityBuildings.LaunchPad, new CraftLimitStats(n, 1.0, null));
            var over = Periapsis.Sim.Career.FacilityLimitRules.LaunchRefusal(Levels, FacilityBuildings.Vab, FacilityBuildings.LaunchPad, new CraftLimitStats(n + 1, 1.0, null));
            _report["launchCheckAtPartLimit"] = atLimit ?? "allowed";
            _report["launchCheckOverPartLimit"] = over ?? "allowed";
            Check(atLimit is null && over is not null && over.Contains("supports " + n, StringComparison.Ordinal), $"the launch check must allow {n} parts and refuse {n + 1} by the limit the table holds (read '{atLimit}' and '{over}')");
        });

        // E. Enough funds: Upgrade takes exactly the price, saves the level and draws the building at level 2.
        Do(() => Flight.Session!.Funds!.SetBalance(_vabPrice + 123.0, FundsReason.Cheat));
        DoThenWait(() => Press(Flight.Hub!.View.FacilityInfo!.UpgradeButton), 3);
        Do(() =>
        {
            var panel = Flight.Hub!.View.FacilityInfo!;
            Check(Levels.LevelOf(FacilityBuildings.Vab) == 2, "the upgrade must raise the assembly building to level 2");
            Check(Math.Abs(Flight.Session!.Funds!.Balance - 123.0) < 1e-6, $"the upgrade must take exactly the price (balance {Flight.Session.Funds.Balance})");
            Check(panel.LevelText == "Level 2 of 3" && panel.StatusText == "Upgraded to level 2.", $"the panel must follow (read '{panel.LevelText}' and '{panel.StatusText}')");
            Check(Flight.Hub.View.FundsText == "123", $"the hub's pill must show the new balance (read {Flight.Hub.View.FundsText})");
            var saved = CareerStore.Load(_folder.GameDirectoryPath(_slug));
            Check(saved.FacilityLevels![FacilityBuildings.Vab] == 2 && saved.FacilityLevels[FacilityBuildings.Runway] == 1 && Math.Abs(saved.Funds - 123.0) < 1e-6, "career.json must hold the new level and the balance");
            _report["panelAfterUpgrade"] = panel.ShownText;
            // The editor's limits line follows at once (the editor was open before the upgrade).
            Check(Flight.ActiveEditor is null, "the editor is closed");
        });
        WaitUntil(() => Flight.Site is { Done: true }, 120, "the assembly building rebuilt at level 2");
        WaitSeconds(0.5);
        Do(() =>
        {
            var site = Flight.Site!;
            var vab = _catalogue.Nodes.First(n => n.Name == FacilityBuildings.Vab && n.Tiers is not null);
            Check(site.ChosenTierPrefabs[FacilityBuildings.Vab] == vab.Tiers!.Tier2, "the assembly building is drawn with its level-2 prefab");
            var runway = _catalogue.Nodes.First(n => n.Name == FacilityBuildings.Runway && n.Tiers is not null);
            Check(site.ChosenTierPrefabs[FacilityBuildings.Runway] == runway.Tiers!.Tier1, "the other buildings stay at level 1");
            Flight.Hub!.View.FacilityInfo!.Visible = false;
            Shot("facilities-hub-vab2.png");
        });

        // Plan 517: upgrading one building must not make the rest of the site disappear or move. The pad (its marker moves the site's anchor) and the tracking station are probed frame by frame.
        ProbeUpgrade(FacilityBuildings.LaunchPad, "padUpgrade");
        ProbeUpgrade(FacilityBuildings.TrackingStation, "trackingUpgrade");

        // F. Every building at level 2, then at level 3.
        Do(() => SetEveryLevel(2));
        WaitUntil(() => Flight.Site is { Done: true }, 180, "every building rebuilt at level 2");
        WaitSeconds(1.0);
        Do(() =>
        {
            CheckBuiltAt(2, "level2");
            _report["levelTwoRunwayEnds"] = Flight.RunwayEndsSiteOffset;
            _report["levelTwoPadMarker"] = Flight.PadSpawnMarker;
            Check(Flight.RunwayEndsSiteOffset is { } ends && Math.Abs(ends.End09.X - -1184.5734) < 0.5, "the level-2 runway markers");
            Shot("facilities-hub-L2.png");
        });
        // Plan 734: the collision world is rebuilt for the new levels, and every mesh collider is where its drawn mesh is.
        WaitUntil(() => Flight.Site is { Done: true, CollisionStale: false, CollisionRebuilding: false } && Flight.Session!.FacilityCollisionReady, 420, "the collision world rebuilt for level 2");
        Do(() => MeasureColliders("colliderMeasureLevel2", "level 2"));
        Do(() => Flight.Session!.UpgradeAllFacilities());
        WaitUntil(() => Flight.Site is { Done: true }, 180, "every building rebuilt at level 3");
        WaitSeconds(1.0);
        Do(() =>
        {
            CheckBuiltAt(3, "level3");
            _report["levelThreeRunwayEnds"] = Flight.RunwayEndsSiteOffset;
            _report["levelThreePadMarker"] = Flight.PadSpawnMarker;
            Check(Flight.RunwayEndsSiteOffset is { } ends && Math.Abs(ends.End09.X - -1303.0336) < 0.5, "the level-3 runway markers");
            Check(Flight.PadSpawnMarker is { } pad && Math.Abs(pad.Y - 29.7) < 0.05, "the level-3 pad marker is 29.7 m up");
            Check(Flight.Session!.RunwayMarkers is null, "at the top level the measured strip is used, as before this step");
            Shot("facilities-hub-L3.png");
            // The collision world is rebuilt in the background for the levels now.
        });
        WaitUntil(() => Flight.Site is { Done: true, CollisionStale: false, CollisionRebuilding: false } && Flight.Session!.FacilityCollisionReady, 420, "the collision world rebuilt for the new levels");
        Do(() => _report["collisionRebuilt"] = Flight.Site!.CollisionWorld.Shapes.Count);
        Do(() => MeasureColliders("colliderMeasureLevel3", "level 3"));

        // G. Back to level 1: a craft launched from the runway starts on the level-1 strip (the stand-off of known-bugs).
        Do(() =>
        {
            FacilityLimitsTable.Current = FacilityLimitsTable.Default;
            SetEveryLevel(1);
            Flight.Session!.Funds!.SetBalance(5_000_000.0, FundsReason.Cheat);
        });
        WaitUntil(() => Flight.Site is { Done: true }, 180, "every building rebuilt at level 1");
        WaitSeconds(1.0);
        Do(() =>
        {
            Check(Flight.LaunchCraftAt(InstallCraft("SPH", "Aeris 3A"), CraftFacility.Sph, SpawnSite.Runway), "the runway launch must go ahead");
            var s = Flight.Session!;
            // The physics position is inertial: turn it with the home body's spin to the body-fixed frame the site frame is in.
            var home = s.World.Bodies.First(b => b.Id == s.PadBodyId);
            var position = Periapsis.Sim.Frames.BodyFixedFrame.FromInertial(s.PrimaryPhysics!.Value.Position, home.RotationAngleAt(s.UniversalTime));
            var local = Flight.Site!.Frame.BodyFixedToLocal(new Periapsis.Data.Geometry.Vec3d(position.X, position.Y, position.Z));
            _report["runwayLaunchSiteLocal"] = new[] { local.X, local.Y, local.Z };
            Check(Math.Abs(local.X - -1153.096) < 1.5, $"the craft must start at the level-1 strip's west end (x = -1153), it is at x = {local.X:F1}");
            Check(Math.Abs(local.Z - 494.74) < 2.0, $"and on its line (z = 494.7), it is at z = {local.Z:F1}");
        });
        WaitSeconds(2.0);
        Do(() => Shot("facilities-runway-L1.png"));

        // H. Plan 734: the research building at level 2 only (the owner's game), then a launch into flight: the collider of its walkway bridge is the level-2 bridge, where the drawn one is.
        Do(() =>
        {
            Flight.Session!.Funds!.SetBalance(5_000_000.0, FundsReason.Cheat);
            // Plan 736: through the debug window's building-level row, as the owner does it.
            Flight.OpenDebug();
            var window = Flight.OpenDebugWindow;
            Check(window is not null && window.LevelPickers.ContainsKey(FacilityBuildings.ResearchAndDevelopment), "the debug window lists the building level rows");
            window?.SetFacilityLevel(FacilityBuildings.ResearchAndDevelopment, 2);
            Check(Levels.LevelOf(FacilityBuildings.ResearchAndDevelopment) == 2, "the debug window's row set the research building to level 2");
            var saved = CareerStore.Load(_folder.GameDirectoryPath(_slug));
            Check(saved.FacilityLevels![FacilityBuildings.ResearchAndDevelopment] == 2, "career.json holds the debug-set level");
            _report["rndDebugRowLevel"] = Levels.LevelOf(FacilityBuildings.ResearchAndDevelopment);
            window?.ShowCategory("Buildings");
            _report["debugCategories"] = window?.Categories.ToArray();
        });
        WaitUntil(() => Flight.Site is { Done: true, CollisionStale: false, CollisionRebuilding: false } && Flight.Session!.FacilityCollisionReady, 420, "the collision world rebuilt for the level-2 research building");
        WaitSeconds(1.0);
        Do(() =>
        {
            var site = Flight.Site!;
            var names = site.CollisionWorld.Shapes.Select(s => s.Name).ToHashSet();
            _report["rndLevel2DrawnPrefabIsTier2"] = site.ChosenTierPrefabs[FacilityBuildings.ResearchAndDevelopment] == _catalogue.Nodes.First(n => n.Name == FacilityBuildings.ResearchAndDevelopment && n.Tiers is not null).Tiers!.Tier2;
            _report["rndLevel2WorldHasLevel2Bridge"] = names.Contains("col_RnD_bridg2");
            _report["rndLevel2WorldHasLevel3Bridge"] = names.Contains("col_Bridge_Mesh");
            Check(names.Contains("col_RnD_bridg2") && !names.Contains("col_Bridge_Mesh"), "the level-2 research building's collision world holds its own walkway bridge (and not the level-3 one)");
            MeasureColliders("colliderMeasureRndLevel2", "the level-2 research building");
        });
        WaitSeconds(1.0);
        Do(() => Shot("facilities-debug-buildings.png"));
        Do(() => Flight.OpenDebugWindow?.ShowCategory("Placement"));
        WaitSeconds(0.5);
        Do(() => Shot("facilities-debug-placement.png"));
        Do(() =>
        {
            Flight.CloseDebug();
            FrameShot();
        });
        WaitSeconds(1.0);
        Do(() => Shot("facilities-hub-rnd2-debug.png"));

        // I. Plan 737: the stock plane taxis under the level-2 walkway bridge (underside 3.76 m, the plane's hull 3.2 m): the facility sweep tests it by its parts' own boxes, so nothing stops it.
        // (The Aeris 4A needs the Spaceplane Hangar's higher limits: every building to level 3, the research building back to 2.)
        Do(() =>
        {
            Flight.Session!.Funds!.SetBalance(5_000_000.0, FundsReason.Cheat);
            SetEveryLevel(3);
            Levels.DebugSetLevel(FacilityBuildings.ResearchAndDevelopment, 2);
        });
        WaitUntil(() => Flight.Site is { Done: true, CollisionStale: false, CollisionRebuilding: false } && Flight.Session!.FacilityCollisionReady, 420, "the collision world rebuilt for the bridge walk");
        WaitSeconds(1.0);
        Do(() =>
        {
            var refusal = Flight.Session!.LaunchFacilityRefusalForCraftFile(InstallCraft("SPH", "Aeris 4A"), CraftFacility.Sph, SpawnSite.Runway);
            Check(Flight.LaunchCraftAt(InstallCraft("SPH", "Aeris 4A"), CraftFacility.Sph, SpawnSite.Runway), "the Aeris 4A runway launch must go ahead: " + refusal);
            _bridgeHits.Clear();
        });
        WaitSeconds(2.0);
        for (var step = 0; step <= 200; step++)
        {
            var z = -160.0 - step * 0.25;
            var shot = step == 100; // z -185: under the middle of the bridge
            DoThenWait(() =>
            {
                var session = Flight.Session!;
                var at = Flight.Site!.Frame.LocalToBodyFixed((-464f, 24.9f, (float)z));
                var (latitude, longitude, _) = Periapsis.Sim.Frames.BodyFixedFrame.ToSpherical(new Periapsis.Sim.Math.Vec3(at.X, at.Y, at.Z));
                if (!session.DebugLandOnSurface(session.PadBodyId, latitude * 180.0 / Math.PI, longitude * 180.0 / Math.PI, out var message))
                    Check(false, "the debug placement under the bridge was refused: " + message);
            }, 3);
            _steps.Add(() =>
            {
                if (Flight.Session!.FacilityProbe?.LastSweepHit is { } hit && hit.Contains("bridg", StringComparison.OrdinalIgnoreCase))
                    _bridgeHits.Add((z, hit));
                return true;
            });
            if (shot)
                Do(() => Shot("facilities-plane-under-bridge.png"));
        }
        Do(() =>
        {
            _report["planeUnderBridgeBridgeSweepHits"] = _bridgeHits.Count;
            Check(_bridgeHits.Count == 0, $"the stock plane taxiing under the level-2 bridge must not touch it: {_bridgeHits.Count} sweep hits, first {(_bridgeHits.Count > 0 ? _bridgeHits[0].ToString() : "")}");
        });
    }

    private readonly List<(double Z, string Hit)> _bridgeHits = new();

    /// <summary>Plan 734: every mesh collider against its drawn mesh; the walkway bridges must be within the tolerance of theirs.</summary>
    private void MeasureColliders(string key, string label)
    {
        var (report, bridgesWithin) = SiteCheck.MeasureColliders(Flight.Site!, GD.Print);
        _report[key] = report;
        Check(bridgesWithin, $"{label}: every walkway bridge's collider must be where its drawn mesh is");
    }

    private void Fail(string what)
    {
        _failures.Add(what);
        Finish();
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        FacilityLimitsTable.Current = FacilityLimitsTable.Default;
        _report["totalSeconds"] = Math.Round(_seconds, 1);
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-facilities.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] facilities scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
