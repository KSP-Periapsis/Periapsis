// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>
    /// Editor UI semantic colours (plan 073c).
    /// </summary>
    public static partial class UiTheme
    {
        /// <summary>Stage row background, neutral (not active). [H] our choice.</summary>
        public static readonly Color EditorStageRowBg = new Color(1f, 1f, 1f, 0.05f);

        /// <summary>Stage row background, active (next to fire). [H] our choice.</summary>
        public static readonly Color EditorStageRowActive = new Color(0.20f, 0.50f, 0.32f, 0.35f);

        /// <summary>Unstaged bucket row background. [H] our choice.</summary>
        public static readonly Color EditorUnstagedRowBg = new Color(1.00f, 0.72f, 0.10f, 0.10f);

        /// <summary>Stage list panel background. [H] our choice.</summary>
        public static readonly Color EditorStagingPanelBg = new Color(0.07f, 0.08f, 0.10f, 0.60f);

        /// <summary>Part chip / part button background. [H] our choice.</summary>
        public static readonly Color EditorPartChipBg = new Color(1f, 1f, 1f, 0.09f);

        /// <summary>Secondary part chip background (dimmed action-group parts). [H] our choice.</summary>
        public static readonly Color EditorSecondaryChipBg = new Color(1f, 1f, 1f, 0.04f);

        /// <summary>Secondary part text colour (action-group parts in Unstaged). [H] our choice.</summary>
        public static readonly Color EditorSecondaryText = new Color(0.65f, 0.65f, 0.65f, 1f);

        /// <summary>Clear button background (danger action). [H] our choice.</summary>
        public static readonly Color EditorClearButtonBg = new Color(0.45f, 0.25f, 0.25f, 1f);

        /// <summary>Icon bar / category panel background. [H] our choice.</summary>
        public static readonly Color EditorIconBarBg = new Color(1f, 1f, 1f, 0.04f);
    
        /// <summary>Stage header strip (also the drag handle for reordering stages). [H] our choice.</summary>
        public static readonly Color EditorStageHead = new Color(1f, 1f, 1f, 0.06f);
    }
}
