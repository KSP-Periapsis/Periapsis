// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// UI preferences (plan 077). Optional section in game settings.
/// </summary>
public sealed class UiSettings
{
    /// <summary>The UI scale of a player who has never chosen one: the reference size.</summary>
    public const double DefaultUiScale = 1.0;

    /// <summary>Lower clamp of <see cref="UiScale"/>.</summary>
    public const double MinUiScale = 0.75;

    /// <summary>Upper clamp of <see cref="UiScale"/>.</summary>
    public const double MaxUiScale = 2.0;

    /// <summary>
    /// The size of the whole UI as a factor of the reference (1 = as designed), shared by every head that has a scalable UI (plan 273: the Godot head applies it
    /// to its windows and HUD). Always inside <see cref="MinUiScale"/>..<see cref="MaxUiScale"/>; a non-finite value is the default.
    /// </summary>
    public double UiScale
    {
        get => _uiScale;
        set
        {
            _uiScale = ClampUiScale(value);
            UiScaleChosen = true;
        }
    }

    private double _uiScale = DefaultUiScale;

    /// <summary>
    /// Plan 1488: true once a scale was set (stored in the file, or chosen by the player, also 100 %). A false value means the player never chose one, and a head may pick the default from the screen.
    /// </summary>
    public bool UiScaleChosen { get; private set; }

    /// <summary>Clamps a scale into the supported range; NaN or infinity give the default.</summary>
    public static double ClampUiScale(double scale)
    {
        if (double.IsNaN(scale) || double.IsInfinity(scale))
            return DefaultUiScale;
        return Math.Min(MaxUiScale, Math.Max(MinUiScale, scale));
    }

    /// <summary>
    /// The id of the tool that was last open (docked) in the flight tool rail, or null if none.
    /// Persisted so the same tool reopens on the next flight.
    /// </summary>
    public string? OpenFlightToolId { get; set; }
}
