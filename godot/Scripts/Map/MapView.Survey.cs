// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Resources;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 685 (docs/25 §11.9): the resource abundance overlay on the map's bodies. A body surveyed from orbit gets a second, slightly larger unit sphere on its map sphere, textured with the
/// abundance raster of <see cref="AbundanceOverlayMap"/> (laid out like the body's colour map, so it uses the same UV placement), drawn in stripes and see-through (plan 689). The raster comes
/// from the session, which builds it once per body and resource; here a texture is made once per raster, never per frame. The overlay is switched from the rail's Overlays tool (plan 689: a
/// registration in <see cref="Overlays"/>, no button of its own); a legend pill names the scale while it is on.
/// </summary>
public sealed partial class MapView
{
    /// <summary>The resource the overlay shows: the install has a distribution for <c>Ore</c> only (docs/25 §11.6).</summary>
    public const string AbundanceResource = "Ore";

    /// <summary>The id of the network's row in the Overlays tool.</summary>
    public const string NetworkOverlayId = "network";

    /// <summary>The overlays the map offers, listed by the rail's Overlays tool (plan 689). A new overlay is one <see cref="OverlayRegistry.Register"/> call.</summary>
    public OverlayRegistry Overlays { get; } = new();

    /// <summary>The id of a resource's row in the Overlays tool.</summary>
    public static string ResourceOverlayId(string resource) => "resource:" + resource;

    /// <summary>How much larger than the body the overlay sphere is (the body's own sphere is 1).</summary>
    private const float AbundanceShellScale = 1.004f;

    /// <summary>
    /// How opaque the coloured bands are, on top of the ramp's own alpha (<see cref="AbundanceOverlayMap.Alpha"/>, 165 of 255): the terrain shows through the bands as well as the gaps.
    /// Owner observation 2026-10-27 (the original's bands are somewhat transparent); the exact value is [H], our choice. Plan 692: 0.55 to 0.3, because the blend is in linear light and a band over dark
    /// terrain (ocean, linear 0.01) at 0.36 read as an opaque green stripe (measured: a sea pixel 12,33,60 became 44,130,84); the terrain must show through the bands as well as the gaps.
    /// Plan 695: 0.3 to 0.2 (owner: "very trippy", a little more transparent).
    /// </summary>
    public const float AbundanceBandOpacity = 0.2f;

    /// <summary>Period of the stripe pattern along the screen diagonal, in unscaled pixels. Owner observation 2026-10-27: the original draws bands with gaps; the exact numbers are [H].</summary>
    public const float AbundanceStripePeriod = 14f;

    /// <summary>The share of each period that is coloured band (the rest is gap). [H], see <see cref="AbundanceStripePeriod"/>.</summary>
    public const float AbundanceStripeDuty = 0.55f;

    /// <summary>
    /// The share of each period a band takes to fade in, and again to fade out (plan 695, owner: the edges were too hard). Keep <see cref="AbundanceStripeDuty"/> + this at or below 1. [H], our choice.
    /// </summary>
    public const float AbundanceStripeSoftness = 0.3f;

    private const string StripeShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, cull_back, depth_draw_never;
uniform sampler2D abundance : source_color, filter_linear;
uniform float band_opacity;
uniform float period;
uniform float duty;
uniform float softness;
void fragment() {
    vec2 uv = vec2(0.5 - UV.x, 1.0 - UV.y);
    vec4 c = texture(abundance, uv);
    float s = fract((FRAGCOORD.x + FRAGCOORD.y) / period);
    float edge = max(softness, 1.0 / period);
    float band = smoothstep(0.0, edge, s) * (1.0 - smoothstep(duty, duty + edge, s));
    ALBEDO = c.rgb;
    ALPHA = c.a * band_opacity * band;
}
";

    private static Shader? _stripeShader;

    private sealed class AbundanceNode
    {
        public MeshInstance3D Mesh = null!;
        public AbundanceOverlayMap Map = null!;
        public ImageTexture Texture = null!;
    }

    private readonly Dictionary<int, AbundanceNode> _abundance = new();
    private bool _abundanceOn = true;
    private string _abundanceText = "";
    private PanelContainer _legend = null!;
    private Label _legendLabel = null!;
    private Vector2 _legendPlaced = new(float.NaN, float.NaN);

    /// <summary>True when the overlay is switched on (the player's choice; on until switched off).</summary>
    public bool AbundanceOn
    {
        get => _abundanceOn;
        set => _abundanceOn = value;
    }

    /// <summary>The scale legend's text ("Ore abundance: 0 - 12 %", or "... off"); empty while no body carries the overlay.</summary>
    public string LegendText => _legend.Visible ? _legendLabel.Text : "";

    /// <summary>The legend's screen rectangle (empty while hidden).</summary>
    public Rect2 LegendRect => _legend.Visible ? new Rect2(_legend.GlobalPosition, _legend.Size) : new Rect2();

    /// <summary>The body ids that currently carry an overlay sphere.</summary>
    public IReadOnlyCollection<int> AbundanceBodies => _abundance.Keys;

    /// <summary>The raster shown on a body, or null.</summary>
    public AbundanceOverlayMap? AbundanceMapOf(int bodyId) => _abundance.TryGetValue(bodyId, out var node) ? node.Map : null;

    /// <summary>The overlay sphere of a body (null when it has none), for the harness.</summary>
    public MeshInstance3D? AbundanceMeshOf(int bodyId) => _abundance.TryGetValue(bodyId, out var node) ? node.Mesh : null;

    private void CreateAbundanceUi()
    {
        Overlays.Register(new OverlayEntry
        {
            Id = ResourceOverlayId(AbundanceResource),
            Group = Txt.Get("#PERI_map_group_resources"),
            Label = Txt.Get("#PERI_map_abundance", AbundanceResource),
            Available = () => _abundance.Count > 0,
            IsOn = () => _abundanceOn,
            Toggle = () => _abundanceOn = !_abundanceOn,
            Detail = () => _legend.Visible ? _legendLabel.Text : "",
        });
        // The scale legend at the top centre; shown while the overlay is on.
        var legend = UiKit.Pill("", UiTheme.FontBody, active: false);
        _legend = legend.Pill;
        _legendLabel = legend.Label;
        _legend.Name = "AbundanceLegend";
        _legend.Visible = false;
        _overlay.AddChild(_legend);
    }

    private static ShaderMaterial StripedMaterialFor(ImageTexture texture)
    {
        _stripeShader ??= new Shader { Code = StripeShaderCode };
        var material = new ShaderMaterial { Shader = _stripeShader, RenderPriority = 1 };
        material.SetShaderParameter("abundance", texture);
        material.SetShaderParameter("band_opacity", AbundanceBandOpacity);
        material.SetShaderParameter("period", UiTheme.Px(AbundanceStripePeriod));
        material.SetShaderParameter("duty", AbundanceStripeDuty);
        material.SetShaderParameter("softness", AbundanceStripeSoftness);
        return material;
    }

    private static ImageTexture TextureOf(AbundanceOverlayMap map)
    {
        var image = Image.CreateFromData(map.Width, map.Height, false, Image.Format.Rgba8, map.ToRgba());
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>
    /// Keeps an overlay sphere on every surveyed body (and none on a body that is not, or whose raster changed), shows them while the overlay is on, and sets the legend's text and place.
    /// The session hands back the same raster object until the seed, the table or the difficulty changes, so a texture is made only when it did.
    /// </summary>
    private void UpdateAbundance(Periapsis.Sim.World.World world, Vector2 viewportSize)
    {
        var surveyed = _session.SurveyedBodies(AbundanceResource);
        AbundanceOverlayMap? scale = null;
        foreach (var body in world.Bodies)
        {
            var wanted = body.Name is { } name && surveyed.Contains(name) ? _session.GetAbundanceOverlay(name, AbundanceResource) : null;
            if (wanted is null || !_spheres.TryGetValue(body.Id, out var entry))
            {
                if (_abundance.Remove(body.Id, out var gone))
                    gone.Mesh.QueueFree();
                continue;
            }
            if (!_abundance.TryGetValue(body.Id, out var node) || !ReferenceEquals(node.Map, wanted))
            {
                node?.Mesh.QueueFree();
                var texture = TextureOf(wanted);
                var mesh = new MeshInstance3D
                {
                    Name = "Abundance",
                    Mesh = new SphereMesh { Radius = AbundanceShellScale, Height = 2f * AbundanceShellScale, RadialSegments = 96, Rings = 48 },
                    Layers = MapLayerMask,
                    MaterialOverride = StripedMaterialFor(texture),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                entry.Root.AddChild(mesh);
                node = new AbundanceNode { Mesh = mesh, Map = wanted, Texture = texture };
                _abundance[body.Id] = node;
            }
            if (node.Mesh.Visible != _abundanceOn)
                node.Mesh.Visible = _abundanceOn;
            if (scale is null || body.Id == FocusBodyId || body.Id == LodBodyId(world))
                scale = wanted;
        }

        var any = _abundance.Count > 0;
        // The legend names the scale while the overlay is on (and says it is off while it is not, so the row's state is never a mystery).
        var show = any;
        if (_legend.Visible != show)
            _legend.Visible = show;
        if (!show)
            return;
        var text = !_abundanceOn || scale is null
            ? AbundanceResource + " abundance: off"
            : AbundanceResource + " abundance: " + (scale.LowFraction * 100.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                + " - " + (scale.HighFraction * 100.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " %";
        // Top centre, under the career bar when there is one (where the buttons of plans 429 and 685 were).
        var band = TopBandBottom?.Invoke() ?? 0f;
        var top = band > 0f ? band + UiTheme.Px(UiTheme.Gap) : UiTheme.Px(UiTheme.Margin);
        if (text != _abundanceText || double.IsNaN(_legendPlaced.X) || Math.Abs(top - _legendPlaced.Y) > 0.5f || Math.Abs(viewportSize.X - _legendPlaced.X) > 0.5f)
        {
            _abundanceText = text;
            _legendLabel.Text = text;
            _legend.ResetSize();
            _legend.Size = _legend.GetCombinedMinimumSize();
            _legendPlaced = new Vector2(viewportSize.X, top);
            _legend.Position = new Vector2((viewportSize.X - _legend.Size.X) * 0.5f, top);
        }
    }
}
