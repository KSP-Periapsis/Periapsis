// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Periapsis.Data.Geometry;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 501: the baked ground of the home terrain's mid and far chunks. A chunk of a quadtree level up to <see cref="MaxBakedLevel"/> that is drawn gets its ground colour
/// (<see cref="TerrainGroundBake"/>) computed on a background thread into a <see cref="TextureSize"/> squared texture with a mip chain, and the terrain shader reads that instead of running the
/// per-pixel ground block (the coarse noise octaves, the biome dressing, the shoreline sand, the colour tint). The textures are the layers of one <see cref="Texture2DArrayRD"/> of fixed size
/// (<see cref="LayerCapacity"/> layers, so the memory is bounded and the terrain keeps its one shared material); a chunk's layer index is its instance uniform. A chunk the pool has no layer
/// for, and a chunk not baked yet, draws with the full shader as before. A hidden chunk keeps its layer until a drawn chunk needs one (the oldest hidden one gives it up).
/// </summary>
public sealed class TerrainBakeSystem
{
    /// <summary>Texels a side of one chunk's ground texture (a power of two).</summary>
    public const int TextureSize = 256;

    /// <summary>
    /// The deepest quadtree level baked. Every level is: what the texture holds is smooth (noise cells of 128 m and up, the blurred biome images, the shore's ramp over several metres, the colour map's
    /// blurred copies), so a 256 texel chunk texture, however fine the chunk (0.9 m a texel at the deepest level), is not coarser than what it replaces. What is sharp stays per pixel: the fine noise octaves
    /// (cells of 64 m down to 8 m) and the detail textures.
    /// </summary>
    public const int MaxBakedLevel = TerrainNodes.MaxLevel;

    /// <summary>
    /// Layers of the texture array: 64 MiB with the snow array's 16 MiB (plan 1526: 192 layers, up from 160, so the 166 chunks of the badlands view at 300 m and the 177 of the moon's all bake), fixed (the renderer reports 72 MiB more video texture memory with it; on the integrated GPU the process working set grows by several hundred MiB, the driver's padding of array layers). The hub draws 213 chunks on the home body and bakes the ones without a shore in them (plan 1516: snowy chunks too, with a 128 x 128 snow texture on the same layer, 13 MiB more); a view over open inland ground
    /// can bake most of 213. A chunk with no layer to take draws with the full shader (the deepest levels are baked first).
    /// </summary>
    public const int LayerCapacity = 192;

    /// <summary>One chunk's bake state; owned by the terrain's chunk handle.</summary>
    public sealed class Slot
    {
        internal int Layer = -1;
        internal int Version = -1;
        internal bool Queued;
        internal bool Released;
        internal bool Shown;
        /// <summary>Plan 1516: the chunk has snow in it: its layer also holds the snow texture (the full-snow ground), and the shader mixes by the per-pixel snow cover.</summary>
        internal bool Snowy;
        /// <summary>Plan 1524: the bake of the inputs of this version refused the chunk (it has snow in it on a body whose bake cannot hold the snow cover): it keeps the full shader until the inputs change.</summary>
        internal int RejectedVersion = -1;
        internal int Level;
        internal TerrainGroundBake.ChunkAttributes? Attributes;
        internal MeshInstance3D? Node;
        internal LinkedListNode<Slot>? HiddenEntry;

        /// <summary>True when the chunk draws from a baked layer made with the inputs now in force.</summary>
        public bool IsBaked(TerrainBakeSystem system) => Layer >= 0 && Version == system._version;
    }

    private readonly record struct Result(Slot Slot, TerrainGroundBake.BakeResult? Data, int Version, double Milliseconds);

    /// <summary>Plan 1524: bakes one chunk (attributes, the preset's lod bias, the biome switch) on a worker, or null when the chunk keeps the full shader.</summary>
    public delegate TerrainGroundBake.BakeResult? ChunkBaker(TerrainGroundBake.ChunkAttributes attributes, float lodBias, bool biomeOn);

    private readonly ShaderMaterial _full;
    private readonly ShaderMaterial _baked;
    private readonly Dictionary<string, Variant> _synced = new();
    private readonly Dictionary<int, Slot> _owners = new();
    private bool _enabled = true;
    private readonly ChunkBaker _bake;
    private readonly bool _airless;
    private readonly Action<string> _log;
    private readonly RenderingDevice _rd;
    private readonly Rid _rdTexture;
    private readonly Rid _rdSnowTexture;
    private readonly Texture2DArrayRD _array = new();
    private readonly Texture2DArrayRD _snowArray = new();
    private readonly Stack<int> _free = new();
    private readonly LinkedList<Slot> _hidden = new();
    private readonly List<Slot> _queue = new();
    private readonly ConcurrentQueue<Result> _results = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly Thread[] _workers;
    private volatile bool _stop;
    private int _inFlight;
    private float _lodBias = 1.5f;
    private bool _biomeOn = true;
    private volatile int _version;
    private int _layersInUse;
    private int _pumpFrames;

    /// <summary>The ground bakes finished, their total worker milliseconds and the longest one.</summary>
    public int BakedTotal { get; private set; }
    public double BakeMillisecondsTotal { get; private set; }
    public double BakeMillisecondsMax { get; private set; }
    public double UploadMillisecondsTotal { get; private set; }
    public int DroppedForLayers { get; private set; }
    /// <summary>Plan 1516: the ground bakes finished of a chunk with snow in it (they used to be rejected and draw with the full shader).</summary>
    public int SnowyBaked { get; private set; }
    public int Stolen { get; private set; }
    /// <summary>Plan 1524: the bakes the baker refused (a chunk with snow on a map-based body): those chunks draw with the full shader.</summary>
    public int RejectedChunks { get; private set; }

    public int LayersInUse => _layersInUse;

    /// <summary>Bytes of the texture array (all layers, with mips): what the bake holds in video memory, fixed.</summary>
    public static long ArrayBytes => (long)LayerCapacity * (TerrainGroundBake.ByteCount(TextureSize) + TerrainGroundBake.ByteCount(TerrainGroundBake.SnowSize));

    /// <summary>Bytes of one chunk's texture with its mips.</summary>
    public static int LayerBytes => TerrainGroundBake.ByteCount(TextureSize) + TerrainGroundBake.ByteCount(TerrainGroundBake.SnowSize);

    /// <summary>True when nothing is queued, being baked or waiting to be uploaded.</summary>
    public bool IsIdle
    {
        get
        {
            lock (_queue)
                return _queue.Count == 0 && Volatile.Read(ref _inFlight) == 0 && _results.IsEmpty;
        }
    }

    public int PendingCount
    {
        get
        {
            lock (_queue)
                return _queue.Count + Volatile.Read(ref _inFlight) + _results.Count;
        }
    }

    /// <summary>True when this renderer can hold the bake's texture array (a RenderingDevice exists: not the compatibility renderer).</summary>
    public static bool IsSupported => RenderingServer.GetRenderingDevice() is not null;

    /// <param name="material">The terrain's full material: the baked variant's material is made from it and follows its values.</param>
    /// <param name="bake">What the workers bake a chunk with (the home body's ground, or plan 1524's ground of another body).</param>
    /// <param name="airless">Plan 1524: the bake is of a body whose colour map is the base (<see cref="TerrainGroundBake.BakeAirlessChunk"/>): its second texture holds the craters, no chunk has a shore, no chunk is snowy.</param>
    public TerrainBakeSystem(ShaderMaterial material, ChunkBaker bake, bool airless, float lodBias, bool biomeOn, Action<string> log)
    {
        _full = material;
        _bake = bake;
        _airless = airless;
        _log = log;
        _lodBias = lodBias;
        _biomeOn = biomeOn;
        var clock = Stopwatch.StartNew();
        // The array is made on the rendering device with no initial data: an ImageTextureLayered made from 192 images left the process with 450 MB more working set than the 64 MiB it holds (the
        // staging copies of every layer), and the layers here are written one by one as they are baked. The texels are the sRGB-coded colour the shader decodes itself.
        _rd = RenderingServer.GetRenderingDevice() ?? throw new InvalidOperationException("the terrain ground bake needs a RenderingDevice");
        // Plan 1669: the arrays a freed terrain left are taken over (their layers are written before any chunk draws from them), not allocated again: a fresh 80 MiB set took 349 ms in one frame.
        var pooled = TakePooledArrays(_rd);
        if (pooled is { } reuse)
        {
            _rdTexture = reuse.Ground;
            _rdSnowTexture = reuse.Snow;
        }
        else
        {
            (_rdTexture, _rdSnowTexture) = CreateArrays(_rd);
        }
        _array.TextureRdRid = _rdTexture;
        _snowArray.TextureRdRid = _rdSnowTexture;
        for (var i = LayerCapacity - 1; i >= 0; i--)
            _free.Push(i);
        var arraysMs = clock.Elapsed.TotalMilliseconds;
        using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("terrain.bake-material"))
            _baked = TerrainShader.CreateBakedMaterial(material, _array, TextureSize, _snowArray, TerrainGroundBake.SnowSize, airless);
        _log($"[Periapsis.Godot] terrain ground bake: arrays {arraysMs:F0} ms{(pooled is null ? "" : " (reused)")}, baked material {clock.Elapsed.TotalMilliseconds - arraysMs:F0} ms");
        _log($"[Periapsis.Godot] terrain ground bake{(airless ? " (map-based body)" : "")}: {LayerCapacity} layers of {TextureSize} x {TextureSize} and {TerrainGroundBake.SnowSize} x {TerrainGroundBake.SnowSize} for {(airless ? "craters" : "snow")} ({ArrayBytes / 1048576.0:F1} MiB, {LayerBytes / 1024.0:F0} KiB a chunk), made in {clock.Elapsed.TotalMilliseconds:F0} ms");
        var count = Math.Clamp(System.Environment.ProcessorCount / 4, 1, 3);
        _workers = new Thread[count];
        for (var i = 0; i < count; i++)
        {
            _workers[i] = new Thread(Work) { IsBackground = true, Name = "TerrainGroundBake" + i, Priority = ThreadPriority.BelowNormal };
            _workers[i].Start();
        }
    }

    /// <summary>Plan 1669: one set of arrays a disposed bake system left (the next terrain takes it), or none. Only the main thread touches it.</summary>
    private static (RenderingDevice Device, Rid Ground, Rid Snow)? _pool;

    /// <summary>Arrays parked by the pool (the harness and tests read it).</summary>
    public static bool HasPooledArrays => _pool is not null;

    private static (Rid Ground, Rid Snow)? TakePooledArrays(RenderingDevice rd)
    {
        if (_pool is not { } p || p.Device != rd)
            return null;
        _pool = null;
        return (p.Ground, p.Snow);
    }

    private static (Rid Ground, Rid Snow) CreateArrays(RenderingDevice rd)
    {
        var format = new RDTextureFormat
        {
            Format = RenderingDevice.DataFormat.R8G8B8A8Unorm,
            TextureType = RenderingDevice.TextureType.Type2DArray,
            Width = TextureSize,
            Height = TextureSize,
            Depth = 1,
            ArrayLayers = (uint)LayerCapacity,
            Mipmaps = (uint)Math.Log2(TextureSize) + 1,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanUpdateBit,
        };
        var ground = rd.TextureCreate(format, new RDTextureView());
        // Plan 1516: the snow texture of a snowy chunk, the same layer index in a second array of a quarter of the texels (13 MiB beside the ground array's 53).
        var snowFormat = new RDTextureFormat
        {
            Format = RenderingDevice.DataFormat.R8G8B8A8Unorm,
            TextureType = RenderingDevice.TextureType.Type2DArray,
            Width = TerrainGroundBake.SnowSize,
            Height = TerrainGroundBake.SnowSize,
            Depth = 1,
            ArrayLayers = (uint)LayerCapacity,
            Mipmaps = (uint)Math.Log2(TerrainGroundBake.SnowSize) + 1,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanUpdateBit,
        };
        return (ground, rd.TextureCreate(snowFormat, new RDTextureView()));
    }

    public int Version => _version;

    /// <summary>The preset's octave retirement bias and the biome dressing switch: a change invalidates every layer (they are re-baked, the old ones showing meanwhile).</summary>
    public bool SetInputs(float lodBias, bool biomeOn)
    {
        if (Math.Abs(lodBias - _lodBias) < 1e-6f && biomeOn == _biomeOn)
            return false;
        _lodBias = lodBias;
        _biomeOn = biomeOn;
        _version++;
        return true;
    }

    /// <summary>
    /// A chunk of this level or shallower that has a shore in it keeps the full shader: the shoreline sand is a band of 4 to 8 m of height, tens of metres wide on a slope, and a texel of such a
    /// chunk (30 m at level 7, 117 m at level 5) is wider than the band, so the baked sand line would be softer than the live one. From level 8 on the texel (14 m and less) is narrower than a band.
    /// </summary>
    public const int ShoreFullShaderLevel = 9;

    /// <summary>The height above which the sand band can no longer reach (the band's widest end, 8 m times the width noise's most, plus its wobble: <see cref="TerrainShadingRules.ShoreSandEndMetres"/>).</summary>
    public const double ShoreBandTopMetres = 34.0;

    /// <summary>Makes a slot for a chunk with its grid attributes, or null when the chunk keeps the full shader.</summary>
    public Slot? CreateSlot(int level, double minElevationMetres, double maxElevationMetres, MeshInstance3D node, TerrainGroundBake.ChunkAttributes attributes)
    {
        if (level > MaxBakedLevel)
            return null;
        if (!_airless && level <= ShoreFullShaderLevel && minElevationMetres < ShoreBandTopMetres && maxElevationMetres > 0.0)
            return null;
        return new Slot { Level = level, Node = node, Attributes = attributes };
    }

    /// <summary>Asks for the slot's ground to be baked (idempotent), when it is drawn and has no current layer.</summary>
    public void Request(Slot slot)
    {
        if (slot.Released || slot.Queued || !slot.Shown || slot.Attributes is null || (slot.Layer >= 0 && slot.Version == _version) || slot.RejectedVersion == _version)
            return;
        slot.Queued = true;
        lock (_queue)
            _queue.Add(slot);
        _signal.Release();
    }

    public void OnShow(Slot slot)
    {
        slot.Shown = true;
        if (slot.HiddenEntry is not null)
        {
            _hidden.Remove(slot.HiddenEntry);
            slot.HiddenEntry = null;
        }
        Request(slot);
    }

    public void OnHide(Slot slot)
    {
        slot.Shown = false;
        if (slot.Layer >= 0 && slot.HiddenEntry is null)
            slot.HiddenEntry = _hidden.AddLast(slot);
    }

    /// <summary>The chunk is gone (evicted from the cache): its layer is free again.</summary>
    public void Release(Slot slot)
    {
        slot.Released = true;
        slot.Attributes = null;
        if (slot.HiddenEntry is not null)
        {
            _hidden.Remove(slot.HiddenEntry);
            slot.HiddenEntry = null;
        }
        if (slot.Layer >= 0)
        {
            _owners.Remove(slot.Layer);
            _free.Push(slot.Layer);
            _layersInUse--;
            slot.Layer = -1;
        }
    }

    /// <summary>The material a chunk draws with now: the baked variant's when it holds a layer (and baking is switched on), else the full one.</summary>
    public ShaderMaterial MaterialFor(Slot? slot) => _enabled && slot is { Layer: >= 0 } ? _baked : _full;

    /// <summary>Harness: baked chunks draw with the baked variant (true) or all with the full material (false); the layers stay.</summary>
    public void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        foreach (var slot in _owners.Values)
            Apply(slot);
    }

    private void Apply(Slot slot)
    {
        if (slot.Node is not { } node || !GodotObject.IsInstanceValid(node))
            return;
        if (slot.Layer >= 0)
        {
            node.SetInstanceShaderParameter("bake_layer", slot.Layer);
            if (!_airless)
                node.SetInstanceShaderParameter("bake_snow", slot.Snowy ? 1.0f : 0.0f);
        }
        node.MaterialOverride = MaterialFor(slot);
    }

    /// <summary>Copies the full material's values onto the baked one (call every few frames, and after the code sets the full material).</summary>
    public void Sync() => TerrainShader.SyncBaked(_full, _baked, _synced);

    private int AcquireLayer()
    {
        if (_free.Count > 0)
        {
            _layersInUse++;
            return _free.Pop();
        }
        if (_hidden.First is { } oldest)
        {
            var victim = oldest.Value;
            _hidden.RemoveFirst();
            victim.HiddenEntry = null;
            var layer = victim.Layer;
            victim.Layer = -1;
            victim.Version = -1;
            _owners.Remove(layer);
            Apply(victim);
            Stolen++;
            return layer;
        }
        return -1;
    }

    /// <summary>Main thread, once a frame: uploads up to <paramref name="maxUploads"/> finished bakes into their layers.</summary>
    public void Pump(int maxUploads = 3)
    {
        var clock = Stopwatch.StartNew();
        var done = 0;
        if (++_pumpFrames % 4 == 0 || !_results.IsEmpty)
            Sync();
        while (done < maxUploads && _results.TryDequeue(out var result))
        {
            if (Take(result))
                done++;
        }
        UploadMillisecondsTotal += clock.Elapsed.TotalMilliseconds;
    }

    /// <summary>One finished bake: into its layer, or dropped. True when a layer was written.</summary>
    private bool Take(Result result)
    {
        var slot = result.Slot;
        slot.Queued = false;
        if (slot.Released || slot.Node is null || !GodotObject.IsInstanceValid(slot.Node))
            return false;
        if (result.Version != _version)
        {
            // The inputs changed while this was baking: its layer (if it has one) keeps the older picture until the new bake lands.
            Request(slot);
            return false;
        }
        if (result.Data is not { } data)
        {
            slot.RejectedVersion = result.Version;
            RejectedChunks++;
            return false;
        }
        var layer = slot.Layer;
        if (layer < 0)
        {
            layer = AcquireLayer();
            if (layer < 0)
            {
                DroppedForLayers++;
                return false;
            }
            slot.Layer = layer;
            if (!slot.Shown)
                slot.HiddenEntry = _hidden.AddLast(slot);
        }
        _rd.TextureUpdate(_rdTexture, (uint)layer, data.Ground);
        if (data.Snow is { } second)
        {
            _rd.TextureUpdate(_rdSnowTexture, (uint)layer, second);
            if (!_airless)
                SnowyBaked++;
        }
        slot.Snowy = !_airless && data.Snow is not null;
        slot.Version = result.Version;
        _owners[layer] = slot;
        Apply(slot);
        BakedTotal++;
        BakeMillisecondsTotal += result.Milliseconds;
        BakeMillisecondsMax = Math.Max(BakeMillisecondsMax, result.Milliseconds);
        return true;
    }

    private Slot? Next()
    {
        lock (_queue)
        {
            // The deepest level first (the nearest chunks), the oldest request among equals; a chunk that is no longer drawn waits for its next show.
            var best = -1;
            for (var i = 0; i < _queue.Count; i++)
            {
                var s = _queue[i];
                if (s.Released || !s.Shown)
                {
                    s.Queued = false;
                    _queue.RemoveAt(i--);
                    continue;
                }
                if (best < 0 || s.Level > _queue[best].Level)
                    best = i;
            }
            if (best < 0)
                return null;
            var slot = _queue[best];
            _queue.RemoveAt(best);
            Interlocked.Increment(ref _inFlight);
            return slot;
        }
    }

    private void Work()
    {
        while (!_stop)
        {
            _signal.Wait();
            if (_stop)
                return;
            var slot = Next();
            if (slot is null)
                continue;
            try
            {
                var attributes = slot.Attributes;
                if (attributes is null)
                {
                    slot.Queued = false;
                    continue;
                }
                var version = _version;
                var lod = _lodBias;
                var biome = _biomeOn;
                var clock = Stopwatch.StartNew();
                var bytes = _bake(attributes, lod, biome);
                _results.Enqueue(new Result(slot, bytes, version, clock.Elapsed.TotalMilliseconds));
            }
            catch (Exception e)
            {
                slot.Queued = false;
                _log($"[Periapsis.Godot] terrain ground bake failed: {e.Message}");
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }
    }

    /// <summary>Stops the workers and frees the texture array and the baked material (the terrain it belonged to is gone; its chunks must have been freed first).</summary>
    public void Dispose()
    {
        Stop();
        _baked.Dispose();
        _array.Dispose();
        _snowArray.Dispose();
        // Plan 1669: one set is kept for the next terrain (80 MiB of video memory held after the first terrain is freed, against a long allocation stall in a descent's frame).
        if (_pool is null)
        {
            _pool = (_rd, _rdTexture, _rdSnowTexture);
            return;
        }
        _rd.FreeRid(_rdTexture);
        _rd.FreeRid(_rdSnowTexture);
    }

    /// <summary>Stops the workers and waits for the bake they are on (they only compute; the wait keeps a bake from outliving the terrain it belongs to).</summary>
    public void Stop()
    {
        _stop = true;
        _signal.Release(_workers.Length);
        foreach (var worker in _workers)
            worker.Join(TimeSpan.FromSeconds(15));
    }
}
