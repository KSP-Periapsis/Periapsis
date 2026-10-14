// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>
    /// Canonical sort orders for every canvas in the game.
    /// Each constant has headroom so new layers can be inserted without renumbering.
    /// No two canvases may share a sort order — the audit checks this.
    /// </summary>
    public static class UiLayers
    {
        /// <summary>World-space markers (part labels, docking guides).</summary>
        public const int WorldMarkers = 10;

        /// <summary>Navball and gauge canvases.</summary>
        public const int Navball = 20;

        /// <summary>Primary flight HUD (navball surround, throttle, stage).</summary>
        public const int Hud = 30;

        /// <summary>Docked flight panels (crew panel) beside the HUD.</summary>
        public const int HudPanels = 35;

        /// <summary>Hud overlays (craft picker, force vectors).</summary>
        public const int HudOverlays = 40;

        /// <summary>Floating windows (part action windows, editor crew) — above every docked panel
        /// in every mode (the editor strips are 100–105), below toasts, modals and the pause menu.</summary>
        public const int Windows = 120;

        /// <summary>Editor part catalogue.</summary>
        public const int EditorCatalogue = 100;

        /// <summary>Editor symmetry toolbar.</summary>
        public const int EditorSymmetry = 101;

        /// <summary>Editor save/load panel.</summary>
        public const int EditorSaveLoad = 102;

        /// <summary>Editor tool strip (top).</summary>
        public const int EditorTools = 103;

        /// <summary>Editor staging column.</summary>
        public const int EditorStaging = 104;

        /// <summary>Editor launch confirm.</summary>
        public const int EditorLaunch = 105;

        /// <summary>Toast messages (heat warnings, quicksave flash).</summary>
        public const int Toasts = 150;

        /// <summary>Modal dialogs (craft picker when modal, path picker).</summary>
        public const int Modal = 200;

        /// <summary>Modal windows (craft picker) over their scrim — above every floating window.</summary>
        public const int ModalWindows = 210;

        /// <summary>Flight-end report (plan 234): above every floating window, below the pause menu.</summary>
        public const int FlightReport = 250;

        /// <summary>Pause / settings menu.</summary>
        public const int PauseMenu = 300;

        /// <summary>Settings pane opened from the pause menu (draws over it).</summary>
        public const int SettingsPane = 310;

        /// <summary>Start menu.</summary>
        public const int StartMenu = 5;

        /// <summary>Space-centre interactive UI.</summary>
        public const int SpaceCenter = 25;

        /// <summary>Loading screen overlay.</summary>
        public const int Loading = 400;
    }
}
