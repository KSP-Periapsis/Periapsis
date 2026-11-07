// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// Volume preferences (plan 315), shared by every presentation head: a master volume and one for effects (engines, wind, staging) and one for the interface
/// (button clicks), each 0 to 1. The master scales the other two. An optional section in the game settings file.
/// </summary>
public sealed class SoundSettings
{
    /// <summary>The master volume of a player who never chose one. Project choice: below full so a first launch is not startling.</summary>
    public const double DefaultMaster = 0.8;

    /// <summary>The effects volume of a player who never chose one.</summary>
    public const double DefaultEffects = 1.0;

    /// <summary>The interface volume of a player who never chose one.</summary>
    public const double DefaultUi = 0.8;

    /// <summary>The music volume of a player who never chose one (plan 399). Project choice: half, so it sits under the effects.</summary>
    public const double DefaultMusic = 0.5;

    /// <summary>
    /// The share of an engine's loudness that survives in vacuum (plan 1555): 1 = no cut, as in the original; 0.1 was the project's old value. No UI row: set by
    /// hand as <c>Sound.VacuumEngineGain</c> in the settings file. Scales between vacuum and one atmosphere (see <c>SoundRules.AirGain</c>).
    /// </summary>
    public const double DefaultVacuumEngineGain = 1.0;

    private double _vacuumEngineGain = DefaultVacuumEngineGain;
    private double _master = DefaultMaster;
    private double _music = DefaultMusic;
    private double _effects = DefaultEffects;
    private double _ui = DefaultUi;

    /// <summary>Master volume, 0 to 1.</summary>
    public double Master
    {
        get => _master;
        set => _master = Clamp(value, DefaultMaster);
    }

    /// <summary>Effects volume (engines, wind, staging), 0 to 1.</summary>
    public double Effects
    {
        get => _effects;
        set => _effects = Clamp(value, DefaultEffects);
    }

    /// <summary>Interface volume (button clicks), 0 to 1.</summary>
    public double Ui
    {
        get => _ui;
        set => _ui = Clamp(value, DefaultUi);
    }

    /// <summary>Music volume (the menu, hub and editor tracks), 0 to 1.</summary>
    public double Music
    {
        get => _music;
        set => _music = Clamp(value, DefaultMusic);
    }

    /// <summary>Engine loudness left in vacuum, 0 to 1 (<see cref="DefaultVacuumEngineGain"/>).</summary>
    public double VacuumEngineGain
    {
        get => _vacuumEngineGain;
        set => _vacuumEngineGain = Clamp(value, DefaultVacuumEngineGain);
    }

    /// <summary>The defaults, as a fresh instance.</summary>
    public static SoundSettings CreateDefault() => new();

    /// <summary>A volume clamped to 0..1; NaN or infinity give <paramref name="fallback"/>.</summary>
    public static double Clamp(double value, double fallback)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return fallback;
        return Math.Min(1.0, Math.Max(0.0, value));
    }

    /// <summary>A volume as whole percent: <c>80 %</c>.</summary>
    public static string FormatPercent(double volume) =>
        (Clamp(volume, 0.0) * 100.0).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " %";
}
