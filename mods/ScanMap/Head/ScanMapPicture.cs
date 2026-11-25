// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Scanning;

namespace Periapsis.Mod.ScanMap.Head;

/// <summary>
/// The ground of each body the scan maps draw (plan 1443), shared by the big map and the small map of one session: built once per body on a worker thread (<see cref="ScanMapBase"/>), then read.
/// </summary>
public sealed class ScanMapGrounds
{
    /// <summary>The grounds of each session, kept against the session so that the big and the small map of one session share them.</summary>
    private static readonly ConditionalWeakTable<DemoFreePlaySession, ScanMapGrounds> Shared = new();
    /// <summary>The finished ground of each body, by body name.</summary>
    private readonly Dictionary<string, ScanMapBase> _bases = new();
    /// <summary>The worker tasks still making a body's ground, by body name.</summary>
    private readonly Dictionary<string, Task<ScanMapBase>> _jobs = new();

    /// <summary>Milliseconds the last ground build took on its worker thread.</summary>
    public double LastBaseMs { get; private set; }

    /// <summary>True while a worker is still making a ground.</summary>
    public bool Busy => _jobs.Count > 0;

    /// <summary>The grounds of a session, made on first use.</summary>
    public static ScanMapGrounds For(DemoFreePlaySession session) => Shared.GetValue(session, _ => new ScanMapGrounds());

    /// <summary>The finished ground of a body, or null while it is still being made.</summary>
    public ScanMapBase? Get(string body) => _bases.GetValueOrDefault(body);

    /// <summary>Takes in finished builds, starts the body's when missing (<paramref name="sources"/> is read on the calling thread), and returns the ground when it is ready.</summary>
    public ScanMapBase? Poll(string body, Func<ScanMapSources?> sources)
    {
        foreach (var done in _jobs.Where(j => j.Value.IsCompleted).ToList())
        {
            _jobs.Remove(done.Key);
            if (done.Value.IsCompletedSuccessfully)
                _bases[done.Key] = done.Value.Result;
        }
        if (_bases.TryGetValue(body, out var ready))
            return ready;
        if (!_jobs.ContainsKey(body) && sources() is { } s)
        {
            var started = Stopwatch.StartNew();
            _jobs[body] = Task.Run(() =>
            {
                var built = ScanMapBase.Build(s);
                LastBaseMs = started.Elapsed.TotalMilliseconds;
                return built;
            });
        }
        return null;
    }
}

/// <summary>The mod's palette library and colour config (plan 1443), read once from the modded game's <c>SCANpalettes.cfg</c> and <c>SCANcolors.cfg</c> on a worker thread; empty when the mod is not installed.</summary>
public static class ScanMapStyles
{
    /// <summary>The worker task that reads the palette library and the colour config once.</summary>
    private static Task<(ScanPaletteLibrary Library, ScanColourConfig Config)>? _load;

    /// <summary>The install root to look in (set by the HUD; the environment variable <c>PERIAPSIS_KSP_INSTALL</c> when unset). A scripted run may point it at a fixture.</summary>
    public static string? InstallRoot { get; set; }

    /// <summary>The library and the config, once the worker has read them; null while it still does.</summary>
    public static (ScanPaletteLibrary Library, ScanColourConfig Config)? Ready
    {
        get
        {
            _load ??= Task.Run(Read);
            return _load.IsCompletedSuccessfully ? _load.Result : null;
        }
    }

    /// <summary>Forgets what was read (a scripted run that changed <see cref="InstallRoot"/>).</summary>
    public static void Reset() => _load = null;

    /// <summary>Reads the palette library and the colour config from the install's game data, or empty ones when the install or the files are missing.</summary>
    private static (ScanPaletteLibrary, ScanColourConfig) Read()
    {
        var root = InstallRoot ?? System.Environment.GetEnvironmentVariable(DemoFreePlaySession.InstallRootEnvironmentVariable);
        var gameData = root is { Length: > 0 } ? Path.Combine(root, "GameData") : null;
        if (gameData is null || !Directory.Exists(gameData))
            return (new ScanPaletteLibrary(), ScanColourConfig.Empty);
        var palettes = Find(gameData, "SCANpalettes.cfg");
        var colours = Find(gameData, "SCANcolors.cfg");
        return (palettes is null ? new ScanPaletteLibrary() : ScanPaletteLibrary.Parse(File.ReadAllText(palettes)), colours is null ? ScanColourConfig.Empty : ScanColourConfig.Parse(File.ReadAllText(colours)));
    }

    /// <summary>The path of a SCANsat file: the usual folder first, then a search of the whole game data folder; null when the file is not there.</summary>
    private static string? Find(string gameData, string file)
    {
        var usual = Path.Combine(gameData, "SCANsat", "Resources", file);
        if (File.Exists(usual))
            return usual;
        try
        {
            return Directory.EnumerateFiles(gameData, file, SearchOption.AllDirectories).FirstOrDefault();
        }
        catch (IOException)
        {
            return null;
        }
    }
}

/// <summary>
/// One picture of a map (plan 1443): the whole body at the base resolution, or a region redrawn at its own resolution (the zoomed hi-def picture). It makes the pixels on a worker thread only when what it shows
/// changed (body, layer, resource, coverage, palette, region) and uploads the texture only then; a window asks it every half second, never per frame.
/// </summary>
public sealed class ScanMapPicture
{
    /// <summary>The inputs of one picture (body, layer, resource, coverage signature, store, palette, whether a style is in force, region and size); two equal keys are the same picture.</summary>
    private readonly record struct Key(string Body, ScanMapLayer Layer, string? Resource, long Signature, object Store, ScanPaletteChoice Choice, bool Styled, ScanMapRegion? Region, int Width, int Height);

    /// <summary>The worker task making the picture's pixels, null when none is running.</summary>
    private Task<byte[]>? _render;
    /// <summary>The inputs of the picture being made.</summary>
    private Key _rendering;
    /// <summary>The inputs of the picture on the texture, null before the first one.</summary>
    private Key? _drawn;
    /// <summary>The texture the picture is uploaded into, reused while its size holds.</summary>
    private ImageTexture? _texture;

    /// <summary>The texture, once a picture has been made.</summary>
    public ImageTexture? Texture => _texture;

    /// <summary>The region the picture shows (null: the whole body).</summary>
    public ScanMapRegion? Region => _drawn?.Region;

    /// <summary>Texture uploads so far (the harness reads it).</summary>
    public int RebuildCount { get; private set; }

    /// <summary>Milliseconds the last picture took on its worker thread.</summary>
    public double LastRenderMs { get; private set; }

    /// <summary>True while a picture is being made on a worker thread.</summary>
    public bool Busy => _render is not null;

    /// <summary>Forgets the picture (the body or the layer changed what it would show).</summary>
    public void Clear()
    {
        _drawn = null;
        _rendering = default;
    }

    /// <summary>
    /// Takes in a finished picture and starts the next one when what is wanted differs from what was drawn. Returns true when a new texture was uploaded.
    /// <paramref name="region"/> null draws the whole body from <paramref name="ground"/> at its resolution; otherwise the region is sampled afresh at <paramref name="width"/> by <paramref name="height"/>.
    /// </summary>
    public bool Poll(ScanMapBase ground, ScanMapSources sources, ScanCoverageStore store, string body, ScanMapLayer layer, string? resource, ScanMapStyle? style, ScanPaletteChoice choice, ScanMapRegion? region, int width, int height)
    {
        var uploaded = false;
        if (_render is { IsCompleted: true } finished)
        {
            _render = null;
            if (finished.IsCompletedSuccessfully)
            {
                var w = _rendering.Region is null ? ScanMapBase.Width : _rendering.Width;
                var h = _rendering.Region is null ? ScanMapBase.Height : _rendering.Height;
                var image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, finished.Result);
                if (_texture is null || _texture.GetWidth() != w || _texture.GetHeight() != h)
                    _texture = ImageTexture.CreateFromImage(image);
                else
                    _texture.Update(image);
                RebuildCount++;
                _drawn = _rendering;
                uploaded = true;
            }
        }
        var wanted = new Key(body, layer, resource, ScanMapCoverage.Signature(store, body), store, choice, style is not null, region, width, height);
        if (_render is null && (_drawn is not { } d || d != wanted))
        {
            var snapshot = ScanMapCoverage.Snapshot(store, body);
            _rendering = wanted;
            _render = Task.Run(() =>
            {
                var clock = Stopwatch.StartNew();
                var pixels = region is { } r ? ScanMapDetail.DrawRegion(sources, ground, layer, resource, snapshot, style, r, width, height) : ScanMapRenderer.Draw(ground, layer, resource, snapshot, 255, style);
                LastRenderMs = clock.Elapsed.TotalMilliseconds;
                return pixels;
            });
        }
        return uploaded;
    }
}
