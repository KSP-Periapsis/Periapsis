// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Geometry;

/// <summary>
/// Identifies one node in the cube-sphere terrain quadtree (plan 058).
/// Six root faces (matching <see cref="Quadsphere"/> face order), each subdivided by powers of two.
/// At level <c>L</c>, a face has <c>2^L × 2^L</c> nodes; (x,y) = (0,0) is the face's U=−1, V=−1 corner.
/// </summary>
public readonly struct TerrainQuadtreeKey : IEquatable<TerrainQuadtreeKey>
{
    public int Face { get; }
    public int Level { get; }
    public int X { get; }
    public int Y { get; }

    public TerrainQuadtreeKey(int face, int level, int x, int y)
    {
        Face = face;
        Level = level;
        X = x;
        Y = y;
    }

    /// <summary>Four children at level+1, in (−,−), (+,−), (−,+), (+,+) order.</summary>
    public TerrainQuadtreeKey[] Children => new TerrainQuadtreeKey[]
    {
        new(Face, Level + 1, X * 2, Y * 2),
        new(Face, Level + 1, X * 2 + 1, Y * 2),
        new(Face, Level + 1, X * 2, Y * 2 + 1),
        new(Face, Level + 1, X * 2 + 1, Y * 2 + 1),
    };

    public TerrainQuadtreeKey Parent =>
        new(Face, Level - 1, X / 2, Y / 2);

    public bool IsRoot => Level == 0;

    /// <summary>Grid size at this level: 2^Level nodes per face edge.</summary>
    public int GridSize => 1 << Level;

    /// <summary>
    /// Same-face neighbours (north/south/east/west) at the same level.
    /// Returns null on that side when the neighbour would be across a face boundary.
    /// </summary>
    public (TerrainQuadtreeKey? North, TerrainQuadtreeKey? South,
            TerrainQuadtreeKey? East, TerrainQuadtreeKey? West) SameFaceNeighbours()
    {
        int n = GridSize;
        TerrainQuadtreeKey? north = Y + 1 < n ? new(Face, Level, X, Y + 1) : null;
        TerrainQuadtreeKey? south = Y > 0 ? new(Face, Level, X, Y - 1) : null;
        TerrainQuadtreeKey? east = X + 1 < n ? new(Face, Level, X + 1, Y) : null;
        TerrainQuadtreeKey? west = X > 0 ? new(Face, Level, X - 1, Y) : null;
        return (north, south, east, west);
    }

    /// <summary>
    /// All four same-level neighbours, including across a face edge (known-bugs "cracks along the
    /// 12 cube edges"). A neighbour past an edge is found by folding the neighbour cell's centre
    /// over that edge onto the adjacent face's plane (continuing along −normal), then reading the
    /// cell there; the fold is exact on the cube surface, so the result is the adjacent cell.
    /// </summary>
    public TerrainQuadtreeKey[] AllNeighbours()
    {
        double edge = 2.0 / GridSize;
        double uc = -1.0 + (X + 0.5) * edge;
        double vc = -1.0 + (Y + 0.5) * edge;
        return new[]
        {
            NeighbourAt(uc, vc + edge),
            NeighbourAt(uc, vc - edge),
            NeighbourAt(uc + edge, vc),
            NeighbourAt(uc - edge, vc),
        };
    }

    private TerrainQuadtreeKey NeighbourAt(double u, double v)
    {
        int n = GridSize;
        if (u > -1 && u < 1 && v > -1 && v < 1)
            return new(Face, Level, CellIndex(u, n), CellIndex(v, n));

        var (normal, uTan, vTan) = TerrainQuadtree.FaceBasis(Face);
        double overflow = Math.Max(Math.Abs(u), Math.Abs(v)) - 1.0;
        double cu = Math.Clamp(u, -1.0, 1.0);
        double cv = Math.Clamp(v, -1.0, 1.0);
        var p = normal + uTan * cu + vTan * cv - normal * overflow;

        for (int f = 0; f < 6; f++)
        {
            var (fn, fu, fv) = TerrainQuadtree.FaceBasis(f);
            if (Math.Abs(p.Dot(fn) - 1.0) > 1e-9)
                continue;
            return new(f, Level, CellIndex(p.Dot(fu), n), CellIndex(p.Dot(fv), n));
        }
        throw new InvalidOperationException($"no face holds the neighbour of {this}");
    }

    private static int CellIndex(double coord, int n) =>
        Math.Clamp((int)Math.Floor((coord + 1.0) * 0.5 * n), 0, n - 1);

    public bool Equals(TerrainQuadtreeKey other) =>
        Face == other.Face && Level == other.Level && X == other.X && Y == other.Y;

    public override bool Equals(object? obj) =>
        obj is TerrainQuadtreeKey other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(Face, Level, X, Y);

    public static bool operator ==(TerrainQuadtreeKey left, TerrainQuadtreeKey right) => left.Equals(right);
    public static bool operator !=(TerrainQuadtreeKey left, TerrainQuadtreeKey right) => !left.Equals(right);

    public override string ToString() => $"({Face},{Level},{X},{Y})";
}
