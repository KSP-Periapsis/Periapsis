// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Content;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>Plan 1449: what the start menu's mods page needs: the mod folders installed (with what they hold) and the set this process loaded.</summary>
public sealed record ModMenuInfo(IReadOnlyList<ModFolderInfo> Installed, ModSet Loaded, string GameDataPath = "");

/// <summary>
/// Plan 1449: the mod list: one check box per mod folder of <c>GameData</c> with its part count, and a line saying the stock folders are always on. Used on the mods page of the start menu
/// (the new game's choice, and the loaded set).
/// </summary>
public sealed partial class ModListPanel : VBoxContainer
{
    private readonly Dictionary<string, CheckBox> _boxes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Label _stock = UiKit.Text("Squad and SquadExpansion (the stock game) are always on.", UiTheme.FontCaption, UiTheme.TextDim);
    private bool _syncing;

    /// <summary>Raised when the player ticks or unticks a mod.</summary>
    public event Action? SelectionChanged;

    /// <summary>The mod folders the list shows, in order.</summary>
    public IReadOnlyList<string> Folders { get; private set; } = Array.Empty<string>();

    /// <summary>The line under the list: the always-on folders.</summary>
    public string NoteText => _stock.Text;

    /// <summary>The check box of <paramref name="folder"/> (the harness presses it), or null.</summary>
    public CheckBox? Box(string folder) => _boxes.TryGetValue(folder, out var b) ? b : null;

    /// <summary>The ticked mods.</summary>
    public ModSet Selected => new(_boxes.Where(p => p.Value.ButtonPressed).Select(p => p.Key));

    /// <summary>Shows <paramref name="mods"/> with the folders of <paramref name="selected"/> ticked.</summary>
    public void Show(IReadOnlyList<ModFolderInfo> mods, ModSet selected)
    {
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        _boxes.Clear();
        Folders = mods.Select(m => m.Folder).ToList();
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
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
}
