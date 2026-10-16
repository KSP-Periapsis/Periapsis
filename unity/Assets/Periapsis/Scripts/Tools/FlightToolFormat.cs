// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.UnityIntegration.Tools
{
    /// <summary>Shared text formatting for the flight tools (plan 077).</summary>
    public static class FlightToolFormat
    {
        /// <summary>A duration as "42s", "3m 05s", "2h 10m" or "4d 3h".</summary>
        public static string Duration(double seconds) => Periapsis.Sim.Presentation.HudText.FormatSpan(seconds);

        /// <summary>A countdown for a badge: "T-42s", "T-3m", "T-2h", "T-4d".</summary>
        public static string Countdown(double seconds) => Periapsis.Sim.Presentation.FlightToolText.Countdown(seconds);

        /// <summary>A distance for a badge or readout: "850 m", "12.4 km".</summary>
        public static string Distance(double metres) => Periapsis.Sim.Presentation.FlightToolText.Distance(metres);
    }
}
