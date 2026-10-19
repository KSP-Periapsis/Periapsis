// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Sim.Collision;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The placed surface objects of one body (plan 346): the island airfield, the anomalies, the second space centre, the mobile launch pads
/// and the rest of docs/17 §13's roster, drawn from the install and collidable. One node per object under a root that is a child of the body's spin root,
/// posed like the space centre's site node (<see cref="SpaceCentreNodes.SiteBasis"/>) from the object's <see cref="SpaceCentreSiteFrame"/>.
/// </summary>
/// <remarks>
/// <para><b>Build.</b> One object at a time, as <see cref="SpaceCentreNodes"/> does: extraction (not splittable), then its tree under a per-frame budget.</para>
/// <para><b>Collision.</b> Each tree also goes into a <see cref="FacilityCollisionWorld"/> of its own (body-fixed numbers, through the object's frame), separate from the space
/// centre's and from each other's, so adding an island never rebuilds another world's hierarchy; the session measures against the world nearest the craft
/// (<see cref="DemoFreePlaySession.AttachSurfaceCollision"/>).</para>
/// </remarks>
public sealed class SurfaceObjectNodes
{
    /// <summary>Per-frame budget for building objects, milliseconds.</summary>
    public const double BudgetMilliseconds = 6.0;

    private readonly SurfaceObjectSource _source;
    private readonly FacilityTextures _textures;
    private readonly Action<string> _log;
    private readonly BodyElevationSampler? _sampler;
    private readonly double _radius;
    private readonly Queue<SurfaceObjectRecord> _pending;
    private readonly Dictionary<string, Node3D> _holders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpaceCentreSiteFrame> _frames = new(StringComparer.Ordinal);
    private FacilityTreeBuild? _tree;
    private int _index;

    /// <summary>The body whose objects these are.</summary>
    public int BodyId { get; }

    /// <summary>The root node (child of the body's spin root).</summary>
    public Node3D Root { get; }

    /// <summary>The collision world of each built object, by its unique name: one per object, so the session can pick the one nearest the craft (complete when <see cref="Done"/>).</summary>
    public IReadOnlyDictionary<string, FacilityCollisionWorld> Worlds => _worlds;

    private readonly Dictionary<string, FacilityCollisionWorld> _worlds = new(StringComparer.Ordinal);

    /// <summary>The collision world of a built object, or null.</summary>
    public FacilityCollisionWorld? WorldOf(string uniqueName) => _worlds.TryGetValue(uniqueName, out var w) ? w : null;

    /// <summary>Collision shapes in all the worlds.</summary>
    public int ShapeCount => _worlds.Values.Sum(w => w.Shapes.Count);

    /// <summary>Collision triangles in all the worlds.</summary>
    public int TriangleCount => _worlds.Values.Sum(w => w.TriangleCount);

    /// <summary>True once every object is built or skipped.</summary>
    public bool Done { get; private set; }

    /// <summary>Objects built so far.</summary>
    public int Built { get; private set; }

    /// <summary>Objects to build in all.</summary>
    public int Total { get; }

    /// <summary>The objects' unique names, built so far (the harness lists them).</summary>
    public IReadOnlyCollection<string> BuiltNames => _holders.Keys;

    /// <summary>True once the session has been given the <see cref="Worlds"/>.</summary>
    public bool CollisionAttached { get; set; }

    /// <summary>The object holder of a built object, or null.</summary>
    public Node3D? Holder(string uniqueName) => _holders.TryGetValue(uniqueName, out var h) ? h : null;

    /// <summary>The placement frame of a built object, or null.</summary>
    public SpaceCentreSiteFrame? FrameOf(string uniqueName) => _frames.TryGetValue(uniqueName, out var f) ? f : null;

    /// <summary>Which records of a body are drawn: the space centre's own is the site node's; one with no mesh has nothing to draw; a template copy on the same spot as another object is that object.</summary>
    public static IReadOnlyList<SurfaceObjectRecord> Wanted(SurfaceObjectSource source, int bodyId)
    {
        // "Pyramids": its whole mesh lies 31 to 104 m below its own origin (docs/17 §13.7), inside the pit its terrain decal digs, which is not decoded: buried, it is not drawn.
        var onBody = source.Records.Where(r => r.BodyId == bodyId && r.IsActive && r.Name != "KSC" && r.Name != "Pyramids" && r.ChildNames.Count > 0).ToList();
        var result = new List<SurfaceObjectRecord>();
        foreach (var record in onBody)
        {
            // The random-monolith template sits where the body's own monolith 02 is on the home body; do not draw the two on top of each other.
            if (record.Name == "Randolith" && onBody.Any(o => o != record && o.DirectionVector is { } d && record.DirectionVector is { } v
                    && d.X == v.X && d.Y == v.Y && d.Z == v.Z))
                continue;
            result.Add(record);
        }
        // Launch sites first: a craft is held for them, nothing else is.
        return result.OrderBy(r => SurfaceSites.LaunchSites.Any(s => s.ObjectName == r.Name) ? 0 : 1).ToList();
    }

    public SurfaceObjectNodes(
        Node3D bodyRoot, int bodyId, double bodyRadiusMetres, SurfaceObjectSource source, BodyElevationSampler? sampler, Action<string> log)
    {
        BodyId = bodyId;
        _radius = bodyRadiusMetres;
        _source = source;
        _sampler = sampler;
        _log = log;
        _textures = new FacilityTextures(source.DataDirectory, log);
        var records = Wanted(source, bodyId);
        _pending = new Queue<SurfaceObjectRecord>(records);
        Total = records.Count;
        Root = new Node3D { Name = "SurfaceObjects" };
        bodyRoot.AddChild(Root);
    }

    /// <summary>The unique node name of a record: its own name, or <c>name_n</c> for the nth one with that name.</summary>
    private string UniqueName(SurfaceObjectRecord record)
    {
        if (!_holders.ContainsKey(record.Name))
            return record.Name;
        var i = 2;
        while (_holders.ContainsKey($"{record.Name}_{i}"))
            i++;
        return $"{record.Name}_{i}";
    }

    /// <summary>Builds for up to the frame budget. Call once per frame until <see cref="Done"/>.</summary>
    public void Step()
    {
        if (Done)
            return;
        var deadline = Time.GetTicksUsec() + (ulong)(BudgetMilliseconds * 1000.0);
        while (!Done)
        {
            if (_tree is null)
            {
                if (_pending.Count == 0)
                {
                    Done = true;
                    _log($"[Periapsis.Godot] surface objects of body {BodyId} built: {Built} of {Total}, {ShapeCount} collision shapes, "
                        + $"{TriangleCount} triangles in {_worlds.Count} worlds");
                    break;
                }
                StartNext();
                break; // extraction cannot be split: a frame that did one is over
            }
            _tree.Step(deadline);
            if (_tree.Done)
            {
                Built++;
                _tree = null;
            }
            if (Time.GetTicksUsec() >= deadline)
                break;
        }
    }

    private void StartNext()
    {
        var record = _pending.Dequeue();
        try
        {
            if (SurfaceSites.FrameOf(record, _radius, _sampler) is not { } frame)
            {
                _log($"[Periapsis.Godot] surface object '{record.Name}' has no place; skipped");
                Built++;
                return;
            }
            var result = _source.Extract(record);
            if (result.RootNode is null)
            {
                _log($"[Periapsis.Godot] surface object '{record.Name}' did not resolve; skipped");
                Built++;
                return;
            }
            var name = UniqueName(record);
            var world = new FacilityCollisionWorld();
            _worlds[name] = world;
            var counts = new FacilityCollisionWorldBuilder(world, frame, skipInactive: true).AddFacility(
                name, _index++, result.RootNode, (0f, 0f, 0f), SceneQuaternion.Identity, record.LocalScale);
            if (SurfaceSites.IsMobilePad(record.Name))
            {
                // No collider covers the deck (SurfaceSites.MobilePadDeckCentreLocal): a ground slab at its drawn top.
                Vec3 Dir(double x, double y, double z)
                {
                    var d = frame.LocalDirectionToBodyFixed((x, y, z));
                    return new Vec3(d.X, d.Y, d.Z);
                }
                var centre = frame.LocalToBodyFixed(SurfaceSites.MobilePadDeckCentreLocal);
                var half = SurfaceSites.MobilePadDeckHalfExtents;
                world.AddBox("col_deck_" + name, true, _index - 1, name, new Vec3(centre.X, centre.Y, centre.Z),
                    Dir(1, 0, 0), Dir(0, 1, 0), Dir(0, 0, 1), new Vec3(half.X, half.Y, half.Z));
            }
            var origin = frame.OriginBodyFixed;
            var holder = new Node3D { Name = name };
            holder.Position = new Vector3((float)origin.X, (float)origin.Z, (float)-origin.Y);
            holder.Basis = SpaceCentreNodes.SiteBasis(frame);
            Root.AddChild(holder);
            // The record's own scale (the Transform's position and rotation are replaced by the placement; docs/17 §13.2).
            var model = new Node3D
            {
                Name = "model",
                Transform = GodotFrames.ModelNodeTransform(Vector3.Zero, Quaternion.Identity, new Vector3(record.LocalScale.X, record.LocalScale.Y, record.LocalScale.Z)),
            };
            holder.AddChild(model);
            _holders[name] = holder;
            _frames[name] = frame;
            _log($"[Periapsis.Godot] surface object '{name}' on body {BodyId}: {counts.Authored} colliders, {counts.Triangles} collision triangles");
            _tree = new FacilityTreeBuild(model, result, _textures);
        }
        catch (Exception ex)
        {
            _log($"[Periapsis.Godot] surface object '{record.Name}' failed to build ({ex.GetType().Name}: {ex.Message}); skipped");
            _tree = null;
            Built++;
        }
    }

    /// <summary>The animators of the built objects (plan 398), under the named object or all of them when <paramref name="name"/> is null.</summary>
    public List<FacilityAnimator> Animators(string? name = null) =>
        name is null ? FacilityAnimator.Under(Root) : _holders.TryGetValue(name, out var holder) ? FacilityAnimator.Under(holder) : new List<FacilityAnimator>();

    /// <summary>Every drawn mesh under the named object (or under all of them when <paramref name="name"/> is null).</summary>
    public IEnumerable<MeshInstance3D> Meshes(string? name = null)
    {
        var roots = name is null ? new[] { (Node)Root } : _holders.TryGetValue(name, out var h) ? new Node[] { h } : Array.Empty<Node>();
        return roots.SelectMany(Collect);
    }

    private static IEnumerable<MeshInstance3D> Collect(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mesh)
                yield return mesh;
            foreach (var deeper in Collect(child))
                yield return deeper;
        }
    }

    /// <summary>Frees the nodes (the body's terrain was freed, or the head is leaving the flight).</summary>
    public void Free()
    {
        if (GodotObject.IsInstanceValid(Root))
            Root.QueueFree();
    }
}
