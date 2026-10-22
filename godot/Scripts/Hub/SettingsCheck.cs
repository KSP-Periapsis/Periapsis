// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Data.Craft;
using Periapsis.Data.Settings;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>settings</c> scenario (plan 273), in two phases run as two processes over one temp settings file, so the second is a restart of the head.
/// <para><b>rebind</b> (the default): a new game, Kerbal X launched from the hub; the settings window opened from the flight menu; the UI scale slider moved to 150 % (the HUD's
/// pixel size and the visible area must follow it); throttle up rebound to Y through the Remap button and a key event (the file must hold it, a conflict with Stage must be reported, Escape
/// must cancel without closing the window); the graphics page set to 4x antialiasing and sun shadows; the cache page read and cleared on a temp folder. Writes <c>harness-settings.json</c>
/// and <c>settings-*.png</c>.</para>
/// <para><b>verify</b>: a restart over the same settings file. The window comes up at 150 % and 4x antialiasing, a new game's Kerbal X is launched, the old key (Shift) must not throttle
/// and Y must; Escape opens the pause menu (plan 279), its Settings button the settings window, and it shows Y. Writes <c>harness-settings-verify.json</c>.</para>
/// Arguments: <c>-install</c>, <c>-saves</c>, <c>-content-settings</c>, <c>-game-settings</c> and <c>-cache</c> (all required: the scenario never touches the player's saves, settings or cache),
/// <c>-settings-phase rebind|verify</c>, <c>-out</c>. Exit 1 on a failed check.
/// </para>
/// </summary>
public sealed partial class SettingsCheck : Node, IBootFlowCheck
{
    /// <summary>The shadow distance the slider's middle means by the shared rule (plan 345: this was a literal 1290 from before plan 329 raised the range, so the check failed).</summary>
    private static readonly double MiddleShadowDistance = Periapsis.Data.Settings.GraphicsSettings.SliderToShadowDistance(0.5);

    public const string Scenario = "settings";

    private const double HubTimeoutSeconds = 420.0;
    private const int SettleFrames = 6;
    private const string GameName = "Settings harness game";
    private const double ScaleChosen = 1.5;
    private const double MasterChosen = 0.5;
    private const double RevertWaitSeconds = 5.6;

    private enum Step
    {
        WaitMenu, WaitHub, Launched, MenuOpened, ControlsListening, ControlsBound, ConflictListening, ConflictBound, EscapeListening,
        EscapeCancelled, GraphicsPage, GraphicsScrolled, ResolutionPrepared, ResolutionPicked, ResolutionAgain, ResolutionKept, CachePage, CacheCleared, ScaleApplied, ScaleClosed,
        VerifyThrottleShift, VerifyThrottleY, VerifyEscape, Finished,
    }

    private BootFlow _flow = null!;
    private string _outDir = "";
    private string _gameSettings = "";
    private string _cacheDir = "";
    private bool _verify;
    private StartMenu? _menu;
    private Step _step = Step.WaitMenu;
    private int _frames;
    private double _stepSeconds;
    private double _seconds;
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private double _navballPixelsBefore;
    private Vector2 _visibleBefore;
    private string _cacheSeedFile = "";

    public static SettingsCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var contentSettings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        var gameSettings = FlowCheckInput.Arg(args, "-game-settings");
        var cache = FlowCheckInput.Arg(args, "-cache");
        if (new[] { install, contentSettings, saves, gameSettings, cache }.Any(string.IsNullOrWhiteSpace))
        {
            GD.PushError("-harness settings needs -install, -saves, -content-settings, -game-settings and -cache: it never runs against the player's own settings, games or cache.");
            return null;
        }
        if (!InstallValidator.Validate(install!).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var phase = FlowCheckInput.Arg(args, "-settings-phase") ?? "rebind";
        if (phase is not ("rebind" or "verify"))
        {
            GD.PushError("-settings-phase must be rebind or verify.");
            return null;
        }
        var check = new SettingsCheck
        {
            _flow = flow,
            _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir(),
            _gameSettings = Path.GetFullPath(gameSettings!),
            _cacheDir = Path.GetFullPath(cache!),
            _verify = phase == "verify",
        };
        Directory.CreateDirectory(check._outDir);
        Directory.CreateDirectory(saves!);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install!), contentSettings);
        check._report["phase"] = phase;
        check._report["savesRoot"] = Path.GetFullPath(saves!);
        check._report["contentSettingsFile"] = Path.GetFullPath(contentSettings!);
        check._report["gameSettingsFile"] = check._gameSettings;
        check._report["cacheFolder"] = check._cacheDir;
        return check;
    }

    public void OnScreen(Control screen)
    {
        if (screen is StartMenu menu && _step == Step.WaitMenu)
        {
            _menu = menu;
            _frames = 0;
        }
    }

    public override void _Process(double delta)
    {
        try
        {
            Tick(delta);
        }
        catch (Exception ex)
        {
            GD.PushError($"[Periapsis.Godot] settings scenario step {_step} failed: {ex}");
            Fail($"step {_step} threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void Tick(double delta)
    {
        _frames++;
        _seconds += delta;
        _stepSeconds += delta;
        var flight = _flow.Flight;
        switch (_step)
        {
            case Step.WaitMenu when _menu is not null && _frames >= SettleFrames:
                OnMenu();
                break;
            case Step.WaitHub:
                if (flight is { HubActive: true, Site: { Done: true } } && _frames >= SettleFrames)
                    OnHubReady(flight);
                else if (_stepSeconds > HubTimeoutSeconds)
                    Fail("the hub did not come up in time");
                break;
            case Step.Launched when _stepSeconds >= 1.5:
                if (_verify)
                    BeginVerify(flight!);
                else
                    BeginRebind(flight!);
                break;
            case Step.MenuOpened when _frames >= SettleFrames:
                OnMenuOpened(flight!);
                break;
            case Step.ScaleApplied when _frames >= SettleFrames:
                OnScaled(flight!);
                break;
            case Step.ScaleClosed when _frames >= SettleFrames:
                Shot("settings-hud-scaled.png");
                CheckFinalFile();
                Finish();
                break;
            case Step.ControlsListening when _frames >= 2:
                OnControlsListening(flight!);
                break;
            case Step.ControlsBound when _frames >= 2:
                OnControlsBound(flight!);
                break;
            case Step.ConflictListening when _frames >= 2:
                OnConflictListening(flight!);
                break;
            case Step.ConflictBound when _frames >= 2:
                OnConflictBound(flight!);
                break;
            case Step.EscapeListening when _frames >= 2:
                OnEscapeListening(flight!);
                break;
            case Step.EscapeCancelled when _frames >= 2:
                OnEscapeCancelled(flight!);
                break;
            case Step.GraphicsPage when _frames >= SettleFrames:
                OnGraphics(flight!);
                break;
            case Step.GraphicsScrolled when _frames >= SettleFrames:
                // Plan 373: the picture of the page's lower rows (the maximum active lights row under the shadow distance), then back to the top for the resolution step.
                Shot("settings-graphics-lights.png");
                ScrollGraphics(flight!.OpenSettingsWindow!, top: true);
                BeginResolution(flight.OpenSettingsWindow!);
                break;
            case Step.ResolutionPrepared when _stepSeconds >= 0.7:
                PickResolution(flight!.OpenSettingsWindow!);
                break;
            case Step.ResolutionPicked when _stepSeconds >= RevertWaitSeconds:
                OnResolutionExpired(flight!);
                break;
            case Step.ResolutionAgain when _frames >= 12:
                // The picture of the prompt waits until the resized window has drawn a few frames.
                Shot("settings-resolution-prompt.png");
                flight!.OpenSettingsWindow!.Graphics.KeepButton.EmitSignal(BaseButton.SignalName.Pressed);
                Next(Step.ResolutionKept);
                break;
            case Step.ResolutionKept when _frames >= 12:
                OnResolutionKept(flight!);
                break;
            case Step.CachePage when _frames >= SettleFrames && flight?.OpenSettingsWindow is { Cache.IsMeasuring: false }:
                OnCache(flight!);
                break;
            case Step.CacheCleared when _frames >= 2 && flight?.OpenSettingsWindow is { Cache.IsMeasuring: false }:
                OnCacheCleared(flight!);
                break;
            case Step.VerifyThrottleShift when _stepSeconds >= 1.2:
                OnVerifyShift(flight!);
                break;
            case Step.VerifyThrottleY when _stepSeconds >= 1.2:
                OnVerifyY(flight!);
                break;
            case Step.VerifyEscape when _frames >= SettleFrames:
                OnVerifyEscape(flight!);
                break;
        }
    }

    // ---- shared steps ------------------------------------------------------------------------------------------------------------

    private void OnMenu()
    {
        var window = GetWindow();
        _report["startupContentScaleFactor"] = window.ContentScaleFactor;
        _report["startupMsaa3D"] = window.Msaa3D.ToString();
        _report["startupVisibleRect"] = new[] { window.GetVisibleRect().Size.X, window.GetVisibleRect().Size.Y };
        _report["fileExistedAtStart"] = File.Exists(_gameSettings);
        _report["keyMapUnmapped"] = KeyMap.Unmapped().ToArray();
        var roundTrip = KeyNameCatalog.All.Count(name => KeyMap.ToGodot(name) is { } key && (KeyMap.ToNeutral(key) == name || name is "RightShift" or "RightCtrl" or "RightAlt"));
        _report["keyNamesRoundTrip"] = $"{roundTrip} of {KeyNameCatalog.All.Count}";
        Check(KeyMap.Unmapped().Count == 0, "every neutral key name must map to a Godot key");
        Check(roundTrip == KeyNameCatalog.All.Count, "every neutral key name must round-trip through the Godot key");
        if (_verify)
        {
            Check(Math.Abs(window.ContentScaleFactor - (float)ScaleChosen) < 1e-3, $"after a restart the UI scale must be {ScaleChosen}, got {window.ContentScaleFactor}");
            // The 4x picked first was then replaced by the quality presets (plan 345: a preset sets antialiasing too), which the rebind phase steps through and leaves on High.
            var expectedMsaa = GraphicsQualityRules.Profile(GraphicsQualityRules.High).Msaa;
            var expectedViewportMsaa = expectedMsaa switch { 2 => Viewport.Msaa.Msaa2X, 4 => Viewport.Msaa.Msaa4X, 8 => Viewport.Msaa.Msaa8X, _ => Viewport.Msaa.Disabled };
            Check(window.Msaa3D == expectedViewportMsaa, $"after a restart antialiasing must be the High preset's ({expectedMsaa} samples), got {window.Msaa3D}");
        }
        // The restart makes its own game: a name that exists asks to overwrite first (plan 310), which this scenario does not press.
        _menu!.CreateGame(_verify ? GameName + " restart" : GameName);
        Next(Step.WaitHub);
    }

    private void OnHubReady(Boot flight)
    {
        _report["hubReadySeconds"] = Math.Round(_stepSeconds, 1);
        var entries = flight.CraftFor(CraftFacility.Vab);
        var kerbal = entries.FirstOrDefault(e => e.Name == "Kerbal X");
        if (kerbal is null)
        {
            Fail("the install has no 'Kerbal X' craft in Ships/VAB");
            return;
        }
        flight.LaunchCraft(kerbal, SpawnSite.Pad);
        Next(Step.Launched);
    }

    // ---- rebind phase ------------------------------------------------------------------------------------------------------------

    private void BeginRebind(Boot flight)
    {
        var hud = flight.FlightHud!;
        var root = GetTree().Root;
        _navballPixelsBefore = hud.Navball!.GetGlobalRect().Size.X * root.GetFinalTransform().Scale.X;
        _visibleBefore = root.GetVisibleRect().Size;
        _report["scaleBefore"] = new Dictionary<string, object?>
        {
            ["navballPixels"] = _navballPixelsBefore, ["visibleRect"] = new[] { _visibleBefore.X, _visibleBefore.Y }, ["contentScaleFactor"] = root.ContentScaleFactor,
        };
        Shot("settings-flight-before.png");
        // The settings window from the flight menu's button.
        hud.RequestSettings();
        Next(Step.MenuOpened);
    }

    private void OnMenuOpened(Boot flight)
    {
        var window = flight.OpenSettingsWindow;
        Check(window is not null, "the flight menu's Settings button must open the settings window");
        if (window is null)
        {
            Finish();
            return;
        }
        _report["settingsPages"] = SettingsWindow.PageIds;
        Shot("settings-general.png");
        var general = window.General;
        _report["installShown"] = general.InstallText;
        _report["scaleSliderStart"] = general.ScaleSlider.Value;
        window.TabFor("controls").EmitSignal(BaseButton.SignalName.Pressed);
        _report["controlsRows"] = window.Controls.RowCount;
        window.Controls.RemapButtonFor("flight.throttle_up")!.EmitSignal(BaseButton.SignalName.Pressed);
        Next(Step.ControlsListening);
    }

    /// <summary>The last of the rebind phase: the UI scale slider moved to 150 % and let go (the window's content scale, the HUD's pixel size and the file must follow).</summary>
    private void BeginScale(Boot flight)
    {
        var window = flight.OpenSettingsWindow!;
        window.TabFor("general").EmitSignal(BaseButton.SignalName.Pressed);
        var general = window.General;
        general.ScaleSlider.Value = ScaleChosen;
        general.ScaleSlider.EmitSignal(Godot.Range.SignalName.ValueChanged, ScaleChosen);
        _report["scaleTextWhileDragging"] = general.ScaleText;
        general.ScaleSlider.EmitSignal(Slider.SignalName.DragEnded, true);
        // Plan 315: the master volume moved to 50 % and let go (the shared file must hold it; the effects and interface sliders keep their defaults).
        // Plan 477: the volumes are on the Audio page now.
        window.TabFor("audio").EmitSignal(BaseButton.SignalName.Pressed);
        var audio = window.Audio;
        audio.MasterSlider.Value = MasterChosen;
        audio.MasterSlider.EmitSignal(Godot.Range.SignalName.ValueChanged, MasterChosen);
        _report["masterTextWhileDragging"] = audio.MasterText;
        audio.MasterSlider.EmitSignal(Slider.SignalName.DragEnded, true);
        Check(window.CurrentPage == "audio" && SettingsWindow.PageIds.Contains("audio"),"the volume sliders must be on their own Audio page");
        Next(Step.ScaleApplied);
    }

    private void OnScaled(Boot flight)
    {
        var hud = flight.FlightHud!;
        var root = GetTree().Root;
        var after = hud.Navball!.GetGlobalRect().Size.X * root.GetFinalTransform().Scale.X;
        var visible = root.GetVisibleRect().Size;
        var stored = GameSettingsStore.Load(_gameSettings).Ui?.UiScale;
        var ratio = after / _navballPixelsBefore;
        _report["scaleAfter"] = new Dictionary<string, object?>
        {
            ["navballPixels"] = after, ["visibleRect"] = new[] { visible.X, visible.Y }, ["contentScaleFactor"] = root.ContentScaleFactor,
            ["navballPixelRatio"] = ratio, ["visibleWidthRatio"] = visible.X / _visibleBefore.X, ["storedUiScale"] = stored,
        };
        Check(Math.Abs(ratio - ScaleChosen) < 0.02, $"the HUD's pixel size must grow by {ScaleChosen}, grew by {ratio:F3}");
        Check(Math.Abs(_visibleBefore.X / visible.X - ScaleChosen) < 0.02, "the visible area must shrink by the scale");
        Check(stored is { } s && Math.Abs(s - ScaleChosen) < 1e-6, $"the shared file must hold the scale, holds {stored}");
        Shot("settings-ui-scale.png");
        // The window at 150 % must still fit the (now smaller) visible area: it is laid out against the visible rect.
        var panel = flight.OpenSettingsWindow!.PanelRect;
        _report["windowAtScale"] = new Dictionary<string, object?>
        {
            ["panelTop"] = panel.Position.Y, ["panelBottom"] = panel.End.Y, ["panelLeft"] = panel.Position.X, ["panelRight"] = panel.End.X,
            ["visibleWidth"] = visible.X, ["visibleHeight"] = visible.Y,
        };
        Check(panel.Position.Y >= 0 && panel.End.Y <= visible.Y + 0.5f && panel.Position.X >= 0 && panel.End.X <= visible.X + 0.5f, "the settings window must fit the visible area at 150 %");
        flight.CloseSettings();
        Next(Step.ScaleClosed);
    }

    private void OnControlsListening(Boot flight)
    {
        var controls = flight.OpenSettingsWindow!.Controls;
        _report["listeningAction"] = controls.Listening;
        _report["listeningKeyText"] = controls.KeyTextFor("flight.throttle_up");
        Check(controls.Listening == "flight.throttle_up", "Remap must start listening for throttle up");
        Check(controls.KeyTextFor("flight.throttle_up") == "Press a key...", "the listening row must say so");
        Shot("settings-controls-listening.png");
        FlowCheckInput.Key(Key.Y, true);
        FlowCheckInput.Key(Key.Y, false);
        Next(Step.ControlsBound);
    }

    private void OnControlsBound(Boot flight)
    {
        var controls = flight.OpenSettingsWindow!.Controls;
        var file = GameSettingsStore.Load(_gameSettings);
        _report["afterRebind"] = new Dictionary<string, object?>
        {
            ["listening"] = controls.Listening, ["keyText"] = controls.KeyTextFor("flight.throttle_up"), ["note"] = controls.NoteText,
            ["fileBinding"] = file.Controls is { } c && c.TryGetKeyName("flight.throttle_up", out var key) ? key : null,
            ["otherBindingsInFile"] = file.Controls?.Count,
        };
        Check(controls.Listening is null, "a captured key must end the listening");
        Check(controls.KeyTextFor("flight.throttle_up") == "Y", $"the row must show Y, shows '{controls.KeyTextFor("flight.throttle_up")}'");
        Check(file.Controls?.Bindings.GetValueOrDefault("flight.throttle_up") == "Y", "the shared file must hold flight.throttle_up = Y");
        Check(controls.NoteText.Contains("bound and saved", StringComparison.Ordinal), "the page must say the key was bound and saved");
        Check(flight.FlightKeys!.Bindings.Resolve("flight.throttle_up") == Key.Y, "the flight input must read the new key at once");
        // A conflict: throttle cut onto Stage's key.
        controls.RemapButtonFor("flight.throttle_cut")!.EmitSignal(BaseButton.SignalName.Pressed);
        Next(Step.ConflictListening);
    }

    private void OnConflictListening(Boot flight)
    {
        FlowCheckInput.Key(Key.Space, true);
        FlowCheckInput.Key(Key.Space, false);
        Next(Step.ConflictBound);
    }

    private void OnConflictBound(Boot flight)
    {
        var controls = flight.OpenSettingsWindow!.Controls;
        _report["conflictNote"] = controls.NoteText;
        Check(controls.NoteText.Contains("also bound to Stage", StringComparison.Ordinal), $"a key another flight action holds must be reported, note is '{controls.NoteText}'");
        Shot("settings-controls-conflict.png");
        // Put throttle cut back on its own key (dropping the override), then test that Escape cancels a rebinding without closing the window.
        _flow.Settings.Rebind("flight.throttle_cut", "X");
        controls.RemapButtonFor("flight.stage")!.EmitSignal(BaseButton.SignalName.Pressed);
        Next(Step.EscapeListening);
    }

    private void OnEscapeListening(Boot flight)
    {
        Check(flight.OpenSettingsWindow!.Controls.Listening == "flight.stage", "Remap must listen for Stage");
        FlowCheckInput.Key(Key.Escape, true);
        FlowCheckInput.Key(Key.Escape, false);
        Next(Step.EscapeCancelled);
    }

    private void OnEscapeCancelled(Boot flight)
    {
        var window = flight.OpenSettingsWindow;
        var file = GameSettingsStore.Load(_gameSettings);
        _report["afterEscape"] = new Dictionary<string, object?>
        {
            ["windowStillOpen"] = window is not null, ["listening"] = window?.Controls.Listening,
            ["stageOverride"] = file.Controls?.TryGetKeyName("flight.stage", out var k) == true ? k : null,
            ["throttleCutOverride"] = file.Controls?.TryGetKeyName("flight.throttle_cut", out var cut) == true ? cut : null,
        };
        Check(window is not null, "Escape while listening must not close the window");
        Check(window?.Controls.Listening is null, "Escape must end the listening");
        Check(file.Controls?.IsRemapped("flight.stage") != true, "Escape must not rebind Stage");
        Check(file.Controls?.IsRemapped("flight.throttle_cut") != true, "throttle cut must be back on its default");
        if (window is null)
        {
            Finish();
            return;
        }
        window.TabFor("graphics").EmitSignal(BaseButton.SignalName.Pressed);
        // 4x antialiasing and sun shadows through the page's own buttons.
        ((Button)window.Graphics.AntialiasingRow.GetChild(2)).EmitSignal(BaseButton.SignalName.Pressed);
        ((Button)window.Graphics.ShadowsRow.GetChild(GraphicsSettings.ShadowQualityMedium)).EmitSignal(BaseButton.SignalName.Pressed);
        // Plan 280: the shadow distance slider at its middle, which Apply stores as the shared setting and sets the sun at once.
        window.Graphics.ShadowDistanceSlider.Value = 0.5;
        // Plan 477: nothing is stored or applied before Apply; Apply does all of it together.
        var stored = GodotGraphicsSettings.FromHead(GameSettingsStore.Load(_gameSettings).HeadSection(GodotGraphicsSettings.HeadName));
        Check(window.Graphics.Pending && !window.Graphics.ApplyButton.Disabled, "a staged change must be pending and Apply enabled");
        Check(stored.Msaa != 4 && GetWindow().Msaa3D != Viewport.Msaa.Msaa4X, "before Apply neither the file nor the window may hold the staged antialiasing");
        window.Graphics.ApplyButton.EmitSignal(BaseButton.SignalName.Pressed);
        Check(!window.Graphics.Pending && window.Graphics.ApplyButton.Disabled, "after Apply nothing is pending and the button is disabled");
        Next(Step.GraphicsPage);
    }

    private void OnGraphics(Boot flight)
    {
        var window = flight.OpenSettingsWindow!;
        var file = GameSettingsStore.Load(_gameSettings);
        var godot = GodotGraphicsSettings.FromHead(file.HeadSection(GodotGraphicsSettings.HeadName));
        _report["graphics"] = new Dictionary<string, object?>
        {
            ["fileMsaa"] = godot.Msaa, ["fileShadows"] = godot.Shadows, ["windowMsaa3D"] = GetWindow().Msaa3D.ToString(), ["sunShadows"] = flight.SunShadows,
            ["unityGraphicsCategoryUntouched"] = file.Graphics is null || (file.Graphics.ResolutionWidth == 0 && file.Graphics.QualityLevel == GraphicsSettings.DefaultQualityLevel),
            ["fileShadowDistanceMetres"] = file.Graphics?.ShadowDistanceMetres, ["sunShadowDistanceMetres"] = flight.SunShadowDistance,
        };
        // Hand value: 50 + 4950 * 0.5^2 = 1287.5, rounded to 10 m by the shared slider rule.
        Check(file.Graphics is not null && System.Math.Abs(file.Graphics.ShadowDistanceMetres - MiddleShadowDistance) < 1e-6, "the shared graphics category must hold the shadow distance the slider middle means");
        Check(System.Math.Abs(flight.SunShadowDistance - MiddleShadowDistance) < 1e-3, "the sun must take the shadow distance at once");
        Check(godot.Msaa == 4 && godot.ShadowQuality == GraphicsSettings.ShadowQualityMedium, "the Godot section of the file must hold 4x antialiasing and the Medium shadow level");
        Check(GetWindow().Msaa3D == Viewport.Msaa.Msaa4X, "the window must apply 4x antialiasing at once");
        Check(flight.SunShadows, "the sun must cast shadows after the option is turned on");
        Shot("settings-graphics.png");
        CheckShadowLevels(flight, window);
        CheckQualityPresets(flight, window);
        ScrollGraphics(window, top: false);
        Next(Step.GraphicsScrolled);
    }

    private static void ScrollGraphics(SettingsWindow window, bool top)
    {
        Node? node = window.Graphics;
        while (node is not null && node is not ScrollContainer)
            node = node.GetParent();
        if (node is ScrollContainer scroll)
            scroll.ScrollVertical = top ? 0 : 100000;
    }

    /// <summary>Each shadow level's button must set the sun as the shared table says (on or off, cascades, map size, soft or hard) and write the level.</summary>
    private void CheckShadowLevels(Boot flight, SettingsWindow window)
    {
        var levels = new List<object?>();
        foreach (var level in new[] { GraphicsSettings.ShadowQualityOff, GraphicsSettings.ShadowQualityLow, GraphicsSettings.ShadowQualityHigh, GraphicsSettings.ShadowQualityMedium })
        {
            ((Button)window.Graphics.ShadowsRow.GetChild(level)).EmitSignal(BaseButton.SignalName.Pressed);
            window.Graphics.Apply();
            var profile = ShadowQualityRules.Profile(level);
            var sun = flight.Sun!;
            var fileLevel = GodotGraphicsSettings.FromHead(GameSettingsStore.Load(_gameSettings).HeadSection(GodotGraphicsSettings.HeadName)).ShadowQuality;
            levels.Add(new Dictionary<string, object?>
            {
                ["level"] = ShadowQualityRules.Names[level], ["fileLevel"] = fileLevel, ["sunShadows"] = sun.Shadows, ["cascades"] = sun.Cascades, ["mapTexels"] = sun.ShadowMapTexels,
                ["soft"] = sun.SoftShadows, ["distanceMetres"] = sun.ShadowDistance,
            });
            Check(fileLevel == level, $"level {level}: the file must hold the level, holds {fileLevel}");
            Check(sun.Shadows == profile.Enabled, $"level {level}: the sun's shadows must be {profile.Enabled}");
            if (!profile.Enabled)
                continue;
            Check(sun.Cascades == profile.Cascades, $"level {level}: cascades must be {profile.Cascades}, are {sun.Cascades}");
            Check(sun.ShadowMapTexels == profile.MapSizeTexels, $"level {level}: the map must be {profile.MapSizeTexels} texels");
            Check(sun.SoftShadows == profile.Soft, $"level {level}: soft must be {profile.Soft}");
            Check(System.Math.Abs(sun.ShadowDistance - MiddleShadowDistance) < 1e-3, $"level {level}: the shadow distance must stay {MiddleShadowDistance} m, is {sun.ShadowDistance}");
        }
        _report["shadowLevels"] = levels;
    }

    /// <summary>
    /// Each quality preset's button (plan 345) must write the preset and what it sets (shadow level, antialiasing, render scale), move the shadows and antialiasing rows to it, put the window's
    /// 3D render scale on it (FSR below 1) and put the terrain material's shader levels on the shared table's values.
    /// </summary>
    private void CheckQualityPresets(Boot flight, SettingsWindow window)
    {
        var presets = new List<object?>();
        foreach (var level in new[] { GraphicsQualityRules.Low, GraphicsQualityRules.Medium, GraphicsQualityRules.High })
        {
            ((Button)window.Graphics.QualityRow.GetChild(level)).EmitSignal(BaseButton.SignalName.Pressed);
            window.Graphics.Apply();
            var profile = GraphicsQualityRules.Profile(level);
            var file = GodotGraphicsSettings.FromHead(GameSettingsStore.Load(_gameSettings).HeadSection(GodotGraphicsSettings.HeadName));
            var scale = GetWindow().Scaling3DScale;
            var mode = GetWindow().Scaling3DMode;
            var lod = flight.TourTerrainShaderLevels();
            presets.Add(new Dictionary<string, object?>
            {
                ["preset"] = GraphicsQualityRules.Names[level], ["fileQuality"] = file.Quality, ["fileShadowLevel"] = file.ShadowQuality, ["fileRenderScale"] = file.RenderScale,
                ["windowScale"] = scale, ["scalingMode"] = mode.ToString(), ["sunShadows"] = flight.Sun!.Shadows, ["lodBias"] = lod?.LodBias, ["detailQuality"] = lod?.DetailQuality,
                ["fileMaxActiveLights"] = file.MaxActiveLights, ["vesselMaxActiveLights"] = flight.TourMaxActiveLights(),
            });
            // Plan 373: the preset's number of real part lights is written, shown in the page's row and handed to the vessel.
            Check(file.MaxActiveLights == profile.MaxLights, $"preset {level}: the file's maximum active lights must be {profile.MaxLights}, is {file.MaxActiveLights}");
            Check(flight.TourMaxActiveLights() == profile.MaxLights, $"preset {level}: the vessel's maximum active lights must be {profile.MaxLights}, is {flight.TourMaxActiveLights()}");
            var activeFill = UiKit.ButtonStyle(UiKit.ButtonLook.Active).BgColor;
            Check(window.Graphics.MaxLightsRow.GetChildren().OfType<Button>().ToList().FindIndex(b => b.GetThemeStylebox("normal") is StyleBoxFlat box && box.BgColor == activeFill) == GodotGraphicsSettings.MaxLightsOptions.ToList().IndexOf(profile.MaxLights),
                $"preset {level}: the maximum active lights row must show {profile.MaxLights}");
            Check(file.Quality == level, $"preset {level}: the file must hold the preset, holds {file.Quality}");
            Check(file.ShadowQuality == profile.ShadowQuality, $"preset {level}: the file's shadow level must be {profile.ShadowQuality}");
            Check(System.Math.Abs(file.RenderScale - profile.RenderScale) < 1e-6, $"preset {level}: the file's render scale must be {profile.RenderScale}");
            Check(System.Math.Abs(scale - profile.RenderScale) < 1e-4, $"preset {level}: the window's 3D scale must be {profile.RenderScale}, is {scale}");
            Check((profile.RenderScale < 0.999) == (mode == Viewport.Scaling3DModeEnum.Fsr), $"preset {level}: upscaling by FSR exactly when the scale is under 1");
            Check(flight.Sun!.Shadows == (profile.ShadowQuality != GraphicsSettings.ShadowQualityOff), $"preset {level}: the sun's shadows must follow the preset's level");
            Check(lod is not null && System.Math.Abs(lod.Value.LodBias - profile.LodBias) < 1e-4 && lod.Value.DetailQuality == profile.DetailQuality, $"preset {level}: the terrain shader levels must be the preset's");
        }
        _report["qualityPresets"] = presets;
        // Plan 373: a number picked in the row is stored and handed to the vessel, and the preset it came from is kept.
        ((Button)window.Graphics.MaxLightsRow.GetChild(1)).EmitSignal(BaseButton.SignalName.Pressed);
        window.Graphics.Apply();
        var chosen = GodotGraphicsSettings.FromHead(GameSettingsStore.Load(_gameSettings).HeadSection(GodotGraphicsSettings.HeadName));
        _report["maxActiveLightsPicked"] = chosen.MaxActiveLights;
        Check(chosen.MaxActiveLights == GodotGraphicsSettings.MaxLightsOptions[1], "picking the second option of the maximum active lights row must store it");
        Check(flight.TourMaxActiveLights() == GodotGraphicsSettings.MaxLightsOptions[1], "and hand it to the vessel");
        Check(chosen.Quality == GraphicsQualityRules.High, "and keep the preset it came from");
    }

    private (int Width, int Height) _resolutionBefore;
    private (int Width, int Height) _resolutionPicked;

    /// <summary>Picks a size other than the window's: the countdown must run out and put the old size back, nothing stored.</summary>
    private void BeginResolution(SettingsWindow window)
    {
        // A harness window is minimised (plan 311) and a minimised window does not take a new size, so it is shown for this step. It has the no-focus flag, so showing it takes no focus;
        // it is minimised again when the step ends.
        _wasMinimized = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Minimized;
        if (_wasMinimized)
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        Next(Step.ResolutionPrepared);
    }

    private bool _wasMinimized;

    private void PickResolution(SettingsWindow window)
    {
        var page = window.Graphics;
        _resolutionBefore = DisplayApplier.CurrentWindowSize();
        var index = -1;
        for (var i = 0; i < page.ResolutionSizes.Count; i++)
        {
            if (page.ResolutionSizes[i] != _resolutionBefore)
            {
                index = i;
                break;
            }
        }
        _report["resolutionList"] = page.ResolutionSizes.Select(r => ResolutionRules.Format(r.Width, r.Height)).ToArray();
        _report["resolutionBefore"] = ResolutionRules.Format(_resolutionBefore.Width, _resolutionBefore.Height);
        Check(index >= 0, "the picker must list a size other than the window's");
        if (index < 0)
        {
            GoToCache(window);
            return;
        }
        _resolutionPicked = page.ResolutionSizes[index];
        page.PickResolution(index);
        Check(page.ResolutionPending, "picking a size must start the countdown");
        var duringCountdown = DisplayApplier.CurrentWindowSize();
        _report["firstPick"] = new Dictionary<string, object?> { ["picked"] = ResolutionRules.Format(_resolutionPicked.Width, _resolutionPicked.Height), ["windowSize"] = ResolutionRules.Format(duringCountdown.Width, duringCountdown.Height), ["prompt"] = page.RevertPromptText };
        Check(duringCountdown == _resolutionPicked, $"the picked size must be applied while the countdown runs: window is {duringCountdown}, picked {_resolutionPicked}");
        Next(Step.ResolutionPicked);
    }

    private void OnResolutionExpired(Boot flight)
    {
        var page = flight.OpenSettingsWindow!.Graphics;
        var file = GodotGraphicsSettings.FromHead(GameSettingsStore.Load(_gameSettings).HeadSection(GodotGraphicsSettings.HeadName));
        var size = DisplayApplier.CurrentWindowSize();
        _report["afterExpiry"] = new Dictionary<string, object?>
        {
            ["windowSize"] = ResolutionRules.Format(size.Width, size.Height), ["pending"] = page.ResolutionPending, ["prompt"] = page.RevertPromptText, ["note"] = page.ResolutionNote,
            ["fileHasResolution"] = file.HasResolution,
        };
        Check(!page.ResolutionPending && page.RevertPromptText.Length == 0, "the countdown must have ended and closed its prompt");
        Check(size == _resolutionBefore, $"an unconfirmed size must be reverted: window is {size}, was {_resolutionBefore}");
        Check(!file.HasResolution, "an unconfirmed size must not be stored");
        // Pick it again and confirm.
        var index = -1;
        for (var i = 0; i < page.ResolutionSizes.Count; i++)
        {
            if (page.ResolutionSizes[i] == _resolutionPicked)
                index = i;
        }
        page.PickResolution(index);
        var applied = DisplayApplier.CurrentWindowSize();
        _report["pickedAgain"] = new Dictionary<string, object?> { ["windowSize"] = ResolutionRules.Format(applied.Width, applied.Height), ["prompt"] = page.RevertPromptText };
        Check(applied == _resolutionPicked, $"the picked size must be applied at once: window is {applied}, picked {_resolutionPicked}");
        Check(page.RevertPromptText.Contains("Reverting in 5", StringComparison.Ordinal), $"the prompt must open on 5 seconds, reads '{page.RevertPromptText}'");
        Next(Step.ResolutionAgain);
    }

    private void OnResolutionKept(Boot flight)
    {
        var window = flight.OpenSettingsWindow!;
        var page = window.Graphics;
        var file = GodotGraphicsSettings.FromHead(GameSettingsStore.Load(_gameSettings).HeadSection(GodotGraphicsSettings.HeadName));
        var size = DisplayApplier.CurrentWindowSize();
        _report["afterKeep"] = new Dictionary<string, object?>
        {
            ["windowSize"] = ResolutionRules.Format(size.Width, size.Height), ["pending"] = page.ResolutionPending, ["note"] = page.ResolutionNote,
            ["fileResolution"] = ResolutionRules.Format(file.ResolutionWidth, file.ResolutionHeight),
        };
        Check(size == _resolutionPicked, $"a kept size must stay: window is {size}, picked {_resolutionPicked}");
        Check(!page.ResolutionPending && page.RevertPromptText.Length == 0, "keeping must end the countdown and close the prompt");
        Check((file.ResolutionWidth, file.ResolutionHeight) == _resolutionPicked, "the kept size must be stored in the Godot section");
        Shot("settings-resolution-kept.png");
        // Put the window back on its first size (stored too, so a later settings change does not resize it) for the steps that measure the screen.
        _flow.Settings.SetGraphics(_flow.Settings.Graphics.WithResolution(_resolutionBefore.Width, _resolutionBefore.Height));
        DisplayApplier.ApplyWindowSize(_resolutionBefore.Width, _resolutionBefore.Height);
        if (_wasMinimized)
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Minimized);
        GoToCache(window);
    }

    private void GoToCache(SettingsWindow window)
    {
        // The cache page on the temp folder, with one file seeded so the table has something to show and clear.
        var meshes = Path.Combine(_cacheDir, "meshes");
        Directory.CreateDirectory(meshes);
        _cacheSeedFile = Path.Combine(meshes, "harness-seed.bin");
        File.WriteAllBytes(_cacheSeedFile, new byte[2048]);
        var terrain = Path.Combine(_cacheDir, "terrain", "harness");
        Directory.CreateDirectory(terrain);
        File.WriteAllBytes(Path.Combine(terrain, "0_1_0_0.chunk"), new byte[4392]);
        window.TabFor("cache").EmitSignal(BaseButton.SignalName.Pressed);
        window.Cache.Refresh();
        Next(Step.CachePage);
    }

    private void OnCache(Boot flight)
    {
        var cache = flight.OpenSettingsWindow!.Cache;
        _report["cachePage"] = new Dictionary<string, object?>
        {
            ["root"] = cache.RootText, ["meshes"] = cache.RowText("Meshes") is { } m ? new[] { m.Count, m.Size } : null,
            ["total"] = cache.RowText("Total") is { } t ? new[] { t.Count, t.Size } : null,
        };
        Check(string.Equals(Path.GetFullPath(cache.RootText), _cacheDir, StringComparison.OrdinalIgnoreCase), "the cache page must show the folder given with -cache");
        Check(cache.RowText("Meshes") is { Count: "1", Size: "2 KB" }, "the seeded 2 KB mesh file must read as 1 file, 2 KB");
        var rowCounts = new[] { "Meshes", "Textures", "Terrain", "Previews", "Index", "Other" }.Sum(n => int.TryParse(cache.RowText(n)?.Count, out var c) ? c : -1000000);
        _report["cacheRowsSum"] = new[] { rowCounts, int.TryParse(cache.RowText("Total")?.Count, out var tc) ? tc : -1 };
        Check(cache.RowText("Terrain") is { Count: "1" }, "the seeded terrain chunk must read as 1 file in its own row");
        Check(rowCounts == (int.TryParse(cache.RowText("Total")?.Count, out var totalCount) ? totalCount : -1), "the rows must add up to the total file count");
        Shot("settings-cache.png");
        cache.ClearButton.EmitSignal(BaseButton.SignalName.Pressed);
        _report["clearAfterOnePress"] = File.Exists(_cacheSeedFile);
        Check(File.Exists(_cacheSeedFile), "one press on Clear cache must only ask for confirmation");
        cache.ClearButton.EmitSignal(BaseButton.SignalName.Pressed);
        Next(Step.CacheCleared);
    }

    private void OnCacheCleared(Boot flight)
    {
        var cache = flight.OpenSettingsWindow!.Cache;
        _report["clearAfterTwoPresses"] = File.Exists(_cacheSeedFile);
        _report["cacheNoteAfterClear"] = cache.NoteText;
        Check(!File.Exists(_cacheSeedFile), "the second press must delete the cache");
        Check(cache.RowText("Meshes") is { Count: "0" }, "the table must read 0 meshes after the clear");
        BeginScale(flight);
    }

    /// <summary>The shared file as the Unity head reads it, after everything the phase changed.</summary>
    private void CheckFinalFile()
    {
        var file = GameSettingsStore.Load(_gameSettings);
        _report["finalFile"] = File.ReadAllText(_gameSettings);
        _report["unityReadsThrottleUp"] = ControlsRules.EffectiveKeyName(file.Controls, "flight.throttle_up");
        _report["unityReadsUiScale"] = file.Ui?.UiScale;
        _report["uiClicksPlayed"] = _flow.Flight?.Sound?.ShotsStarted;
        _report["unityReadsSound"] = file.Sound is { } snd ? new[] { snd.Master, snd.Effects, snd.Ui } : null;
        Check(file.Sound is { } sound && Math.Abs(sound.Master - MasterChosen) < 1e-6 && Math.Abs(sound.Effects - SoundSettings.DefaultEffects) < 1e-6 && Math.Abs(sound.Ui - SoundSettings.DefaultUi) < 1e-6, "the shared sound category must hold the master volume and the default effects and interface volumes");
        Check(ControlsRules.EffectiveKeyName(file.Controls, "flight.throttle_up") == "Y", "the shared controls category must read throttle up as Y");
        Check(ControlsRules.EffectiveKeyName(file.Controls, "flight.throttle_down") == "LeftCtrl", "an unchanged action must stay on its default");
        Check(file.Ui is { } ui && Math.Abs(ui.UiScale - ScaleChosen) < 1e-6, "the shared UI category must hold the scale");
        Check(file.Controls?.Count == 1, $"only the one real rebinding may be in the file, found {file.Controls?.Count}");
    }

    // ---- verify phase ------------------------------------------------------------------------------------------------------------

    private void BeginVerify(Boot flight)
    {
        var session = flight.Session!;
        _report["verifyBindingThrottleUp"] = flight.FlightKeys!.Bindings.Resolve("flight.throttle_up").ToString();
        _report["verifyThrottleAtStart"] = session.CurrentControls.Throttle;
        Check(flight.FlightKeys.Bindings.Resolve("flight.throttle_up") == Key.Y, "after a restart throttle up must be read as Y");
        // The old key first: Shift must not throttle.
        FlowCheckInput.Key(Key.Shift, true);
        Next(Step.VerifyThrottleShift);
    }

    private void OnVerifyShift(Boot flight)
    {
        var throttle = flight.Session!.CurrentControls.Throttle;
        FlowCheckInput.Key(Key.Shift, false);
        _report["throttleAfterHoldingShift"] = throttle;
        Check(throttle < 0.01, $"after the rebinding Shift must not throttle up, throttle is {throttle:F3}");
        FlowCheckInput.Key(Key.Y, true);
        Next(Step.VerifyThrottleY);
    }

    private void OnVerifyY(Boot flight)
    {
        var throttle = flight.Session!.CurrentControls.Throttle;
        FlowCheckInput.Key(Key.Y, false);
        _report["throttleAfterHoldingY"] = throttle;
        Check(throttle > 0.1, $"after the restart Y must throttle up, throttle is {throttle:F3}");
        Shot("settings-verify-flight.png");
        // Escape opens the pause menu (plan 279); its Settings button opens the settings, which must show Y for throttle up.
        FlowCheckInput.Key(Key.Escape, true);
        FlowCheckInput.Key(Key.Escape, false);
        Next(Step.VerifyEscape);
    }

    private bool _verifyMenuPressed;

    private void OnVerifyEscape(Boot flight)
    {
        if (!_verifyMenuPressed)
        {
            Check(flight.OpenPauseMenuWindow is not null, "Escape in flight must open the pause menu");
            flight.OpenPauseMenuWindow?.SettingsButton.EmitSignal(BaseButton.SignalName.Pressed);
            _verifyMenuPressed = true;
            _frames = 0;
            return;
        }
        if (_frames < 2)
            return;
        var window = flight.OpenSettingsWindow;
        Check(window is not null, "the pause menu's Settings button must open the settings window in flight");
        if (window is not null)
        {
            _report["verifyMasterSlider"] = window.Audio.MasterSlider.Value;
            Check(Math.Abs(window.Audio.MasterSlider.Value - MasterChosen) < 1e-6, "the restarted settings window must show the stored master volume");
            window.TabFor("controls").EmitSignal(BaseButton.SignalName.Pressed);
            _report["verifyKeyText"] = window.Controls.KeyTextFor("flight.throttle_up");
            Check(window.Controls.KeyTextFor("flight.throttle_up") == "Y", "the restarted settings window must show Y for throttle up");
            Shot("settings-verify-controls.png");
            // Plan 486: the pause menu that opened the settings is hidden while it is open (no buttons reading through the translucent panel) and comes back with it closed.
            _report["pauseMenuHiddenUnderSettings"] = flight.OpenPauseMenuWindow is { Visible: false };
            Check(flight.OpenPauseMenuWindow is { Visible: false }, "the pause menu must be hidden while the settings window it opened is open");
            flight.CloseSettings();
            Check(flight.OpenPauseMenuWindow is { Visible: true }, "the pause menu must be shown again when the settings window closes");
            _report["pauseMenuBackAfterClose"] = flight.OpenPauseMenuWindow is { Visible: true };
        }
        Finish();
    }

    // ---- bookkeeping -------------------------------------------------------------------------------------------------------------

    private void Shot(string name) => _flow.SaveShot(Path.Combine(_outDir, (_verify ? "verify-" : "") + name));

    private void Next(Step step)
    {
        _step = step;
        _frames = 0;
        _stepSeconds = 0;
    }

    private void Check(bool ok, string what)
    {
        if (!ok)
            _failures.Add(what);
    }

    private void Fail(string what)
    {
        _failures.Add(what);
        Finish();
    }

    private void Finish()
    {
        if (_step == Step.Finished)
            return;
        _step = Step.Finished;
        _report["totalSeconds"] = Math.Round(_seconds, 1);
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        var name = _verify ? "harness-settings-verify.json" : "harness-settings.json";
        File.WriteAllText(Path.Combine(_outDir, name), JsonSerializer.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] settings scenario ({(_verify ? "verify" : "rebind")}) {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
