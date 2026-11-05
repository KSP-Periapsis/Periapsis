// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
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
    private Control? _footer;

    /// <summary>The Clear cache button, shown by the settings window under the scroll area (plan 1488).</summary>
    public Control Footer => _footer ??= BuildFooter();

    private Control BuildFooter()
    {
        _clear = UiKit.ActionButton("Clear cache");
        _clear.Name = "ClearCache";
        _clear.Pressed += OnClearPressed;
        return _clear;
    }
    private bool _confirmClear;
    private int _generation;
    private readonly object _managerLock = new();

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
        foreach (var name in new[] { "Meshes", "Textures", "Terrain", "Previews", "Index", "Other", "Total" })
            AddChild(BuildRow(name));
        // Plan 1488: the Clear button is the page's footer, pinned by the window under the scroll area.
        _ = Footer;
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

    /// <summary>True while a measurement (or a clear followed by one) runs on its worker thread; the rows read "measuring…".</summary>
    public bool IsMeasuring { get; private set; }

    /// <summary>
    /// Plan 486: starts measuring the cache folder on a worker thread and shows "measuring…" in the rows until the numbers arrive. The cache holds tens of thousands of
    /// small files (terrain chunks), so walking it on the frame blocked the window for seconds. A newer call supersedes an older one still running.
    /// </summary>
    public void Refresh() => Start(clear: false);

    private void Start(bool clear)
    {
        var generation = ++_generation;
        IsMeasuring = true;
        _clear.Disabled = true;
        foreach (var row in _rows.Values)
        {
            row.Count.Text = "";
            row.Size.Text = "measuring…";
        }
        _root.Text = _path.GetCacheRootPath();
        Task.Run(() =>
        {
            CacheStatistics? stats = null;
            string? error = null;
            string? clearNote = null;
            try
            {
                CacheManager manager;
                lock (_managerLock)
                    manager = _manager ??= new CacheManager(_path);
                if (clear)
                {
                    try
                    {
                        manager.ClearCache();
                        clearNote = "The cache was cleared.";
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        clearNote = "Could not clear the cache: " + ex.Message;
                    }
                }
                stats = manager.GetStatistics();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = "Could not read the cache: " + ex.Message;
            }
            Callable.From(() => Apply(generation, stats, error, clearNote)).CallDeferred();
        });
    }

    private void Apply(int generation, CacheStatistics? stats, string? error, string? clearNote)
    {
        if (!IsInstanceValid(this) || generation != _generation)
            return;
        IsMeasuring = false;
        if (clearNote is not null)
            _note.Text = clearNote;
        if (stats is null)
        {
            _note.Text = error ?? "";
            foreach (var row in _rows.Values)
                row.Size.Text = "";
            _clear.Disabled = true;
            return;
        }
        Set("Meshes", stats.MeshCount, stats.MeshSizeBytes);
        Set("Textures", stats.TextureCount, stats.TextureSizeBytes);
        Set("Terrain", stats.TerrainCount, stats.TerrainSizeBytes);
        Set("Previews", stats.PreviewCount, stats.PreviewSizeBytes);
        Set("Index", stats.IndexCount, stats.IndexSizeBytes);
        Set("Other", stats.OtherCount, stats.OtherSizeBytes);
        Set("Total", stats.TotalFileCount, stats.TotalSizeBytes);
        _clear.Disabled = false;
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
        Start(clear: true);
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
