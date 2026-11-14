// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The Transfer tool's panel (plan 286), the Godot counterpart of the Unity head's Transfer tool, a Hohmann transfer planner: the sibling bodies the vessel can transfer to
/// (the session's <c>GetEligibleHohmannTargets</c>), one chosen, and "plan transfer" (<c>TryPlanHohmannTo</c>, which adds the departure node to the manoeuvre plan). The result and
/// the note are the shared <see cref="TransferToolModel"/>; a refusal shows for two seconds.
/// </summary>
public sealed partial class TransferPanel : DraggablePanel
{
    /// <summary>How long a refusal stays, seconds.</summary>
    public const double StatusSeconds = 2.0;

    private readonly DemoFreePlaySession _session;
    private readonly VBoxContainer _targets;
    private readonly Label _empty;
    private readonly Label _result;
    private readonly Label _status;
    private readonly Dictionary<int, Button> _buttons = new();
    private int _selected = -1;
    private int _shownCount = -1;
    private double _statusLeft;

    private readonly Label _targetNote;
    private bool _useTarget;
    private TransferTargetStatus? _shownStatus;

    /// <summary>The "Target" row (plan 870): plans to whatever is targeted.</summary>
    public Button TargetRowButton { get; }

    /// <summary>The line under the Target row: what is targeted, or why it cannot be planned to.</summary>
    public string TargetNoteText => _targetNote.Text;

    /// <summary>True when the Target row is the chosen destination.</summary>
    public bool TargetRowSelected => _useTarget;

    /// <summary>The "plan transfer" button.</summary>
    public Button PlanButton { get; }

    public TransferPanel(DemoFreePlaySession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Stop;
        WindowKey = "transfer"; // plan 363: movable, the place kept per game
        Visible = false;
        Name = "TransferPanel";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ResourcesPanelWidth), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(UiKit.Text("TRANSFER", UiTheme.FontHeading, UiTheme.Text));
        column.AddChild(UiKit.Text(TransferToolModel.SelectPrompt, UiTheme.FontCaption, UiTheme.TextDim));
        // Plan 870: the first row plans to whatever is targeted (a body or a vessel); greyed out with the reason when it cannot.
        TargetRowButton = UiKit.ActionButton(TransferToolModel.TargetRowLabel, Txt.Get("#PERI_tp_plan_to_target_tip"));
        TargetRowButton.Name = "TargetRow";
        TargetRowButton.ToggleMode = true;
        TargetRowButton.Pressed += SelectTargetRow;
        column.AddChild(TargetRowButton);
        _targetNote = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _targetNote.Name = "TargetNote";
        column.AddChild(_targetNote);
        _targets = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Targets" };
        column.AddChild(_targets);
        _empty = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _empty.Name = "Empty";
        column.AddChild(_empty);
        // Plan 1191: one option, the first window (default) or the in-plane one. Changing it replans the transfer that is planned, so the panel shows the chosen plan only.
        InPlaneCheck = new CheckBox { Text = TransferToolModel.InPlaneOptionLabel, ButtonPressed = session.TransferWaitsForInPlaneWindow, Name = "InPlaneWindow", FocusMode = FocusModeEnum.None, TooltipText = TransferToolModel.InPlaneOptionHint };
        InPlaneCheck.Toggled += InPlaneToggled;
        column.AddChild(InPlaneCheck);
        // Plan 1581: for a planet target the default is the cheapest transfer at the next window and this option asks for the earliest burn that costs about as much; "in-plane" is not offered there
        // (the cheapest search trades the plane change against the wait already). Moons keep "in-plane".
        AsapCheck = new CheckBox { Text = TransferToolModel.AsapOptionLabel, ButtonPressed = session.TransferAsap, Name = "AsapWindow", FocusMode = FocusModeEnum.None, TooltipText = TransferToolModel.AsapOptionHint, Visible = false };
        AsapCheck.Toggled += AsapToggled;
        column.AddChild(AsapCheck);
        // Plan 1658: shown only while the coasting path already nears the body before any window; on (the default) plans a correction burn, off the fresh transfer above.
        CorrectCheck = new CheckBox { Text = TransferToolModel.CorrectionOptionLabel, ButtonPressed = session.TransferPrefersCorrection, Name = "CorrectPath", FocusMode = FocusModeEnum.None, TooltipText = TransferToolModel.CorrectionOptionHint, Visible = false };
        CorrectCheck.Toggled += CorrectToggled;
        column.AddChild(CorrectCheck);
        _offerNote = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _offerNote.Name = "CorrectionOffer";
        _offerNote.Visible = false;
        column.AddChild(_offerNote);
        PlanButton = UiKit.ActionButton(Txt.Get("#PERI_tp_plan"), Txt.Get("#PERI_tp_plan_tip"));
        PlanButton.Name = "PlanTransferBtn";
        PlanButton.Pressed += Plan;
        column.AddChild(PlanButton);
        _result = UiKit.Text("", UiTheme.FontCaption, UiTheme.Text);
        _result.Name = "Result";
        _result.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _result.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ResourcesPanelWidth - 40f), 0);
        column.AddChild(_result);
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.Warning);
        _status.Name = "Status";
        column.AddChild(_status);
        AddChild(column);
    }

    /// <summary>The planned transfer's text as drawn (empty before a plan).</summary>
    public string ResultText => _result.Text;

    /// <summary>The refusal line as drawn.</summary>
    public string StatusText => _status.Text;

    /// <summary>The empty-list message as drawn.</summary>
    public string EmptyText => _empty.Text;

    /// <summary>The ids of the targets listed, in order.</summary>
    public IEnumerable<int> TargetIds => _buttons.Keys;

    /// <summary>The button of a target body, or null.</summary>
    public Button? TargetButtonFor(int bodyId) => _buttons.TryGetValue(bodyId, out var button) ? button : null;

    /// <summary>The chosen body id, or -1.</summary>
    public int SelectedTarget => _selected;

    /// <summary>Redraws from the session and ages the refusal by <paramref name="deltaSeconds"/>.</summary>
    public void Refresh(double deltaSeconds)
    {
        if (_statusLeft > 0)
        {
            _statusLeft -= deltaSeconds;
            if (_statusLeft <= 0)
                _status.Text = "";
        }
        var status = _session.GetTransferTargetStatus();
        // Plan 1190: a write to a control notifies it (and its tree), so only a change is written.
        if (status != _shownStatus)
        {
            _shownStatus = status;
            TargetRowButton.Disabled = status.Refusal is not null;
            TargetRowButton.TooltipText = status.Refusal ?? Txt.Get("#PERI_tp_plan_to_x_tip", status.Name ?? "");
            _targetNote.Text = status.Refusal ?? status.Name ?? "";
        }
        if (status.Refusal is not null)
            _useTarget = false;
        if (TargetRowButton.ButtonPressed != _useTarget)
            TargetRowButton.SetPressedNoSignal(_useTarget);
        // Plan 1581: the option that fits the chosen target (a planet: ASAP; otherwise: in-plane).
        // Plan 1584: whichever way the body was chosen (list or Target row), and wherever the craft orbits.
        var planBody = _session.TransferPlanBodyId(_useTarget, _selected);
        var (showAsap, showInPlane) = TransferToolModel.VisibleOptions(planBody.HasValue, planBody.HasValue && _session.IsInterplanetaryTarget(planBody.Value));
        if (AsapCheck.Visible != showAsap)
            AsapCheck.Visible = showAsap;
        if (InPlaneCheck.Visible != showInPlane)
            InPlaneCheck.Visible = showInPlane;
        // Plan 1658: the near-miss check is the session's, kept for half a second per body, so asking every frame costs nothing.
        var offer = _session.TransferCorrectionOfferFor(planBody);
        var showCorrect = offer is not null;
        if (CorrectCheck.Visible != showCorrect)
        {
            CorrectCheck.Visible = showCorrect;
            _offerNote.Visible = showCorrect;
            CallDeferred(Control.MethodName.ResetSize);
        }
        var offerText = offer is { } o ? TransferToolModel.CorrectionOfferLine(o.DistanceMetres, o.ApproachUt - _session.UniversalTime) : "";
        if (_offerNote.Text != offerText)
            _offerNote.Text = offerText;
        var targets = _session.GetEligibleHohmannTargets();
        var emptyText = targets.Count > 0 ? "" : TransferToolModel.NoTargets;
        if (_empty.Text != emptyText)
            _empty.Text = emptyText;
        // Plan 416: the planner starts from the target: a body targeted elsewhere (the map, the tracking station) is the one chosen here.
        if (_session.SuggestedTransferTarget() is int suggested && suggested != _selected)
            SelectQuietly(suggested);
        if (targets.Count == _shownCount)
            return;
        _shownCount = targets.Count;
        foreach (var child in _targets.GetChildren())
        {
            _targets.RemoveChild(child);
            child.QueueFree();
        }
        _buttons.Clear();
        foreach (var body in targets)
        {
            var id = body.Id;
            var button = UiKit.ActionButton(DemoFreePlaySession.DebugBodyName(body), Txt.Get("#PERI_tp_plan_to_body_tip"));
            button.Name = "Target_" + id;
            button.ToggleMode = true;
            button.ButtonPressed = id == _selected;
            button.Pressed += () => Select(id);
            _targets.AddChild(button);
            _buttons[id] = button;
        }
        CallDeferred(Control.MethodName.ResetSize);
    }

    /// <summary>The "wait for an in-plane window" option (plan 1191).</summary>
    public CheckBox InPlaneCheck { get; }

    /// <summary>The "ASAP" option for planet targets (plan 1581).</summary>
    public CheckBox AsapCheck { get; }

    /// <summary>The "correct the current path" option (plan 1658), visible while the path nears the body.</summary>
    public CheckBox CorrectCheck { get; }

    /// <summary>The near-miss line under it as drawn.</summary>
    public string CorrectionOfferText => _offerNote.Text;

    private readonly Label _offerNote;

    private void CorrectToggled(bool on)
    {
        _session.TransferPrefersCorrection = on;
        if (_session.PlannedTransferDepartureUt is not null && _session.ClearPlannedTransfer())
            Plan();
    }

    private void AsapToggled(bool on)
    {
        _session.TransferAsap = on;
        if (_session.PlannedTransferDepartureUt is not null && _session.ClearPlannedTransfer())
            Plan();
    }

    private void InPlaneToggled(bool on)
    {
        _session.TransferWaitsForInPlaneWindow = on;
        // A transfer already planned is swapped for the other option's plan (the old departure node goes), so only one is ever shown.
        if (_session.PlannedTransferDepartureUt is not null && _session.ClearPlannedTransfer())
            Plan();
    }

    private void SelectTargetRow()
    {
        _useTarget = _session.GetTransferTargetStatus().Refusal is null;
        TargetRowButton.SetPressedNoSignal(_useTarget);
    }

    private void Select(int bodyId)
    {
        _useTarget = false;
        TargetRowButton.SetPressedNoSignal(false);
        SelectQuietly(bodyId);
        // Plan 416: choosing a body here targets it, so the map marks it and shows the closest approach of the planned path to it.
        _session.SetTargetBody(bodyId);
    }

    private void SelectQuietly(int bodyId)
    {
        _selected = bodyId;
        foreach (var (id, button) in _buttons)
            button.SetPressedNoSignal(id == bodyId);
    }

    private void Plan()
    {
        if (!_useTarget && _selected < 0)
        {
            Say(TransferToolModel.SelectFirst);
            return;
        }
        string? reason;
        double wait, deltaV;
        var planned = _useTarget
            ? _session.TryPlanToTarget(out reason, out wait, out deltaV)
            : _session.TryPlanTransferOrCorrection(_selected, out reason, out wait, out deltaV);
        if (planned)
        {
            var name = _useTarget ? _session.TargetName ?? "target" : NameOf(_selected);
            var text = _session.LastPlanWasCorrection ? TransferToolModel.CorrectionResult(name, wait, deltaV) : TransferToolModel.Result(name, wait, deltaV);
            if (_session.LastHohmannPlan is { } plan)
            {
                var closest = plan.TargetBodyId < 0 ? "" : TransferToolModel.ClosestApproachLine(plan.PredictedClosestApproachMetres, RadiusOf(plan.TargetBodyId));
                if (closest.Length > 0)
                    text += System.Environment.NewLine + closest;
                var warning = TransferToolModel.PlaneWarning(plan.RelativeInclinationRadians);
                if (warning.Length > 0)
                    text += System.Environment.NewLine + warning;
            }
            _result.Text = text;
        }
        else
            Say(reason ?? "transfer failed");
    }

    /// <summary>The body name from the install data (what the map labels use), not its id.</summary>
    private string NameOf(int bodyId)
    {
        foreach (var body in _session.World.Bodies)
        {
            if (body.Id == bodyId)
                return DemoFreePlaySession.DebugBodyName(body);
        }
        return "body " + bodyId;
    }

    private double RadiusOf(int bodyId)
    {
        foreach (var body in _session.World.Bodies)
        {
            if (body.Id == bodyId)
                return body.EquatorialRadius ?? 0.0;
        }
        return 0.0;
    }

    private void Say(string message)
    {
        _status.Text = message;
        _statusLeft = StatusSeconds;
    }
}
