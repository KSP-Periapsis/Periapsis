// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Name-indexed catalogue of Texture2D objects from Unity SerializedFile scene assets
/// (docs/14 §7). Scans the candidate .assets files under KSP_x64_Data/ and provides
/// lookup by texture name, returning metadata and raw pixel bytes.
///
/// The three known body-texture files are sharedassets0.assets, sharedassets2.assets,
/// and sharedassets9.assets (docs/03-texture-pipeline.md, docs/14-planetary-scene-data.md). This catalogue scans all .assets
/// files in the directory by default, so it also picks up textures from other files
/// if the candidate list changes.
/// </summary>
public sealed class BodyTextureCatalog
{
    private readonly Dictionary<string, List<TextureEntry>> _byName = new(StringComparer.Ordinal);
    private readonly List<TextureEntry> _all = new();

    /// <summary>
    /// Build a catalogue from all .assets files in a KSP_x64_Data directory.
    /// </summary>
    public static BodyTextureCatalog Build(string kspDataDirectory)
    {
        Guard.ThrowIfNullOrEmpty(kspDataDirectory);
        if (!Directory.Exists(kspDataDirectory))
            throw new DirectoryNotFoundException($"KSP_x64_Data directory not found: {kspDataDirectory}");

        var catalog = new BodyTextureCatalog();

        // Scan all .assets files (not .resS/.resource — those are stream payloads).
        foreach (var file in Directory.GetFiles(kspDataDirectory, "*.assets"))
        {
            catalog.ScanFile(file);
        }

        return catalog;
    }

    /// <summary>
    /// Build a catalogue from specific .assets file paths.
    /// </summary>
    public static BodyTextureCatalog BuildFromFiles(IEnumerable<string> assetsFilePaths)
    {
        Guard.ThrowIfNull(assetsFilePaths);
        var catalog = new BodyTextureCatalog();
        foreach (var file in assetsFilePaths)
            catalog.ScanFile(file);
        return catalog;
    }

    private void ScanFile(string assetsPath)
    {
        // Plan 461: the file is opened, not read whole: the install's sharedassets9 is 526 MB and sharedassets0 201 MB, every entry kept the whole array of its file for the pixel reads (about
        // 730 MB of the managed heap for the life of the catalogue), and only the Texture2D objects (and, for an inline texture, their own bytes) are needed.
        SerializedFile sf;
        try
        {
            sf = SerializedFile.Open(assetsPath);
        }
        catch (Exception)
        {
            return;
        }

        using var opened = sf;
        string directory = Path.GetDirectoryName(assetsPath)!;
        string fileName = Path.GetFileName(assetsPath);

        foreach (var (obj, _) in sf.EnumerateByClassId(28)) // 28 = Texture2D
        {
            long objStart = sf.GetObjectOffset(obj);
            long objEnd = objStart + obj.ByteSize;

            SceneTexture2D tex;
            try
            {
                var objectBytes = sf.ReadObjectBytes(obj);
                tex = SceneTexture2D.Parse(objectBytes, 0, objectBytes.Length);
            }
            catch
            {
                continue; // skip unparseable textures
            }

            if (string.IsNullOrEmpty(tex.Name))
                continue;

            var entry = new TextureEntry
            {
                Name = tex.Name,
                Width = tex.Width,
                Height = tex.Height,
                TextureFormat = tex.TextureFormat,
                MipCount = tex.MipCount,
                IsStreamed = tex.IsStreamed,
                SourceFile = fileName,
                SourceDirectory = directory,
                ObjectEntry = obj,
                Texture = tex,
                SourcePath = assetsPath,
                AbsoluteObjStart = objStart,
                AbsoluteObjEnd = objEnd,
            };

            _all.Add(entry);

            if (!_byName.TryGetValue(tex.Name, out var list))
            {
                list = new List<TextureEntry>();
                _byName[tex.Name] = list;
            }
            list.Add(entry);
        }
    }

    /// <summary>Total number of Texture2D objects indexed.</summary>
    public int Count => _all.Count;

    /// <summary>All indexed texture names (distinct).</summary>
    public IEnumerable<string> Names => _byName.Keys;

    /// <summary>
    /// Look up textures by exact name. Returns all matches (may exist in multiple .assets files).
    /// </summary>
    public IReadOnlyList<TextureEntry> FindByName(string name)
    {
        Guard.ThrowIfNullOrEmpty(name);
        return _byName.TryGetValue(name, out var list) ? list : Array.Empty<TextureEntry>();
    }

    /// <summary>
    /// Look up the first texture matching a name, or null if not found.
    /// </summary>
    public TextureEntry? FindFirst(string name)
    {
        Guard.ThrowIfNullOrEmpty(name);
        return _byName.TryGetValue(name, out var list) && list.Count > 0 ? list[0] : null;
    }

    /// <summary>
    /// Look up the first texture matching a name within a specific source file (e.g.
    /// <c>sharedassets6.assets</c>). Returns null if not found in that file. Used to disambiguate
    /// category glyphs that exist in multiple .assets files — the staging atlas requires them
    /// from <c>sharedassets6.assets</c> only (plan 052 §B).
    /// </summary>
    public TextureEntry? FindFirstInFile(string name, string sourceFile)
    {
        Guard.ThrowIfNullOrEmpty(name);
        Guard.ThrowIfNullOrEmpty(sourceFile);
        if (!_byName.TryGetValue(name, out var list))
            return null;
        foreach (var entry in list)
        {
            if (string.Equals(entry.SourceFile, sourceFile, StringComparison.Ordinal))
                return entry;
        }
        return null;
    }

    /// <summary>
    /// Find textures whose name contains the given substring (case-insensitive).
    /// Useful for discovering body texture naming patterns.
    /// </summary>
    public IEnumerable<TextureEntry> FindContaining(string substring)
    {
        Guard.ThrowIfNullOrEmpty(substring);
        foreach (var kv in _byName)
        {
            if (kv.Key.Contains(substring, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var entry in kv.Value)
                    yield return entry;
            }
        }
    }

    /// <summary>
    /// Read the raw pixel/block bytes for a texture entry.
    /// </summary>
    public byte[]? ReadPixelBytes(TextureEntry entry)
    {
        Guard.ThrowIfNull(entry);
        // A streamed texture's pixels are in its .resS file; an inline one's are inside its own object, read from the file now (the catalogue keeps no file in memory).
        byte[] objectBytes = Array.Empty<byte>();
        if (!entry.Texture.IsStreamed)
        {
            try
            {
                var length = (int)(entry.AbsoluteObjEnd - entry.AbsoluteObjStart);
                objectBytes = new byte[length];
                using var stream = new FileStream(entry.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                stream.Position = entry.AbsoluteObjStart;
                var total = 0;
                while (total < length)
                {
                    var read = stream.Read(objectBytes, total, length - total);
                    if (read == 0)
                        return null;
                    total += read;
                }
            }
            catch (IOException)
            {
                return null;
            }
        }
        return SceneTextureStream.ReadPixelBytes(
            entry.SourceDirectory,
            objectBytes,
            0,
            objectBytes.Length,
            entry.Texture);
    }

    /// <summary>
    /// Read pixel bytes and decode to RGBA32 if the format requires software decompression.
    /// For DXT1/DXT5, returns the raw block data (Unity can consume it directly via LoadRawTextureData).
    /// For BC4, decodes to RGBA32.
    /// For RGBA32/RGB24/etc., returns the raw pixel data as-is.
    /// </summary>
    public DecodedTexture? ReadDecoded(TextureEntry entry)
    {
        Guard.ThrowIfNull(entry);

        var rawBytes = ReadPixelBytes(entry);
        if (rawBytes == null)
            return null;

        // BC4 and BC7 need software decode to RGBA32
        if (entry.TextureFormat == UnityTextureFormat.BC4)
        {
            var rgba = BlockDecoders.DecodeBC4(rawBytes, entry.Width, entry.Height);
            // Decoded BC4 is always base level only (no mips)
            return new DecodedTexture(rgba, entry.Width, entry.Height, DecodedFormat.RGBA32, entry.TextureFormat, mipCount: 1);
        }

        if (entry.TextureFormat == UnityTextureFormat.BC7)
        {
            var rgba = BlockDecoders.DecodeBC7(rawBytes, entry.Width, entry.Height);
            // Decoded BC7 is always base level only (no mips)
            return new DecodedTexture(rgba, entry.Width, entry.Height, DecodedFormat.RGBA32, entry.TextureFormat, mipCount: 1);
        }

        // All other formats: pass through raw bytes, let the Unity layer handle them
        // For RawBlockData, mipCount comes from payload size inference in BodyTextureLoader.CreateUnityTexture
        return new DecodedTexture(rawBytes, entry.Width, entry.Height, DecodedFormat.RawBlockData, entry.TextureFormat, mipCount: entry.MipCount);
    }
}

/// <summary>Metadata for a single Texture2D object found in a scene asset file.</summary>
public sealed class TextureEntry
{
    public string Name { get; init; } = "";
    public int Width { get; init; }
    public int Height { get; init; }
    public int TextureFormat { get; init; }
    public int MipCount { get; init; }
    public bool IsStreamed { get; init; }
    public string SourceFile { get; init; } = "";
    public string SourceDirectory { get; init; } = "";

    // Internal data needed for pixel extraction
    internal ObjectEntry ObjectEntry { get; init; } = null!;
    internal SceneTexture2D Texture { get; init; } = null!;
    internal string SourcePath { get; init; } = "";
    internal long AbsoluteObjStart { get; init; }
    internal long AbsoluteObjEnd { get; init; }

    public override string ToString() =>
        $"\"{Name}\" {Width}×{Height} {UnityTextureFormat.FormatName(TextureFormat)} ({SourceFile})";
}

/// <summary>Decoded texture data ready for upload to GPU.</summary>
public sealed class DecodedTexture
{
    public byte[] PixelData { get; }
    public int Width { get; }
    public int Height { get; }
    public DecodedFormat Format { get; }
    public int SourceFormat { get; }
    public int MipCount { get; }

    public DecodedTexture(byte[] pixelData, int width, int height, DecodedFormat format, int sourceFormat, int mipCount = 1)
    {
        PixelData = pixelData;
        Width = width;
        Height = height;
        Format = format;
        SourceFormat = sourceFormat;
        MipCount = mipCount;
    }
}

/// <summary>How pixel data is encoded in <see cref="DecodedTexture.PixelData"/>.</summary>
public enum DecodedFormat
{
    /// <summary>Raw block-compressed or uncompressed data — pass directly to Unity's LoadRawTextureData.</summary>
    RawBlockData = 0,
    /// <summary>Software-decoded RGBA32 (4 bytes per pixel).</summary>
    RGBA32 = 1,
}
