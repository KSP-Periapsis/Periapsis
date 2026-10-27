// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Periapsis.Data.Audio;
using Periapsis.Data.Settings;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The hub's and the editor's music (plan 399). One looping non-positional player under the music volume (master times music, <see cref="SoundRules.Gain"/>). A track is
/// decoded from the install on a worker thread (a minute of Vorbis is a fraction of a second to a second of work, and a frame must not wait for it), then handed to the player
/// on the main thread; asking for another track meanwhile drops the first. A change of track fades the old one out and the new one in. Nothing is written to disk.
/// </summary>
public sealed partial class MusicPlayer : Node
{
    /// <summary>Seconds a track takes to fade in or out. Project choice.</summary>
    public const double FadeSeconds = 1.5;

    private readonly string _installRoot;
    private readonly SettingsService? _settings;
    private readonly Action<string> _log;
    private readonly AudioStreamPlayer _player = new() { Name = "Track" };
    private string? _wanted;
    private string? _playing;
    private double _fade;
    private Task<(string Clip, AudioStreamWav? Stream)>? _loading;
    private InstallAudioLoader? _loader;

    public MusicPlayer(string installRoot, SettingsService? settings, Action<string> log)
    {
        _installRoot = installRoot;
        _settings = settings;
        _log = log;
        Name = "MusicPlayer";
    }

    /// <summary>The install folder the clips are read from.</summary>
    public string InstallRoot => _installRoot;

    /// <summary>The track that is playing (or fading), or null.</summary>
    public string? PlayingClip => _playing;

    /// <summary>The track asked for last (it may still be loading).</summary>
    public string? WantedClip => _wanted;

    /// <summary>True while the player holds a stream and plays.</summary>
    public bool IsPlaying => _player.Playing;

    /// <summary>How far the current track has faded in, 0 to 1 (harness).</summary>
    public double Fade => _fade;

    /// <summary>The player's volume in dB (harness).</summary>
    public double VolumeDb => _player.VolumeDb;

    /// <summary>Length of the loaded track in seconds, 0 with none (harness).</summary>
    public double LengthSeconds => _player.Stream is AudioStreamWav w ? w.Data.Length / (double)(w.Stereo ? 4 : 2) / w.MixRate : 0.0;

    // Plan 700: the clip loads make an engine object on a worker; one still running when the engine tears down crashed it (exit code 5 after a passed scenario).
    private volatile bool _stopping;

    public override void _ExitTree()
    {
        _stopping = true;
        try { System.Threading.Tasks.Task.WaitAll(new Task?[] { _loading, _ambienceLoading }.OfType<Task>().ToArray(), TimeSpan.FromSeconds(20)); }
        catch (AggregateException) { /* a load that failed has nothing to free */ }
    }

    public override void _Ready()
    {
        AudioBuses.Ensure();
        _player.Bus = AudioBuses.Music;
        AddChild(_player);
        _ambiencePlayer.Bus = AudioBuses.Music;
        AddChild(_ambiencePlayer);
    }

    // Plan 504: the ambience bed (the install's space-centre, editor and space tracks) is a second looping layer under the music slider, at SoundRules.AmbienceLevel of it.
    private readonly AudioStreamPlayer _ambiencePlayer = new() { Name = "Ambience" };
    private string? _ambienceWanted;
    private string? _ambiencePlaying;
    private double _ambienceFade;
    private Task<(string Clip, AudioStreamWav? Stream)>? _ambienceLoading;

    /// <summary>The ambience clip that is playing (or fading), or null.</summary>
    public string? AmbienceClip => _ambiencePlaying;

    /// <summary>The ambience clip asked for last.</summary>
    public string? AmbienceWanted => _ambienceWanted;

    /// <summary>True while the ambience player holds a stream and plays.</summary>
    public bool AmbienceIsPlaying => _ambiencePlayer.Playing;

    /// <summary>How far the ambience has faded in, 0 to 1 (harness).</summary>
    public double AmbienceFade => _ambienceFade;

    /// <summary>The ambience player's volume in dB (harness).</summary>
    public double AmbienceVolumeDb => _ambiencePlayer.VolumeDb;

    /// <summary>Asks for an ambience track (a bare embedded clip name), or null for none. Asking for the one already wanted does nothing.</summary>
    public void PlayAmbience(string? clip)
    {
        if (string.Equals(clip, _ambienceWanted, StringComparison.Ordinal))
            return;
        _ambienceWanted = clip;
        if (clip is not null && !string.Equals(clip, _ambiencePlaying, StringComparison.Ordinal))
            _ambienceLoading = LoadLooping(clip);
    }

    private Task<(string Clip, AudioStreamWav? Stream)> LoadLooping(string clip)
    {
        var root = _installRoot;
        return Task.Run(() =>
        {
            var loader = new InstallAudioLoader(root);
            var result = loader.Load(clip);
            if (_stopping || !result.IsLoaded || result.Audio is not { } audio)
                return (clip, (AudioStreamWav?)null);
            return (clip, new AudioStreamWav
            {
                Data = audio.ToPcm16Bytes(),
                Format = AudioStreamWav.FormatEnum.Format16Bits,
                MixRate = audio.SampleRate,
                Stereo = audio.Channels == 2,
                LoopMode = AudioStreamWav.LoopModeEnum.Forward,
                LoopBegin = 0,
                LoopEnd = audio.FrameCount,
            });
        });
    }

    private void StepAmbience(double delta, double musicGain)
    {
        if (_ambienceLoading is { IsCompleted: true } done)
        {
            _ambienceLoading = null;
            var (clip, stream) = done.IsFaulted ? (_ambienceWanted ?? "", null) : done.Result;
            if (stream is null)
                _log($"[Periapsis.Godot] ambience: {clip} not played");
            else if (string.Equals(clip, _ambienceWanted, StringComparison.Ordinal))
            {
                _ambiencePlayer.Stream = stream;
                _ambiencePlaying = clip;
                _ambienceFade = 0.0;
                _ambiencePlayer.Play();
            }
        }
        var target = string.Equals(_ambienceWanted, _ambiencePlaying, StringComparison.Ordinal) && _ambienceWanted is not null ? 1.0 : 0.0;
        var step = delta / FadeSeconds;
        _ambienceFade = target > _ambienceFade ? Math.Min(target, _ambienceFade + step) : Math.Max(target, _ambienceFade - step);
        if (_ambienceFade <= 0.0 && target <= 0.0 && _ambiencePlayer.Playing)
        {
            _ambiencePlayer.Stop();
            _ambiencePlaying = null;
        }
        _ambiencePlayer.VolumeDb = (float)FlightSound.LinearToDb(musicGain * SoundRules.AmbienceLevel * _ambienceFade);
    }

    /// <summary>Asks for a track (a bare embedded clip name), or null for silence.</summary>
    public void Play(string? clip)
    {
        if (string.Equals(clip, _wanted, StringComparison.Ordinal))
            return;
        _wanted = clip;
        if (clip is not null && !string.Equals(clip, _playing, StringComparison.Ordinal))
        {
            var root = _installRoot;
            _loading = Task.Run(() =>
            {
                _loader ??= new InstallAudioLoader(root);
                var result = _loader.Load(clip);
                if (_stopping || !result.IsLoaded || result.Audio is not { } audio)
                    return (clip, (AudioStreamWav?)null);
                return (clip, new AudioStreamWav
                {
                    Data = audio.ToPcm16Bytes(),
                    Format = AudioStreamWav.FormatEnum.Format16Bits,
                    MixRate = audio.SampleRate,
                    Stereo = audio.Channels == 2,
                    LoopMode = AudioStreamWav.LoopModeEnum.Forward,
                    LoopBegin = 0,
                    LoopEnd = audio.FrameCount,
                });
            });
        }
    }

    public override void _Process(double delta)
    {
        if (_loading is { IsCompleted: true } done)
        {
            _loading = null;
            var (clip, stream) = done.IsFaulted ? (_wanted ?? "", null) : done.Result;
            if (stream is null)
                _log($"[Periapsis.Godot] music: {clip} not played");
            else if (string.Equals(clip, _wanted, StringComparison.Ordinal))
            {
                _player.Stream = stream;
                _playing = clip;
                _fade = 0.0;
                _player.Play();
            }
        }

        // Fade towards the wanted track: out when something else is wanted, in when it is the one playing.
        var target = string.Equals(_wanted, _playing, StringComparison.Ordinal) && _wanted is not null ? 1.0 : 0.0;
        var step = delta / FadeSeconds;
        _fade = target > _fade ? Math.Min(target, _fade + step) : Math.Max(target, _fade - step);
        if (_fade <= 0.0 && target <= 0.0 && _player.Playing)
        {
            _player.Stop();
            _playing = null;
        }
        var mix = _settings?.Current.Sound ?? SoundSettings.CreateDefault();
        var musicGain = SoundRules.Gain(mix, SoundCategory.Music);
        _player.VolumeDb = (float)FlightSound.LinearToDb(musicGain * _fade);
        StepAmbience(delta, musicGain);
    }
}
