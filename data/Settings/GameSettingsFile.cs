// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// Root object of <c>%AppData%/Periapsis/settings.json</c> — one key per settings category.
/// </summary>
/// <remarks>
/// Deliberately separate from <see cref="Periapsis.Data.Content.ContentRootSettingsStore"/>, which
/// owns <c>content-root.json</c>. That file records where the game's content lives and has to be
/// readable before anything else can start; this one holds player preferences, which are safe to lose
/// and must never be able to block a launch. A missing or corrupt file yields <see cref="Default"/>
/// rather than an error, so a damaged preferences file costs the player their settings and nothing
/// more.
/// </remarks>
public sealed class GameSettingsFile
{
    /// <summary>JSON schema version for the preferences file.</summary>
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>Display settings, or null when the player has never saved any.</summary>
    public GraphicsSettings? Graphics { get; init; }

    /// <summary>Keybinding overrides, or null when the player has never remapped anything.</summary>
    public ControlsSettings? Controls { get; init; }

    /// <summary>UI preferences (plan 077), or null when the player has never customised the UI.</summary>
    public UiSettings? Ui { get; init; }

    /// <summary>Preferences as shipped: no category has been chosen yet.</summary>
    public static GameSettingsFile Default { get; } = new();

    /// <summary>
    /// A copy of this file with the graphics category replaced, carrying every other category across.
    /// </summary>
    /// <remarks>
    /// The carry-across is the whole point of these <c>With…</c> methods. <see cref="GameSettingsStore.Save"/>
    /// writes the entire file, so a caller that built a fresh <see cref="GameSettingsFile"/> around its
    /// own category would silently erase whatever the other categories had stored — a player changing
    /// their resolution would lose every keybinding. Always go through these.
    /// </remarks>
    public GameSettingsFile WithGraphics(GraphicsSettings? graphics) => new()
    {
        SchemaVersion = SchemaVersion,
        Graphics = graphics,
        Controls = Controls,
        Ui = Ui,
    };

    /// <summary>
    /// A copy of this file with the controls category replaced, carrying every other category across.
    /// See <see cref="WithGraphics"/> for why the carry-across matters.
    /// </summary>
    public GameSettingsFile WithControls(ControlsSettings? controls) => new()
    {
        SchemaVersion = SchemaVersion,
        Graphics = Graphics,
        Controls = controls,
        Ui = Ui,
    };

    /// <summary>
    /// A copy of this file with the UI category replaced, carrying every other category across.
    /// See <see cref="WithGraphics"/> for why the carry-across matters.
    /// </summary>
    public GameSettingsFile WithUi(UiSettings? ui) => new()
    {
        SchemaVersion = SchemaVersion,
        Graphics = Graphics,
        Controls = Controls,
        Ui = ui,
    };
}
