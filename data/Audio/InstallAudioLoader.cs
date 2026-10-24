// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;

namespace Periapsis.Data.Audio;

/// <summary>How a clip reference resolved (<see cref="InstallAudioLoader.Load"/>).</summary>
public enum AudioLoadStatus
{
    /// <summary>The clip was decoded.</summary>
    Loaded,
    /// <summary>No loose file and no embedded clip of that name.</summary>
    NotFound,
    /// <summary>The clip exists but is Vorbis in an FSB5 bank (docs/08 section 2.2.7) or a loose <c>.ogg</c>: this build cannot decode it and no stand-in applies.</summary>
    UndecodableCodec,
    /// <summary>The file was found and failed to decode.</summary>
    Failed,
}

/// <summary>The outcome of one clip load. <see cref="Source"/> names what was actually read (never a path outside the install).</summary>
public sealed record AudioLoadResult(AudioLoadStatus Status, PcmAudio? Audio, string Source, string Detail)
{
    public bool IsLoaded => Status == AudioLoadStatus.Loaded;
}

/// <summary>
/// Loads the install's audio at runtime (plan 315; AGENTS.md: game content is never redistributed, so nothing here writes a clip to disk). Two homes
/// (docs/29 section 3.2): a <c>GameData</c>-relative path (<c>Squad/Sounds/sound_rocket_mini</c>, with or without <c>.wav</c>) is a loose WAVE; a bare name
/// (<c>sound_rocket_hard</c>) is an embedded clip in an FSB5 bank. A bare name whose bank is PCM16 decodes directly; one whose bank is Vorbis decodes through <see cref="FsbVorbis"/> (plan 399, docs/08
/// section 2.2.9); a loose <c>.ogg</c> decodes through the same Ogg reader. A clip that cannot be decoded reports <see cref="AudioLoadStatus.UndecodableCodec"/>. Results are cached per reference; the cache is concurrent (plan 401: a worker decodes the clips a craft can play while the flight starts), so two threads that ask for the same clip at once may both decode it.
/// </summary>
public sealed class InstallAudioLoader
{
    private readonly string _gameData;
    private readonly string _dataDirectory;
    private readonly string _installRoot;
    private readonly Lazy<AudioClipIndex> _index;
    private readonly Lazy<SetupHeaderTable> _setups;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, AudioLoadResult> _cache = new(StringComparer.Ordinal);

    /// <param name="installRoot">The install folder (the one holding <c>GameData</c> and <c>KSP_x64_Data</c>).</param>
    public InstallAudioLoader(string installRoot)
    {
        Guard.ThrowIfNullOrEmpty(installRoot);
        _gameData = Path.Combine(installRoot, "GameData");
        _installRoot = installRoot;
        _dataDirectory = Path.Combine(installRoot, "KSP_x64_Data");
        _setups = new Lazy<SetupHeaderTable>(() =>
        {
            var player = Path.Combine(_installRoot, "UnityPlayer.dll");
            return File.Exists(player) ? SetupHeaderTable.Scan(File.ReadAllBytes(player)) : SetupHeaderTable.Scan(Array.Empty<byte>());
        });
        _index = new Lazy<AudioClipIndex>(() => AudioClipIndex.Build(_dataDirectory));
    }

    /// <summary>The embedded-clip index (built on first use).</summary>
    public AudioClipIndex Index => _index.Value;

    /// <summary>Loads a clip by the reference a part config gives (<c>clip = ...</c> or a legacy <c>sound_...</c> key name).</summary>
    public AudioLoadResult Load(string clipReference)
    {
        Guard.ThrowIfNullOrEmpty(clipReference);
        var key = clipReference.Trim();
        if (_cache.TryGetValue(key, out var cached))
            return cached;
        var result = LoadUncached(key);
        _cache[key] = result;
        return result;
    }

    private AudioLoadResult LoadUncached(string reference)
    {
        if (reference.Contains('/') || reference.Contains('\\'))
            return LoadLoose(reference);

        // A bare name: the embedded clip first.
        if (Index.TryGet(reference, out var entry) && entry is not null)
        {
            return LoadEmbedded(entry);
        }

        // Not embedded: a bare name can still be a loose file in a Sounds folder of a GameData folder (plan 625: the stock folders first, then every other folder in name order).
        foreach (var top in ConfigDatabase.TopFolders(_gameData).OrderBy(f => ModFolderReport.IsStockFolder(f) ? 0 : 1).ThenBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var fallback = LoadLoose(top + "/Sounds/" + reference);
            if (fallback.Status != AudioLoadStatus.NotFound)
                return fallback;
        }
        return new AudioLoadResult(AudioLoadStatus.NotFound, null, reference, "no embedded clip and no loose file of that name");
    }

    private AudioLoadResult LoadLoose(string reference)
    {
        var relative = reference.Replace('\\', '/');
        var candidates = new List<string> { relative };
        if (!relative.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) && !relative.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
            candidates.Add(relative + ".wav");
        foreach (var c in candidates)
        {
            var path = Path.Combine(_gameData, c.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
                continue;
            var source = "GameData/" + c;
            try
            {
                if (c.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
                    return new AudioLoadResult(AudioLoadStatus.Loaded, FsbVorbis.DecodeOgg(File.ReadAllBytes(path)), source, "loose Ogg Vorbis");
                return new AudioLoadResult(AudioLoadStatus.Loaded, WavDecoder.Decode(File.ReadAllBytes(path)), source, "loose WAVE");
            }
            catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or EndOfStreamException)
            {
                return new AudioLoadResult(AudioLoadStatus.Failed, null, source, e.Message);
            }
        }
        return new AudioLoadResult(AudioLoadStatus.NotFound, null, reference, "no such file under GameData");
    }

    private AudioLoadResult LoadEmbedded(AudioClipEntry entry)
    {
        var source = Path.GetFileName(entry.BlobPath) + ":" + entry.Name;
        try
        {
            byte[] bank;
            using (var fs = new FileStream(entry.BlobPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                fs.Position = entry.Offset;
                bank = new byte[entry.Size];
                var read = 0;
                while (read < bank.Length)
                {
                    var n = fs.Read(bank, read, bank.Length - read);
                    if (n == 0)
                        throw new InvalidDataException("blob ends inside the clip's bank");
                    read += n;
                }
            }
            var parsed = Fsb5Bank.Parse(bank);
            if (parsed.TryDecodePcm16(out var audio) && audio is not null)
                return new AudioLoadResult(AudioLoadStatus.Loaded, audio, source, "embedded FSB5 PCM16");
            if (parsed.Mode == (int)Fsb5Codec.Vorbis)
            {
                var vorbis = FsbVorbis.Decode(parsed, _setups.Value);
                return vorbis is null
                    ? new AudioLoadResult(AudioLoadStatus.UndecodableCodec, null, source, "FSB5 Vorbis: setup header not found in the player library or no blocksize fits")
                    : new AudioLoadResult(AudioLoadStatus.Loaded, vorbis, source, "embedded FSB5 Vorbis");
            }
            return new AudioLoadResult(AudioLoadStatus.UndecodableCodec, null, source, $"FSB5 mode {parsed.Mode}");
        }
        catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or EndOfStreamException)
        {
            return new AudioLoadResult(AudioLoadStatus.Failed, null, source, e.Message);
        }
    }
}
