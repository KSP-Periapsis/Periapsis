// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;

namespace Periapsis.GodotHead;

/// <summary>
/// The shade rays of the solar panels, drawn on the craft (plan 1715, from the plan 1703 harness overlay): each ray from a panel toward the sun is green where it
/// reaches the sun and red where a part stops it, and a yellow cross marks each part that stops one. Two users: the <c>solar-shade</c> harness scenario (plan 1703),
/// and the debug window's "Show solar rays" toggle, which draws it in the flight. Nothing is drawn, and nothing is computed, while no one asks for it.
/// </summary>
public sealed class SolarRayOverlay
{
    /// <summary>The length of a ray drawn when nothing stops it (metres).</summary>
    public const double RayLength = 3.0;

    /// <summary>Half the width of a drawn ray (metres): four lines a ray, so it reads at normal quality on the picture.</summary>
    private const double RayHalfWidth = 0.025;

    /// <summary>Half the length of a yellow marker cross on a part that stops a ray (metres).</summary>
    private const double MarkerHalf = 0.12;

    private static readonly Color ClearColour = new(0.2f, 1.0f, 0.3f);
    private static readonly Color BlockedColour = new(1.0f, 0.15f, 0.1f);
    private static readonly Color MarkerColour = new(1.0f, 0.9f, 0.1f);

    private readonly ImmediateMesh _mesh = new();
    private readonly StandardMaterial3D _material = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        VertexColorUseAsAlbedo = true,
        // The rays a part stops lie behind that part from the camera (the sun's side): drawn with the depth test they are hidden by the part they show.
        NoDepthTest = true,
    };
    private readonly MeshInstance3D _node;

    public SolarRayOverlay()
    {
        _node = new MeshInstance3D { Mesh = _mesh, Name = "SolarShadeRays" };
    }

    /// <summary>True while rays are drawn (the mesh has a surface).</summary>
    public bool Drawn { get; private set; }

    /// <summary>The node that carries the rays (under the craft's root once <see cref="AttachTo"/> ran).</summary>
    public MeshInstance3D Node => _node;

    /// <summary>Hangs the overlay under <paramref name="root"/> (it follows the root when the head builds a new one).</summary>
    public void AttachTo(Node3D root)
    {
        if (ReferenceEquals(_node.GetParent(), root))
            return;
        _node.GetParent()?.RemoveChild(_node);
        root.AddChild(_node);
    }

    /// <summary>Removes the rays. Cheap when nothing is drawn.</summary>
    public void Clear()
    {
        if (!Drawn)
            return;
        _mesh.ClearSurfaces();
        Drawn = false;
    }

    /// <summary>Draws the rays of <paramref name="fans"/>, the cross on each part of <paramref name="parts"/> a ray meets, with the craft's centre of mass <paramref name="com"/> (body frame) at the origin.</summary>
    public void Draw(IReadOnlyList<SolarPanelShade.PanelRayFan> fans, IReadOnlyList<CraftAssemblyPart>? parts, Vec3 com)
    {
        if (fans.Count == 0)
        {
            Clear();
            return;
        }
        _mesh.ClearSurfaces();
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Lines, _material);
        var hit = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fan in fans)
            for (var s = 0; s < fan.Origins.Length; s++)
            {
                var stopped = fan.HitPartIds[s] is not null;
                var colour = stopped ? BlockedColour : ClearColour;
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
                Ray(at + new Vec3(MarkerHalf, 0, 0), at - new Vec3(MarkerHalf, 0, 0), MarkerColour, com);
                Ray(at + new Vec3(0, MarkerHalf, 0), at - new Vec3(0, MarkerHalf, 0), MarkerColour, com);
                Ray(at + new Vec3(0, 0, MarkerHalf), at - new Vec3(0, 0, MarkerHalf), MarkerColour, com);
            }
        _mesh.SurfaceEnd();
        Drawn = true;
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
}
