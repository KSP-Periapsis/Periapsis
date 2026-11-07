// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Reflection;
using Periapsis.Data.Mods;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.CommNet;

/// <summary>A feed's ray in the part's own axes: the point and direction (unit) the rule casts from, its scale and ray length.</summary>
public readonly record struct FeedRayModel(Vec3 Position, Vec3 Direction, double Scale, double RayDistance);

/// <summary>A reflector's dish colliders in the part's own axes in the extended pose: triangles as flat vertex triples (three per triangle) and the range the reflector adds.</summary>
public sealed record DishModel(double AddedRange, IReadOnlyList<Vec3> Triangles);

/// <summary>What one part contributes to the feed rule: its feed ray and/or its dish colliders (null when it has none).</summary>
public sealed record AntennaFeedPartModel(FeedRayModel? Feed, DishModel? Dish);

/// <summary>A feed of a vessel in the assembly frame.</summary>
public readonly record struct FeedSource(string PartId, Vec3 Position, Vec3 Direction, double Scale, double RayDistance);

/// <summary>An extended reflector of a vessel in the assembly frame: its dish triangles (flat vertex triples) and added range.</summary>
public sealed record DishSource(string PartId, string Title, double AddedRange, IReadOnlyList<Vec3> Triangles);

/// <summary>The reflector a feed uses and the range it adds.</summary>
public readonly record struct FeedHit(string ReflectorPartId, string ReflectorTitle, double BonusMetres, double DistanceMetres);

/// <summary>
/// Plan 1533 (ADR-019): the session's "feed model" hook. An antenna feed raises the range of a transmitter by looking along a ray at a deployed reflector; which module names make a part a feed or a reflector, how their
/// ray and dish colliders are read from the model, and how a ray hits a dish are a mod's (<c>mods/&lt;ModName&gt;/Sim</c>), found by <see cref="FeedModels"/> in the mod assemblies. The session only turns the
/// results into vessel-frame sources and adds the bonus to the first transmitter of the feed part.
/// </summary>
public interface IFeedModel
{
    /// <summary>The feed ray and dish colliders of a part read from its model (<paramref name="installRoot"/> locates the model); null when the part has neither or its model does not resolve.</summary>
    AntennaFeedPartModel? Resolve(PartDefinition part, string installRoot);

    /// <summary>The nearest extended dish along a feed's ray and the range it adds, or null when none is in line.</summary>
    FeedHit? Cast(FeedSource feed, IReadOnlyList<DishSource> dishes);
}

/// <summary>Plan 1533: finds the <see cref="IFeedModel"/> implementations of the installed mod assemblies (once). With none installed, no part is a feed or a reflector.</summary>
public static class FeedModels
{
    private static readonly Lazy<IReadOnlyList<IFeedModel>> Found = new(Discover, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Every installed feed model, in assembly and type name order.</summary>
    public static IReadOnlyList<IFeedModel> Installed => Found.Value;

    /// <summary>The first installed model's reading of a part, or null.</summary>
    public static AntennaFeedPartModel? Resolve(PartDefinition part, string installRoot)
    {
        foreach (var model in Installed)
            if (model.Resolve(part, installRoot) is { } resolved)
                return resolved;
        return null;
    }

    /// <summary>The nearest hit any installed model finds for a feed (the first model that finds one).</summary>
    public static FeedHit? Cast(FeedSource feed, IReadOnlyList<DishSource> dishes)
    {
        foreach (var model in Installed)
            if (model.Cast(feed, dishes) is { } hit)
                return hit;
        return null;
    }

    private static IReadOnlyList<IFeedModel> Discover()
    {
        var models = new List<IFeedModel>();
        foreach (Assembly assembly in ModPlugins.Assemblies)
            foreach (var type in assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
                if (!type.IsAbstract && !type.IsInterface && typeof(IFeedModel).IsAssignableFrom(type))
                    models.Add((IFeedModel)(Activator.CreateInstance(type) ?? throw new InvalidOperationException("Feed model " + type.FullName + " could not be created.")));
        return models;
    }
}
