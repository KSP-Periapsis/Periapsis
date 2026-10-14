// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Data.Settings;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// The only place in the project that writes display state: resolution, fullscreen mode, quality
    /// level and vsync. Also the only place that resolves the graphics defaults that cannot be known
    /// without Unity (the display the player is actually on).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="GraphicsSettings"/> is pure data in <c>Periapsis.Data</c>, an assembly with no
    /// UnityEngine reference (ADR-002), so the <c>Screen</c> and <c>QualitySettings</c> calls cannot
    /// live on the model the way plan 032c first sketched them. They live here.
    /// </para>
    /// <para>
    /// <b>Name collision.</b> Unity has its own <c>UnityEngine.Rendering.GraphicsSettings</c>. Nothing
    /// in this file imports <c>UnityEngine.Rendering</c>, so an unqualified <c>GraphicsSettings</c>
    /// here means the Periapsis model. A file that imports both namespaces must qualify one of them or
    /// it will not compile — worth knowing before adding a <c>using UnityEngine.Rendering;</c> to any
    /// script that also touches these settings.
    /// </para>
    /// </remarks>
    public static class GraphicsSettingsApplier
    {
        /// <summary>
        /// Load the persisted graphics settings, filling in any value only Unity can supply. A store
        /// with no saved graphics category comes back with a 0x0 resolution, and the right default is
        /// the player's current display rather than a guess baked into the model.
        /// </summary>
        /// <remarks>
        /// Never throws. Preferences are read from a user-writable file whose location can also come
        /// from an environment variable, so both the file and the path are untrusted input; a failure
        /// here must cost the player their settings, not the launch.
        /// </remarks>
        public static GraphicsSettings LoadOrDefaults()
        {
            GraphicsSettings graphics;
            try
            {
                graphics = GameSettingsStore.Load().Graphics ?? GraphicsSettings.CreateDefault();
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis] Could not read graphics settings, falling back to defaults: {ex.Message}");
                graphics = GraphicsSettings.CreateDefault();
            }

            return graphics.HasResolution ? graphics : WithCurrentResolution(graphics);
        }

        /// <summary>
        /// A copy of <paramref name="graphics"/> with the resolution taken from the display Unity is
        /// currently driving. Leaves the input untouched if the reported resolution is unusable.
        /// </summary>
        public static GraphicsSettings WithCurrentResolution(GraphicsSettings graphics)
        {
            var current = Screen.currentResolution;
            if (current.width <= 0 || current.height <= 0)
            {
                Debug.LogWarning("[Periapsis] Screen.currentResolution reported no usable size; keeping graphics settings as they are.");
                return graphics;
            }

            return graphics.WithResolution(current.width, current.height);
        }

        /// <summary>
        /// Apply quality level and vsync. Cheap, safe to repeat, and meaningful inside the Editor, so
        /// this runs on startup unconditionally.
        /// </summary>
        public static void ApplyQuality(GraphicsSettings graphics)
        {
            if (graphics == null)
                return;

            var names = QualitySettings.names;
            var levelCount = names != null ? names.Length : 0;
            if (graphics.QualityLevel >= 0 && graphics.QualityLevel < levelCount)
            {
                QualitySettings.SetQualityLevel(graphics.QualityLevel, true);
            }
            else
            {
                // Out of range means the quality asset lost a level, or the file was hand-edited.
                // Leave quality alone rather than clamping: silently dropping a player from Ultra to
                // the nearest valid index would change how the game looks with nothing to explain it.
                Debug.LogWarning($"[Periapsis] Quality level {graphics.QualityLevel} is out of range (this project defines {levelCount}); leaving quality unchanged.");
            }

            // vSyncCount is a plain int in Unity, 0-2. Clamp because unlike the quality index there is
            // no project-defined set of levels to fall out of — only nonsense values to reject.
            QualitySettings.vSyncCount = Mathf.Clamp(graphics.VSyncCount, 0, 2);

            ApplyShadows(graphics);
        }

        /// <summary>
        /// The directional light the scene's sun uses. <c>BodyRenderer.Awake</c> registers it, so a shadow-quality
        /// change at run time (the settings pane, the benchmark) reaches the live light. Unity's null check
        /// covers a destroyed light after a scene change.
        /// </summary>
        public static Light SunLight { get; set; }

        /// <summary>
        /// Apply the realtime shadow settings for <see cref="GraphicsSettings.ShadowQuality"/>: cascades, resolution,
        /// distance and projection, plus the sun light's shadow type when one is registered. Runs after the quality
        /// level is set, because <c>SetQualityLevel</c> overwrites the shadow fields with that level's own values.
        /// </summary>
        /// <remarks>
        /// Off, Low, Medium and High are: none; hard, 2 cascades, Medium resolution; soft, 2 cascades, High
        /// resolution; soft, 4 cascades, VeryHigh resolution.
        /// </remarks>
        public static void ApplyShadows(GraphicsSettings graphics)
        {
            if (graphics == null)
                return;

            int level = graphics.ShadowQuality;
            QualitySettings.shadows = level == GraphicsSettings.ShadowQualityOff ? ShadowQuality.Disable : ShadowQuality.All;
            QualitySettings.shadowDistance = (float)GraphicsSettings.ClampShadowDistance(graphics.ShadowDistanceMetres);
            QualitySettings.shadowProjection = ShadowProjection.StableFit;
            switch (level)
            {
                case GraphicsSettings.ShadowQualityHigh:
                    QualitySettings.shadowCascades = 4;
                    QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
                    break;
                case GraphicsSettings.ShadowQualityMedium:
                    QualitySettings.shadowCascades = 2;
                    QualitySettings.shadowResolution = ShadowResolution.High;
                    break;
                case GraphicsSettings.ShadowQualityLow:
                    QualitySettings.shadowCascades = 2;
                    QualitySettings.shadowResolution = ShadowResolution.Medium;
                    break;
            }

            if (SunLight != null)
                SunLight.shadows = SunShadowType(level);
        }

        /// <summary>The sun light's shadow type for a <see cref="GraphicsSettings.ShadowQuality"/> level.</summary>
        public static LightShadows SunShadowType(int level)
        {
            switch (level)
            {
                case GraphicsSettings.ShadowQualityOff: return LightShadows.None;
                case GraphicsSettings.ShadowQualityLow: return LightShadows.Hard;
                default: return LightShadows.Soft;
            }
        }

        /// <summary>
        /// Apply resolution and fullscreen mode.
        /// </summary>
        /// <remarks>
        /// In the Editor this resizes the Game view rather than a real display. That is why
        /// <see cref="ApplyOnStartup"/> skips it: resizing the Game view on every Play would fight the
        /// user's own Editor layout and look like a bug. An explicit Apply from the settings pane does
        /// go through in the Editor, so the behaviour stays testable there.
        /// </remarks>
        public static void ApplyResolution(GraphicsSettings graphics)
        {
            if (graphics == null || !graphics.HasResolution)
                return;

            var mode = ToFullScreenMode(graphics.FullscreenMode);
            Screen.fullScreenMode = mode;
            Screen.SetResolution(graphics.ResolutionWidth, graphics.ResolutionHeight, mode);
        }

        /// <summary>Apply quality, vsync, resolution and fullscreen mode. For an explicit player action.</summary>
        public static void ApplyAll(GraphicsSettings graphics)
        {
            ApplyQuality(graphics);
            ApplyResolution(graphics);
        }

        /// <summary>
        /// Apply what is safe to apply on launch. Resolution is skipped in the Editor — see
        /// <see cref="ApplyResolution"/>.
        /// </summary>
        public static void ApplyOnStartup(GraphicsSettings graphics)
        {
            ApplyQuality(graphics);
            if (!Application.isEditor)
                ApplyResolution(graphics);
        }

        /// <summary>
        /// Persist graphics settings, carrying every other category across unchanged.
        /// </summary>
        /// <remarks>
        /// <see cref="GameSettingsStore.Save"/> writes the whole file, so saving a freshly-built
        /// <see cref="GameSettingsFile"/> would erase the controls category that plan 032d stores in
        /// the same file. Loading first and replacing only this category is what prevents that.
        /// </remarks>
        public static void Save(GraphicsSettings graphics)
        {
            if (graphics == null)
                return;

            try
            {
                GameSettingsStore.Save(GameSettingsStore.Load().WithGraphics(graphics));
            }
            catch (System.Exception ex)
            {
                // The store rethrows on purpose so a setting the player just chose and that failed to
                // persist is not swallowed. Logging is how this layer surfaces it.
                Debug.LogError($"[Periapsis] Could not save graphics settings: {ex.Message}");
            }
        }

        /// <summary>
        /// Map a persisted fullscreen mode code onto Unity's enum.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Deliberately a named switch and never a cast, because the two numbering schemes disagree in
        /// the worst possible way. This format is 0=windowed, 1=fullscreen, 2=borderless. Unity 6000.3
        /// defines <c>ExclusiveFullScreen=0, FullScreenWindow=1, MaximizedWindow=2, Windowed=3</c>. So
        /// <c>(FullScreenMode)0</c> — a player asking for windowed — would give them exclusive
        /// fullscreen, and <c>(FullScreenMode)2</c> — borderless — would give them a maximized window.
        /// Every value would be wrong and none would throw.
        /// </para>
        /// <para>
        /// Casing trap, since it cost a build cycle to find: the member is
        /// <c>ExclusiveFullScreen</c> with a capital S, not <c>ExclusiveFullscreen</c>.
        /// </para>
        /// </remarks>
        public static FullScreenMode ToFullScreenMode(int code)
        {
            switch (code)
            {
                case GraphicsSettings.FullscreenModeWindowed:
                    return FullScreenMode.Windowed;
                case GraphicsSettings.FullscreenModeFullscreen:
                    return FullScreenMode.ExclusiveFullScreen;
                case GraphicsSettings.FullscreenModeBorderless:
                    return FullScreenMode.FullScreenWindow;
                default:
                    Debug.LogWarning($"[Periapsis] Unknown fullscreen mode code {code}; using borderless.");
                    return FullScreenMode.FullScreenWindow;
            }
        }

        /// <summary>
        /// Map Unity's current fullscreen mode back onto a persisted code, for preselecting the right
        /// dropdown entry. <c>MaximizedWindow</c> has no code of its own and reports as windowed,
        /// which is the closest thing the format represents.
        /// </summary>
        public static int FromFullScreenMode(FullScreenMode mode)
        {
            switch (mode)
            {
                case FullScreenMode.Windowed:
                case FullScreenMode.MaximizedWindow:
                    return GraphicsSettings.FullscreenModeWindowed;
                case FullScreenMode.ExclusiveFullScreen:
                    return GraphicsSettings.FullscreenModeFullscreen;
                case FullScreenMode.FullScreenWindow:
                    return GraphicsSettings.FullscreenModeBorderless;
                default:
                    return GraphicsSettings.DefaultFullscreenMode;
            }
        }

        /// <summary>
        /// The resolutions Unity reports for the current display, deduplicated by (width, height) and
        /// sorted largest first.
        /// </summary>
        /// <remarks>
        /// <c>Screen.resolutions</c> lists one entry per refresh rate as well as per size, so the raw
        /// array repeats each resolution several times. Refresh rate is not exposed as a setting, so
        /// collapsing to unique sizes is what makes the dropdown usable. Returned as
        /// <see cref="Vector2Int"/> rather than Unity's <c>Resolution</c> struct on purpose: that
        /// struct's integer <c>refreshRate</c> field is obsolete, and nothing here needs it.
        /// </remarks>
        public static Vector2Int[] GetAvailableResolutions()
        {
            var seen = new HashSet<Vector2Int>();
            var unique = new List<Vector2Int>();

            var reported = Screen.resolutions;
            if (reported != null)
            {
                for (int i = 0; i < reported.Length; i++)
                {
                    var size = new Vector2Int(reported[i].width, reported[i].height);
                    if (size.x <= 0 || size.y <= 0)
                        continue;
                    if (seen.Add(size))
                        unique.Add(size);
                }
            }

            unique.Sort((a, b) =>
            {
                // Width descending, then height descending: the picker reads top-down from the
                // display's native size, which is what a player scanning for "the biggest one my
                // monitor does" expects.
                var byWidth = b.x.CompareTo(a.x);
                return byWidth != 0 ? byWidth : b.y.CompareTo(a.y);
            });

            return unique.ToArray();
        }

        /// <summary>Dropdown label for a resolution, e.g. <c>1920x1080</c>.</summary>
        public static string FormatResolution(Vector2Int size)
        {
            return size.x + "x" + size.y;
        }

        /// <summary>The quality level names this project defines, straight from <c>QualitySettings</c>.</summary>
        public static string[] GetQualityLevelNames()
        {
            var names = QualitySettings.names;
            return names ?? new string[0];
        }
    }
}
