// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Cache;
using Periapsis.Data.Settings;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The settings window's Cache page (plan 273): where the derived cache is, how much each kind of file takes (counts and sizes through the shared
/// <see cref="SettingsFormat.FormatBytes"/>), and Clear cache behind a second press. The cache is the one the Unity head shares (<see cref="GodotCachePath"/>);
/// this head's own conversions are not written to it yet, so it fills when the Unity head runs.
/// </summary>
public sealed partial class SettingsCachePage : VBoxContainer
{
    private readonly GodotCachePath _path;
    private readonly Label _root = UiKit.Text("", UiTheme.FontBody);
    private readonly Label _note = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
    private readonly Dictionary<string, (Label Count, Label Size)> _rows = new();
    private CacheManager? _manager;
    private Button _clear = null!;
    private bool _confirmClear;

    /// <param name="path">The cache folder rule (<c>-cache</c> or the per-user folder).</param>
    public SettingsCachePage(GodotCachePath path) => _path = path;

    /// <summary>The cache root shown.</summary>
    public string RootText => _root.Text;

    /// <summary>The count and size texts of a row (<c>Meshes</c>, <c>Textures</c>, <c>Previews</c>, <c>Index</c>, <c>Total</c>), or null.</summary>
    public (string Count, string Size)? RowText(string name) =>
        _rows.TryGetValue(name, out var row) ? (row.Count.Text, row.Size.Text) : null;

    /// <summary>The line under the table.</summary>
    public string NoteText => _note.Text;

    /// <summary>The Clear cache button (the harness presses it twice).</summary>
    public Button ClearButton => _clear;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        AddChild(UiKit.Section("Cache folder"));
        _root.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_root);
        AddChild(UiKit.HorizontalDivider());
        AddChild(UiKit.Section("What it holds"));
        foreach (var name in new[] { "Meshes", "Textures", "Previews", "Index", "Total" })
            AddChild(BuildRow(name));
        AddChild(UiKit.HorizontalDivider());
        _clear = UiKit.ActionButton("Clear cache");
        _clear.Name = "ClearCache";
        _clear.Pressed += OnClearPressed;
        AddChild(_clear);
        _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_note);
        AddChild(UiKit.Text("The cache is shared with the Unity head. Clearing it only makes the next load slower.", UiTheme.FontCaption, UiTheme.TextDim));
        VisibilityChanged += () =>
        {
            if (IsVisibleInTree())
                Refresh();
        };
    }

    public override void _ExitTree()
    {
        _manager?.Dispose();
        _manager = null;
    }

    /// <summary>Reads the cache folder again and fills the table.</summary>
    public void Refresh()
    {
        try
        {
            _manager ??= new CacheManager(_path);
            _root.Text = _manager.GetCacheRootPath();
            var stats = _manager.GetStatistics();
            Set("Meshes", stats.MeshCount, stats.MeshSizeBytes);
            Set("Textures", stats.TextureCount, stats.TextureSizeBytes);
            Set("Previews", stats.PreviewCount, stats.PreviewSizeBytes);
            Set("Index", stats.IndexCount, stats.IndexSizeBytes);
            Set("Total", stats.TotalFileCount, stats.TotalSizeBytes);
            _clear.Disabled = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _root.Text = _path.GetCacheRootPath();
            _note.Text = "Could not read the cache: " + ex.Message;
            _clear.Disabled = true;
        }
    }

    private void OnClearPressed()
    {
        if (!_confirmClear)
        {
            _confirmClear = true;
            _clear.Text = "Press again to delete the cache";
            return;
        }
        _confirmClear = false;
        _clear.Text = "Clear cache";
        try
        {
            _manager ??= new CacheManager(_path);
            _manager.ClearCache();
            _note.Text = "The cache was cleared.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _note.Text = "Could not clear the cache: " + ex.Message;
        }
        Refresh();
    }

    private Control BuildRow(string name)
    {
        var count = UiKit.Text("", UiTheme.FontBody);
        count.HorizontalAlignment = HorizontalAlignment.Right;
        count.CustomMinimumSize = new Vector2(UiTheme.Px(80), 0);
        var size = UiKit.Text("", UiTheme.FontBody);
        size.HorizontalAlignment = HorizontalAlignment.Right;
        size.CustomMinimumSize = new Vector2(UiTheme.Px(100), 0);
        _rows[name] = (count, size);
        var box = new HBoxContainer();
        box.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        box.AddChild(count);
        box.AddChild(size);
        box.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        return UiKit.FormRow(name, box);
    }

    private void Set(string name, int count, long bytes)
    {
        var row = _rows[name];
        row.Count.Text = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        row.Size.Text = SettingsFormat.FormatBytes(bytes);
    }
}
