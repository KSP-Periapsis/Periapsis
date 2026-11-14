// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Career;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>transfer</c> scenario (plan 758): the craft on the pad (<c>-craft</c>), the crew and resource transfer windows driven the way the player does. Crew: a crewed part's window offers
/// "Transfer crew: name", its press opens the destination window, a destination with a free seat moves the person (the seat map changes). Resources: a resource held by two parts, the
/// "Transfer resources" window, Out between two parts of one stage at the slider's rate (units conserved and moving at the rate), then a pair across a decoupler with the game's option on (the
/// buttons are greyed out with the reason and a start is refused) and with the research building at level 1 (the same). Pictures: <c>transfer-crew.png</c>, <c>transfer-crew-done.png</c>,
/// <c>transfer-resources.png</c>, <c>transfer-resources-running.png</c>, <c>transfer-resources-refused.png</c>. A craft without two crewed parts, or without a resource in two parts,
/// skips that half (and says so in the report).
/// </summary>
public sealed class TransferCheck
{
    public const string Scenario = "transfer";
    public const double ScenarioSeconds = 24.0;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly Hud _hud;
    private readonly VesselNodes _vessel;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly Action _finish;
    private readonly List<Dictionary<string, object?>> _steps = new();
    private readonly List<string> _failures = new();
    private string _stage = "start";
    private double _stageAt;
    private bool _done;
    private string _crewPart = "", _crewName = "", _resource = "", _a = "", _b = "";
    private string? _crossA, _crossB;
    private double _totalBefore;
    private double _movedAtShot;
    private double _aBefore;

    /// <summary>True when a held rule failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public TransferCheck(DemoFreePlaySession session, Hud hud, VesselNodes vessel, Action<string> saveShot, string outDir, Action finish)
    {
        _session = session;
        _hud = hud;
        _vessel = vessel;
        _saveShot = saveShot;
        _outDir = outDir;
        _finish = finish;
    }

    public void DriveBeforeStep(double t)
    {
    }

    private void Step(string name, bool ok, Dictionary<string, object?>? extra = null)
    {
        var row = extra ?? new Dictionary<string, object?>();
        row["step"] = name;
        row["ok"] = ok;
        _steps.Add(row);
        if (!ok)
            _failures.Add(name);
    }

    private void Go(string stage, double t)
    {
        _stage = stage;
        _stageAt = t;
    }

    private void Shot(string name) => _saveShot(System.IO.Path.Combine(_outDir, name));

    private PartWindows Windows => _hud.Windows!;

    private static void Press(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private IReadOnlyList<CraftAssemblyPart> Parts => _session.World.Vessels[0].AssemblyParts!;

    public void Sample(double t)
    {
        if (_done)
            return;
        switch (_stage)
        {
            case "start":
                if (t >= 1.0)
                    CrewOpen(t);
                break;
            case "crew-opened":
                if (t >= _stageAt + 0.6)
                    CrewMove(t);
                break;
            case "crew-done":
                if (t >= _stageAt + 0.6)
                {
                    Shot("transfer-crew-done.png");
                    Windows.CloseAll();
                    Go("crew-moved", t);
                }
                break;
            case "crew-moved":
                if (t >= _stageAt + 0.6)
                    ResourcesOpen(t);
                break;
            case "res-opened":
                if (t >= _stageAt + 0.6)
                    ResourcesStart(t);
                break;
            case "res-early":
                if (t >= _stageAt + 0.25)
                    ResourcesEarly(t);
                break;
            case "res-craft":
                if (t >= _stageAt + 0.6)
                    ResourcesCraft(t);
                break;
            case "res-hover":
                if (t >= _stageAt + 0.5)
                    ResourcesHover(t);
                break;
            case "res-stopped":
                if (t >= _stageAt + 0.5)
                    ResourcesStopped(t);
                break;
            case "res-running":
                if (t >= _stageAt + 2.0)
                    ResourcesRun(t);
                break;
            case "res-ran":
                if (t >= _stageAt + 0.6)
                    Refusals(t);
                break;
            case "refused":
                if (t >= _stageAt + 1.0)
                    End();
                break;
        }
    }

    // ── crew ─────────────────────────────────────────────────────────────────────────────────────

    private void CrewOpen(double t)
    {
        var crew = _session.World.Vessels[0].Crew;
        // Every part with seats: is its hatch blocked (and by which part)? A stock craft's hatches are not all blocked: the rule is only worth having when most are clear.
        var hatchRows = Parts.Where(p => _session.CrewCapacityOf(p.PartName) > 0)
            .Select(p => new Dictionary<string, object?> { ["part"] = p.PartInstanceId, ["blockedBy"] = _session.HatchBlocker(0, p.PartInstanceId) }).ToList();
        _steps.Add(new Dictionary<string, object?> { ["step"] = "hatches-of-every-crewed-part", ["ok"] = true, ["parts"] = hatchRows });
        // A full craft has no free seat: the last person of the last part with two or more steps out of the way (the roster keeps them), so one seat is free and the others are full.
        if (crew is not null && crew.LastOrDefault(kv => kv.Value.Count >= 2) is { Key: not null } crowded)
        {
            var map = new Dictionary<string, IReadOnlyList<string>>(crew, StringComparer.Ordinal) { [crowded.Key] = crowded.Value.Take(crowded.Value.Count - 1).ToList() };
            _session.World.SetCrew(0, map);
            crew = map;
        }
        var seated = crew?.Where(kv => kv.Value.Count > 0).ToList();
        var chosen = seated?.Select(kv => (Part: kv.Key, Name: kv.Value[0], Targets: _session.CrewTransferTargets(0, kv.Value[0], includeFull: true)))
            .FirstOrDefault(c => c.Targets.Count > 0);
        if (chosen is null || chosen.Value.Part is null)
        {
            Step("crew", true, new Dictionary<string, object?> { ["skipped"] = "no person with another part that has seats", ["seatedParts"] = seated?.Count ?? 0 });
            Go("crew-moved", t - 1.0);
            return;
        }
        (_crewPart, _crewName, _) = chosen.Value;
        var opened = Windows.Open(0, _crewPart, new Vector2(40, 140));
        var window = Windows.Find(0, _crewPart);
        var button = window?.ButtonFor(DemoFreePlaySession.ActionTransferCrewPrefix + _crewName);
        Step("crew-window", opened == "opened" && button is { Disabled: false }, new Dictionary<string, object?>
        {
            ["opened"] = opened, ["buttonText"] = button?.Text, ["enabled"] = button is { Disabled: false }, ["buttons"] = window is null ? "" : string.Join(",", window.ButtonIds),
        });
        Press(button);
        Go("crew-opened", t);
    }

    private void CrewMove(double t)
    {
        var transfer = Windows.CrewTransfer;
        if (transfer is null)
        {
            Step("crew-destination-window", false, new Dictionary<string, object?> { ["error"] = "the crew transfer window did not open" });
            Go("crew-moved", t);
            return;
        }
        var listed = transfer.Buttons.Select(b => new Dictionary<string, object?> { ["text"] = b.Text, ["disabled"] = b.Disabled, ["tooltip"] = b.TooltipText }).ToList();
        var blockers = _session.CrewTransferTargets(0, _crewName, includeFull: true)
            .Select(c => new Dictionary<string, object?> { ["part"] = c.PartId, ["blockedBy"] = _session.HatchBlocker(0, c.PartId), ["sourceBlockedBy"] = _session.HatchBlocker(0, _crewPart) }).ToList();
        var enabled = _session.CrewTransferTargets(0, _crewName).FirstOrDefault(c => _session.CrewTransferRefusal(0, _crewName, c.PartId) is null);
        var button = enabled.PartId is null ? null : transfer.ButtonFor(enabled.PartId);
        Step("crew-destination-window", transfer.Buttons.Count > 0 && button is { Disabled: false }, new Dictionary<string, object?> { ["listed"] = listed, ["hatches"] = blockers, ["prompt"] = transfer.CrewName });
        Shot("transfer-crew.png");
        var before = _session.World.Vessels[0].Crew!;
        Press(button);
        var after = _session.World.Vessels[0].Crew!;
        var inDestination = enabled.PartId is not null && after.TryGetValue(enabled.PartId, out var seats) && seats.Contains(_crewName);
        var leftSource = !after.TryGetValue(_crewPart, out var old) || !old.Contains(_crewName);
        var total = after.Values.Sum(v => v.Count);
        Step("crew-moved", inDestination && leftSource && total == before.Values.Sum(v => v.Count) && Windows.CrewTransfer is null, new Dictionary<string, object?>
        {
            ["person"] = _crewName, ["from"] = _crewPart, ["to"] = enabled.PartId, ["inDestination"] = inDestination, ["leftSource"] = leftSource, ["seatedBefore"] = before.Values.Sum(v => v.Count), ["seatedAfter"] = total,
            ["windowClosed"] = Windows.CrewTransfer is null,
        });
        Windows.RefreshNow(); // the part window shows who sits where now
        Go("crew-done", t);
    }

    // ── resources ────────────────────────────────────────────────────────────────────────────────

    private void ResourcesOpen(double t)
    {
        Windows.CloseAll();
        var inv = _session.World.Vessels[0].Inventory;
        if (inv is null)
        {
            Step("resources", true, new Dictionary<string, object?> { ["skipped"] = "no inventory" });
            Go("refused", t - 1.0);
            return;
        }
        // A resource two parts hold, and a pair of its holders in one stage with fuel to give and room to take (the destination is made half full first).
        var found = false;
        var bestAmount = 0.0;
        var bestSame = false;
        foreach (var part in Parts)
        {
            foreach (var resource in ResourceTransfer.MovableResources(inv, part.PartInstanceId))
            {
                var holders = Parts.Where(p => ResourceTransfer.Held(inv, resource, p.PartInstanceId).Capacity > 0).Select(p => p.PartInstanceId).ToList();
                foreach (var other in holders)
                {
                    if (other == part.PartInstanceId)
                        continue;
                    var path = _session.TransferPathBetween(0, part.PartInstanceId, other);
                    var give = ResourceTransfer.Held(inv, resource, part.PartInstanceId).Amount;
                    // Plan 1409: a pair with one display name is the better case (the rows then differ only by their number).
                    var same = part.PartName == Parts.First(p => p.PartInstanceId == other).PartName;
                    if (path.IsLocal && give > 5 && ((same && !bestSame) || (same == bestSame && give > bestAmount)))
                    {
                        (_resource, _a, _b, found, bestAmount, bestSame) = (resource, part.PartInstanceId, other, true, give, same);
                    }
                    if (_crossA is null && path.CrossesDecoupler && path.BlockedByCrossfeed && ResourceTransfer.Held(inv, resource, part.PartInstanceId).Amount > 5)
                        (_crossA, _crossB) = (part.PartInstanceId, other);
                }
            }
        }
        if (!found)
        {
            Step("resources", true, new Dictionary<string, object?> { ["skipped"] = "no resource held by two parts of one stage" });
            Go("res-ran", t - 1.0);
            return;
        }
        // Make room: take the destination to a third of its capacity (the units go nowhere: the check measures the pair, not the vessel).
        var tanks = inv.Tanks.ToArray();
        for (var i = 0; i < tanks.Length; i++)
            if (tanks[i].OwnerPartInstanceId == _b && (tanks[i].Definition.Name == _resource || (_resource == ResourceTransfer.Combined && tanks[i].Definition.Name is "LiquidFuel" or "Oxidizer")))
                tanks[i] = tanks[i].WithAmount(tanks[i].MaxAmount / 3.0);
        _session.World.ReplaceInventory(0, inv.WithTanks(tanks));
        var opened = Windows.Open(0, _a, new Vector2(40, 140));
        var window = Windows.Find(0, _a);
        var button = window?.ButtonFor(DemoFreePlaySession.ActionTransferResources);
        Step("resources-window", opened == "opened" && button is { Disabled: false }, new Dictionary<string, object?>
        {
            ["resource"] = _resource, ["from"] = _a, ["to"] = _b, ["buttonText"] = button?.Text, ["enabled"] = button is { Disabled: false }, ["crossingPair"] = _crossA,
        });
        Press(button);
        Go("res-opened", t);
    }

    private void ResourcesStart(double t)
    {
        var window = Windows.ResourceTransfer;
        if (window is null)
        {
            Step("resources-transfer-window", false, new Dictionary<string, object?> { ["error"] = "the resource transfer window did not open" });
            Go("res-ran", t);
            return;
        }
        window.Choose(_resource);
        var inv = _session.World.Vessels[0].Inventory!;
        _totalBefore = Total(inv);
        _aBefore = ResourceTransfer.Held(inv, _resource, _a).Amount;
        var outButton = window.OutButton(_b);
        Step("resources-transfer-window", outButton is { Disabled: false }, new Dictionary<string, object?>
        {
            ["partners"] = window.PartnerIds.Count, ["outEnabled"] = outButton is { Disabled: false }, ["resource"] = window.Resource, ["status"] = window.StatusText,
        });
        Shot("transfer-resources.png");
        Step("same-named-rows-tell-apart", window.LabelOf(_a) != window.LabelOf(_b), new Dictionary<string, object?>
        {
            ["a"] = window.LabelOf(_a), ["b"] = window.LabelOf(_b), ["sameDisplayName"] = _session.GetPartInfo(0, _a)?.DisplayName == _session.GetPartInfo(0, _b)?.DisplayName,
        });
        // Plan 1409: the cursor on Out marks this part as the source and the partner as the target.
        outButton?.EmitSignal(Control.SignalName.MouseEntered);
        Go("res-hover", t);
    }

    private void ResourcesHover(double t)
    {
        var window = Windows.ResourceTransfer!;
        var (from, to) = MarkedParts();
        Step("hover-marks-source-and-target-on-the-craft", from.SetEquals(new[] { _a }) && to.SetEquals(new[] { _b }), new Dictionary<string, object?>
        {
            ["from"] = string.Join(",", from), ["to"] = string.Join(",", to), ["expectedFrom"] = _a, ["expectedTo"] = _b,
        });
        Shot("transfer-highlight-hover.png");
        _hud.Visible = false; // the craft alone, source orange and target green
        Go("res-craft", t);
    }

    private void ResourcesCraft(double t)
    {
        Shot("transfer-highlight-craft.png");
        _hud.Visible = true;
        var window = Windows.ResourceTransfer!;
        window.OutButton(_b)?.EmitSignal(Control.SignalName.MouseExited);
        window.RateSlider.Value = 0.5;
        Press(window.OutButton(_b));
        var running = _session.ActiveResourceTransfers.Count == 1 && _session.ActiveResourceTransfers[0].RateFraction is > 0.49 and < 0.51;
        Step("resources-started-at-the-sliders-rate", running, new Dictionary<string, object?> { ["running"] = _session.ActiveResourceTransfers.Count, ["rate"] = window.RateFraction });
        Go("res-early", t);
    }

    private void ResourcesEarly(double t)
    {
        // Plan 1409: while the transfer runs (the destination is a third full, so it fills within a second or two) the craft shows the pair.
        var (from, to) = MarkedParts();
        Step("running-transfer-marks-source-and-target-on-the-craft", _session.ActiveResourceTransfers.Count == 1 && from.SetEquals(new[] { _a }) && to.SetEquals(new[] { _b }), new Dictionary<string, object?>
        {
            ["from"] = string.Join(",", from), ["to"] = string.Join(",", to), ["expectedFrom"] = _a, ["expectedTo"] = _b, ["running"] = _session.ActiveResourceTransfers.Count,
        });
        Shot("transfer-highlight-running.png");
        Go("res-running", _stageAt);
    }

    /// <summary>The ids of the parts drawn as a transfer's source and target now (read from the part nodes, not from the window).</summary>
    private (HashSet<string> From, HashSet<string> To) MarkedParts()
    {
        var from = new HashSet<string>(StringComparer.Ordinal);
        var to = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < _vessel.HeatTints.Count && i < _vessel.PartIds.Count; i++)
        {
            switch (_vessel.HeatTints[i]?.Mark)
            {
                case PartHeatNodes.TransferMark.From: from.Add(_vessel.PartIds[i]); break;
                case PartHeatNodes.TransferMark.To: to.Add(_vessel.PartIds[i]); break;
            }
        }
        return (from, to);
    }

    private static double Total(ResourceInventory inv) => inv.Tanks.Where(tank => tank.Definition.Name != "ElectricCharge").Sum(tank => tank.Amount * tank.Definition.DensityKgPerUnit);

    private void ResourcesRun(double t)
    {
        var inv = _session.World.Vessels[0].Inventory!;
        var window = Windows.ResourceTransfer;
        var aNow = ResourceTransfer.Held(inv, _resource, _a).Amount;
        _movedAtShot = _aBefore - aNow;
        // About 2 s at half of 20 units a second: 20 units (less when the source or the destination ran out, which the amounts of the pair say).
        var (bAmount, bCapacity) = ResourceTransfer.Held(inv, _resource, _b);
        var expected = System.Math.Min(ResourceTransfer.RateUnitsPerSecond * 0.5 * (t - _stageAt), System.Math.Min(_aBefore, bCapacity - bCapacity / 3.0));
        Step("resources-moved-at-the-rate-conserving-mass", System.Math.Abs(_movedAtShot - expected) < 0.2 * expected + 0.5 && System.Math.Abs(Total(inv) - _totalBefore) < 1e-6, new Dictionary<string, object?>
        {
            ["moved"] = System.Math.Round(_movedAtShot, 2), ["expected"] = System.Math.Round(expected, 2), ["massBeforeKg"] = System.Math.Round(_totalBefore, 4), ["massNowKg"] = System.Math.Round(Total(inv), 4),
            ["destination"] = System.Math.Round(bAmount, 2), ["stillRunning"] = _session.ActiveResourceTransfers.Count, ["stopButton"] = window?.StopButton(_resource) is not null,
        });
        Shot("transfer-resources-running.png");
        // Plan 1668: the Stop button is a real button (it collapsed to about 5 px), and the lit button of the running transfer stops it.
        var stopButton = window?.StopButton(_resource);
        var stopWidth = stopButton?.Size.X ?? 0f;
        var textWidth = stopButton is null ? 0f : stopButton.GetThemeFont("font").GetStringSize(stopButton.Text, HorizontalAlignment.Left, -1, stopButton.GetThemeFontSize("font_size")).X;
        Step("stop-button-has-a-button-width", stopWidth >= UiTheme.Px(UiTheme.ActionButtonHeight * 2f) && stopWidth >= textWidth, new Dictionary<string, object?>
        {
            ["width"] = System.Math.Round(stopWidth, 1), ["textWidth"] = System.Math.Round(textWidth, 1), ["minimum"] = System.Math.Round(UiTheme.Px(UiTheme.ActionButtonHeight * 2f), 1),
        });
        var outLit = window?.OutButton(_b)?.ButtonPressed == true && window.InButton(_b)?.ButtonPressed == false;
        Step("running-transfer-button-is-lit", outLit);
        Press(window?.OutButton(_b));
        Step("lit-button-pressed-again-stops-the-transfer", _session.ActiveResourceTransfers.Count == 0 && window?.OutButton(_b)?.ButtonPressed == false,
            new Dictionary<string, object?> { ["stillRunning"] = _session.ActiveResourceTransfers.Count });
        Press(window?.InButton(_b));
        var inRunning = _session.ActiveResourceTransfers.Count == 1 && _session.ActiveResourceTransfers[0].FromPartId == _b && window?.InButton(_b)?.ButtonPressed == true;
        Step("in-starts-the-reverse-transfer-lit", inRunning, new Dictionary<string, object?> { ["running"] = _session.ActiveResourceTransfers.Count });
        Press(window?.StopButton(_resource));
        Step("resources-stopped", _session.ActiveResourceTransfers.Count == 0 && window?.InButton(_b)?.ButtonPressed == false);
        Go("res-stopped", t);
    }

    private void ResourcesStopped(double t)
    {
        var (from, to) = MarkedParts();
        Step("marks-cleared-after-stop", from.Count == 0 && to.Count == 0, new Dictionary<string, object?> { ["from"] = from.Count, ["to"] = to.Count });
        Go("res-ran", t);
    }

    // ── refusals ─────────────────────────────────────────────────────────────────────────────────

    private void Refusals(double t)
    {
        Windows.CloseAll();
        Windows.CloseResourceTransfer();
        if (_crossA is null || _crossB is null)
        {
            Step("refusals", true, new Dictionary<string, object?> { ["skipped"] = "no pair of parts across a decoupler that blocks crossfeed in this craft" });
            Go("refused", t - 1.0);
            return;
        }
        // The game's option on: the pair across the decoupler is refused.
        var difficulty = _session.Difficulty.Clone();
        difficulty.ResourceTransferObeysCrossfeed = true;
        _session.Difficulty = difficulty;
        var inv = _session.World.Vessels[0].Inventory!;
        var resource = ResourceTransfer.MovableResources(inv, _crossA).First(r => ResourceTransfer.Held(inv, r, _crossB).Capacity > 0);
        Windows.Open(0, _crossA, new Vector2(40, 140));
        Press(Windows.Find(0, _crossA)?.ButtonFor(DemoFreePlaySession.ActionTransferResources));
        var window = Windows.ResourceTransfer;
        window?.Choose(resource);
        var outButton = window?.OutButton(_crossB);
        var start = _session.StartResourceTransfer(0, resource, _crossA, _crossB);
        Step("option-on-refuses-across-a-decoupler", outButton is { Disabled: true } && start is not null, new Dictionary<string, object?>
        {
            ["outDisabled"] = outButton?.Disabled, ["tooltip"] = outButton?.TooltipText, ["start"] = start, ["running"] = _session.ActiveResourceTransfers.Count,
        });
        Shot("transfer-resources-refused.png");
        // The option off, the research building at level 1 in a career game: refused with the upgrade text.
        difficulty.ResourceTransferObeysCrossfeed = false;
        _session.Difficulty = difficulty;
        var allowed = _session.ResourceTransferRulesRefusal(0, _crossA, _crossB);
        var state = CareerState.ForNewGame("Career", DifficultyPresets.ForMode("Career"));
        _session.Facilities = new FacilityLevels("Career", state, 3, FacilityPrices.Of(new Dictionary<string, double[]>()), null, null, FacilityLimitsTable.Default);
        var gated = _session.ResourceTransferRulesRefusal(0, _crossA, _crossB);
        var local = _session.ResourceTransferRulesRefusal(0, _a, _b);
        Step("career-gate-refuses-across-a-decoupler-not-within-a-stage", allowed is null && gated is not null && local is null, new Dictionary<string, object?>
        {
            ["optionOffNoGate"] = allowed, ["level1"] = gated, ["sameStageLevel1"] = local,
        });
        Windows.CloseResourceTransfer();
        Go("refused", t);
    }

    private void End()
    {
        _done = true;
        Windows.CloseAll();
        _finish();
    }

    public object Report()
    {
        Failed |= _failures.Count > 0;
        return new Dictionary<string, object?>
        {
            ["transfer"] = new Dictionary<string, object?>
            {
                ["passed"] = _failures.Count == 0,
                ["failures"] = _failures,
                ["steps"] = _steps,
                ["crewed"] = string.Join(", ", _session.World.Vessels[0].Crew?.Select(kv => kv.Key + "=" + string.Join("/", kv.Value)) ?? Array.Empty<string>()),
                ["culture"] = CultureInfo.InvariantCulture.Name,
            },
        };
    }
}
