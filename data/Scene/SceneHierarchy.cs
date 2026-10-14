// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Scene hierarchy index built from a file's GameObject and Transform sets.
/// Port of KscProbe.Load's Maps structure. Provides parent/child/owner lookups,
/// ancestor walks, and composed world TRS computation.
/// </summary>
public sealed class SceneHierarchy
{
    private readonly Dictionary<long, SceneGameObject> _gameObjectsByPathId = new();
    private readonly Dictionary<long, SceneTransform> _transformsByPathId = new();
    private readonly Dictionary<long, long> _transformToGameObject = new(); // transform pathId → GameObject pathId
    private readonly Dictionary<long, long> _componentToGameObject = new(); // component pathId → GameObject pathId

    /// <summary>All parsed GameObjects, keyed by pathId.</summary>
    public IReadOnlyDictionary<long, SceneGameObject> GameObjectsByPathId => _gameObjectsByPathId;

    /// <summary>All parsed Transforms, keyed by pathId.</summary>
    public IReadOnlyDictionary<long, SceneTransform> TransformsByPathId => _transformsByPathId;

    private SceneHierarchy() { }

    /// <summary>
    /// Build the hierarchy index from a SerializedFile's GameObject and Transform objects.
    /// </summary>
    public static SceneHierarchy Build(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        var h = new SceneHierarchy();

        // Parse all GameObjects (classId 1)
        foreach (var (obj, _) in sf.EnumerateByClassId(1))
        {
            var bytes = sf.ReadObjectBytes(obj);
            var go = SceneGameObject.Parse(bytes);
            h._gameObjectsByPathId[obj.PathId] = go;

            // Map each component to its owning GameObject
            foreach (var (fileId, pathId) in go.Components)
            {
                if (fileId == 0 && pathId != 0)
                    h._componentToGameObject[pathId] = obj.PathId;
            }
        }

        // Parse all Transforms (classId 4 and 224)
        foreach (var (obj, classId) in sf.EnumerateByClassId(4)
            .Concat(sf.EnumerateByClassId(224)))
        {
            var bytes = sf.ReadObjectBytes(obj);
            var t = SceneTransform.Parse(bytes);
            h._transformsByPathId[obj.PathId] = t;

            // Map transform to its owning GameObject
            if (t.GameObject.FileId == 0 && t.GameObject.PathId != 0)
                h._transformToGameObject[obj.PathId] = t.GameObject.PathId;
        }

        return h;
    }

    /// <summary>Get the Transform for a GameObject, or null if not found.</summary>
    public SceneTransform? GetTransformOfGameObject(long gameObjectPathId)
    {
        foreach (var (transformPathId, goPathId) in _transformToGameObject)
        {
            if (goPathId == gameObjectPathId && _transformsByPathId.TryGetValue(transformPathId, out var t))
                return t;
        }
        return null;
    }

    /// <summary>Get the pathId of the GameObject that owns a component, or null if not found.</summary>
    public long? GetGameObjectPathIdOfComponent(long componentPathId) =>
        _componentToGameObject.TryGetValue(componentPathId, out var goPathId) ? goPathId : null;

    /// <summary>Get the GameObject that owns a component, or null if not found.</summary>
    public SceneGameObject? GetGameObjectOfComponent(long componentPathId)
    {
        if (_componentToGameObject.TryGetValue(componentPathId, out var goPathId) &&
            _gameObjectsByPathId.TryGetValue(goPathId, out var go))
            return go;
        return null;
    }

    /// <summary>
    /// Walk from a transform up to the scene root via m_Father links.
    /// Returns the list of transforms from the node to the root (inclusive).
    /// </summary>
    public IReadOnlyList<SceneTransform> AncestorsToRoot(long transformPathId)
    {
        var result = new List<SceneTransform>();
        var visited = new HashSet<long>();
        long current = transformPathId;

        while (current != 0 && visited.Add(current))
        {
            if (!_transformsByPathId.TryGetValue(current, out var t))
                break;
            result.Add(t);

            if (t.Father.FileId != 0 || t.Father.PathId == 0)
                break; // root or cross-file reference
            current = t.Father.PathId;
        }

        return result;
    }

    /// <summary>
    /// Compose the world TRS for a transform by walking up the m_Father chain.
    /// Applies quaternion rotation and scale, not just translation.
    /// Port of KscProbe.WorldPos.
    /// </summary>
    public (Vec3d Position, Quaterniond Rotation, Vec3d Scale) ComposeWorldTRS(long transformPathId)
    {
        var ancestors = AncestorsToRoot(transformPathId);

        // Start with identity
        var position = new Vec3d(0, 0, 0);
        var rotation = Quaterniond.Identity;
        var scale = new Vec3d(1, 1, 1);

        // Compose from root down to the node
        for (int i = ancestors.Count - 1; i >= 0; i--)
        {
            var t = ancestors[i];
            var localPos = new Vec3d(t.LocalPosition.X, t.LocalPosition.Y, t.LocalPosition.Z);
            var localRot = new Quaterniond(t.LocalRotation.X, t.LocalRotation.Y, t.LocalRotation.Z, t.LocalRotation.W);
            var localScale = new Vec3d(t.LocalScale.X, t.LocalScale.Y, t.LocalScale.Z);

            // Apply parent's transform to this node's local transform
            // worldPos = parentRotation * (parentScale * localPos) + parentPosition
            position = rotation * (scale * localPos) + position;
            rotation = rotation * localRot;
            scale = scale * localScale;
        }

        return (position, rotation, scale);
    }

    /// <summary>
    /// Compose the world TRS for a transform by walking down the m_Children links from the root.
    /// Used for the H2 oracle: must agree with ComposeWorldTRS (which walks up).
    /// </summary>
    public (Vec3d Position, Quaterniond Rotation, Vec3d Scale) ComposeWorldTRSDownward(
        long rootTransformPathId, long targetTransformPathId)
    {
        // Build the path from root to target
        var path = new List<long>();
        if (!FindPathDownward(rootTransformPathId, targetTransformPathId, path))
            throw new InvalidOperationException($"no downward path from {rootTransformPathId} to {targetTransformPathId}");

        var position = new Vec3d(0, 0, 0);
        var rotation = Quaterniond.Identity;
        var scale = new Vec3d(1, 1, 1);

        foreach (var nodePathId in path)
        {
            var t = _transformsByPathId[nodePathId];
            var localPos = new Vec3d(t.LocalPosition.X, t.LocalPosition.Y, t.LocalPosition.Z);
            var localRot = new Quaterniond(t.LocalRotation.X, t.LocalRotation.Y, t.LocalRotation.Z, t.LocalRotation.W);
            var localScale = new Vec3d(t.LocalScale.X, t.LocalScale.Y, t.LocalScale.Z);

            position = rotation * (scale * localPos) + position;
            rotation = rotation * localRot;
            scale = scale * localScale;
        }

        return (position, rotation, scale);
    }

    private bool FindPathDownward(long current, long target, List<long> path)
    {
        path.Add(current);
        if (current == target)
            return true;

        if (!_transformsByPathId.TryGetValue(current, out var t))
        {
            path.RemoveAt(path.Count - 1);
            return false;
        }

        foreach (var (fileId, childPathId) in t.Children)
        {
            if (fileId != 0) continue; // skip cross-file references
            if (FindPathDownward(childPathId, target, path))
                return true;
        }

        path.RemoveAt(path.Count - 1);
        return false;
    }

    /// <summary>
    /// Find all root transforms (those with m_Father == {0, 0}).
    /// </summary>
    public IReadOnlyList<long> FindRootTransforms()
    {
        var roots = new List<long>();
        foreach (var (pathId, t) in _transformsByPathId)
        {
            if (t.Father.FileId == 0 && t.Father.PathId == 0)
                roots.Add(pathId);
        }
        return roots;
    }

    /// <summary>
    /// Find GameObjects whose name matches a pattern (for locating tier prefab roots).
    /// </summary>
    public IReadOnlyList<(long PathId, SceneGameObject GameObject)> FindGameObjectsByName(Func<string, bool> predicate)
    {
        var result = new List<(long, SceneGameObject)>();
        foreach (var (pathId, go) in _gameObjectsByPathId)
        {
            if (predicate(go.Name))
                result.Add((pathId, go));
        }
        return result;
    }
}

/// <summary>
/// Double-precision 3-vector for hierarchy computations.
/// </summary>
public readonly struct Vec3d
{
    public double X { get; }
    public double Y { get; }
    public double Z { get; }

    public Vec3d(double x, double y, double z) { X = x; Y = y; Z = z; }

    public static Vec3d operator +(Vec3d a, Vec3d b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3d operator -(Vec3d a, Vec3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3d operator *(Vec3d a, Vec3d b) => new(a.X * b.X, a.Y * b.Y, a.Z * b.Z);
    public static Vec3d operator *(Vec3d a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static Vec3d operator *(double s, Vec3d a) => a * s;

    public double Magnitude => Math.Sqrt(X * X + Y * Y + Z * Z);
}

/// <summary>
/// Double-precision quaternion for hierarchy computations.
/// </summary>
public readonly struct Quaterniond
{
    public double X { get; }
    public double Y { get; }
    public double Z { get; }
    public double W { get; }

    public Quaterniond(double x, double y, double z, double w) { X = x; Y = y; Z = z; W = w; }

    public static Quaterniond Identity => new(0, 0, 0, 1);

    public static Quaterniond operator *(Quaterniond a, Quaterniond b)
    {
        return new Quaterniond(
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);
    }

    /// <summary>Rotate a vector by this quaternion.</summary>
    public static Vec3d operator *(Quaterniond q, Vec3d v)
    {
        // q * v * q^-1, optimized
        double qx2 = q.X + q.X, qy2 = q.Y + q.Y, qz2 = q.Z + q.Z;
        double xx = q.X * qx2, xy = q.X * qy2, xz = q.X * qz2;
        double yy = q.Y * qy2, yz = q.Y * qz2, zz = q.Z * qz2;
        double wx = q.W * qx2, wy = q.W * qy2, wz = q.W * qz2;

        return new Vec3d(
            (1 - yy - zz) * v.X + (xy - wz) * v.Y + (xz + wy) * v.Z,
            (xy + wz) * v.X + (1 - xx - zz) * v.Y + (yz - wx) * v.Z,
            (xz - wy) * v.X + (yz + wx) * v.Y + (1 - xx - yy) * v.Z);
    }

    /// <summary>Rotate a scaled vector: this * (scale * v).</summary>
    public Vec3d ApplyScaled(Vec3d scale, Vec3d v)
    {
        return this * new Vec3d(scale.X * v.X, scale.Y * v.Y, scale.Z * v.Z);
    }

    public Quaterniond Conjugate => new(-X, -Y, -Z, W);

    public Quaterniond Inverse
    {
        get
        {
            double norm = X * X + Y * Y + Z * Z + W * W;
            if (norm < 1e-30) return Identity;
            double inv = 1.0 / norm;
            return new Quaterniond(-X * inv, -Y * inv, -Z * inv, W * inv);
        }
    }
}
