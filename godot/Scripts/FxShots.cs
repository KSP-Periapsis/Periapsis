// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 473 harness: pictures at chosen scenario times for any flight scenario, to compare upscalers (<c>PERIAPSIS_FX_SHOTS</c>, entries separated by <c>;</c>, fields by <c>|</c>):
/// <c>t|shot|label</c> a picture; <c>t|move|label</c> the view turns for 40 frames (0.8 degrees each), then a picture; <c>t|key|M</c> pushes a key (the map);
/// <c>t|cam|distance|pitchDegrees</c> sets the flight camera; <c>t|mapcam|distance|pitchRadians</c> sets the map camera. <c>t</c> is scenario seconds. Pictures go to
/// <c>-out</c> as <c>fx-&lt;label&gt;.png</c>.
/// </summary>
public sealed partial class FxShots : Node
{
    private const int MoveFrames = 40;

    private readonly record struct Entry(double At, string Kind, string A, string B);

    private readonly List<Entry> _entries = new();
    private readonly Func<double> _simSeconds;
    private readonly Action<float> _nudge;
    private readonly Action<string, string, string> _setCamera;
    private readonly Action<string> _saveShot;
    private readonly Action<Key> _key;
    private readonly string _outDir;
    private int _next;
    private int _moveFrames = -1;

    public FxShots(string spec, Func<double> simSeconds, Action<float> nudge, Action<string, string, string> setCamera, Action<string> saveShot, Action<Key> key, string outDir)
    {
        foreach (var item in spec.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = item.Split('|');
            if (f.Length >= 3 && double.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var t))
                _entries.Add(new Entry(t, f[1], f[2], f.Length > 3 ? f[3] : ""));
        }
        _simSeconds = simSeconds;
        _nudge = nudge;
        _setCamera = setCamera;
        _saveShot = saveShot;
        _key = key;
        _outDir = outDir;
    }

    public override void _Process(double delta)
    {
        if (_moveFrames >= 0)
        {
            _nudge(0.8f);
            if (++_moveFrames >= MoveFrames)
            {
                var entry = _entries[_next];
                _saveShot(Path.Combine(_outDir, $"fx-{entry.A}.png"));
                _moveFrames = -1;
                _next++;
            }
            return;
        }
        if (_next >= _entries.Count || _simSeconds() < _entries[_next].At)
            return;
        var e = _entries[_next];
        switch (e.Kind)
        {
            case "shot":
                _saveShot(Path.Combine(_outDir, $"fx-{e.A}.png"));
                _next++;
                break;
            case "move":
                _moveFrames = 0;
                break;
            case "key":
                _key(e.A.Length > 0 ? (Key)OS.FindKeycodeFromString(e.A) : Key.None);
                _next++;
                break;
            default:
                _setCamera(e.Kind, e.A, e.B);
                _next++;
                break;
        }
    }
}
