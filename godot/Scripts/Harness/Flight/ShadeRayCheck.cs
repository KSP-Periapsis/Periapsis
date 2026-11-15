// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>solar-shade</c> scenario (plan 1703): a craft in orbit (<c>-site orbit</c>, <c>-craft</c> the test craft in <c>tools/shade</c>) turned so the sun lies in a set of
/// directions in the craft's own frame, one after another. For each direction it reads every panel's share of the sun from the session (the answer the power uses) and the
/// share the rays it draws say (<see cref="Periapsis.Sim.Resources.SolarPanelShade.DebugRays"/>, the same rays), and writes <c>harness-solar-shade.json</c> and a screenshot
/// <c>shade-&lt;case&gt;.png</c>. The overlay is drawn only by this scenario: every panel's nine rays toward the sun, green where they reach it, red where a part
/// stops them, and a yellow cross on the part that stops them.
/// <para>
/// The sun's body direction is set by turning the craft (<see cref="DemoFreePlaySession.SetPrimaryAttitude"/>): the new attitude is the old one times the turn that takes the
/// wanted body direction to the one the session has now, so the sun lands where asked. The actual star still lights the craft from its own place, and the craft is turned
/// so that its face to the wanted direction is the one the sun meets.
/// </para>
/// </summary>
public sealed class ShadeRayCheck
{
    /// <summary>The scenario name for <c>-harness</c>.</summary>
    public const string Scenario = "solar-shade";

    /// <summary>The scenario's length in harness seconds (the cases are a few seconds each).</summary>
    public const double ScenarioSeconds = 62.0;

    /// <summary>Harness seconds for one case: the turn is set at its start and measured after <see cref="SettleSeconds"/>.</summary>
    private const double CaseSeconds = 14.0;

    /// <summary>A tracking panel turns at 7 degrees a second, so a case lets one turn about 90 degrees before it is measured.</summary>
    private const double SettleSeconds = 12.0;
    private const double FirstCaseSeconds = 12.0;

    /// <summary>When the panels are told to extend (harness seconds); the deploy takes a few seconds, the first case waits for it.</summary>
    private const double DeploySeconds = 0.5;

    /// <summary>The stock 1x6 panel's part name (the craft files of this scenario carry four).</summary>
    private const string PanelPartName = "solarPanels4";

    private bool _deployed;

    /// <summary>The length of a ray drawn when nothing stops it (metres).</summary>
    private const double RayLength = 3.0;

    /// <summary>Half the width of a drawn ray (metres): four lines a ray, so it reads at normal quality on the picture.</summary>
    private const double RayHalfWidth = 0.025;

    /// <summary>Half the length of a yellow marker cross on a part that stops a ray (metres).</summary>
    private const double MarkerHalf = 0.12;

    private static readonly Color Clear = new(0.2f, 1.0f, 0.3f);
    private static readonly Color Blocked = new(1.0f, 0.15f, 0.1f);
    private static readonly Color Marker = new(1.0f, 0.9f, 0.1f);

    /// <summary>One direction of the sun in the craft's assembly frame, and what it should show.</summary>
    public readonly record struct SunCase(string Name, Vec3 SunAssembly, bool ExpectAllClear);

    /// <summary>
    /// The directions the scenario runs: upper right of the craft (the owner's screenshot: the dish below and beside panel 0, on the side away from the sun), straight
    /// overhead (no part but the panels' own is in the way), and from the far side of the dish (dish away from the sun again). Assembly frame, +Y up the craft.
    /// </summary>
    public static readonly IReadOnlyList<SunCase> Cases = new[]
    {
        new SunCase("upper-right", new Vec3(0.7, 0.7, 0.0), ExpectAllClear: true),
        new SunCase("overhead", new Vec3(0.3, 1.0, -0.3), ExpectAllClear: true),
        new SunCase("far-side", new Vec3(-0.6, 0.8, 0.2), ExpectAllClear: true),
    };

    private readonly DemoFreePlaySession _session;
    private readonly Func<Node3D?> _vesselRoot;
    private readonly OrbitCamera _camera;
    private readonly string _outDir;
    private readonly Action<string> _saveShot;
    private readonly Action _finish;
    private readonly Action<string> _log;
    private readonly List<Dictionary<string, object?>> _report = new();
    private readonly List<string> _failures = new();
    private readonly ImmediateMesh _mesh = new();
    private readonly StandardMaterial3D _material = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        VertexColorUseAsAlbedo = true,
    };
    private readonly MeshInstance3D _overlay;
    /// <summary>The case the sun was last turned to (-1: none yet).</summary>
    private int _turnedFor = -1;

    /// <summary>The case being measured (-1: none yet).</summary>
    private int _case = -1;
    private bool _measured;
    private bool _finished;
    private double _doneAt = double.NaN;

    /// <summary>True when a check failed (the process exits non-zero).</summary>
    public bool Failed => _failures.Count > 0;

    /// <param name="vesselRoot">The primary vessel's root node, looked up each frame: the head rebuilds the vessel's nodes at a stage press or a site change, and a freed root is not drawn in.</param>
    public ShadeRayCheck(DemoFreePlaySession session, Func<Node3D?> vesselRoot, OrbitCamera camera, string outDir, Action<string> saveShot, Action finish, Action<string> log)
    {
        _session = session;
        _vesselRoot = vesselRoot;
        _camera = camera;
        _outDir = outDir;
        _saveShot = saveShot;
        _finish = finish;
        _log = log;
        _overlay = new MeshInstance3D { Mesh = _mesh, Name = "SolarShadeRays" };
    }

    /// <summary>The vessel root the overlay hangs under, or null when there is none (then nothing is drawn). The overlay follows the root when the head builds a new one.</summary>
    private Node3D? CurrentRoot()
    {
        var root = _vesselRoot();
        if (root is null || !GodotObject.IsInstanceValid(root))
            return null;
        if (!ReferenceEquals(_overlay.GetParent(), root))
        {
            _overlay.GetParent()?.RemoveChild(_overlay);
            root.AddChild(_overlay);
        }
        return root;
    }

    public static bool IsScenario(string? scenario) => scenario == Scenario;

    /// <summary>Turns the craft to the case's sun direction when its case starts (before the step, as the other checks do).</summary>
    public void DriveBeforeStep(double t)
    {
        if (!_deployed && t >= DeploySeconds)
        {
            // The panels are extended and then track the sun (the owner's state; a stowed panel is drawn and shaded from another place).
            _deployed = true;
            var parts = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts ?? Array.Empty<CraftAssemblyPart>();
            foreach (var part in parts)
                if (part.PartName == PanelPartName && part.PartInstanceId is { } id)
                {
                    var result = _session.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, id, DemoFreePlaySession.ActionDeployPanel);
                    _log("[Periapsis.Godot] solar-shade: deploy " + id + ": " + (result ?? "ok"));
                }
        }
        var index = CaseIndexAt(t);
        if (index < 0 || index == _turnedFor)
            return;
        _turnedFor = index;
        var wanted = CraftAssembly.AssemblyToBodyPosition(Cases[index].SunAssembly.Normalized);
        var now = _session.SunDirectionBodyFrame.Normalized;
        var turn = TurnFromTo(wanted, now);
        _session.SetPrimaryAttitude((_session.EffectiveAttitude * turn).Normalized);
        _log("[Periapsis.Godot] solar-shade: " + Cases[index].Name + " sun now body " + Show(now) + ", wanted " + Show(wanted));
    }

    /// <summary>Redraws the rays every frame, measures and shoots each case once it has settled, and finishes after the last case.</summary>
    public void Sample(double t)
    {
        if (_finished)
            return;
        if (!double.IsNaN(_doneAt) && t >= _doneAt)
        {
            Finish();
            return;
        }
        var index = CaseIndexAt(t);
        if (index < 0)
            return;
        if (index != _case)
        {
            _case = index;
            _measured = false;
        }

        var root = CurrentRoot();
        var fans = _session.PanelShadeRays(RayLength);
        if (root is null)
            return;
        Redraw(fans);
        PlaceCamera(root);
        if (_measured || t < FirstCaseSeconds + _case * CaseSeconds + SettleSeconds)
            return;
        _measured = true;
        Measure(Cases[_case], fans);
        _saveShot(Path.Combine(_outDir, "shade-" + Cases[_case].Name + ".png"));
        if (_case == Cases.Count - 1)
            _doneAt = t + 0.5;
    }

    private int CaseIndexAt(double t)
    {
        if (t < FirstCaseSeconds)
            return -1;
        var index = (int)((t - FirstCaseSeconds) / CaseSeconds);
        return index < Cases.Count ? index : Cases.Count - 1;
    }

    private void Measure(SunCase sunCase, IReadOnlyList<SolarPanelShade.PanelRayFan> fans)
    {
        var names = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts?
            .Where(p => p.PartInstanceId is not null)
            .ToDictionary(p => p.PartInstanceId!, p => p.PartName ?? "?", StringComparer.Ordinal) ?? new Dictionary<string, string>();
        var panels = new List<Dictionary<string, object?>>();
        foreach (var fan in fans)
        {
            var clear = fan.HitPartIds.Count(h => h is null);
            var fanShare = (double)clear / fan.HitPartIds.Length;
            var simShare = _session.ShadedPanels.ContainsKey(fan.PartInstanceId) ? 0.0
                : _session.PartlyShadedPanels.TryGetValue(fan.PartInstanceId, out var lit) ? lit : 1.0;
            var blockers = fan.HitPartIds.Where(h => h is not null).Select(h => names.TryGetValue(h!, out var n) ? n + " " + h : h!).Distinct().ToArray();
            panels.Add(new Dictionary<string, object?>
            {
                ["panel"] = names.TryGetValue(fan.PartInstanceId, out var pn) ? pn + " " + fan.PartInstanceId : fan.PartInstanceId,
                ["simShare"] = System.Math.Round(simShare, 3),
                ["rayShare"] = System.Math.Round(fanShare, 3),
                ["raysClear"] = clear,
                ["rays"] = fan.HitPartIds.Length,
                ["blockers"] = blockers,
            });
            if (sunCase.ExpectAllClear && simShare < 1.0 - 1e-9)
                _failures.Add($"{sunCase.Name}: panel {fan.PartInstanceId} reads {simShare:0.00}, blocked by {string.Join(", ", blockers)}");
            if (System.Math.Abs(simShare - fanShare) > 1e-6 && !(fanShare == 0.0 && simShare == 0.0))
                _failures.Add($"{sunCase.Name}: panel {fan.PartInstanceId} power reads {simShare:0.00} but its drawn rays read {fanShare:0.00}");
        }
        _report.Add(new Dictionary<string, object?>
        {
            ["case"] = sunCase.Name,
            ["sunAssembly"] = new[] { sunCase.SunAssembly.X, sunCase.SunAssembly.Y, sunCase.SunAssembly.Z },
            ["sunBodyNow"] = Show(_session.SunDirectionBodyFrame.Normalized),
            ["expectAllClear"] = sunCase.ExpectAllClear,
            ["panels"] = panels,
        });
        _log("[Periapsis.Godot] solar-shade: " + sunCase.Name + ": " + string.Join(" ", panels.Select(p => $"{p["simShare"]:0.00}"))
            + $"; root {CurrentRoot()?.GlobalPosition}, camera {_camera.GlobalPosition}, fans {fans.Count}, overlay visible {_overlay.IsVisibleInTree()}, surfaces {_mesh.GetSurfaceCount()}");
    }

    private void Finish()
    {
        _finished = true;
        var report = new Dictionary<string, object?>
        {
            ["scenario"] = Scenario,
            ["cases"] = _report,
            ["failures"] = _failures,
        };
        File.WriteAllText(Path.Combine(_outDir, "harness-solar-shade.json"), HarnessJson.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        _finish();
    }

    /// <summary>The overlay: each ray, green when clear, red when a part stops it; a yellow cross on each part a ray meets.</summary>
    private void Redraw(IReadOnlyList<SolarPanelShade.PanelRayFan> fans)
    {
        var com = _session.PrimaryCentreOfMassBodyFrame;
        var parts = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts;
        _mesh.ClearSurfaces();
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Lines, _material);
        var hit = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fan in fans)
            for (var s = 0; s < fan.Origins.Length; s++)
            {
                var stopped = fan.HitPartIds[s] is not null;
                var colour = stopped ? Blocked : Clear;
                Ray(fan.Origins[s], fan.Ends[s], colour, com);
                if (fan.HitPartIds[s] is { } id)
                    hit.Add(id);
            }
        if (parts is not null)
            foreach (var part in parts)
            {
                if (part.PartInstanceId is not { } id || !hit.Contains(id))
                    continue;
                var at = CraftAssembly.AssemblyToBodyPosition(part.LocalPose.Position);
                Ray(at + new Vec3(MarkerHalf, 0, 0), at - new Vec3(MarkerHalf, 0, 0), Marker, com);
                Ray(at + new Vec3(0, MarkerHalf, 0), at - new Vec3(0, MarkerHalf, 0), Marker, com);
                Ray(at + new Vec3(0, 0, MarkerHalf), at - new Vec3(0, 0, MarkerHalf), Marker, com);
            }
        _mesh.SurfaceEnd();
    }

    /// <summary>A segment drawn as four lines round its axis, so it is a few pixels wide on the picture.</summary>
    private void Ray(Vec3 a, Vec3 b, Color colour, Vec3 com)
    {
        var d = (b - a).Normalized;
        var across = Vec3.Cross(d, System.Math.Abs(d.Z) < 0.9 ? Vec3.UnitZ : Vec3.UnitX).Normalized;
        var up = Vec3.Cross(d, across).Normalized;
        foreach (var offset in new[] { across * RayHalfWidth, up * RayHalfWidth, across * -RayHalfWidth, up * -RayHalfWidth })
            Line(a + offset, b + offset, colour, com);
    }

    private void Line(Vec3 a, Vec3 b, Color colour, Vec3 com)
    {
        _mesh.SurfaceSetColor(colour);
        _mesh.SurfaceAddVertex(GodotFrames.Position(a - com));
        _mesh.SurfaceSetColor(colour);
        _mesh.SurfaceAddVertex(GodotFrames.Position(b - com));
    }

    /// <summary>Frames the craft from the side and a little above, its middle at the centre of the picture, at a distance the craft's panels fill.</summary>
    private void PlaceCamera(Node3D root)
    {
        var target = root.GlobalPosition + new Vector3(0, 0.6f, 0);
        var eye = target + new Vector3(2.6f, 1.6f, 5.2f);
        _camera.SetFreeView(eye, target, Vector3.Up);
        _camera.UpdateOrbit(Vector3.Zero);
    }

    /// <summary>The turn (about the normal of the two directions) that takes <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static Quat TurnFromTo(Vec3 from, Vec3 to)
    {
        var a = from.Normalized;
        var b = to.Normalized;
        var axis = Vec3.Cross(a, b);
        if (axis.SqrMagnitude < 1e-18)
            return Quat.Identity;
        return Quat.FromAxisAngle(axis.Normalized, System.Math.Acos(System.Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0)));
    }

    private static string Show(Vec3 v) => $"({v.X:0.000},{v.Y:0.000},{v.Z:0.000})";
}
