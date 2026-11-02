// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The one place the Godot head's look lives (plan 266, roadmap step 4 "Look"): palette, sizes, radii, font sizes, outline and glow.
/// Dark translucent near-black blue-grey panels, thin cyan outlines, a soft cyan glow on the active element, light text.
/// Nothing outside this class names a colour or a size; <see cref="UiKit"/> and the screens read from here. <see cref="Scale"/> is the
/// UI scale, one setting; <see cref="SetAccent"/> restyles everything that is built afterwards. The font is Godot's built-in default
/// (nothing is taken from the install).
/// </summary>
public static class UiTheme
{
    /// <summary>The UI scale. Every pixel size goes through <see cref="Px"/>.</summary>
    public static float Scale { get; private set; } = 1f;

    /// <summary>The scroll step every <c>ScrollContainer</c> uses at least (carried over from the Unity kit's <c>UiTheme.ScrollStep</c>).</summary>
    public const int ScrollStep = 300;

    // ---- palette ----

    /// <summary>The accent: outlines, glow, the active element.</summary>
    public static Color Accent { get; private set; } = new(0.30f, 0.86f, 0.95f);

    /// <summary>Panel fill, ~80 % opaque.</summary>
    public static Color PanelBg { get; } = new(0.04f, 0.06f, 0.09f, 0.80f);

    /// <summary>Plan 427: the fill of a building window, ~95 % opaque (see <see cref="UiKit.WindowStyle"/>).</summary>
    public static Color WindowBg { get; } = new(0.04f, 0.06f, 0.09f, 0.95f);

    /// <summary>A button or tile at rest.</summary>
    public static Color ControlBg { get; } = new(0.09f, 0.12f, 0.17f, 0.90f);

    /// <summary>A button under the pointer.</summary>
    public static Color ControlHover { get; } = new(0.13f, 0.19f, 0.26f, 0.95f);

    /// <summary>Plan 486: the fill of a tile that a contract asks to test (green instead of the normal blue), at rest and under the cursor.</summary>
    public static Color TestFill { get; } = new(0.10f, 0.36f, 0.17f, 0.92f);

    public static Color TestFillHover { get; } = new(0.14f, 0.46f, 0.22f, 0.95f);

    /// <summary>Light text.</summary>
    public static Color Text { get; } = new(0.93f, 0.96f, 1.0f);

    /// <summary>Captions, units.</summary>
    public static Color TextDim { get; } = new(0.62f, 0.69f, 0.76f);

    /// <summary>A disabled control's text and glyph.</summary>
    public static Color TextDisabled { get; } = new(0.36f, 0.40f, 0.45f);

    /// <summary>Good / on lamps.</summary>
    public static Color Good { get; } = new(0.40f, 0.92f, 0.52f);

    /// <summary>The wings/horizon marker and vessel diamond on the navball.</summary>
    public static Color Reticle { get; } = new(1.0f, 0.82f, 0.15f);

    /// <summary>The accent's outline: the accent itself, a little transparent.</summary>
    public static Color Outline => new(Accent.R, Accent.G, Accent.B, 0.85f);

    /// <summary>The accent's glow.</summary>
    public static Color Glow => new(Accent.R, Accent.G, Accent.B, 0.40f);

    /// <summary>The tint a hovered part is drawn with (plan 268): the accent, additive over the part's own materials.</summary>
    public static Color PartHighlight => new(Accent.R, Accent.G, Accent.B, 0.30f);

    /// <summary>Plan 1409: the tint of the part a resource transfer takes from (orange), additive over the part's own materials. [H] our choice.</summary>
    public static Color TransferFromTint => new(1.0f, 0.55f, 0.1f, 0.45f);

    /// <summary>Plan 1409: the tint of the part a resource transfer gives to (green). [H] our choice.</summary>
    public static Color TransferToTint => new(0.2f, 0.9f, 0.35f, 0.45f);

    /// <summary>The accent at a low fill, for an armed button.</summary>
    public static Color AccentFill => new(Accent.R * 0.35f, Accent.G * 0.35f, Accent.B * 0.35f, 0.92f);

    // ---- navball ----

    /// <summary>A dim (available but faded) button.</summary>
    public static Color DimModulate { get; } = new(1f, 1f, 1f, 0.45f);

    /// <summary>No tint.</summary>
    public static Color NoModulate { get; } = new(1f, 1f, 1f, 1f);

    /// <summary>The bezel's dark disc.</summary>
    public static Color BezelBg { get; } = new(0.03f, 0.04f, 0.06f, 0.92f);

    /// <summary>Tick marks on the bezel.</summary>
    public static Color BezelTick { get; } = new(0.62f, 0.72f, 0.80f, 0.85f);

    /// <summary>The throttle arc's empty track.</summary>
    public static Color GaugeTrack { get; } = new(0.20f, 0.26f, 0.33f, 0.8f);

    /// <summary>Marker tints, shape and brightness reinforcing each other (the Unity head's navball tints).</summary>
    public static Color MarkerPrograde { get; } = new(0.2f, 1f, 0.2f);
    public static Color MarkerRetrograde { get; } = new(0.6f, 1f, 0.6f);
    public static Color MarkerNormal { get; } = new(0.35f, 0.6f, 1f);
    public static Color MarkerRadial { get; } = new(0.2f, 0.85f, 0.95f);
    public static Color MarkerTarget { get; } = new(0.9f, 0.25f, 0.85f);
    public static Color MarkerManoeuvre { get; } = new(0.1f, 0.25f, 0.7f);

    // ---- staging, resources, warp (plan 267) ----

    /// <summary>Low / warning and danger text and bar tints.</summary>
    public static Color Warning { get; } = new(1.0f, 0.72f, 0.25f);
    public static Color Danger { get; } = new(1.0f, 0.38f, 0.34f);

    // ---- career (plan 427) ----

    /// <summary>A gain in funds, science or reputation (the same green as <see cref="Good"/>) and a loss (the same red as <see cref="Danger"/>), on every career screen.</summary>
    public static Color Gain => Good;
    public static Color Loss => Danger;

    /// <summary>The colour of a change by its tone (plan 427): gains green, losses red, no change dim.</summary>
    public static Color ToneColor(Periapsis.Sim.Presentation.CareerTone tone) => tone switch
    {
        Periapsis.Sim.Presentation.CareerTone.Gain => Gain,
        Periapsis.Sim.Presentation.CareerTone.Loss => Loss,
        _ => TextDim,
    };

    /// <summary>The colour of a toast by its message severity (plan 427): good news green, a warning amber, a critical loss red, plain information the text colour.</summary>
    public static Color SeverityColor(Periapsis.Sim.Messages.MessageSeverity severity) => severity switch
    {
        Periapsis.Sim.Messages.MessageSeverity.Good => Good,
        Periapsis.Sim.Messages.MessageSeverity.Warning => Warning,
        Periapsis.Sim.Messages.MessageSeverity.Critical => Danger,
        _ => Text,
    };

    /// <summary>Stage icon tints by state (the Unity tile builder's states): not fired, burning, fired and idle, dry, chute open.</summary>
    public static Color TintNotFired { get; } = new(0.62f, 0.68f, 0.74f);
    public static Color TintBurning { get; } = new(1.0f, 0.55f, 0.1f);
    public static Color TintFiredIdle { get; } = new(0.92f, 0.86f, 0.3f);
    public static Color TintDry { get; } = new(0.85f, 0.42f, 0.42f);
    public static Color TintChuteOpen { get; } = new(0.4f, 0.92f, 0.52f);

    /// <summary>Plan 693: a chute not yet out, by how safe it is to open now (the install shows it as the icon's background).</summary>
    public static Color TintChuteSafe { get; } = new(0.4f, 0.92f, 0.52f);
    public static Color TintChuteRisky { get; } = new(0.98f, 0.82f, 0.2f);
    public static Color TintChuteUnsafe { get; } = new(0.95f, 0.3f, 0.3f);

    /// <summary>The fill tint of a resource row's bar and icon: solid fuel orange, liquid fuel cyan, oxidizer grey, electric charge green; anything else the accent.</summary>
    public static Color ResourceTint(string resourceName) => resourceName switch
    {
        "SolidFuel" => new Color(1.0f, 0.62f, 0.22f),
        "LiquidFuel" => new Color(0.30f, 0.86f, 0.95f),
        "Oxidizer" => new Color(0.72f, 0.76f, 0.80f),
        "ElectricCharge" => new Color(0.45f, 0.92f, 0.45f),
        _ => Accent,
    };

    /// <summary>A thin divider line inside a pill.</summary>
    public static Color Divider { get; } = new(0.62f, 0.72f, 0.80f, 0.35f);

    /// <summary>The tint of a monochrome tool icon: light at rest, dim when disabled.</summary>
    public static Color IconTint { get; } = new(0.86f, 0.92f, 0.98f);

    // ---- sizes (unscaled pixels; use Px) ----

    public const float BallDiameter = 190f;
    public const float BezelWidth = 22f;
    public const float OutlineWidth = 1.5f;
    public const float GlowSize = 8f;
    public const float CornerRadius = 10f;
    public const float PillRadius = 100f;
    public const float PanelPadding = 10f;
    public const float Gap = 6f;
    public const float ButtonHeight = 30f;
    public const float ButtonWidth = 44f;
    public const float BarHeight = 4f;
    public const float ThrottleArcWidth = 5f;
    public const float ReticleHalfWidth = 34f;
    public const float MarkerSize = 0.26f; // in ball radii (the symbols are quads in the ball's own space)
    public const float Margin = 18f;

    /// <summary>Plan 427: how far down a building window starts (below the career bar at the top centre: margin, the bar's height, a gap), unscaled pixels.</summary>
    public const float WindowTopInset = 78f;
    public const float NavballSideWidth = 170f;
    public const float NavballTopSpace = 22f;
    public const float NavballBottomSpace = 26f;
    public const float HeadingPillWidth = 78f;
    public const float ModeChipOffset = 28f;
    public const float ReadoutOffset = 14f;
    public const float ThrottleLabelGap = 2f;
    public const float ChipHeightFraction = 0.35f; // of the bezel radius, above the centre
    public const float ReadoutHeightFraction = 0.45f; // of the bezel radius, below the centre
    public const float BallGlowGap = 1f;
    public const float TickInset = 3f;
    public const float TickMajorLength = 9f;
    public const float TickMinorLength = 6f;
    public const float TickMajorWidth = 1.6f;
    public const float TickMinorWidth = 1f;
    public const float ReticleLineWidth = 2.5f;
    public const float ReticleGap = 8f;
    public const float ReticleDrop = 7f;
    public const float ReticleDiamond = 6f;
    public const float ThrottleArcMarginRadians = 0.35f;
    public const float AltitudePanelWidth = 230f;
    public const float StatusPanelWidth = 150f;
    /// <summary>The scale an icon SVG (64 units) is rasterised at, so it stays sharp on a larger UI scale.</summary>
    public const float IconRasterScale = 1.0f;
    public const float TileSize = 28f;
    public const float TileGap = 4f;
    public const float TileRadius = 6f;
    public const float StageCardWidth = 224f;
    public const float StageTitleWidth = 84f;
    /// <summary>Plan 321: the narrowest a stage card may be made to keep the centre clear.</summary>
    public const float StageCardMinWidth = 150f;
    public const float StageCardGap = 4f;
    public const float StageCardHeight = 44f;
    public const float WarpButtonWidth = 26f;
    public const float WarpButtonHeight = 24f;
    public const float WarpIconSize = 14f;
    public const float RailButtonWidth = 58f;
    public const float RailButtonHeight = 50f;
    public const float RailIconSize = 22f;
    public const float ResourcesPanelWidth = 270f;
    /// <summary>Where the resources panel starts from the top: below the altitude readout.</summary>
    public const float ResourcesPanelTop = 118f;
    public const float ResourceIconSize = 14f;
    public const float ResourceRowGap = 8f;
    /// <summary>How long a refused warp rate stays on the bar, in seconds.</summary>
    public const float WarpRefusedShownSeconds = 3f;
    /// <summary>The right-hand column: the stage stack sits this far left of the tool rail, and the bar under it.</summary>
    public const float StackBottomSpace = 70f;
    public const float BorderIdleAlpha = 0.35f;
    public const float BorderHoverAlpha = 0.9f;

    // ---- part windows, messages, heat (plan 268) ----

    public const float WindowWidth = 360f;
    /// <summary>How far a new part window opens right of and below the click, in pixels.</summary>
    public const float WindowOpenOffset = 12f;
    public const float WindowSectionGap = 6f;
    public const float ActionButtonHeight = 28f;
    public const float SliderHeight = 18f;

    /// <summary>Plan 447: one slot of an inventory in a part window (a tile that shows what it holds and takes a drop), unscaled pixels.</summary>
    public const float InventoryCellWidth = 78f, InventoryCellHeight = 44f;

    /// <summary>Minimum width of a difficulty option slider (plan 402).</summary>
    public const float SliderWidth = 150f;
    public const float SliderTrackHeight = 6f;
    public const float SliderGrabberSize = 14f;
    /// <summary>The width of the percent readout beside the thrust slider.</summary>
    public const float SliderValueWidth = 44f;
    public const float TitleButtonWidth = 34f;
    /// <summary>The longest a click may take, in seconds, and the furthest it may move, in pixels, to count as a click and not a camera drag.</summary>
    public const float ClickSeconds = 0.3f;
    public const float ClickPixels = 5f;
    public const float ToastWidth = 330f;
    /// <summary>Where the message stack starts from the top: below the status readout.</summary>
    public const float ToastTop = 124f;
    /// <summary>Plan 272: width of the boot screens' panel (the path picker and the start menu), and the height of the game and save-point lists.</summary>
    public const float MenuWidth = 640f;
    public const float MenuListHeight = 220f;
    public const float MenuButtonHeight = 36f;
    public const float ToastFadeSeconds = 0.5f;
    public const float HeatWidth = 300f;
    /// <summary>Where the heat indicator starts from the top: under the altitude readout.</summary>
    public const float HeatTop = 114f;
    public const float HeatBarHeight = 6f;

    // ---- map view (plan 269) ----

    /// <summary>A body's own orbit round its parent.</summary>
    public static Color MapBodyOrbit { get; } = new(0.40f, 0.60f, 1.0f, 0.60f);
    /// <summary>The vessel's path about its current body.</summary>
    public static Color MapVesselOrbit { get; } = new(1.0f, 1.0f, 0.30f, 0.85f);
    /// <summary>The patched segment about the body the path enters.</summary>
    public static Color MapPatch { get; } = new(1.0f, 0.40f, 0.15f, 0.90f);
    /// <summary>The transfer arc after leaving a sphere of influence.</summary>
    public static Color MapEscape { get; } = new(0.85f, 0.45f, 1.0f, 0.90f);
    public static Color MapPeriapsis { get; } = new(1.0f, 0.55f, 0.10f);
    public static Color MapApoapsis { get; } = new(0.20f, 0.75f, 1.0f);

    /// <summary>Plan 739: the relative ascending and descending node markers of the orbit against the target's.</summary>
    public static Color MapRelativeAscending { get; } = new(0.55f, 0.95f, 0.45f);

    public static Color MapRelativeDescending { get; } = new(0.95f, 0.65f, 0.30f);

    /// <summary>Plan 384: the sphere-of-influence entry marker of an encounter patch.</summary>
    public static Color MapEncounterMarker { get; } = new(0.45f, 0.95f, 0.55f);

    /// <summary>Plan 384: the sphere-of-influence exit marker of an encounter patch.</summary>
    public static Color MapEscapeMarker { get; } = new(0.95f, 0.80f, 0.30f);
    /// <summary>The vessel's own dot.</summary>
    public static Color MapVessel { get; } = new(1.0f, 1.0f, 0.55f);

    /// <summary>Plan 416: the target's dot and name in the map, the target readout's title and the target marker's tint.</summary>
    public static Color MapTarget { get; } = new(1.0f, 0.45f, 0.90f);

    /// <summary>Plan 416: the closest-approach markers (the vessel's side and the target's side).</summary>
    public static Color MapClosestApproach { get; } = new(1.0f, 0.70f, 0.95f);

    /// <summary>Plan 416: another vessel's dot in the flight map.</summary>
    public static Color MapOtherVessel { get; } = new(0.78f, 0.80f, 0.62f);

    /// <summary>Plan 416: the orbit line of the target vessel.</summary>
    public static Color MapTargetOrbit { get; } = new(1.0f, 0.45f, 0.90f, 0.75f);

    /// <summary>Plan 426: the ghost orbit a contract asks for, its markers, a survey waypoint and the body an accepted contract is about (amber, apart from the vessel, target and manoeuvre colours).</summary>
    public static Color MapContract { get; } = new(1.0f, 0.78f, 0.25f);

    /// <summary>Plan 426: the ghost orbit's line, a little transparent.</summary>
    public static Color MapContractOrbit { get; } = new(1.0f, 0.78f, 0.25f, 0.85f);

    /// <summary>Plan 426: the ghost orbit and its markers while the vessel meets the orbit.</summary>
    public static Color MapContractMatched { get; } = new(0.40f, 0.92f, 0.52f, 0.95f);

    /// <summary>Plan 484: the outline round the survey waypoints of the contract that was chosen (cyan, apart from the contract amber and the target pink).</summary>
    public static Color MapWaypointHighlight { get; } = new(0.30f, 0.90f, 1.0f);

    /// <summary>Plan 484: a waypoint of an offered (not yet accepted) contract in the tracking station: the contract colour, dimmer.</summary>
    public static Color MapContractOffered { get; } = new(1.0f, 0.78f, 0.25f, 0.55f);

    /// <summary>Plan 484: a launch site's dot and name in the tracking station.</summary>
    public static Color MapLaunchSite { get; } = new(0.72f, 0.90f, 0.62f);

    /// <summary>Plan 484: a filled difficulty star.</summary>
    public static Color Star { get; } = new(1.0f, 0.82f, 0.25f);

    /// <summary>Plan 426: the reputation arrow after a loss.</summary>
    public static Color Bad { get; } = new(1.0f, 0.42f, 0.38f);
    /// <summary>Alpha multiplier of an orbit line dimmed because it is the focused body's own.</summary>
    public const float MapDimmedAlpha = 0.2f;
    /// <summary>Orbit line widths in screen pixels (at scale 1).</summary>
    public const float MapBodyOrbitWidth = 2f;
    public const float MapVesselOrbitWidth = 2.5f;
    /// <summary>Diameter of the Ap/Pe/vessel dots in pixels.</summary>
    public const float MapDotSize = 9f;

    /// <summary>Plan 636: the half-length of a contract orbit's direction chevron, unscaled pixels. [H]</summary>
    public const float MapChevronPixels = 9f;
    /// <summary>A body is never drawn smaller than this fraction of the camera distance (so a far moon is still a dot).</summary>
    public const float MapMinBodyFraction = 0.006f;
    /// <summary>How near, in pixels, a click must be to a body or the vessel to focus it.</summary>
    public const float MapFocusClickPixels = (float)Periapsis.Sim.Presentation.MapCameraRules.FocusClickPixels;
    /// <summary>Longest gap between two clicks that make a double click, in seconds, and the furthest the two may be apart, in pixels.</summary>
    public const float MapDoubleClickSeconds = (float)Periapsis.Sim.Presentation.MapCameraRules.DoubleClickSeconds;
    public const float MapDoubleClickPixels = (float)Periapsis.Sim.Presentation.MapCameraRules.DoubleClickPixels;
    /// <summary>The map camera's turn per pixel dragged, in radians.</summary>
    public const float MapRadiansPerPixel = 0.005f;
    /// <summary>The focus caption's left edge: right of the hold-button column.</summary>
    public const float MapCaptionLeft = 100f;

    // ---- tracking station (plan 334) ----

    /// <summary>The map's dots for the other vessels of the station, by class: craft, debris, person, flag.</summary>
    public static Color StationCraft { get; } = new(1.0f, 1.0f, 0.55f);
    public static Color StationDebris { get; } = new(0.62f, 0.62f, 0.66f);
    public static Color StationCrew { get; } = new(0.55f, 1.0f, 0.65f);
    public static Color StationFlag { get; } = new(1.0f, 0.62f, 0.62f);
    /// <summary>Alpha multiplier of the orbit lines of the vessels that are not the selected one.</summary>
    public const float StationOtherOrbitAlpha = 0.45f;
    /// <summary>Width of the lines of vessels that are not the selected one, as a fraction of the selected one's.</summary>
    public const float StationOtherOrbitWidth = 0.6f;
    /// <summary>The station's side panels' width, the bodies strip's height and the list's row height, in pixels at scale 1.</summary>
    public const float StationPanelWidth = 340f;
    public const float StationInfoWidth = 320f;
    public const float StationRowHeight = 46f;
    /// <summary>The list's height as a fraction of the screen's.</summary>
    public const float StationListHeightFraction = 0.55f;

    // ---- manoeuvres (plan 270) ----

    /// <summary>The planned orbit after a node, the patch it enters and its transfer arc (the Unity head's cyans).</summary>
    public static Color MapGhost { get; } = new(0.0f, 1.0f, 1.0f, 0.80f);
    public static Color MapGhostPatch { get; } = new(0.0f, 0.7f, 0.7f, 0.60f);
    public static Color MapGhostTransfer { get; } = new(0.5f, 1.0f, 1.0f, 0.70f);
    /// <summary>A node's dot: unselected blue, the selected one green; the burn arrow orange; the preview dot where a click would put a node.</summary>
    /// <summary>Plan 386: the landing cross of the vessel's own path (red) and of a planned node's path (lighter); the cross's half size and stroke width.</summary>
    public static Color MapLanding { get; } = new(1.0f, 0.15f, 0.15f);
    public static Color MapLandingNode { get; } = new(1.0f, 0.62f, 0.62f);
    public const float MapLandingCrossHalf = 7f;
    public const float MapLandingCrossWidth = 2.5f;
    public static Color MapNode { get; } = new(0.2f, 0.5f, 1.0f);
    public static Color MapNodeSelected { get; } = new(0.0f, 1.0f, 0.0f);
    public static Color MapBurnArrow { get; } = new(1.0f, 0.7f, 0.0f);
    public static Color MapNodePreview { get; } = new(1.0f, 1.0f, 1.0f, 0.55f);
    /// <summary>The Δv axes: prograde, normal, radial.</summary>
    public static Color DeltaVPrograde { get; } = new(0.35f, 0.8f, 1.0f);
    public static Color DeltaVNormal { get; } = new(0.75f, 0.5f, 1.0f);
    public static Color DeltaVRadial { get; } = new(1.0f, 0.8f, 0.3f);
    /// <summary>The burn bar's bands: the active stage, what later stages supply, the shortfall.</summary>
    public static Color BurnActive => Accent;
    public static Color BurnLater => Warning;
    public static Color BurnShort => Danger;
    /// <summary>Plan 385: the colour of one stage's band in the burn bar and the timer arc, by stage number (so a stage keeps its colour while the stages before it are dropped); the shortfall band is <see cref="BurnShort"/>.</summary>
    public static Color BurnStageColour(int stage) => stage < 0 ? BurnShort : BurnStagePalette[stage % BurnStagePalette.Length];
    private static readonly Color[] BurnStagePalette =
    {
        new(0.30f, 0.65f, 1.00f), new(0.35f, 0.85f, 0.45f), new(1.00f, 0.75f, 0.20f),
        new(0.80f, 0.50f, 1.00f), new(0.25f, 0.85f, 0.85f), new(1.00f, 0.55f, 0.35f),
    };
    /// <summary>Diameter of a node's dot and of the preview dot, in pixels.</summary>
    public const float MapNodeDotSize = 12f;
    public const float MapNodePreviewDotSize = 7f;
    /// <summary>How near, in pixels, the pointer must be to a node's dot to pick it, and to an orbit line to place a node on it.</summary>
    public const float MapNodePickPixels = 14f;
    public const float MapLinePickPixels = 30f;
    /// <summary>How far the pointer may move, in pixels, for a press to still be a click (and not the start of a drag).</summary>
    public const float MapClickSlopPixels = 7.5f;
    /// <summary>The burn arrow's length and width on screen, in pixels, and its head's size.</summary>
    public const float MapBurnArrowLength = 44f;
    public const float MapBurnArrowWidth = 2.5f;
    public const float MapBurnArrowHead = 9f;

    // ---- communication network (plan 429) ----

    /// <summary>
    /// The network overlay's link lines by strength band (a ramp from red through amber to green <c>[VERIFY by a screenshot of the original]</c>), the dim line of a pair a body blocks, and the
    /// dots of a ground station and of a vessel at a link's end.
    /// </summary>
    public static Color NetWeak { get; } = new(1.0f, 0.36f, 0.30f, 0.90f);
    public static Color NetFair { get; } = new(1.0f, 0.80f, 0.25f, 0.90f);
    public static Color NetStrong { get; } = new(0.40f, 0.92f, 0.52f, 0.90f);
    public static Color NetBlocked { get; } = new(0.62f, 0.66f, 0.72f, 0.40f);
    public static Color NetStation { get; } = new(0.55f, 0.85f, 1.0f);

    /// <summary>The overlay's line widths in pixels: a link, a link on the active vessel's path (thicker), a blocked pair; the dash and gap of a blocked pair; a station's and a relay's dot.</summary>
    public const float NetLineWidth = 1.5f;
    public const float NetPathWidth = 3.0f;
    public const float NetBlockedWidth = 1.0f;
    public const float NetDash = 6f;
    public const float NetStationDot = 7f;
    public const float NetRelayDot = 7f;

    /// <summary>The signal indicator's bars (plan 429): width and the shortest and tallest bar's height in pixels, the gap between bars.</summary>
    public const float SignalBarWidth = 5f;
    public const float SignalBarMinHeight = 6f;
    public const float SignalBarMaxHeight = 18f;
    public const float SignalBarGap = 2f;

    /// <summary>The signal tint of a band, as the overlay's lines and the indicator's bars use it.</summary>
    public static Color NetBand(Periapsis.Sim.CommNet.SignalBand band) => band switch
    {
        Periapsis.Sim.CommNet.SignalBand.Weak => NetWeak,
        Periapsis.Sim.CommNet.SignalBand.Fair => NetFair,
        _ => NetStrong,
    };

    public const float ManoeuvrePanelWidth = 310f;
    public const float ManoeuvrePanelTop = 130f;
    public const float DeltaVHandleWidth = 44f;
    public const float DeltaVHandleHeight = 32f;
    /// <summary>How far a handle must be pulled, in pixels, before the press is a drag and not a click.</summary>
    public const float DeltaVDragSlopPixels = 5f;
    public const float NodeRowHeight = 44f;
    public const float ContextMenuWidth = 150f;
    /// <summary>How far the context menu opens right of and below the click, in pixels.</summary>
    public const float ContextMenuOffset = 12f;

    /// <summary>Plan 384: width of the popup a click on an orbit path opens (Warp here, Add manoeuvre node).</summary>
    public const float PathMenuWidth = 190f;

    /// <summary>Plan 416: the target menu (title and its buttons).</summary>
    public const float TargetMenuWidth = 210f;
    /// <summary>The width of a Δv axis's value readout, and the half-angle of the burn arrow's head in radians.</summary>
    public const float ManoeuvreValueWidth = 64f;
    public const float MapBurnArrowHeadAngle = 0.45f;
    /// <summary>Plan 321: the burn readout's lines (cues, countdown, burn time) sit right of the navball under the vertical-velocity readout; this is their box height.</summary>
    public const float BurnBarHeight = 76f;
    /// <summary>Width of the readout boxes right of the navball (burn text, target, landing).</summary>
    public const float BurnBarTextWidth = 124f;

    // ---- HUD layout (plan 321) ----

    /// <summary>The screen centre is the focus of the spacecraft: no HUD panel enters this central share of the viewport's width and height (the navball, anchored to the bottom, is the one instrument that may).</summary>
    public const float CentreClearWidthFraction = 0.30f;
    public const float CentreClearHeightFraction = 0.40f;

    /// <summary>The smallest screen, in unscaled pixels (the viewport divided by the UI scale), the HUD is laid out for without its panels overlapping; below it the layout still keeps the centre clear but panels may meet.</summary>
    public const float HudMinLogicalWidth = 960f;
    public const float HudMinLogicalHeight = 540f;

    /// <summary>The central rectangle (in viewport pixels) the HUD keeps clear.</summary>
    public static Rect2 CentreClearRegion(Vector2 viewport) =>
        new((viewport.X - viewport.X * CentreClearWidthFraction) * 0.5f, (viewport.Y - viewport.Y * CentreClearHeightFraction) * 0.5f, viewport.X * CentreClearWidthFraction, viewport.Y * CentreClearHeightFraction);

    /// <summary>How far left of the screen centre the navball's centre sits, in unscaled pixels.</summary>
    public const float NavballShiftLeft = 150f;

    /// <summary>The burn-timer arc on the navball's right bezel (mirrors the throttle arc on the left): the fill colour.</summary>
    public static Color BurnArc => Warning;

    /// <summary>The time-warp bar: the rate label's fixed width (so the buttons do not move as the rate changes) and the widest the bar may be (the harness holds to it).</summary>
    public const float WarpLabelWidth = 92f;
    public const float WarpBarMaxWidth = 190f;

    // ---- hub, craft picker, settings (plan 273) ----

    /// <summary>The craft picker's panel width, and the height of its list before it scrolls.</summary>
    public const float PickerWidth = 520f;

    /// <summary>Width of the pause menu (plan 279).</summary>
    public const float PauseMenuWidth = 320f;

    /// <summary>Width of the flight-end report, unscaled pixels (the Unity report's own 420).</summary>
    public const float FlightReportWidth = 420f;
    public const float PickerListHeight = 300f;
    /// <summary>What the picker needs besides its list: the title, the line, the dividers, Cancel and the panel's padding.</summary>
    public const float PickerChrome = 190f;
    /// <summary>The settings window's width and the height of the page below its tabs.</summary>
    public const float SettingsWidth = 700f;

    /// <summary>Width of the debug window's content (plan 332).</summary>
    public const float DebugWindowWidth = 330f;
    public const float SettingsPageHeight = 380f;
    /// <summary>What the settings window needs besides its page: the header, the tabs, the dividers and the panel's padding.</summary>
    public const float SettingsChrome = 120f;
    /// <summary>A settings row: a caption on the left, the control on the right.</summary>
    public const float SettingsRowHeight = 30f;
    public const float SettingsCaptionWidth = 230f;
    public const float SettingsKeyWidth = 120f;
    public const float SettingsButtonWidth = 96f;
    /// <summary>The flight menu pill (Space Centre, Settings) sits this far from the left edge: right of the status readout.</summary>
    /// <summary>The vessel editor's panels (plan 274): the catalogue on the left, the top bar, the symmetry bar and the status line.</summary>
    public const float EditorCatalogueWidth = 420f;
    /// <summary>The catalogue's category icon bar (plan 317): square icon buttons left of the part tiles; a part tile is a preview over its name.</summary>
    public const float EditorIconButton = 40f;
    public const float EditorTileWidth = 104f;
    public const float EditorTilePreview = 92f;
    public const int EditorTileColumns = 3;
    public const float EditorCatalogueTop = 136f; // plan 485: below the craft summary pill (62 to about 130)
    public const float EditorRowHeight = 28f;
    public const float EditorTopBarTop = 12f;
    public const float EditorNameFieldWidth = 170f;
    public const float EditorButtonWidth = 84f;
    public const float EditorSymmetryBottom = 52f;
    public const float EditorStatusBottom = 14f;
    /// <summary>The staging column and the crew window (plan 275): the column on the right edge under the top bar, a chip is one part in a stage card, the crew window sits left of the column.</summary>
    public const float EditorStagingWidth = 340f;
    public const float EditorStagingTop = 136f; // plan 485: below the career bar
    public const float EditorChipHeight = 24f;
    public const float EditorCrewWidth = 340f;
    public const float EditorCrewListHeight = 320f;

    /// <summary>The Place, Move and Rotate strip (plan 276), centred under the top bar.</summary>
    public const float EditorToolStripTop = 62f;
    /// <summary>The offset gizmo (plan 276): the colour of each axis (X, Y, Z), the handle cluster's size as a fraction of its distance from the camera (clamped), and the arrow and ring proportions in cluster units.</summary>
    public static Color GizmoX { get; } = new(0.95f, 0.26f, 0.24f);
    public static Color GizmoY { get; } = new(0.34f, 0.90f, 0.38f);
    public static Color GizmoZ { get; } = new(0.30f, 0.52f, 1.00f);
    public const float GizmoDistanceFraction = 0.12f;
    public const float GizmoMinScale = 0.35f;
    public const float GizmoMaxScale = 8f;
    public const float GizmoShaftRadius = 0.04f;
    public const float GizmoShaftLength = 0.9f;
    public const float GizmoHeadSize = 0.16f;
    public const float GizmoRingRadius = 0.85f;
    public const float GizmoRingThickness = 0.045f;
    /// <summary>Where the cluster sits: past the part's box by this factor, along the diagonal away from it, so it stands clear of the stack.</summary>
    public const float GizmoClearance = 1.3f;

    /// <summary>The hub's title pill, and how far under the cursor the facility label opens.</summary>
    public const float HubLabelOffset = 18f;
    public const float HubNoticeBottom = 56f;

    /// <summary>Plan 427: the height of a one-line notice, unscaled pixels: the notice's bottom edge is where a one-line notice always was, and a longer one grows up from it.</summary>
    public const float HubNoticeLine = 44f;
    /// <summary>The tint a hovered facility is drawn with: the accent, additive (the part highlight's look).</summary>
    public static Color FacilityHighlight => new(Accent.R, Accent.G, Accent.B, 0.22f);
    /// <summary>The dim behind a modal window.</summary>
    public static Color ModalDim { get; } = new(0.0f, 0.0f, 0.0f, 0.45f);

    // ---- text ----

    /// <summary>The start menu's title (plan 272).</summary>
    public const int FontTitle = 34;
    public const int FontCaption = 11;
    public const int FontBody = 15;
    public const int FontValue = 26;
    public const int FontHeading = 18;
    public const int FontChip = 13;
    public const int FontButton = 12;
    public const int FontTile = 10;
    public const int FontRate = 11;

    /// <summary>Sets the UI scale (1 = reference). Call before the UI is built.</summary>
    public static void SetScale(float scale) => Scale = Mathf.Clamp(scale, 0.5f, 3f);

    /// <summary>Sets the accent colour. Call before the UI is built; everything built afterwards follows.</summary>
    public static void SetAccent(Color accent) => Accent = accent;

    /// <summary>A pixel size at the current UI scale.</summary>
    public static float Px(float unscaled) => unscaled * Scale;

    /// <summary>A pixel size at the current UI scale, rounded.</summary>
    public static int PxI(float unscaled) => Mathf.RoundToInt(unscaled * Scale);
}
