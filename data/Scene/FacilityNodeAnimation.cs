// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// The legacy <c>Animation</c> component (classId 111) a scene object carries (plan 398, docs/17 section 8.5, docs/30 section 4): the clips it holds, which one plays on its own, and the
/// wrap flags. A clip's curves name nodes by path relative to the object that carries the component, so the object is the animation's root.
/// </summary>
public sealed class FacilityNodeAnimation
{
    public FacilityNodeAnimation(IReadOnlyList<FigureClip> clips, FigureClip? defaultClip, bool playAutomatically, int wrapMode)
    {
        Clips = clips;
        DefaultClip = defaultClip;
        PlayAutomatically = playAutomatically;
        WrapMode = wrapMode;
    }

    /// <summary>The clip slots that resolved to a clip, in slot order.</summary>
    public IReadOnlyList<FigureClip> Clips { get; }

    /// <summary>The component's default clip (the one it plays when asked to play with no name), or null.</summary>
    public FigureClip? DefaultClip { get; }

    /// <summary>The component starts its default clip when it comes alive.</summary>
    public bool PlayAutomatically { get; }

    /// <summary>The component's wrap mode (docs/30 section 4: 0 default, 1 once, 2 loop, 4 ping-pong, 8 clamp forever, `[P]`).</summary>
    public int WrapMode { get; }

    /// <summary>
    /// True when the default clip loops: its own wrap mode says loop (2) or ping-pong (4), or the clip's is the default (0) and the component's says so. `[P]`: the engine's rule is that a
    /// clip's own non-default wrap mode wins over the component's.
    /// </summary>
    public bool Loops
    {
        get
        {
            if (DefaultClip is null)
                return false;
            var wrap = DefaultClip.WrapMode != 0 ? DefaultClip.WrapMode : WrapMode;
            return wrap is 2 or 4;
        }
    }

    /// <summary>The first clip with this name, or null.</summary>
    public FigureClip? Find(string name)
    {
        foreach (var clip in Clips)
        {
            if (string.Equals(clip.Name, name, StringComparison.Ordinal))
                return clip;
        }
        return null;
    }
}
