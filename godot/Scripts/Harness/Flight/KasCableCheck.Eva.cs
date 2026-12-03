// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.ModHost.Native;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2125 (<c>PERIAPSIS_KAS_EVA=1</c> with <c>-harness kas-cable -mods KAS -craft &lt;a pod with a KAS winch&gt;</c>): a person on EVA takes the winch's cable
/// connector, carries it with the cable paying out behind them and plugs it into the socket (<c>KAS.JS1</c>) of a second craft, in the real head: the go-outside key, the
/// walking keys and the pick-up key go through <see cref="FlightInput"/> and <see cref="ExternalInputForwarder"/> as a player's do; the part window's buttons are the
/// session's own rows. Every step reads the link state, the rest length and the drawn cable back; <c>kas-eva.json</c> holds them and the verdict, and the run exits 1
/// when a step did not hold. <c>PERIAPSIS_KAS_EVA_NEGATIVE=1</c> leaves the grab out: the plug is then not offered and the check must fail (it is not vacuous).
/// The run wants <c>-sun-elevation 70</c> for the picture.
/// </summary>
public sealed partial class KasCableCheck
{
    public static readonly bool EvaMode = Environment.GetEnvironmentVariable("PERIAPSIS_KAS_EVA") == "1";
    private static readonly bool EvaNegative = Environment.GetEnvironmentVariable("PERIAPSIS_KAS_EVA_NEGATIVE") == "1";

    /// <summary>The socket's craft is put this far east of the winch craft (m): near, so the person's walk to it is a few seconds.</summary>
    public const double EvaPortMetres = 3.0;

    /// <summary>The head's keyboard path (set by the boot node): the check presses keys through it.</summary>
    public FlightInput? Input { get; set; }

    /// <summary>The head's mod-key path (set by the boot node): the pick-up key is scripted through it.</summary>
    public ExternalInputForwarder? Forwarder { get; set; }

    /// <summary>The head's drawn mod objects (owner part, texture, in the tree, visible, longest world side), set by the boot node.</summary>
    public Func<IReadOnlyList<(string PartId, string? Texture, bool InTree, bool Visible, double LongestSide)>>? DrawnObjects { get; set; }

    /// <summary>True when a step did not hold (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    private readonly Dictionary<string, object?> _eva = new();
    private int _evaStage;
    private double _evaStageAt;
    private int _evaCraft = -1, _evaPort = -1;
    private string _evaWinch = "", _evaSocket = "";
    private double _evaStartDistance, _evaWalkDirection = 1.0;

    private void EvaNote(string key, object? value)
    {
        _eva[key] = value;
        _log($"[Periapsis.Godot] kas-eva: {key} = {Convert.ToString(value, CultureInfo.InvariantCulture)}");
    }

    private void EvaCheckThat(string key, bool holds)
    {
        _eva[key] = holds;
        if (!holds)
            Failed = true;
        _log($"[Periapsis.Godot] kas-eva: {key} {(holds ? "holds" : "DOES NOT HOLD")}");
    }

    private PartWindowActionRow? EvaButton(int vessel, string part, string label)
    {
        if (_session.GetPartInfo(vessel, part) is not { } info)
            return null;
        foreach (var row in PartWindowModel.Build(_session, info).Actions)
            if (row.Label == label)
                return row;
        return null;
    }

    /// <summary>The most buttons any socket part's own event list holds (read through the module's part, by reflection: the mod's stand-in types are not referenced here), or -1.</summary>
    private static int SocketPartEventCount()
    {
        if (ExternalModules.Provider is not NativeModuleProvider provider)
            return -1;
        var most = -1;
        foreach (var (_, module) in provider.FlightModules("KASLinkTargetBase"))
        {
            var part = module.GetType().GetProperty("part")?.GetValue(module);
            var info = part?.GetType().GetProperty("partInfo")?.GetValue(part) ?? part?.GetType().GetField("partInfo")?.GetValue(part);
            var infoName = info is null ? null : (info.GetType().GetField("name")?.GetValue(info) ?? info.GetType().GetProperty("name")?.GetValue(info)) as string;
            if (part is null || infoName != "KAS.JS1")
                continue;
            most = Math.Max(most, (part.GetType().GetProperty("Events")?.GetValue(part) as System.Collections.ICollection)?.Count ?? -1);
        }
        return most;
    }

    private int EvaPerson() => Enumerable.Range(0, _session.World.Vessels.Count).FirstOrDefault(i => _session.World.Vessels[i].Kind == VesselKind.Eva, -1);

    private double EvaDistanceFromWinchCraft()
    {
        var person = EvaPerson();
        return person >= 0 && _session.TryVesselInertialPosition(person, out var p) && _session.TryVesselInertialPosition(_evaCraft, out var c) ? (p - c).Magnitude : -1.0;
    }

    /// <summary>The farthest vertex of the mod's cable mesh from its winch part's origin (m): how far the drawn cable reaches.</summary>
    private double EvaPipeReach()
    {
        if (ExternalModules.Provider is not NativeModuleProvider provider)
            return -1.0;
        var reach = 0.0;
        foreach (var o in provider.RenderObjects())
            if (!o.IsLine && o.PartId == _evaWinch && (o.TexturePath ?? "").Contains(EvaPipeTexture, StringComparison.OrdinalIgnoreCase))
                for (var i = 0; i < o.Vertices.Length / 3; i++)
                    reach = Math.Max(reach, Math.Sqrt(o.Vertices[3 * i] * o.Vertices[3 * i] + o.Vertices[3 * i + 1] * o.Vertices[3 * i + 1] + o.Vertices[3 * i + 2] * o.Vertices[3 * i + 2]));
        return reach;
    }

    private bool EvaWinchLinked()
    {
        if (ExternalModules.Provider is not NativeModuleProvider provider || provider.FlightModules(EvaHose ? "KASLinkResourceConnector" : "KASLinkWinch").FirstOrDefault().Module is not { } winch)
            return false;
        return winch.GetType().GetProperty("isLinked")?.GetValue(winch) is true;
    }

    private void EvaAdvance(double now)
    {
        _evaStage++;
        _evaStageAt = now;
    }

    /// <summary>The check's script, once a frame before the session steps.</summary>
    private void DriveEva(double now)
    {
        var stageBefore = _evaStage;
        DriveEvaStage(now);
        // The head reads the keyboard (and the mods' claim on it) every frame; a stage that presses no key still lets the frame's input run, or the claim the forwarder
        // sends from would be the stale one of the last press.
        if (!_evaKeysApplied && _evaStage > 1 && _evaStage < 99 && stageBefore > 1)
            Input?.Apply(Harness.FixedStepSeconds); // the keyboard path: it reads the mods' claim (a background window has no keys held)
        _evaKeysApplied = false;
        // A harness frame does not run the boot node's per-frame forwarding of the mods' keys, so the check runs the head's forwarder itself, with the claim the frame's input read.
        if (Forwarder is not null && Input is not null && _evaStage > 1)
            Forwarder.Update(ExternalModules.Provider, Input.Claim, Input.Bindings, null, blocked: false);
    }

    private bool _evaKeysApplied, _evaKeyNoted, _evaReboarded;
    private int _evaAttachRows;
    private double _evaWindowReadAt;
    private bool _evaReplaced;

    /// <summary>Plan 2133: the connector source the check carries: the winch (default) or <c>PERIAPSIS_KAS_EVA_PART=KAS_RTS1</c>, the resource transfer station with its hose.</summary>
    private static readonly string EvaSourcePart = Environment.GetEnvironmentVariable("PERIAPSIS_KAS_EVA_PART") is { Length: > 0 } sourcePart ? sourcePart : "KAS_W1";

    private static readonly bool EvaHose = EvaSourcePart == "KAS_RTS1";
    private static readonly string EvaPipeTexture = EvaHose ? "hose" : "Cable";

    private static readonly bool EvaReboard = Environment.GetEnvironmentVariable("PERIAPSIS_KAS_EVA_REBOARD") == "1";

    private void DriveEvaStage(double now)
    {
        var elapsed = now - _evaStageAt;
        var dt = Harness.FixedStepSeconds;
        switch (_evaStage)
        {
            case 0: // the socket's craft
                if (now < 1.0)
                    return;
                _session.EvaStartsOnLadder = false; // out of the hatch and onto the ground
                AddPort(EvaPortMetres);
                EvaAdvance(now);
                break;
            case 1: // the go-outside key
                if (elapsed < 1.0)
                    return;
                _evaKeysApplied = true;
                Input?.Apply(new FlightKeyState { GoOutside = true }, dt);
                EvaNote("personOutside", _session.PrimaryKind == VesselKind.Eva);
                EvaAdvance(now);
                break;
            case 2: // on the ground; the two craft are found
                if (elapsed < 3.0)
                    return;
                _evaCraft = Enumerable.Range(0, _session.World.Vessels.Count).FirstOrDefault(i => _session.World.Vessels[i].Kind == VesselKind.Craft && _session.World.Vessels[i].AssemblyParts!.Any(p => p.PartName == EvaSourcePart), -1);
                // The socket is on another craft than the winch's: the player's own craft may carry a socket of its own, which the connector would be plugged into on its own craft.
                _evaPort = Enumerable.Range(0, _session.World.Vessels.Count).FirstOrDefault(i => i != _evaCraft && _session.World.Vessels[i].Kind == VesselKind.Craft && _session.World.Vessels[i].AssemblyParts!.Any(p => p.PartName == (EvaHose ? "KAS_PortPylon" : "KAS_JS1")), -1);
                // Plan 2133 (PERIAPSIS_KAS_EVA_REBOARD=1): the owner's order: out, back in, out again, and only then the grab (the primary vessel is a new person).
                if (EvaReboard && !_evaReboarded && _evaCraft >= 0)
                {
                    _evaReboarded = true;
                    EvaNote("boardResult", _session.Board() ?? "ok");
                    _evaStage = 20;
                    _evaStageAt = now;
                    return;
                }
                EvaCheckThat("personOnGround", _session.EvaOnGround);
                EvaCheckThat("craftsFound", _evaCraft >= 0 && _evaPort >= 0);
                if (_evaCraft < 0 || _evaPort < 0)
                {
                    EvaFinish();
                    return;
                }
                _evaWinch = _session.World.Vessels[_evaCraft].AssemblyParts!.First(p => p.PartName == EvaSourcePart).PartInstanceId;
                _evaSocket = _session.World.Vessels[_evaPort].AssemblyParts!.First(p => p.PartName == (EvaHose ? "KAS_PortPylon" : "KAS_JS1")).PartInstanceId;
                EvaNote("socketOfferedBeforeGrab", EvaButton(_evaPort, _evaSocket, "Attach connector") is not null); // nothing is carried: no plug button
                EvaAdvance(now);
                break;
            case 3: // beside the winch: its window offers the grab
                EvaNote("placeNearWinch", _session.PlaceEvaNearPart(_evaCraft, _evaWinch, 0.4) ?? "ok");
                EvaAdvance(now);
                break;
            case 4: // the grab, pressed in the winch's window (a person beside it)
                if (elapsed < 1.0)
                    return;
                var grab = EvaButton(_evaCraft, _evaWinch, "Grab connector");
                EvaNote("grabRow", (grab is { } g ? $"enabled {g.Enabled}: {g.DisabledReason}" : "none") + "; craft " + _evaCraft + " of " + _session.World.Vessels.Count + ", person at " + EvaDistanceFromWinchCraft().ToString("F1", CultureInfo.InvariantCulture) + " m from its centre");
                EvaCheckThat("grabOffered", grab is { Enabled: true });
                if (!EvaNegative && grab is { Enabled: true } row)
                    EvaNote("grabResult", _session.ExecuteAction(_evaCraft, _evaWinch, row.Id) ?? "ok");
                EvaAdvance(now);
                break;
            case 5: // carried: one rope to the person, as long as the winch allows
                if (elapsed < 1.0)
                    return;
                EvaCheckThat("linkedToPerson", EvaWinchLinked() && _session.VesselLinks.Count == 1);
                EvaNote("restAfterGrab", _session.VesselLinks.Count > 0 ? _session.VesselLinks[0].Tether.RestLength : -1.0);
                EvaCheckThat("cableAsLongAsTheWinchAllows", _session.VesselLinks.Count > 0 && _session.VesselLinks[0].Tether.RestLength > (EvaHose ? 29.0 : 49.0));
                EvaNote("hintBeforeDrop", string.Join(" / ", _session.ExternalScreenMessages()));
                // The pick-up key (Y) drops what is carried, as a player's press does: the head's forwarder sends it while the claim is up.
                if (Forwarder is not null)
                    Forwarder.Script = () => new ExternalKeyState(new[] { "Y" }, 960, 540, 0);
                EvaAdvance(now);
                break;
            case 6:
                if (Forwarder is not null && elapsed > 0.1 && !_evaKeyNoted)
                {
                    _evaKeyNoted = true;
                    EvaNote("keyForwarded", $"sending {Forwarder.Sending}, last [{string.Join(",", Forwarder.Last?.KeysDown ?? Array.Empty<string>())}], claim {(Input?.Claim is null ? "none" : string.Join(",", Input.Claim.Keys.Select(k => k.KeyName)))}, provider now {(ExternalModules.Provider?.InputClaim() is { } c ? string.Join(",", c.Keys.Select(k => k.KeyName)) : "none")}");
                }
                if (elapsed < 0.25)
                    return;
                if (Forwarder is not null)
                    Forwarder.Script = null;
                EvaAdvance(now);
                break;
            case 7: // dropped; picked up again with the same key
                if (elapsed < 1.5)
                    return;
                EvaCheckThat("keyDropsTheConnector", !EvaWinchLinked() && _session.VesselLinks.Count == 0);
                EvaNote("hintWhileInReach", string.Join(" / ", _session.ExternalScreenMessages()));
                if (Forwarder is not null)
                    Forwarder.Script = () => new ExternalKeyState(new[] { "Y" }, 960, 540, 0);
                EvaAdvance(now);
                break;
            case 8:
                if (elapsed < 0.25)
                    return;
                if (Forwarder is not null)
                    Forwarder.Script = null;
                EvaAdvance(now);
                break;
            case 9: // carried again: walk away from the craft
                if (elapsed < 1.5)
                    return;
                EvaCheckThat("keyPicksTheConnectorUp", EvaWinchLinked() && _session.VesselLinks.Count == 1);
                _evaStartDistance = EvaDistanceFromWinchCraft();
                EvaAdvance(now);
                break;
            case 10: // two seconds of trial: which way leaves the craft
                _evaKeysApplied = true;
                Input?.Apply(new FlightKeyState { EvaForward = true }, dt);
                if (elapsed >= 2.0)
                {
                    _evaWalkDirection = EvaDistanceFromWinchCraft() < _evaStartDistance ? -1.0 : 1.0;
                    EvaAdvance(now);
                }
                break;
            case 11: // walk
                _evaKeysApplied = true;
                Input?.Apply(_evaWalkDirection > 0 ? new FlightKeyState { EvaForward = true } : new FlightKeyState { EvaBack = true }, dt);
                if (elapsed >= 8.0)
                {
                    var distance = EvaDistanceFromWinchCraft();
                    EvaNote("walkedAwayMetres", distance);
                    EvaNote("pipeReachMetres", EvaPipeReach());
                    Directory.CreateDirectory(_outDir);
                    _saveShot(Path.Combine(_outDir, "kas-eva-carry.png")); // the carried connector and the cable behind
                    EvaCheckThat("personWalkedAway", distance > _evaStartDistance + 8.0);
                    EvaCheckThat("cableDrawnToPerson", EvaPipeReach() > distance - 3.0);
                    // The head's own scene tree: the cable mesh node exists under the winch's part, is visible, and is as long as the mod's mesh (the person's end is the far end).
                    var cables = (DrawnObjects?.Invoke() ?? Array.Empty<(string PartId, string? Texture, bool InTree, bool Visible, double LongestSide)>())
                        .Where(o => o.PartId == _evaWinch && o.LongestSide > 1.0 && (o.Texture ?? "").Contains(EvaPipeTexture, StringComparison.OrdinalIgnoreCase)).ToList(); // the hose's source sphere shares the texture: it is 0.1 m
                    EvaNote("allDrawn", string.Join(" / ", (DrawnObjects?.Invoke() ?? Array.Empty<(string PartId, string? Texture, bool InTree, bool Visible, double LongestSide)>()).Select(c => $"{c.PartId} {System.IO.Path.GetFileName(c.Texture)} {c.InTree} {c.Visible} {c.LongestSide:F1}")));
                    EvaNote("providerObjects", string.Join(" / ", (ExternalModules.Provider as NativeModuleProvider)?.RenderObjects().Select(o => $"{o.PartId} active {o.Active} line {o.IsLine} {System.IO.Path.GetFileName(o.TexturePath)}") ?? Array.Empty<string>()));
                    EvaNote("winchPartId", _evaWinch);
                    foreach (var o in (ExternalModules.Provider as NativeModuleProvider)?.RenderObjects() ?? Array.Empty<ExternalRenderObject>())
                    {
                        var n = o.Vertices.Length / 3;
                        if (n == 0)
                            continue;
                        double[] lo = { 1e9, 1e9, 1e9 }, hi = { -1e9, -1e9, -1e9 };
                        for (var vi = 0; vi < n; vi++)
                            for (var k = 0; k < 3; k++)
                            {
                                lo[k] = Math.Min(lo[k], o.Vertices[3 * vi + k]);
                                hi[k] = Math.Max(hi[k], o.Vertices[3 * vi + k]);
                            }
                        EvaNote("object " + o.PartId + " active " + o.Active, $"{n} points ({lo[0]:F2},{lo[1]:F2},{lo[2]:F2})..({hi[0]:F2},{hi[1]:F2},{hi[2]:F2})");
                    }
                    EvaNote("cableNodes",string.Join(" / ", cables.Select(c => $"inTree {c.InTree} visible {c.Visible} longest {c.LongestSide:F2} m")));
                    EvaCheckThat("cableNodeDrawnAndVisible", cables.Count == 1 && cables[0].InTree && cables[0].Visible);
                    EvaCheckThat("cableNodeAsLongAsTheMesh", cables.Count == 1 && Math.Abs(cables[0].LongestSide - EvaPipeReach()) < 3.0 && cables[0].LongestSide > distance - 3.0);
                    // Plan 2133: the connector head (a 0.2 m model with the connector's own texture) is drawn in the person's hand: in the tree and visible.
                    var heads = (DrawnObjects?.Invoke() ?? Array.Empty<(string PartId, string? Texture, bool InTree, bool Visible, double LongestSide)>())
                        .Where(o => (o.Texture ?? "").Contains("portm", StringComparison.OrdinalIgnoreCase)).ToList();
                    EvaNote("headNodes", string.Join(" / ", heads.Select(c => $"{c.PartId} inTree {c.InTree} visible {c.Visible} longest {c.LongestSide:F2} m")));
                    EvaCheckThat("connectorHeadDrawnAndVisible", heads.Count >= 1 && heads.All(h => h.InTree && h.Visible && h.LongestSide > 0.05));
                    EvaCheckThat("stillOneRope", _session.VesselLinks.Count == 1);
                    EvaAdvance(now);
                }
                break;
            case 12: // beside the socket
                _session.PlaceEvaNearPart(_evaPort, _evaSocket, 0.4);
                EvaAdvance(now);
                break;
            case 13: // its window now offers "Attach connector": exactly one button, however long the window stays open (it was one more a second)
                if (elapsed < 10.0)
                {
                    // The window is open: it asks the part for its buttons at its refresh rate (5 a second, several steps apart), as the player's does.
                    if (now - _evaWindowReadAt >= 1.0 / PartWindowModel.RefreshHz)
                    {
                        _evaWindowReadAt = now;
                        _evaAttachRows = _session.GetPartInfo(_evaPort, _evaSocket) is { } open ? PartWindowModel.Build(_session, open).Actions.Count(r => r.Label == "Attach connector") : -1;
                    }
                    return;
                }
                if (!_evaReplaced)
                {
                    // The person stood ten seconds on the physics' ground: put them beside the socket again, as the plug is pressed beside it.
                    _evaReplaced = true;
                    EvaNote("replaceNearSocket", _session.PlaceEvaNearPart(_evaPort, _evaSocket, 0.4) ?? "ok");
                    return;
                }
                if (elapsed < 11.0)
                    return;
                EvaNote("attachConnectorRowsAfter10s", _evaAttachRows);
                EvaCheckThat("attachConnectorListedOnce", _evaAttachRows == 1);
                // The part's own list of buttons (the rows above fold same-labelled ones; the list itself must not grow either).
                var socketEvents = SocketPartEventCount();
                EvaNote("socketPartEventsAfter10s", socketEvents);
                EvaCheckThat("socketPartHoldsOneEvent", socketEvents == 1);
                var attach = EvaButton(_evaPort, _evaSocket, "Attach connector");
                EvaCheckThat("plugOffered", attach is { Enabled: true });
                if (attach is { Enabled: true } plug)
                    EvaNote("plugResult", _session.ExecuteAction(_evaPort, _evaSocket, plug.Id) ?? "ok");
                EvaAdvance(now);
                break;
            case 14: // plugged: the two craft joined by the rope, the person free
                if (elapsed < 2.0)
                    return;
                var person = EvaPerson();
                var link = _session.VesselLinks.Count == 1 ? _session.VesselLinks[0] : null;
                EvaNote("restAfterPlug", link?.Tether.RestLength ?? -1.0);
                EvaCheckThat("plugged", EvaWinchLinked() && link is not null && link.Tether.Kind == TetherKind.Rope);
                EvaCheckThat("linksTheTwoCraft", link is not null && person >= 0 && link.PidA != _session.World.Vessels[person].Pid && link.PidB != _session.World.Vessels[person].Pid
                    && new[] { link.PidA, link.PidB }.Contains(_session.World.Vessels[_evaCraft].Pid) && new[] { link.PidA, link.PidB }.Contains(_session.World.Vessels[_evaPort].Pid));
                EvaCheckThat("cableAsLongAsTheGap", link is not null && (EvaHose || link.Tether.RestLength < 12.0)); // the hose's rope keeps its 30 m (not drawn-related; noted above)
                // Plan 2133: plugged in, the pipe is still drawn from the source toward the socket: a node in the tree, visible, as long as the gap or longer.
                var pipes = (DrawnObjects?.Invoke() ?? Array.Empty<(string PartId, string? Texture, bool InTree, bool Visible, double LongestSide)>())
                    .Where(o => o.PartId == _evaWinch && o.LongestSide > 1.0 && (o.Texture ?? "").Contains(EvaPipeTexture, StringComparison.OrdinalIgnoreCase)).ToList();
                EvaNote("pipeNodesAfterPlug", string.Join(" / ", pipes.Select(c => $"inTree {c.InTree} visible {c.Visible} longest {c.LongestSide:F2} m")));
                EvaCheckThat("pipeDrawnAfterPlug", pipes.Count >= 1 && pipes.All(p => p.InTree && p.Visible));
                EvaAdvance(now);
                break;
            case 20: // boarded: go outside again
                if (elapsed < 2.0)
                    return;
                _evaKeysApplied = true;
                Input?.Apply(new FlightKeyState { GoOutside = true }, dt);
                EvaNote("outsideAgain", _session.PrimaryKind == VesselKind.Eva);
                _evaStage = 2;
                _evaStageAt = now;
                break;
            case 15: // the picture
                if (elapsed < 1.0)
                    return;
                Directory.CreateDirectory(_outDir);
                _saveShot(Path.Combine(_outDir, "kas-eva.png"));
                EvaFinish();
                break;
        }
        if (_evaStage is >= 3 and < 15)
            _frame?.Invoke();
    }

    private void EvaFinish()
    {
        _eva["negativeControl"] = EvaNegative;
        _eva["passed"] = !Failed;
        Directory.CreateDirectory(_outDir);
        File.WriteAllText(Path.Combine(_outDir, "kas-eva.json"), HarnessJson.Serialize(_eva));
        _log($"[Periapsis.Godot] kas-eva: {(Failed ? "FAILED" : "passed")}{(EvaNegative ? " (negative control: the grab was left out)" : "")}");
        _evaStage = 99;
        _finish();
    }
}
