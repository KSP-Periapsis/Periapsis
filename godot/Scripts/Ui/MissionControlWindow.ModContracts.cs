// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 1644, plan 2071, plan 2077: the contracts the loaded mods offer (a contract pack's) are rows of our own lists, drawn as our rows are: on the Available
/// tab each offer, on the Active tab each accepted one, on the Archived tab each finished one (completed, failed, cancelled or declined), after our own rows.
/// Selecting one shows it in the detail pane (its rewards, and its parameters and their states once accepted), and the Accept and Decline buttons on the
/// right act on an offer (the provider's <see cref="IExternalModuleProvider.AcceptContract"/> and <see cref="IExternalModuleProvider.DeclineContract"/>).
/// Nothing is listed with no provider loaded, or while a type filter is set (the filter names our own types).
/// </summary>
public sealed partial class MissionControlWindow
{
    /// <summary>
    /// One mod contract as its row and its detail show it: its state (<c>Offered</c>, <c>Active</c>, or a finished state: <c>Completed</c>, <c>Failed</c>,
    /// <c>Cancelled</c>, <c>Declined</c>), its readable category and agent, its parameters and its rewards.
    /// </summary>
    private sealed record ModListRow(string Id, string Title, int Stars, string Type, string Agent, string State, IReadOnlyList<ExternalContractParameter> Parameters,
        ExternalContractRewards Rewards);

    private IReadOnlyList<ModListRow> _modShown = Array.Empty<ModListRow>();
    private readonly List<string> _modRowTexts = new();
    private readonly Dictionary<string, Button> _modRowButtons = new();
    private string? _selectedMod;

    /// <summary>The mod contract rows as drawn (the title of each), for the harness.</summary>
    public IReadOnlyList<string> ModRowTexts => _modRowTexts;

    /// <summary>The row button of a mod contract by its id, for the harness.</summary>
    public Button? ModRowButton(string id) => _modRowButtons.TryGetValue(id, out var b) ? b : null;

    /// <summary>The id of the mod contract the detail pane shows, or null (for the harness).</summary>
    public string? SelectedModId => _selectedMod;

    /// <summary>Selects a mod contract's row (the detail pane and the Accept and Decline buttons then act on it).</summary>
    public void SelectMod(string id)
    {
        _selectedMod = id;
        _selected = -1;
        Refresh(true);
    }

    /// <summary>The mod contracts of the tab the window shows now, read from the provider; none while a type filter is set.</summary>
    private IReadOnlyList<ModListRow> ModRowsNow()
    {
        var provider = ExternalModules.Provider;
        if (provider is null || _model.TypeFilter is not null)
            return Array.Empty<ModListRow>();
        try
        {
            if (_model.Tab == MissionControlTab.Available)
                return provider.OfferedContracts().Where(o => o.Id.Length > 0)
                    .Select(o => new ModListRow(o.Id, o.Title, StarsOf(o.Prestige), o.Type, o.Agent ?? "", "Offered", Array.Empty<ExternalContractParameter>(), o.Rewards))
                    .ToList();
            if (_model.Tab == MissionControlTab.Active)
                return provider.ActiveContracts().Where(a => a.Id.Length > 0).Select(RowOf).ToList();
            if (_model.Tab == MissionControlTab.Archive)
                return provider.FinishedContracts().Where(a => a.Id.Length > 0).Select(RowOf).ToList();
        }
        catch (Exception e)
        {
            GD.PushWarning("[modhost-native] mission control: " + e.Message);
        }
        return Array.Empty<ModListRow>();
    }

    private static int StarsOf(int prestige) => Math.Clamp(prestige + 1, 1, ContractPrestigeRules.MaxStars);

    private static ModListRow RowOf(ExternalActiveContract a) =>
        new(a.Id, a.Title, StarsOf(a.Prestige), a.Type, a.Agent, a.State, a.Parameters, a.Rewards);

    /// <summary>A text that changes when the rows drawn from the mods change (the lists are rebuilt when it does).</summary>
    private static string ModSignature(IReadOnlyList<ModListRow> rows) =>
        string.Join(",", rows.Select(r => r.Id + "|" + r.Title + "|" + r.Stars + "|" + r.State + "|" + string.Join("", r.Parameters.Select(p => p.Title + p.State + p.Depth))));

    /// <summary>The mod rows, after our own, in the list (called when the list is rebuilt).</summary>
    private void AddModRows()
    {
        _modRowButtons.Clear();
        _modRowTexts.Clear();
        foreach (var mod in _modShown)
        {
            var done = mod.Parameters.Count(p => p.State == "Complete");
            var chip = mod.State switch
            {
                "Offered" => mod.Agent,
                "Active" => done + "/" + mod.Parameters.Count,
                _ => StateWord(mod.State),
            };
            var prefix = mod.Type.Length > 0 && mod.Type != mod.Agent ? mod.Type + "  -  " : ""; // the chip already names the agent
            var (button, _) = MakeRow("ModRow_" + mod.Id, mod.Title, mod.Stars, prefix, chip, mod.Agent, null);
            var id = mod.Id;
            button.Pressed += () => SelectMod(id);
            _list.AddChild(button);
            _modRowButtons[id] = button;
            _modRowTexts.Add(mod.Title);
        }
    }

    /// <summary>A finished contract's state in the install's words (Completed, Failed, Cancelled, Declined), or the state's own name when it is none of those.</summary>
    private string StateWord(string state) =>
        Enum.TryParse<ContractState>(state, out var s) ? _model.StateWord(s) : state;

    /// <summary>The detail pane of a selected mod contract: its title, stars, issuer and category, its rewards, and (once it is not an offer) its parameters and their states.</summary>
    private void BuildModDetail(ModListRow mod, bool force)
    {
        var signature = "mod|" + mod.Id + "|" + ModSignature(new[] { mod });
        if (!force && signature == _detailSignature)
            return;
        _detailSignature = signature;
        Clear(_detail);
        Clear(_rewards);
        _detailLines.Clear();
        _rewardLines.Clear();
        _waypointButtons.Clear();
        _viewInStation.Visible = false;
        _detailLogo = false;
        DetailStars = mod.Stars;
        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Header" };
        var titles = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titles.AddThemeConstantOverride("separation", 0);
        Line(titles, mod.Title, UiTheme.FontHeading, UiTheme.Text, "Title");
        var subline = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        subline.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        subline.AddChild(UiKit.Stars(mod.Stars, ContractPrestigeRules.MaxStars, UiTheme.FontBody));
        var categoryLine = string.Join("  -  ", new[] { mod.Agent, mod.Type }.Where(s => s.Length > 0).Distinct());
        var agent = UiKit.Text(categoryLine, UiTheme.FontCaption, UiTheme.TextDim);
        agent.Name = "Agent";
        agent.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        agent.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        subline.AddChild(agent);
        titles.AddChild(subline);
        _detailLines.Add(agent.Text);
        header.AddChild(titles);
        _detail.AddChild(header);
        _detail.AddChild(UiKit.HorizontalDivider());
        if (mod.State != "Offered")
        {
            if (mod.State == "Active")
                Line(_detail, _session.ContractTexts.Render(ContractTextKeys.Objectives), UiTheme.FontCaption, UiTheme.TextDim, null);
            foreach (var p in mod.Parameters)
            {
                var done = p.State == "Complete";
                var color = done ? UiTheme.Good : p.State == "Failed" ? UiTheme.TextDim : UiTheme.Text;
                Line(_detail, new string(' ', 4 * (p.Depth + 1)) + (done ? "[x]  " : "[ ]  ") + p.Title, UiTheme.FontBody, color, "Parameter");
            }
        }
        AddRewardRows(ModRewardRows(mod.Rewards));
        var offer = mod.State == "Offered";
        _accept.Visible = _decline.Visible = offer;
        _cancel.Visible = false;
        _accept.Disabled = false;
        _accept.TooltipText = Txt.Get("#PERI_mc_take_the_contract_on");
        _acceptNote.Text = _declineNote.Text = _cancelNote.Text = "";
        _accept.Text = _session.ContractTexts.Render(ContractTextKeys.AcceptButton);
        _decline.Text = _session.ContractTexts.Render(ContractTextKeys.DeclineButton);
        _cancel.Text = _session.ContractTexts.Render(ContractTextKeys.CancelButton);
    }

    /// <summary>
    /// Plan 2077: a mod contract's reward groups as our own contracts show them: the advance (only when it pays), the completion, and the failure penalty.
    /// (The stand-in keeps no separate decline penalty, so a mod offer shows no decline group.)
    /// </summary>
    private IReadOnlyList<MissionControlRewardRow> ModRewardRows(ExternalContractRewards r)
    {
        var texts = _session.ContractTexts;
        var rows = new List<MissionControlRewardRow>();
        if (r.AdvanceFunds > 0)
            rows.Add(MissionControlModel.ModRewardRow(texts.Render(ContractTextKeys.RewardAdvance), r.AdvanceFunds, 0, 0));
        rows.Add(MissionControlModel.ModRewardRow(texts.Render(ContractTextKeys.RewardCompletion), r.CompletionFunds, r.CompletionScience, r.CompletionReputation));
        rows.Add(MissionControlModel.ModRewardRow(texts.Render(ContractTextKeys.RewardFailure), r.FailureFunds, 0, r.FailureReputation));
        return rows;
    }

    /// <summary>
    /// The reward groups of a contract's detail (advance, completion, failure ...): a label, then its funds, science and reputation lines. Our contracts and
    /// the mods' contracts are drawn by this one method.
    /// </summary>
    private void AddRewardRows(IReadOnlyList<MissionControlRewardRow> rewards)
    {
        for (var g = 0; g < rewards.Count; g++)
        {
            var r = rewards[g];
            var parts = new List<string>();
            if (r.Funds != "-")
                parts.Add(Txt.Get("#PERI_mc_x_funds", r.Funds));
            if (r.Science != "-")
                parts.Add(Txt.Get("#PERI_mc_x_science", r.Science));
            if (r.Reputation != "-")
                parts.Add(Txt.Get("#PERI_mc_x_reputation", r.Reputation));
            if (g > 0)
                _rewards.AddChild(UiKit.HorizontalDivider()); // plan 636: a line between the groups (advance, completion, failure ...)
            Line(_rewards, r.Label, UiTheme.FontCaption, UiTheme.TextDim, "RewardLabel", track: false);
            // Plan 427: a gain in the gain colour, a loss in the loss colour, one line per currency (the same colours as the career bar's changes).
            if (parts.Count == 0)
                Line(_rewards, Txt.Get("#PERI_mc_nothing"), UiTheme.FontBody, UiTheme.Text, "RewardValue", track: false);
            for (var i = 0; i < parts.Count; i++)
            {
                if (i > 0)
                    _rewards.AddChild(UiKit.HorizontalDivider()); // plan 636: and between funds, science and reputation
                Line(_rewards, parts[i], UiTheme.FontBody, parts[i].StartsWith('-') ? UiTheme.Loss : UiTheme.Gain, "RewardValue", track: false);
            }
            _rewardLines.Add(r.Label + ": " + (parts.Count == 0 ? Txt.Get("#PERI_mc_nothing") : string.Join(", ", parts)));
        }
    }

    /// <summary>The Accept button: the selected mod contract's, else our own selected contract's.</summary>
    private void AcceptSelected()
    {
        if (_selectedMod is { } id)
            ActOnMod(() => AcceptModContract(id) ? _session.ContractTexts.Render(ContractTextKeys.AcceptedToast) : "");
        else
            Act(() => _model.Accept(_selected));
    }

    /// <summary>The Decline button: the selected mod contract's, else our own selected contract's.</summary>
    private void DeclineSelected()
    {
        if (_selectedMod is { } id)
            ActOnMod(() => DeclineModContract(id) ? Txt.Get("#PERI_mcm_declined") : "");
        else
            Act(() => _model.Decline(_selected));
    }

    /// <summary>Runs a mod contract's action, shows its result and redraws (the contract has moved to another list or stays where it is).</summary>
    private void ActOnMod(Func<string> action)
    {
        _status.Text = action();
        _detailSignature = "";
        Refresh(true);
    }

    /// <summary>Accepts an offered mod contract (its row is selected, or the harness presses Accept): it becomes active.</summary>
    public bool AcceptModContract(string id)
    {
        var ok = false;
        try
        {
            ok = ExternalModules.Provider?.AcceptContract(id) ?? false;
        }
        catch (Exception e)
        {
            GD.PushWarning("[modhost-native] accept: " + e.Message);
        }
        return ok;
    }

    /// <summary>Turns down an offered mod contract (plan 2071): its offer leaves the list, and it is listed as declined on the Archived tab (plan 2077).</summary>
    public bool DeclineModContract(string id)
    {
        var ok = false;
        try
        {
            ok = ExternalModules.Provider?.DeclineContract(id) ?? false;
        }
        catch (Exception e)
        {
            GD.PushWarning("[modhost-native] decline: " + e.Message);
        }
        return ok;
    }
}
