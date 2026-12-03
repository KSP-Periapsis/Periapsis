// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The part windows of the flight view (plan 268), the counterpart of the Unity <c>PartActionWindows</c>. It owns the open <see cref="PartWindow"/>s
/// (at most <see cref="PartWindowModel.MaxWindows"/>, the shared limit), builds each one's model from the live session
/// (<see cref="PartWindowModel.Build"/>), runs the clicks on its buttons through <see cref="DemoFreePlaySession.ExecuteAction"/> and refreshes every window
/// at <see cref="PartWindowModel.RefreshHz"/>, but not while the left mouse button is held (a rebuild between press and release would eat the click).
/// A click in the world (<see cref="HandleWorldClick"/>) closes every unpinned window except the clicked part's, then toggles the clicked part's window.
/// </summary>
public sealed partial class PartWindows : Control
{
    private readonly DemoFreePlaySession _session;
    private readonly Action<string> _log;
    private readonly List<PartWindow> _windows = new();
    private double _sinceRefresh;

    public PartWindows(DemoFreePlaySession session, Action<string> log)
    {
        _session = session;
        _log = log;
        _session.VesselIndicesRemapped += OnRemapped;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(WorldDrop); // first child: behind every window
    }

    /// <summary>Plan 2131: the world as the drop target of an inventory drag (behind the windows).</summary>
    public InventoryWorldDrop WorldDrop { get; } = new();

    public override void _ExitTree() => _session.VesselIndicesRemapped -= OnRemapped;

    /// <summary>
    /// Plan 567: a window belongs to its vessel. When indices move, every window follows its vessel; one whose vessel was controlled and no longer is hides
    /// (a pinned window must not stay over another vessel), and one whose vessel is controlled again shows, at the position it had.
    /// </summary>
    private void OnRemapped(Func<int, int> remap)
    {
        if (CrewTransfer is { } crewTransfer)
            crewTransfer.VesselIndex = remap(crewTransfer.VesselIndex);
        if (ResourceTransfer is { } resourceTransfer)
            resourceTransfer.VesselIndex = remap(resourceTransfer.VesselIndex);
        foreach (var window in _windows)
        {
            var wasPrimary = window.VesselIndex == DemoFreePlaySession.PrimaryVesselIndex;
            window.VesselIndex = remap(window.VesselIndex);
            var isPrimary = window.VesselIndex == DemoFreePlaySession.PrimaryVesselIndex;
            if (wasPrimary && !isPrimary)
                window.Visible = false;
            else if (isPrimary)
                window.Visible = true;
        }
    }

    /// <summary>The open windows, oldest first.</summary>
    public IReadOnlyList<PartWindow> Windows => _windows;

    /// <summary>The window of a part, or null.</summary>
    public PartWindow? Find(int vesselIndex, string partId) =>
        _windows.Find(w => w.VesselIndex == vesselIndex && w.PartId == partId);

    /// <summary>
    /// A world click: with a part under it (<paramref name="partId"/> not null) every unpinned window except that part's closes and that part's window
    /// is toggled; with nothing under it every unpinned window closes. Returns what happened.
    /// </summary>
    public string HandleWorldClick(int vesselIndex, string? partId, Vector2 screenPosition)
    {
        var closed = 0;
        foreach (var window in _windows.ToArray())
        {
            if (window.Pinned || (partId is not null && window.VesselIndex == vesselIndex && window.PartId == partId))
                continue;
            Close(window);
            closed++;
        }
        var result = "closed " + closed + " unpinned";
        if (partId is not null)
            result += "; " + Toggle(vesselIndex, partId, screenPosition);
        return result;
    }

    /// <summary>Opens the part's window at a position, or closes it when it is open (a pinned one only closes with its close button). Returns what happened.</summary>
    public string Toggle(int vesselIndex, string partId, Vector2 screenPosition)
    {
        if (Find(vesselIndex, partId) is { } existing)
        {
            if (existing.Pinned)
                return "pinned, kept open";
            Close(existing);
            return "closed";
        }
        return Open(vesselIndex, partId, screenPosition);
    }

    /// <summary>Opens the window of a part with its top-left corner just right of and below <paramref name="screenPosition"/>. Returns "opened" or why not.</summary>
    public string Open(int vesselIndex, string partId, Vector2 screenPosition)
    {
        if (Find(vesselIndex, partId) is not null)
            return "already open";
        if (_session.GetPartInfo(vesselIndex, partId) is not { } info)
            return "part not found in session";

        var window = new PartWindow(vesselIndex, partId);
        window.Execute = (actionId, value) => Run(window, actionId, value);
        window.CloseRequested += Close;
        window.SetModel(PartWindowModel.Build(_session, info));
        AddChild(window);
        _windows.Add(window);
        // Plan 363: a window the player has moved before opens where they left it.
        if (window.Moved)
            window.ApplyAnchor();
        else
            window.Position = screenPosition + new Vector2(UiTheme.Px(UiTheme.WindowOpenOffset), UiTheme.Px(UiTheme.WindowOpenOffset));
        // The size is known after layout: keep the window on screen then.
        window.Resized += () => window.MoveTo(window.GlobalPosition);
        return "opened";
    }

    /// <summary>Closes a window.</summary>
    public void Close(PartWindow window)
    {
        if (!_windows.Remove(window))
            return;
        RemoveChild(window);
        window.QueueFree();
    }

    /// <summary>Closes every window.</summary>
    public void CloseAll()
    {
        foreach (var window in _windows.ToArray())
            Close(window);
    }

    /// <summary>Rebuilds every window's model from the session now. A part that is gone closes its window.</summary>
    public void RefreshNow()
    {
        foreach (var window in _windows.ToArray())
        {
            if (_session.GetPartInfo(window.VesselIndex, window.PartId) is not { } info)
            {
                Close(window);
                continue;
            }
            window.SetModel(PartWindowModel.Build(_session, info));
        }
        CrewTransfer?.Refresh();
        ResourceTransfer?.Refresh();
        _sinceRefresh = 0;
    }

    /// <summary>Counts time for the refresh rate. The owner calls it once per frame (the harness with its fixed step).</summary>
    public void Tick(double deltaSeconds)
    {
        _sinceRefresh += deltaSeconds;
        if ((_windows.Count == 0 && CrewTransfer is null && ResourceTransfer is null) || _sinceRefresh < 1.0 / PartWindowModel.RefreshHz)
            return;
        if (Input.IsMouseButtonPressed(MouseButton.Left))
            return;
        RefreshNow();
    }

    /// <summary>plan 459: the KAL window (one at a time), or null until a KAL's "open KAL editor" was pressed.</summary>
    public KalWindow? Kal { get; private set; }

    private FlightKalHost? _kalHost;

    /// <summary>plan 459: opens the KAL window of a part of a vessel, or closes it when it is open for that part.</summary>
    public KalWindow OpenKal(int vesselIndex, string partId, bool? open = null)
    {
        if (Kal is null || _kalHost is null || _kalHost.VesselIndex != vesselIndex || _kalHost.PartId != partId)
        {
            Kal?.QueueFree();
            _kalHost = new FlightKalHost(_session, vesselIndex, partId);
            Kal = new KalWindow(_kalHost);
            AddChild(Kal);
            Kal.Toggle(true);
            return Kal;
        }
        Kal.Toggle(open);
        return Kal;
    }

    /// <summary>Plan 758: the crew transfer window (one at a time), or null.</summary>
    public CrewTransferWindow? CrewTransfer { get; private set; }

    /// <summary>Plan 758: the resource transfer window (one at a time), or null.</summary>
    public ResourceTransferWindow? ResourceTransfer { get; private set; }

    /// <summary>Plan 1409: the resource transfer window's marks changed (vessel index, part id to mark; empty when the window closed); the head draws them on the craft.</summary>
    public event Action<int, IReadOnlyDictionary<string, PartHeatNodes.TransferMark>>? TransferMarksChanged;

    /// <summary>Plan 758: opens the crew transfer window for a person of a vessel, replacing an open one.</summary>
    public CrewTransferWindow OpenCrewTransfer(int vesselIndex, string crewName, Vector2 near)
    {
        CloseCrewTransfer();
        var window = new CrewTransferWindow(_session, vesselIndex, crewName);
        window.Finished += _ => CloseCrewTransfer();
        AddChild(window);
        window.Refresh();
        Place(window, near);
        CrewTransfer = window;
        return window;
    }

    /// <summary>Plan 758: opens the resource transfer window for a part, replacing an open one.</summary>
    public ResourceTransferWindow OpenResourceTransfer(int vesselIndex, string partId, Vector2 near)
    {
        CloseResourceTransfer();
        var window = new ResourceTransferWindow(_session, vesselIndex, partId);
        window.Finished += _ => CloseResourceTransfer();
        window.MarksChanged += w => TransferMarksChanged?.Invoke(w.VesselIndex, w.Marks);
        AddChild(window);
        window.Refresh();
        Place(window, near);
        ResourceTransfer = window;
        return window;
    }

    private static void Place(DraggablePanel window, Vector2 near)
    {
        if (window.Moved)
            window.ApplyAnchor();
        else
            window.Position = near + new Vector2(UiTheme.Px(UiTheme.WindowOpenOffset), UiTheme.Px(UiTheme.WindowOpenOffset));
        window.Resized += () => window.MoveTo(window.GlobalPosition);
    }

    /// <summary>Closes the crew transfer window.</summary>
    public void CloseCrewTransfer()
    {
        CrewTransfer?.QueueFree();
        CrewTransfer = null;
    }

    /// <summary>Closes the resource transfer window.</summary>
    public void CloseResourceTransfer()
    {
        ResourceTransfer?.QueueFree();
        ResourceTransfer = null;
    }

    /// <summary>The open "Transmit all" question (plan 793), or null; the harness reads and answers it.</summary>
    public ConfirmDialog? TransmitConfirm { get; private set; }

    private void AskTransmitAll(int vesselIndex, string partId, string question)
    {
        CloseTransmitConfirm();
        var dialog = new ConfirmDialog(Txt.Get("#PERI_pw_warning"), question, Txt.Get("#PERI_pw_transmit_anyway"));
        dialog.Confirmed += () =>
        {
            CloseTransmitConfirm();
            if (_session.ExecuteAction(vesselIndex, partId, DemoFreePlaySession.ActionScienceTransmitAll) is { } error)
                _log("[Periapsis.Godot] Part action " + DemoFreePlaySession.ActionScienceTransmitAll + ": " + error);
            RefreshNow();
        };
        dialog.Cancelled += CloseTransmitConfirm;
        AddChild(dialog);
        TransmitConfirm = dialog;
    }

    private void CloseTransmitConfirm()
    {
        TransmitConfirm?.QueueFree();
        TransmitConfirm = null;
    }

    private void Run(PartWindow window, string actionId, double value)
    {
        if (actionId == DemoFreePlaySession.ActionKalOpenEditor)
        {
            OpenKal(window.VesselIndex, window.PartId);
            return;
        }
        // Plan 758: the transfer windows are the head's; the session says whether this vessel may open one.
        if (actionId.StartsWith(DemoFreePlaySession.ActionTransferCrewPrefix, StringComparison.Ordinal)
            || actionId == DemoFreePlaySession.ActionTransferResources)
        {
            if (_session.ExecuteAction(window.VesselIndex, window.PartId, actionId, value) is { } refused)
            {
                _log("[Periapsis.Godot] Part action " + actionId + ": " + refused);
                return;
            }
            var beside = window.GlobalPosition + new Vector2(window.Size.X, 0);
            if (actionId == DemoFreePlaySession.ActionTransferResources)
                OpenResourceTransfer(window.VesselIndex, window.PartId, beside);
            else
                OpenCrewTransfer(window.VesselIndex, actionId.Substring(DemoFreePlaySession.ActionTransferCrewPrefix.Length), beside);
            return;
        }
        // Plan 793: "Transmit all" asks first when a result is worth less sent than recovered or the charge will not last (the original's Warning dialog, Transmit Anyway / Cancel).
        if (actionId == DemoFreePlaySession.ActionScienceTransmitAll && _session.AssessTransmitAll(window.VesselIndex, window.PartId)?.Message is { } question)
        {
            AskTransmitAll(window.VesselIndex, window.PartId, question);
            return;
        }
        var error = _session.ExecuteAction(window.VesselIndex, window.PartId, actionId, value);
        if (error is not null)
            _log("[Periapsis.Godot] Part action " + actionId + ": " + error);
        RefreshNow(); // show the result now
    }
}
