// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// UI preferences (plan 077). Optional section in game settings.
/// </summary>
public sealed class UiSettings
{
    /// <summary>
    /// The id of the tool that was last open (docked) in the flight tool rail, or null if none.
    /// Persisted so the same tool reopens on the next flight.
    /// </summary>
    public string? OpenFlightToolId { get; set; }
}
