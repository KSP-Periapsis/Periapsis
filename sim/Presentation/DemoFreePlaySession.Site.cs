// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>The surface site a craft launches from. The names are what <see cref="DemoFreePlaySession.PrimaryLaunchSite"/> stores.</summary>
public enum SpawnSite
{
    /// <summary>The launch pad (standing on its tail).</summary>
    Pad,

    /// <summary>The runway (lying level, nose along the strip).</summary>
    Runway,
}

/// <summary>What <see cref="DemoFreePlaySession.TrySpawnCraftAtSite"/> did.</summary>
/// <param name="Spawned">False when the craft could not be loaded.</param>
/// <param name="Site">The site actually used; meaningful only when <paramref name="Spawned"/>.</param>
/// <param name="RunwayFellBack">True when the runway was requested but the body gave no runway, so the pad was used.</param>
public readonly record struct SiteSpawnResult(bool Spawned, SpawnSite Site, bool RunwayFellBack);

public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// Runway spawn position and nose for the pad body, resolved with the same functions the bootstrap uses for a first
    /// launch (<see cref="ResolveRunwayBodyFixedPosition"/>, <see cref="ResolveRunwayNoseBodyFixed"/>). False when the body is
    /// not in <paramref name="bodies"/> or has no equatorial radius.
    /// </summary>
    public static bool TryResolveRunwaySpawn(
        IEnumerable<BodyRecord> bodies,
        int padBodyId,
        BodyElevationSampler? elevationSampler,
        out Vec3 spawn,
        out Vec3 nose)
    {
        spawn = default;
        nose = default;
        foreach (var b in bodies)
        {
            if (b.Id != padBodyId)
                continue;
            if (b.EquatorialRadius is not > 0)
                return false;
            spawn = ResolveRunwayBodyFixedPosition(b, elevationSampler);
            nose = ResolveRunwayNoseBodyFixed(spawn);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Replace the world with a craft at a named launch site: the pad, or the runway of this session's pad body (read from
    /// <see cref="World"/> and <see cref="ElevationSampler"/>). A runway the body cannot give falls back to the pad and says so
    /// in the result. Sets <see cref="PrimaryLaunchSite"/> to the site used.
    /// </summary>
    public SiteSpawnResult TrySpawnCraftAtSite(
        string absoluteCraftPath,
        PartCatalogue? catalogue,
        IReadOnlyDictionary<string, double>? resourceDensities,
        SpawnSite requested)
    {
        Vec3? surface = null;
        Vec3? nose = null;
        var fellBack = false;
        if (requested == SpawnSite.Runway)
        {
            if (TryResolveRunwaySpawn(World.Bodies, PadBodyId, ElevationSampler, out var runwayPos, out var runwayNose))
            {
                surface = runwayPos;
                nose = runwayNose;
            }
            else
            {
                fellBack = true;
            }
        }

        if (!TrySpawnCraftOnSurface(absoluteCraftPath, catalogue, resourceDensities, surface, nose))
            return new SiteSpawnResult(false, SpawnSite.Pad, fellBack);

        var used = surface is not null ? SpawnSite.Runway : SpawnSite.Pad;
        PrimaryLaunchSite = used.ToString();
        return new SiteSpawnResult(true, used, fellBack);
    }
}
