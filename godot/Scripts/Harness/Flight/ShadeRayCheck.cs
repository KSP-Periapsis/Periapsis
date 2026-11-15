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
/// <c>shade-&lt;case&gt;.png</c>. The overlay is <see cref="SolarRayOverlay"/> (the same drawing as the flight's "Show solar rays" toggle, plan 1715).
/// <para>
/// Plan 1715: the pictures are taken in daylight. The scenario fails when the craft is in the planet's shadow or in its penumbra at a reading (a night picture shows
/// nothing), each panel's EC/s is written beside its share, the HUD is hidden, and the camera stands on the sun's side of the craft so the sun lights the face it shows.
/// </para>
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

    /// <summary>
    /// Plan 1715: the rails warp that takes the craft out of the planet's shadow (the start of the default orbit is in it: the 1703 pictures were taken there, at
    /// night). The warp runs until the sun is in full view, and it is held to <see cref="DaylightGiveUpSeconds"/> of harness time.
    /// </summary>
    private const double DaylightWarp = 200.0;
    private const double DaylightGiveUpSeconds = 8.0;

    /// <summary>The stock 1x6 panel's part name (the craft files of this scenario carry four).</summary>
    private const string PanelPartName = "solarPanels4";

    /// <summary>Below this share of the sun the craft is in the planet's penumbra and the scenario fails (plan 1715: a picture must be in full daylight).</summary>
    private const double DaylightShare = 0.999;

    /// <summary>Plan 1718: how far a drawn ray may lean from the sun (degrees).</summary>
    private const double ParallelDegrees = 0.5;

    private static double AngleDegrees(Vector3 a, Vector3 b) =>
        System.Math.Acos(System.Math.Clamp(a.Dot(b), -1.0, 1.0)) * 180.0 / System.Math.PI;

    /// <summary>How far the camera stands from the craft's middle (metres), on the sun's side.</summary>
    private const double CameraDistance = 6.5;

    private bool _deployed;

    /// <summary>One direction of the sun in the craft's assembly frame, and what it should show.</summary>
    public readonly record struct SunCase(string Name, Vec3 SunAssembly, bool ExpectAllClear);

    /// <summary>
    /// The directions the scenario runs: upper right of the craft (the owner's screenshot: the dish below and beside panel 0, on the side away from the sun), straight
    /// overhead (no part but the panels' own is in the way), and from the far side of the dish (dish away from the sun again). Assembly frame, +Y up the craft.
    /// </summary>
    public static readonly IReadOnlyList<SunCase> Cases = new[]
    {
        // Plan 1718: the panels now sit at the tank's middle height (flush on its skin, as the stock panels sit on their part), not above it, so the tank itself
        // shades the inner part of a panel whose far side faces the sun. No case expects every panel clear any more; the readings are checked against the drawn rays.
        new SunCase("upper-right", new Vec3(0.7, 0.7, 0.0), ExpectAllClear: false),
        new SunCase("overhead", new Vec3(0.3, 1.0, -0.3), ExpectAllClear: false),
        new SunCase("far-side", new Vec3(-0.6, 0.8, 0.2), ExpectAllClear: false),
    };

    private readonly DemoFreePlaySession _session;
    private readonly Func<Node3D?> _vesselRoot;
    private readonly OrbitCamera _camera;
    private readonly Func<Vector3> _sunDirection;
    private readonly Action<bool> _setHudVisible;
    private readonly string _outDir;
    private readonly Action<string> _saveShot;
    private readonly Action _finish;
    private readonly Action<string> _log;
    private readonly List<Dictionary<string, object?>> _report = new();
    private readonly List<string> _failures = new();
    private readonly SolarRayOverlay _rays = new();
    private bool _hudHidden;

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
    /// <param name="sunDirection">The direction to the sun in the flight scene's world (the light's own), which the camera stands on the side of.</param>
    /// <param name="setHudVisible">Shows or hides the flight HUD (plan 1715: the pictures are taken without it).</param>
    public ShadeRayCheck(DemoFreePlaySession session, Func<Node3D?> vesselRoot, OrbitCamera camera, Func<Vector3> sunDirection, Action<bool> setHudVisible, string outDir, Action<string> saveShot, Action finish, Action<string> log)
    {
        _session = session;
        _vesselRoot = vesselRoot;
        _camera = camera;
        _sunDirection = sunDirection;
        _setHudVisible = setHudVisible;
        _outDir = outDir;
        _saveShot = saveShot;
        _finish = finish;
        _log = log;
    }

    /// <summary>The vessel root the overlay hangs under, or null when there is none (then nothing is drawn). The overlay follows the root when the head builds a new one.</summary>
    private Node3D? CurrentRoot()
    {
        var root = _vesselRoot();
        if (root is null || !GodotObject.IsInstanceValid(root))
            return null;
        _rays.AttachTo(root);
        return root;
    }

    public static bool IsScenario(string? scenario) => scenario == Scenario;

    /// <summary>The time warp the harness steps the flight at this frame (1 once the craft is in daylight; the rails warp while it is not).</summary>
    public double Warp { get; private set; } = 1.0;

    private bool _daylight;

    /// <summary>
    /// Turns the craft to the case's sun direction when its case starts (before the step, as the other checks do). Before the first case, warps the flight
    /// until the craft is out of the planet's shadow (plan 1715).
    /// </summary>
    public void DriveBeforeStep(double t)
    {
        if (!_daylight && t >= DeploySeconds)
        {
            if (!_session.LastEcInShadow && _session.LastEcSunShare >= DaylightShare)
            {
                _daylight = true;
                Warp = 1.0;
                _log($"[Periapsis.Godot] solar-shade: in daylight (sun share {_session.LastEcSunShare:0.000}) at harness {t:0.0} s");
            }
            else if (t >= DaylightGiveUpSeconds)
            {
                _daylight = true;
                Warp = 1.0;
                _failures.Add($"the craft did not come out of the planet's shadow by {t:0.0} s (sun share {_session.LastEcSunShare:0.000})");
            }
            else
            {
                Warp = DaylightWarp;
                return;
            }
        }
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
        var fans = _session.PanelShadeRays(SolarRayOverlay.RayLength);
        if (root is null)
            return;
        if (!_hudHidden)
        {
            _setHudVisible(false);
            _hudHidden = true;
        }
        _rays.Draw(fans, _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts, _session.PrimaryCentreOfMassBodyFrame);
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
        var sunShare = _session.LastEcSunShare;
        var inShadow = _session.LastEcInShadow;
        if (inShadow || sunShare < DaylightShare)
            _failures.Add($"{sunCase.Name}: the craft is in the planet's shadow (sun share {sunShare:0.000}, occluder body {_session.LastEcOccluderBodyId?.ToString() ?? "none"}): the picture would be dark");
        var names = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts?
            .Where(p => p.PartInstanceId is not null)
            .ToDictionary(p => p.PartInstanceId!, p => p.PartName ?? "?", StringComparer.Ordinal) ?? new Dictionary<string, string>();
        var panels = new List<Dictionary<string, object?>>();
        var totalEc = 0.0;
        // Plan 1718: the drawn rays as the picture shows them. Each ray's drawn direction (the head's map of its body-frame direction) and the same ray in the world
        // (the craft root's rotation applied) are compared with the sun: the body-frame sun and the scene's light. Every ray runs parallel to it within 0.5 degrees.
        var bodySunDrawn = GodotFrames.Direction(_session.SunDirectionBodyFrame.Normalized);
        var rootBasis = CurrentRoot()?.GlobalTransform.Basis ?? Basis.Identity;
        var lightDirection = _sunDirection().Normalized();
        var worstBody = 0.0;
        var worstLight = 0.0;
        var rayCount = 0;
        foreach (var fan in fans)
            for (var s = 0; s < fan.Origins.Length; s++)
            {
                var drawn = GodotFrames.Direction(fan.Ends[s] - fan.Origins[s]).Normalized();
                worstBody = System.Math.Max(worstBody, AngleDegrees(drawn, bodySunDrawn));
                worstLight = System.Math.Max(worstLight, AngleDegrees((rootBasis * drawn).Normalized(), lightDirection));
                rayCount++;
            }
        if (rayCount > 0 && (worstBody > ParallelDegrees || worstLight > ParallelDegrees))
            _failures.Add($"{sunCase.Name}: the drawn rays are not parallel to the sun: worst {worstBody:0.00} degrees from the body sun, {worstLight:0.00} from the light");
        _report.Add(new Dictionary<string, object?> { ["case"] = sunCase.Name + " drawn rays", ["rays"] = rayCount, ["worstDegreesFromBodySun"] = System.Math.Round(worstBody, 4), ["worstDegreesFromLight"] = System.Math.Round(worstLight, 4) });
        foreach (var fan in fans)
        {
            var clear = fan.HitPartIds.Count(h => h is null);
            var fanShare = (double)clear / fan.HitPartIds.Length;
            var simShare = _session.ShadedPanels.ContainsKey(fan.PartInstanceId) ? 0.0
                : _session.PartlyShadedPanels.TryGetValue(fan.PartInstanceId, out var lit) ? lit : 1.0;
            var ecPerSecond = _session.GetSolarPanelExposure(DemoFreePlaySession.PrimaryVesselIndex, fan.PartInstanceId) is { } exposure ? exposure.EcPerSecond : 0.0;
            totalEc += ecPerSecond;
            var blockers = fan.HitPartIds.Where(h => h is not null).Select(h => names.TryGetValue(h!, out var n) ? n + " " + h : h!).Distinct().ToArray();
            panels.Add(new Dictionary<string, object?>
            {
                ["panel"] = names.TryGetValue(fan.PartInstanceId, out var pn) ? pn + " " + fan.PartInstanceId : fan.PartInstanceId,
                ["simShare"] = System.Math.Round(simShare, 3),
                ["rayShare"] = System.Math.Round(fanShare, 3),
                ["ecPerSecond"] = System.Math.Round(ecPerSecond, 4),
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
            ["ecInShadow"] = inShadow,
            ["sunShare"] = System.Math.Round(sunShare, 4),
            ["occluderBodyId"] = _session.LastEcOccluderBodyId,
            ["totalEcPerSecond"] = System.Math.Round(totalEc, 4),
            ["panels"] = panels,
        });
        _log("[Periapsis.Godot] solar-shade: " + sunCase.Name + ": " + string.Join(" ", panels.Select(p => $"{p["simShare"]:0.00} {p["ecPerSecond"]:0.000} EC/s"))
            + $"; sun share {sunShare:0.000}, in shadow {inShadow}; root {CurrentRoot()?.GlobalPosition}, camera {_camera.GlobalPosition}, fans {fans.Count}, overlay drawn {_rays.Drawn}");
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

    /// <summary>
    /// Frames the craft from the side of the sun: the camera stands between the craft and the sun, a little above, so the face the sun lights is the one it sees.
    /// The craft's middle is at the centre of the picture.
    /// </summary>
    private void PlaceCamera(Node3D root)
    {
        var target = root.GlobalPosition + new Vector3(0, 0.3f, 0);
        // Plan 1718: the camera stands to the SIDE of the sun, not on its side. With the sun behind the camera the parallel rays converge in perspective and read as
        // fanning out; square to the sun they read parallel. The side is the horizontal direction perpendicular to the sun.
        var toSun = _sunDirection().Normalized();
        var side = toSun.Cross(Vector3.Up);
        if (side.LengthSquared() < 1e-6f)
            side = toSun.Cross(Vector3.Right);
        side = side.Normalized();
        var eye = target + side * (float)CameraDistance + new Vector3(0, 0.5f, 0);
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
