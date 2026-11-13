// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// One remote ground station as the install stores it (commnet step 02, <c>docs/17</c> sections 2.3 and 4.3): a placed object named <c>CommNetDish</c> with a stored
/// geodetic triple and a display name, on the home body. The display name is an install string and is shown, never written into project text.
/// </summary>
/// <param name="DisplayName">The name string the install gives the object (a data literal, read at run time).</param>
/// <param name="LocalizationKey">The localization key stored beside it.</param>
/// <param name="BodyName">The body it hangs under (a data literal).</param>
/// <param name="BodyId">The body's id, or -1.</param>
/// <param name="Latitude">Stored latitude, degrees.</param>
/// <param name="Longitude">Stored longitude, degrees.</param>
/// <param name="Altitude">Stored altitude, metres.</param>
/// <param name="GameObjectPathId">The owning object's pathId in the file (the key a name is paired by).</param>
public sealed record GroundStationDish(
    string DisplayName, string LocalizationKey, string BodyName, int BodyId, double Latitude, double Longitude, double Altitude, long GameObjectPathId);

/// <summary>
/// The home station as the install holds it: the space centre object, its name and the height of its <c>CommNetNode</c> child (the point the network attaches at,
/// 20 m above the object's origin on the one file of the install; <c>docs/17</c> section 2.2).
/// </summary>
/// <param name="Record">The space centre's placed record (its place is the sim's to resolve, <c>SurfaceObjectFrames</c>).</param>
/// <param name="DisplayName">The name the install gives it.</param>
/// <param name="NodeHeightMetres">The <c>CommNetNode</c> child's local height above the object's origin, or null when the object has no such child.</param>
public sealed record GroundStationHome(SurfaceObjectRecord Record, string DisplayName, double? NodeHeightMetres);

/// <summary>What the install holds about ground stations: the home and the remote dishes.</summary>
/// <param name="Home">The space centre, or null when the file has none.</param>
/// <param name="Dishes">The remote dishes in file order.</param>
public sealed record GroundStationData(GroundStationHome? Home, IReadOnlyList<GroundStationDish> Dishes);

/// <summary>
/// Reads the ground stations of an install (commnet step 02). They are placed objects of <c>sharedassets9.assets</c> (<see cref="SurfaceObjectCatalogue"/>): objects named
/// <c>CommNetDish</c> with a stored latitude, longitude and altitude, paired with the name component (<see cref="SceneNamedLocation"/>) of the same object. The space centre
/// object is the home station. The install holds no figure for a station's power: that comes from the tracking station's level (<c>docs/17</c> section 5.4, plan 423).
/// </summary>
public static class GroundStationCatalogue
{
    /// <summary>The object name of a remote dish (a data literal the loader must match).</summary>
    public const string DishObjectName = "CommNetDish";

    /// <summary>The object name of the space centre (a data literal).</summary>
    public const string HomeObjectName = "KSC";

    /// <summary>The name of the space centre's child that the network attaches at (a data literal).</summary>
    public const string NodeChildName = "CommNetNode";

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, GroundStationData> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The stations of an install, read once per install root and process; null when <c>sharedassets9.assets</c> is missing.</summary>
    public static GroundStationData? ReadInstall(string installRoot)
    {
        if (string.IsNullOrEmpty(installRoot))
            return null;
        var path = Path.Combine(Periapsis.Data.Content.InstallLayout.DataDirectory(installRoot), "sharedassets9.assets");
        if (!File.Exists(path))
            return null;
        return Cache.GetOrAdd(Path.GetFullPath(path), full =>
        {
            using var sf = SerializedFile.Open(full);
            return Read(sf);
        });
    }

    /// <summary>Reads the stations of an open scene file.</summary>
    public static GroundStationData Read(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        var records = SurfaceObjectCatalogue.ReadAll(sf).Where(r => !r.IsPrefabRoot).ToList();
        var names = SceneNamedLocation.ReadAll(sf);
        var hierarchy = SceneHierarchy.Build(sf);

        var dishes = new List<GroundStationDish>();
        foreach (var record in records)
        {
            if (!string.Equals(record.Name, DishObjectName, StringComparison.Ordinal) || record.Geodetic is not { } geo)
                continue;
            var name = names.FirstOrDefault(n => n.GameObjectPathId == record.GameObjectPathId);
            dishes.Add(new GroundStationDish(
                name?.DisplayName ?? "", name?.LocalizationKey ?? "", record.BodyName, record.BodyId, geo.Latitude, geo.Longitude, geo.Altitude, record.GameObjectPathId));
        }

        GroundStationHome? home = null;
        var ksc = records.FirstOrDefault(r => string.Equals(r.Name, HomeObjectName, StringComparison.Ordinal));
        if (ksc is not null)
        {
            double? height = null;
            if (hierarchy.GetTransformOfGameObject(ksc.GameObjectPathId) is { } transform)
            {
                foreach (var child in transform.Children)
                {
                    if (hierarchy.TransformsByPathId.TryGetValue(child.PathId, out var ct)
                        && hierarchy.GameObjectsByPathId.TryGetValue(ct.GameObject.PathId, out var cg)
                        && string.Equals(cg.Name, NodeChildName, StringComparison.Ordinal))
                    {
                        height = ct.LocalPosition.Y;
                        break;
                    }
                }
            }
            var name = names.FirstOrDefault(n => n.GameObjectPathId == ksc.GameObjectPathId);
            home = new GroundStationHome(ksc, name?.DisplayName ?? "", height);
        }
        return new GroundStationData(home, dishes);
    }
}
