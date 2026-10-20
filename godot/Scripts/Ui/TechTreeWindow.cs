// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The research building's screen (plan 407, career step 07): the tech tree as a node graph (<see cref="TechTreeCanvas"/>) beside a panel with the selected technology: its description, what it needs, the
/// parts it unlocks (each with a picture, mass and cost), and a Research button that spends science points. The science balance is in the headline; the archive of what has been collected is one button
/// away (plan 406). A movable window (<see cref="DraggablePanel"/>, key <c>tech-tree</c>) sized to the screen. It decides nothing: the model, the rules and the words are the session's
/// (<see cref="DemoFreePlaySession.BuildTechTree"/>, <see cref="DemoFreePlaySession.ResearchNode"/>).
/// </summary>
public sealed partial class TechTreeWindow : DraggablePanel
{
    /// <summary>Unscaled width of the side panel. [H] our choice.</summary>
    public const float SideWidth = 330f;

    private readonly DemoFreePlaySession _session;
    private readonly PartPreviewRenderer? _previews;
    private readonly TechTreeCanvas _canvas;
    private readonly Label _header;
    private readonly Label _title;
    private readonly Label _status;
    private readonly Label _description;
    private readonly Label _rule;
    private readonly Label _parents;
    private readonly Label _feedback;
    private readonly Button _research;
    private readonly Label _partsHeading;
    private readonly VBoxContainer _parts;
    private readonly Dictionary<string, TextureRect> _pictures = new(StringComparer.Ordinal);
    private readonly Control _side;
    private readonly List<string> _partRows = new();
    private string? _selected;
    private readonly LineEdit _search;
    private readonly Label _searchCount;
    private IReadOnlyDictionary<string, string>? _searchIndex;
    private IReadOnlyList<string> _found = Array.Empty<string>();
    private int _foundAt = -1;

    public TechTreeWindow(DemoFreePlaySession session, TechIcons? icons, PartPreviewRenderer? previews, Action? openArchive)
    {
        _session = session;
        _previews = previews;
        WindowKey = "tech-tree";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Name = "TechTreeWindow";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle(active: true));

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        var bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
        bar.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var heading = UiKit.Text("RESEARCH AND DEVELOPMENT", UiTheme.FontHeading, UiTheme.Text);
        heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bar.AddChild(heading);
        // Plan 412: find a technology or a part by name; the matches light up, the rest dim, and Enter steps through them.
        _search = new LineEdit { PlaceholderText = "Search technologies and parts", ClearButtonEnabled = true, Name = "Search", CustomMinimumSize = new Vector2(UiTheme.Px(260), 0), TooltipText = "Find a technology or a part; Enter jumps to the next match" };
        _search.TextChanged += OnSearchChanged;
        _search.TextSubmitted += _ => StepSearch();
        bar.AddChild(_search);
        _searchCount = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _searchCount.Name = "SearchCount";
        bar.AddChild(_searchCount);
        var fit = new Button { Text = "Fit", TooltipText = "Show the whole tree", FocusMode = FocusModeEnum.None, Name = "Fit" };
        fit.Pressed += () => _canvas!.FitAll(smooth: true);
        bar.AddChild(fit);
        var archive = new Button { Text = "Archive", TooltipText = "What has been collected and what is left to collect", FocusMode = FocusModeEnum.None, Name = "Archive" };
        archive.Pressed += () => openArchive?.Invoke();
        archive.Visible = openArchive is not null;
        bar.AddChild(archive);
        var close = new Button { Text = "X", TooltipText = "Close", FocusMode = FocusModeEnum.None, Name = "Close", CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TitleButtonWidth), UiTheme.Px(UiTheme.WarpButtonHeight)) };
        close.Pressed += () => Visible = false;
        bar.AddChild(close);
        Handle = bar;
        column.AddChild(bar);

        _header = UiKit.Text("", UiTheme.FontBody, UiTheme.TextDim);
        _header.Name = "Header";
        column.AddChild(_header);

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _canvas = new TechTreeCanvas(icons);
        _canvas.NodeClicked += id => Select(id);
        row.AddChild(_canvas);

        var side = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        side.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        var sideWidth = UiTheme.Px(SideWidth) - 2f * UiTheme.Px(UiTheme.PanelPadding);
        _title = Wrapped("Title", UiTheme.FontHeading, UiTheme.Text, sideWidth);
        _status = Wrapped("Status", UiTheme.FontBody, UiTheme.Accent, sideWidth);
        _description = Wrapped("Description", UiTheme.FontCaption, UiTheme.TextDim, sideWidth);
        _rule = Wrapped("Rule", UiTheme.FontCaption, UiTheme.TextDim, sideWidth);
        _parents = Wrapped("Parents", UiTheme.FontCaption, UiTheme.Text, sideWidth);
        _research = UiKit.ActionButton("Research");
        _research.Name = "Research";
        _research.Pressed += () => ResearchSelected();
        _feedback = Wrapped("Feedback", UiTheme.FontCaption, UiTheme.Warning, sideWidth);
        _partsHeading = UiKit.Section("Parts");
        _partsHeading.Name = "PartsHeading";
        _parts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Parts", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _parts.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        foreach (var c in new Control[] { _title, _status, _description, _rule, _parents, _research, _feedback, UiKit.HorizontalDivider(), _partsHeading, _parts })
            side.AddChild(c);
        var scroll = UiKit.Scroll(side);
        scroll.CustomMinimumSize = new Vector2(UiTheme.Px(SideWidth), 0);
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        _side = scroll;
        row.AddChild(scroll);
        column.AddChild(row);
        AddChild(column);

        if (previews is not null)
            previews.Ready += OnPreviewReady;
        // What is researched or in hand can change while the window is open (a cheat, a transmission, the Research button itself): follow it.
        if (session.RealScienceLedger is { } ledger)
            ledger.Changed += OnStateChanged;
        session.Tech.Changed += OnStateChanged;
        VisibilityChanged += () =>
        {
            if (Visible)
                Refresh();
        };
        Refresh();
    }

    private static Label Wrapped(string name, int size, Color color, float width)
    {
        var label = UiKit.Text("", size, color);
        label.Name = name;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(width, 0);
        return label;
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        if (_previews is not null)
            _previews.Ready -= OnPreviewReady;
        if (_session.RealScienceLedger is { } ledger)
            ledger.Changed -= OnStateChanged;
        _session.Tech.Changed -= OnStateChanged;
    }

    private void OnStateChanged()
    {
        if (Visible && IsInsideTree())
            CallDeferred(nameof(Refresh));
    }

    /// <summary>The node canvas.</summary>
    public TechTreeCanvas Canvas => _canvas;

    /// <summary>The Research button.</summary>
    public Button ResearchButton => _research;

    /// <summary>The headline as drawn.</summary>
    public string HeaderText => _header.Text;

    /// <summary>The selected node's id, or null.</summary>
    public string? SelectedId => _selected;

    /// <summary>The detail panel's title, status line and feedback as drawn (the harness reads them).</summary>
    public (string Title, string Status, string Feedback) PanelText => (_title.Text, _status.Text, _feedback.Text);

    /// <summary>The part rows as drawn ("Title | mass | cost | entry cost"), in order.</summary>
    public IReadOnlyList<string> PartRows => _partRows;

    /// <summary>How many of the part rows show a picture now.</summary>
    public int PartPicturesShown
    {
        get
        {
            var n = 0;
            foreach (var rect in _pictures.Values)
                if (rect.Texture is not null)
                    n++;
            return n;
        }
    }

    /// <summary>Margin left round the window, in unscaled pixels (plan 412: the window fills the screen inside it, whatever the resolution).</summary>
    public const float ScreenMargin = 24f;

    /// <summary>The search box.</summary>
    public LineEdit SearchBox => _search;

    /// <summary>The ids the search found, in the tree's order.</summary>
    public IReadOnlyList<string> SearchMatches => _found;

    /// <summary>The text of the match count beside the search box.</summary>
    public string SearchCountText => _searchCount.Text;

    /// <summary>Sizes the window to the whole screen less a margin (plan 412: no maximum, so it fills an ultrawide screen too) and puts it there.</summary>
    public void SizeToViewport()
    {
        var view = GetViewport().GetVisibleRect().Size;
        var margin = UiTheme.Px(ScreenMargin);
        var size = new Vector2(Mathf.Max(UiTheme.Px(700), view.X - 2f * margin), Mathf.Max(UiTheme.Px(420), view.Y - 2f * margin));
        CustomMinimumSize = size;
        Size = size;
        Position = new Vector2(margin, margin).Round();
    }

    private void OnSearchChanged(string text)
    {
        _searchIndex ??= _session.BuildTechSearchIndex();
        _found = TechSearchRules.Matches(_searchIndex, text);
        _foundAt = -1;
        _canvas.SetMatches(string.IsNullOrWhiteSpace(text) ? null : _found);
        _searchCount.Text = string.IsNullOrWhiteSpace(text) ? "" : _found.Count == 0 ? "no match" : _found.Count + (_found.Count == 1 ? " match" : " matches");
        if (_found.Count > 0)
            StepSearch();
    }

    /// <summary>Jumps to the next match (Enter in the search box): the view slides there, zooming in when it is far out, and the node is selected.</summary>
    public void StepSearch()
    {
        if (_found.Count == 0)
            return;
        _foundAt = (_foundAt + 1) % _found.Count;
        var id = _found[_foundAt];
        _canvas.CentreOn(id, smooth: true, minZoom: 0.8f);
        Select(id);
        _searchCount.Text = (_foundAt + 1) + " of " + _found.Count;
    }

    /// <summary>Opens or closes the window (refreshing and sizing it when it opens).</summary>
    public void Toggle(bool? open = null)
    {
        Visible = open ?? !Visible;
        if (Visible)
        {
            SizeToViewport();
            Refresh();
            // Plan 412: it opens zoomed to fit the whole tree (the canvas fits as soon as the layout has given it its size).
            _canvas.RequestFit();
        }
    }

    /// <summary>Selects a node by id (its panel is filled and the tile outlined).</summary>
    public void Select(string? id)
    {
        _selected = id;
        _canvas.Select(id);
        _feedback.Text = "";
        FillDetail();
    }

    /// <summary>Redraws the tree and the selected node from the session.</summary>
    public void Refresh()
    {
        var model = _session.BuildTechTree();
        _header.Text = model.Header;
        _canvas.SetModel(model);
        _searchIndex = null;
        _side.Visible = model.Enabled;
        _canvas.Visible = model.Enabled;
        FillDetail();
    }

    /// <summary>Presses the Research button's action for the selected node; returns what came of it (null with no selection).</summary>
    public ResearchResult? ResearchSelected()
    {
        if (_selected is null)
            return null;
        var result = _session.ResearchNode(_selected);
        var node = _session.TechTree?.Find(_selected);
        _feedback.Text = result == ResearchResult.Researched ? "" : TechRules.Words(result, node);
        Refresh();
        _feedback.AddThemeColorOverride("font_color", result == ResearchResult.Researched ? UiTheme.Good : UiTheme.Warning);
        if (result == ResearchResult.Researched)
            _feedback.Text = TechRules.Words(result, node);
        return result;
    }

    private void FillDetail()
    {
        foreach (var child in _parts.GetChildren())
        {
            _parts.RemoveChild(child);
            child.QueueFree();
        }
        _pictures.Clear();
        _partRows.Clear();
        var detail = _selected is null ? null : _session.BuildTechNodeDetail(_selected);
        _research.Visible = detail is not null;
        _partsHeading.Visible = detail is not null;
        if (detail is null)
        {
            _title.Text = "Select a technology";
            _status.Text = "";
            _description.Text = "Pan the tree by dragging, zoom with the wheel, and click a technology to see what it unlocks.";
            _rule.Text = "";
            _parents.Text = "";
            return;
        }
        var node = detail.Node;
        _title.Text = node.Title;
        _status.Text = node.Status switch
        {
            TechNodeStatus.Researched => "Researched",
            TechNodeStatus.Researchable => "Costs " + node.Cost.ToString("0.##", CultureInfo.InvariantCulture) + " science" + (node.Affordable ? "" : " (not enough)"),
            _ => "Locked: costs " + node.Cost.ToString("0.##", CultureInfo.InvariantCulture) + " science",
        };
        _description.Text = detail.Description;
        _rule.Text = detail.ParentRule;
        _parents.Text = detail.Parents.Count == 0 ? "" : "Needs: " + string.Join(", ", System.Linq.Enumerable.Select(detail.Parents, p => p.Title + (p.Researched ? " (done)" : "")));
        _research.Text = node.Status == TechNodeStatus.Researched ? "Researched" : "Research (" + node.Cost.ToString("0.##", CultureInfo.InvariantCulture) + ")";
        _research.Disabled = !detail.CanResearch;
        _research.TooltipText = detail.CheckWords;
        _partsHeading.Text = ("Unlocks " + detail.Parts.Count + (detail.Parts.Count == 1 ? " part" : " parts")).ToUpperInvariant();
        foreach (var part in detail.Parts)
            _parts.AddChild(PartRow(part));
        _previews?.Request(System.Linq.Enumerable.Select(detail.Parts, p => p.Name));
    }

    private Control PartRow(TechPartView part)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass, Name = "Part_" + part.Name };
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var size = UiTheme.Px(56);
        var picture = new TextureRect
        {
            Texture = _previews?.Get(part.Name), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(size, size), MouseFilter = MouseFilterEnum.Ignore, Name = "Preview",
        };
        _pictures[part.Name] = picture;
        row.AddChild(picture);
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 0);
        var name = UiKit.Text(part.Title, UiTheme.FontCaption, UiTheme.Text);
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        name.CustomMinimumSize = new Vector2(UiTheme.Px(SideWidth) - size - 3f * UiTheme.Px(UiTheme.PanelPadding) - UiTheme.Px(24), 0);
        box.AddChild(name);
        var facts = new List<string>();
        if (part.MassTonnes is { } mass)
            facts.Add(mass.ToString("0.###", CultureInfo.InvariantCulture) + " t");
        if (part.Cost is { } cost)
            facts.Add(cost.ToString("0.##", CultureInfo.InvariantCulture) + " funds");
        if (part.EntryCost is { } entry)
            facts.Add("entry " + entry.ToString("0.##", CultureInfo.InvariantCulture));
        var line = UiKit.Text(string.Join("  |  ", facts), UiTheme.FontCaption, UiTheme.TextDim);
        box.AddChild(line);
        row.AddChild(box);
        // Plan 415: a researched part whose entry cost is unpaid (career, the difficulty not bypassing it) has a Buy button that pays it.
        if (_session.PartDefinitionByName(part.Name) is { } definition && _session.FundsActive && _session.PartAvailability.LockOf(definition) is { NeedsEntryPurchase: true })
        {
            var buy = UiKit.ActionButton("Buy (" + (definition.EntryCost ?? 0.0).ToString("N0", CultureInfo.InvariantCulture) + ")", "Pay the entry cost to use this part");
            buy.Name = "Buy_" + part.Name;
            buy.Disabled = _session.EntryPurchaseRefusal(definition) is not null;
            buy.TooltipText = _session.EntryPurchaseRefusal(definition) ?? "Pay the entry cost to use this part";
            buy.Pressed += () =>
            {
                var refusal = _session.TryPurchaseEntry(definition);
                _feedback.Text = refusal ?? _session.PartDisplayName(definition) + " bought.";
            };
            row.AddChild(buy);
        }
        row.TooltipText = part.Title + " (" + part.Category + ")";
        _partRows.Add(part.Title + " | " + string.Join(" | ", facts));
        return row;
    }

    private void OnPreviewReady(string partName)
    {
        if (_pictures.TryGetValue(partName, out var rect) && IsInstanceValid(rect))
            rect.Texture = _previews?.Get(partName);
    }
}
