// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.UnityIntegration.Tools
{
    /// <summary>Shared text formatting for the flight tools (plan 077).</summary>
    public static class FlightToolFormat
    {
        /// <summary>A duration as "42s", "3m 05s", "2h 10m" or "4d 3h".</summary>
        public static string Duration(double seconds)
        {
            if (seconds < 0) seconds = 0;
            if (seconds < 60) return seconds.ToString("F0") + "s";
            if (seconds < 3600) return (int)(seconds / 60) + "m " + ((int)(seconds % 60)).ToString("D2") + "s";
            if (seconds < 86400) return (int)(seconds / 3600) + "h " + ((int)(seconds % 3600 / 60)).ToString("D2") + "m";
            return (int)(seconds / 86400) + "d " + (int)(seconds % 86400 / 3600) + "h";
        }

        /// <summary>A countdown for a badge: "T-42s", "T-3m", "T-2h", "T-4d".</summary>
        public static string Countdown(double seconds)
        {
            if (seconds < 0) seconds = 0;
            if (seconds < 60) return "T-" + seconds.ToString("F0") + "s";
            if (seconds < 3600) return "T-" + (int)(seconds / 60) + "m";
            if (seconds < 86400) return "T-" + (int)(seconds / 3600) + "h";
            return "T-" + (int)(seconds / 86400) + "d";
        }

        /// <summary>A distance for a badge or readout: "850 m", "12.4 km".</summary>
        public static string Distance(double metres) =>
            metres < 10000 ? metres.ToString("F0") + " m" : (metres / 1000.0).ToString("F1") + " km";
    }
}
