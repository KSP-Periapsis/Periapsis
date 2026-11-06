// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Geometry;

/// <summary>
/// Cube-sphere quadtree for terrain LOD (plan 058). Six root faces use the same cube-to-sphere
/// projection as <see cref="Quadsphere"/>. Each leaf node is one chunk of terrain.
/// </summary>
public sealed class TerrainQuadtree
{
    private HashSet<TerrainQuadtreeKey> _leaves = new();
    // Nodes split in the previous update; they stay split out to Hysteresis × the split
    // distance, so a camera hovering on a boundary does not rebuild chunks every frame.
    private HashSet<TerrainQuadtreeKey> _split = new();
    private HashSet<TerrainQuadtreeKey> _nextSplit = new();
    private readonly double _bodyRadius;
    private readonly int _maxLevel;

    /// <summary>The legacy distance rule: a node splits while the camera is closer than this times half its edge arc (plan 058). Used when <see cref="TargetSpacingPixels"/> is 0, and as the near guard.</summary>
    public double SplitFactor { get; set; } = 1.5;

    /// <summary>A node that split in the last update stays split until its vertex spacing is this much under the target (plan 1499), so a camera hovering on a boundary does not rebuild chunks.</summary>
    public double Hysteresis { get; set; } = 1.2;

    /// <summary>
    /// Plan 1499: the screen-space rule. A node splits while the distance between its grid vertices (its edge arc over <see cref="TerrainChunk.QuadsPerSide"/>, at the distance of its centre)
    /// covers more than this many pixels. 0 keeps the legacy distance rule, which is what the head asks for with <c>PERIAPSIS_TERRAIN_LOD=legacy</c>. A leaf then has between half
    /// the target and the target (a node splits at the target, its children are half as long).
    /// </summary>
    public double TargetSpacingPixels { get; set; }

    /// <summary>Plan 1499: pixels per metre at one metre's distance, <c>viewport height / (2 tan(vertical field of view / 2))</c>. Set by the head from the camera each update; unused when <see cref="TargetSpacingPixels"/> is 0.</summary>
    public double ProjectionScalePixels { get; set; }

    /// <summary>Plan 1499: a node that reaches within this many metres of the camera is never coarser than the legacy rule would make it (the drawn ground near a craft stays as fine as it was; contact itself reads the elevation function, not the mesh).</summary>
    public double NearGuardMetres { get; set; } = 1000.0;

    /// <summary>Plan 1499: the vertex spacing, in pixels, of a node of <paramref name="key"/> seen from <paramref name="distanceMetres"/> (its centre's distance) with <paramref name="projectionScalePixels"/>.</summary>
    public static double SpacingPixels(TerrainQuadtreeKey key, double bodyRadius, double distanceMetres, double projectionScalePixels) =>
        NodeEdgeLength(key) * bodyRadius / TerrainChunk.QuadsPerSide / Math.Max(distanceMetres, 1.0) * projectionScalePixels;

    public TerrainQuadtree(double bodyRadius, int maxLevel = 13)
    {
        if (bodyRadius <= 0)
            throw new ArgumentOutOfRangeException(nameof(bodyRadius), "must be positive");
        if (maxLevel < 0)
            throw new ArgumentOutOfRangeException(nameof(maxLevel), "must be non-negative");

        _bodyRadius = bodyRadius;
        _maxLevel = maxLevel;

        for (int face = 0; face < 6; face++)
            _leaves.Add(new TerrainQuadtreeKey(face, 0, 0, 0));
    }

    public IReadOnlyCollection<TerrainQuadtreeKey> Leaves => _leaves;

    /// <summary>O(1) leaf test (the renderer calls this per pending chunk per frame).</summary>
    public bool IsLeaf(TerrainQuadtreeKey key) => _leaves.Contains(key);

    /// <summary>
    /// Rebuild the tree for a new camera position. Clears all leaves and re-derives them
    /// top-down. This avoids the complexity of incremental merge with partial children.
    /// </summary>
    public void Update(Vec3d cameraPosition)
    {
        var newLeaves = new HashSet<TerrainQuadtreeKey>();
        _nextSplit.Clear();
        for (int face = 0; face < 6; face++)
        {
            var root = new TerrainQuadtreeKey(face, 0, 0, 0);
            BuildNode(root, cameraPosition, newLeaves);
        }
        _leaves = newLeaves;
        (_split, _nextSplit) = (_nextSplit, _split);
        EnforceBalance();
    }

    private void BuildNode(TerrainQuadtreeKey key, Vec3d cameraPosition, HashSet<TerrainQuadtreeKey> newLeaves)
    {
        var centre = NodeCentre(key);
        double distance = (cameraPosition - centre).Length;
        double boundRadius = EstimateBoundingRadius(key);

        // Don't split nodes on the far side of the body (below the horizon).
        // The dot product of the node direction and camera direction from body centre
        // tells us if the node faces the camera. Negative = far side.
        bool aboveHorizon = centre.Dot(cameraPosition) > 0 || cameraPosition.Length < _bodyRadius;

        bool legacySplit = distance < SplitFactor * boundRadius;
        bool wantsSplit = legacySplit;
        if (TargetSpacingPixels > 0 && ProjectionScalePixels > 0)
        {
            // Plan 1499: split while the vertices are further apart on screen than the target (a node that split last time holds on until it is Hysteresis times under it); a node that
            // touches the near disc keeps the legacy rule, so the ground around the camera is never coarser than it was.
            var target = _split.Contains(key) ? TargetSpacingPixels / Hysteresis : TargetSpacingPixels;
            wantsSplit = SpacingPixels(key, _bodyRadius, distance, ProjectionScalePixels) > target
                || (legacySplit && distance < NearGuardMetres + boundRadius);
        }
        bool shouldSplit = aboveHorizon && wantsSplit && key.Level < _maxLevel;

        if (shouldSplit)
        {
            _nextSplit.Add(key);
            foreach (var child in key.Children)
                BuildNode(child, cameraPosition, newLeaves);
        }
        else
        {
            newLeaves.Add(key);
        }
    }

    public TerrainQuadtreeKey FindLeaf(int face, double localU, double localV)
    {
        int level = 0;
        int x = 0, y = 0;

        for (int l = 0; l <= _maxLevel; l++)
        {
            var key = new TerrainQuadtreeKey(face, l, x, y);
            if (_leaves.Contains(key))
                return key;

            double edgeLen = NodeEdgeLength(key);
            int childX = localU >= -1.0 + x * edgeLen + edgeLen * 0.5 ? 1 : 0;
            int childY = localV >= -1.0 + y * edgeLen + edgeLen * 0.5 ? 1 : 0;
            x = x * 2 + childX;
            y = y * 2 + childY;
            level = l + 1;
        }

        return new TerrainQuadtreeKey(face, level, x, y);
    }

    /// <summary>
    /// 2:1 balance, across face edges too: no leaf may border a leaf more than one level coarser.
    /// Work queue over leaves; for each same-level neighbour, find the leaf covering that area
    /// and split it if it is too coarse. Each split only enqueues its children, so this is
    /// linear in the number of leaves. (Replaced a restart-after-every-split scan that was
    /// O(n²) and over-split: 1,854 leaves and 41 ms per update at 462 m altitude.)
    /// </summary>
    private void EnforceBalance()
    {
        var queue = new Queue<TerrainQuadtreeKey>(_leaves);
        while (queue.Count > 0)
        {
            var leaf = queue.Dequeue();
            if (leaf.Level < 2 || !_leaves.Contains(leaf))
                continue;

            foreach (var nkey in leaf.AllNeighbours())
            {
                var covering = CoveringLeaf(nkey);
                if (covering == null || covering.Value.Level >= leaf.Level - 1)
                    continue;

                _leaves.Remove(covering.Value);
                foreach (var child in covering.Value.Children)
                {
                    _leaves.Add(child);
                    queue.Enqueue(child);
                }
                // The new children may still be too coarse for this leaf.
                queue.Enqueue(leaf);
            }
        }
    }

    /// <summary>The leaf equal to or containing <paramref name="key"/>'s area, or null when that
    /// area is subdivided finer than <paramref name="key"/>.</summary>
    private TerrainQuadtreeKey? CoveringLeaf(TerrainQuadtreeKey key)
    {
        var k = key;
        while (true)
        {
            if (_leaves.Contains(k))
                return k;
            if (k.IsRoot)
                return null;
            k = k.Parent;
        }
    }

    public Vec3d NodeCentre(TerrainQuadtreeKey key)
    {
        double edgeLen = NodeEdgeLength(key);
        double u = -1.0 + key.X * edgeLen + edgeLen * 0.5;
        double v = -1.0 + key.Y * edgeLen + edgeLen * 0.5;
        return CubeToSphereDir(key.Face, u, v) * _bodyRadius;
    }

    /// <summary>Edge length of a node in cube-face local coordinates (range 2.0 at level 0).</summary>
    public static double NodeEdgeLength(TerrainQuadtreeKey key) => 2.0 / key.GridSize;

    public static Vec3d CubeToSphereDir(int face, double u, double v)
    {
        var (normal, uTan, vTan) = FaceBasis(face);
        return (normal + uTan * u + vTan * v).Normalized();
    }

    private double EstimateBoundingRadius(TerrainQuadtreeKey key)
    {
        double edgeLen = NodeEdgeLength(key);
        return edgeLen * _bodyRadius * 0.5;
    }

    internal static (Vec3d Normal, Vec3d U, Vec3d V) FaceBasis(int face) => face switch
    {
        0 => (new Vec3d(1, 0, 0), new Vec3d(0, 0, -1), new Vec3d(0, 1, 0)),
        1 => (new Vec3d(-1, 0, 0), new Vec3d(0, 0, 1), new Vec3d(0, 1, 0)),
        2 => (new Vec3d(0, 1, 0), new Vec3d(1, 0, 0), new Vec3d(0, 0, -1)),
        3 => (new Vec3d(0, -1, 0), new Vec3d(1, 0, 0), new Vec3d(0, 0, 1)),
        4 => (new Vec3d(0, 0, 1), new Vec3d(1, 0, 0), new Vec3d(0, 1, 0)),
        5 => (new Vec3d(0, 0, -1), new Vec3d(-1, 0, 0), new Vec3d(0, 1, 0)),
        _ => throw new ArgumentOutOfRangeException(nameof(face), face, "must be 0..5"),
    };
}
