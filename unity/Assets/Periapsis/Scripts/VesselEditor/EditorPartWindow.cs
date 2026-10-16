// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;
using PartWindowModel = Periapsis.UnityIntegration.Ui.PartWindowModel;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 075 Block D: right-click window for configuring per-part launch settings in the
    /// editor. Opens on right-clicking a placed part (idle state, not over UI). Shows sections
    /// for deploy state, resources, engine thrust limit, and a symmetry note — only the sections
    /// relevant to the part are displayed.
    ///
    /// Uses <see cref="UiKit"/> widgets exclusively and matches the flight <see cref="PartActionWindows"/>
    /// style (same width, same colour theme). Data flows through <see cref="EditorAssemblyDraft"/>
    /// via <c>VesselEditorController.Draft</c>; staging/dV UI refreshes automatically because
    /// <c>EditorStagingUI</c> re-analyses on draft changes.
    /// </summary>
    public static class EditorPartWindow
    {
        /// <summary>Window width in canvas units (1920×1080 reference). Matches flight. [H] our choice.</summary>
        public const float WindowWidth = 360f;

        /// <summary>Max open editor part windows at once. [H] our choice.</summary>
        public const int MaxWindows = 4;

        /// <summary>Screen-pixel offset of a new window's corner from the click. [H] our choice.</summary>
        public const float OpenOffsetPixels = 12f;

        /// <summary>Window kind tag for editor part windows.</summary>
        public const string Kind = "editor-part";

        /// <summary>
        /// Open the part window for a specific draft entry. Returns the window, or null if the cap
        /// was reached or the entry is unknown. Also a harness seam.
        /// </summary>
        public static UiWindow OpenForEntry(
            VesselEditorController controller,
            PartCatalogue catalogue,
            string entryId,
            Vector2? screenTopLeft,
            bool closeOthers = false)
        {
            if (controller == null || catalogue == null) return null;

            var entryIndex = FindEntryIndex(controller, entryId);
            if (entryIndex < 0) return null;

            // Like flight: a right-click closes every other unpinned part window (this part's own
            // window is left for the toggle below).
            if (closeOthers && UiWindows.Exists)
                foreach (var w in new List<UiWindow>(UiWindows.Instance.Windows))
                    if (w.Kind == Kind && !w.Pinned && !(w.UserData is string other && other == entryId))
                        UiWindows.Close(w);

            // Close any existing window for this entry (toggle behaviour).
            var existing = UiWindows.Find(w => w.Kind == Kind && w.UserData is string ud && ud == entryId);
            if (existing != null)
            {
                if (existing.Pinned) return existing;
                UiWindows.Close(existing);
                return null;
            }

            var entry = controller.Draft.Entries[entryIndex];
            if (!catalogue.ByName.TryGetValue(entry.PartName, out var partDef) || partDef == null)
                return null;

            // Stock titles are localisation keys; resolve them the way the part catalogue does.
            var catalogueUI = UnityEngine.Object.FindFirstObjectByType<PartCatalogueUI>();
            var title = catalogueUI != null ? catalogueUI.GetDisplayName(partDef)
                : !string.IsNullOrEmpty(partDef.Title) ? partDef.Title : partDef.Name;
            var win = UiWindows.Open(title, Kind, WindowWidth, screenTopLeft,
                MaxWindows, pinnable: true, closable: true);
            if (win == null) return null;

            win.UserData = entryId;
            PopulateContent(win, controller, catalogue, entryId, entryIndex, partDef);
            return win;
        }

        /// <summary>Close every open editor part window. Also a harness seam.</summary>
        public static void CloseAll()
        {
            if (!UiWindows.Exists) return;
            foreach (var w in new List<UiWindow>(UiWindows.Instance.Windows))
                if (w.Kind == Kind) UiWindows.Close(w);
        }

        /// <summary>Harness seam: describe open editor part windows.</summary>
        public static string DescribeWindows()
        {
            var sb = new System.Text.StringBuilder();
            if (!UiWindows.Exists) return "no window manager\n";
            var windows = UiWindows.Instance.Windows;
            var count = 0;
            foreach (var w in windows)
            {
                if (w.Kind != Kind || w.CloseRequested) continue;
                sb.AppendFormat("  entry='{0}' rect={1} pinned={2}\n",
                    w.UserData is string ud ? ud : "?", w.ScreenRect, w.Pinned);
                count++;
            }
            if (count == 0) sb.Append("  (none open)\n");
            return sb.ToString();
        }

        /// <summary>
        /// Plan 227 harness hook: run the window action <paramref name="actionId"/> of a draft entry exactly as its
        /// button would, without needing the window open. Returns "before -> after" labels, or why it could not.
        /// </summary>
        public static string InvokeAction(VesselEditorController controller, PartCatalogue catalogue, string entryId, string actionId)
        {
            var index = FindEntryIndex(controller, entryId);
            if (index < 0) return "entry not found: " + entryId;
            var entry = controller.Draft.Entries[index];
            if (!catalogue.ByName.TryGetValue(entry.PartName, out var partDef) || partDef == null) return "no part definition";
            foreach (var a in BuildModel(controller, entryId, partDef).Actions)
            {
                if (a.Id != actionId) continue;
                a.Invoke?.Invoke();
                foreach (var b in BuildModel(controller, entryId, partDef).Actions)
                    if (b.Id == actionId) return a.Label + " -> " + b.Label;
                return a.Label + " -> (gone)";
            }
            return "no action " + actionId;
        }

        // ── Content: the shared part window (PartWindowView) fed from the draft ──

        private static void PopulateContent(
            UiWindow win,
            VesselEditorController controller,
            PartCatalogue catalogue,
            string entryId,
            int entryIndex,
            PartDefinition partDef)
        {
            win.ClearContent();
            PartWindowView.Build(win.Content, BuildModel(controller, entryId, partDef));
        }

        /// <summary>
        /// The editor's view of a part: launch settings as editable controls. The rows, their order and every write are the shared
        /// <see cref="Periapsis.Sim.Presentation.PartWindowModel.BuildEditor"/> and <c>ApplyEditor</c> (plan 276); this only wraps them in the
        /// delegates the Unity widgets take. Every write goes through <see cref="EditorAssemblyDraft.SetLaunchSettings"/>, which covers symmetry.
        /// </summary>
        private static PartWindowModel BuildModel(VesselEditorController controller, string entryId, PartDefinition partDef)
        {
            var shared = Periapsis.Sim.Presentation.PartWindowModel.BuildEditor(controller.Draft, entryId, partDef, partDef.Name);
            var m = new PartWindowModel();

            void Apply(string actionId, double value)
            {
                var error = Periapsis.Sim.Presentation.PartWindowModel.ApplyEditor(controller.Draft, entryId, partDef, actionId, value);
                if (error != null)
                    Debug.LogWarning("[Periapsis] editor part window: " + actionId + ": " + error);
            }

            if (shared.Deploy.HasValue)
            {
                var d = shared.Deploy.Value;
                var id = d.ActionId;
                m.Deploy = new PartWindowDeploy
                {
                    Extended = d.Extended,
                    Label = d.Label,
                    Enabled = d.Enabled,
                    Toggle = () =>
                    {
                        Apply(id, 0.0);
                        RefreshWindow(controller, entryId);
                    },
                };
            }

            foreach (var res in shared.Resources)
            {
                var name = res.Name;
                m.Resources.Add(new PartWindowResource
                {
                    Name = name,
                    Amount = res.Amount,
                    MaxAmount = res.MaxAmount,
                    // No window rebuild while dragging; the slider's own label shows the amount.
                    SetAmount = amount => Apply(Periapsis.Sim.Presentation.PartWindowModel.EditorActionFillPrefix + name, amount),
                });
            }

            if (shared.Thrust.HasValue)
            {
                m.Thrust = new PartWindowThrust
                {
                    Limit = shared.Thrust.Value.Limit,
                    Set = v => Apply(DemoFreePlaySession.ActionThrustLimit, v),
                };
            }

            // Wheel steering (plan 228): the two toggles the reference offers on a wheel that can steer. Writes go through
            // SetLaunchSettings like the rest, so symmetry fans out, then the window is rebuilt for the new label.
            foreach (var action in shared.Actions)
            {
                var id = action.Id;
                m.Actions.Add(new PartWindowAction
                {
                    Id = id,
                    Label = action.Label,
                    Enabled = action.Enabled,
                    Invoke = () =>
                    {
                        Apply(id, 0.0);
                        RefreshWindow(controller, entryId);
                    },
                });
            }

            m.Note = shared.Note;
            return m;
        }

        private static int FindEntryIndex(VesselEditorController controller, string entryId)
        {
            var entries = controller.Draft.Entries;
            for (var i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].EntryId, entryId, StringComparison.Ordinal))
                    return i;
            }
            return -1;
        }

        /// <summary>
        /// Re-populate the window for an entry after a settings change. Finds the open window
        /// and rebuilds its content in place.
        /// </summary>
        private static void RefreshWindow(VesselEditorController controller, string entryId)
        {
            // The preview poses deployables from the settings (plan 075), so re-pose it.
            controller.RebuildPreview();
            var win = UiWindows.Find(w => w.Kind == Kind && w.UserData is string ud && ud == entryId);
            if (win == null) return;

            var idx = FindEntryIndex(controller, entryId);
            if (idx < 0) return;

            var entry = controller.Draft.Entries[idx];
            var catalogue = FindCatalogue();
            if (catalogue == null) return;
            if (!catalogue.ByName.TryGetValue(entry.PartName, out var partDef) || partDef == null) return;

            PopulateContent(win, controller, catalogue, entryId, idx, partDef);
        }

        private static PartCatalogue FindCatalogue()
        {
            var catalogueUI = UnityEngine.Object.FindFirstObjectByType<PartCatalogueUI>();
            return catalogueUI != null ? catalogueUI.Catalogue : null;
        }
    }
}
