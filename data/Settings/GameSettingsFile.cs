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
/// <para>
/// <b>Shared and head-specific (plan 273).</b> <see cref="Controls"/> and <see cref="Ui"/> mean the same in every presentation head and are read and
/// written by all of them. What is specific to one head lives under its own name in <see cref="Heads"/> (the Godot head's window mode, vertical sync,
/// antialiasing and shadows: <see cref="GodotGraphicsSettings"/>), apart from the Unity head's long-standing <see cref="Graphics"/> category. A key this
/// build does not know (<see cref="UnknownKeys"/>) and a head section it did not write are carried across a save, so no head erases another's settings.
/// </para>
/// </remarks>
public sealed class GameSettingsFile
{
    /// <summary>JSON schema version for the preferences file.</summary>
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>Display settings of the Unity head, or null when the player has never saved any.</summary>
    public GraphicsSettings? Graphics { get; init; }

    /// <summary>Keybinding overrides, or null when the player has never remapped anything.</summary>
    public ControlsSettings? Controls { get; init; }

    /// <summary>UI preferences (plan 077; the scale since plan 273), or null when the player has never customised the UI.</summary>
    public UiSettings? Ui { get; init; }

    /// <summary>Volume preferences (plan 315), or null when the player has never set a volume.</summary>
    public SoundSettings? Sound { get; init; }

    /// <summary>Physics preferences (plan 1485: the tick rate), or null when the player has never chosen one.</summary>
    public PhysicsSettings? Physics { get; init; }

    /// <summary>Landing-aid margins (plan 1551: the suicide-burn cue's stop height and reaction time), or null when the player has never chosen any.</summary>
    public LandingAidSettings? Landing { get; init; }

    /// <summary>
    /// The settings each presentation head keeps for itself, by head name (<see cref="GodotGraphicsSettings.HeadName"/>), or null when no head has stored any.
    /// </summary>
    public IReadOnlyDictionary<string, HeadSettings>? Heads { get; init; }

    /// <summary>
    /// Top-level keys of the file this build does not know, as their raw JSON text. A key a newer build wrote survives a save by this one instead of being
    /// dropped. Null when there are none.
    /// </summary>
    public IReadOnlyDictionary<string, string>? UnknownKeys { get; init; }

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
    public GameSettingsFile WithGraphics(GraphicsSettings? graphics) => Copy(graphics, Controls, Ui, Sound, Physics, Heads, Landing);

    /// <summary>
    /// A copy of this file with the controls category replaced, carrying every other category across.
    /// See <see cref="WithGraphics"/> for why the carry-across matters.
    /// </summary>
    public GameSettingsFile WithControls(ControlsSettings? controls) => Copy(Graphics, controls, Ui, Sound, Physics, Heads, Landing);

    /// <summary>
    /// A copy of this file with the UI category replaced, carrying every other category across.
    /// See <see cref="WithGraphics"/> for why the carry-across matters.
    /// </summary>
    public GameSettingsFile WithUi(UiSettings? ui) => Copy(Graphics, Controls, ui, Sound, Physics, Heads, Landing);

    /// <summary>
    /// A copy of this file with the sound category replaced, carrying every other category across.
    /// See <see cref="WithGraphics"/> for why the carry-across matters.
    /// </summary>
    public GameSettingsFile WithSound(SoundSettings? sound) => Copy(Graphics, Controls, Ui, sound, Physics, Heads, Landing);

    /// <summary>
    /// A copy of this file with the physics category replaced (plan 1485), carrying every other category across.
    /// See <see cref="WithGraphics"/> for why the carry-across matters.
    /// </summary>
    public GameSettingsFile WithPhysics(PhysicsSettings? physics) => Copy(Graphics, Controls, Ui, Sound, physics, Heads, Landing);

    /// <summary>A copy of this file with the landing-aid category replaced (plan 1551), carrying every other category across.</summary>
    public GameSettingsFile WithLanding(LandingAidSettings? landing) => Copy(Graphics, Controls, Ui, Sound, Physics, Heads, landing);

    /// <summary>
    /// A copy of this file with one head's section replaced (null or empty removes it), carrying every other category and every other head's section across.
    /// </summary>
    public GameSettingsFile WithHead(string headName, HeadSettings? settings)
    {
        Guard.ThrowIfNullOrWhiteSpace(headName);
        var heads = new Dictionary<string, HeadSettings>(Heads ?? new Dictionary<string, HeadSettings>(), StringComparer.Ordinal);
        if (settings is null || settings.Values.Count == 0)
            heads.Remove(headName.Trim());
        else
            heads[headName.Trim()] = settings;
        return Copy(Graphics, Controls, Ui, Sound, Physics, heads.Count == 0 ? null : heads, Landing);
    }

    /// <summary>One head's section, or null when it has none.</summary>
    public HeadSettings? HeadSection(string headName) =>
        Heads is not null && Heads.TryGetValue(headName, out var section) ? section : null;

    private GameSettingsFile Copy(
        GraphicsSettings? graphics, ControlsSettings? controls, UiSettings? ui, SoundSettings? sound, PhysicsSettings? physics, IReadOnlyDictionary<string, HeadSettings>? heads, LandingAidSettings? landing) => new()
    {
        Landing = landing,
        SchemaVersion = SchemaVersion,
        Graphics = graphics,
        Controls = controls,
        Ui = ui,
        Sound = sound,
        Physics = physics,
        Heads = heads,
        UnknownKeys = UnknownKeys,
    };
}
