// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;

namespace Periapsis.Data.Settings;

/// <summary>
/// The Godot head's own graphics options (plan 273), kept in its <see cref="HeadSettings"/> section (<see cref="HeadName"/>). They are not the Unity head's
/// <see cref="GraphicsSettings"/>: a Unity resolution list and quality index mean nothing to Godot, and the other way round. Every value is clamped on read, so a
/// hand-edited file cannot install an option the head cannot apply. Pure data; the head applies them (window mode, vertical sync, antialiasing, sun shadows).
/// </summary>
public sealed class GodotGraphicsSettings
{
    /// <summary>The key of the Godot head's section in <see cref="GameSettingsFile.Heads"/>.</summary>
    public const string HeadName = "godot";

    /// <summary>Window mode: a window with decorations (the code is the one of <see cref="GraphicsSettings.FullscreenModeWindowed"/>).</summary>
    public const int WindowModeWindowed = GraphicsSettings.FullscreenModeWindowed;

    /// <summary>Window mode: exclusive fullscreen.</summary>
    public const int WindowModeFullscreen = GraphicsSettings.FullscreenModeFullscreen;

    /// <summary>Window mode: a borderless window over the whole screen.</summary>
    public const int WindowModeBorderless = GraphicsSettings.FullscreenModeBorderless;

    /// <summary>Antialiasing levels the head offers, as the sample count: none, 2x, 4x, 8x.</summary>
    public static IReadOnlyList<int> MsaaLevels { get; } = new[] { 0, 2, 4, 8 };

    private const string WindowModeKey = "windowMode";
    private const string VSyncKey = "vsync";
    private const string MsaaKey = "msaa";
    private const string ShadowsKey = "shadows";
    private const string ShadowQualityKey = "shadowQuality";
    private const string ResolutionWidthKey = "resolutionWidth";
    private const string ResolutionHeightKey = "resolutionHeight";
    private const string ShowFpsKey = "showFps";
    private const string ShowCoordinatesKey = "showCoordinates";
    private const string HeadingBoxKey = "headingBoxMode";
    private const string FpsCornerKey = "fpsCorner";
    private const string QualityKey = "quality";
    private const string RenderScaleKey = "renderScale";
    private const string MaxFpsKey = "maxFps";
    private const string PlaneLayoutKey = "planeControlLayout";
    private const string MaxLightsKey = "maxActiveLights";

    /// <summary>The "Maximum active lights" choices (plan 373): how many part lights are real lights at once.</summary>
    public static IReadOnlyList<int> MaxLightsOptions { get; } = new[] { 4, 8, 16, 32, 64 };

    /// <summary>Corner for the frame-rate counter (plan 332): top left.</summary>
    public const int FpsCornerTopLeft = 0;

    /// <summary>Corner for the frame-rate counter: top right.</summary>
    public const int FpsCornerTopRight = 1;

    /// <summary>Corner for the frame-rate counter: bottom left.</summary>
    public const int FpsCornerBottomLeft = 2;

    /// <summary>Corner for the frame-rate counter: bottom right.</summary>
    public const int FpsCornerBottomRight = 3;

    /// <summary>One of the <c>WindowMode…</c> codes. Windowed by default (what the head did before it had settings).</summary>
    public int WindowMode { get; init; } = WindowModeWindowed;

    /// <summary>Vertical sync on or off. On by default.</summary>
    public bool VSync { get; init; } = true;

    private int _msaa;

    /// <summary>The antialiasing sample count, one of <see cref="MsaaLevels"/> (anything else is the nearest lower level). Off by default.</summary>
    public int Msaa
    {
        get => _msaa;
        init => _msaa = ClampMsaa(value);
    }

    private int _shadowQuality;

    /// <summary>
    /// The sun's shadow quality level (plan 313), one of the <c>GraphicsSettings.ShadowQuality…</c> codes, clamped; what a level means is
    /// <see cref="ShadowQualityRules"/>. Off by default (the head drew no shadows before it had settings; the shared distance is
    /// <see cref="GraphicsSettings.ShadowDistanceMetres"/>).
    /// </summary>
    public int ShadowQuality
    {
        get => _shadowQuality;
        init => _shadowQuality = Math.Min(GraphicsSettings.ShadowQualityHigh, Math.Max(GraphicsSettings.ShadowQualityOff, value));
    }

    /// <summary>Whether the sun casts realtime shadows: any level above Off.</summary>
    public bool Shadows => ShadowQuality != GraphicsSettings.ShadowQualityOff;

    /// <summary>Window width in pixels the player chose, or 0 when none was chosen (the window keeps its size).</summary>
    public int ResolutionWidth { get; init; }

    /// <summary>Window height in pixels the player chose, or 0 when none was chosen.</summary>
    public int ResolutionHeight { get; init; }

    /// <summary>True once a resolution has been chosen.</summary>
    public bool HasResolution => ResolutionWidth > 0 && ResolutionHeight > 0;

    /// <summary>Whether the small frame-rate counter is drawn in every screen (plan 332). Off by default.</summary>
    public bool ShowFps { get; init; }

    /// <summary>Whether the flight readouts show latitude, longitude and height over the terrain (plan 337). On by default.</summary>
    public bool ShowCoordinates { get; init; } = true;

    private int _headingBox;

    /// <summary>What the box above the navball shows (plan 386): 0 radar altitude (the default), 1 altitude over sea level, 2 heading. Anything else reads as 0.</summary>
    public int HeadingBoxMode
    {
        get => _headingBox;
        init => _headingBox = value is >= 0 and <= 2 ? value : 0;
    }

    /// <summary>The lowest 3D render scale.</summary>
    public const double MinRenderScale = 0.5;

    /// <summary>The graphics quality preset the player chose (<see cref="GraphicsQualityRules"/>), or -1 when none was ever chosen (the head then picks one for the machine).</summary>
    public int Quality { get; init; } = -1;

    private double _renderScale = 1.0;

    /// <summary>The 3D render scale (plan 345): 1 draws at the window's pixels, less draws smaller and upscales. Clamped to 0.5..1; 1 by default.</summary>
    public double RenderScale
    {
        get => _renderScale;
        init => _renderScale = double.IsNaN(value) ? 1.0 : Math.Min(1.0, Math.Max(MinRenderScale, value));
    }

    /// <summary>Plan 471: the upscaler is off (a plain bilinear stretch, or the window's own pixels at render scale 1).</summary>
    public const int UpscalerOff = 0;

    /// <summary>Plan 471: FidelityFX Super Resolution 1 (a spatial upscaler, no history; what the head used before the choice existed).</summary>
    public const int UpscalerFsr1 = 1;

    /// <summary>Plan 471: FidelityFX Super Resolution 2.2 (temporal; needs the motion vectors, also antialiases at render scale 1).</summary>
    public const int UpscalerFsr2 = 2;

    /// <summary>The upscaler names, indexed by code.</summary>
    public static IReadOnlyList<string> UpscalerNames { get; } = new[] { "Off", "FSR 1", "FSR 2.2" };

    private const string UpscalerKey = "upscaler";

    private int _upscaler = UpscalerFsr1;

    /// <summary>
    /// The upscaler used when the render scale is under 1 (plan 471), one of the <c>Upscaler…</c> codes (anything else is FSR 1, what the head always used). FSR 2.2 is also used at scale 1, as
    /// its antialiasing; the other two are not used there.
    /// </summary>
    public int Upscaler
    {
        get => _upscaler;
        init => _upscaler = value is >= UpscalerOff and <= UpscalerFsr2 ? value : UpscalerFsr1;
    }

    private int _maxLights = GraphicsQualityRules.Profile(GraphicsQualityRules.High).MaxLights;

    /// <summary>
    /// The "Maximum active lights" (plan 373), one of <see cref="MaxLightsOptions"/> (anything else is the nearest not above, at least the lowest): how many part lights are real lights
    /// at once; the rest only show their glow. A preset writes its own (<see cref="GraphicsQualityProfile.MaxLights"/>); a file with none takes the stored preset's.
    /// </summary>
    public int MaxActiveLights
    {
        get => _maxLights;
        init => _maxLights = ClampMaxLights(value);
    }

    private int _planeLayout = PlaneControlLayoutRules.PlanesOnly;

    /// <summary>When yaw and roll swap their keys (plan 360), one of the <see cref="PlaneControlLayoutRules"/> modes; planes only by default.</summary>
    public int PlaneControlLayout
    {
        get => _planeLayout;
        init => _planeLayout = PlaneControlLayoutRules.Clamp(value);
    }

    private int _maxFps;

    /// <summary>The "Max frame rate" (plan 360), one of <see cref="FrameCapRules.MaxFpsOptions"/> (clamped); 0 is off. Used in gameplay scenes when vertical sync is off.</summary>
    public int MaxFps
    {
        get => _maxFps;
        init => _maxFps = FrameCapRules.Clamp(value);
    }

    private int _fpsCorner = FpsCornerTopLeft;

    /// <summary>The corner the counter sits in, one of the <c>FpsCorner…</c> codes (clamped; anything else is top left).</summary>
    public int FpsCorner
    {
        get => _fpsCorner;
        init => _fpsCorner = value is >= FpsCornerTopLeft and <= FpsCornerBottomRight ? value : FpsCornerTopLeft;
    }

    private GodotGraphicsSettings Copy(
        int? windowMode = null, bool? vsync = null, int? msaa = null, int? shadowQuality = null, int? width = null, int? height = null, bool? showFps = null, int? fpsCorner = null, bool? showCoordinates = null, int? quality = null, double? renderScale = null, int? maxFps = null, int? planeLayout = null, int? maxLights = null, int? headingBox = null, int? upscaler = null) => new()
    {
        Upscaler = upscaler ?? Upscaler,
        WindowMode = windowMode ?? WindowMode,
        VSync = vsync ?? VSync,
        Msaa = msaa ?? Msaa,
        ShadowQuality = shadowQuality ?? ShadowQuality,
        ResolutionWidth = width ?? ResolutionWidth,
        ResolutionHeight = height ?? ResolutionHeight,
        ShowFps = showFps ?? ShowFps,
        FpsCorner = fpsCorner ?? FpsCorner,
        ShowCoordinates = showCoordinates ?? ShowCoordinates,
        Quality = quality ?? Quality,
        RenderScale = renderScale ?? RenderScale,
        MaxFps = maxFps ?? MaxFps,
        PlaneControlLayout = planeLayout ?? PlaneControlLayout,
        MaxActiveLights = maxLights ?? MaxActiveLights,
        HeadingBoxMode = headingBox ?? HeadingBoxMode,
    };

    /// <summary>A copy with the resolution replaced; every other option kept.</summary>
    public GodotGraphicsSettings WithResolution(int width, int height) => Copy(width: width, height: height);

    /// <summary>A copy with the shadow quality level replaced; every other option kept.</summary>
    public GodotGraphicsSettings WithShadowQuality(int level) => Copy(shadowQuality: level);

    /// <summary>A copy with the window mode replaced; every other option kept.</summary>
    public GodotGraphicsSettings WithWindowMode(int mode) => Copy(windowMode: mode);

    /// <summary>A copy with vertical sync replaced; every other option kept.</summary>
    public GodotGraphicsSettings WithVSync(bool on) => Copy(vsync: on);

    /// <summary>A copy with the antialiasing replaced; every other option kept.</summary>
    public GodotGraphicsSettings WithMsaa(int samples) => Copy(msaa: samples);

    /// <summary>A copy with the frame-rate counter shown or hidden (plan 332); every other option kept.</summary>
    public GodotGraphicsSettings WithShowFps(bool show) => Copy(showFps: show);

    /// <summary>A copy with the navball box's content replaced (plan 386, 0 radar altitude, 1 sea level, 2 heading); every other option kept.</summary>
    public GodotGraphicsSettings WithHeadingBoxMode(int mode) => Copy(headingBox: mode);

    /// <summary>A copy with the flight coordinates shown or hidden (plan 337); every other option kept.</summary>
    public GodotGraphicsSettings WithShowCoordinates(bool show) => Copy(showCoordinates: show);

    /// <summary>
    /// A copy on quality preset <paramref name="level"/> (plan 345): the preset's shadow level, antialiasing and render scale are written (the player can change any of them after), and the
    /// preset is remembered.
    /// </summary>
    public GodotGraphicsSettings WithQuality(int level)
    {
        var profile = GraphicsQualityRules.Profile(level);
        return Copy(shadowQuality: profile.ShadowQuality, msaa: profile.Msaa, renderScale: profile.RenderScale, quality: profile.Level, maxLights: profile.MaxLights);
    }

    /// <summary>A copy with the maximum active lights replaced (plan 373); every other option kept.</summary>
    public GodotGraphicsSettings WithMaxActiveLights(int count) => Copy(maxLights: count);

    /// <summary>A copy with the upscaler replaced (plan 471); every other option kept.</summary>
    public GodotGraphicsSettings WithUpscaler(int upscaler) => Copy(upscaler: upscaler);

    /// <summary>A copy with the 3D render scale replaced; every other option kept.</summary>
    public GodotGraphicsSettings WithRenderScale(double scale) => Copy(renderScale: scale);

    /// <summary>A copy with the plane control layout replaced (plan 360); every other option kept.</summary>
    public GodotGraphicsSettings WithPlaneControlLayout(int mode) => Copy(planeLayout: mode);

    /// <summary>A copy with the max frame rate replaced (plan 360); every other option kept.</summary>
    public GodotGraphicsSettings WithMaxFps(int fps) => Copy(maxFps: fps);

    /// <summary>A copy with the counter's corner replaced (plan 332); every other option kept.</summary>
    public GodotGraphicsSettings WithFpsCorner(int corner) => Copy(fpsCorner: corner);

    /// <summary>The defaults: windowed, vertical sync on, no antialiasing, no shadows.</summary>
    public static GodotGraphicsSettings CreateDefault() => new();

    /// <summary>The highest of <see cref="MaxLightsOptions"/> not above <paramref name="count"/>, and at least the lowest option.</summary>
    public static int ClampMaxLights(int count)
    {
        var best = MaxLightsOptions[0];
        foreach (var option in MaxLightsOptions)
        {
            if (option <= count)
                best = option;
        }
        return best;
    }

    /// <summary>The highest of <see cref="MsaaLevels"/> not above <paramref name="samples"/> (0 for anything lower than the first real level).</summary>
    public static int ClampMsaa(int samples)
    {
        var best = 0;
        foreach (var level in MsaaLevels)
        {
            if (level <= samples)
                best = level;
        }
        return best;
    }

    /// <summary>Reads the section of the Godot head; a missing section, key or unreadable value is its default.</summary>
    public static GodotGraphicsSettings FromHead(HeadSettings? head)
    {
        if (head is null)
            return CreateDefault();
        return new GodotGraphicsSettings
        {
            WindowMode = ParseWindowMode(head.Get(WindowModeKey)),
            VSync = ParseBool(head.Get(VSyncKey), true),
            Msaa = int.TryParse(head.Get(MsaaKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var msaa) ? msaa : 0,
            // A file written before the levels held only "shadows": on meant the low level.
            ShadowQuality = int.TryParse(head.Get(ShadowQualityKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var level)
                ? level
                : ParseBool(head.Get(ShadowsKey), false) ? GraphicsSettings.ShadowQualityLow : GraphicsSettings.ShadowQualityOff,
            ResolutionWidth = ParsePositive(head.Get(ResolutionWidthKey)),
            ResolutionHeight = ParsePositive(head.Get(ResolutionHeightKey)),
            ShowFps = ParseBool(head.Get(ShowFpsKey), false),
            ShowCoordinates = ParseBool(head.Get(ShowCoordinatesKey), true),
            HeadingBoxMode = int.TryParse(head.Get(HeadingBoxKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var headingBox) ? headingBox : 0,
            FpsCorner = int.TryParse(head.Get(FpsCornerKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var corner) ? corner : FpsCornerTopLeft,
            Quality = int.TryParse(head.Get(QualityKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var quality) && quality is >= GraphicsQualityRules.Low and <= GraphicsQualityRules.High ? quality : -1,
            RenderScale = double.TryParse(head.Get(RenderScaleKey), NumberStyles.Float, CultureInfo.InvariantCulture, out var scale) ? scale : 1.0,
            Upscaler = int.TryParse(head.Get(UpscalerKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var upscaler) ? upscaler : UpscalerFsr1,
            MaxFps = int.TryParse(head.Get(MaxFpsKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var maxFps) ? maxFps : 0,
            PlaneControlLayout = int.TryParse(head.Get(PlaneLayoutKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var layout) ? layout : PlaneControlLayoutRules.PlanesOnly,
            // Plan 373: a file written before the setting takes the stored preset's number (a game that never chose one keeps the full count).
            MaxActiveLights = int.TryParse(head.Get(MaxLightsKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var lights)
                ? lights
                : GraphicsQualityRules.ShaderLevels(int.TryParse(head.Get(QualityKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var stored) ? stored : -1).MaxLights,
        };
    }

    /// <summary>
    /// These options written into <paramref name="head"/> (the head's existing section, so keys a newer build added stay), as the strings the file holds.
    /// </summary>
    public HeadSettings ToHead(HeadSettings? head)
    {
        var result = head ?? HeadSettings.Empty;
        return result
            .With(WindowModeKey, WindowMode.ToString(CultureInfo.InvariantCulture))
            .With(VSyncKey, VSync ? "true" : "false")
            .With(MsaaKey, Msaa.ToString(CultureInfo.InvariantCulture))
            .With(ShadowsKey, Shadows ? "true" : "false")
            .With(ShadowQualityKey, ShadowQuality.ToString(CultureInfo.InvariantCulture))
            .With(ResolutionWidthKey, ResolutionWidth.ToString(CultureInfo.InvariantCulture))
            .With(ResolutionHeightKey, ResolutionHeight.ToString(CultureInfo.InvariantCulture))
            .With(ShowFpsKey, ShowFps ? "true" : "false")
            .With(ShowCoordinatesKey, ShowCoordinates ? "true" : "false")
            .With(HeadingBoxKey, HeadingBoxMode.ToString(CultureInfo.InvariantCulture))
            .With(FpsCornerKey, FpsCorner.ToString(CultureInfo.InvariantCulture))
            .With(QualityKey, Quality.ToString(CultureInfo.InvariantCulture))
            .With(RenderScaleKey, RenderScale.ToString("R", CultureInfo.InvariantCulture))
            .With(UpscalerKey, Upscaler.ToString(CultureInfo.InvariantCulture))
            .With(MaxFpsKey, MaxFps.ToString(CultureInfo.InvariantCulture))
            .With(PlaneLayoutKey, PlaneControlLayout.ToString(CultureInfo.InvariantCulture))
            .With(MaxLightsKey, MaxActiveLights.ToString(CultureInfo.InvariantCulture));
    }

    private static int ParseWindowMode(string? text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mode)
        && mode is WindowModeWindowed or WindowModeFullscreen or WindowModeBorderless
            ? mode
            : WindowModeWindowed;

    private static int ParsePositive(string? text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : 0;

    private static bool ParseBool(string? text, bool fallback) =>
        bool.TryParse(text, out var value) ? value : fallback;
}
