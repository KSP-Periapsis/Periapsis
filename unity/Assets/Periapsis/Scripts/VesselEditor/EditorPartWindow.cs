using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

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
        /// The editor's view of a part: launch settings as editable controls. Every write goes
        /// through <see cref="EditorAssemblyDraft.SetLaunchSettings"/>, which covers symmetry.
        /// </summary>
        private static PartWindowModel BuildModel(VesselEditorController controller, string entryId, PartDefinition partDef)
        {
            var settings = GetCurrentSettings(controller, entryId);
            var m = new PartWindowModel();

            if (IsDeployable(partDef))
            {
                // The state the part launches in: explicit choice, else its default.
                var extended = settings.Deploy == PartLaunchSettings.DeployChoice.Unset
                    ? DefaultExtended(partDef)
                    : settings.Deploy == PartLaunchSettings.DeployChoice.Extended;
                m.Deploy = new PartWindowDeploy
                {
                    Extended = extended,
                    Label = extended ? "Extended at launch" : "Retracted at launch",
                    Enabled = true,
                    Toggle = () =>
                    {
                        var s = GetCurrentSettings(controller, entryId);
                        controller.Draft.SetLaunchSettings(entryId, s.WithDeploy(extended
                            ? PartLaunchSettings.DeployChoice.Retracted
                            : PartLaunchSettings.DeployChoice.Extended));
                        RefreshWindow(controller, entryId);
                    },
                };
            }

            foreach (var res in CraftResourceBuilder.ParseResourceNodes(partDef.SourceNode))
            {
                var name = res.Name;
                m.Resources.Add(new PartWindowResource
                {
                    Name = name,
                    Amount = GetResourceFill(settings, name, res.MaxAmount),
                    MaxAmount = res.MaxAmount,
                    // No window rebuild while dragging; the slider's own label shows the amount.
                    SetAmount = amount =>
                    {
                        var s = GetCurrentSettings(controller, entryId);
                        controller.Draft.SetLaunchSettings(entryId, s.WithResourceFill(name, amount));
                    },
                });
            }

            if (PartStagingEligibility.IsEngine(partDef))
            {
                m.Thrust = new PartWindowThrust
                {
                    Limit = settings.ThrustLimit ?? 1.0,
                    Set = v =>
                    {
                        var s = GetCurrentSettings(controller, entryId);
                        controller.Draft.SetLaunchSettings(entryId, s.WithThrustLimit(v >= 1.0 ? (double?)null : v));
                    },
                };
            }

            // Wheel steering direction (plan 227): a cycle button on a wheel that can steer. Writes go through
            // SetLaunchSettings like the rest, so symmetry fans out, then the window is rebuilt for the new label.
            if (WheelPartData.TryParseWheel(partDef, out var steerSpec) && WheelSteering.IsSteerable(steerSpec))
            {
                m.Actions.Add(new PartWindowAction
                {
                    Id = "CycleWheelSteering",
                    Label = SteeringLabel(controller, FindCatalogue(), entryId, settings.SteerMode, steerSpec),
                    Enabled = true,
                    Invoke = () =>
                    {
                        var s = GetCurrentSettings(controller, entryId);
                        controller.Draft.SetLaunchSettings(entryId, s.WithSteerMode(WheelSteering.Next(s.SteerMode)));
                        RefreshWindow(controller, entryId);
                    },
                });
            }

            var symmetryCount = GetSymmetryCount(controller, entryId);
            if (symmetryCount > 0)
                m.Note = "Applies to " + symmetryCount + " symmetry part" + (symmetryCount != 1 ? "s" : "");
            return m;
        }

        /// <summary>
        /// The steering button text; Auto says what it resolves to against the draft's wheelbase midpoint (inverted, normal or off), the same rule flight uses.
        /// </summary>
        private static string SteeringLabel(VesselEditorController controller, PartCatalogue catalogue, string entryId, WheelSteerMode mode, WheelSpec spec)
        {
            if (mode != WheelSteerMode.Auto)
                return "Steering: " + mode;
            var snapshot = controller.Draft.Snapshot();
            // The nose is the control part's forward, the same frame flight uses (ControlFrames.Compute).
            var nose = ControlFrames.Compute(snapshot.Parts, catalogue.ByName).Rotate(Periapsis.Sim.Math.Vec3.UnitZ);
            // The reference is the wheelbase midpoint of every non-leg wheel in the draft (part origins), as in flight.
            var feet = new List<double>();
            foreach (var p in snapshot.Parts)
                if (catalogue.ByName.TryGetValue(p.PartName, out var wheelDef) && WheelPartData.TryParseWheel(wheelDef, out var wheelSpec)
                    && wheelSpec.Kind != WheelKind.Leg)
                    feet.Add(WheelSteering.FootAlongNose(p.LocalPose.Position, snapshot.CentreOfMass, nose));
            var reference = WheelSteering.Reference(feet);
            foreach (var part in snapshot.Parts)
            {
                if (!string.Equals(part.PartInstanceId, entryId, StringComparison.Ordinal))
                    continue;
                var sign = WheelSteering.Resolve(mode, WheelSteering.FootAlongNose(part.LocalPose.Position, snapshot.CentreOfMass, nose),
                    spec.AutoSteeringAdjust, reference);
                return "Steering: Auto (" + WheelSteering.SignWord(sign) + ")";
            }
            return "Steering: Auto";
        }

        private static bool DefaultExtended(PartDefinition partDef) =>
            WheelPartData.TryParseWheel(partDef, out var spec) && CraftDeployStates.IsDeployableWheel(spec)
            && CraftDeployStates.LaunchDefault(spec).IsExtended;

        // ── Helpers ───────────────────────────────────────────────

        /// <summary>
        /// True when the part has any deployable feature: a deployable wheel/leg, a deployable
        /// solar panel, antenna, or radiator.
        /// </summary>
        private static bool IsDeployable(PartDefinition partDef)
        {
            // Wheel-based deploy (legs, retractable gear).
            if (WheelPartData.TryParseWheel(partDef, out var spec)
                && CraftDeployStates.IsDeployableWheel(spec))
                return true;

            // Module-based deploy (panels, antennas, radiators) — the same test the writer uses.
            return CraftDeployStates.DeployableModuleName(partDef) != null;
        }

        private static PartLaunchSettings GetCurrentSettings(VesselEditorController controller, string entryId)
        {
            var idx = FindEntryIndex(controller, entryId);
            if (idx < 0) return default;
            var entry = controller.Draft.Entries[idx];
            return entry.LaunchSettings ?? default;
        }

        private static double GetResourceFill(PartLaunchSettings settings, string resourceName, double maxAmount)
        {
            if (settings.ResourceFills != null
                && settings.ResourceFills.TryGetValue(resourceName, out var fill))
                return Math.Max(0.0, Math.Min(maxAmount, fill));
            return maxAmount; // default: full
        }

        private static int GetSymmetryCount(VesselEditorController controller, string entryId)
        {
            var group = controller.Draft.GetGroupMembers(entryId);
            // GetGroupMembers includes the entry itself; symmetry counterparts are the rest.
            return group.Count > 0 ? group.Count - 1 : 0;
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
