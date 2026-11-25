// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Data.Mods;
using Periapsis.GodotHead.Ui;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead;

/// <summary>Plan 1449: what the start menu's mods page needs: the mod folders installed (with what they hold) and the set this process loaded.</summary>
/// <param name="Bundled">Plan 2029: the bundled mods (<see cref="IPeriapsisMod.Bundled"/>), on or off; empty when none (the list then shows no bundled section).</param>
/// <param name="DisabledBundled">Plan 2029: the ids of the bundled mods the process was started with switched off (the start's view; the page shows the saved set).</param>
public sealed record ModMenuInfo(IReadOnlyList<ModFolderInfo> Installed, ModSet Loaded, string GameDataPath = "",
    IReadOnlyList<IPeriapsisMod>? Bundled = null, IReadOnlySet<string>? DisabledBundled = null);

/// <summary>
/// Plan 1449: the mod list: one check box per mod folder of <c>GameData</c> with its part count, and a line saying the stock folders are always on. Used on the mods page of the start menu
/// (the new game's choice, and the loaded set). Plan 2029: above the folders, one check box per bundled mod (on by default; the saved switch is <c>BundledModsSettings</c>).
/// </summary>
public sealed partial class ModListPanel : VBoxContainer
{
    private readonly Dictionary<string, CheckBox> _boxes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CheckBox> _bundledBoxes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Label _stock = UiKit.Text("Squad and SquadExpansion (the stock game) are always on.", UiTheme.FontCaption, UiTheme.TextDim);
    private bool _syncing;

    /// <summary>Raised when the player ticks or unticks a mod.</summary>
    public event Action? SelectionChanged;

    /// <summary>Plan 2029: raised when the player ticks or unticks a bundled mod, with the ids now switched off (saved at once; it takes effect on the next start).</summary>
    public event Action<IReadOnlySet<string>>? BundledChanged;

    /// <summary>Plan 2029: the check box of a bundled mod (the harness ticks it), or null.</summary>
    public CheckBox? BundledBox(string id) => _bundledBoxes.TryGetValue(id, out var b) ? b : null;

    /// <summary>Plan 2029: the ids of the bundled mods now switched off, as the boxes show them.</summary>
    public IReadOnlySet<string> BundledDisabled => new HashSet<string>(_bundledBoxes.Where(p => !p.Value.ButtonPressed).Select(p => p.Key), StringComparer.OrdinalIgnoreCase);

    /// <summary>The mod folders the list shows, in order.</summary>
    public IReadOnlyList<string> Folders { get; private set; } = Array.Empty<string>();

    /// <summary>The line under the list: the always-on folders.</summary>
    public string NoteText => _stock.Text;

    /// <summary>The check box of <paramref name="folder"/> (the harness presses it), or null.</summary>
    public CheckBox? Box(string folder) => _boxes.TryGetValue(folder, out var b) ? b : null;

    /// <summary>The ticked mods.</summary>
    public ModSet Selected => new(_boxes.Where(p => p.Value.ButtonPressed).Select(p => p.Key));

    /// <summary>
    /// Shows <paramref name="mods"/> with the folders of <paramref name="selected"/> ticked. Plan 2029: and, above them, the <paramref name="bundled"/> mods, each ticked unless
    /// it is in <paramref name="disabledBundled"/>.
    /// </summary>
    public void Show(IReadOnlyList<ModFolderInfo> mods, ModSet selected, IReadOnlyList<IPeriapsisMod>? bundled = null, IReadOnlySet<string>? disabledBundled = null)
    {
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        _boxes.Clear();
        _bundledBoxes.Clear();
        Folders = mods.Select(m => m.Folder).ToList();
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        if (BuildBundled(bundled ?? Array.Empty<IPeriapsisMod>(), disabledBundled) is { } bundledSection)
            AddChild(bundledSection);
        AddChild(BuildBar());
        var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var mod in mods)
        {
            var box = new CheckBox
            {
                Name = "Mod_" + mod.Folder,
                Text = $"{mod.Folder}  ({mod.PartCount} part{(mod.PartCount == 1 ? "" : "s")})",
                ButtonPressed = selected.Includes(mod.Folder),
                FocusMode = FocusModeEnum.None,
                TooltipText = $"{mod.CfgFileCount} config files, {mod.PatchFileCount} patch files, {mod.DllCount} plugin files (never loaded)",
            };
            box.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
            box.Toggled += _ =>
            {
                if (!_syncing)
                    SelectionChanged?.Invoke();
            };
            _boxes[mod.Folder] = box;
            list.AddChild(box);
        }
        if (mods.Count == 0)
            list.AddChild(UiKit.Text("No mod is installed in GameData.", UiTheme.FontBody, UiTheme.TextDim));
        var scroll = UiKit.Scroll(list);
        scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scroll = scroll;
        _rows = mods.Count;
        ApplyListHeight();
        AddChild(scroll);
        _stock.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        if (_stock.GetParent() is null)
            AddChild(_stock);
    }

    private ScrollContainer? _scroll;
    private int _rows;
    private float _heightCap;

    /// <summary>The list area's current minimum height in pixels (harness).</summary>
    public double ListHeight => _scroll?.CustomMinimumSize.Y ?? 0.0;

    /// <summary>
    /// Plan 1470: the most the list area may grow to (scaled pixels; 0 keeps the old 2 to 7 rows). The area shows every row when they fit under the cap and scrolls beyond it,
    /// and never drops below the old height.
    /// </summary>
    public void SetHeightCap(float cap)
    {
        _heightCap = cap;
        ApplyListHeight();
    }

    private void ApplyListHeight()
    {
        if (_scroll is null)
            return;
        var row = UiTheme.Px(UiTheme.SettingsRowHeight);
        var floor = row * Math.Clamp(_rows, 2, 7);
        _scroll.CustomMinimumSize = new Vector2(0, Mathf.Max(floor, Mathf.Min(_heightCap, row * _rows)));
    }

    /// <summary>Ticks exactly the mods of <paramref name="selected"/>.</summary>
    public void SetSelected(ModSet selected)
    {
        _syncing = true;
        foreach (var (folder, box) in _boxes)
            box.ButtonPressed = selected.Includes(folder);
        _syncing = false;
    }

    /// <summary>Plan 1731: the select-all button (the harness presses it), an icon with a tooltip.</summary>
    public Button? SelectAllButton => _selectAll;

    /// <summary>Plan 1731: the select-none button (the harness presses it), an icon with a tooltip.</summary>
    public Button? SelectNoneButton => _selectNone;

    private Button? _selectAll;
    private Button? _selectNone;

    /// <summary>
    /// Plan 2029: the bundled mods' section: a caption, one check box per bundled mod (ticked unless saved as off), and the note that a change takes effect on the
    /// next start. Null when the game has no bundled mod.
    /// </summary>
    private VBoxContainer? BuildBundled(IReadOnlyList<IPeriapsisMod> bundled, IReadOnlySet<string>? disabled)
    {
        if (bundled.Count == 0)
            return null;
        var section = new VBoxContainer { Name = "BundledMods", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        section.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        section.AddChild(UiKit.Text(Txt.Get("#PERI_mod_bundled_title"), UiTheme.FontCaption, UiTheme.TextDim));
        foreach (var mod in bundled)
        {
            var box = new CheckBox
            {
                Name = "Bundled_" + mod.Id,
                Text = $"{mod.DisplayName}  ({Txt.Get("#PERI_mod_bundled_tag")})",
                ButtonPressed = disabled is null || !disabled.Contains(mod.Id),
                FocusMode = FocusModeEnum.None,
            };
            box.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
            box.Toggled += _ =>
            {
                if (!_syncing)
                    BundledChanged?.Invoke(BundledDisabled);
            };
            _bundledBoxes[mod.Id] = box;
            section.AddChild(box);
        }
        var note = UiKit.Text(Txt.Get("#PERI_mod_bundled_note"), UiTheme.FontCaption, UiTheme.TextDim);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        section.AddChild(note);
        return section;
    }

    /// <summary>Plan 1731: the toolbar above the list: select all and select none, as icons with tooltips.</summary>
    private HBoxContainer BuildBar()
    {
        var bar = new HBoxContainer { Name = "ModListBar", Alignment = AlignmentMode.End, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bar.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        _selectAll = UiKit.GlyphButton("SelectAllMods", Txt.Get("#PERI_menu_mods_select_all_tip"), false, (icon, _, s, tint) => UiKit.DrawSelectAll(icon, s, tint));
        _selectAll.Pressed += SelectAll;
        _selectNone = UiKit.GlyphButton("SelectNoneMods", Txt.Get("#PERI_menu_mods_select_none_tip"), false, (icon, _, s, tint) => UiKit.DrawSelectNone(icon, s, tint));
        _selectNone.Pressed += SelectNone;
        bar.AddChild(_selectAll);
        bar.AddChild(_selectNone);
        return bar;
    }

    /// <summary>Plan 1731: ticks every listed mod, as if each box were clicked; the mods page's note and restart button follow <see cref="SelectionChanged"/>.</summary>
    public void SelectAll() => SetAll(true);

    /// <summary>Plan 1731: unticks every listed mod (the stock folders stay on), as if each box were clicked.</summary>
    public void SelectNone() => SetAll(false);

    private void SetAll(bool on)
    {
        var changed = false;
        _syncing = true;
        foreach (var box in _boxes.Values)
        {
            if (box.ButtonPressed == on)
                continue;
            box.ButtonPressed = on;
            changed = true;
        }
        _syncing = false;
        if (changed)
            SelectionChanged?.Invoke();
    }
}
