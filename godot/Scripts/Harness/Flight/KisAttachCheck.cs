// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using Periapsis.Data.Content;
using Periapsis.GodotHead.Ui;
using Periapsis.ModHost.Native;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>kis-attach</c> scenario: loads a save point of an existing game (a temporary saves root) where a person on EVA stands beside a KIS base part and a loose KAS part,
/// then goes the player's way with the real keyboard and mouse: the mouse over the loose part and G (grab), the mouse over the base with H held and a left click (attach), the
/// mouse over the attached part with H held and a left click (detach). A picture after each step; <c>kis-attach.json</c> holds what the sim and the mod say. Arguments:
/// <c>-install</c>, <c>-saves</c>, <c>-content-settings</c>, <c>-load-game &lt;slug&gt;</c> (required), <c>-load-point</c> (default <c>quicksave</c>), <c>-out</c>,
/// <c>-attach-part</c> (the loose part's stand-in name, default <c>KAS_JS1</c>), <c>-attach-base</c> (default <c>kis_concreteBase1</c>). The run wants
/// <c>-sun-elevation 70</c> and <c>PERIAPSIS_MODHOST_NATIVE=1</c> with the game's mods.
/// </summary>
public sealed partial class KisAttachCheck : Node, IBootFlowCheck
{
    public const string Scenario = "kis-attach";

    private const double Timeout = 900.0;
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private BootFlow _flow = null!;
    private string _outDir = "", _install = "", _slug = "", _point = GameFolder.QuicksaveName, _partName = "KAS_JS1", _baseName = "kis_concreteBase1";
    private StartMenu? _menu;
    private double _seconds;
    private bool _done, _started;

    public static KisAttachCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        var slug = FlowCheckInput.Arg(args, "-load-game");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves) || string.IsNullOrWhiteSpace(slug))
        {
            GD.PushError("-harness kis-attach needs -install, -saves, -content-settings and -load-game: it never runs against the player's own settings or games.");
            return null;
        }
        var check = new KisAttachCheck
        {
            _flow = flow, _install = install, _slug = slug,
            _point = FlowCheckInput.Arg(args, "-load-point") ?? GameFolder.QuicksaveName,
            _partName = FlowCheckInput.Arg(args, "-attach-part") ?? "KAS_JS1",
            _baseName = FlowCheckInput.Arg(args, "-attach-base") ?? "kis_concreteBase1",
            _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir(),
        };
        Directory.CreateDirectory(check._outDir);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        return check;
    }

    public void OnScreen(Control screen)
    {
        if (screen is StartMenu menu)
            _menu = menu;
    }

    private Boot? Flight => _flow.Flight;
    private DemoFreePlaySession? Session => Flight?.Session;
    private NativeModuleProvider? Provider => ExternalModules.Provider as NativeModuleProvider;

    private void Note(string key, object? value)
    {
        _report[key] = value;
        GD.Print($"[Periapsis.Godot] kis-attach: {key} = {value}");
    }

    private void Check(string key, bool holds)
    {
        _report[key] = holds;
        if (!holds)
            _failures.Add(key);
        GD.Print($"[Periapsis.Godot] kis-attach: {key} {(holds ? "holds" : "DOES NOT HOLD")}");
    }

    public override void _Process(double delta)
    {
        if (_done)
            return;
        _seconds += delta;
        if (_seconds > Timeout)
        {
            _failures.Add("timed out");
            Finish();
            return;
        }
        if (!_started && _menu is not null && _seconds > 0.3)
        {
            _started = true;
            _ = RunSafe();
        }
    }

    private async Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private async Task RunSafe()
    {
        try
        {
            await Run();
        }
        catch (Exception ex)
        {
            GD.PushError($"[Periapsis.Godot] kis-attach failed: {ex}");
            _failures.Add($"threw {ex.GetType().Name}: {ex.Message}");
        }
        Finish();
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "kis-attach.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] kis-attach {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }

    private void Shot(string name) => _flow.SaveShot(Path.Combine(_outDir, name));

    /// <summary>A picture without the flight HUD (the player's screen has it; a close-up is clearer without).</summary>
    private async Task ShotClean(string name)
    {
        if (Flight?.FlightHud is { } hud)
            hud.Visible = false;
        await Wait(0.4);
        Shot(name);
        await Wait(0.2);
        if (Flight?.FlightHud is { } back)
            back.Visible = true;
    }

    // ---- the real keyboard and mouse -----------------------------------------------------------------------------------------

    // A harness window is off-screen and in the background, so the OS pointer is not ours: the frame the forwarder reads (the keys down, the pointer pixel, the buttons) is
    // scripted (ExternalInputForwarder.Script, the same seam the editor scenarios use). Everything after it is the player's path: the forwarder's world-button rule, the
    // provider's input, KIS's own key and mouse reads. (A real key event does reach Input; the mouse position of a background window cannot be moved.)
    private readonly HashSet<string> _keys = new();
    private Vector2 _mouse = new(960, 540);
    private int _buttons;

    private void Arm() => Flight!.ExternalInput.Script = () => new ExternalKeyState(_keys.ToArray(), _mouse.X, _mouse.Y, _buttons);

    private void Key(Key key, bool down)
    {
        var name = key.ToString().StartsWith("Key", StringComparison.Ordinal) && key.ToString().Length == 4 ? "Digit" + key.ToString()[3] : key.ToString();
        if (down)
            _keys.Add(name);
        else
            _keys.Remove(name);
    }

    private void MouseTo(Vector2 at) => _mouse = at;

    private void Left(bool down) => _buttons = down ? 1 : 0;

    private async Task Tap(Key key, double hold = 0.25)
    {
        Key(key, true);
        await Wait(hold);
        Key(key, false);
    }

    /// <summary>A key pressed and released as real key events (the head's own keys, such as the quicksave key, poll the input singleton).</summary>
    private async Task TapReal(Key key)
    {
        FlowCheckInput.PhysicalKey(key, key, true);
        await Wait(0.08);
        FlowCheckInput.PhysicalKey(key, key, false);
    }

    private async Task ClickLeft(double hold = 0.25)
    {
        Left(true);
        await Wait(hold);
        Left(false);
    }

    /// <summary>The flight's part of the stand-in named <paramref name="name"/> (its id), or null.</summary>
    private string? PartIdOf(string name) => Provider?.FlightPartsOfVessels()
        .Where(p => p.Part != null && (Norm(p.Part.name) == Norm(name) || p.PartId.StartsWith(name + "_", StringComparison.Ordinal))).Select(p => p.PartId).FirstOrDefault();

    private static string Norm(string name) => name.Replace('.', '_');

    /// <summary>The events of the KAS modules of the parts of the named stand-in parts, as the context menu would list them (diagnostic).</summary>
    private void DumpKasEvents(string tag, params string[] partIds)
    {
        foreach (var (vessel, partId, part) in Provider!.FlightPartsOfVessels())
        {
            if (!partIds.Contains(partId))
                continue;
            foreach (var module in part.Modules)
            {
                var cls = module.GetType().Name;
                if (!cls.StartsWith("KAS", StringComparison.Ordinal))
                    continue;
                if (module.GetType().GetProperty("Events")?.GetValue(module) is not System.Collections.IEnumerable events)
                    continue;
                foreach (var e in events)
                {
                    string F(string n) => (e.GetType().GetField(n)?.GetValue(e) ?? e.GetType().GetProperty(n)?.GetValue(e))?.ToString() ?? "";
                    Note(tag + "." + partId + "." + cls + ".event " + F("name"), $"guiName={F("guiName")} active={F("active")} guiActive={F("guiActive")} unfocused={F("guiActiveUnfocused")} range={F("unfocusedRange")}");
                }
            }
        }
    }

    private string NameOfPid(string pid) => Session!.World.Vessels.Where(v => v.Pid == pid).Select(v => v.Vessel.Name + " (" + (v.AssemblyParts?.Count ?? 0) + " parts)").FirstOrDefault() ?? pid;

    private string AllParts() => string.Join(", ", Provider!.FlightPartsOfVessels().Select(p => p.Part == null ? p.PartId : p.Part.name + "=" + p.PartId));

    private Vector3? SceneOfPart(string partId) =>
        Provider?.KisFlightPartCentre(partId) is { } c ? new Vector3(c.X, c.Y, -c.Z) + GodotFrames.SceneOrigin : null;

    /// <summary>Looks at a part from a point near it (offset in the camera-up frame) so a close picture shows it, and waits for the camera.</summary>
    private async Task Look(string partId, float back = 2.2f, float up = 1.0f, float side = 0.8f)
    {
        var cam = Flight!.FlightCamera!;
        if (SceneOfPart(partId) is not { } at)
            return;
        var upv = cam.Up.Normalized();
        var fwd = at - cam.GlobalPosition;
        fwd = (fwd - upv * fwd.Dot(upv)).Normalized();
        var side3 = upv.Cross(fwd).Normalized();
        cam.SetFreeView(at - fwd * back + upv * up + side3 * side, at, upv);
        await Wait(0.6);
    }

    /// <summary>Looks at the middle of two parts from the side of the line from the person to them (so the person does not stand in front), a little above.</summary>
    private async Task LookPair(string a, string b, float back = 2.4f, float up = 1.3f)
    {
        var cam = Flight!.FlightCamera!;
        var person = Provider?.KisFlightKerbalId() is { } kid ? SceneOfPart(kid) : null;
        if (SceneOfPart(a) is not { } pa || SceneOfPart(b) is not { } pb)
            return;
        var mid = (pa + pb) / 2f;
        var upv = cam.Up.Normalized();
        var away = person is { } pp ? mid - pp : mid - cam.GlobalPosition;
        away = (away - upv * away.Dot(upv)).Normalized();
        var across = upv.Cross(away).Normalized();
        // Stand beside the pair, across the person's line, looking at the middle.
        cam.SetFreeView(mid + across * back + upv * up - away * 0.4f, mid, upv);
        await Wait(0.8);
    }

    /// <summary>Puts the mouse over a part (the mod's own screen point of it), through the real mouse events.</summary>
    private async Task MouseOver(string partId)
    {
        for (var i = 0; i < 3; i++)
        {
            if (Provider?.KisFlightScreenPointOf(partId) is { } p)
                MouseTo(new Vector2(p.X, p.Y));
            await Wait(0.3);
        }
    }

    private string Where(string partId)
    {
        var part = Provider?.FlightPartsOfVessels().FirstOrDefault(p => p.PartId == partId);
        if (part is null || part.Value.Part == null)
            return partId + ": not held";
        var t = part.Value.Part.transform;
        var v = part.Value.Part.vessel;
        return $"{partId}: vessel {v?.vesselName} ({v?.parts.Count} parts, key {part.Value.Vessel}) pos {t.position.x:0.000},{t.position.y:0.000},{t.position.z:0.000} rot {t.rotation.x:0.000},{t.rotation.y:0.000},{t.rotation.z:0.000},{t.rotation.w:0.000} parent {(part.Value.Part.parent == null ? "none" : part.Value.Part.parent.name)} {Provider!.KisFlightPartHold(partId)}";
    }

    private readonly Dictionary<string, Periapsis.Sim.Math.Quat> _baselineAttitudes = new();

    private void DumpSim(string tag)
    {
        var s = Session!;
        Note(tag + ".vessels", string.Join(" / ", s.World.Vessels.Select((v, i) => $"#{i} {v.Kind}:{v.Vessel.Name}:{v.Pid?[..6]} parts {v.AssemblyParts?.Count}")));
        // Plan 2149: every vessel's attitude and the angle it has turned since the first dump, in degrees (a bug is a turn of about 90 or more).
        Note(tag + ".vesselTurns", string.Join(" / ", s.World.Vessels.Select((v, i) =>
        {
            var q = v.Attitude ?? Periapsis.Sim.Math.Quat.Identity;
            var key = v.Pid ?? i.ToString();
            if (!_baselineAttitudes.TryGetValue(key, out var first))
                _baselineAttitudes[key] = first = q;
            var d = System.Math.Abs(first.X * q.X + first.Y * q.Y + first.Z * q.Z + first.W * q.W);
            return $"#{i} {v.Vessel.Name}:{v.Pid?[..6]} q({q.X:0.000},{q.Y:0.000},{q.Z:0.000},{q.W:0.000}) turned {2.0 * System.Math.Acos(System.Math.Min(1.0, d)) * 180.0 / System.Math.PI:0.0} deg";
        })));
        var eff = s.EffectiveAttitude;
        Note(tag + ".primaryEffectiveAttitude", $"#{DemoFreePlaySession.PrimaryVesselIndex} ({eff.X:0.000},{eff.Y:0.000},{eff.Z:0.000},{eff.W:0.000})");
        foreach (var id in new[] { PartIdOf(_partName), PartIdOf(_baseName) })
            if (id is not null)
                Note(tag + ".part." + id, Where(id));
        Note(tag + ".kis", Provider?.KisFlightInHand() + " | " + Provider?.KisFlightModes());
        Note(tag + ".hover", Provider?.KisFlightHover());
        Note(tag + ".forwarded", Flight?.ExternalInput.Last is { } l ? $"keys [{string.Join(",", l.KeysDown)}] pointer {l.MouseX:0},{l.MouseY:0} buttons {l.MouseButtons} overUi {l.PointerOverUi}" : "none");
        Note(tag + ".viewportMouse", Flight?.PickerNode?.GetViewport().GetMousePosition());
        Note(tag + ".pointer", Provider?.KisFlightPointer());
        if (tag == "hOverBase")
            Note(tag + ".pointerDetail", Provider?.KisFlightPlacementDetail());
        // Plan 2143: the pointer's turn, the grabbed part's turn and the turn the head draws it at.
        Note(tag + ".grabTurns", Provider?.KisFlightGrabTurns());
        Note(tag + ".lastAttach", Provider?.KisFlightLastAttach());
        // The sim's own assembly poses of every vessel that holds the part or the base, and where the base's parts are in the sim's inertial frame.
        foreach (var v in s.World.Vessels.Where(v => v.AssemblyParts is { } ps && ps.Any(p => Norm(p.PartName).StartsWith(Norm(_partName), StringComparison.Ordinal) || Norm(p.PartName).StartsWith("kis_concreteBase1", StringComparison.Ordinal))))
            Note(tag + ".sim." + v.Vessel.Name, string.Join(" | ", v.AssemblyParts!.Select(p => $"{p.PartName} pos ({p.LocalPose.Position.X:0.000},{p.LocalPose.Position.Y:0.000},{p.LocalPose.Position.Z:0.000}) rot ({p.LocalPose.Rotation.X:0.000},{p.LocalPose.Rotation.Y:0.000},{p.LocalPose.Rotation.Z:0.000},{p.LocalPose.Rotation.W:0.000})")));
        // Where the part is now (the sim's pose, as the stand-in is posed from it) against where KIS put it, in the frame of the part it hangs on: metres and degrees.
        if (PartIdOf(_partName) is { } attachedId && Provider?.KisFlightAttachDrift(attachedId) is { } drift)
            Note(tag + ".attachDrift", $"{drift.Metres:0.000} m, {drift.Degrees:0.0} deg");
        Note(tag + ".screenMessages", string.Join(" / ", s.ExternalScreenMessages()));
    }
}
