using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Periapsis.Data.Settings;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Unity-side facade over <see cref="InputActionCatalog"/> and <see cref="ControlsSettings"/>:
    /// resolves an action to the <see cref="Key"/> a call site should poll.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Returns a Key and nothing else.</b> There is deliberately no <c>WasPressed</c> or
    /// <c>IsHeld</c> helper here. The same physical key is <c>isPressed</c> in flight, free-cam and EVA
    /// but <c>wasPressedThisFrame</c> in editor rotation; only the call site knows which it needs. A
    /// convenience that bundled the trigger would silently convert held axes into one-shot edges, and
    /// the controls that feel worst when broken are exactly those ones. Each site keeps its own trigger.
    /// </para>
    /// <para>
    /// Action IDs are namespaced per context, so <c>G</c> can be both <c>debug.toggle_shrouds</c> and
    /// <c>eva.toggle_surface_mode</c> without conflict. See plan 032d.
    /// </para>
    /// </remarks>
    public static class InputBindings
    {
        private static readonly Dictionary<string, Key> Cache =
            new Dictionary<string, Key>(System.StringComparer.Ordinal);

        private static readonly HashSet<string> ReportedBadIds =
            new HashSet<string>(System.StringComparer.Ordinal);

        private static ControlsSettings _overrides = ControlsSettings.Empty;

        static InputBindings()
        {
            // Static construction is the first-touch hook, so every call site gets persisted overrides
            // without anyone having to remember to bootstrap. Load() cannot throw out of here: a
            // TypeInitializationException would make the whole type unusable for the rest of the session.
            Load();
        }

        // ===== Persistence =====

        /// <summary>
        /// Re-read overrides from <see cref="GameSettingsStore"/> and drop the resolved cache. Safe to
        /// call repeatedly; the first call happens from the static constructor.
        /// </summary>
        public static void Load()
        {
            try
            {
                _overrides = GameSettingsStore.Load().Controls ?? ControlsSettings.Empty;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.InputBindings] Could not read control bindings, using defaults: {ex.Message}");
                _overrides = ControlsSettings.Empty;
            }

            Cache.Clear();
            ValidateCatalogDefaults();
        }

        /// <summary>Write the current overrides back to disk, preserving every other settings category.</summary>
        public static void Save()
        {
            try
            {
                // Load().WithControls(...) rather than a fresh file: Save writes the whole settings.json,
                // so building a new GameSettingsFile here would erase the graphics category.
                GameSettingsStore.Save(GameSettingsStore.Load().WithControls(_overrides));
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.InputBindings] Could not save control bindings: {ex.Message}");
            }
        }

        /// <summary>Rebind one action and persist. Refuses to bind <see cref="Key.None"/>.</summary>
        public static void SetKey(string actionId, Key key)
        {
            var definition = InputActionCatalog.Find(actionId);
            if (definition == null)
            {
                Debug.LogError($"[Periapsis.InputBindings] SetKey for unknown action '{actionId}'.");
                return;
            }
            if (!definition.Remappable)
            {
                Debug.LogWarning($"[Periapsis.InputBindings] '{actionId}' is not remappable ({definition.NotRemappableReason}).");
                return;
            }
            if (key == Key.None)
            {
                Debug.LogWarning($"[Periapsis.InputBindings] Refusing to bind '{actionId}' to Key.None.");
                return;
            }

            var normalised = Normalise(key);
            _overrides = _overrides.WithBinding(actionId, normalised.ToString());
            Cache[actionId] = normalised;
            Save();
        }

        /// <summary>Drop every override, persist, and return to catalog defaults.</summary>
        public static void ResetToDefaults()
        {
            _overrides = _overrides.ResetToDefaults();
            Cache.Clear();
            Save();
        }

        // ===== Query =====

        /// <summary>
        /// The key an action is bound to: the player's override if there is one, else the catalog
        /// default. Never returns <see cref="Key.None"/> for a known action.
        /// </summary>
        public static Key GetKey(string actionId)
        {
            Key cached;
            if (Cache.TryGetValue(actionId, out cached))
                return cached;

            var resolved = Resolve(actionId);
            if (resolved != Key.None)
                Cache[actionId] = resolved;
            return resolved;
        }

        /// <summary>True when the player has rebound this action away from its catalog default.</summary>
        public static bool IsRemapped(string actionId) => _overrides.IsRemapped(actionId);

        /// <summary>
        /// Player-facing name for a key, taken from the live keyboard layout so it reads the way the
        /// player's own keyboard labels it. Falls back to the enum name when no keyboard is attached.
        /// </summary>
        public static string KeyDisplayName(Key key)
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && key != Key.None)
            {
                var name = keyboard[key].displayName;
                if (!string.IsNullOrEmpty(name))
                    return name;
            }
            return Normalise(key).ToString();
        }

        /// <summary>Display name for whatever an action is currently bound to.</summary>
        public static string GetKeyDisplayName(string actionId) => KeyDisplayName(GetKey(actionId));

        // ===== Listening mode =====

        /// <summary>
        /// The key the player pressed this frame, for the remap flow. Returns <see cref="Key.None"/>
        /// when nothing relevant was pressed.
        /// </summary>
        /// <remarks>
        /// Escape is excluded so it can cancel a remap instead of being captured by it — which also
        /// stops a remap in progress from leaking an Escape into <see cref="SettingsUI"/> or
        /// <c>CraftPickerUI</c>. Non-modifier keys win over modifiers: holding Shift while pressing W
        /// should bind W, and a player who genuinely wants to bind a modifier can still do so by
        /// pressing one on its own.
        /// </remarks>
        public static Key ReadPressedKeyThisFrame()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null)
                return Key.None;

            var keys = keyboard.allKeys;
            var modifier = Key.None;

            for (int i = 0; i < keys.Count; i++)
            {
                // allKeys yields KeyControl objects, not Key values; keyCode is the enum member.
                var key = keys[i].keyCode;
                if (key == Key.None || key == Key.Escape)
                    continue;
                if (!keyboard[key].wasPressedThisFrame)
                    continue;

                if (IsModifier(key))
                {
                    if (modifier == Key.None)
                        modifier = Normalise(key);
                    continue;
                }

                return Normalise(key);
            }

            return modifier;
        }

        private static bool IsModifier(Key key)
        {
            switch (key)
            {
                case Key.LeftShift:
                case Key.RightShift:
                case Key.LeftCtrl:
                case Key.RightCtrl:
                case Key.LeftAlt:
                // Key.AltGr is deliberately absent. It is the same underlying value as Key.RightAlt
                // (54), so listing both is a duplicate case label (CS0152) and will not compile — the
                // aliasing that Normalise() exists to paper over, surfacing here as a hard error.
                case Key.RightAlt:
                case Key.LeftCommand:
                case Key.RightCommand:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Collapse <see cref="Key.AltGr"/> onto <see cref="Key.RightAlt"/>. Both are value 54 in
        /// Unity's enum, so <c>ToString()</c> on that value is ambiguous and a round trip through a
        /// settings file can come back labelled differently from what the player pressed.
        /// </summary>
        private static Key Normalise(Key key)
        {
            return key == Key.AltGr ? Key.RightAlt : key;
        }

        // ===== Internals =====

        private static Key Resolve(string actionId)
        {
            var definition = InputActionCatalog.Find(actionId);
            if (definition == null)
            {
                // Logged once per id: these are polled every frame, so an unguarded LogError would
                // flood the console and stall the Editor.
                if (ReportedBadIds.Add(actionId))
                    Debug.LogError($"[Periapsis.InputBindings] Unknown action id '{actionId}' — binding does nothing.");
                // Key.None reads as never-pressed, so an unknown id fails safe (the control stops
                // working) rather than throwing from a call site that polls every frame.
                return Key.None;
            }

            // Player override first.
            string keyName;
            if (_overrides.TryGetKeyName(actionId, out keyName))
            {
                Key parsed;
                if (TryParse(keyName, out parsed))
                    return parsed;

                if (ReportedBadIds.Add("override:" + actionId))
                    Debug.LogWarning($"[Periapsis.InputBindings] Saved key '{keyName}' for '{actionId}' is not a valid Key; using the default.");
            }

            // Catalog default.
            Key defaultKey;
            if (TryParse(definition.DefaultKeyName, out defaultKey))
                return defaultKey;

            if (ReportedBadIds.Add("default:" + actionId))
                Debug.LogError($"[Periapsis.InputBindings] Catalog default '{definition.DefaultKeyName}' for '{actionId}' is not a valid Key.");
            return Key.None;
        }

        private static bool TryParse(string keyName, out Key key)
        {
            // Case-sensitive on purpose: the stored name came from Key.ToString(), so an exact match is
            // the normal path, and a file whose casing drifted should fall back to the default rather
            // than half-match onto a different physical key.
            return System.Enum.TryParse(keyName, out key) && key != Key.None;
        }

        /// <summary>
        /// One-time check that every catalog default actually names a <see cref="Key"/> member. The
        /// catalog lives in an assembly with no UnityEngine reference, so it cannot validate its own key
        /// names; this is where a typo surfaces, as one log line naming every offender instead of a
        /// binding that silently does nothing at runtime.
        /// </summary>
        private static void ValidateCatalogDefaults()
        {
            var bad = new List<string>();
            foreach (var definition in InputActionCatalog.All)
            {
                Key parsed;
                if (!TryParse(definition.DefaultKeyName, out parsed))
                    bad.Add(definition.Id + " -> '" + definition.DefaultKeyName + "'");
            }

            if (bad.Count > 0)
                Debug.LogError($"[Periapsis.InputBindings] {bad.Count} catalog default key name(s) do not parse: {string.Join("; ", bad)}");
        }

        // ===== Typed accessors =====
        //
        // One nested class per context, so call sites read InputBindings.Flight.PitchNoseDown and the
        // namespacing that keeps G/N/R/X from colliding stays visible at the use site.

        /// <summary>Flight controls (DemoFreePlayHost). All still gated by its canBurn focus guard.</summary>
        public static class Flight
        {
            public static Key PitchNoseDown => GetKey("flight.pitch_nose_down");
            public static Key PitchNoseUp => GetKey("flight.pitch_nose_up");
            public static Key YawPositive => GetKey("flight.yaw_positive");
            public static Key YawNegative => GetKey("flight.yaw_negative");
            public static Key RollPositive => GetKey("flight.roll_positive");
            public static Key RollNegative => GetKey("flight.roll_negative");
            public static Key TranslateRightPositive => GetKey("flight.translate_right_positive");
            public static Key TranslateRightNegative => GetKey("flight.translate_right_negative");
            public static Key TranslateUpPositive => GetKey("flight.translate_up_positive");
            public static Key TranslateUpNegative => GetKey("flight.translate_up_negative");
            public static Key TranslateForwardPositive => GetKey("flight.translate_forward_positive");
            public static Key TranslateForwardNegative => GetKey("flight.translate_forward_negative");
            public static Key ThrottleUp => GetKey("flight.throttle_up");
            public static Key ThrottleDown => GetKey("flight.throttle_down");
            public static Key ThrottleMax => GetKey("flight.throttle_max");
            public static Key ThrottleCut => GetKey("flight.throttle_cut");
            public static Key Stage => GetKey("flight.stage");
            /// <summary>Wheel brake, while grounded and wheeled (plan 039c/039f).</summary>
            public static Key Brake => GetKey("flight.brake");
            public static Key ToggleRcs => GetKey("flight.toggle_rcs");
            public static Key ToggleStabilityAssist => GetKey("flight.toggle_stability_assist");
            public static Key CycleTarget => GetKey("flight.cycle_target");
            public static Key DockWithTarget => GetKey("flight.dock_with_target");
            public static Key WarpFaster => GetKey("flight.warp_faster");
            public static Key WarpFasterAlt => GetKey("flight.warp_faster_alt");
            public static Key WarpSlower => GetKey("flight.warp_slower");
            public static Key WarpReset => GetKey("flight.warp_reset");
            public static Key WarpResetAlt => GetKey("flight.warp_reset_alt");
            public static Key Quicksave => GetKey("flight.quicksave");
            public static Key Quickload => GetKey("flight.quickload");
            public static Key DevToggleCsvLog => GetKey("flight.dev_toggle_csv_log");
            public static Key DevDumpTorque => GetKey("flight.dev_dump_torque");
            public static Key DevInfinitePropellant => GetKey("flight.dev_infinite_propellant");
            /// <summary>Landing gear toggle (plan 072c).</summary>
            public static Key Gear => GetKey("flight.gear");
        }

        /// <summary>Map/orbit camera (SolarSystemCamera). Every one of these is polled in LateUpdate.</summary>
        /// <summary>Plan 071c: going outside, boarding, flags and taking control.</summary>
        public static class Crew
        {
            public static Key GoOutside => GetKey("crew.go_outside");
            public static Key Board => GetKey("crew.board");
            public static Key PlantFlag => GetKey("crew.plant_flag");
            public static Key TakeControl => GetKey("crew.take_control");
        }

        public static class Camera
        {
            public static Key CycleFocus => GetKey("camera.cycle_focus");
            public static Key CycleCraftNext => GetKey("camera.cycle_craft_next");
            public static Key CycleCraftPrevious => GetKey("camera.cycle_craft_previous");
            public static Key ClearFocus => GetKey("camera.clear_focus");
            public static Key FocusPrimaryCraft => GetKey("camera.focus_primary_craft");
            public static Key CycleViewMode => GetKey("camera.cycle_view_mode");
            public static Key ToggleMap => GetKey("camera.toggle_map");
            public static Key ZoomIn => GetKey("camera.zoom_in");
            public static Key ZoomOut => GetKey("camera.zoom_out");
        }

        /// <summary>Free-fly camera (FreeCameraController).</summary>
        public static class FreeCam
        {
            public static Key MoveForward => GetKey("freecam.move_forward");
            public static Key MoveBack => GetKey("freecam.move_back");
            public static Key MoveRight => GetKey("freecam.move_right");
            public static Key MoveLeft => GetKey("freecam.move_left");
            public static Key MoveUp => GetKey("freecam.move_up");
            public static Key MoveDown => GetKey("freecam.move_down");

            /// <summary>Frozen: a held modifier, and "either shift" has no single Key value.</summary>
            public static Key FastMove => GetKey("freecam.fast_move");
        }

        /// <summary>Surface/EVA movement (Surface/SurfaceCharacter, Surface/SurfaceModeController).</summary>
        public static class Eva
        {
            public static Key MoveForward => GetKey("eva.move_forward");
            public static Key MoveBack => GetKey("eva.move_back");
            public static Key StrafeRight => GetKey("eva.strafe_right");
            public static Key StrafeLeft => GetKey("eva.strafe_left");
            public static Key Jump => GetKey("eva.jump");
            public static Key ToggleSurfaceMode => GetKey("eva.toggle_surface_mode");
        }

        /// <summary>Vessel editor. Rotation here is edge-triggered, unlike the held flight axes.</summary>
        public static class Editor
        {
            public static Key RotateXPositive => GetKey("editor.rotate_x_positive");
            public static Key RotateXNegative => GetKey("editor.rotate_x_negative");
            public static Key RotateZPositive => GetKey("editor.rotate_z_positive");
            public static Key RotateZNegative => GetKey("editor.rotate_z_negative");
            public static Key RotateYPositive => GetKey("editor.rotate_y_positive");
            public static Key RotateYNegative => GetKey("editor.rotate_y_negative");
            public static Key SymmetryCycleCount => GetKey("editor.symmetry_cycle_count");
            public static Key SymmetryToggleMethod => GetKey("editor.symmetry_toggle_method");
            public static Key ToggleSurfaceSnap => GetKey("editor.toggle_surface_snap");

            /// <summary>Frozen: part of the shared Escape cancel protocol.</summary>
            public static Key ClearGizmoSelection => GetKey("editor.clear_gizmo_selection");

            /// <summary>Frozen: part of the shared Escape cancel protocol.</summary>
            public static Key CancelPlacement => GetKey("editor.cancel_placement");

            /// <summary>Frozen: part of the shared Escape cancel protocol.</summary>
            public static Key CancelGizmoDrag => GetKey("editor.cancel_gizmo_drag");
        }

        /// <summary>
        /// Debug and viewer toggles. Named <c>DebugToggles</c> rather than <c>Debug</c> so that
        /// <c>Debug.Log</c> inside this file keeps resolving to <see cref="UnityEngine.Debug"/>.
        /// </summary>
        public static class DebugToggles
        {
            public static Key ToggleFairings => GetKey("debug.toggle_fairings");
            public static Key ToggleShrouds => GetKey("debug.toggle_shrouds");
            public static Key ToggleForceOverlay => GetKey("debug.toggle_force_overlay");
            public static Key LoadRandomPart => GetKey("debug.load_random_part");
        }

        /// <summary>UI. Both frozen: the CraftPickerUI/SettingsUI handshake coordinates on frame count.</summary>
        public static class Ui
        {
            public static Key TogglePause => GetKey("ui.toggle_pause");
            public static Key CloseCraftPicker => GetKey("ui.close_craft_picker");
        }
    }
}
