// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The measurements of the harness scenario <c>staging</c> (plan 267). Full throttle on the pad, one stage request at
/// <see cref="FirstStageAtSeconds"/> and another at <see cref="SecondStageAtSeconds"/>, sent as the Space key sends them
/// (<see cref="FlightControls.StageRequested"/>). Every frame the drawn cards are compared with the rows <c>BuildStageStack</c> gave the snapshot:
/// same count, same stage numbers in the same order, the active card is the row that fires next, the delta-v text is the shared rule applied to
/// the row's number, the tile count is the row's icon group count. At each stage request the report records the cards before and after, so the
/// card that moved to active, the stage that fired and whether its tiles are still there can be read.
/// </summary>
public sealed class StagingCheck
{
    public const double FirstStageAtSeconds = 1.0;
    public const double SecondStageAtSeconds = 3.5;
    public const double EndSeconds = 6.0;
    private const double ShotBeforeSeconds = 0.5;

    private readonly DemoFreePlaySession _session;
    private readonly Hud _hud;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly List<Dictionary<string, object?>> _events = new();
    private int _requests;
    private bool _shotTaken;
    private bool _pendingAfter;
    private Dictionary<string, object?>? _beforeSnapshot;
    private int _frames;
    private int _mismatchFrames;
    private string? _firstMismatch;
    private bool _done;
    private int _cradleVessels;
    private double _cradleKg;
    // Plan 1534: the generic debris spawn (a part's named objects leaving as a debris vessel): vessels made, their mass, the object names, and the part's mass before and after.
    private int _jettisonVessels;
    private double _jettisonKg;
    private string? _jettisonNames;
    private string? _jettisonedPart;
    private double _jettisonedPartKgNow;
    private string? _releasedPart;
    private double _releasedPartKgNow;
    private readonly Dictionary<string, double> _partKgMax = new(StringComparer.Ordinal);

    /// <summary>True when a measured value is outside its tolerance (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    /// <summary>True once the scenario's own end was reached.</summary>
    public bool Done => _done;

    public StagingCheck(DemoFreePlaySession session, Hud hud, Action finish, Action<string> saveShot, string outDir)
    {
        _session = session;
        _hud = hud;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    /// <summary>Sets the controls for the next step (full throttle, the two stage requests).</summary>
    public void DriveBeforeStep(double t)
    {
        var stage = _requests == 0 && t >= FirstStageAtSeconds || _requests == 1 && t >= SecondStageAtSeconds;
        if (stage)
        {
            _requests++;
            _beforeSnapshot = Describe();
            _pendingAfter = true;
        }
        var previous = _session.CurrentControls;
        _session.SetControls(new FlightControls(1.0, previous.Attitude, StageRequested: stage));
    }

    /// <summary>Samples after the HUD was refreshed for this step.</summary>
    public void Sample(double t)
    {
        if (_done || _hud.Stack is not { } stack || _session.BuildFlightHudSnapshot() is not { } snapshot)
            return;
        var rows = snapshot.StageStack ?? Array.Empty<StageStackRow>();
        var cards = stack.Cards;
        _frames++;
        var problem = Compare(rows, cards);
        if (problem is not null)
        {
            _mismatchFrames++;
            _firstMismatch ??= $"t={t:F2}: {problem}";
        }

        SampleDebris(t);
        SampleCradle();

        if (!_shotTaken && t >= ShotBeforeSeconds)
        {
            _shotTaken = true;
            _saveShot(System.IO.Path.Combine(_outDir, "staging-before.png"));
        }
        if (_pendingAfter && _beforeSnapshot is not null)
        {
            // The stage request was consumed by the step that just ran; the HUD above already shows its result.
            _pendingAfter = false;
            var after = Describe();
            var ev = new Dictionary<string, object?>
            {
                ["atSeconds"] = Math.Round(t, 3),
                ["before"] = _beforeSnapshot,
                ["after"] = after,
            };
            var beforeActive = (int)_beforeSnapshot["activeStage"]!;
            var afterActive = (int)after["activeStage"]!;
            ev["activeCardMoved"] = afterActive < beforeActive;
            ev["firedStage"] = beforeActive;
            var beforeCards = (List<Dictionary<string, object?>>)_beforeSnapshot["cards"]!;
            var afterCards = (List<Dictionary<string, object?>>)after["cards"]!;
            var firedBefore = beforeCards.FirstOrDefault(c => (int)c["stage"]! == beforeActive);
            var firedAfter = afterCards.FirstOrDefault(c => (int)c["stage"]! == beforeActive);
            ev["firedCardTilesBefore"] = firedBefore?["tiles"];
            ev["firedCardTilesAfter"] = firedAfter?["tiles"];
            ev["firedCardGone"] = firedAfter is null;
            ev["cardCountBefore"] = beforeCards.Count;
            ev["cardCountAfter"] = afterCards.Count;
            Failed |= afterActive >= beforeActive;
            _events.Add(ev);
            _saveShot(System.IO.Path.Combine(_outDir, $"staging-after-{_events.Count}.png"));
        }

        if (t >= EndSeconds)
        {
            _done = true;
            _finish();
        }
    }

    // Plan 608: what the debris does after separation: its attitude turns away from the one it left with (the aerodynamic torque and the decoupler's push), and its rate.
    private sealed class DebrisTrack
    {
        public string Name = "";
        public Periapsis.Sim.Math.Quat First;
        public double FirstSeenSeconds;
        public double MaxOmega, LastOmega, MaxTurnDegrees, LastTurnDegrees;
        public int Parts;
    }

    private readonly Dictionary<string, DebrisTrack> _debris = new();

    /// <summary>
    /// Plan 1070: a capsule's cradle is a debris vessel of the sim. Every frame: the vessels whose one part is a released cradle, its mass, and for the primary's part that released one
    /// the part's mass before (the most seen) and now.
    /// </summary>
    private void SampleCradle()
    {
        var vessels = _session.World.Vessels;
        var count = 0;
        for (var i = DemoFreePlaySession.PrimaryVesselIndex + 1; i < vessels.Count; i++)
        {
            if (vessels[i].AssemblyParts is { } parts && parts.Any(p => p.CradleOnly is true))
            {
                count++;
                _cradleKg = parts.Where(p => p.CradleOnly is true).Sum(p => p.MassKg ?? 0.0);
            }
        }
        _cradleVessels = Math.Max(_cradleVessels, count);
        var shed = 0;
        for (var i = DemoFreePlaySession.PrimaryVesselIndex + 1; i < vessels.Count; i++)
        {
            if (vessels[i].AssemblyParts is { } shedParts && shedParts.FirstOrDefault(p => p.JettisonOnly is not null) is { JettisonOnly: { } names } piece)
            {
                shed++;
                _jettisonKg = piece.MassKg ?? 0.0;
                _jettisonNames = names;
            }
        }
        _jettisonVessels = Math.Max(_jettisonVessels, shed);
        if (vessels.Count > DemoFreePlaySession.PrimaryVesselIndex && vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts is { } own)
            foreach (var p in own)
            {
                if (p.JettisonedObjects is not null)
                {
                    _jettisonedPart = p.PartInstanceId;
                    _jettisonedPartKgNow = p.MassKg ?? 0.0;
                }
            }
        if (vessels.Count > DemoFreePlaySession.PrimaryVesselIndex && vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts is { } primary)
        {
            foreach (var p in primary)
            {
                var kg = p.MassKg ?? 0.0;
                _partKgMax[p.PartInstanceId] = _partKgMax.TryGetValue(p.PartInstanceId, out var seen) ? Math.Max(seen, kg) : kg;
                if (p.CradleReleased is true)
                {
                    _releasedPart = p.PartInstanceId;
                    _releasedPartKgNow = kg;
                }
            }
        }
    }

    /// <summary>Plan 1534: how many model objects named by the released set (<c>JettisonOnly</c> of the debris piece) are in the scene and drawn (<paramref name="visible"/>) or hidden.</summary>
    private int JettisonNodes(bool? visible)
    {
        var names = (_jettisonNames ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var count = 0;
        void Walk(Godot.Node node)
        {
            if (node is Godot.Node3D n3 && n3.HasMeta(ModelBuilder.ModelNodeNameMeta) && names.Contains(new GodotClipTree().NameOf(n3)) && (visible is null || n3.IsVisibleInTree() == visible))
                count++;
            foreach (var child in node.GetChildren())
                Walk(child);
        }
        Walk(_hud.GetTree().Root);
        return count;
    }

    /// <summary>How many cradle objects (the <c>Jettison</c> node of a KV capsule's model) are in the scene and drawn (<paramref name="visible"/>) or not.</summary>
    private int CradleNodes(bool visible) =>
        _hud.GetTree().Root.FindChildren("Jettison", "Node3D", true, false).Count(n => n is Godot.Node3D node && node.IsVisibleInTree() == visible);

    /// <summary>
    /// The meshes drawn in the capsule models of the first debris vessel (<paramref name="primary"/> false) or the controlled vessel: those under the cradle object (<paramref name="underCradle"/>)
    /// or any other. The cradle piece must draw only the first kind; the capsule none of it.
    /// </summary>
    private int CradlePieceMeshes(bool underCradle, bool primary = false)
    {
        var holder = _hud.GetTree().Root.FindChildren(primary ? "Vessel" : "OtherVessel", "Node3D", true, false).FirstOrDefault();
        var count = 0;
        void Walk(Godot.Node node, bool inside)
        {
            if (node is Godot.Node3D n3 && !n3.IsVisibleInTree())
                return;
            inside |= node.Name == "Jettison";
            if (node is Godot.MeshInstance3D && inside == underCradle)
                count++;
            foreach (var child in node.GetChildren())
                Walk(child, inside);
        }
        if (holder?.FindChild("kv*Pod", true, false) is { } pod)
            Walk(pod, false);
        return count;
    }

    private void SampleDebris(double t)
    {
        var vessels = _session.World.Vessels;
        for (var i = DemoFreePlaySession.PrimaryVesselIndex + 1; i < vessels.Count; i++)
        {
            var v = vessels[i];
            if (v.AssemblyParts is not { Count: > 0 } parts)
                continue;
            var key = parts[0].PartInstanceId + "|" + (v.Vessel.Name ?? "");
            var attitude = v.Attitude ?? Periapsis.Sim.Math.Quat.Identity;
            if (!_debris.TryGetValue(key, out var track))
                _debris[key] = track = new DebrisTrack { Name = v.Vessel.Name ?? "", First = attitude, FirstSeenSeconds = t, Parts = parts.Count };
            var omega = v.AngularVelocity?.Magnitude ?? 0.0;
            var delta = (attitude * track.First.Inverse).Normalized;
            var turn = 2.0 * Math.Acos(Math.Clamp(Math.Abs(delta.W), 0.0, 1.0)) * 180.0 / Math.PI;
            track.MaxOmega = Math.Max(track.MaxOmega, omega);
            track.LastOmega = omega;
            track.MaxTurnDegrees = Math.Max(track.MaxTurnDegrees, turn);
            track.LastTurnDegrees = turn;
        }
    }

    /// <summary>The comparison of one frame: null when the cards equal the rows, else what differs.</summary>
    private static string? Compare(IReadOnlyList<StageStackRow> rows, IReadOnlyList<StageStackView.CardState> cards)
    {
        if (rows.Count != cards.Count)
            return $"card count {cards.Count} vs rows {rows.Count}";
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var card = cards[i];
            if (card.Stage != row.Stage)
                return $"card {i} stage {card.Stage} vs row {row.Stage}";
            if (card.Active != row.IsNextStageToFire)
                return $"card {i} (stage {row.Stage}) active {card.Active} vs row {row.IsNextStageToFire}";
            var expected = "Δv " + HudText.FormatStageDeltaV(row.DeltaVMetresPerSecond);
            if (card.DeltaVText != expected)
                return $"card {i} text '{card.DeltaVText}' vs '{expected}'";
            var groups = row.IconGroups?.Count ?? 0;
            if (card.TileCount != groups)
                return $"card {i} tiles {card.TileCount} vs groups {groups}";
            // Plan 1540: the bar is the Δv left over the stage's Δv (to the bar's three decimals), not a fuel share.
            if (card.FuelBarShown && Math.Abs(card.FuelFraction - (row.DeltaVFraction ?? row.FuelFraction)) > 0.002)
                return $"card {i} (stage {row.Stage}) bar {card.FuelFraction:F3} vs Δv fraction {(row.DeltaVFraction ?? row.FuelFraction):F3}";
        }
        return null;
    }

    private Dictionary<string, object?> Describe()
    {
        var rows = _session.BuildFlightHudSnapshot()?.StageStack ?? Array.Empty<StageStackRow>();
        var cards = _hud.Stack!.Cards;
        var active = cards.FirstOrDefault(c => c.Active);
        return new Dictionary<string, object?>
        {
            ["activeStage"] = cards.Any(c => c.Active) ? active.Stage : -1,
            ["sessionCurrentStage"] = _session.CurrentStage,
            ["cards"] = cards.Select(c => new Dictionary<string, object?>
            {
                ["stage"] = c.Stage, ["active"] = c.Active, ["deltaV"] = c.DeltaVText, ["tiles"] = c.TileCount, ["fuelBar"] = c.FuelBarShown, ["barValue"] = Math.Round(c.FuelFraction, 3),
            }).ToList(),
            ["simRows"] = rows.Select(r => new Dictionary<string, object?>
            {
                ["stage"] = r.Stage, ["next"] = r.IsNextStageToFire, ["deltaVMetresPerSecond"] = Math.Round(r.DeltaVMetresPerSecond, 3),
                ["deltaVFraction"] = r.DeltaVFraction is { } f ? Math.Round(f, 3) : null, ["fuelFraction"] = Math.Round(r.FuelFraction, 3),
                ["iconGroups"] = r.IconGroups?.Count ?? 0, ["burning"] = r.BurningEngineCount,
            }).ToList(),
        };
    }

    /// <summary>The report object for the JSON.</summary>
    public object Report()
    {
        var pass = _mismatchFrames == 0 && _frames > 0 && _events.Count == 2 && !Failed;
        Failed |= !pass;
        return new Dictionary<string, object?>
        {
            ["framesCompared"] = _frames,
            ["framesWithMismatch"] = _mismatchFrames,
            ["firstMismatch"] = _firstMismatch,
            ["stageRequests"] = _events.Count,
            ["cradlePieceMeshesDrawn"] = CradlePieceMeshes(underCradle: true),
            ["cradlePieceMeshesDrawnElsewhere"] = CradlePieceMeshes(underCradle: false),
            ["capsuleMeshesDrawnUnderCradle"] = CradlePieceMeshes(underCradle: true, primary: true),
            ["cradleNodesDrawn"] = CradleNodes(visible: true),
            ["cradleNodesHidden"] = CradleNodes(visible: false),
            ["cradleDebrisVessels"] = _cradleVessels,
            ["cradleDebrisKg"] = Math.Round(_cradleKg, 3),
            ["capsulePartKgBefore"] = _releasedPart is not null && _partKgMax.TryGetValue(_releasedPart, out var before) ? Math.Round(before, 3) : null,
            ["capsulePartKgAfter"] = _releasedPart is not null ? Math.Round(_releasedPartKgNow, 3) : null,
            ["jettisonDebrisVessels"] = _jettisonVessels,
            ["jettisonDebrisKg"] = Math.Round(_jettisonKg, 3),
            ["jettisonObjectNames"] = _jettisonNames,
            ["jettisonedPartKgBefore"] = _jettisonedPart is not null && _partKgMax.TryGetValue(_jettisonedPart, out var kgBefore) ? Math.Round(kgBefore, 3) : null,
            ["jettisonedPartKgAfter"] = _jettisonedPart is not null ? Math.Round(_jettisonedPartKgNow, 3) : null,
            ["jettisonObjectsInScene"] = _jettisonNames is null ? null : JettisonNodes(null),
            ["jettisonObjectsDrawn"] = _jettisonNames is null ? null : JettisonNodes(true),
            ["jettisonObjectsHidden"] = _jettisonNames is null ? null : JettisonNodes(false),
            ["events"] = _events,
            ["final"] = Describe(),
            ["debris"] = _debris.Values.Select(d => new Dictionary<string, object?>
            {
                ["name"] = d.Name, ["parts"] = d.Parts, ["firstSeenSeconds"] = Math.Round(d.FirstSeenSeconds, 3),
                ["maxOmegaRadPerSecond"] = Math.Round(d.MaxOmega, 4), ["lastOmegaRadPerSecond"] = Math.Round(d.LastOmega, 4),
                ["maxTurnDegrees"] = Math.Round(d.MaxTurnDegrees, 2), ["lastTurnDegrees"] = Math.Round(d.LastTurnDegrees, 2),
            }).ToList(),
            ["pass"] = pass,
        };
    }
}
