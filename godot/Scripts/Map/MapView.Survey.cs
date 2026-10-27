// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Resources;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 685 (docs/25 §11.9): the resource abundance overlay on the map's bodies. A body surveyed from orbit gets a second, slightly larger unit sphere on its map sphere, textured with the
/// abundance raster of <see cref="AbundanceOverlayMap"/> (laid out like the body's colour map, so it uses the same UV placement), unshaded and translucent. The raster comes from the session,
/// which builds it once per body and resource; here a texture is made once per raster, never per frame. A button beside the network's one switches it on and off and shows the scale.
/// </summary>
public sealed partial class MapView
{
    /// <summary>The resource the overlay shows: the install has a distribution for <c>Ore</c> only (docs/25 §11.6).</summary>
    public const string AbundanceResource = "Ore";

    /// <summary>How much larger than the body the overlay sphere is (the body's own sphere is 1).</summary>
    private const float AbundanceShellScale = 1.004f;

    private sealed class AbundanceNode
    {
        public MeshInstance3D Mesh = null!;
        public AbundanceOverlayMap Map = null!;
        public ImageTexture Texture = null!;
    }

    private readonly Dictionary<int, AbundanceNode> _abundance = new();
    private Button _abundanceButton = null!;
    private bool _abundanceOn = true;
    private string _abundanceText = "";
    private Vector2 _abundancePlaced = new(float.NaN, float.NaN);

    /// <summary>The button that switches the overlay; visible only while some body has been surveyed.</summary>
    public Button AbundanceButton => _abundanceButton;

    /// <summary>True when the overlay is switched on (the player's choice; on until switched off).</summary>
    public bool AbundanceOn
    {
        get => _abundanceOn;
        set => _abundanceOn = value;
    }

    /// <summary>The body ids that currently carry an overlay sphere.</summary>
    public IReadOnlyCollection<int> AbundanceBodies => _abundance.Keys;

    /// <summary>The raster shown on a body, or null.</summary>
    public AbundanceOverlayMap? AbundanceMapOf(int bodyId) => _abundance.TryGetValue(bodyId, out var node) ? node.Map : null;

    /// <summary>The overlay sphere of a body (null when it has none), for the harness.</summary>
    public MeshInstance3D? AbundanceMeshOf(int bodyId) => _abundance.TryGetValue(bodyId, out var node) ? node.Mesh : null;

    private void CreateAbundanceUi()
    {
        _abundanceButton = UiKit.ActionButton("Ore abundance");
        _abundanceButton.Name = "AbundanceButton";
        _abundanceButton.ClipText = false;
        _abundanceButton.CustomMinimumSize = new Vector2(UiTheme.Px(210f), UiTheme.Px(UiTheme.ActionButtonHeight));
        _abundanceButton.Visible = false;
        _abundanceButton.Pressed += () => _abundanceOn = !_abundanceOn;
        _overlay.AddChild(_abundanceButton);
    }

    private StandardMaterial3D SharedMaterialFor(ImageTexture texture)
    {
        // The same placement as the body's colour map (plan 349): u' = 0.5 - u, v' = 1 - v.
        return new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoTexture = texture,
            AlbedoColor = Colors.White,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
            Uv1Scale = new Vector3(-1f, -1f, 1f),
            Uv1Offset = new Vector3(0.5f, 1f, 0f),
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            RenderPriority = 1,
        };
    }

    private static ImageTexture TextureOf(AbundanceOverlayMap map)
    {
        var image = Image.CreateFromData(map.Width, map.Height, false, Image.Format.Rgba8, map.ToRgba());
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>
    /// Keeps an overlay sphere on every surveyed body (and none on a body that is not, or whose raster changed), shows them while the overlay is on, and sets the button's text and place.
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
                    MaterialOverride = SharedMaterialFor(texture),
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
        if (_abundanceButton.Visible != any)
            _abundanceButton.Visible = any;
        if (!any)
            return;
        var text = !_abundanceOn || scale is null
            ? AbundanceResource + " abundance: off"
            : AbundanceResource + " abundance: " + (scale.LowFraction * 100.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                + " - " + (scale.HighFraction * 100.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " %";
        if (text != _abundanceText)
        {
            _abundanceText = text;
            _abundanceButton.Text = text;
            _abundancePlaced = new Vector2(float.NaN, float.NaN);
        }
        // Right of the network's button when that is shown, else at the top centre; under the career bar like it.
        var top = (TopBandBottom?.Invoke() ?? 0f) is var band and > 0f ? band + UiTheme.Px(UiTheme.Gap) : UiTheme.Px(UiTheme.Margin);
        if (double.IsNaN(_abundancePlaced.X))
            _abundanceButton.ResetSize(); // sized to its text once, when the text changes
        var width = _abundanceButton.Size.X;
        var x = _networkButton.Visible
            ? _networkButton.Position.X + _networkButton.Size.X + UiTheme.Px(UiTheme.Gap)
            : (viewportSize.X - width) * 0.5f;
        var place = new Vector2(x, top);
        if (!place.IsEqualApprox(_abundancePlaced))
        {
            _abundancePlaced = place;
            _abundanceButton.Position = place;
        }
    }
}
