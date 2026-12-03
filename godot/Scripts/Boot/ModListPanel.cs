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

/// <summary>
/// Plan 1449: what the start menu's mods page needs: the mod folders installed (with what they hold) and the set this process loaded. Plan 2008: the order
/// this process loaded them in (<see cref="LoadedOrder"/>). Plan 2029: the bundled mods (<see cref="IPeriapsisMod.Bundled"/>), on or off, and the ids of the bundled
/// mods the process was started with switched off (the start's view; the page shows the saved set). Empty bundled list: no bundled section.
/// </summary>
public sealed record ModMenuInfo(IReadOnlyList<ModFolderInfo> Installed, ModSet Loaded, string GameDataPath = "", IReadOnlyList<string>? LoadedOrder = null,
    IReadOnlyList<IPeriapsisMod>? Bundled = null, IReadOnlySet<string>? DisabledBundled = null);

/// <summary>Plan 2008: the order the mods page shows, and the rows a dependency or a default rule placed (<see cref="ModLoadOrderResult.Held"/>).</summary>
public sealed record ModOrderPlan(IReadOnlyList<string> Order, IReadOnlyList<(string Folder, string Reason)> Held);

/// <summary>
/// Plan 1449: the mod list: one check box per mod folder of <c>GameData</c> with its part count, and a line saying the stock folders are always on. Used on the mods page of the start menu
/// (the new game's choice, and the loaded set). Plan 2008: the rows are in load order, each with up and down arrows; a held row shows an info glyph with its reason; the bar
/// has a reset glyph. Plan 2029: above the list, one tick box per bundled mod (stock, then the bundled mods, then the arranged external mods).
/// </summary>
public sealed partial class ModListPanel : VBoxContainer
{
    private readonly Dictionary<string, CheckBox> _boxes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModOrderRow> _rows = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModOrderGrip> _grips = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Button> _ups = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Button> _downs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _held = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _order = new();
    private readonly Label _stock = UiKit.Text("Squad and SquadExpansion (the stock game) are always on.", UiTheme.FontCaption, UiTheme.TextDim);
    private readonly Dictionary<string, CheckBox> _bundledBoxes = new(StringComparer.OrdinalIgnoreCase);
    private bool _syncing;
    private VBoxContainer? _list;
    private ScrollContainer? _scroll;
    private int _rowCount;
    private float _heightCap;
    private Button? _selectAll;
    private Button? _selectNone;
    private Button? _resetOrder;
    // Plan 2009: the row the insertion line is drawn on while a drag is over the list (null when none).
    private ModOrderRow? _markRow;

    /// <summary>Raised when the player ticks or unticks a mod.</summary>
    public event Action? SelectionChanged;

    /// <summary>Plan 2008: raised when the player moves a mod up or down; the argument is the new order (every listed folder).</summary>
    public event Action<IReadOnlyList<string>>? OrderChanged;

    /// <summary>Plan 2008: raised when the player presses the reset glyph (the saved order is dropped; the page is shown again).</summary>
    public event Action? OrderResetRequested;

    /// <summary>The mod folders the list shows, in order.</summary>
    public IReadOnlyList<string> Folders { get; private set; } = Array.Empty<string>();

    /// <summary>Plan 2008: the mod folders in their current order (the list's order, not the name order).</summary>
    public IReadOnlyList<string> Order => _order.ToList();

    /// <summary>The line under the list: the always-on folders.</summary>
    public string NoteText => _stock.Text;

    /// <summary>Plan 2029: raised when the player ticks or unticks a bundled mod, with the ids now switched off (saved at once; it takes effect on the next start).</summary>
    public event Action<IReadOnlySet<string>>? BundledChanged;

    /// <summary>Plan 2029: the check box of a bundled mod (the harness ticks it), or null.</summary>
    public CheckBox? BundledBox(string id) => _bundledBoxes.TryGetValue(id, out var b) ? b : null;

    /// <summary>Plan 2029: the ids of the bundled mods now switched off, as the boxes show them.</summary>
    public IReadOnlySet<string> BundledDisabled => new HashSet<string>(_bundledBoxes.Where(p => !p.Value.ButtonPressed).Select(p => p.Key), StringComparer.OrdinalIgnoreCase);

    /// <summary>The check box of <paramref name="folder"/> (the harness presses it), or null.</summary>
    public CheckBox? Box(string folder) => _boxes.TryGetValue(folder, out var b) ? b : null;

    /// <summary>Plan 2008: the up arrow of <paramref name="folder"/> (the harness presses it), or null.</summary>
    public Button? UpButton(string folder) => _ups.TryGetValue(folder, out var b) ? b : null;

    /// <summary>Plan 2008: the down arrow of <paramref name="folder"/> (the harness presses it), or null.</summary>
    public Button? DownButton(string folder) => _downs.TryGetValue(folder, out var b) ? b : null;

    /// <summary>Plan 2008: the reset glyph of the order (the harness presses it), or null.</summary>
    public Button? ResetOrderButton => _resetOrder;

    /// <summary>The ticked mods.</summary>
    public ModSet Selected => new(_boxes.Where(p => p.Value.ButtonPressed).Select(p => p.Key));

    /// <summary>
    /// Shows <paramref name="mods"/> with the folders of <paramref name="selected"/> ticked, in <paramref name="plan"/>'s order (a mod the plan does not list goes
    /// last, in the order given). Plan 2029: above them, the <paramref name="bundled"/> mods, each ticked unless it is in <paramref name="disabledBundled"/>.
    /// </summary>
    public void Show(IReadOnlyList<ModFolderInfo> mods, ModSet selected, ModOrderPlan? plan = null, IReadOnlyList<IPeriapsisMod>? bundled = null,
        IReadOnlySet<string>? disabledBundled = null)
    {
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            // The stock line is kept (re-added below): freeing it would leave the field pointing at a freed node.
            if (child != _stock)
                child.QueueFree();
        }
        _bundledBoxes.Clear();
        _boxes.Clear();
        _rows.Clear();
        _grips.Clear();
        _markRow = null;
        _ups.Clear();
        _downs.Clear();
        _held.Clear();
        _order.Clear();
        Folders = mods.Select(m => m.Folder).ToList();
        if (plan is not null)
        {
            foreach (var (folder, reason) in plan.Held)
                _held[folder] = reason;
        }
        var byName = mods.ToDictionary(m => m.Folder, StringComparer.OrdinalIgnoreCase);
        foreach (var folder in (plan?.Order ?? Array.Empty<string>()).Where(byName.ContainsKey))
        {
            if (!_order.Contains(folder, StringComparer.OrdinalIgnoreCase))
                _order.Add(folder);
        }
        foreach (var mod in mods)
        {
            if (!_order.Contains(mod.Folder, StringComparer.OrdinalIgnoreCase))
                _order.Add(mod.Folder);
        }

        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        if (BuildBundled(bundled ?? Array.Empty<IPeriapsisMod>(), disabledBundled) is { } bundledSection)
            AddChild(bundledSection);
        AddChild(BuildBar());
        AddChild(_stock);
        _stock.AutowrapMode = TextServer.AutowrapMode.WordSmart;

        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var folder in _order)
        {
            var mod = byName[folder];
            var row = BuildRow(mod, selected.Includes(mod.Folder));
            _rows[mod.Folder] = row;
            _list.AddChild(row);
        }
        if (mods.Count == 0)
            _list.AddChild(UiKit.Text("No mod is installed in GameData.", UiTheme.FontBody, UiTheme.TextDim));
        RefreshArrows();
        var scroll = UiKit.Scroll(_list);
        scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scroll = scroll;
        _rowCount = mods.Count;
        ApplyListHeight();
        AddChild(scroll);
    }

    /// <summary>One row: the grip (plan 2009, dragged to a new place), the check box (with its part count), the held glyph when a dependency or a rule placed it, and the up and down arrows.</summary>
    private ModOrderRow BuildRow(ModFolderInfo mod, bool ticked)
    {
        var folder = mod.Folder;
        var row = new ModOrderRow(folder);
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        var grip = new ModOrderGrip(folder, Txt.Get("#PERI_menu_mods_drag_tip"));
        grip.DragEnded += ClearDropMark;
        _grips[folder] = grip;
        row.AddChild(grip);
        var box = new CheckBox
        {
            Name = "Mod_" + folder,
            Text = $"{folder}  ({mod.PartCount} part{(mod.PartCount == 1 ? "" : "s")})",
            ButtonPressed = ticked,
            FocusMode = FocusModeEnum.None,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = $"{mod.CfgFileCount} config files, {mod.PatchFileCount} patch files, {mod.DllCount} plugin files (never loaded)",
        };
        box.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        box.Toggled += _ =>
        {
            if (!_syncing)
                SelectionChanged?.Invoke();
        };
        _boxes[folder] = box;
        row.AddChild(box);
        if (_held.TryGetValue(folder, out var reason))
            row.AddChild(UiKit.GlyphButton("ModHeld_" + folder, HeldTooltip(reason), false, (icon, _, s, tint) => DrawInfo(icon, s, tint)));
        var up = UiKit.GlyphButton("ModUp_" + folder, Txt.Get("#PERI_menu_mods_move_up_tip"), false, (icon, _, s, tint) => UiKit.DrawArrow(icon, s, tint, true));
        up.Pressed += () => Move(folder, -1);
        var down = UiKit.GlyphButton("ModDown_" + folder, Txt.Get("#PERI_menu_mods_move_down_tip"), false, (icon, _, s, tint) => UiKit.DrawArrow(icon, s, tint, false));
        down.Pressed += () => Move(folder, 1);
        _ups[folder] = up;
        _downs[folder] = down;
        row.AddChild(up);
        row.AddChild(down);
        // Plan 2009: a grip dragged over the row, or over any of its children, lands here (see ModOrderRow).
        row.Accepts = DropAccepts;
        row.Dropped += DropOn;
        foreach (var child in row.GetChildren())
        {
            if (child is Control control)
                row.ForwardDropsFrom(control);
        }
        return row;
    }

    /// <summary>Plan 2009: the grip of <paramref name="folder"/>'s row (the harness drags it), or null. Stock and bundled rows have none.</summary>
    public ModOrderGrip? GripOf(string folder) => _grips.TryGetValue(folder, out var grip) ? grip : null;

    /// <summary>Plan 2009: the insertion line of <paramref name="folder"/>'s row now: -1 top, +1 bottom, 0 none (the harness reads it).</summary>
    public int DropLineOf(string folder) => _rows.TryGetValue(folder, out var row) ? row.LineEdge : 0;

    /// <summary>Plan 2009: the row of <paramref name="folder"/> (the harness aims a drop at its upper half), or null.</summary>
    public ModOrderRow? RowOf(string folder) => _rows.TryGetValue(folder, out var row) ? row : null;

    /// <summary>Plan 2009: whether the grip <paramref name="dragged"/> may land above or below <paramref name="over"/> (the lower half when <paramref name="below"/>); shows the line there.</summary>
    private bool DropAccepts(ModOrderRow over, string dragged, bool below)
    {
        if (SlotFor(over.Folder, dragged, below) is null)
        {
            ClearDropMark();
            return false;
        }
        if (!ReferenceEquals(_markRow, over))
        {
            ClearDropMark();
            _markRow = over;
        }
        over.SetLine(below ? 1 : -1);
        return true;
    }

    /// <summary>Plan 2009: a drop above or below <paramref name="over"/>'s row: the line goes, and the folder moves into that gap through the arrows' path.</summary>
    private void DropOn(ModOrderRow over, string dragged, bool below)
    {
        ClearDropMark();
        if (SlotFor(over.Folder, dragged, below) is { } slot)
            MoveToSlot(dragged, slot);
    }

    /// <summary>Plan 2009: the list's insertion line goes (the drag ended, or the drop is not allowed here).</summary>
    private void ClearDropMark()
    {
        _markRow?.SetLine(0);
        _markRow = null;
    }

    /// <summary>
    /// Plan 2009: the gap <paramref name="dragged"/> lands in when it is dropped on <paramref name="over"/>'s upper or lower half, or null when that would change
    /// nothing (the row's own gaps) or either folder is not listed.
    /// </summary>
    private int? SlotFor(string over, string dragged, bool below)
    {
        var at = IndexOf(over);
        var from = IndexOf(dragged);
        if (at < 0 || from < 0)
            return null;
        var slot = below ? at + 1 : at;
        return ModLoadOrder.ChangesOrder(_order.Count, from, slot) ? slot : null;
    }

    private int IndexOf(string folder) => _order.FindIndex(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase));

    private static string HeldTooltip(string reason)
    {
        if (reason.StartsWith(ModLoadOrder.ReasonNeeds, StringComparison.Ordinal))
            return Txt.Get("#PERI_menu_mods_order_held_needs", reason[ModLoadOrder.ReasonNeeds.Length..]);
        return reason == ModLoadOrder.ReasonFirst
            ? Txt.Get("#PERI_menu_mods_order_held_first")
            : Txt.Get("#PERI_menu_mods_order_held_last");
    }

    /// <summary>Plan 2008: moves <paramref name="folder"/> one place up (-1) or down (+1) in the order; the list rows move with it.</summary>
    private void Move(string folder, int delta)
    {
        var from = IndexOf(folder);
        if (from < 0)
            return;
        // The gap above the previous row, or below the next one (plan 2009: the arrows and the drag share MoveToSlot).
        MoveToSlot(folder, delta < 0 ? from - 1 : from + 2);
    }

    /// <summary>
    /// Plan 2009: the one move path of the order, for the arrows and for a drag: the rows move, the arrows are refreshed and <see cref="OrderChanged"/> reports the
    /// order (the page saves it and the resolver applies dependencies and held rows when it is read back).
    /// </summary>
    private void MoveToSlot(string folder, int slot)
    {
        var from = IndexOf(folder);
        if (from < 0 || _list is null || !ModLoadOrder.ChangesOrder(_order.Count, from, slot))
            return;
        var next = ModLoadOrder.MoveToSlot(_order, from, slot);
        _order.Clear();
        _order.AddRange(next);
        _list.MoveChild(_rows[folder], IndexOf(folder));
        RefreshArrows();
        OrderChanged?.Invoke(Order);
    }

    private void RefreshArrows()
    {
        for (var i = 0; i < _order.Count; i++)
        {
            if (_ups.TryGetValue(_order[i], out var up))
                up.Disabled = i == 0;
            if (_downs.TryGetValue(_order[i], out var down))
                down.Disabled = i == _order.Count - 1;
        }
    }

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
        var floor = row * Math.Clamp(_rowCount, 2, 7);
        _scroll.CustomMinimumSize = new Vector2(0, Mathf.Max(floor, Mathf.Min(_heightCap, row * _rowCount)));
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

    /// <summary>Plan 1731: the toolbar above the list: select all and select none, and (plan 2008) the reset glyph of the order, as icons with tooltips.</summary>
    private HBoxContainer BuildBar()
    {
        var bar = new HBoxContainer { Name = "ModListBar", Alignment = AlignmentMode.End, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bar.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        _resetOrder = UiKit.GlyphButton("ModOrderReset", Txt.Get("#PERI_menu_mods_order_reset_tip"), false, (icon, _, s, tint) => DrawReset(icon, s, tint));
        _resetOrder.Pressed += () => OrderResetRequested?.Invoke();
        _selectAll = UiKit.GlyphButton("SelectAllMods", Txt.Get("#PERI_menu_mods_select_all_tip"), false, (icon, _, s, tint) => UiKit.DrawSelectAll(icon, s, tint));
        _selectAll.Pressed += SelectAll;
        _selectNone = UiKit.GlyphButton("SelectNoneMods", Txt.Get("#PERI_menu_mods_select_none_tip"), false, (icon, _, s, tint) => UiKit.DrawSelectNone(icon, s, tint));
        _selectNone.Pressed += SelectNone;
        bar.AddChild(_resetOrder);
        bar.AddChild(_selectAll);
        bar.AddChild(_selectNone);
        return bar;
    }

    /// <summary>Plan 2008: an info mark (a circle with an i) into the square <paramref name="s"/>.</summary>
    private static void DrawInfo(Control icon, float s, Color tint)
    {
        var line = Mathf.Max(1.5f, s * 0.09f);
        icon.DrawArc(new Vector2(s * 0.5f, s * 0.5f), s * 0.4f, 0f, Mathf.Tau, 32, tint, line, true);
        icon.DrawCircle(new Vector2(s * 0.5f, s * 0.3f), s * 0.06f, tint);
        icon.DrawLine(new Vector2(s * 0.5f, s * 0.44f), new Vector2(s * 0.5f, s * 0.74f), tint, line, true);
    }

    /// <summary>Plan 2008: a circular arrow (reset) into the square <paramref name="s"/>.</summary>
    private static void DrawReset(Control icon, float s, Color tint)
    {
        var line = Mathf.Max(1.5f, s * 0.1f);
        var c = new Vector2(s * 0.5f, s * 0.5f);
        var r = s * 0.36f;
        icon.DrawArc(c, r, -Mathf.Pi * 0.5f + 0.5f, Mathf.Pi * 1.6f, 28, tint, line, true);
        var tip = c + new Vector2(Mathf.Cos(-Mathf.Pi * 0.5f + 0.5f), Mathf.Sin(-Mathf.Pi * 0.5f + 0.5f)) * r;
        icon.DrawColoredPolygon(new[] { tip + new Vector2(-s * 0.2f, 0f), tip + new Vector2(s * 0.12f, -s * 0.16f), tip + new Vector2(s * 0.12f, s * 0.16f) }, tint);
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
