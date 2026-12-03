// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Mods;

namespace Periapsis.Data.Scene;

/// <summary>
/// Plan 1650: one cloud layer of a body (a visual mod's cloud config): a sphere shell <see cref="AltitudeMetres"/> above the datum, drawn with
/// <see cref="Image"/> (laid out like the body's colour map, <see cref="Periapsis.Data.Geometry.EquirectMap"/>: row 0 is the south; RGB the cloud colour,
/// A the coverage) tinted by <see cref="Colour"/> (RGBA 0 to 1), drifting eastward at <see cref="EquatorialSpeedMetresPerSecond"/> on the shell's equator
/// (a head divides by the shell radius for the turn rate).
/// Plan 1675: <see cref="Detail"/>, when the config names one, is a small tiling texture laid over the coarse map: <see cref="DetailScale"/> repeats
/// across each cube face of the shell, multiplied into the colour and coverage, and faded out with distance (fully gone at
/// 1 / <see cref="DetailDistancePerMetre"/> metres from the camera).
/// </summary>
public sealed record BodyCloudLayer(string BodyName, string Name, double AltitudeMetres, double[] Colour, double EquatorialSpeedMetresPerSecond, BodyImage Image,
    BodyImage? Detail = null, double DetailScale = 0, double DetailDistancePerMetre = 0);

/// <summary>
/// Plan 1650: a body's night-side lights: <see cref="Mask"/> laid out like the colour map, its alpha channel the light (0 to 255). Plan 1675:
/// <see cref="LightDetail"/>, when the config names one, is the tiling texture of the lit pattern inside the mask (city blocks, roads).
/// </summary>
public sealed record BodyCityLights(string BodyName, BodyImage Mask, BodyImage? LightDetail = null);

/// <summary>
/// Plan 1650: a mod that adds looks over a body (clouds, night lights) without changing the body. Found in the installed mod assemblies like
/// <see cref="IBodySystemSource"/>; the core never names the mod.
/// </summary>
public interface IBodyOverlaySource
{
    /// <summary>The cloud layers the database's configs give, or null for none.</summary>
    IReadOnlyList<BodyCloudLayer>? Clouds(ConfigDatabase database, ICollection<string> infos, ICollection<string> warnings);

    /// <summary>The night lights the database's configs give, or null for none.</summary>
    IReadOnlyList<BodyCityLights>? CityLights(ConfigDatabase database, ICollection<string> infos, ICollection<string> warnings) => null;
}

/// <summary>
/// Plan 1650: the installed overlay sources' layers, read once per install on a worker (the textures are large) and kept for the process. A head asks
/// <see cref="TryGet"/> each frame until they are ready; with no source installed this is empty at once and costs nothing.
/// </summary>
public static class BodyOverlays
{
    private static readonly Lazy<IReadOnlyList<IBodyOverlaySource>> Found = new(Discover, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly object Gate = new();
    private static string? _root;
    private static Task<Result>? _task;

    /// <summary>What the sources gave: per body name, its cloud layers (lowest first) and its lights.</summary>
    public sealed record Result(IReadOnlyDictionary<string, IReadOnlyList<BodyCloudLayer>> Clouds, IReadOnlyDictionary<string, BodyCityLights> Lights)
    {
        public static Result Empty { get; } = new(new Dictionary<string, IReadOnlyList<BodyCloudLayer>>(), new Dictionary<string, BodyCityLights>());
    }

    private static readonly List<IBodyOverlaySource> Registered = new();

    /// <summary>Every installed source, then the ones a native mod host registered (<see cref="Register"/>).</summary>
    public static IReadOnlyList<IBodyOverlaySource> Installed
    {
        get
        {
            lock (Gate)
                return Registered.Count == 0 ? Found.Value : Found.Value.Concat(Registered).ToList();
        }
    }

    /// <summary>Plan 1730: an overlay source the native mod host supplies (see <see cref="BodySystemSources.Register"/>).</summary>
    public static void Register(IBodyOverlaySource source)
    {
        Guard.ThrowIfNull(source);
        lock (Gate)
            Registered.Add(source);
    }

    /// <summary>Reads the overlays of <paramref name="database"/> now (tests, and the worker of <see cref="StartForInstall"/>).</summary>
    public static Result Read(ConfigDatabase database, Action<string>? log = null, Action<string>? warn = null)
    {
        Guard.ThrowIfNull(database);
        var infos = new List<string>();
        var warnings = new List<string>();
        var clouds = new Dictionary<string, List<BodyCloudLayer>>(StringComparer.Ordinal);
        var lights = new Dictionary<string, BodyCityLights>(StringComparer.Ordinal);
        foreach (var source in Installed)
        {
            try
            {
                foreach (var layer in source.Clouds(database, infos, warnings) ?? Array.Empty<BodyCloudLayer>())
                {
                    if (!clouds.TryGetValue(layer.BodyName, out var list))
                        clouds[layer.BodyName] = list = new List<BodyCloudLayer>();
                    list.Add(layer);
                }
                foreach (var l in source.CityLights(database, infos, warnings) ?? Array.Empty<BodyCityLights>())
                    lights[l.BodyName] = l;
            }
            catch (Exception e) when (e is InvalidOperationException or FormatException or ArgumentException or KeyNotFoundException or IOException or InvalidDataException)
            {
                warnings.Add($"[Periapsis] body overlay source {source.GetType().FullName} failed, its layers are left out: {e.Message}");
            }
        }
        foreach (var i in infos) log?.Invoke(i);
        foreach (var w in warnings) warn?.Invoke(w);
        return new Result(
            clouds.ToDictionary(p => p.Key, p => (IReadOnlyList<BodyCloudLayer>)p.Value.OrderBy(c => c.AltitudeMetres).ToList(), StringComparer.Ordinal),
            lights);
    }

    /// <summary>Starts reading the install's overlays on a worker (once per install root; nothing when no source is installed).</summary>
    public static void StartForInstall(string installRoot, Action<string>? log = null, Action<string>? warn = null)
    {
        lock (Gate)
        {
            if (_root == installRoot && _task is not null)
                return;
            _root = installRoot;
            if (Installed.Count == 0 || !Directory.Exists(Path.Combine(installRoot, "GameData")))
            {
                _task = Task.FromResult(Result.Empty);
                return;
            }
            _task = Task.Run(() =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var r = Read(ConfigDatabase.ForInstall(installRoot), log, warn);
                log?.Invoke($"[Periapsis] body overlays: {r.Clouds.Values.Sum(c => c.Count)} cloud layers on {r.Clouds.Count} bodies, lights on {r.Lights.Count}, read in {clock.ElapsedMilliseconds} ms");
                return r;
            });
        }
    }

    /// <summary>The overlays once read; false while the worker runs or before <see cref="StartForInstall"/>. A failed read gives the empty result.</summary>
    public static bool TryGet(out Result result)
    {
        Task<Result>? task;
        lock (Gate)
            task = _task;
        if (task is null || !task.IsCompleted)
        {
            result = Result.Empty;
            return false;
        }
        result = task.IsCompletedSuccessfully ? task.Result : Result.Empty;
        return true;
    }

    private static IReadOnlyList<IBodyOverlaySource> Discover()
    {
        var sources = new List<IBodyOverlaySource>();
        foreach (var assembly in ModPlugins.Assemblies)
            foreach (var type in assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
                if (!type.IsAbstract && !type.IsInterface && typeof(IBodyOverlaySource).IsAssignableFrom(type))
                    sources.Add((IBodyOverlaySource)(Activator.CreateInstance(type) ?? throw new InvalidOperationException("Body overlay source " + type.FullName + " could not be created.")));
        return sources;
    }
}
