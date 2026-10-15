// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 070 §G: one HUD line showing how close the hottest part is to its limit. Hidden below
    /// 50 % of the limit, amber from 50 %, red from 80 % (the shared <see cref="HeatWarning"/> rule, plan 268).
    /// Renders through UiToasts with key "heat". <see cref="DemoFreePlayHost"/> feeds it every frame.
    /// </summary>
    public static class HeatIndicator
    {
        /// <summary>Below this fraction of the limit the line is hidden.</summary>
        public const double ShowRatio = HeatWarning.ShowRatio;

        /// <summary>From this fraction of the limit the line turns red.</summary>
        public const double DangerRatio = HeatWarning.DangerRatio;

        private static string _lastShownText;

        /// <summary>The text currently shown, or null when hidden (harness readback).</summary>
        public static string Shown => _lastShownText;

        /// <summary>Show the hottest part's ratio, or hide below <see cref="ShowRatio"/>.</summary>
        public static void Set(string partTitle, double kelvin, double ratio)
        {
            var level = HeatWarning.Level(ratio);
            if (level == HeatWarningLevel.Hidden)
            {
                UiToasts.Hide("heat");
                _lastShownText = null;
                return;
            }

            var text = HeatWarning.Text(partTitle, kelvin, ratio);
            var color = level == HeatWarningLevel.Danger ? UiTheme.Danger : UiTheme.Warning;
            UiToasts.Show("heat", text, color, -1f); // Persistent (-1) until explicitly hidden
            _lastShownText = text;
        }

        /// <summary>Hide the line (no session, map view).</summary>
        public static void Hide() => Set(null, 0, 0);
    }
}
