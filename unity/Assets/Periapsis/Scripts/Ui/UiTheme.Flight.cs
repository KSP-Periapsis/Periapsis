// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>
    /// Flight HUD semantic colours (plan 073c).
    /// </summary>
    public static partial class UiTheme
    {
        /// <summary>Stability hold mode button background, idle (not selected). [H] our choice.</summary>
        public static readonly Color StabilityHoldIdle = new Color(0.25f, 0.25f, 0.25f, 1f);

        /// <summary>Hohmann transfer panel result description (accent colour for the transfer Δv). [H] our choice.</summary>
        public static readonly Color HohmannResultDelta = new Color(1f, 0.6f, 0.4f, 1f);

        /// <summary>Δv handle colour: prograde axis. [H] our choice.</summary>
        public static readonly Color DeltaVPrograde = new Color(0.35f, 0.8f, 1f, 1f);

        /// <summary>Δv handle colour: normal axis. [H] our choice.</summary>
        public static readonly Color DeltaVNormal = new Color(0.75f, 0.5f, 1f, 1f);

        /// <summary>Δv handle colour: radial axis. [H] our choice.</summary>
        public static readonly Color DeltaVRadial = new Color(1f, 0.8f, 0.3f, 1f);

        // ── Tool rail (plan 077) ──────────────────────────────────

        /// <summary>Rail button background when its tool is open (docked or popped out). [H] our choice.</summary>
        public static readonly Color RailButtonLit = new Color(0.20f, 0.50f, 0.32f, 1f);

        /// <summary>Badge text colour when a resource is in the amber (low) range. [H] our choice.</summary>
        public static readonly Color BadgeAmber = new Color(1.00f, 0.72f, 0.10f, 1f);

        /// <summary>Badge text colour when a resource is in the red (critical) range. [H] our choice.</summary>
        public static readonly Color BadgeRed = new Color(1.00f, 0.25f, 0.20f, 1f);

        /// <summary>Default badge text colour (tool open or idle, no alert). [H] our choice.</summary>
        public static readonly Color BadgeDefault = new Color(0.70f, 0.70f, 0.70f, 1f);
    }
}
