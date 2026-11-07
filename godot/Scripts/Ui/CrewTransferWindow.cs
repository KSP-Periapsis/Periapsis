// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 758: the crew transfer window, opened by a crewed part's "Transfer crew" action. It lists the other parts of the vessel (a docked vessel is one vessel) that have seats, with the
/// seats free and the part's title; a part the rules refuse (full, hatch blocked) is greyed out with the reason as its tooltip. Pressing a part moves the person there
/// (<see cref="DemoFreePlaySession.TransferCrew"/>) and closes the window; a refusal that appears after the press shows in the status line. The rules are the session's.
/// </summary>
public sealed partial class CrewTransferWindow : DraggablePanel
{
    /// <summary>Unscaled width of the window. [H] our choice.</summary>
    public const float Width = 340f;

    private readonly DemoFreePlaySession _session;
    private readonly string _crewName;
    private readonly VBoxContainer _rows;
    private readonly Label _prompt;
    private readonly Label _status;
    private readonly Dictionary<string, Button> _buttons = new(StringComparer.Ordinal);
    private string _shown = "";

    /// <summary>Raised when the person has been moved or the window was closed.</summary>
    public event Action<CrewTransferWindow>? Finished;

    public CrewTransferWindow(DemoFreePlaySession session, int vesselIndex, string crewName)
    {
        _session = session;
        VesselIndex = vesselIndex;
        _crewName = crewName;
        WindowKey = "crew-transfer";
        CloseOnEscape = true;
        MouseFilter = MouseFilterEnum.Stop;
        Name = "CrewTransferWindow";
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        column.AddChild(UiKit.TitleBar(this, "TRANSFER CREW", out var close));
        close.Pressed += () => Finished?.Invoke(this);
        // The original's words: "Select a part to transfer <name> to".
        _prompt = UiKit.Text(Txt.Get("#PERI_ctw_select_part", crewName),UiTheme.FontBody, UiTheme.TextDim);
        _prompt.Name = "Prompt";
        // A wrapping label needs a width to wrap at, or its height is worked out for no width at all and the window grows tall.
        _prompt.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _prompt.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 40f), 0);
        column.AddChild(_prompt);
        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Rows" };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        column.AddChild(_rows);
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.Loss);
        _status.Name = "Status";
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 40f), 0);
        column.AddChild(_status);
        AddChild(column);
    }

    /// <summary>The vessel the window belongs to (follows a re-indexing of the session's vessels).</summary>
    public int VesselIndex { get; set; }

    /// <summary>The person being moved.</summary>
    public string CrewName => _crewName;

    /// <summary>The status line (a refusal that came with the press), empty for none.</summary>
    public string StatusText => _status.Text;

    /// <summary>The button of a destination part, or null.</summary>
    public Button? ButtonFor(string partId) => _buttons.TryGetValue(partId, out var button) ? button : null;

    /// <summary>The destination buttons in the order drawn.</summary>
    public IReadOnlyCollection<Button> Buttons => _buttons.Values;

    /// <summary>Rebuilds the list from the session when it changed (the person is gone from the craft: the window finishes).</summary>
    public void Refresh()
    {
        if (Periapsis.Sim.Crew.CrewTransfer.PartOf(CrewMap(), _crewName) is null)
        {
            Finished?.Invoke(this);
            return;
        }
        var targets = _session.CrewTransferTargets(VesselIndex, _crewName, includeFull: true);
        var signature = new System.Text.StringBuilder();
        foreach (var t in targets)
            signature.Append(t.PartId).Append(':').Append(t.FreeSeats).Append(':').Append(_session.CrewTransferRefusal(VesselIndex, _crewName, t.PartId)).Append('|');
        if (signature.ToString() == _shown)
            return;
        _shown = signature.ToString();
        foreach (var child in _rows.GetChildren())
            child.QueueFree();
        _buttons.Clear();
        if (targets.Count == 0)
        {
            var none = UiKit.Text(Txt.Get("#PERI_ctw_none"),UiTheme.FontBody, UiTheme.TextDim);
            none.Name = "None";
            _rows.AddChild(none);
        }
        foreach (var target in targets)
        {
            var refusal = _session.CrewTransferRefusal(VesselIndex, _crewName, target.PartId);
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
            var button = UiKit.ActionButton(target.Title, refusal ?? Txt.Get("#PERI_ctw_move_tip", _crewName, target.Title));
            button.Name = "To_" + target.PartId;
            button.Disabled = refusal is not null;
            var partId = target.PartId;
            button.Pressed += () => Choose(partId);
            var seats = UiKit.Text(target.FreeSeats.ToString(CultureInfo.InvariantCulture) + "/" + target.Capacity.ToString(CultureInfo.InvariantCulture) + " free", UiTheme.FontCaption, UiTheme.TextDim);
            seats.CustomMinimumSize = new Vector2(UiTheme.Px(64f), 0);
            seats.VerticalAlignment = VerticalAlignment.Center;
            seats.HorizontalAlignment = HorizontalAlignment.Right;
            row.AddChild(button);
            row.AddChild(seats);
            _rows.AddChild(row);
            _buttons[target.PartId] = button;
        }
    }

    private IReadOnlyDictionary<string, IReadOnlyList<string>>? CrewMap() =>
        VesselIndex >= 0 && VesselIndex < _session.World.Vessels.Count ? _session.World.Vessels[VesselIndex].Crew : null;

    /// <summary>Moves the person to a part, as pressing its button does. A refusal is shown in the status line; success closes the window.</summary>
    public void Choose(string partId)
    {
        if (_session.TransferCrew(VesselIndex, _crewName, partId) is { } why)
        {
            _status.Text = why;
            return;
        }
        Finished?.Invoke(this);
    }
}
