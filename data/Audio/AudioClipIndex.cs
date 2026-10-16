// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Buffers.Binary;
using System.Text;
using Periapsis.Data.Scene;

namespace Periapsis.Data.Audio;

/// <summary>Where one embedded clip's FSB5 bank lies (docs/14 section 7.20.1: the <c>AudioClip</c> object's streamed-resource pointer).</summary>
public sealed record AudioClipEntry(string Name, string BlobPath, long Offset, long Size, int Channels, int SampleRate, double LengthSeconds, int CompressionFormat)
{
    /// <summary>True when the clip is stored as PCM16 (compression format 0); false for Vorbis (1) and anything else.</summary>
    public bool IsPcm16 => CompressionFormat == 0;
}

/// <summary>
/// The embedded clips of the install by name (plan 315): every <c>AudioClip</c> (class 83) in the player files that stream from a sibling <c>.resource</c>
/// blob (docs/08 section 2.2: 187 clips, six blobs). Only the six blob-owning files' metadata and their clip objects are read.
/// A name that occurs in two files (<c>sound_vent_large</c>, <c>sound_click_empty</c>) keeps the first by file name order.
/// </summary>
public sealed class AudioClipIndex
{
    private readonly Dictionary<string, AudioClipEntry> _byName;

    private AudioClipIndex(Dictionary<string, AudioClipEntry> byName) => _byName = byName;

    /// <summary>Every clip, by name.</summary>
    public IReadOnlyDictionary<string, AudioClipEntry> Clips => _byName;

    /// <summary>Looks a clip up by its object name.</summary>
    public bool TryGet(string name, out AudioClipEntry? entry) => _byName.TryGetValue(name, out entry);

    /// <summary>Builds the index over an install's <c>KSP_x64_Data</c> directory.</summary>
    public static AudioClipIndex Build(string dataDirectory)
    {
        Guard.ThrowIfNullOrEmpty(dataDirectory);
        var map = new Dictionary<string, AudioClipEntry>(StringComparer.Ordinal);
        var files = Directory.GetFiles(dataDirectory, "*.assets").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        foreach (var file in files)
        {
            // Only a file with a sibling .resource blob can own streamed clips.
            var blob = Path.ChangeExtension(file, ".resource");
            if (!File.Exists(blob))
                continue;
            using var sf = SerializedFile.Open(file);
            foreach (var (obj, _) in sf.EnumerateByClassId(83))
            {
                var entry = ReadClip(sf.ReadObjectBytes(obj), dataDirectory);
                if (entry is not null && !map.ContainsKey(entry.Name))
                    map[entry.Name] = entry;
            }
        }
        return new AudioClipIndex(map);
    }

    private static AudioClipEntry? ReadClip(byte[] b, string dataDirectory)
    {
        var pos = 0;
        var name = ReadString(b, ref pos);
        if (name is null || pos + 32 > b.Length)
            return null;
        var start = pos;
        var channels = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(start + 4, 4));
        var frequency = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(start + 8, 4));
        var length = BitConverter.ToSingle(b, start + 16);
        pos = start + 32;
        var source = ReadString(b, ref pos);
        if (string.IsNullOrEmpty(source) || pos + 20 > b.Length)
            return null;
        var offset = BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(pos, 8));
        var size = BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(pos + 8, 8));
        var format = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(pos + 16, 4));
        return new AudioClipEntry(name, Path.Combine(dataDirectory, source), offset, size, channels, frequency, length, format);
    }

    private static string? ReadString(byte[] b, ref int pos)
    {
        if (pos + 4 > b.Length)
            return null;
        var len = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(pos, 4));
        if (len < 0 || len > 1024 || pos + 4 + len > b.Length)
            return null;
        var s = Encoding.UTF8.GetString(b, pos + 4, len);
        pos += 4 + len;
        pos = (pos + 3) & ~3;
        return s;
    }
}
