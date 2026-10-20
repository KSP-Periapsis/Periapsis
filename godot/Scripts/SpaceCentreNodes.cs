// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Sim.Collision;

namespace Periapsis.GodotHead;

/// <summary>
/// The space-centre facilities (plan 262): the pad, runway and buildings from the install, drawn under one site node that is a
/// child of the home body's spin root, so the site is carried by the body's spin without any per-frame work.
/// </summary>
/// <remarks>
/// <para><b>Pose.</b> The site node's position and basis come from the shared <see cref="SpaceCentreSiteFrame"/> (body-fixed east, up
/// north at the pad marker), through <c>GodotFrames</c>. A facility node's own placement is a Unity-authored TRS in site-local
/// numbers, converted per node as a part model's nodes are, so the site node's basis must take that converted space to the world:
/// <c>A = M·E·S·M⁻¹</c> with <c>M</c> the sim → Godot rotation, <c>E</c> the matrix whose columns are the body-fixed images of
/// site +X, +Y, +Z (east, up, north) and <c>S</c> the one X reflection of the import. <c>det E = −1</c> and <c>det S = −1</c>, so
/// <c>A</c> is a proper rotation.</para>
/// <para><b>Build.</b> Roster nodes in <see cref="FacilitySelection.PadFirstOrder"/> at the chosen tier, one at a time:
/// extraction (not splittable, a few tens to ~300 ms for the largest) and then the node tree under a per-frame budget.</para>
/// <para><b>Collision (plan 263).</b> Each extracted tree also goes into the engine-free collision world
/// (<see cref="FacilityCollisionWorldBuilder"/>), built in body-fixed numbers from the same site frame, so contact needs no Godot physics.
/// <see cref="CollisionWorld"/> is complete when <see cref="Done"/> is.</para>
/// </remarks>
public sealed class SpaceCentreNodes
{
    /// <summary>Per-frame budget for building facility objects, in milliseconds (extraction of one facility can exceed it once).</summary>
    public const double BudgetMilliseconds = 6.0;

    private readonly FacilitySiteSource _source;
    private readonly FacilityTextures _textures;
    private readonly Action<string> _log;
    private readonly Queue<FacilityNode> _pending;
    private readonly int _tier;
    private readonly Dictionary<string, Node3D> _holders = new(StringComparer.Ordinal);
    private FacilityTreeBuild? _tree;
    private FacilityNode? _current;
    private readonly MeshRayCast _rayCast = new();
    private readonly FacilityCollisionWorldBuilder _collisionBuilder;
    private int _collisionIndex;

    /// <summary>The facility collision world built from the extracted trees (complete once <see cref="Done"/>).</summary>
    public FacilityCollisionWorld CollisionWorld { get; } = new();

    /// <summary>Distinct facility textures that could not be given to the engine (plan 280: the crunched ones are transcoded, so none should be).</summary>
    public int TexturesUnavailable => _textures.Unavailable;

    /// <summary>The site node (child of the body's spin root).</summary>
    public Node3D SiteRoot { get; }

    /// <summary>True once the launch pad facility is fully built.</summary>
    public bool PadBuilt { get; private set; }

    /// <summary>True once every roster node has been built or skipped.</summary>
    public bool Done { get; private set; }

    /// <summary>The tier the roster is built at.</summary>
    public int Tier => _tier;

    /// <summary>Built tiered facilities (the ones with a tier array) by name, with the tier prefab reference chosen for each (plan 310).</summary>
    public IReadOnlyDictionary<string, (int FileId, long PathId)> ChosenTierPrefabs => _chosenTierPrefabs;

    /// <summary>How many tiered facilities chose a prefab other than their tier 3 one: zero when everything is built at tier 3.</summary>
    public int TieredFacilitiesBelowTier3 { get; private set; }

    private readonly Dictionary<string, (int FileId, long PathId)> _chosenTierPrefabs = new();

    /// <summary>Roster nodes completed so far.</summary>
    public int FacilitiesBuilt { get; private set; }

    /// <summary>Roster nodes in all.</summary>
    public int FacilityCount { get; }

    /// <summary>The frame the site is posed by.</summary>
    public SpaceCentreSiteFrame Frame { get; }

    public SpaceCentreNodes(Node3D bodyRoot, FacilitySiteSource source, SpaceCentreSiteFrame frame, int tier, Action<string> log)
    {
        _source = source;
        _tier = tier;
        _log = log;
        Frame = frame;
        _collisionBuilder = new FacilityCollisionWorldBuilder(CollisionWorld, frame);
        _textures = new FacilityTextures(source.DataDirectory, log);
        _pending = new Queue<FacilityNode>(FacilitySelection.PadFirstOrder(source.Catalogue.Nodes));
        FacilityCount = _pending.Count;

        SiteRoot = new Node3D { Name = "SpaceCentre" };
        var origin = frame.OriginBodyFixed;
        // Body-local Godot space is M applied to body-fixed numbers (the body root only spins about Godot +Y).
        SiteRoot.Position = new Vector3(origin.X, origin.Z, -origin.Y);
        SiteRoot.Basis = SiteBasis(frame);
        bodyRoot.AddChild(SiteRoot);
    }

    /// <summary>The site node's basis, A = M·E·S·M⁻¹ (see the class remarks).</summary>
    public static Basis SiteBasis(SpaceCentreSiteFrame frame)
    {
        var e = frame.East;
        var u = frame.Up;
        var n = frame.North;
        var columns = new Basis(new Vector3(e.X, e.Y, e.Z), new Vector3(u.X, u.Y, u.Z), new Vector3(n.X, n.Y, n.Z));
        return GodotFrames.SimBasis * columns * Basis.FromScale(new Vector3(-1, 1, 1)) * GodotFrames.SimBasis.Inverse();
    }

    /// <summary>The holder node of a built facility (by roster name; a connector is <c>node_piece</c>), or null.</summary>
    public Node3D? Facility(string name) => _holders.TryGetValue(name, out var holder) ? holder : null;

    /// <summary>The centre of the drawn meshes of a built facility's bounding box, Godot world, or null when it is not built or has no mesh (plan 279: the hub looks at the flag pole).</summary>
    public Vector3? FacilityCentre(string name)
    {
        // Plan 409: a facility's centre is worked out once, in its holder's own space, and is only carried to the world after that. It was the box of every mesh read afresh each frame, and the flag pole's cloth and
        // bones move (plan 398), so the hub camera that orbits the pole's centre followed the wave. Meshes that are skinned (the cloth) are left out of the box; the pole itself does not move.
        if (!_holders.TryGetValue(name, out var holder))
            return null;
        if (!_centres.TryGetValue(name, out var cached) || !ReferenceEquals(cached.Holder, holder))
        {
            Aabb? box = null;
            var toLocal = holder.GlobalTransform.AffineInverse();
            foreach (var mesh in Meshes(name).ToList())
            {
                if (mesh.Skin is not null)
                    continue;
                var local = toLocal * mesh.GlobalTransform * mesh.GetAabb();
                box = box is { } known ? known.Merge(local) : local;
            }
            if (box is null)
            {
                foreach (var mesh in Meshes(name).ToList())
                {
                    var local = toLocal * mesh.GlobalTransform * mesh.GetAabb();
                    box = box is { } known ? known.Merge(local) : local;
                }
            }
            if (box is null)
                return null;
            cached = (holder, box.Value.GetCenter());
            _centres[name] = cached;
        }
        return holder.GlobalTransform * cached.Local;
    }

    private readonly Dictionary<string, (Node3D Holder, Vector3 Local)> _centres = new();

    /// <summary>
    /// The roster name of the facility a drawn node belongs to (the holder it sits under), or null. A connector piece is <c>node_piece</c>, as in
    /// <see cref="Facility"/> (plan 273: the hub maps a ray hit to the facility it clicked).
    /// </summary>
    public string? FacilityOf(Node? node)
    {
        for (var current = node; current is not null; current = current.GetParent())
        {
            foreach (var pair in _holders)
            {
                if (ReferenceEquals(pair.Value, current))
                    return pair.Key;
            }
        }
        return null;
    }

    /// <summary>The names of the facilities built so far (the harness lists them).</summary>
    public IReadOnlyCollection<string> BuiltFacilityNames => _holders.Keys;

    /// <summary>The flag the pole's cloth shows now (plan 350), or null before it was painted.</summary>
    public string? PoleFlagShown { get; private set; }

    /// <summary>How many cloth mesh instances the pole's flag was painted on at the last paint (the harness reads it).</summary>
    public int PoleClothPainted { get; private set; }

    /// <summary>
    /// Plan 350: the flag pole flies the agency flag. Once the pole is built, the meshes of its <c>Flag</c> objects (the cloth) get a material of their own that copies the cloth's
    /// with the agency flag as albedo; it is painted again when the agency flag changes.
    /// </summary>
    private void UpdatePoleFlag()
    {
        if (!_holders.TryGetValue("FlagPole", out var pole) || (_tree is not null && _current?.Name == "FlagPole"))
            return;
        var url = FlagLibrary.Agency;
        if (url == PoleFlagShown)
            return;
        PoleFlagShown = url;
        PoleClothPainted = FlagLibrary.PaintDecals(pole, ClothObjectNames, url);
        Aabb? box = null;
        foreach (var mesh in FlagLibrary.DecalMeshes(pole, ClothObjectNames))
        {
            var world = mesh.GlobalTransform * mesh.GetAabb();
            box = box is { } known ? known.Merge(world) : world;
        }
        PoleClothCentre = box?.GetCenter();
    }

    /// <summary>The centre of the pole's cloth in the Godot world once it was painted (the harness frames it), or null.</summary>
    public Vector3? PoleClothCentre { get; private set; }

    /// <summary>The facility model's object name for the pole's cloth.</summary>
    private static readonly string[] ClothObjectNames = { "Flag" };

    /// <summary>Builds for up to the frame budget, and keeps the pole's flag current. Call once per frame until <see cref="Done"/> (and after, for the flag).</summary>
    public void Step()
    {
        StepBuild();
        UpdatePoleFlag();
    }

    private void StepBuild()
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
                    _log($"[Periapsis.Godot] space centre built: {FacilitiesBuilt} of {FacilityCount} roster nodes, "
                        + $"{_textures.Unavailable} textures without a Godot loader");
                    break;
                }
                StartNext();
                // Extraction cannot be split, so a frame that did one is over.
                break;
            }

            _tree.Step(deadline);
            if (_tree.Done)
            {
                FacilitiesBuilt++;
                if (_current?.Name == FacilitySelection.LaunchPadNodeName)
                {
                    PadBuilt = true;
                    _log("[Periapsis.Godot] pad built");
                }
                _tree = null;
                _current = null;
            }
            if (Time.GetTicksUsec() >= deadline)
                break;
        }
    }

    private void StartNext()
    {
        var node = _pending.Dequeue();
        try
        {
            (int FileId, long PathId) prefab;
            Transform3D placement;
            if (node.Tiers is not null)
            {
                prefab = FacilitySelection.ChosenTierRef(node, _tier);
                _chosenTierPrefabs[node.Name] = prefab;
                if (prefab != FacilitySelection.ChosenTierRef(node, 3))
                    TieredFacilitiesBelowTier3++;
                placement = GodotFrames.ModelNodeTransform(
                    new Vector3(node.LocalPosition.X, node.LocalPosition.Y, node.LocalPosition.Z),
                    new Quaternion(node.LocalRotation.X, node.LocalRotation.Y, node.LocalRotation.Z, node.LocalRotation.W),
                    new Vector3(node.LocalScale.X, node.LocalScale.Y, node.LocalScale.Z));
            }
            else if (node.PlacedConnectorRef is { } piece)
            {
                prefab = piece;
                placement = GodotFrames.ModelNodeTransform(
                    new Vector3(node.SitePosition.X, node.SitePosition.Y, node.SitePosition.Z),
                    new Quaternion(node.SiteRotation.X, node.SiteRotation.Y, node.SiteRotation.Z, node.SiteRotation.W),
                    Vector3.One);
            }
            else
            {
                _log($"[Periapsis.Godot] facility '{node.Name}' has neither tiers nor a connector piece; skipped");
                FacilitiesBuilt++;
                return;
            }

            var result = _source.Extract(prefab);
            if (result.RootNode is null)
            {
                _log($"[Periapsis.Godot] facility '{node.Name}' prefab did not resolve; skipped");
                FacilitiesBuilt++;
                return;
            }

            var name = node.Tiers is null ? $"{node.Name}_{result.RootNode.Name}" : node.Name;
            var collision = _collisionBuilder.AddRosterNode(node, _collisionIndex++, result.RootNode);
            if (collision.Authored > 0)
                _log($"[Periapsis.Godot] collision for '{name}': {collision.Authored} authored "
                    + $"({collision.Meshes} mesh, {collision.Boxes} box, {collision.Capsules} capsule), {collision.GroundShapes} ground, {collision.Triangles} triangles");
            var holder = new Node3D { Name = name, Transform = placement };
            SiteRoot.AddChild(holder);
            _holders[name] = holder;
            _current = node;
            _tree = new FacilityTreeBuild(holder, result, _textures);
        }
        catch (Exception ex)
        {
            _log($"[Periapsis.Godot] facility '{node.Name}' failed to build ({ex.GetType().Name}: {ex.Message}); skipped");
            _tree = null;
            _current = null;
            FacilitiesBuilt++;
        }
    }

    /// <summary>The animators of the built facilities (plan 398: the flag poles' cloth and rope), under the named facility or the whole site when <paramref name="facility"/> is null.</summary>
    public List<FacilityAnimator> Animators(string? facility = null) =>
        facility is null ? FacilityAnimator.Under(SiteRoot) : _holders.TryGetValue(facility, out var holder) ? FacilityAnimator.Under(holder) : new List<FacilityAnimator>();

    /// <summary>Every drawn mesh under the named facility (or under the whole site when <paramref name="facility"/> is null).</summary>
    public IEnumerable<MeshInstance3D> Meshes(string? facility = null)
    {
        var roots = facility is null ? new[] { (Node)SiteRoot } : _holders.TryGetValue(facility, out var h) ? new Node[] { h } : Array.Empty<Node>();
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

    /// <summary>Ray cast (world space) against the drawn facility meshes; the hit point and the mesh.</summary>
    public bool TryRayCast(Vector3 originWorld, Vector3 directionWorld, out Vector3 hitWorld, out MeshInstance3D? mesh, string? facility = null) =>
        _rayCast.TryCast(Meshes(facility), originWorld, directionWorld, out hitWorld, out mesh);
}
