// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Collections.Generic;
using Godot;
using System.Linq;
using Periapsis.Data.Settings;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The settings window's Controls page (plan 273): the key of every flight and camera action of the shared <see cref="InputActionCatalog"/>, a Remap button on each
/// action the catalogue allows, and Reset to defaults. Remap listens for the next key (Escape cancels, a modifier alone binds on release); the key goes
/// through <see cref="ControlsRules.Rebind"/> (a frozen action, an unknown key and Escape are refused, another action of the context on the same key is
/// reported) and is written to the shared file, so the Unity head reads it. The contexts of features this head does not have yet (the editor, crew, the part viewer)
/// are not listed; the file keeps their bindings.
/// </summary>
public sealed partial class SettingsControlsPage : VBoxContainer
{
    private static readonly string[] Contexts = { InputActionCatalog.ContextFlight, InputActionCatalog.ContextCamera };

    /// <summary>Plan 1468: the table key of the name of each action this page lists (the catalogue in <c>data/</c> holds the English names, which stay the fallback and what the harness reads).</summary>
    private static readonly System.Collections.Generic.Dictionary<string, string> ActionKeys = new(StringComparer.Ordinal)
    {
        ["flight.pitch_nose_down"] = "#PERI_act_pitch_down",
        ["flight.pitch_nose_up"] = "#PERI_act_pitch_up",
        ["flight.yaw_positive"] = "#PERI_act_yaw_right",
        ["flight.yaw_negative"] = "#PERI_act_yaw_left",
        ["flight.roll_positive"] = "#PERI_act_roll_right",
        ["flight.roll_negative"] = "#PERI_act_roll_left",
        ["flight.translate_right_positive"] = "#PERI_act_trans_right",
        ["flight.translate_right_negative"] = "#PERI_act_trans_left",
        ["flight.translate_up_positive"] = "#PERI_act_trans_up",
        ["flight.translate_up_negative"] = "#PERI_act_trans_down",
        ["flight.translate_forward_positive"] = "#PERI_act_trans_forward",
        ["flight.translate_forward_negative"] = "#PERI_act_trans_back",
        ["flight.throttle_up"] = "#PERI_act_throttle_up",
        ["flight.throttle_down"] = "#PERI_act_throttle_down",
        ["flight.throttle_max"] = "#PERI_act_throttle_max",
        ["flight.throttle_cut"] = "#PERI_act_throttle_cut",
        ["flight.stage"] = "#PERI_act_stage",
        ["flight.brake"] = "#PERI_act_brake",
        ["flight.toggle_rcs"] = "#PERI_act_toggle_rcs",
        ["flight.toggle_stability_assist"] = "#PERI_act_toggle_sas",
        ["flight.cycle_target"] = "#PERI_act_cycle_target",
        ["flight.gear"] = "#PERI_act_gear",
        ["flight.lights"] = "#PERI_act_lights",
        ["flight.abort"] = "#PERI_act_abort",
        ["flight.warp_faster"] = "#PERI_act_warp_faster",
        ["flight.warp_faster_alt"] = "#PERI_act_warp_faster_alt",
        ["flight.warp_slower"] = "#PERI_act_warp_slower",
        ["flight.warp_reset"] = "#PERI_act_warp_reset",
        ["flight.warp_reset_alt"] = "#PERI_act_warp_reset_alt",
        ["flight.quicksave"] = "#PERI_act_quicksave",
        ["flight.quickload"] = "#PERI_act_quickload",
        ["camera.cycle_focus"] = "#PERI_act_cycle_focus",
        ["camera.cycle_craft_next"] = "#PERI_act_craft_next",
        ["camera.cycle_craft_previous"] = "#PERI_act_craft_prev",
        ["camera.clear_focus"] = "#PERI_act_clear_focus",
        ["camera.focus_primary_craft"] = "#PERI_act_focus_primary",
        ["camera.cycle_view_mode"] = "#PERI_act_cycle_view",
        ["camera.toggle_map"] = "#PERI_act_toggle_map",
        ["camera.cycle_iva"] = "#PERI_act_cycle_iva",
        ["camera.zoom_in"] = "#PERI_act_zoom_in",
        ["camera.zoom_out"] = "#PERI_act_zoom_out",
    };

    private static string ActionName(InputActionDefinition action)
    {
        if (ActionKeys.TryGetValue(action.Id, out var key))
            return Txt.Get(key);
        if (action.Id.StartsWith("flight.action_group_", StringComparison.Ordinal))
            return Txt.Get("#PERI_act_action_group", action.DisplayName.Substring(action.DisplayName.LastIndexOf(' ') + 1));
        return action.DisplayName;
    }

    private sealed class Row
    {
        public InputActionDefinition Definition = null!;
        public Button Key = null!;
        public Button? Remap;
    }

    private readonly SettingsService _settings;
    private readonly Dictionary<string, Row> _rows = new(StringComparer.Ordinal);
    private readonly Label _note = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
    private Button _reset = null!;
    private Control? _footer;

    /// <summary>The Reset to defaults button row, shown by the settings window under the scroll area (plan 1488).</summary>
    public Control Footer => _footer ??= BuildFooter();

    private Control BuildFooter()
    {
        _reset = UiKit.ActionButton(Txt.Get("#PERI_ctl_reset_to_defaults"));
        _reset.Name = "ResetControls";
        _reset.Pressed += OnResetPressed;
        return _reset;
    }
    private HBoxContainer _planeLayout = null!;

    /// <summary>The plane layout row (plan 360).</summary>
    public HBoxContainer PlaneLayoutRow => _planeLayout;
    private bool _confirmReset;
    private string? _listening;
    private string? _pendingModifier;

    public SettingsControlsPage(SettingsService settings) => _settings = settings;

    /// <summary>The action being rebound now, or null.</summary>
    public string? Listening => _listening;

    /// <summary>The line under the list: a result, a conflict or a refusal.</summary>
    public string NoteText => _note.Text;

    /// <summary>The Remap button of an action (the harness presses it), or null for a frozen or unlisted one.</summary>
    public Button? RemapButtonFor(string actionId) => _rows.GetValueOrDefault(actionId)?.Remap;

    /// <summary>The text of an action's key button: the key as shown (or <c>Press a key...</c> while it listens).</summary>
    public string KeyTextFor(string actionId) => _rows.TryGetValue(actionId, out var row) ? row.Key.Text : "";

    /// <summary>The number of action rows.</summary>
    public int RowCount => _rows.Count;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        // Plan 360: which craft swap roll and yaw; the list below names both meanings.
        AddChild(UiKit.Section(Txt.Get("#PERI_ctl_plane_control_layout")));
        _planeLayout = UiKit.Segmented(SettingsGraphicsPage.Words(PlaneControlLayoutRules.Names), _settings.Graphics.PlaneControlLayout,
            i => _settings.SetGraphics(_settings.Graphics.WithPlaneControlLayout(i)));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_ctl_swap_roll_and_yaw"), _planeLayout));
        AddChild(UiKit.Text(Txt.Get("#PERI_ctl_planes_a_d_roll_and_q_e_yaw_rockets"), UiTheme.FontCaption, UiTheme.TextDim));
        foreach (var context in Contexts)
        {
            AddChild(UiKit.Section(ContextTitle(context)));
            foreach (var action in InputActionCatalog.ByContext(context))
            {
                if (action.IsDeveloperAction)
                    continue;
                AddChild(BuildRow(action));
            }
        }
        // Plan 2119 (slice 2): the keys a loaded mod reads for a person outside (KIS's, from its own settings file), read only, so a key of ours on the same one shows.
        var modKeys = ExternalModules.Provider?.InputKeys() ?? Array.Empty<ExternalKeyUse>();
        if (modKeys.Count > 0)
        {
            AddChild(UiKit.Section(Txt.Get("#PERI_ctl_mod_keys_section")));
            foreach (var use in modKeys)
                AddChild(BuildModKeyRow(use));
        }
        _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        // Plan 1488: the Reset button is the page's footer, pinned by the window under the scroll area.
        _ = Footer;
        AddChild(_note);
        _settings.Changed += Refresh;
        Refresh();
    }

    public override void _ExitTree() => _settings.Changed -= Refresh;

    /// <summary>Starts or cancels listening for a new key for an action (what the Remap button does).</summary>
    public void ToggleListening(string actionId)
    {
        CancelConfirm();
        if (!_rows.TryGetValue(actionId, out var row) || row.Remap is null)
            return;
        var wasThis = _listening == actionId;
        _listening = wasThis ? null : actionId;
        _pendingModifier = null;
        SetNote(wasThis ? "" : $"Press the new key for {row.Definition.DisplayName}. Escape cancels.", false);
        Refresh();
    }

    /// <summary>Binds the listening action to a neutral key name (what a captured key does). Returns the result, or null when nothing was listening.</summary>
    public RebindResult? BindListening(string keyName)
    {
        if (_listening is not { } actionId)
            return null;
        _listening = null;
        _pendingModifier = null;
        var result = _settings.Rebind(actionId, keyName);
        var shown = KeyMap.Display(result.KeyName ?? keyName);
        switch (result.Status)
        {
            case RebindStatus.Applied:
                var conflict = ControlsRules.ConflictMessage(result, shown);
                SetNote(conflict is null ? $"{shown} bound and saved." : $"{shown} bound and saved. {conflict}", conflict is not null);
                break;
            case RebindStatus.ReservedKey:
                SetNote(Txt.Get("#PERI_ctl_escape_cannot_be_bound_it_cancels_th"), true);
                break;
            case RebindStatus.UnknownKey:
                SetNote(Txt.Get("#PERI_ctl_that_key_cannot_be_bound"), true);
                break;
            default:
                SetNote(Txt.Get("#PERI_ctl_that_action_cannot_be_rebound"), true);
                break;
        }
        Refresh();
        return result;
    }

    public override void _Input(InputEvent @event)
    {
        if (_listening is null || @event is not InputEventKey key)
            return;
        // While listening every key belongs to the rebinding: nothing else (the map, the throttle) hears it.
        GetViewport().SetInputAsHandled();
        if (key.Pressed)
        {
            if (key.Echo)
                return;
            if (key.Keycode == Key.Escape)
            {
                _listening = null;
                _pendingModifier = null;
                SetNote(Txt.Get("#PERI_ctl_rebinding_cancelled"), false);
                Refresh();
                return;
            }
            var name = KeyMap.NeutralNameOf(key);
            if (name is null)
            {
                SetNote(Txt.Get("#PERI_ctl_that_key_cannot_be_bound"), true);
                return;
            }
            if (KeyNameCatalog.IsModifier(name))
            {
                // A modifier alone binds when it is let go, so holding Shift to press another key binds the other key.
                _pendingModifier = name;
                return;
            }
            BindListening(name);
        }
        else if (_pendingModifier is { } modifier && KeyNameCatalog.IsModifier(KeyMap.NeutralNameOf(key)))
        {
            BindListening(modifier);
        }
    }

    private Control BuildRow(InputActionDefinition action)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.SettingsRowHeight)) };
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var name = UiKit.Text(ActionName(action), UiTheme.FontBody);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.VerticalAlignment = VerticalAlignment.Center;
        name.TooltipText = action.NotRemappableReason ?? action.Id;
        row.AddChild(name);

        var keyButton = new Button
        {
            Name = "Key_" + action.Id,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SettingsKeyWidth), 0),
            FocusMode = FocusModeEnum.None,
            Disabled = true,
        };
        keyButton.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontButton + 2));
        row.AddChild(keyButton);

        Button? remap = null;
        if (action.Remappable)
        {
            remap = new Button
            {
                Name = "Remap_" + action.Id,
                Text = Txt.Get("#PERI_ctl_remap"),
                CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SettingsButtonWidth), 0),
                FocusMode = FocusModeEnum.None,
            };
            remap.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontButton + 2));
            var id = action.Id;
            remap.Pressed += () => ToggleListening(id);
            row.AddChild(remap);
        }
        else
        {
            var frozen = UiKit.Text(Txt.Get("#PERI_ctl_fixed"), UiTheme.FontCaption, UiTheme.TextDim);
            frozen.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SettingsButtonWidth), 0);
            frozen.HorizontalAlignment = HorizontalAlignment.Center;
            frozen.VerticalAlignment = VerticalAlignment.Center;
            row.AddChild(frozen);
        }
        _rows[action.Id] = new Row { Definition = action, Key = keyButton, Remap = remap };
        return row;
    }

    private readonly List<(ExternalKeyUse Use, Button Key, Label Name)> _modRows = new();

    /// <summary>Plan 2119: the key of a mod's action, read only (the mod's own settings file sets it), with the head's own action on the same key marked.</summary>
    private Control BuildModKeyRow(ExternalKeyUse use)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.SettingsRowHeight)) };
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var name = UiKit.Text(use.Action, UiTheme.FontBody);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.VerticalAlignment = VerticalAlignment.Center;
        name.TooltipText = Txt.Get("#PERI_ctl_mod_key_tip", use.Owner, use.Action);
        row.AddChild(name);
        var keyButton = new Button
        {
            Name = "ModKey_" + use.KeyName + "_" + _modRows.Count,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SettingsKeyWidth), 0),
            FocusMode = FocusModeEnum.None,
            Disabled = true,
            MouseFilter = MouseFilterEnum.Pass,
        };
        keyButton.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontButton + 2));
        row.AddChild(keyButton);
        var fixedLabel = UiKit.Text(Txt.Get("#PERI_ctl_fixed"), UiTheme.FontCaption, UiTheme.TextDim);
        fixedLabel.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SettingsButtonWidth), 0);
        fixedLabel.HorizontalAlignment = HorizontalAlignment.Center;
        fixedLabel.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(fixedLabel);
        _modRows.Add((use, keyButton, name));
        return row;
    }

    /// <summary>The text of a mod key's button, by the key's neutral name (the harness reads it), or empty.</summary>
    public string ModKeyTextFor(string neutralKeyName) => _modRows.FirstOrDefault(r => r.Use.KeyName == neutralKeyName).Key?.Text ?? "";

    /// <summary>How many mod key rows the page lists.</summary>
    public int ModKeyRowCount => _modRows.Count;

    /// <summary>The conflict line of a mod key's row (the head's own action on the same key), or empty.</summary>
    public string ModKeyConflictFor(string neutralKeyName)
    {
        var row = _modRows.FirstOrDefault(r => r.Use.KeyName == neutralKeyName);
        return row.Key is null ? "" : row.Key.TooltipText;
    }

    private void RefreshModKeys(ControlsSettings? controls)
    {
        foreach (var (use, key, _) in _modRows)
        {
            key.Text = KeyMap.Display(use.KeyName);
            string? ours = null;
            foreach (var action in InputActionCatalog.All)
            {
                if (action.IsDeveloperAction)
                    continue;
                if (string.Equals(ControlsRules.EffectiveKeyName(controls, action.Id), use.KeyName, StringComparison.OrdinalIgnoreCase))
                {
                    ours = ActionName(action);
                    break;
                }
            }
            key.TooltipText = ours is null ? "" : Txt.Get("#PERI_ctl_mod_key_conflict", ours, use.Owner);
            key.AddThemeColorOverride("font_disabled_color", ours is null ? UiTheme.Text : UiTheme.Warning);
        }
    }

    private void Refresh()
    {
        var controls = _settings.Current.Controls;
        RefreshModKeys(controls);
        foreach (var row in _rows.Values)
        {
            var id = row.Definition.Id;
            var listening = _listening == id;
            var keyName = ControlsRules.EffectiveKeyName(controls, id) ?? "";
            row.Key.Text = listening ? Txt.Get("#PERI_ctl_press_a_key") : KeyMap.Display(keyName);
            UiKit.SetButtonLook(row.Key, listening ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Disabled);
            row.Key.MouseFilter = MouseFilterEnum.Ignore;
            row.Key.AddThemeColorOverride("font_disabled_color", controls is not null && controls.IsRemapped(id) ? UiTheme.Accent : UiTheme.Text);
            if (row.Remap is { } remap)
                remap.Text = listening ? Txt.Get("#PERI_menu_cancel") : Txt.Get("#PERI_ctl_remap");
        }
        _reset.Text = _confirmReset ? Txt.Get("#PERI_ctl_press_again_to_reset_every_binding") : Txt.Get("#PERI_ctl_reset_to_defaults");
    }

    private void OnResetPressed()
    {
        if (!_confirmReset)
        {
            _confirmReset = true;
            _listening = null;
            Refresh();
            return;
        }
        _confirmReset = false;
        _settings.ResetControls();
        SetNote(Txt.Get("#PERI_ctl_all_bindings_are_back_to_their_defau"), false);
    }

    private void CancelConfirm()
    {
        if (_confirmReset)
        {
            _confirmReset = false;
            Refresh();
        }
    }

    private void SetNote(string text, bool warning)
    {
        _note.Text = text;
        _note.AddThemeColorOverride("font_color", warning ? UiTheme.Warning : UiTheme.TextDim);
    }

    private static string ContextTitle(string context) => context switch
    {
        InputActionCatalog.ContextFlight => Txt.Get("#PERI_act_ctx_flight"),
        InputActionCatalog.ContextCamera => Txt.Get("#PERI_act_ctx_camera"),
        _ => context,
    };
}
