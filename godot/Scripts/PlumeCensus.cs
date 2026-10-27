// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 322 harness part of <c>plumes</c>: every engine part of the catalogue gets its plume nodes built, is driven at throttle 0.3 / 0.6 / 1.0, and the
/// drawn cone is measured: the base radius against the bell exit (constant across throttles), the length against thrust.
/// </summary>
internal sealed partial class PlumeCensus
{
    private static readonly double[] Throttles = { 0.3, 0.6, 1.0 };

    private readonly VesselNodes _vessel;
    private readonly OrbitCamera? _camera;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly List<string> _fails = new();
    private readonly List<object> _rows = new();
    private readonly List<object> _variantRows = new();
    private Node3D? _parent;
    private int _phase;
    private bool _built;

    private readonly SortedDictionary<string, int> _nozzleCounts = new();
    private int _engines, _nozzles, _measured, _fallback, _noFlame;
    private double _worstBellError, _worstThrottleSpread;
    private int _lengthSamples, _lengthOrderViolations;
    private double _thrustLengthMinRatio = double.MaxValue, _thrustLengthMaxRatio;

    /// <summary>True once the measurements and the close-up shots are done.</summary>
    public bool Finished => _phase == 6 || _phase == 8 || _phase == 10 || _phase == 12 || _phase >= 14;

    public PlumeCensus(VesselNodes vessel, OrbitCamera? camera, Action<string> saveShot, string outDir)
    {
        _vessel = vessel;
        _camera = camera;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    public void Step()
    {
        if (_phase == 5)
        {
            StepGallery();
            return;
        }
        if (_phase == 7)
        {
            StepJetLook();
            return;
        }
        if (_phase == 11)
        {
            StepExpansion();
            return;
        }
        if (_phase == 9)
        {
            StepAerospike();
            return;
        }
        if (_phase == 13)
        {
            StepFit();
            return;
        }
        if (_phase >= 6)
            return;
        if (!_built)
        {
            _built = true;
            Build();
            return;
        }
    }

    private void Build()
    {
        _parent = new Node3D { Name = "PlumeCensus" };
        _vessel.Root.AddChild(_parent);
        var census = _vessel.BuildEngineCensus(_parent);
        var points = new List<(double Thrust, double Length)>();
        foreach (var (part, plumes) in census)
        {
            _engines++;
            if (plumes is null)
            {
                _fails.Add($"{part}: engine without plume nodes");
                continue;
            }
            foreach (var nozzle in plumes.Nozzles)
            {
                _nozzles++;
                plumes.Apply(true, 1.0, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, 0.0);
                if (!nozzle.Visible)
                {
                    // Plan 357: the engine's effects define no flame (a jet's smoke trail); nothing is drawn.
                    _noFlame++;
                    _rows.Add(new { part, flame = "none", thrustKn = Math.Round(nozzle.MaxThrustNewtons / 1000.0, 1) });
                    continue;
                }
                if (nozzle.BellMeasured) _measured++; else _fallback++;
                var radii = new List<double>();
                var lengths = new List<double>();
                foreach (var throttle in Throttles)
                {
                    plumes.Apply(true, throttle, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, 0.0);
                    if (!nozzle.Visible)
                        break;
                    var radius = nozzle.Node.GlobalTransform.Basis.X.Length();
                    var length = nozzle.Node.GlobalTransform.Basis.Y.Length();
                    radii.Add(radius);
                    lengths.Add(length);
                    points.Add((nozzle.MaxThrustNewtons * throttle, length / (nozzle.IsRing ? AerospikeRules.LengthScale : EngineEffects.LengthScale(nozzle.FlameStyle ?? nozzle.Style))));
                    if (nozzle.BellMeasured)
                    {
                        var expected = nozzle.NozzleRadiusMetres * (nozzle.IsRing ? 1.0 : EngineEffects.WidthScale(nozzle.FlameStyle ?? nozzle.Style));
                        var error = Math.Abs(radius - expected) / expected;
                        _worstBellError = Math.Max(_worstBellError, error);
                        if (error > 0.03)
                            _fails.Add($"{part}: cone base radius {radius:F3} m differs from the bell exit {nozzle.NozzleRadiusMetres:F3} m by {error:P1} at throttle {throttle}");
                    }
                }
                var spread = (radii.Max() - radii.Min()) / radii.Max();
                _worstThrottleSpread = Math.Max(_worstThrottleSpread, spread);
                if (spread > 1e-4)
                    _fails.Add($"{part}: cone base radius changes with throttle ({radii.Min():F4} to {radii.Max():F4} m)");
                if (!(lengths[0] < lengths[1] && lengths[1] < lengths[2]))
                    _fails.Add($"{part}: length does not grow with throttle ({string.Join(", ", lengths.Select(l => l.ToString("F2")))})");
                _rows.Add(new
                {
                    part,
                    flame = (nozzle.FlameStyle ?? nozzle.Style).ToString(),
                    measured = nozzle.BellMeasured,
                    thrustKn = Math.Round(nozzle.MaxThrustNewtons / 1000.0, 1),
                    baseRadius = Math.Round(radii[2], 3),
                    thrustRadius = Math.Round(ExhaustRules.NozzleRadiusMetres(nozzle.MaxThrustNewtons), 3),
                    bellRadius = Math.Round(nozzle.NozzleRadiusMetres, 3),
                    exitOffset = Math.Round(nozzle.ExitOffsetMetres, 3),
                    profileDepth = Math.Round(nozzle.ProfileDepthMetres, 3),
                    profile = nozzle.Profile.Select(v => Math.Round(v, 3)).ToList(),
                    lengths = lengths.Select(l => Math.Round(l, 2)).ToList(),
                });
            }
        }
        // Length against thrust across every engine and throttle: sorted by thrust, the lengths must not fall.
        var sorted = points.OrderBy(p => p.Thrust).ToList();
        for (var i = 1; i < sorted.Count; i++)
        {
            _lengthSamples++;
            if (sorted[i].Length < sorted[i - 1].Length - 1e-6)
                _lengthOrderViolations++;
        }
        foreach (var (thrust, length) in sorted.Where(p => p.Thrust > 0))
        {
            var ratio = length / Math.Sqrt(thrust);
            _thrustLengthMinRatio = Math.Min(_thrustLengthMinRatio, ratio);
            _thrustLengthMaxRatio = Math.Max(_thrustLengthMaxRatio, ratio);
        }
        if (_lengthOrderViolations > 0)
            _fails.Add($"{_lengthOrderViolations} of {_lengthSamples} thrust-ordered neighbours had a shorter plume at the higher thrust");
        foreach (var (_, plumes) in census)
            plumes?.HideAll();

        GimbalCheck();

        // Plan 377: the nozzles drawn per engine, base variant and every variant of the engines that have them.
        foreach (var (part, plumes) in census)
            _nozzleCounts[part] = plumes?.Nozzles.Count ?? 0;
        foreach (var (part, variant, plumes) in _vessel.BuildEngineVariantCensus(_parent))
        {
            _nozzleCounts[$"{part}/{variant}"] = plumes?.Nozzles.Count ?? 0;
            if (plumes is not null)
            {
                plumes.Apply(true, 1.0, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, 0.0);
                foreach (var nozzle in plumes.Nozzles)
                {
                    if (nozzle.Visible)
                        _variantRows.Add(new { part, variant, measured = nozzle.BellMeasured, baseRadius = Math.Round(nozzle.Node.GlobalTransform.Basis.X.Length(), 3), bellRadius = Math.Round(nozzle.NozzleRadiusMetres, 3), exitOffset = Math.Round(nozzle.ExitOffsetMetres, 3), profileDepth = Math.Round(nozzle.ProfileDepthMetres, 3), profile = nozzle.Profile.Select(v => Math.Round(v, 3)).ToList() });
                }
            }
            plumes?.HideAll();
        }
        // Plan 377: the variants of the two-bell engine show their own bells only (one plume per bell, none from a hidden variant's).
        foreach (var (key, want) in new[] { ("liquidEngine2-2_v2/SingleBell", 1), ("liquidEngine2-2_v2/DoubleBell", 2) })
        {
            if (_nozzleCounts.TryGetValue(key, out var have) && have != want)
                _fails.Add($"{key}: {have} plumes, expected {want}");
        }

        _parent.QueueFree();
        // Plan 361: PERIAPSIS_JET_LOOK=1 runs the jet shimmer and trail gallery (phase 7) after the other galleries.
        _phase = FitRequested ? 13 : ExpansionRequested ? 11 : AerospikeRequested ? 9 : GalleryMode is "1" or "bells" or "gimbal" or "poodle" or "hydrolox" ? 5 : JetLookRequested ? 7 : 6;
    }

    // ---- plan 385: the plume follows the gimbal ------------------------------------------------------------------

    private readonly List<object> _gimbalRows = new();

    /// <summary>
    /// Every engine with a gimbal is built with its poses, deflected 0.1 rad in pitch and in yaw (the part's own range limits it), and its plumes drawn. Each nozzle's thrust transform is read
    /// in the world before and after: the exhaust must have turned by exactly that world rotation (0.1 deg), so a nozzle the pose moves swings its plume and one it does not move keeps it,
    /// and the exit must stay on the thrust transform's exhaust line. A nozzle that turned more than half a degree and whose plume did not is the bug this plan fixes.
    /// </summary>
    private void GimbalCheck()
    {
        var parent = new Node3D { Name = "GimbalCensus" };
        _vessel.Root.AddChild(parent);
        foreach (var (part, plumes, poses) in _vessel.BuildEngineGimbalCensus(parent))
        {
            if (plumes is null || poses is null || poses.GimbalNodes.Count == 0)
                continue;
            plumes.Apply(true, 1.0, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, 0.0);
            var restDirections = plumes.Nozzles.Select(n => n.ExhaustWorld).ToList();
            var restBases = plumes.Nozzles.Select(n => n.ThrustNode.GlobalBasis.Orthonormalized()).ToList();
            poses.ApplyGimbal(0.1, 0.1);
            plumes.Apply(true, 1.0, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, 0.0);
            for (var i = 0; i < plumes.Nozzles.Count; i++)
            {
                var nozzle = plumes.Nozzles[i];
                var world = nozzle.ThrustNode.GlobalBasis.Orthonormalized() * restBases[i].Inverse();
                var nodeTurn = world.GetRotationQuaternion().GetAngle();
                var expected = (world * restDirections[i]).Normalized();
                var exhaustTurn = Math.Acos(Math.Clamp(nozzle.ExhaustWorld.Dot(restDirections[i]), -1.0, 1.0));
                var error = Math.Acos(Math.Clamp(nozzle.ExhaustWorld.Dot(expected), -1.0, 1.0));
                var exitError = (nozzle.ExitWorld - (nozzle.ThrustNode.GlobalPosition + nozzle.ExhaustWorld * (float)nozzle.ExitOffsetMetres)).Length();
                _gimbalRows.Add(new
                {
                    part,
                    nozzle = i,
                    linked = nozzle.GimbalLinked,
                    nodeTurnDegrees = Math.Round(Mathf.RadToDeg(nodeTurn), 3),
                    exhaustTurnDegrees = Math.Round(Mathf.RadToDeg(exhaustTurn), 3),
                    errorDegrees = Math.Round(Mathf.RadToDeg(error), 4),
                });
                if (error > Mathf.DegToRad(0.1))
                    _fails.Add($"{part}[{i}]: the nozzle turned {Mathf.RadToDeg(nodeTurn):F2} deg and its plume {Mathf.RadToDeg(exhaustTurn):F2} deg, {Mathf.RadToDeg(error):F2} deg off the nozzle's own turn");
                if (nodeTurn > Mathf.DegToRad(0.5) && exhaustTurn < Mathf.DegToRad(0.1))
                    _fails.Add($"{part}[{i}]: the nozzle swung {Mathf.RadToDeg(nodeTurn):F2} deg and the plume stayed put");
                if (nozzle.GimbalLinked == false)
                    _fails.Add($"{part}[{i}]: the thrust transform does not hang under the gimbal transform");
                if (exitError > 1e-4)
                    _fails.Add($"{part}[{i}]: the plume's exit is {exitError:F4} m off the thrust transform's exhaust line");
            }
            plumes.HideAll();
        }
        parent.QueueFree();
    }

    // ---- plan 357 gallery: one engine of each kind, full throttle at sea level, side-on ----------------------------

    private static readonly (string Part, bool Secondary, string Label)[] JetGallery =
    {
        ("miniJetEngine", false, "juno"), ("JetEngine", false, "wheesley"), ("turboFanEngine", false, "whiplash"),
        ("turboJet", false, "panther-dry"), ("turboJet", true, "panther-wet"), ("turboFanSize2", false, "goliath"),
        ("RAPIER", false, "rapier-air"), ("RAPIER", true, "rapier-closed"), ("liquidEngine3_v2", false, "rocket"),
    };

    /// <summary>Plan 385: <c>PERIAPSIS_PLUME_GALLERY=bells</c>: the stock rocket engines side-on at full throttle, to compare the plume's base with the drawn bell (<c>effects-bell-&lt;label&gt;.png</c>).</summary>
    private static readonly (string Part, bool Secondary, string Label)[] BellGallery =
    {
        ("liquidEngine2", false, "swivel"), ("liquidEngine2_v2", false, "swivel-v2"), ("liquidEngine", false, "reliant"), ("liquidEngine_v2", false, "reliant-v2"),
        ("liquidEngine3", false, "terrier"), ("liquidEngine3_v2", false, "terrier-v2"), ("liquidEngineMini", false, "spark"), ("liquidEngine2-2", false, "poodle"),
        ("engineLargeSkipper", false, "skipper"), ("liquidEngine1-2", false, "mainsail"), ("nuclearEngine", false, "nerv"),
    };

    /// <summary>Plan 385: <c>PERIAPSIS_PLUME_GALLERY=gimbal</c>: an engine at full throttle with the gimbal deflected, side-on (<c>effects-gimbal-&lt;label&gt;.png</c>); <c>PERIAPSIS_PLUME_FIXED_AXIS=1</c> for the old plume.</summary>
    private static readonly (string Part, bool Secondary, string Label)[] GimbalGallery =
    {
        ("liquidEngine2", false, "swivel"), ("SSME", false, "ssme"), ("radialLiquidEngine1-2", false, "thud"),
    };

    /// <summary>Plan 518: <c>PERIAPSIS_PLUME_GALLERY=poodle</c>: the Poodle-class engine in each of its two bell variants, side-on at full throttle (<c>effects-poodle-&lt;label&gt;.png</c>).</summary>
    private static readonly (string Part, bool Secondary, string Label)[] PoodleGallery =
    {
        ("liquidEngine2-2_v2/SingleBell", false, "single"), ("liquidEngine2-2_v2/DoubleBell", false, "double"),
    };

    /// <summary>Plan 597: <c>PERIAPSIS_PLUME_GALLERY=hydrolox</c>: the four hydrolox engines and two kerosene engines beside them, side-on at full throttle (<c>effects-hydro-&lt;label&gt;.png</c>); <c>PERIAPSIS_PLUME_AMBIENT_ATM</c> sets the air (1 sea level, 0 vacuum).</summary>
    private static readonly (string Part, bool Secondary, string Label)[] HydroloxGallery =
    {
        ("SSME", false, "vector"), ("Size3AdvancedEngine", false, "rhino"), ("liquidEngine2-2_v2/SingleBell", false, "poodle"), ("LiquidEngineRE-I2", false, "skiff"),
        ("liquidEngine2_v2", false, "kerosene-swivel"), ("liquidEngine1-2", false, "kerosene-mainsail"),
    };

    private static readonly string GalleryMode = System.Environment.GetEnvironmentVariable("PERIAPSIS_PLUME_GALLERY") ?? "";
    private static readonly (string Part, bool Secondary, string Label)[] Gallery = GalleryMode switch { "bells" => BellGallery, "gimbal" => GimbalGallery, "poodle" => PoodleGallery, "hydrolox" => HydroloxGallery, _ => JetGallery };
    private static string GalleryPrefix => GalleryMode switch { "bells" => "effects-bell-", "gimbal" => "effects-gimbal-", "poodle" => "effects-poodle-", "hydrolox" => "effects-hydro-", _ => "effects-jet-" };
    private PartPoseNodes? _galleryPoses;
    private Basis? _galleryRestBasis;
    private Vector3? _galleryTurnAxis;

    private int _galleryIndex, _galleryFrame, _gallerySeq;
    private PlumeNodes? _galleryPlumes;
    private Node3D? _galleryParent;
    private double _galleryTime;
    private readonly List<object> _galleryRows = new();

    private void StepGallery()
    {
        if (_camera is null || _galleryIndex >= Gallery.Length)
        {
            _camera?.ClearFreeView();
            _galleryParent?.QueueFree();
            _phase = JetLookRequested ? 7 : 6;
            return;
        }
        var (part, secondary, label) = Gallery[_galleryIndex];
        if (_galleryPlumes is null)
        {
            _galleryParent?.QueueFree();
            _galleryParent = new Node3D { Name = "PlumeGallery" };
            // Under the vessel root's parent, not the root: staging rebuilds the root's children.
            (_vessel.Root.GetParent() ?? _vessel.Root).AddChild(_galleryParent);
            _galleryParent.GlobalPosition = _vessel.Root.GlobalPosition + new Vector3(0f, 90f, 40f);
            // Plan 518: "part/Variant" builds the part in that variant.
            var slash = part.IndexOf('/');
            _galleryPlumes = _vessel.BuildEnginePartPosed(slash < 0 ? part : part[..slash], _galleryParent, out _galleryPoses, slash < 0 ? null : part[(slash + 1)..]);
            _galleryFrame = 0;
            if (_galleryPlumes is null)
            {
                _galleryRows.Add(new { label, part, error = "no engine part" });
                _galleryIndex++;
                return;
            }
        }
        _galleryTime += 1.0 / 60.0;
        if (GalleryMode == "gimbal" && _galleryPoses is not null)
        {
            // The camera looks along the nozzle's turn axis (so the swing lies in the picture): the world rotation of the thrust transform between rest and now.
            var thrustNode = _galleryPlumes.Nozzles[0].ThrustNode;
            _galleryRestBasis ??= thrustNode.GlobalBasis.Orthonormalized();
            _galleryPoses.ApplyGimbal(0.3, 0.0);
            var q = (thrustNode.GlobalBasis.Orthonormalized() * _galleryRestBasis.Value.Inverse()).GetRotationQuaternion();
            if (q.GetAngle() > 1e-3)
                _galleryTurnAxis = q.GetAxis().Normalized();
        }
        _galleryPlumes.Apply(true, 1.0, double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_PLUME_AMBIENT_ATM"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var atm) ? atm : 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, _galleryTime, secondary);
        var nozzle = _galleryPlumes.Nozzles[0];
        var focus = nozzle.ThrustNode.GlobalPosition + -(_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up).Normalized() * 1.2f;
        var distance = part == "liquidEngine3_v2" ? 10f : GalleryMode is "bells" or "poodle" or "hydrolox" ? (part == "Size3AdvancedEngine" || part == "SSME" ? 10f : 6f) : 5f;
        // From below the plume, looking up a little, so the background is sky and an additive flame reads against it.
        var up = (_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up).Normalized();
        var side = up.Cross(Vector3.Right).Normalized();
        if (side.LengthSquared() < 0.5f)
            side = up.Cross(Vector3.Forward).Normalized();
        if (GalleryMode == "gimbal" && _galleryTurnAxis is { } axis)
            side = axis;
        var below = System.Environment.GetEnvironmentVariable("PERIAPSIS_PLUME_VIEW") == "below";
        if (below)
        {
            // Plan 580: looking up into the bell from under and a little to the side, along the exhaust direction.
            var exit = nozzle.ExitWorld;
            var back = nozzle.ExhaustWorld.Normalized();
            _camera.SetFreeView(exit + back * (0.9f * distance) + side * (0.35f * distance), exit, up);
        }
        else
            _camera.SetFreeView(focus + side * distance - up * (0.2f * distance), focus, up);
        if (++_galleryFrame < 6)
            return;
        // Plan 570: PERIAPSIS_PLUME_SEQUENCE=1 takes three shots 0.5 s apart (<label>-s0..s2) to show the soot streaks changing.
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_PLUME_SEQUENCE") == "1" && _gallerySeq < 3)
        {
            _saveShot(System.IO.Path.Combine(_outDir, $"{GalleryPrefix}{label}-s{_gallerySeq}.png"));
            _gallerySeq++;
            _galleryTime += 0.5;
            _galleryFrame = 0;
            return;
        }
        _gallerySeq = 0;
        var path = System.IO.Path.Combine(_outDir, $"{GalleryPrefix}{label}.png");
        _saveShot(path);
        // Plan 566: the rendered brightness along the plume's axis, from the bell exit (0) to the tail (1): the largest channel, 3x3 mean, of the frame.
        var profile = new List<double>();
        var image = _camera.GetViewport().GetTexture().GetImage();
        var tailWorld = nozzle.ExitWorld + nozzle.ExhaustWorld * (float)nozzle.LengthMetres;
        foreach (var f in new[] { 0.0, 0.01, 0.03, 0.06, 0.1, 0.15, 0.2, 0.3, 0.45, 0.6, 0.8 })
        {
            var s = _camera.UnprojectPosition(nozzle.ExitWorld.Lerp(tailWorld, (float)f));
            double sum = 0;
            for (var dx = -1; dx <= 1; dx++)
                for (var dy = -1; dy <= 1; dy++)
                {
                    var x = Math.Clamp((int)s.X + dx, 0, image.GetWidth() - 1);
                    var y = Math.Clamp((int)s.Y + dy, 0, image.GetHeight() - 1);
                    var c = image.GetPixel(x, y);
                    sum += Math.Max(c.R, Math.Max(c.G, c.B));
                }
            profile.Add(Math.Round(sum / 9.0, 3));
        }
        // Plan 580: pixels over the bell's mouth (a disc of 0.7 bell radius around the exit centre): the fraction that is bright (plume colour, not the dark bell interior).
        int discTotal = 0, discBright = 0;
        {
            var centre = _camera.UnprojectPosition(nozzle.ExitWorld);
            var edgeScreen = _camera.UnprojectPosition(nozzle.ExitWorld + _camera.GlobalBasis.X * (float)(0.7 * nozzle.NozzleRadiusMetres));
            var rad = Math.Max(2.0, Math.Abs(edgeScreen.X - centre.X));
            for (var dx = -(int)rad; dx <= (int)rad; dx += 2)
                for (var dy = -(int)rad; dy <= (int)rad; dy += 2)
                {
                    if (dx * dx + dy * dy > rad * rad)
                        continue;
                    var x = Math.Clamp((int)centre.X + dx, 0, image.GetWidth() - 1);
                    var y = Math.Clamp((int)centre.Y + dy, 0, image.GetHeight() - 1);
                    var c = image.GetPixel(x, y);
                    discTotal++;
                    if (Math.Max(c.R, Math.Max(c.G, c.B)) > 0.6f)
                        discBright++;
                }
        }
        _galleryRows.Add(new
        {
            mouthBrightFraction = discTotal == 0 ? 0.0 : Math.Round((double)discBright / discTotal, 3),
            mouthSamples = discTotal,
            brightnessAlongAxis = profile,
            // Plan 570: the blended kerosene look; its alpha at the exit is near_gain * exp(0) * facing term = 1 (the shader's opaque term).
            liquidLook = nozzle.Material.Shader is { } sh && sh.Code.Contains("blend_mix"),
            exitAlpha = nozzle.Material.Shader is { } sh2 && sh2.Code.Contains("blend_mix") ? Math.Min(1.0, (double)nozzle.Material.GetShaderParameter("near_gain")) : 0.0,
            label,
            part,
            hydrolox = _galleryPlumes.Hydrolox,
            secondary,
            flame = nozzle.Visible ? (nozzle.FlameStyle ?? nozzle.Style).ToString() : "none",
            nozzles = _galleryPlumes.Nozzles.Count,
            baseRadius = nozzle.Visible ? Math.Round(nozzle.Node.GlobalTransform.Basis.X.Length(), 3) : 0.0,
            bellRadius = Math.Round(nozzle.NozzleRadiusMetres, 3),
            length = Math.Round(nozzle.LengthMetres, 2),
            measured = nozzle.BellMeasured,
        });
        _galleryPlumes.HideAll();
        _galleryPlumes = null;
        _galleryRestBasis = null;
        _galleryTurnAxis = null;
        _galleryIndex++;
    }

    public IReadOnlyList<string> Fails => _fails;

    public object Report() => new
    {
        engines = _engines,
        nozzles = _nozzles,
        bellMeasured = _measured,
        fallbackThrustRadius = _fallback,
        nozzlesWithoutFlame = _noFlame,
        gallery = _galleryRows,
        fitMismatches = _fitMismatches,
        fitTable = _fitLines,
        fit = _fitRows,
        jetLook = _jetLookReport,
        aerospike = _aerospikeRows,
        expansion = _expansionRows,
        nozzleCounts = _nozzleCounts,
        worstBellRadiusError = Math.Round(_worstBellError, 5),
        worstThrottleWidthChange = Math.Round(_worstThrottleSpread, 7),
        lengthSamples = _lengthSamples,
        lengthOrderViolations = _lengthOrderViolations,
        lengthOverSqrtThrustMinMax = new[] { Math.Round(_thrustLengthMinRatio, 5), Math.Round(_thrustLengthMaxRatio, 5) },
        gimbalRows = _gimbalRows,
        engineRows = _rows,
        variantRows = _variantRows,
    };
}
