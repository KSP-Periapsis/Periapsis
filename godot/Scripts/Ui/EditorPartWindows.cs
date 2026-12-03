// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Localization;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The part windows of the vessel editor (plan 276), the counterpart of the Unity <c>EditorPartWindow</c> and the editor's twin of the flight <see cref="PartWindows"/>: a still right click on a placed part opens
/// its window, a second one closes it, a click on another part closes every unpinned window but its own, at most <see cref="PartWindowModel.MaxWindows"/> are open. The window is the flight's
/// <see cref="PartWindow"/>, fed the editor's rows (<see cref="PartWindowModel.BuildEditor"/>: deploy at launch, a fill slider per resource, the thrust limit, the wheel's steering toggles, the symmetry note);
/// every control runs <see cref="PartWindowModel.ApplyEditor"/>, which writes the part's launch settings through the draft, so the whole symmetry set takes it and the saved or launched craft carries it.
/// </summary>
public sealed partial class EditorPartWindows : Control
{
    private readonly Func<EditorAssemblyDraft> _draft;
    private readonly Func<string, PartDefinition?> _definition;
    private readonly Func<PartDefinition, string> _title;
    private readonly LocalizationDictionary? _localization;
    private readonly List<PartWindow> _windows = new();

    public EditorPartWindows(Func<EditorAssemblyDraft> draft, Func<string, PartDefinition?> definition, Func<PartDefinition, string> title, LocalizationDictionary? localization = null)
    {
        _localization = localization;
        _draft = draft;
        _definition = definition;
        _title = title;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>Plan 415: the cost line of a draft entry (career only), or null; set by the editor.</summary>
    public Func<string, string?>? CostLine { get; set; }

    /// <summary>Plan 447: a drag or click in the slots row was refused; the text says why (the editor shows it in its status line, never a silent drop).</summary>
    public event Action<string>? InventoryRefused;

    /// <summary>Raised after a window's control changed a launch setting (the editor redraws a deploy pose and its status).</summary>
    public event Action<string>? SettingChanged;

    /// <summary>Plan 432: the servo parts that can be posed (the editor builds it once from the install's models), or null; the windows pose the draft through it when a target changes.</summary>
    public Func<Periapsis.Sim.Robotics.ServoCatalogue?>? Servos { get; set; }

    /// <summary>Plan 447: what the slots row needs (the item catalogue, a part lookup, display names and the game's part gating); null shows no slots. Built fresh per call so a change of research shows at once.</summary>
    public Func<EditorInventoryContext?>? Inventory { get; set; }

    /// <summary>Plan 432: raised after a servo row changed the settings (and so possibly the poses of the parts it carries): the editor draws the draft again.</summary>
    public event Action<string>? ServoChanged;

    /// <summary>Plan 432: the preview slider moved: the entry id and the coordinate to show (the view only; the draft is not touched).</summary>
    public event Action<string, double>? PreviewRequested;

    /// <summary>Plan 432: the sweep button was pressed for the entry.</summary>
    public event Action<string>? SweepRequested;

    /// <summary>Raised after a variant was selected in a window (plan 380): the editor draws the symmetry set again, since the objects, the texture and the nodes changed.</summary>
    public event Action<string>? VariantChanged;

    /// <summary>Plan 751: the "Save as subassembly" row was pressed for the entry.</summary>
    public event Action<string>? SubassemblyRequested;

    /// <summary>Plan 485: the "Build fairing" button was pressed for the entry.</summary>
    public event Action<string>? FairingBuildRequested;

    /// <summary>Plan 1719: the "Expand fairing" / "Fold fairing" button was pressed for the entry (the editor spreads the shell, a view only).</summary>
    public event Action<string>? FairingExpandRequested;

    /// <summary>Plan 1719: whether the editor shows the entry's fairing spread open (the row's label follows it).</summary>
    public Func<string, bool>? FairingExpanded { get; set; }

    /// <summary>The open windows, oldest first.</summary>
    public IReadOnlyList<PartWindow> Windows => _windows;

    /// <summary>
    /// Plan 332: a left press anywhere that is not inside an open window closes every window that is not pinned. A press inside a window (its controls, its title, its pin)
    /// does not. The right click that opens a window is read where it is released (see <see cref="HandleClick"/>), so it keeps its toggle.
    /// </summary>
    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press || _windows.Count == 0)
            return;
        CloseUnpinnedOutside(press.Position);
    }

    /// <summary>Closes every unpinned window that does not contain <paramref name="screenPosition"/> and returns how many closed. A press inside any window closes nothing.</summary>
    public int CloseUnpinnedOutside(Vector2 screenPosition)
    {
        foreach (var window in _windows)
        {
            if (window.GetGlobalRect().HasPoint(screenPosition))
                return 0;
        }
        var closed = 0;
        foreach (var window in _windows.ToArray())
        {
            if (window.Pinned)
                continue;
            Close(window);
            closed++;
        }
        return closed;
    }

    /// <summary>The window of a draft entry, or null.</summary>
    public PartWindow? Find(string entryId) => _windows.Find(w => w.PartId == entryId);

    /// <summary>
    /// A right click on the placed part of an entry (<paramref name="entryId"/> null: on empty space): every unpinned window but that part's closes, and that part's window toggles. Returns what happened.
    /// </summary>
    public string HandleClick(string? entryId, Vector2 screenPosition)
    {
        var closed = 0;
        foreach (var window in _windows.ToArray())
        {
            if (window.Pinned || (entryId is not null && window.PartId == entryId))
                continue;
            Close(window);
            closed++;
        }
        var result = "closed " + closed + " unpinned";
        if (entryId is not null)
            result += "; " + Toggle(entryId, screenPosition);
        return result;
    }

    /// <summary>Opens the part's window, or closes it when it is open (a pinned one only closes with its close button).</summary>
    public string Toggle(string entryId, Vector2 screenPosition)
    {
        if (Find(entryId) is { } existing)
        {
            if (existing.Pinned)
                return "pinned, kept open";
            Close(existing);
            return "closed";
        }
        return Open(entryId, screenPosition);
    }

    /// <summary>Opens the window of a draft entry with its top-left corner just right of and below <paramref name="screenPosition"/>.</summary>
    public string Open(string entryId, Vector2 screenPosition)
    {
        var draft = _draft();
        if (!draft.TryGetEntry(entryId, out var entry) || _definition(entry.PartName) is not { } part)
            return "part not in the draft";
        var window = new PartWindow(-1, entryId);
        window.Execute = (actionId, value) => Run(window, part, actionId, value);
        window.HandDrop = slot => HandIntoSlot(window, part, slot);
        window.CloseRequested += Close;
        window.SetModel(ModelFor(draft, entryId, part));
        AddChild(window);
        _windows.Add(window);
        // Plan 363: a window the player has moved before opens where they left it.
        if (window.Moved)
            window.ApplyAnchor();
        else
            window.Position = screenPosition + new Vector2(UiTheme.Px(UiTheme.WindowOpenOffset), UiTheme.Px(UiTheme.WindowOpenOffset));
        window.Resized += () => window.MoveTo(window.GlobalPosition);
        return "opened";
    }

    /// <summary>The model of a part's window: the shared editor rows, and (plan 751) the "Save as subassembly" row every window ends with.</summary>
    private PartWindowModel ModelFor(EditorAssemblyDraft draft, string entryId, PartDefinition part)
    {
        var model = PartWindowModel.BuildEditor(draft, entryId, part, _title(part), _localization, CostLine?.Invoke(entryId), Servos?.Invoke(), Inventory?.Invoke(),
            FairingExpanded?.Invoke(entryId) ?? false);
        model.Actions.Add(PartWindowModel.SaveSubassemblyRow);
        return model;
    }

    /// <summary>Plan 432: a window closed (the entry id): a range-of-motion preview that window was showing ends.</summary>
    public event Action<string>? WindowClosed;

    /// <summary>Closes a window.</summary>
    public void Close(PartWindow window)
    {
        if (!_windows.Remove(window))
            return;
        RemoveChild(window);
        window.QueueFree();
        WindowClosed?.Invoke(window.PartId);
    }

    /// <summary>Closes every window.</summary>
    public void CloseAll()
    {
        foreach (var window in _windows.ToArray())
            Close(window);
    }

    /// <summary>
    /// Plan 2115: closes the window (pinned or not) of every part the draft no longer holds, and the KAL window of one that is gone. Cheap (an id lookup
    /// per open window), so the editor calls it after every draft change: a part deleted, picked up into the hand, taken along with its parent's branch or
    /// with its symmetry partner.
    /// </summary>
    public void CloseRemoved()
    {
        if (_windows.Count == 0 && Kal is null)
            return;
        var draft = _draft();
        foreach (var window in _windows.ToArray())
        {
            if (!draft.TryGetEntry(window.PartId, out _))
                Close(window);
        }
        if (Kal is not null && _kalHost is { } host && !draft.TryGetEntry(host.EntryId, out _))
            Kal.Toggle(false);
    }

    /// <summary>Rebuilds every window's rows from the draft (a part that is gone closes its window).</summary>
    public void RefreshNow()
    {
        var draft = _draft();
        foreach (var window in _windows.ToArray())
        {
            if (!draft.TryGetEntry(window.PartId, out var entry) || _definition(entry.PartName) is not { } part)
            {
                Close(window);
                continue;
            }
            window.SetModel(ModelFor(draft, window.PartId, part));
        }
    }

    /// <summary>plan 459: the KAL window (one at a time), or null until a KAL's "edit program" was pressed.</summary>
    public KalWindow? Kal { get; private set; }

    private EditorKalHost? _kalHost;

    /// <summary>plan 459: opens the KAL window for a draft entry (the window of a KAL part's "edit program" button), or closes it when it is open for that entry.</summary>
    public KalWindow OpenKal(string entryId, bool? open = null)
    {
        if (Kal is null || _kalHost is null || _kalHost.EntryId != entryId)
        {
            Kal?.QueueFree();
            _kalHost = new EditorKalHost(_draft, entryId, _definition, _title, id =>
            {
                SettingChanged?.Invoke(id);
                RefreshNow();
            });
            Kal = new KalWindow(_kalHost);
            AddChild(Kal);
            Kal.Toggle(true);
            return Kal;
        }
        Kal.Toggle(open);
        return Kal;
    }

    /// <summary>The part held on the cursor (its name), or null with nothing held; set by the editor.</summary>
    public Func<string?>? HeldPart { get; set; }

    /// <summary>How many parts the hand carries; more than one is a branch, which no slot takes. Set by the editor.</summary>
    public Func<int>? HeldPartCount { get; set; }

    /// <summary>Called when a held part was stored: the editor empties the hand.</summary>
    public event Action? HeldPartStored;

    /// <summary>
    /// A click on slot <paramref name="slot"/> of a container's window with a part on the cursor: the part is stored there (the same action a drag from the list runs, so the same refusals) and
    /// the hand empties; a refusal is posted to the status line and the part stays in hand. Returns true when it was stored.
    /// </summary>
    public bool HandIntoSlot(PartWindow window, PartDefinition part, int slot)
    {
        if (HeldPart?.Invoke() is not { } name)
            return false;
        if ((HeldPartCount?.Invoke() ?? 1) > 1)
        {
            InventoryRefused?.Invoke(Periapsis.Data.Localization.OwnText.Get("#PERI_inv_r_branch"));
            return false;
        }
        var action = PartWindowModel.EditorActionInvAddToPrefix + slot.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + name;
        var error = PartWindowModel.ApplyEditor(_draft(), window.PartId, part, action, 0.0, Servos?.Invoke(), Inventory?.Invoke());
        if (error is not null)
        {
            InventoryRefused?.Invoke(error);
            return false;
        }
        SettingChanged?.Invoke(window.PartId);
        HeldPartStored?.Invoke();
        RefreshNow();
        return true;
    }

    private void Run(PartWindow window, PartDefinition part, string actionId, double value)
    {
        // plan 459: a KAL's "edit program" opens its window; the program is edited there.
        if (actionId == PartWindowModel.EditorActionKalOpen)
        {
            OpenKal(window.PartId);
            return;
        }
        // Plan 751: "Save as subassembly" opens the editor's save window for the part and what hangs beneath it.
        if (actionId == PartWindowModel.EditorActionSaveSubassembly)
        {
            SubassemblyRequested?.Invoke(window.PartId);
            return;
        }
        // Plan 485: "Build fairing" puts the editor into fairing build mode for the part (the build changes the draft).
        if (actionId == PartWindowModel.EditorActionFairingBuild)
        {
            FairingBuildRequested?.Invoke(window.PartId);
            return;
        }
        // Plan 1719: the expanded view is the editor's; the row's label follows it on the next refresh.
        if (actionId == PartWindowModel.EditorActionFairingExpand)
        {
            FairingExpandRequested?.Invoke(window.PartId);
            RefreshNow();
            return;
        }
        // Plan 432: the preview and the sweep are views, handled by the editor; every other servo row changes the draft.
        if (actionId == PartWindowModel.EditorActionServoPreview)
        {
            PreviewRequested?.Invoke(window.PartId, value);
            return;
        }
        if (actionId == PartWindowModel.EditorActionServoSweep)
        {
            SweepRequested?.Invoke(window.PartId);
            return;
        }
        var error = PartWindowModel.ApplyEditor(_draft(), window.PartId, part, actionId, value, Servos?.Invoke(), Inventory?.Invoke());        if (error is not null && PartWindowModel.IsEditorInventoryAction(actionId))
            InventoryRefused?.Invoke(error);
        if (error is null && PartWindowModel.IsEditorServoAction(actionId))
            ServoChanged?.Invoke(window.PartId);
        if (error is not null)
            GD.PushWarning($"[Periapsis.Godot] editor part window {actionId}: {error}");
        else
        {
            if (actionId.StartsWith(PartWindowModel.EditorActionVariantPrefix, StringComparison.Ordinal) || actionId.StartsWith(PartWindowModel.EditorActionB9Prefix, StringComparison.Ordinal)
                || actionId == PartWindowModel.EditorActionShroud || actionId == PartWindowModel.EditorActionFairingRemove) // plan 930: the shroud is drawn again (the model is built with the switch)
                VariantChanged?.Invoke(window.PartId);
            // Plan 1789: a mod's field (a TweakScale size) changes the part's modules, which its drawn size follows: the draft is drawn again at once
            // (until now only a reload drew the new size).
            else if (actionId.StartsWith(DemoFreePlaySession.ActionExternalFieldPrefix, StringComparison.Ordinal))
                VariantChanged?.Invoke(window.PartId);
            SettingChanged?.Invoke(window.PartId);
        }
        // A slider's own value stands while it is in the hand; the toggles show their new label now.
        if (actionId != DemoFreePlaySession.ActionThrustLimit && !actionId.StartsWith(PartWindowModel.EditorActionFillPrefix, StringComparison.Ordinal))
            RefreshNow();
    }
}
