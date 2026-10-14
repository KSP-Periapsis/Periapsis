// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration.Ui
{
    public static partial class UiTheme
    {
        // ── Settings pane: key-binding rows ───────────────────────
        // Colour language: default = the catalog binding, accent = the player moved this one,
        // dim = frozen (with its reason printed under it), warning = this row is listening now.

        /// <summary>Highlight behind a binding row that is listening for a key. [H] our choice.</summary>
        public static readonly Color BindingListeningRow = new Color(1.00f, 0.72f, 0.10f, 0.14f);

        /// <summary>Binding group header (a lighter accent). [H] our choice.</summary>
        public static readonly Color BindingGroupHeader = new Color(0.72f, 0.84f, 0.95f, 1f);
    }
}
