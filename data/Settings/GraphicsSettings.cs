// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// Persisted display settings.
/// </summary>
/// <remarks>
/// <para>
/// Pure data. This assembly carries no <c>UnityEngine</c> reference, so nothing here calls
/// <c>Screen.SetResolution</c> or <c>QualitySettings</c> — applying these values belongs to the Unity
/// side (<c>GraphicsSettingsApplier</c>, under <c>unity/Assets/Periapsis/Scripts/</c>).
/// </para>
/// <para>
/// <b>Do not cast these integers onto Unity enums.</b> <see cref="FullscreenMode"/> uses codes owned
/// by this file format — 0 windowed, 1 fullscreen, 2 borderless — and they disagree with
/// <c>UnityEngine.FullScreenMode</c> in the worst possible way: Unity 6000.3 defines
/// <c>ExclusiveFullScreen=0, FullScreenWindow=1, MaximizedWindow=2, Windowed=3</c>. A cast would turn
/// every value into a different wrong one, silently: asking for windowed would give exclusive
/// fullscreen. Unity also has a <c>MaximizedWindow</c> this format does not represent. The named
/// mapping lives in <c>GraphicsSettingsApplier</c>, which is the only place that should know what
/// Unity calls any of these. <see cref="QualityLevel"/> and <see cref="VSyncCount"/> are the
/// exceptions: Unity defines both as a plain index and a plain value, with no enum between.
/// </para>
/// <para>
/// Resolution defaults to 0x0 rather than to a guessed 1920x1080: the only correct default is the
/// display the player is actually using, which is knowable only from Unity. <see cref="HasResolution"/>
/// is how a consumer tells "never chosen" from "chosen", and <see cref="WithResolution"/> is how the
/// Unity side fills it in before the first save.
/// </para>
/// </remarks>
public sealed class GraphicsSettings
{
    /// <summary>Fullscreen mode code: windowed, with decorations.</summary>
    public const int FullscreenModeWindowed = 0;

    /// <summary>Fullscreen mode code: exclusive fullscreen.</summary>
    public const int FullscreenModeFullscreen = 1;

    /// <summary>Fullscreen mode code: borderless fullscreen window.</summary>
    public const int FullscreenModeBorderless = 2;

    /// <summary>
    /// Borderless, matching the "Full Screen Window" mode <c>ProjectSettings.asset</c> ships with.
    /// Corresponds to <c>UnityEngine.FullScreenMode.FullScreenWindow</c> — read the type remarks
    /// before assuming anything about the numeric value.
    /// </summary>
    public const int DefaultFullscreenMode = FullscreenModeBorderless;

    /// <summary>Index into <c>QualitySettings.names</c>; 5 is Ultra in this project's quality asset.</summary>
    public const int DefaultQualityLevel = 5;

    /// <summary>Mirrors <c>QualitySettings.vSyncCount</c>: 1 = sync every vblank.</summary>
    public const int DefaultVSyncCount = 1;

    /// <summary><see cref="ShadowQuality"/> level: no realtime sun shadows.</summary>
    public const int ShadowQualityOff = 0;

    /// <summary><see cref="ShadowQuality"/> level: hard shadows, 2 cascades, medium resolution. The default.</summary>
    public const int ShadowQualityLow = 1;

    /// <summary><see cref="ShadowQuality"/> level: soft shadows, 2 cascades, high resolution.</summary>
    public const int ShadowQualityMedium = 2;

    /// <summary><see cref="ShadowQuality"/> level: soft shadows, 4 cascades, very high resolution.</summary>
    public const int ShadowQualityHigh = 3;

    /// <summary>The cheap level a new game, or a settings file without the key, gets.</summary>
    public const int DefaultShadowQuality = ShadowQualityLow;

    /// <summary>Shadow draw distance in metres (near the focused craft one world unit is one metre).</summary>
    public const double DefaultShadowDistanceMetres = 3000.0;

    /// <summary>Lower clamp of <see cref="ShadowDistanceMetres"/>.</summary>
    public const double MinShadowDistanceMetres = 500.0;

    /// <summary>The step of <see cref="ShadowDistanceMetres"/>: every stored value is a multiple of it (plan 1501).</summary>
    public const double ShadowDistanceStepMetres = 500.0;

    /// <summary>Upper clamp of <see cref="ShadowDistanceMetres"/>.</summary>
    public const double MaxShadowDistanceMetres = 50000.0;

    /// <summary>Horizontal pixels, or 0 when no resolution has been chosen yet.</summary>
    public int ResolutionWidth { get; init; }

    /// <summary>Vertical pixels, or 0 when no resolution has been chosen yet.</summary>
    public int ResolutionHeight { get; init; }

    /// <summary>
    /// One of <see cref="FullscreenModeWindowed"/>, <see cref="FullscreenModeFullscreen"/> or
    /// <see cref="FullscreenModeBorderless"/>. Not a <c>UnityEngine.FullScreenMode</c> value — see the
    /// type remarks.
    /// </summary>
    public int FullscreenMode { get; init; } = DefaultFullscreenMode;

    /// <summary>Index into <c>QualitySettings.names</c>, 0-5.</summary>
    public int QualityLevel { get; init; } = DefaultQualityLevel;

    /// <summary>0 = off, 1 = every vblank, 2 = every second vblank.</summary>
    public int VSyncCount { get; init; } = DefaultVSyncCount;

    private int _shadowQuality = DefaultShadowQuality;

    /// <summary>
    /// One of <see cref="ShadowQualityOff"/>, <see cref="ShadowQualityLow"/>, <see cref="ShadowQualityMedium"/>
    /// or <see cref="ShadowQualityHigh"/>. An out-of-range value is clamped into that range. What each level means
    /// (light type, cascades, resolution) lives in <c>GraphicsSettingsApplier</c>.
    /// </summary>
    public int ShadowQuality
    {
        get => _shadowQuality;
        init => _shadowQuality = Math.Min(ShadowQualityHigh, Math.Max(ShadowQualityOff, value));
    }

    /// <summary>Whether the sun casts realtime shadows: any level above <see cref="ShadowQualityOff"/>.</summary>
    public bool Shadows => ShadowQuality != ShadowQualityOff;

    private double _shadowDistanceMetres = DefaultShadowDistanceMetres;

    /// <summary>
    /// Shadow draw distance in metres, clamped to
    /// <see cref="MinShadowDistanceMetres"/>..<see cref="MaxShadowDistanceMetres"/>. A non-finite value
    /// falls back to the default.
    /// </summary>
    public double ShadowDistanceMetres
    {
        get => _shadowDistanceMetres;
        init => _shadowDistanceMetres = ClampShadowDistance(value);
    }

    /// <summary>Clamp a shadow distance into the supported range; NaN or infinity give the default.</summary>
    public static double ClampShadowDistance(double metres)
    {
        if (double.IsNaN(metres) || double.IsInfinity(metres))
            return DefaultShadowDistanceMetres;
        var snapped = Math.Round(metres / ShadowDistanceStepMetres) * ShadowDistanceStepMetres;
        return Math.Min(MaxShadowDistanceMetres, Math.Max(MinShadowDistanceMetres, snapped));
    }

    /// <summary>
    /// Where a 0..1 slider sits for a shadow distance (plan 273: the rule moved here from the Unity settings pane so every head's slider agrees). The slider
    /// is square-root spaced, so the short distances the player cares about get most of the track: the inverse of <see cref="SliderToShadowDistance"/>.
    /// </summary>
    public static double ShadowDistanceToSlider(double metres)
    {
        var range = MaxShadowDistanceMetres - MinShadowDistanceMetres;
        var t = (ClampShadowDistance(metres) - MinShadowDistanceMetres) / range;
        return Math.Sqrt(t);
    }

    /// <summary>The shadow distance a 0..1 slider position means, snapped to 500 m so the label and the stored value read cleanly.</summary>
    public static double SliderToShadowDistance(double slider)
    {
        var range = MaxShadowDistanceMetres - MinShadowDistanceMetres;
        var t = Math.Min(1.0, Math.Max(0.0, slider));
        var metres = MinShadowDistanceMetres + range * t * t;
        return ClampShadowDistance(metres);
    }

    /// <summary>True once a resolution has actually been chosen.</summary>
    public bool HasResolution => ResolutionWidth > 0 && ResolutionHeight > 0;

    /// <summary>Defaults with no resolution chosen.</summary>
    public static GraphicsSettings CreateDefault() => new();

    /// <summary>A copy of this settings object with the shadow draw distance replaced (clamped), every other value kept (plan 280).</summary>
    public GraphicsSettings WithShadowDistance(double metres) => new()
    {
        ResolutionWidth = ResolutionWidth,
        ResolutionHeight = ResolutionHeight,
        FullscreenMode = FullscreenMode,
        QualityLevel = QualityLevel,
        VSyncCount = VSyncCount,
        ShadowQuality = ShadowQuality,
        ShadowDistanceMetres = metres,
    };

    /// <summary>A copy of this settings object with the resolution filled in.</summary>
    public GraphicsSettings WithResolution(int width, int height) => new()
    {
        ResolutionWidth = width,
        ResolutionHeight = height,
        FullscreenMode = FullscreenMode,
        QualityLevel = QualityLevel,
        VSyncCount = VSyncCount,
        ShadowQuality = ShadowQuality,
        ShadowDistanceMetres = ShadowDistanceMetres,
    };
}
