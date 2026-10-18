// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// The local transform of every node of a figure at one moment, in the figure's own (Unity-authored) axes: position, rotation (x, y, z, w) and scale, indexed by node.
/// A node no clip drives keeps its rest transform.
/// </summary>
public sealed class FigurePose
{
    public FigurePose(int nodeCount)
    {
        Position = new float[nodeCount * 3];
        Rotation = new float[nodeCount * 4];
        Scale = new float[nodeCount * 3];
    }

    public float[] Position { get; }
    public float[] Rotation { get; }
    public float[] Scale { get; }

    public int NodeCount => Position.Length / 3;
}

/// <summary>
/// Plays legacy clips on a figure with crossfades (plan 348, docs/30 sections 4 and 5). A clip's curves name nodes by path from the figure's root; those are bound to node indices once.
/// <see cref="Play"/> starts a clip and fades from what was playing over the given time; <see cref="Advance"/> moves the clocks; <see cref="Evaluate"/> writes every node's local
/// transform. A clip loops when asked to (the original's wrap flags are <see cref="FigureClip.WrapMode"/> and the component's; which clip loops is the caller's table, docs/30 open
/// question 5), otherwise it holds its last pose. A curve whose path matches no node is ignored (docs/30 section 6.3: 157 distinct such paths are normal).
/// </summary>
public sealed class FigureAnimator
{
    private sealed class Playback
    {
        public FigureClip Clip = null!;
        public int[] CurveNode = Array.Empty<int>();
        public float Time;
        public bool Loop;
        public float Speed = 1f;
    }

    private readonly CrewFigureModel _figure;
    private readonly Dictionary<string, int> _nodeByPath = new(StringComparer.Ordinal);
    private readonly float[] _restPosition;
    private readonly float[] _restRotation;
    private readonly float[] _restScale;
    private readonly Dictionary<string, int[]> _bindingCache = new(StringComparer.Ordinal);
    private Playback? _current;
    private Playback? _previous;
    private float _fade = 1f;
    private float _fadeDuration;
    private readonly float[] _scratch = new float[4];

    public FigureAnimator(CrewFigureModel figure)
    {
        _figure = figure;
        var paths = figure.NodePaths();
        for (var i = 0; i < paths.Count; i++)
            _nodeByPath.TryAdd(paths[i], i);
        NodeCount = paths.Count;
        _restPosition = new float[NodeCount * 3];
        _restRotation = new float[NodeCount * 4];
        _restScale = new float[NodeCount * 3];
        var index = 0;
        void Walk(Model.ObjectNode node)
        {
            var i = index++;
            for (var c = 0; c < 3; c++)
            {
                _restPosition[i * 3 + c] = node.Position[c];
                _restScale[i * 3 + c] = node.Scale[c];
            }
            for (var c = 0; c < 4; c++)
                _restRotation[i * 4 + c] = node.Rotation[c];
            foreach (var child in node.Children)
                Walk(child);
        }
        if (figure.Model.RootNode is { } root)
            Walk(root);
    }

    /// <summary>Number of nodes (the figure's tree in <see cref="CrewFigureModel.NodePaths"/> order).</summary>
    public int NodeCount { get; }

    /// <summary>The node index of a path from the root (empty: the root), or -1.</summary>
    public int NodeIndex(string path) => _nodeByPath.TryGetValue(path, out var i) ? i : -1;

    /// <summary>Name of the clip playing now, or null.</summary>
    public string? CurrentClip => _current?.Clip.Name;

    /// <summary>Seconds into the clip playing now.</summary>
    public float CurrentTime => _current?.Time ?? 0f;

    /// <summary>True while a crossfade is still running.</summary>
    public bool Fading => _previous is not null;

    /// <summary>How much of the pose the current clip has: 0 at the start of a crossfade, 1 when it is over.</summary>
    public float FadeWeight => _fade;

    /// <summary>Length of the clip playing now, seconds (0 when none).</summary>
    public float CurrentLength => _current?.Clip.Length ?? 0f;

    /// <summary>True when the clip playing now is not looping and has reached its last key.</summary>
    public bool Finished => _current is { } c && !c.Loop && c.Time >= c.Clip.Length - 1e-4f;

    /// <summary>
    /// Starts <paramref name="clipName"/> at <paramref name="time"/> and crossfades from the pose playing now over <paramref name="fadeSeconds"/> (0: cut). Does nothing, and returns true,
    /// when that clip is already the current one (its loop flag and speed are updated, its clock is not touched) unless <paramref name="restart"/> is set. False when the figure has no clip of the name.
    /// </summary>
    public bool Play(string clipName, bool loop, float speed = 1f, float fadeSeconds = 0.2f, bool restart = false, float time = 0f)
    {
        if (!_figure.Clips.TryGetValue(clipName, out var clip))
            return false;
        if (_current is { } same && ReferenceEquals(same.Clip, clip) && !restart)
        {
            same.Loop = loop;
            same.Speed = speed;
            return true;
        }
        _previous = fadeSeconds > 0f && _current is not null ? _current : null;
        _fade = _previous is null ? 1f : 0f;
        _fadeDuration = Math.Max(fadeSeconds, 1e-4f);
        _current = new Playback { Clip = clip, CurveNode = Bind(clip), Time = time, Loop = loop, Speed = speed };
        return true;
    }

    /// <summary>Moves the clocks on by <paramref name="deltaSeconds"/> of real time (each clip at its own speed) and the crossfade towards the current clip.</summary>
    public void Advance(float deltaSeconds)
    {
        if (deltaSeconds <= 0f)
            return;
        Step(_current, deltaSeconds);
        if (_previous is not null)
        {
            Step(_previous, deltaSeconds);
            _fade += deltaSeconds / _fadeDuration;
            if (_fade >= 1f)
            {
                _fade = 1f;
                _previous = null;
            }
        }
    }

    /// <summary>Writes the figure's pose: rest transforms where no clip has a curve, the current clip's curves, blended with the previous clip's while a crossfade runs.</summary>
    public void Evaluate(FigurePose pose)
    {
        Array.Copy(_restPosition, pose.Position, _restPosition.Length);
        Array.Copy(_restRotation, pose.Rotation, _restRotation.Length);
        Array.Copy(_restScale, pose.Scale, _restScale.Length);
        if (_current is null)
            return;
        if (_previous is null)
        {
            Apply(_current, pose, 1f);
            return;
        }
        // Blend: the previous clip's pose first (over the rest pose), then the current one at the crossfade weight over it.
        Apply(_previous, pose, 1f);
        Apply(_current, pose, _fade);
    }

    /// <summary>
    /// Plays the current clip over a pose another animator already wrote (plan 352: the head and face layers over the body): no rest pose is written, and only the nodes the clip drives
    /// move, each towards the clip's value by <paramref name="weight"/> (times the crossfade weight while one runs). Does nothing with no clip or a weight of 0.
    /// </summary>
    public void EvaluateOver(FigurePose pose, float weight)
    {
        if (_current is null || weight <= 1e-4f)
            return;
        if (_previous is not null)
            Apply(_previous, pose, weight);
        Apply(_current, pose, weight * _fade);
    }

    /// <summary>Stops the current clip and any crossfade (the layer has nothing to play).</summary>
    public void Stop()
    {
        _current = null;
        _previous = null;
        _fade = 1f;
    }

    private static void Step(Playback? p, float dt)
    {
        if (p is null)
            return;
        p.Time += dt * p.Speed;
        var length = p.Clip.Length;
        if (length <= 1e-6f)
        {
            p.Time = 0f;
            return;
        }
        if (p.Loop)
            p.Time %= length;
        else if (p.Time > length)
            p.Time = length;
    }

    private void Apply(Playback p, FigurePose pose, float weight)
    {
        var curves = p.Clip.Curves;
        for (var i = 0; i < curves.Count; i++)
        {
            var node = p.CurveNode[i];
            if (node < 0)
                continue;
            var curve = curves[i];
            var value = _scratch.AsSpan(0, curve.Dimension);
            curve.Evaluate(p.Time, value);
            switch (curve.Kind)
            {
                case FigureCurveKind.Position:
                    for (var c = 0; c < 3; c++)
                        pose.Position[node * 3 + c] += (value[c] - pose.Position[node * 3 + c]) * weight;
                    break;
                case FigureCurveKind.Scale:
                    for (var c = 0; c < 3; c++)
                        pose.Scale[node * 3 + c] += (value[c] - pose.Scale[node * 3 + c]) * weight;
                    break;
                case FigureCurveKind.Rotation:
                    BlendRotation(pose.Rotation, node * 4, value, weight);
                    break;
            }
        }
    }

    /// <summary>Normalised lerp of the quaternion at <paramref name="offset"/> towards <paramref name="target"/> by <paramref name="weight"/>, on the shorter arc.</summary>
    private static void BlendRotation(float[] rotation, int offset, ReadOnlySpan<float> target, float weight)
    {
        if (weight >= 1f - 1e-6f)
        {
            for (var c = 0; c < 4; c++)
                rotation[offset + c] = target[c];
            return;
        }
        var dot = rotation[offset] * target[0] + rotation[offset + 1] * target[1] + rotation[offset + 2] * target[2] + rotation[offset + 3] * target[3];
        var sign = dot < 0f ? -1f : 1f;
        float len = 0f;
        Span<float> r = stackalloc float[4];
        for (var c = 0; c < 4; c++)
        {
            r[c] = rotation[offset + c] + (sign * target[c] - rotation[offset + c]) * weight;
            len += r[c] * r[c];
        }
        len = MathF.Sqrt(len);
        if (len < 1e-6f)
            return;
        for (var c = 0; c < 4; c++)
            rotation[offset + c] = r[c] / len;
    }

    private int[] Bind(FigureClip clip)
    {
        if (_bindingCache.TryGetValue(clip.Name, out var cached))
            return cached;
        var map = new int[clip.Curves.Count];
        for (var i = 0; i < map.Length; i++)
            map[i] = _nodeByPath.TryGetValue(clip.Curves[i].Path, out var n) ? n : -1;
        _bindingCache[clip.Name] = map;
        return map;
    }
}
