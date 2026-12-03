// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The sky of the flight scene (plan 283): an atmosphere shell around every body that has air, the starfield behind it, and the numbers that follow from them
/// (the sky brightness overhead, the colour of the sunlight, how much of the sun the craft sees). The shell is a back-face additive sphere under the body's spin
/// root, drawn by <see cref="AtmosphereShaders.Shell"/>; every constant and every derived number comes from <see cref="AtmosphereRules"/>, the rules the Unity head
/// uses too. The map view draws on another layer and shows neither the shell nor the sky's day glow.
/// </summary>
public sealed class AtmosphereNodes
{
    /// <summary>Segments and rings of the shell mesh: fine enough that the limb is not a polygon from low orbit (as in the Unity head).</summary>
    private const int ShellSegments = 256, ShellRings = 128;

    private sealed class Shell
    {
        public MeshInstance3D Node = null!;
        public ShaderMaterial Material = null!;
        public AtmosphereScatter Settings;
        public double RadiusMetres;
    }

    private readonly Godot.Environment _environment;
    private readonly Dictionary<int, Shell> _shells = new();
    private readonly Dictionary<int, BodyAtmosphereVisual?> _visuals = new();
    private SphereMesh? _mesh;
    private bool _probe;

    private bool _harnessHidden;
    private bool _hazeOff;

    /// <summary>Plan 379: the body whose air the haze globals describe this frame (the one the camera is at), or -1 with no haze. Only that body's far globe is hazed: its air is not the Mun's.</summary>
    public int HazeBodyId { get; private set; } = -1;

    /// <summary>Plan 379: the map view draws the bodies at map scale with its own camera, where a haze worked out for the flight camera means nothing: no haze while it is open.</summary>
    public bool MapViewActive { get; set; }

    /// <summary>Plan 351 harness: turns the distance haze off (the before pictures and the frame cost of the haze).</summary>
    public void SetHazeEnabledForHarness(bool enabled) => _hazeOff = !enabled;

    /// <summary>The haze this frame: opacity of a surface 10 km away on level ground at the camera's height (0 with no air, in space or with the haze off); for the harness.</summary>
    public double HazeOpacityAt10Km { get; private set; }

    /// <summary>Plan 523: the focus body's haze as last given to the shaders (null: none). The harness reads the colour to work a surface's haze fraction from two pictures.</summary>
    public HazeShader.Params? LastHaze { get; private set; }

    /// <summary>Plan 466 harness: the starfield background replaced by a flat colour (what the sky shader costs).</summary>
    public void SetStarsHiddenForHarness(bool hidden) => _environment.BackgroundMode = hidden ? Godot.Environment.BGMode.Color : Godot.Environment.BGMode.Sky;

    /// <summary>Plan 345 harness: hides every shell (to measure what the sky costs).</summary>
    public void SetShellsHiddenForHarness(bool hidden) => _harnessHidden = hidden;

    /// <summary>
    /// Harness probe (plan 296): a flat magenta background and no shells, so the pixels where nothing is drawn can be told from any drawn pixel. Off restores the starfield.
    /// </summary>
    public void SetProbe(bool on)
    {
        _probe = on;
        _environment.BackgroundMode = on ? Godot.Environment.BGMode.Color : Godot.Environment.BGMode.Sky;
        _environment.BackgroundColor = new Color(1f, 0f, 1f);
    }

    /// <summary>Sky brightness straight overhead (0 in space, 1 a saturated day sky) over the body the craft is at, from the last update.</summary>
    public double ZenithBrightness { get; private set; }

    /// <summary>Colour of the sunlight reaching the camera through the air, brightest channel 1 (white above the air), from the last update.</summary>
    public Vec3 Sunlight { get; private set; } = new(1, 1, 1);

    /// <summary>
    /// How much of the sun the craft can see past the planet, 0..1 (<see cref="AtmosphereRules.SunVisibility(Vec3, Vec3, double, double)"/>): the sun light's energy
    /// and the smoke's light level. 1 until the first update.
    /// </summary>
    public double SunLevel { get; private set; } = 1.0;

    /// <summary>Brightness of the stars, 1 in space to 0 under a bright sky (<see cref="AtmosphereRules.StarExposure"/>).</summary>
    public double StarExposure { get; private set; } = 1.0;

    private int _focusBodyId = -1;

    /// <summary>
    /// The sky brightness the shared rules give straight overhead at a height over the surface of the focus body, with the sun at an elevation over the
    /// horizon there (plan 304); null when no shell is built. The harness compares the rendered number with it instead of with a fixed brightness.
    /// </summary>
    public double? RulesZenithBrightness(double heightMetres, double sunElevationDegrees)
    {
        if (!_shells.TryGetValue(_focusBodyId, out var shell))
            return null;
        var e = sunElevationDegrees * System.Math.PI / 180.0;
        var camera = new Vec3(0, 0.5 + heightMetres / (2.0 * shell.RadiusMetres), 0);
        var sun = new Vec3(System.Math.Cos(e), System.Math.Sin(e), 0);
        return AtmosphereRules.ZenithBrightness(camera, sun, shell.Settings);
    }

    private readonly Dictionary<int, float> _lastCameraRadii = new();

    /// <summary>Plan 1503: a shell whose whole disc is under this many pixels wide is hidden.</summary>
    private const double SubPixelShellPixels = 1.0;

    /// <summary><c>PERIAPSIS_SHELL_CULL=0</c> draws every shell (the harness's before).</summary>
    private static readonly bool ShellCullEnabled = System.Environment.GetEnvironmentVariable("PERIAPSIS_SHELL_CULL") != "0";

    private static double PixelAngle(Camera3D camera)
    {
        var height = System.Math.Max(camera.GetViewport().GetVisibleRect().Size.Y, 1.0);
        return 2.0 * System.Math.Tan(Mathf.DegToRad(camera.Fov) * 0.5) / height;
    }

    /// <summary>Plan 1503 harness: per shell the body id, whether the node is visible, and the camera's distance from the body centre in body radii.</summary>
    public string ShellInfo()
    {
        var parts = new List<string>();
        foreach (var (id, shell) in _shells)
            parts.Add($"body {id}: visible {shell.Node.Visible}, camera {(_lastCameraRadii.TryGetValue(id, out var r) ? r : -1f):F1} radii away");
        return string.Join("; ", parts);
    }

    /// <summary>Plan 2094 harness: one character per shell (1 visible, 0 hidden) in body id order, for the sky trace.</summary>
    public string VisibleShellBits()
    {
        var ids = new List<int>(_shells.Keys);
        ids.Sort();
        var bits = new System.Text.StringBuilder();
        foreach (var id in ids)
            bits.Append(_shells[id].Node.Visible ? '1' : '0');
        return bits.ToString();
    }

    /// <summary>Plan 2094 harness: the flat ambient energy and the background's star multiplier as last written.</summary>
    public (float Ambient, float StarMultiplier) EnvironmentNumbers => (_environment.AmbientLightEnergy, _environment.BackgroundEnergyMultiplier);

    /// <summary>Number of shells built.</summary>
    public int ShellCount => _shells.Count;

    /// <param name="environment">The scene's environment: its background becomes the starfield.</param>
    public AtmosphereNodes(Godot.Environment environment)
    {
        _environment = environment;
        _environment.BackgroundMode = Godot.Environment.BGMode.Sky;
        _environment.Sky = new Sky
        {
            SkyMaterial = new ShaderMaterial { Shader = new Shader { Code = AtmosphereShaders.Stars } },
            // The ambient light is a flat colour, so the sky is only ever drawn as the background: the smallest radiance map is enough.
            RadianceSize = Sky.RadianceSizeEnum.Size32,
        };
        _environment.BackgroundEnergyMultiplier = 1.0f;
        HazeShader.EnsureGlobals();
    }

    /// <summary>
    /// One frame. Builds a shell for each body with air the first time it is seen, aims every shell's shader at the camera and the sun, and works out the sky
    /// numbers for the body the craft is at. Call after the camera is posed.
    /// </summary>
    /// <param name="frame">The captured frame.</param>
    /// <param name="world">The world, for each body's visual parameters.</param>
    /// <param name="bodyNodeFor">The spin root of a body id, or null.</param>
    /// <param name="camera">The camera the sky is seen from.</param>
    /// <param name="towardsSunWorld">Godot world unit direction toward the sun.</param>
    /// <param name="focusBodyId">The body the craft is nearest (its dominant body), or -1 when there is none.</param>
    /// <param name="craftFromBodyCentre">The craft's position from the focus body's centre, sim axes (for the sun's visibility), or null.</param>
    /// <param name="globeFor">Plan 389: the far-globe material of a body id (it gets its own body's haze), or null.</param>
    /// <param name="towardsSunSim">Unit direction toward the sun in the same sim axes, or null.</param>
    public void Update(
        RenderFrameSnapshot frame, Sim.World.World? world, System.Func<int, Node3D?> bodyNodeFor, Camera3D camera, Vector3 towardsSunWorld, int focusBodyId,
        Vec3? craftFromBodyCentre, Vec3? towardsSunSim, System.Func<int, ShaderMaterial?>? globeFor = null)
    {
        var zenith = 0.0;
        var sunlight = new Vec3(1, 1, 1);
        var haze = false;
        var pixelAngle = PixelAngle(camera); // plan 1508: one per frame, not one per shell (a viewport and field-of-view read each)
        foreach (var body in frame.Bodies)
        {
            if (body.RadiusMetres <= 0 || bodyNodeFor(body.Id) is not { } root)
                continue;
            if (!VisualFor(world, body.Id, out var visual))
                continue;
            if (!_shells.TryGetValue(body.Id, out var shell))
            {
                shell = Create(root, visual!, body.RadiusMetres);
                _shells[body.Id] = shell;
            }

            // Without a craft there is no sun direction (the hub): no sky rather than one lit from a stale direction.
            // Shell space: the body's surface is radius 0.5, so metres from the centre are divided by twice the radius. The sun direction turns into the
            // body's own axes with the spin.
            var cameraLocal = root.ToLocal(camera.GlobalPosition) / (2.0 * shell.RadiusMetres);
            // Plan 1503: a shell that covers under a pixel of the picture (another body's, thousands of radii away) is not drawn: its 65 k triangles drew nothing a viewer can see.
            var shellPixels = shell.Node.Scale.X / System.Math.Max(cameraLocal.Length() * 2.0 * shell.RadiusMetres, 1.0) / pixelAngle;
            var subPixel = body.Id != focusBodyId && shellPixels < SubPixelShellPixels && ShellCullEnabled;
            shell.Node.Visible = towardsSunSim is not null && !_probe && !_harnessHidden && !subPixel;
            var sunLocal = (root.GlobalBasis.Inverse() * towardsSunWorld).Normalized();
            _lastCameraRadii[body.Id] = (float)(cameraLocal.Length() * 2.0 * shell.RadiusMetres / shell.RadiusMetres);
            shell.Material.SetShaderParameter("camera_pos_local", cameraLocal);
            shell.Material.SetShaderParameter("sun_dir_local", sunLocal);
            if (body.Id == focusBodyId)
            {
                var c = new Vec3(cameraLocal.X, cameraLocal.Y, cameraLocal.Z);
                var s = new Vec3(sunLocal.X, sunLocal.Y, sunLocal.Z);
                zenith = AtmosphereRules.ZenithBrightness(c, s, shell.Settings);
                _focusBodyId = body.Id;
                sunlight = AtmosphereRules.SunlightColour(c, s, shell.Settings);
            }
            // Plan 389: every body's far globe gets its own air's haze seen from where the camera is (an airless body has no shell and keeps the default: none).
            var hp = ComputeHaze(root, camera, shell, visual!, cameraLocal, sunLocal, towardsSunWorld, body.Id == focusBodyId);
            if (globeFor?.Invoke(body.Id) is { } globe)
                HazeShader.SetOnMaterial(globe, hp ?? HazeShader.Params.None);
            if (body.Id == focusBodyId)
            {
                haze = hp is not null;
                HazeBodyId = haze ? body.Id : -1;
                HazeShader.Set(hp ?? HazeShader.Params.None);
                LastHaze = hp;
                HazeOpacityAt10Km = hp is { } q ? AerialPerspectiveRules.Drawn(AerialPerspectiveRules.AirPathOpticalDepth(
                    q.A.X, q.A.Y, q.B.X, q.B.Y, q.A.Z, 0.0, 10_000.0)) : 0.0;
            }
        }
        if (!haze)
        {
            HazeBodyId = -1;
            HazeOpacityAt10Km = 0.0;
            HazeShader.Set(HazeShader.Params.None);
        }

        ZenithBrightness = zenith;
        Sunlight = sunlight;
        StarExposure = AtmosphereRules.StarExposure(zenith);
        // Plan 382: the map looks at the system from outside any sky, so its stars are always at full strength.
        _environment.BackgroundEnergyMultiplier = _probe || MapViewActive ? 1.0f : (float)StarExposure;

        SunLevel = craftFromBodyCentre is { } from && towardsSunSim is { } sun && from.Magnitude > 1.0 && FocusRadius(frame, focusBodyId) is { } radius
            ? AtmosphereRules.SunLightLevel(focusBodyId == StarBodyId, from.Normalized, sun.Normalized, radius, from.Magnitude)
            : 1.0;
        // Plan 1140: the other bodies' shadows (the planet is already in the horizon term above): the same exposure the panels read.
        if (towardsSunSim is not null && !MapViewActive)
            SunLevel *= BodyShadowShare(frame, camera.GlobalPosition, focusBodyId);
        LastSunLevel = SunLevel;
        // Plan 1491: the flat ambient follows the sun, so a pale part (the canopy) is dark at night like the rest; written only when it moved (a write dirties the environment).
        var ambient = MapViewActive ? 1f : (float)AtmosphereRules.AmbientEnergy(SunLevel);
        if (System.Math.Abs(ambient - _environment.AmbientLightEnergy) > 0.004f)
            _environment.AmbientLightEnergy = ambient;
        UpdateSunDisc(frame, camera);
    }

    private readonly System.Collections.Generic.List<Periapsis.Sim.Resources.SunExposure.Occluder> _shadowers = new();

    /// <summary>Plan 1140: the share of the star's disc a point sees past every body but <paramref name="exceptBodyId"/> (<see cref="Periapsis.Sim.Resources.SunExposure"/>), from the frame's body positions.</summary>
    public double BodyShadowShare(RenderFrameSnapshot frame, Vector3 point, int exceptBodyId)
    {
        RenderBodySnapshot star = default;
        var haveStar = false;
        _shadowers.Clear();
        foreach (var b in frame.Bodies)
        {
            if (b.Id == StarBodyId)
            {
                star = b;
                haveStar = true;
            }
            else if (b.RadiusMetres > 0 && b.Id != exceptBodyId)
            {
                var p = GodotFrames.Position(b);
                _shadowers.Add(new Periapsis.Sim.Resources.SunExposure.Occluder(b.Id, new Vec3(p.X, p.Y, p.Z), b.RadiusMetres));
            }
        }
        if (!haveStar || star.RadiusMetres <= 0 || _shadowers.Count == 0)
            return 1.0;
        var s = GodotFrames.Position(star);
        return Periapsis.Sim.Resources.SunExposure.Fraction(new Vec3(point.X, point.Y, point.Z), new Vec3(s.X, s.Y, s.Z), star.RadiusMetres, _shadowers);
    }

    /// <summary>The star's body id in stock content (the sun's disc is drawn for it).</summary>
    private const int StarBodyId = 1;

    /// <summary>The star's colour before the air it shines through (the same base as the star's own sphere).</summary>
    private static readonly Vec3 StarBase = new(1.0, 0.93, 0.7);

    /// <summary>Plan 486: the star's disc in the sky as the camera sees it: half the angle it spans (2·atan(R/d) is its diameter), 0 when none is drawn (map view, no star, camera inside it).</summary>
    public double SunDiscAngularRadius { get; private set; }

    /// <summary>Plan 1141 harness: the drawn brightness of the star's disc (0 = not drawn, about 0.9 = full) from the last <see cref="Update"/>, as the sky shader receives it after the background's exposure.</summary>
    public static double LastSunDiscBrightness { get; private set; }

    /// <summary>Plan 1576 harness: the sun light's level of the last <see cref="Update"/> (0..1; the harness report's <c>sunLight.lightLevel</c>).</summary>
    public static double LastSunLevel { get; private set; } = 1.0;

    /// <summary>
    /// Plan 486: the sun as a disc in the starfield shader, at the angular size the body data gives (asin of radius over distance), in the direction of the star's centre. The star's own sphere is
    /// clipped by the camera's far plane from any planet (13.6 million km away against 1 million km), so the flight view had no sun at all; a disc in the sky has no distance. The map draws the
    /// star as a body in its own scaled scene, so the disc is off there. The starfield is dimmed by the sky's exposure, so the disc's colour is raised by the same factor to stay as bright
    /// by day.
    /// </summary>
    private void UpdateSunDisc(RenderFrameSnapshot frame, Camera3D camera)
    {
        if (_environment.Sky?.SkyMaterial is not ShaderMaterial material)
            return;
        SunDiscAngularRadius = 0.0;
        LastSunDiscBrightness = 0.0;
        foreach (var body in frame.Bodies)
        {
            if (body.Id != StarBodyId || body.RadiusMetres <= 0)
                continue;
            var toStar = GodotFrames.Position(body) - camera.GlobalPosition;
            var distance = toStar.Length();
            if (distance > body.RadiusMetres * 1.0001 && !MapViewActive && !_probe)
                SunDiscAngularRadius = System.Math.Asin(body.RadiusMetres / distance);
            if (SunDiscAngularRadius > 0.0)
            {
                var gain = 1.0 / System.Math.Max(_environment.BackgroundEnergyMultiplier, 0.02);
                material.SetShaderParameter("sun_dir", toStar / distance);
                material.SetShaderParameter("sun_radius", (float)SunDiscAngularRadius);
                material.SetShaderParameter("sun_tint", new Vector3((float)(StarBase.X * Sunlight.X * gain), (float)(StarBase.Y * Sunlight.Y * gain), (float)(StarBase.Z * Sunlight.Z * gain)));
                LastSunDiscBrightness = (StarBase.X + StarBase.Y + StarBase.Z) / 3.0 * (Sunlight.X + Sunlight.Y + Sunlight.Z) / 3.0 * gain * _environment.BackgroundEnergyMultiplier;
            }
            break;
        }
        material.SetShaderParameter("sun_on", SunDiscAngularRadius > 0.0 ? 1.0f : 0.0f);
    }

    /// <summary>
    /// Plan 351, 389: one body's haze as the shaders read it, or null when it has none (no air, harness off, map view). Density by the body's density scale and scale height; the optical depth itself is worked out per
    /// pixel from the air the view ray crosses (<see cref="AerialPerspectiveRules.AirPathOpticalDepth"/>), so it does not depend on the camera being inside the air. The colour is the sky toward the horizon the camera
    /// faces on the ground (so it follows the sun's angle), a noon sky colour from space (the shader darkens it on the night side of each surface point); blended by the camera's height. Linear colour.
    /// </summary>
    private HazeShader.Params? ComputeHaze(Node3D root, Camera3D camera, Shell shell, BodyAtmosphereVisual visual, Vector3 cameraLocal, Vector3 sunLocal, Vector3 sunWorld, bool isFocus)
    {
        if (_hazeOff || _probe || _harnessHidden || MapViewActive)
            return null;
        var centreDistance = cameraLocal.Length();
        if (centreDistance < 1e-6f)
            return null;
        var altitude = (centreDistance - AtmosphereRules.InnerRadiusLocal) * 2.0 * shell.RadiusMetres;
        var k0 = AerialPerspectiveRules.SeaLevelExtinction(visual);
        if (k0 <= 0.0)
            return null;
        var scaleHeight = AerialPerspectiveRules.ScaleHeight(visual);
        var upLocal = cameraLocal / centreDistance;
        var space = AerialPerspectiveRules.SpaceFraction(altitude, visual.OuterAltitudeMetres);
        // The direction the camera faces, flattened onto the local horizontal, then raised to just over the true horizon: the sky colour there is the colour far ground fades to.
        var forwardLocal = root.GlobalBasis.Inverse() * (-camera.GlobalBasis.Z);
        var horizontal = forwardLocal - upLocal * forwardLocal.Dot(upLocal);
        if (horizontal.LengthSquared() < 1e-4f)
            horizontal = upLocal.Cross(Vector3.Right);
        horizontal = horizontal.Normalized();
        var dip = System.Math.Acos(System.Math.Clamp(AtmosphereRules.InnerRadiusLocal / centreDistance, 0.0, 1.0));
        var e = AerialPerspectiveRules.ColourElevationDegrees * System.Math.PI / 180.0 - dip;
        var view = horizontal * (float)System.Math.Cos(e) + upLocal * (float)System.Math.Sin(e);
        var cam = new Vec3(cameraLocal.X, cameraLocal.Y, cameraLocal.Z);
        var v3 = new Vec3(view.X, view.Y, view.Z);
        // The noon colour: the sun at the camera's zenith, so the colour does not depend on which way the camera faces.
        var noon = AtmosphereRules.SkyColour(cam, v3, new Vec3(upLocal.X, upLocal.Y, upLocal.Z), shell.Settings);
        var local = noon;
        if (isFocus && space < 1.0)
        {
            var own = AtmosphereRules.SkyColour(cam, v3, new Vec3(sunLocal.X, sunLocal.Y, sunLocal.Z), shell.Settings);
            local = new Vec3(own.X + (noon.X - own.X) * space, own.Y + (noon.Y - own.Y) * space, own.Z + (noon.Z - own.Z) * space);
        }
        var colour = new Vector3(DisplayToLinear(local.X), DisplayToLinear(local.Y), DisplayToLinear(local.Z));
        var upWorld = (root.GlobalBasis * upLocal).Normalized();
        return new HazeShader.Params(
            new Vector4((float)k0, (float)scaleHeight, (float)altitude, (float)AerialPerspectiveRules.MaxOpacity),
            new Vector4((float)shell.RadiusMetres, (float)visual.OuterAltitudeMetres, isFocus ? (float)space : 1f, (float)AerialPerspectiveRules.Strength),
            upWorld, sunWorld, colour);
    }

    private static float DisplayToLinear(double c) => (float)(c <= 0.04045 ? c / 12.92 : System.Math.Pow((c + 0.055) / 1.055, 2.4));

    private static double? FocusRadius(RenderFrameSnapshot frame, int bodyId)
    {
        foreach (var body in frame.Bodies)
        {
            if (body.Id == bodyId && body.RadiusMetres > 0)
                return body.RadiusMetres;
        }
        return null;
    }

    /// <summary>Plan 412: gives a body's air without a world (the start menu's planet is drawn before any game is loaded); <c>Update</c> may then be called with a null world.</summary>
    public void SetVisual(int bodyId, BodyAtmosphereVisual? visual) => _visuals[bodyId] = visual;

    private bool VisualFor(Sim.World.World? world, int bodyId, out BodyAtmosphereVisual? visual)
    {
        if (!_visuals.TryGetValue(bodyId, out visual))
        {
            visual = null;
            foreach (var b in world?.Bodies ?? System.Array.Empty<Sim.Bodies.BodyRecord>())
            {
                if (b.Id == bodyId)
                {
                    visual = b.AtmosphereVisual;
                    break;
                }
            }
            _visuals[bodyId] = visual;
        }
        return visual is not null;
    }

    private Shell Create(Node3D root, BodyAtmosphereVisual visual, double radiusMetres)
    {
        var settings = AtmosphereRules.Settings(visual, radiusMetres);
        var ratio = AtmosphereRules.ShellRatio(radiusMetres, visual.OuterAltitudeMetres);
        _mesh ??= new SphereMesh { Radius = 0.5f, Height = 1.0f, RadialSegments = ShellSegments, Rings = ShellRings };
        var material = new ShaderMaterial { Shader = new Shader { Code = AtmosphereShaders.Shell } };
        material.SetShaderParameter("inner_radius", (float)settings.InnerR);
        material.SetShaderParameter("outer_radius", (float)settings.OuterR);
        material.SetShaderParameter("inv_wavelength4", new Vector3((float)settings.InvWavelength4.X, (float)settings.InvWavelength4.Y, (float)settings.InvWavelength4.Z));
        material.SetShaderParameter("kr_esun", (float)settings.KrESun);
        material.SetShaderParameter("km_esun", (float)settings.KmESun);
        material.SetShaderParameter("kr_4pi", (float)settings.Kr4PI);
        material.SetShaderParameter("km_4pi", (float)settings.Km4PI);
        material.SetShaderParameter("scale_depth", (float)settings.ScaleDepth);
        material.SetShaderParameter("mie_g", (float)settings.G);
        material.SetShaderParameter("samples", settings.Samples);
        material.SetShaderParameter("exposure", (float)settings.Exposure);
        material.SetShaderParameter("absorption_g", (float)settings.Absorption.Y);
        material.SetShaderParameter("view_extinction", (float)AtmosphereRules.ViewExtinction);
        material.SetShaderParameter("view_extinction_low", (float)AtmosphereRules.ViewExtinctionLow);
        material.SetShaderParameter("halo_intensity", (float)AtmosphereRules.SunHaloIntensity);
        material.SetShaderParameter("halo_sharpness", (float)AtmosphereRules.SunHaloSharpness);
        material.RenderPriority = BodyOverlayNodes.SkyShellPriority;
        var node = new MeshInstance3D
        {
            Name = "AtmosphereShell",
            Mesh = _mesh,
            MaterialOverride = material,
            // The mesh has radius 0.5: this scale puts it on the top of the air, in metres.
            Scale = Vector3.One * (float)(2.0 * radiusMetres * ratio),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // The shell is a back-face sphere larger than the camera's whole view: never cull it by its bounds.
            ExtraCullMargin = 16384f,
        };
        root.AddChild(node);
        return new Shell { Node = node, Material = material, Settings = settings, RadiusMetres = radiusMetres };
    }
}
