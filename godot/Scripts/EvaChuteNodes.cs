// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The canopy of a person's chute (plan 293; the Unity head's <c>EvaChuteCanopy</c>). Shape, colours, size and height over the person are
/// <see cref="EvaChuteCanopyRules"/>; this builds the mesh and poses it: above the person along the up that points away from the body they are over, scaled by the
/// chute's deploy fraction. Hidden unless the chute is open. Nothing from the install.
/// </summary>
public sealed class EvaChuteNodes
{
    private readonly Node3D _parent;
    private MeshInstance3D? _canopy;

    public EvaChuteNodes(Node3D parent) => _parent = parent;

    /// <summary>The canopy node, or null before the first time it was needed.</summary>
    public Node3D? Canopy => _canopy;

    /// <summary>The radius the canopy is drawn at now, metres (the node's scale read back; 0 while hidden).</summary>
    public double RadiusNow => _canopy is { Visible: true } c ? c.Scale.X : 0.0;

    /// <summary>The dome's height over its radius now.</summary>
    public double HeightScaleNow => _canopy is { Visible: true } c && c.Scale.X > 1e-9 ? c.Scale.Y / c.Scale.X : 0.0;

    /// <summary>The deploy fraction the canopy was last sized from.</summary>
    public double FractionDrawn { get; private set; }

    /// <summary>How far above the person the canopy's rim plane is drawn, metres (0 while hidden).</summary>
    public double RiserNow { get; private set; }

    /// <param name="chute">The primary person's chute state, or null when the primary is not a person.</param>
    /// <param name="personWorld">The person's position, Godot world.</param>
    /// <param name="upWorld">The radial up at the person (away from the body's centre), Godot world, unit.</param>
    public void Update(Sim.Craft.ParachuteState? chute, Vector3 personWorld, Vector3 upWorld)
    {
        if (chute is not { IsOpen: true } state)
        {
            if (_canopy is not null)
                _canopy.Visible = false;
            RiserNow = 0.0;
            return;
        }
        _canopy ??= Create();
        _canopy.Visible = true;
        FractionDrawn = state.DeployFraction;
        var (radius, heightScale) = EvaChuteCanopyRules.Size(state.DeployFraction);
        var up = upWorld.Normalized();
        var rotation = new Quaternion(Vector3.Up, up);
        var position = personWorld + up * (float)EvaChuteCanopyRules.RiserMetres;
        RiserNow = EvaChuteCanopyRules.RiserMetres;
        _canopy.GlobalTransform = new Transform3D(new Basis(rotation) * Basis.FromScale(new Vector3((float)radius, (float)(radius * heightScale), (float)radius)), position);
    }

    private MeshInstance3D Create()
    {
        var faces = EvaChuteCanopyRules.Faces();
        var mesh = new ArrayMesh();
        for (var submesh = 0; submesh < EvaChuteCanopyRules.SubmeshColours.Length; submesh++)
        {
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            foreach (var face in faces)
            {
                if (face.Submesh != submesh)
                    continue;
                // Both windings: the canopy is seen from below as often as from above.
                var a = V(face.A);
                var b = V(face.B);
                var c = V(face.C);
                var d = V(face.D);
                foreach (var (p, q, r) in new[] { (a, b, c), (a, c, d), (a, c, b), (a, d, c) })
                {
                    var n = (q - p).Cross(r - p).Normalized();
                    st.SetNormal(n); st.AddVertex(p);
                    st.SetNormal(n); st.AddVertex(q);
                    st.SetNormal(n); st.AddVertex(r);
                }
            }
            var (cr, cg, cb) = EvaChuteCanopyRules.SubmeshColours[submesh];
            st.SetMaterial(new StandardMaterial3D { AlbedoColor = new Color((float)cr, (float)cg, (float)cb), Roughness = 0.8f, CullMode = BaseMaterial3D.CullModeEnum.Disabled });
            st.Commit(mesh);
        }
        var node = new MeshInstance3D { Name = "EvaChuteCanopy", Mesh = mesh, Visible = false };
        _parent.AddChild(node);
        return node;
    }

    private static Vector3 V(Sim.Math.Vec3 v) => new((float)v.X, (float)v.Y, (float)v.Z);
}
