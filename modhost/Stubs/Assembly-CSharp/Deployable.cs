// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

/// <summary>
/// Plan 1617 (ADR-020): the stock deployable-part base class, as a type a mod names (Near Future Solar's curved panel keeps its state in this class's
/// <c>DeployState</c>, modsigs). Only the enum is read. Values from the archived modder API reference's order [P].
/// </summary>
public partial class ModuleDeployablePart : PartModule
{
    public enum DeployState
    {
        RETRACTED = 0,
        EXTENDED = 1,
        RETRACTING = 2,
        EXTENDING = 3,
        BROKEN = 4,
    }

    public DeployState deployState;

    /// <summary>Plan 1634 (SystemHeat's radiators): how a deployable turns to follow. Names and order [H].</summary>
    public enum TrackingMode
    {
        SUN = 0,
        VESSEL = 1,
        NONE = 2,
    }

    [KSPField]
    public bool isTracking;

    [KSPField]
    public TrackingMode trackingMode = TrackingMode.SUN;

    [KSPField]
    public float trackingSpeed = 0.25f;
}

/// <summary>Plan 1617: the game's settings a mod reads (calendar: the stand-in's is the home world's day, as <c>KSPUtil</c>'s calendar).</summary>
public partial class GameSettings
{
    /// <summary>Plan 2027: every field of this class takes the install's settings.cfg value when it has the name, else the stock default written
    /// beside it (<c>GameSettingsValues</c>; the defaults are the reference install's values [C]).</summary>
    public static bool KERBIN_TIME = GameSettingsValues.Bool("KERBIN_TIME", true);

    /// <summary>Plan 1627: the app-window scale (SCANsat). The install's UI_SCALE_APPS, 1 there [C].</summary>
    public static float UI_SCALE_APPS = GameSettingsValues.Float("UI_SCALE_APPS", 1f);

    /// <summary>Plan 1646: the overall interface scale (the toolbar wrapper's tooltips). The install's UI_SCALE, 1 there [C].</summary>
    public static float UI_SCALE = GameSettingsValues.Float("UI_SCALE", 1f);

    /// <summary>Plan 1628: display settings ModuleManager reads and sets around its load. The install's FRAMERATE_LIMIT, 120 there [C] (plan 2027: was 60 [H]).</summary>
    public static int FRAMERATE_LIMIT = GameSettingsValues.Int("FRAMERATE_LIMIT", 120);

    /// <summary>The install's SYNC_VBL, 1 there [C].</summary>
    public static int SYNC_VBL = GameSettingsValues.Int("SYNC_VBL", 1);

    /// <summary>
    /// The terrain quality setting (0 to 3, the install's settings.cfg TERRAIN_SHADER_QUALITY, 0 there [C]). A planet-pack mod's loaders and its
    /// terrain setter branch on it; the host does not change it. Periapsis's own terrain detail is a separate setting (GraphicsQualityRules) and is not
    /// mapped onto this field: the field is the install's value, which the settings test checks.
    /// </summary>
    public static int TERRAIN_SHADER_QUALITY = GameSettingsValues.Int("TERRAIN_SHADER_QUALITY", 0);

    /// <summary>
    /// Writes the game's settings file. Nothing is written here: the install's settings belong to the head, and a mod's save of them does nothing
    /// [H: the stock write is not modelled].
    /// </summary>
    public static void SaveSettings()
    {
    }

    public static bool SIMULATE_IN_BACKGROUND = GameSettingsValues.Bool("SIMULATE_IN_BACKGROUND", true);

    /// <summary>Plan 1629: the ship sound volume (0 to 1; the head plays its own sounds). The install's SHIP_VOLUME, 0.5 there [C] (plan 2027: was 1 [H]).</summary>
    public static float SHIP_VOLUME = GameSettingsValues.Float("SHIP_VOLUME", 0.5f);

    /// <summary>Plan 1629: the warp-to-node margin, seconds. The install's WARP_TO_MANNODE_MARGIN, 60 there [C] (plan 2027: was 15 [P]).</summary>
    public static float WARP_TO_MANNODE_MARGIN = GameSettingsValues.Float("WARP_TO_MANNODE_MARGIN", 60f);

    /// <summary>Plan 1625: the modifier key (4 corpus DLLs): left Alt on Windows and Linux [P: the game's default binding].</summary>
    public static KeyBinding MODIFIER_KEY = new KeyBinding(UnityEngine.KeyCode.LeftAlt);

    /// <summary>Plan 1631 (Kerbal Actuators): the brake and vertical-translation keys [P: the game's default bindings; nothing is ever pressed here].</summary>
    public static KeyBinding BRAKES = new KeyBinding(UnityEngine.KeyCode.B);

    /// <summary>Plan 1634 (Firespitter): the throttle keys [P: the game's default bindings; nothing is pressed here].</summary>
    public static KeyBinding THROTTLE_UP = new KeyBinding(UnityEngine.KeyCode.LeftShift);

    public static KeyBinding THROTTLE_DOWN = new KeyBinding(UnityEngine.KeyCode.LeftControl);

    public static KeyBinding TRANSLATE_UP = new KeyBinding(UnityEngine.KeyCode.I);

    public static KeyBinding TRANSLATE_DOWN = new KeyBinding(UnityEngine.KeyCode.K);
}
