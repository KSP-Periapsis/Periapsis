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
