// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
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
/// (<c>sound_rocket_hard</c>) is an embedded clip in an FSB5 bank. A bare name whose bank is PCM16 decodes; one whose bank is Vorbis cannot (docs/08 section
/// 2.2.7), so it resolves through <see cref="Standins"/>, a short project-chosen table, and otherwise reports <see cref="AudioLoadStatus.UndecodableCodec"/>
/// once and plays nothing. Results are cached per reference; the loader is not thread-safe.
/// </summary>
public sealed class InstallAudioLoader
{
    private readonly string _gameData;
    private readonly string _dataDirectory;
    private readonly Lazy<AudioClipIndex> _index;
    private readonly Dictionary<string, AudioLoadResult> _cache = new(StringComparer.Ordinal);

    /// <param name="installRoot">The install folder (the one holding <c>GameData</c> and <c>KSP_x64_Data</c>).</param>
    public InstallAudioLoader(string installRoot)
    {
        Guard.ThrowIfNullOrEmpty(installRoot);
        _gameData = Path.Combine(installRoot, "GameData");
        _dataDirectory = Path.Combine(installRoot, "KSP_x64_Data");
        _index = new Lazy<AudioClipIndex>(() => AudioClipIndex.Build(_dataDirectory));
    }

    /// <summary>
    /// Project-chosen stand-ins for embedded Vorbis clips this build cannot decode: the key is the bare clip name, the value a loose <c>GameData</c> path.
    /// Only the running rocket loop has one: the engine's loop is what a player hears most, and the install ships a loose rocket clip that the stock
    /// Mainsail's own <c>EFFECTS</c> node uses for the same job. Vents, the flameout bang, jets and the ion engine have none and stay silent. A project choice, not
    /// a claim about what the original plays (docs/29 section 8 question 5).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Standins = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["sound_rocket_hard"] = "Squad/Sounds/sound_rocket_mini",
        ["sound_rocket_spurts"] = "Squad/Sounds/sound_rocket_spurts",
    };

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
            if (!entry.IsPcm16)
            {
                if (Standins.TryGetValue(reference, out var standin))
                {
                    var loose = LoadLoose(standin);
                    return loose.IsLoaded ? loose with { Detail = $"stand-in for Vorbis clip {reference}" } : loose;
                }
                return new AudioLoadResult(AudioLoadStatus.UndecodableCodec, null, reference, "embedded Vorbis clip (docs/08 section 2.2.7)");
            }
            return LoadEmbedded(entry);
        }

        // Not embedded: a bare name can still be a loose file in Squad/Sounds.
        var fallback = LoadLoose("Squad/Sounds/" + reference);
        return fallback.Status == AudioLoadStatus.NotFound
            ? new AudioLoadResult(AudioLoadStatus.NotFound, null, reference, "no embedded clip and no loose file of that name")
            : fallback;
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
            if (c.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
                return new AudioLoadResult(AudioLoadStatus.UndecodableCodec, null, source, "loose Ogg is not decoded in this build");
            try
            {
                return new AudioLoadResult(AudioLoadStatus.Loaded, WavDecoder.Decode(File.ReadAllBytes(path)), source, "loose WAVE");
            }
            catch (Exception e) when (e is InvalidDataException or IOException)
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
            if (!parsed.TryDecodePcm16(out var audio) || audio is null)
                return new AudioLoadResult(AudioLoadStatus.UndecodableCodec, null, source, $"FSB5 mode {parsed.Mode}");
            return new AudioLoadResult(AudioLoadStatus.Loaded, audio, source, "embedded FSB5 PCM16");
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            return new AudioLoadResult(AudioLoadStatus.Failed, null, source, e.Message);
        }
    }
}
