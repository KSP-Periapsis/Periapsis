// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Periapsis.Data.Settings;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The Godot head's access to the shared settings file (plan 273): one loaded <see cref="GameSettingsFile"/>, changes written through
/// <see cref="GameSettingsStore"/> (so the Unity head reads them), and an event for the screens that apply them. Every change re-reads the file first, so a category
/// another head changed meanwhile, or a key this build does not know, is carried across (the store's <c>With…</c> copies; plan 273).
/// </summary>
/// <remarks>
/// <b>Which file.</b> A path given on the command line (<c>-game-settings</c>), else the <c>PERIAPSIS_GAME_SETTINGS</c> environment variable (the store's own
/// override), else, in a normal run, the player's per-user file. A harness run never falls through to the player's file: with neither given it uses
/// <c>game-settings.json</c> in its output folder, so a scripted run cannot read or change the owner's settings.
/// </remarks>
public sealed class SettingsService
{
    private readonly string _path;

    private SettingsService(string path)
    {
        _path = path;
        Current = GameSettingsStore.Load(_path);
    }

    /// <summary>The settings file in use (absolute).</summary>
    public string Path => _path;

    /// <summary>The settings as last read or written.</summary>
    public GameSettingsFile Current { get; private set; }

    /// <summary>Raised after a change was written (and after <see cref="Reload"/>).</summary>
    public event Action? Changed;

    /// <summary>
    /// Opens the settings file by the rule in the class remarks.
    /// </summary>
    /// <param name="explicitPath">The <c>-game-settings</c> argument, or null.</param>
    /// <param name="harnessOutputDirectory">When the run is a harness run, its output folder; null in a normal run.</param>
    public static SettingsService Open(string? explicitPath, string? harnessOutputDirectory)
    {
        var service = new SettingsService(PathFor(explicitPath, harnessOutputDirectory));
        service.ApplyConicPatchLimit(); // plan 1573: the path builder's limit comes from the settings from the first time they are opened
        return service;
    }

    /// <summary>Plan 1746: the file <see cref="Open(string?, string?)"/> opens, for code that reads the mod set before the service exists.</summary>
    public static string PathFor(string? explicitPath, string? harnessOutputDirectory)
    {
        if (string.IsNullOrWhiteSpace(explicitPath)
            && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(GameSettingsStore.EnvSettingsPath))
            && harnessOutputDirectory is not null)
        {
            explicitPath = System.IO.Path.Combine(harnessOutputDirectory, GameSettingsStore.FileName);
        }
        return GameSettingsStore.ResolveSettingsPath(explicitPath);
    }

    /// <summary>Re-reads the file.</summary>
    public void Reload()
    {
        Current = GameSettingsStore.Load(_path);
        Changed?.Invoke();
    }

    /// <summary>Reads the file, applies <paramref name="change"/> to it, writes the result and raises <see cref="Changed"/>.</summary>
    public void Update(Func<GameSettingsFile, GameSettingsFile> change)
    {
        var updated = change(GameSettingsStore.Load(_path));
        GameSettingsStore.Save(updated, _path);
        Current = updated;
        Changed?.Invoke();
    }

    /// <summary>The key bindings of the current controls.</summary>
    public KeyBindings Bindings() => new(Current.Controls);

    /// <summary>The Godot head's own graphics options.</summary>
    public GodotGraphicsSettings Graphics => GodotGraphicsSettings.FromHead(Current.HeadSection(GodotGraphicsSettings.HeadName));

    /// <summary>The shared UI scale (1 when the player never set one).</summary>
    public double UiScale => Current.Ui is { UiScaleChosen: true } ui ? ui.UiScale : AutoUiScale ?? UiSettings.DefaultUiScale;

    /// <summary>Plan 1488: the scale the display suggests (<see cref="UiScaleDefaults"/>), used only while the player has not chosen one. Set at start-up; never stored.</summary>
    public double? AutoUiScale { get; set; }

    /// <summary>Plan 1488: true when the player's own scale is stored (also 100 %).</summary>
    public bool UiScaleChosen => Current.Ui is { UiScaleChosen: true };

    /// <summary>Stores the Godot head's graphics options.</summary>
    public void SetGraphics(GodotGraphicsSettings graphics) =>
        Update(file => file.WithHead(GodotGraphicsSettings.HeadName, graphics.ToHead(file.HeadSection(GodotGraphicsSettings.HeadName))));

    /// <summary>The shared shadow draw distance in metres (the default when the file holds none), plan 280.</summary>
    public double ShadowDistanceMetres => Current.Graphics?.ShadowDistanceMetres ?? GraphicsSettings.DefaultShadowDistanceMetres;

    /// <summary>Stores the shared shadow draw distance, keeping the rest of the shared graphics category (the Unity head's resolution and quality).</summary>
    public void SetShadowDistance(double metres) =>
        Update(file => file.WithGraphics((file.Graphics ?? GraphicsSettings.CreateDefault()).WithShadowDistance(metres)));

    /// <summary>Stores the shared UI scale, keeping the rest of the UI category (the tool the Unity head last had open).</summary>
    public void SetUiScale(double scale) =>
        Update(file => file.WithUi(new UiSettings
        {
            OpenFlightToolId = file.Ui?.OpenFlightToolId,
            UiScale = scale,
        }));

    private const string FineLowThrottleKey = "fineLowThrottle";
    private const string NavballXKey = "navballX";
    private const string NavballSizeKey = "navballSize";

    /// <summary>Plan 436: the held throttle keys move the throttle in small steps near 0 (default on).</summary>
    public bool FineLowThrottle => Current.HeadSection(GodotGraphicsSettings.HeadName)?.Get(FineLowThrottleKey) != "0";

    /// <summary>Stores the fine low throttle switch.</summary>
    public void SetFineLowThrottle(bool on) =>
        Update(file => file.WithHead(GodotGraphicsSettings.HeadName, (file.HeadSection(GodotGraphicsSettings.HeadName) ?? HeadSettings.Empty).With(FineLowThrottleKey, on ? "1" : "0")));

    /// <summary>Plan 436: the navball's horizontal position, 0 (left) to 1 (right) of the room along the bottom; null when never set (plan 321's place).</summary>
    public double? NavballX =>
        double.TryParse(Current.HeadSection(GodotGraphicsSettings.HeadName)?.Get(NavballXKey), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) ? v : null;

    /// <summary>Plan 436: the navball's size factor, <see cref="NavballRules.MinSize"/> to <see cref="NavballRules.MaxSize"/> (1 as designed).</summary>
    public double NavballSize => NavballRules.ClampSize(ReadUnit(NavballSizeKey, 1.0));

    private const string NavballSharpKey = "navballSharp";

    /// <summary>Plan 1490: the navball wears the colour map this head draws (sharp at any size; default) rather than the install's own 512 x 256 one.</summary>
    public bool NavballSharp => Current.HeadSection(GodotGraphicsSettings.HeadName)?.Get(NavballSharpKey) != "0";

    /// <summary>Stores the navball style.</summary>
    public void SetNavballSharp(bool sharp) =>
        Update(file => file.WithHead(GodotGraphicsSettings.HeadName, (file.HeadSection(GodotGraphicsSettings.HeadName) ?? HeadSettings.Empty).With(NavballSharpKey, sharp ? "1" : "0")));

    private double ReadUnit(string key, double fallback) =>
        double.TryParse(Current.HeadSection(GodotGraphicsSettings.HeadName)?.Get(key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) ? v : fallback;

    /// <summary>Stores the navball's position and size.</summary>
    public void SetNavball(double x, double size) =>
        Update(file => file.WithHead(GodotGraphicsSettings.HeadName, (file.HeadSection(GodotGraphicsSettings.HeadName) ?? HeadSettings.Empty)
            .With(NavballXKey, Math.Clamp(x, 0.0, 1.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))
            .With(NavballSizeKey, NavballRules.ClampSize(size).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));

    /// <summary>Plan 718: the updater's preferences (check at start, channel, the declined version, the last check).</summary>
    public UpdateSettings Updates => UpdateSettings.FromHead(Current.HeadSection(GodotGraphicsSettings.HeadName));

    /// <summary>Stores the updater's preferences, carrying the head's other keys across.</summary>
    public void SetUpdates(UpdateSettings updates) =>
        Update(file => file.WithHead(GodotGraphicsSettings.HeadName, updates.ToHead(file.HeadSection(GodotGraphicsSettings.HeadName))));

    private const string BugReportRepositoryKey = "bugReportRepository";

    /// <summary>Plan 641: the GitHub repository the pause menu's "Report bug" opens a new issue on (a key in the Godot head's section of the settings file; the default when not set). No token is ever kept.</summary>
    public string BugReportRepository =>
        Current.HeadSection(GodotGraphicsSettings.HeadName)?.Get(BugReportRepositoryKey) is { Length: > 0 } url ? url : Periapsis.Sim.Diagnostics.BugReport.DefaultRepositoryUrl;

    private const string NetworkOverlayKey = "networkOverlay";

    /// <summary>
    /// Plan 429: which links the map draws (commnet step 07): none, the active vessel's, or all of them. A setting of the player, kept in the Godot head's own section of the settings file,
    /// not of a game. The active vessel's one path home when never set (a large fleet should not turn the map to a web; plan 880).
    /// </summary>
    public Periapsis.Sim.CommNet.NetworkOverlayMode NetworkOverlayMode =>
        int.TryParse(Current.HeadSection(GodotGraphicsSettings.HeadName)?.Get(NetworkOverlayKey), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var mode)
        && Enum.IsDefined(typeof(Periapsis.Sim.CommNet.NetworkOverlayMode), mode)
            ? (Periapsis.Sim.CommNet.NetworkOverlayMode)mode
            : Periapsis.Sim.CommNet.NetworkOverlayMode.ActivePath;

    /// <summary>Stores the map's network overlay mode, carrying the head's other keys across.</summary>
    public void SetNetworkOverlayMode(Periapsis.Sim.CommNet.NetworkOverlayMode mode) =>
        Update(file => file.WithHead(GodotGraphicsSettings.HeadName, (file.HeadSection(GodotGraphicsSettings.HeadName) ?? HeadSettings.Empty).With(NetworkOverlayKey, ((int)mode).ToString(System.Globalization.CultureInfo.InvariantCulture))));

    private const string ConicPatchLimitKey = "conicPatchLimit";

    /// <summary>The values the settings window offers for the conic patch limit.</summary>
    public static readonly int[] ConicPatchLimitOptions = { 1, 2, 3, 4, 5, 6, 8, 10, 15, 20 };

    /// <summary>
    /// Plan 1573: how many sphere changes a predicted or planned path follows after the craft's own orbit (the original's "Conic Patch Limit"; owner's default 3). A setting of the player, kept in the
    /// Godot head's own section; applied to <see cref="Periapsis.Sim.Orbit.ForwardOrbitPath.PatchLimit"/> by <see cref="ApplyConicPatchLimit"/>.
    /// </summary>
    public int ConicPatchLimit =>
        int.TryParse(Current.HeadSection(GodotGraphicsSettings.HeadName)?.Get(ConicPatchLimitKey), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var limit)
        && limit >= 1 && limit <= Periapsis.Sim.Orbit.ForwardOrbitPath.MaxPatches
            ? limit
            : Periapsis.Sim.Orbit.ForwardOrbitPath.DefaultPatchLimit;

    /// <summary>Stores the conic patch limit and applies it at once.</summary>
    public void SetConicPatchLimit(int limit)
    {
        Update(file => file.WithHead(GodotGraphicsSettings.HeadName, (file.HeadSection(GodotGraphicsSettings.HeadName) ?? HeadSettings.Empty).With(ConicPatchLimitKey, limit.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        ApplyConicPatchLimit();
    }

    /// <summary>Gives the path builder the stored limit.</summary>
    public void ApplyConicPatchLimit() => Periapsis.Sim.Orbit.ForwardOrbitPath.PatchLimit = ConicPatchLimit;

    /// <summary>The volumes (the defaults when the player never set any), plan 315.</summary>
    public SoundSettings Sound => Current.Sound ?? SoundSettings.CreateDefault();

    /// <summary>Stores the shared volumes.</summary>
    public void SetSound(double master, double effects, double ui, double music) =>
        Update(file => file.WithSound(new SoundSettings { Master = master, Effects = effects, Ui = ui, Music = music, VacuumEngineGain = (file.Sound ?? SoundSettings.CreateDefault()).VacuumEngineGain }));

    /// <summary>Plan 1551: the suicide-burn cue's margins (the defaults when the player never set any). Read once when a flight starts; set by hand in the settings file's <c>Landing</c> section.</summary>
    public LandingAidSettings Landing => Current.Landing ?? LandingAidSettings.Of(LandingAidSettings.DefaultStopMarginMetres, LandingAidSettings.DefaultReactionSeconds);

    /// <summary>Plan 1494: the high physics tick rate in Hz (30 when the player never set one). Read once when a flight starts.</summary>
    public double PhysicsTickHighHz => Current.Physics?.TickHighHz ?? PhysicsSettings.DefaultTickHighHz;

    /// <summary>Plan 1494: the low physics tick rate in Hz (10 when the player never set one). Read once when a flight starts.</summary>
    public double PhysicsTickLowHz => Current.Physics?.TickLowHz ?? PhysicsSettings.DefaultTickLowHz;

    /// <summary>Plan 1494: stores the high rate (a value below the low rate lowers it too); it applies when the next flight starts.</summary>
    public void SetPhysicsTickHighHz(double hz) =>
        Update(file =>
        {
            var physics = PhysicsSettings.Of(file.Physics?.TickHighHz ?? PhysicsSettings.DefaultTickHighHz, file.Physics?.TickLowHz ?? PhysicsSettings.DefaultTickLowHz);
            physics.SetTickHighHz(hz);
            return file.WithPhysics(physics);
        });

    /// <summary>Plan 1494: stores the low rate (a value above the high rate raises it too); it applies when the next flight starts.</summary>
    public void SetPhysicsTickLowHz(double hz) =>
        Update(file =>
        {
            var physics = PhysicsSettings.Of(file.Physics?.TickHighHz ?? PhysicsSettings.DefaultTickHighHz, file.Physics?.TickLowHz ?? PhysicsSettings.DefaultTickLowHz);
            physics.SetTickLowHz(hz);
            return file.WithPhysics(physics);
        });

    /// <summary>Stores one rebinding through the shared rule; returns its result (the caller shows a conflict or a refusal).</summary>
    public RebindResult Rebind(string actionId, string keyName)
    {
        var result = ControlsRules.Rebind(Current.Controls, actionId, keyName);
        if (result.Status == RebindStatus.Applied)
            Update(file => file.WithControls(ControlsRules.Rebind(file.Controls, actionId, keyName).Controls));
        return result;
    }

    /// <summary>Drops every binding override.</summary>
    public void ResetControls() => Update(file => file.WithControls(null));
}
