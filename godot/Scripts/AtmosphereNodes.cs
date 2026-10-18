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
    /// <param name="towardsSunSim">Unit direction toward the sun in the same sim axes, or null.</param>
    public void Update(
        RenderFrameSnapshot frame, Sim.World.World world, System.Func<int, Node3D?> bodyNodeFor, Camera3D camera, Vector3 towardsSunWorld, int focusBodyId,
        Vec3? craftFromBodyCentre, Vec3? towardsSunSim)
    {
        var zenith = 0.0;
        var sunlight = new Vec3(1, 1, 1);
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
            shell.Node.Visible = towardsSunSim is not null && !_probe && !_harnessHidden;
            // Shell space: the body's surface is radius 0.5, so metres from the centre are divided by twice the radius. The sun direction turns into the
            // body's own axes with the spin.
            var cameraLocal = root.ToLocal(camera.GlobalPosition) / (2.0 * shell.RadiusMetres);
            var sunLocal = (root.GlobalBasis.Inverse() * towardsSunWorld).Normalized();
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
        }

        ZenithBrightness = zenith;
        Sunlight = sunlight;
        StarExposure = AtmosphereRules.StarExposure(zenith);
        _environment.BackgroundEnergyMultiplier = _probe ? 1.0f : (float)StarExposure;

        SunLevel = craftFromBodyCentre is { } from && towardsSunSim is { } sun && from.Magnitude > 1.0 && FocusRadius(frame, focusBodyId) is { } radius
            ? AtmosphereRules.SunVisibility(from.Normalized, sun.Normalized, radius, from.Magnitude)
            : 1.0;
    }

    private static double? FocusRadius(RenderFrameSnapshot frame, int bodyId)
    {
        foreach (var body in frame.Bodies)
        {
            if (body.Id == bodyId && body.RadiusMetres > 0)
                return body.RadiusMetres;
        }
        return null;
    }

    private bool VisualFor(Sim.World.World world, int bodyId, out BodyAtmosphereVisual? visual)
    {
        if (!_visuals.TryGetValue(bodyId, out visual))
        {
            visual = null;
            foreach (var b in world.Bodies)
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
