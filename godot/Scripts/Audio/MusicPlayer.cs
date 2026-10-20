// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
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

    public override void _Ready()
    {
        AudioBuses.Ensure();
        _player.Bus = AudioBuses.Music;
        AddChild(_player);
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
                if (!result.IsLoaded || result.Audio is not { } audio)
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
        _player.VolumeDb = (float)FlightSound.LinearToDb(SoundRules.Gain(mix, SoundCategory.Music) * _fade);
    }
}
