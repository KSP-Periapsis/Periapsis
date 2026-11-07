// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The vessel editor's Action Groups mode (plan 375), in the kit's style. On the left the groups (Brakes, Gear, Light, RCS, SAS, Abort and Custom 01 to 10: Stage is left out, owner
/// decision) with the number of actions in each, one selected at a time, and under them the actions of the part that was clicked on the craft, each with the groups it is in and an
/// Add or Remove button for the selected group. On the right the selected group's contents, one row per symmetric set and action, with an x to take it out. A part's counterparts are
/// always assigned together (owner decision), so one click fills the whole set. Every rule is the shared <see cref="EditorActionGroups"/>; this class lays rows out and passes clicks on.
/// </summary>
public sealed partial class EditorActionGroupsPanel : Control
{
    private readonly Func<EditorAssemblyDraft> _draft;
    private readonly PartCatalogue _catalogue;
    private readonly Func<string, string> _displayName;
    private readonly Dictionary<ActionGroupFlags, Button> _groupButtons = new();
    private readonly List<Button> _actionButtons = new();
    private readonly List<Button> _removeButtons = new();
    private VBoxContainer? _partBox;
    private VBoxContainer? _contentsBox;
    private Label? _contentsTitle;
    private PanelContainer? _left;
    private PanelContainer? _right;
    private string _signature = "";
    private IReadOnlyList<string> _partIds = Array.Empty<string>();
    private EditorAssemblyDraft? _seenDraft;
    private int _seenVersion = -1;
    private ActionGroupFlags _seenGroup;
    private IReadOnlyList<string>? _seenPartIds;

    /// <param name="draft">The draft being built (it changes when a craft is loaded).</param>
    /// <param name="catalogue">The part catalogue.</param>
    /// <param name="displayName">A part's display name by part name.</param>
    public EditorActionGroupsPanel(Func<EditorAssemblyDraft> draft, PartCatalogue catalogue, Func<string, string> displayName)
    {
        _draft = draft;
        _catalogue = catalogue;
        _displayName = displayName;
    }

    /// <summary>The group the buttons put actions in and the contents list shows.</summary>
    public ActionGroupFlags SelectedGroup { get; private set; } = ActionGroupFlags.Custom01;

    /// <summary>The entry ids of the part set that was clicked (empty when none).</summary>
    public IReadOnlyList<string> SelectedEntries => _partIds;

    /// <summary>Raised with the entry ids to light on the craft while the pointer is over a contents row; empty when it left.</summary>
    public event Action<IReadOnlyList<string>>? Hovered;

    /// <summary>Raised when the clicked part set changed (the editor outlines it).</summary>
    public event Action? SelectionChanged;

    /// <summary>Raised after an assignment changed the draft.</summary>
    public event Action? Changed;

    /// <summary>The group buttons by group (the harness presses them).</summary>
    public IReadOnlyDictionary<ActionGroupFlags, Button> GroupButtons => _groupButtons;

    /// <summary>The Add or Remove buttons of the clicked part's actions, in the order of <see cref="ActionsOfSelection"/>.</summary>
    public IReadOnlyList<Button> ActionButtons => _actionButtons;

    /// <summary>The x buttons of the contents rows, in order.</summary>
    public IReadOnlyList<Button> RemoveButtons => _removeButtons;

    /// <summary>The left and right panels (clicks over them must not reach the 3D view).</summary>
    public Control? LeftPanel => _left;
    public Control? RightPanel => _right;

    /// <summary>The text of the contents rows as drawn.</summary>
    public IReadOnlyList<string> ContentTexts { get; private set; } = Array.Empty<string>();

    /// <summary>True when the screen point is over one of the panels.</summary>
    public bool Covers(Vector2 point) =>
        (_left?.Visible == true && _left.GetGlobalRect().HasPoint(point)) || (_right?.Visible == true && _right.GetGlobalRect().HasPoint(point));

    /// <summary>The actions of the clicked part and the groups each is in.</summary>
    public IReadOnlyList<(CatalogueAction Action, ActionGroupFlags Groups)> ActionsOfSelection =>
        _partIds.Count == 0 ? Array.Empty<(CatalogueAction, ActionGroupFlags)>() : EditorActionGroups.ActionsOf(_draft(), _catalogue, _partIds[0]);

    /// <summary>Plan 423: why a group cannot be picked (the custom groups need the building's top level), or null; set by the editor.</summary>
    public Func<ActionGroupFlags, string?>? GroupGate { get; set; }

    /// <summary>Raised with the reason when a click on a gated group is refused.</summary>
    public event Action<string>? GateRefused;

    private Label? _lockBanner;

    /// <summary>Plan 806: the lock message shown for the selected group (the building's level does not allow it), or empty.</summary>
    public string LockText => _lockBanner?.Visible == true ? _lockBanner.Text : "";

    /// <summary>Plan 806: true when assignments to <paramref name="group"/> are refused by the gate.</summary>
    public bool IsLocked(ActionGroupFlags group) => GroupGate?.Invoke(group) is not null;

    /// <summary>Chooses the group the buttons act on.</summary>
    public void SelectGroup(ActionGroupFlags group)
    {
        SelectedGroup = group;
        Refresh(force: true);
    }

    /// <summary>Selects the part set of an entry (a click on the craft); an entry with no assignable action, or none, clears the selection.</summary>
    public void SelectEntry(string? entryId)
    {
        var draft = _draft();
        if (entryId is null || !draft.TryGetEntry(entryId, out _) || !draft.IsConnectedToRoot(entryId) || !EditorActionGroups.HasActions(draft, _catalogue, entryId))
            _partIds = Array.Empty<string>();
        else
            _partIds = draft.GetGroupMembers(entryId).Select(m => m.EntryId).ToList();
        SelectionChanged?.Invoke();
        Refresh(force: true);
    }

    /// <summary>Puts action <paramref name="index"/> of the clicked part (and its counterparts) in the selected group, or takes it out when it is in it (what the button does).</summary>
    public void Toggle(int index)
    {
        var actions = ActionsOfSelection;
        if (index < 0 || index >= actions.Count || _partIds.Count == 0)
            return;
        if (GroupGate?.Invoke(SelectedGroup) is { } why)
        {
            GateRefused?.Invoke(why);
            return;
        }
        var (action, groups) = actions[index];
        if ((groups & SelectedGroup) != 0)
            EditorActionGroups.Remove(_draft(), _partIds[0], action, SelectedGroup);
        else
            EditorActionGroups.Add(_draft(), _partIds[0], action, SelectedGroup);
        Changed?.Invoke();
        Refresh(force: true);
    }

    /// <summary>Takes contents row <paramref name="index"/> out of the selected group (what its x does).</summary>
    public void RemoveRow(int index)
    {
        var rows = EditorActionGroups.Contents(_draft(), _catalogue, SelectedGroup);
        if (index < 0 || index >= rows.Count)
            return;
        if (GroupGate?.Invoke(SelectedGroup) is { } why)
        {
            GateRefused?.Invoke(why);
            return;
        }
        EditorActionGroups.Remove(_draft(), rows[index].EntryIds[0], rows[index].Action, SelectedGroup);
        Hovered?.Invoke(Array.Empty<string>());
        Changed?.Invoke();
        Refresh(force: true);
    }

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var leftColumn = new VBoxContainer();
        leftColumn.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        leftColumn.AddChild(UiKit.Text(Txt.Get("#PERI_ag_title"), UiTheme.FontHeading));
        leftColumn.AddChild(UiKit.Text(Txt.Get("#PERI_ag_pick_hint"), UiTheme.FontCaption, UiTheme.TextDim));
        _lockBanner = UiKit.Text("", UiTheme.FontCaption, UiTheme.Loss);
        _lockBanner.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _lockBanner.Name = "LockBanner";
        _lockBanner.Visible = false;
        leftColumn.AddChild(_lockBanner);
        leftColumn.AddChild(UiKit.HorizontalDivider());
        var grid =new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.Gap));
        grid.AddThemeConstantOverride("v_separation", UiTheme.PxI(UiTheme.Gap));
        foreach (var group in ActionGroups.Listed)
        {
            var button = UiKit.ActionButton(ActionGroups.Label(group));
            button.Name = "Group" + group;
            button.ClipText = false;
            var captured = group;
            button.Pressed += () =>
            {
                // Plan 806: a locked group can still be looked at; its panel shows the lock message and no assignment is taken.
                SelectGroup(captured);
                if (GroupGate?.Invoke(captured) is { } why)
                    GateRefused?.Invoke(why);
            };
            _groupButtons[group] = button;
            grid.AddChild(button);
        }
        leftColumn.AddChild(grid);
        leftColumn.AddChild(UiKit.HorizontalDivider());
        leftColumn.AddChild(UiKit.Section(Txt.Get("#PERI_ag_selected_part")));
        _partBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _partBox.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var partScroll = UiKit.Scroll(_partBox);
        partScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        leftColumn.AddChild(partScroll);
        _left = UiKit.Panel(leftColumn);
        _left.Name = "ActionGroupsLeft";
        _left.MouseFilter = MouseFilterEnum.Stop;
        _left.SetAnchorsPreset(LayoutPreset.LeftWide);
        _left.OffsetLeft = UiTheme.Px(UiTheme.Margin);
        _left.OffsetRight = UiTheme.Px(UiTheme.Margin + UiTheme.EditorCatalogueWidth * 0.78f);
        _left.OffsetTop = UiTheme.Px(UiTheme.EditorCatalogueTop);
        _left.OffsetBottom = -UiTheme.Px(UiTheme.Margin);
        AddChild(_left);

        var rightColumn = new VBoxContainer();
        rightColumn.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _contentsTitle = UiKit.Text(Txt.Get("#PERI_ag_contents"), UiTheme.FontHeading);
        rightColumn.AddChild(_contentsTitle);
        rightColumn.AddChild(UiKit.Text(Txt.Get("#PERI_ag_contents_hint"), UiTheme.FontCaption, UiTheme.TextDim));
        rightColumn.AddChild(UiKit.HorizontalDivider());
        _contentsBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _contentsBox.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.StageCardGap));
        var contentsScroll = UiKit.Scroll(_contentsBox);
        contentsScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        rightColumn.AddChild(contentsScroll);
        _right = UiKit.Panel(rightColumn);
        _right.Name = "ActionGroupsRight";
        _right.MouseFilter = MouseFilterEnum.Stop;
        _right.SetAnchorsPreset(LayoutPreset.RightWide);
        _right.OffsetLeft = -UiTheme.Px(UiTheme.Margin + UiTheme.EditorStagingWidth);
        _right.OffsetRight = -UiTheme.Px(UiTheme.Margin);
        _right.OffsetTop = UiTheme.Px(UiTheme.EditorStagingTop);
        _right.OffsetBottom = -UiTheme.Px(UiTheme.Margin);
        AddChild(_right);
        Refresh(force: true);
    }

    public override void _Process(double delta)
    {
        using var _ = Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ed.action-groups");
        Refresh(force: false);
    }

    /// <summary>Rebuilds the rows when the draft's assignments, the selection or the group changed (or <paramref name="force"/>).</summary>
    public void Refresh(bool force)
    {
        if (_partBox is null || _contentsBox is null)
            return;
        // Plan 409: a hidden panel (the Action Groups mode is off) and a draft that has not changed since the last look need no pass over every part: the signature below walked the whole
        // craft, 25 ms a frame with 600 parts.
        if (!force && !IsVisibleInTree())
            return;
        var draft = _draft();
        if (!force && ReferenceEquals(draft, _seenDraft) && draft.Version == _seenVersion && SelectedGroup == _seenGroup && ReferenceEquals(_partIds, _seenPartIds))
            return;
        _seenDraft = draft;
        _seenVersion = draft.Version;
        _seenGroup = SelectedGroup;
        _seenPartIds = _partIds;
        // Drop a selection whose part is gone (a craft was loaded, a part removed).
        if (_partIds.Count > 0 && !draft.TryGetEntry(_partIds[0], out _))
        {
            _partIds = Array.Empty<string>();
            SelectionChanged?.Invoke();
        }
        var rows = EditorActionGroups.Contents(draft, _catalogue, SelectedGroup);
        var actions = ActionsOfSelection;
        var lockText = GroupGate?.Invoke(SelectedGroup);
        var signature = lockText + "~" + string.Join("|",ActionGroups.Listed.Select(g => g.ToString() + EditorActionGroups.Count(draft, _catalogue, g)))
            + "#" + SelectedGroup + "#" + string.Join(",", _partIds)
            + "#" + string.Join(";", actions.Select(a => a.Action.Key + "=" + (int)a.Groups))
            + "#" + string.Join(";", rows.Select(r => r.PartName + r.Action.Key + string.Join(",", r.EntryIds)));
        if (!force && signature == _signature)
            return;
        _signature = signature;

        if (_lockBanner is not null)
        {
            _lockBanner.Text = lockText ?? "";
            _lockBanner.Visible = lockText is not null;
        }
        foreach (var (group, button) in _groupButtons)
        {
            var count = EditorActionGroups.Count(draft, _catalogue, group);
            button.Text = ActionGroups.Label(group) + (count > 0 ? "  (" + count + ")" : "");
            UiKit.SetButtonLook(button, group == SelectedGroup ? UiKit.ButtonLook.Active : count > 0 ? UiKit.ButtonLook.Idle : UiKit.ButtonLook.Dim);
        }

        ClearChildren(_partBox);
        _actionButtons.Clear();
        if (_partIds.Count == 0)
        {
            _partBox.AddChild(UiKit.Text(Txt.Get("#PERI_ag_no_part"), UiTheme.FontCaption, UiTheme.TextDim));
        }
        else if (draft.TryGetEntry(_partIds[0], out var entry))
        {
            var title = _displayName(entry.PartName) + (_partIds.Count > 1 ? " x" + _partIds.Count : "");
            _partBox.AddChild(UiKit.Text(title, UiTheme.FontBody));
            for (var i = 0; i < actions.Count; i++)
            {
                var (action, groups) = actions[i];
                var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                box.AddChild(UiKit.Text(action.Label, UiTheme.FontChip));
                box.AddChild(UiKit.Text(Txt.Get("#PERI_ag_in", ActionGroups.Labels(groups)), UiTheme.FontCaption, UiTheme.TextDim));
                var inGroup = (groups & SelectedGroup) != 0;
                var button = UiKit.ActionButton(Txt.Get(inGroup ? "#PERI_ag_remove_from" : "#PERI_ag_add_to", ActionGroups.Label(SelectedGroup)));
                button.Name = "Toggle" + i;
                button.ClipText = false;
                UiKit.SetButtonLook(button, inGroup ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
                var captured = i;
                button.Pressed += () => Toggle(captured);
                box.AddChild(button);
                _actionButtons.Add(button);
                _partBox.AddChild(box);
            }
        }

        ClearChildren(_contentsBox);
        _removeButtons.Clear();
        _contentsTitle!.Text = ActionGroups.Label(SelectedGroup) + (rows.Count > 0 ? "  (" + rows.Count + ")" : "");
        var texts = new List<string>();
        if (rows.Count == 0)
            _contentsBox.AddChild(UiKit.Text(Txt.Get("#PERI_ag_empty"), UiTheme.FontCaption, UiTheme.TextDim));
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var text = _displayName(row.PartName) + (row.EntryIds.Count > 1 ? " x" + row.EntryIds.Count : "") + ": " + row.Action.Label;
            texts.Add(text);
            var line = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var label = UiKit.Text(text, UiTheme.FontChip);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.ClipText = true;
            label.MouseFilter = MouseFilterEnum.Pass;
            var ids = row.EntryIds;
            label.MouseEntered += () => Hovered?.Invoke(ids);
            label.MouseExited += () => Hovered?.Invoke(Array.Empty<string>());
            line.AddChild(label);
            var x = UiKit.ActionButton("x", Txt.Get("#PERI_ag_take_out"));
            x.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            x.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ActionButtonHeight), UiTheme.Px(UiTheme.ActionButtonHeight));
            x.Name = "Remove" + i;
            var captured = i;
            x.Pressed += () => RemoveRow(captured);
            _removeButtons.Add(x);
            line.AddChild(x);
            _contentsBox.AddChild(line);
        }
        ContentTexts = texts;
    }

    private static void ClearChildren(Node box)
    {
        foreach (var child in box.GetChildren().ToList())
        {
            box.RemoveChild(child);
            child.QueueFree();
        }
    }
}
