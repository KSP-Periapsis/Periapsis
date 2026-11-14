// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 758: the resource transfer window, opened by a part's "Transfer resources" action. Pick a resource the part holds; every other part of the vessel that holds it is listed with its
/// amount and two buttons, Out (this part to that one) and In (that one to this part). A pair the rules refuse (no crossfeed between them with the game's option on, the research
/// building's level) has its buttons greyed out and the reason beside it. A running transfer moves at the rate slider's share of <see cref="ResourceTransfer.RateUnitsPerSecond"/> and is
/// listed with a Stop button. The rules and the stepping are the session's.
/// </summary>
public sealed partial class ResourceTransferWindow : DraggablePanel
{
    /// <summary>Unscaled width of the window. [H] our choice.</summary>
    public const float Width = 420f;

    /// <summary>Unscaled height of the partner list before it scrolls. [H] our choice.</summary>
    public const float ListHeight = 220f;

    private readonly DemoFreePlaySession _session;
    private readonly string _partId;
    private readonly string _partTitle;
    private readonly Label _source;
    private readonly HBoxContainer _choiceHost;
    private readonly VBoxContainer _partners;
    private readonly VBoxContainer _active;
    private readonly Label _rateText;
    private readonly HSlider _rate;
    private readonly Label _status;
    private readonly Dictionary<string, (Button Out, Button In, Label Amount)> _rows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _stops = new(StringComparer.Ordinal);
    private readonly List<string> _resources = new();
    private string _resource = "";
    private string _shown = "";
    private string _shownActive = "";
    private string _choiceSignature = "";
    private readonly Dictionary<string, string> _labels = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<string, PartHeatNodes.TransferMark> _marks = new Dictionary<string, PartHeatNodes.TransferMark>();
    private string _marksSignature = "";
    private string? _hoverFrom, _hoverTo;

    /// <summary>Raised when the window was closed.</summary>
    public event Action<ResourceTransferWindow>? Finished;

    public ResourceTransferWindow(DemoFreePlaySession session, int vesselIndex, string partId)
    {
        _session = session;
        VesselIndex = vesselIndex;
        _partId = partId;
        _partTitle = session.GetPartInfo(vesselIndex, partId)?.DisplayName ?? partId;
        WindowKey = "resource-transfer";
        CloseOnEscape = true;
        MouseFilter = MouseFilterEnum.Stop;
        Name = "ResourceTransferWindow";
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        column.AddChild(UiKit.TitleBar(this, Txt.Get("#PERI_rt_title"), out var close));
        close.Pressed += () => Finished?.Invoke(this);
        _source = UiKit.Text(_partTitle, UiTheme.FontBody, UiTheme.Text);
        _source.Name = "Source";
        column.AddChild(_source);
        _choiceHost = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "ResourceChoice" };
        column.AddChild(_choiceHost);
        column.AddChild(UiKit.Section(Txt.Get("#PERI_rt_hint")));
        _partners = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Partners", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _partners.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var scroll = UiKit.Scroll(_partners);
        scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(ListHeight));
        column.AddChild(scroll);
        column.AddChild(UiKit.HorizontalDivider());
        var rateRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        rateRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _rateText = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _rateText.Name = "RateText";
        _rateText.CustomMinimumSize = new Vector2(UiTheme.Px(110f), 0);
        _rate = UiKit.Slider(1.0, ResourceTransfer.MinRateFraction, 1.0, 0.05);
        _rate.Name = "Rate";
        _rate.ValueChanged += _ => ShowRate();
        rateRow.AddChild(_rateText);
        rateRow.AddChild(_rate);
        column.AddChild(rateRow);
        ShowRate();
        _active = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Running" };
        _active.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        column.AddChild(_active);
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.Loss);
        _status.Name = "Status";
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 40f), 0); // a wrapping label needs a width to wrap at
        column.AddChild(_status);
        AddChild(column);
    }

    /// <summary>The vessel the window belongs to.</summary>
    public int VesselIndex { get; set; }

    /// <summary>The part the window was opened on.</summary>
    public string PartId => _partId;

    /// <summary>The resource shown now.</summary>
    public string Resource => _resource;

    /// <summary>The slider's share of the full rate (0.05 to 1).</summary>
    public double RateFraction => _rate.Value;

    /// <summary>The slider, for the harness.</summary>
    public HSlider RateSlider => _rate;

    /// <summary>The status line, empty for none.</summary>
    public string StatusText => _status.Text;

    /// <summary>The Out button of a partner part (this part sends to it), or null.</summary>
    public Button? OutButton(string partId) => _rows.TryGetValue(partId, out var row) ? row.Out : null;

    /// <summary>The In button of a partner part (it sends to this part), or null.</summary>
    public Button? InButton(string partId) => _rows.TryGetValue(partId, out var row) ? row.In : null;

    /// <summary>The partner parts listed, in order.</summary>
    public IReadOnlyCollection<string> PartnerIds => _rows.Keys;

    /// <summary>The Stop button of a running transfer's resource, or null.</summary>
    public Button? StopButton(string resource) => _stops.TryGetValue(resource, out var button) ? button : null;

    /// <summary>Chooses the resource the list is for, as its button does; false when this part does not hold it.</summary>
    public bool Choose(string resource)
    {
        if (!_resources.Contains(resource))
            return false;
        _resource = resource;
        _shown = "";
        Refresh();
        return true;
    }

    private void ShowRate() =>
        _rateText.Text = Txt.Get("#PERI_rt_rate", (_rate.Value * ResourceTransfer.RateUnitsPerSecond).ToString("0.#", CultureInfo.InvariantCulture));

    /// <summary>Brings the window up to date with the session (amounts in place, the lists rebuilt when the parts, the rules or the running transfers changed).</summary>
    public void Refresh()
    {
        var held = _session.TransferableResourcesOf(VesselIndex, _partId);
        if (held.Count == 0)
        {
            Finished?.Invoke(this);
            return;
        }
        var choiceSignature = string.Join('|', held);
        if (choiceSignature != _choiceSignature)
        {
            _choiceSignature = choiceSignature;
            _resources.Clear();
            _resources.AddRange(held);
            if (!_resources.Contains(_resource))
                _resource = _resources.Contains(ResourceTransfer.Combined) ? ResourceTransfer.Combined : _resources[0]; // owner, 2026-11-02: LF + Ox by default
            foreach (var child in _choiceHost.GetChildren())
                child.QueueFree();
            if (_resources.Count > 1)
                _choiceHost.AddChild(UiKit.Segmented(_resources.ConvertAll(r => r == ResourceTransfer.Combined ? "LF + Ox" : r),_resources.IndexOf(_resource), index => Choose(_resources[index])));
        }
        RefreshPartners();
        RefreshActive();
        var (amount, capacity) = ResourceTransfer.Held(_session.World.Vessels[VesselIndex].Inventory!, _resource, _partId);
        _source.Text = LabelOf(_partId) + "   " + _resource + " " + Format(amount) + " / " + Format(capacity);
    }

    private static string Format(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>
    /// Plan 1409: a label for each part of the list that tells same-named parts apart: the name alone when it is the only one of its name, otherwise the name and its number
    /// ("Fuel Tank #2", counted in the craft's part order among the parts of that name the window lists, this part included).
    /// </summary>
    private void BuildLabels(IReadOnlyList<ResourceTransferPartner> partners)
    {
        _labels.Clear();
        var order = new Dictionary<string, int>(StringComparer.Ordinal);
        if (_session.World.Vessels[VesselIndex].AssemblyParts is { } parts)
        {
            for (var i = 0; i < parts.Count; i++)
                if (parts[i].PartInstanceId is { } id)
                    order[id] = i;
        }
        var all = new List<(string Id, string Title)> { (_partId, _partTitle) };
        foreach (var p in partners)
            all.Add((p.PartId, p.Title));
        foreach (var group in all.GroupBy(a => a.Title, StringComparer.Ordinal))
        {
            var members = group.OrderBy(m => order.TryGetValue(m.Id, out var o) ? o : int.MaxValue).ThenBy(m => m.Id, StringComparer.Ordinal).ToList();
            for (var i = 0; i < members.Count; i++)
                _labels[members[i].Id] = members.Count > 1 ? members[i].Title + " #" + (i + 1).ToString(CultureInfo.InvariantCulture) : members[i].Title;
        }
    }

    /// <summary>The label of a part in this window (see <see cref="BuildLabels"/>); its display name for a part the list does not hold.</summary>
    public string LabelOf(string partId) => _labels.TryGetValue(partId, out var label) ? label : _session.GetPartInfo(VesselIndex, partId)?.DisplayName ?? partId;

    private void RefreshPartners()
    {
        var partners = _session.ResourceTransferPartners(VesselIndex, _partId, _resource);
        BuildLabels(partners);
        var signature = new StringBuilder(_resource).Append('#');
        foreach (var p in partners)
            signature.Append(p.PartId).Append(':').Append(p.Refusal).Append(':').Append(LabelOf(p.PartId)).Append('|');
        if (signature.ToString() != _shown)
        {
            _shown = signature.ToString();
            _hoverFrom = _hoverTo = null; // a rebuilt row sends no mouse-exit
            foreach (var child in _partners.GetChildren())
                child.QueueFree();
            _rows.Clear();
            if (partners.Count == 0)
            {
                var none = UiKit.Text("No other part holds " + _resource + ".", UiTheme.FontBody, UiTheme.TextDim);
                none.Name = "None";
                _partners.AddChild(none);
            }
            foreach (var partner in partners)
                AddPartnerRow(partner);
        }
        foreach (var partner in partners)
        {
            if (_rows.TryGetValue(partner.PartId, out var row))
                row.Amount.Text = LabelOf(partner.PartId) + "   " + Format(partner.Amount) + " / " + Format(partner.Capacity);
        }
    }

    private void AddPartnerRow(ResourceTransferPartner partner)
    {
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Row_" + partner.PartId };
        box.AddThemeConstantOverride("separation", UiTheme.PxI(2f));
        var label = LabelOf(partner.PartId);
        var amount = UiKit.Text(label, UiTheme.FontBody, UiTheme.Text);
        amount.ClipText = true;
        amount.MouseFilter = MouseFilterEnum.Pass;
        var hoverId = partner.PartId;
        amount.MouseEntered += () => SetHover(_partId, hoverId, true);
        amount.MouseExited += () => SetHover(null, null, false);
        box.AddChild(amount);
        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        buttons.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var partnerId = partner.PartId;
        var send = UiKit.ActionButton(Txt.Get("#PERI_rt_out"), partner.Refusal ?? Txt.Get("#PERI_rt_out_tip", _resource, label));
        send.Name = "Out_" + partner.PartId;
        send.Disabled = partner.Refusal is not null;
        send.ToggleMode = true; // plan 1668: lit while its transfer runs; pressed again it stops it, as in the original
        send.Pressed += () => Start(_partId, partnerId);
        send.MouseEntered += () => SetHover(_partId, partnerId, true);
        send.MouseExited += () => SetHover(null, null, false);
        var receive = UiKit.ActionButton(Txt.Get("#PERI_rt_in"), partner.Refusal ?? Txt.Get("#PERI_rt_in_tip", _resource, label));
        receive.Name = "In_" + partner.PartId;
        receive.Disabled = partner.Refusal is not null;
        receive.ToggleMode = true;
        receive.Pressed += () => Start(partnerId, _partId);
        receive.MouseEntered += () => SetHover(partnerId, _partId, true);
        receive.MouseExited += () => SetHover(null, null, false);
        buttons.AddChild(send);
        buttons.AddChild(receive);
        box.AddChild(buttons);
        if (partner.Refusal is { } why)
        {
            var note = UiKit.Text(why, UiTheme.FontCaption, UiTheme.TextDim);
            note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            note.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 60f), 0);
            box.AddChild(note);
        }
        _partners.AddChild(box);
        _rows[partner.PartId] = (send, receive, amount);
    }

    /// <summary>Starts a transfer of the shown resource between two parts at the slider's rate (what Out and In press). A refusal is shown in the status line.</summary>
    public void Start(string fromPartId, string toPartId)
    {
        // Plan 1668: the button of the transfer already running (lit) stops it instead, as in the original game.
        foreach (var t in _session.ActiveResourceTransfers)
        {
            if (t.Resource == _resource && t.FromPartId == fromPartId && t.ToPartId == toPartId)
            {
                _session.StopResourceTransfer(_resource);
                _status.Text = "";
                RefreshActive();
                return;
            }
        }
        _status.Text = _session.StartResourceTransfer(VesselIndex, _resource, fromPartId, toPartId, _rate.Value) ?? "";
        RefreshActive();
    }

    /// <summary>Plan 1409: marks the pair a hovered row or button stands for (source orange, target green), or clears them.</summary>
    private void SetHover(string? from, string? to, bool on)
    {
        _hoverFrom = on ? from : null;
        _hoverTo = on ? to : null;
        UpdateMarks();
    }

    /// <summary>
    /// Plan 1409: the parts the transfer takes from and gives to, as the window shows them now: the running transfers, or the pair under the cursor while none involve it.
    /// A running transfer's marks win over the hover, so the player can tell the two apart.
    /// </summary>
    public IReadOnlyDictionary<string, PartHeatNodes.TransferMark> Marks => _marks;

    /// <summary>Raised when <see cref="Marks"/> changed (the head draws them on the craft).</summary>
    public event Action<ResourceTransferWindow>? MarksChanged;

    private void UpdateMarks()
    {
        var marks = new Dictionary<string, PartHeatNodes.TransferMark>(StringComparer.Ordinal);
        if (_hoverFrom is not null)
            marks[_hoverFrom] = PartHeatNodes.TransferMark.From;
        if (_hoverTo is not null)
            marks[_hoverTo] = PartHeatNodes.TransferMark.To;
        foreach (var t in _session.ActiveResourceTransfers)
        {
            marks[t.FromPartId] = PartHeatNodes.TransferMark.From;
            marks[t.ToPartId] = PartHeatNodes.TransferMark.To;
        }
        var signature = string.Join('|', marks.OrderBy(m => m.Key, StringComparer.Ordinal).Select(m => m.Key + ":" + (int)m.Value));
        if (signature == _marksSignature)
            return;
        _marksSignature = signature;
        _marks = marks;
        MarksChanged?.Invoke(this);
    }

    public override void _ExitTree()
    {
        _marks = new Dictionary<string, PartHeatNodes.TransferMark>();
        _marksSignature = "";
        MarksChanged?.Invoke(this);
    }

    /// <summary>Plan 1668: lights the Out or In button of the running transfer of the shown resource, and only that one.</summary>
    private void LightRunning()
    {
        foreach (var (partner, row) in _rows)
        {
            bool outLit = false, inLit = false;
            foreach (var t in _session.ActiveResourceTransfers)
            {
                if (t.Resource != _resource)
                    continue;
                outLit |= t.FromPartId == _partId && t.ToPartId == partner;
                inLit |= t.FromPartId == partner && t.ToPartId == _partId;
            }
            if (row.Out.ButtonPressed != outLit)
                row.Out.SetPressedNoSignal(outLit);
            if (row.In.ButtonPressed != inLit)
                row.In.SetPressedNoSignal(inLit);
        }
    }

    private void RefreshActive()
    {
        UpdateMarks();
        LightRunning();
        var running = _session.ActiveResourceTransfers;
        var signature = new StringBuilder();
        foreach (var t in running)
            signature.Append(t.Resource).Append(':').Append(t.FromPartId).Append('>').Append(t.ToPartId).Append('|');
        if (signature.ToString() == _shownActive)
            return;
        _shownActive = signature.ToString();
        foreach (var child in _active.GetChildren())
            child.QueueFree();
        _stops.Clear();
        foreach (var transfer in running)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Running_" + transfer.Resource };
            row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
            var from = LabelOf(transfer.FromPartId);
            var to = LabelOf(transfer.ToPartId);
            var label = UiKit.Text(transfer.Resource + ": " + from + " to " + to, UiTheme.FontCaption, UiTheme.TextDim);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.ClipText = true;
            var stop = UiKit.CompactActionButton(Txt.Get("#PERI_rt_stop"), Txt.Get("#PERI_rt_stop_tip"));
            var resource = transfer.Resource;
            stop.Pressed += () =>
            {
                _session.StopResourceTransfer(resource);
                RefreshActive();
            };
            row.AddChild(label);
            row.AddChild(stop);
            _active.AddChild(row);
            _stops[transfer.Resource] = stop;
        }
    }
}
