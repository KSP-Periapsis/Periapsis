// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Career;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// What the space-centre hub draws over the scene (plan 273), in the kit style: a title pill at the top left (the game, how much of the site is built, and the
/// buttons Resume flight, when a flight is kept, and Settings), a label that follows the cursor over a facility you can click, and the notice line at the bottom
/// (the shared "not implemented yet" texts). It shows and asks; what a click does is the hub's.
/// </summary>
public sealed partial class HubView : CanvasLayer
{
    private readonly PanelContainer _title;
    private readonly Label _gameLine;
    private readonly Label _modeLine;
    private readonly Label _status;
    private readonly Button _resume;
    private readonly Button _settings;
    private readonly Button _flag;
    private readonly Label _clock;
    private readonly Button _sun;
    private readonly TimeWarpBar _warpBar;
    private readonly PanelContainer _hover;
    private readonly Label _hoverName;
    private readonly Label _hoverHint;
    private readonly FlightMessages _notice = new();
    private Control _root = null!;
    private readonly PanelContainer _messageRail;
    private readonly Button _messageButton;
    private readonly (PanelContainer Badge, Label Label) _messageBadge;
    private MessageLog? _messages;
    private MessagesWindow? _inbox;
    private ScienceArchiveWindow? _archive;
    private TechTreeWindow? _techTree;
    private AstronautComplexWindow? _complex;
    private MissionControlWindow? _missionControl;
    private AdministrationWindow? _administration;
    private FacilityInfoPanel? _facilityInfo;
    private readonly PanelContainer _resourcePill;
    private readonly Label _scienceValue = UiKit.Text("0", UiTheme.FontBody);
    private readonly Label _fundsValue = UiKit.Text("0", UiTheme.FontBody);
    private readonly Label _reputationValue = UiKit.Text("0", UiTheme.FontBody);
    private readonly Control _scienceBox, _fundsBox, _reputationBox;
    private readonly TrendArrow _reputationTrend = new() { Name = "ReputationTrend" };
    private string? _resourceMode;

    public HubView()
    {
        // Plan 364: the message icon at the top right, with the unread count; it opens the message window.
        var (messageButton, messageIcon) = UiKit.RailButton(ToolIcons.Get(ToolIcons.Message), "Messages", "Messages: what the game reports (vessels recovered or lost, crew); the badge counts the unread ones");
        messageButton.Name = "Messages";
        messageIcon.Modulate = UiTheme.IconTint;
        UiKit.SetButtonLook(messageButton, UiKit.ButtonLook.Idle);
        _messageButton = messageButton;
        _messageBadge = UiKit.AttachBadge(messageButton);
        _messageRail = UiKit.PillPanel(messageButton, UiTheme.CornerRadius);
        _messageRail.Name = "MessageRail";

        Layer = 2;
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        column.AddChild(UiKit.Text("SPACE CENTRE", UiTheme.FontHeading));
        _gameLine = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_gameLine);
        // Plan 402: the game's mode and difficulty under its name.
        _modeLine = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _modeLine.Name = "ModeLine";
        column.AddChild(_modeLine);
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_status);
        column.AddChild(UiKit.HorizontalDivider());
        // Plan 327: the local solar time at the site, and the sun button that warps to the next morning.
        var clockRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        clockRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var clockText = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        clockText.AddThemeConstantOverride("separation", 0);
        clockText.AddChild(UiKit.Text("LOCAL TIME", UiTheme.FontCaption, UiTheme.TextDim));
        _clock = UiKit.Text("--:--", UiTheme.FontHeading);
        _clock.Name = "LocalTime";
        clockText.AddChild(_clock);
        clockRow.AddChild(clockText);
        _sun = UiKit.IconButton(ToolIcons.Get(ToolIcons.Sun), "", "Warp to the next morning");
        _sun.Name = "WarpToDay";
        _sun.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        clockRow.AddChild(_sun);
        column.AddChild(clockRow);
        _warpBar = new TimeWarpBar(rate => WarpRequested?.Invoke(rate));
        _resume = UiKit.ActionButton("Resume flight", "Back to the flight in progress");
        _resume.Name = "ResumeFlight";
        _resume.Visible = false;
        column.AddChild(_resume);
        _flag = new Button
        {
            Name = "AgencyFlag",
            ExpandIcon = true,
            TooltipText = "Change the agency flag",
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.ActionButtonHeight + 18f)),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.None,
            ClipText = true,
        };
        _flag.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        column.AddChild(_flag);
        _settings = UiKit.ActionButton("Settings", "Install, controls, graphics, cache");
        _settings.Name = "Settings";
        column.AddChild(_settings);
        _title = UiKit.Panel(column, active: true);

        // Plan 412: what the game holds, top centre: science points in Science and Career, funds and reputation in Career.
        var resources = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        resources.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 2f));
        _scienceBox = ResourceCell("Science", _scienceValue, "ScienceValue", "Science points in hand");
        _fundsBox = ResourceCell("Funds", _fundsValue, "FundsValue", "Funds in hand");
        var reputationCell = ResourceCell("Reputation", _reputationValue, "ReputationValue", "Reputation");
        // Plan 426: the value, and beside it an arrow for the way it last moved.
        reputationCell.RemoveChild(_reputationValue);
        var reputationRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        reputationRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        reputationRow.AddChild(_reputationValue);
        reputationRow.AddChild(_reputationTrend);
        reputationCell.AddChild(reputationRow);
        _reputationBox = reputationCell;
        resources.AddChild(_scienceBox);
        resources.AddChild(_fundsBox);
        resources.AddChild(_reputationBox);
        _resourcePill = UiKit.PillPanel(resources, UiTheme.CornerRadius);
        _resourcePill.Name = "ResourcePill";
        _resourcePill.Visible = false;

        var hoverBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        hoverBox.AddThemeConstantOverride("separation", 0);
        _hoverName = UiKit.Text("", UiTheme.FontBody);
        _hoverHint = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        hoverBox.AddChild(_hoverName);
        hoverBox.AddChild(_hoverHint);
        _hover = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _hover.AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        _hover.AddChild(hoverBox);
    }

    /// <summary>Raised when Resume flight is pressed.</summary>
    public event Action? ResumeRequested;

    /// <summary>Raised when the sun button is pressed (warp to the next local morning).</summary>
    public event Action? WarpToDayRequested;

    /// <summary>Raised with the rate a click on the warp bar's step buttons asks for.</summary>
    public event Action<double>? WarpRequested;

    private static VBoxContainer ResourceCell(string caption, Label value, string name, string tooltip)
    {
        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Pass, TooltipText = tooltip };
        box.AddThemeConstantOverride("separation", 0);
        box.AddChild(UiKit.Text(caption.ToUpperInvariant(), UiTheme.FontCaption, UiTheme.TextDim));
        value.Name = name;
        box.AddChild(value);
        return box;
    }

    /// <summary>Plan 412: the game's mode for the resource pill (Sandbox shows none, Science the science points, Career all three).</summary>
    public void SetResourceMode(string? mode)
    {
        _resourceMode = mode;
        SetResources(CareerFiles.State);
    }

    /// <summary>Plan 412: shows the science points (Science and Career) and the funds and reputation (Career) of <paramref name="state"/>; hides the pill in a sandbox game or with no state.</summary>
    public void SetResources(CareerState? state)
    {
        var science = state is not null && GameModeRules.HasScience(_resourceMode);
        var funds = state is not null && GameModeRules.HasFunds(_resourceMode);
        var reputation = state is not null && GameModeRules.HasReputation(_resourceMode);
        _scienceBox.Visible = science;
        _fundsBox.Visible = funds;
        _reputationBox.Visible = reputation;
        var any = science || funds || reputation;
        if (_resourcePill.Visible != any)
        {
            _resourcePill.Visible = any;
            CallDeferred(nameof(Place));
        }
        if (state is null)
            return;
        var invariant = CultureInfo.InvariantCulture;
        var scienceText = state.Science.ToString("N1", invariant);
        var fundsText = state.Funds.ToString("N0", invariant);
        var reputationText = state.Reputation.ToString("N0", invariant);
        // Plan 426: the arrow of the last change and the log in the tooltip (the log is kept short by the account).
        _reputationTrend.Direction = ReputationTrend.Direction(state.ReputationLog);
        var reputationTooltip = ReputationTrend.Tooltip(state.Reputation, state.ReputationLog);
        if (_reputationBox.TooltipText != reputationTooltip)
            _reputationBox.TooltipText = reputationTooltip;
        if (_scienceValue.Text != scienceText || _fundsValue.Text != fundsText || _reputationValue.Text != reputationText)
        {
            _scienceValue.Text = scienceText;
            _fundsValue.Text = fundsText;
            _reputationValue.Text = reputationText;
            CallDeferred(nameof(Place));
        }
    }

    /// <summary>The resource pill (top centre), for the harness.</summary>
    public Control ResourcePill => _resourcePill;

    /// <summary>The science points as drawn, or null while that cell is hidden.</summary>
    public string? ScienceText => _scienceBox.Visible && _resourcePill.Visible ? _scienceValue.Text : null;

    /// <summary>The funds as drawn, or null while that cell is hidden.</summary>
    public string? FundsText => _fundsBox.Visible && _resourcePill.Visible ? _fundsValue.Text : null;

    /// <summary>Plan 426: the reputation arrow's direction (1 up, -1 down, 0 none), or null while that cell is hidden.</summary>
    public int? ReputationTrendDirection => _reputationBox.Visible && _resourcePill.Visible ? _reputationTrend.Direction : null;

    /// <summary>Plan 426: the reputation cell's tooltip (the log), or null while that cell is hidden.</summary>
    public string? ReputationTooltip => _reputationBox.Visible && _resourcePill.Visible ? _reputationBox.TooltipText : null;

    /// <summary>The reputation as drawn, or null while that cell is hidden.</summary>
    public string? ReputationText => _reputationBox.Visible && _resourcePill.Visible ? _reputationValue.Text : null;

    /// <summary>The local solar time text ("06:30").</summary>
    public string ClockText => _clock.Text;

    /// <summary>The sun button (warp to the next morning).</summary>
    public Button SunButton => _sun;

    /// <summary>The compact time-warp bar, the same one the flight HUD has.</summary>
    public TimeWarpBar WarpBar => _warpBar;

    /// <summary>Shows the local solar time.</summary>
    public void SetClock(string text) => _clock.Text = text;

    /// <summary>Raised when Settings is pressed.</summary>
    public event Action? SettingsRequested;

    /// <summary>Raised when the agency flag button is pressed (the original changes the flag at the space centre).</summary>
    public event Action? FlagRequested;

    /// <summary>The agency flag button: the flag's picture and name.</summary>
    public Button FlagButton => _flag;

    /// <summary>Shows the agency flag on its button.</summary>
    public void SetFlag(string url)
    {
        _flag.Icon = FlagLibrary.PreviewTexture(url);
        _flag.Text = "";
        _flag.TooltipText = "Change flag";
        _flag.SetMeta("flagName", FlagLibrary.DisplayName(url));
    }

    /// <summary>The notice line (the harness reads what is shown).</summary>
    public FlightMessages Notice => _notice;

    /// <summary>The Resume flight button.</summary>
    public Button ResumeButton => _resume;

    /// <summary>The Settings button.</summary>
    public Button SettingsButton => _settings;

    /// <summary>The label that follows the cursor: its text (<c>name</c>, then the hint), or null while hidden.</summary>
    public (string Name, string Hint)? HoverLabel => _hover.Visible ? (_hoverName.Text, _hoverHint.Text) : null;

    /// <summary>The text of the status line (what is built).</summary>
    public string StatusText => _status.Text;

    public override void _Ready()
    {
        _root = new Control { Theme = UiKit.BuildTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        _root.AddChild(_title);
        _root.AddChild(_messageRail);
        _root.AddChild(_resourcePill);
        _resourcePill.Resized += Place;
        _root.AddChild(_hover);
        _root.AddChild(_notice);
        _root.AddChild(_warpBar);
        _warpBar.Resized += Place;
        _sun.Pressed += () => WarpToDayRequested?.Invoke();
        _resume.Pressed += () => ResumeRequested?.Invoke();
        _settings.Pressed += () => SettingsRequested?.Invoke();
        _flag.Pressed += () =>
        {
            UiKit.Clicked?.Invoke();
            FlagRequested?.Invoke();
        };
        _messageButton.Pressed += () => ToggleInbox();
        _root.Resized += Place;
        _title.Resized += Place;
        _messageRail.Resized += Place;
        if (_messages is not null)
            BuildInbox();
        CallDeferred(nameof(Place));
    }

    /// <summary>The message window (plan 364), or null before <see cref="BindMessages"/> and the node's entry into the tree.</summary>
    public MessagesWindow? Inbox => _inbox;

    /// <summary>The message icon's button.</summary>
    public Button MessageButton => _messageButton;

    /// <summary>The unread count on the message icon, or null while the badge is hidden.</summary>
    public string? MessageBadgeText => _messageBadge.Badge.Visible ? _messageBadge.Label.Text : null;

    /// <summary>Plan 364: the game's message log the icon counts and the window lists.</summary>
    public void BindMessages(MessageLog log)
    {
        if (ReferenceEquals(_messages, log))
            return;
        if (_messages is not null)
            _messages.Changed -= UpdateBadge;
        _messages = log;
        _messages.Changed += UpdateBadge;
        UpdateBadge();
        if (_root is not null && _inbox is null)
            BuildInbox();
    }

    public override void _ExitTree()
    {
        if (_messages is not null)
            _messages.Changed -= UpdateBadge;
    }

    private void BuildInbox()
    {
        _inbox = new MessagesWindow(_messages!);
        _root.AddChild(_inbox);
        CallDeferred(nameof(Place));
    }

    private void UpdateBadge()
    {
        if (_messages is not null)
            UiKit.SetBadge(_messageBadge, _messages.UnreadCount);
    }

    /// <summary>Plan 406: the science archive window the research building opens, or null until <see cref="OpenScienceArchive"/>.</summary>
    public ScienceArchiveWindow? Archive => _archive;

    /// <summary>Plan 406: shows the science archive of <paramref name="session"/> (built on the first call), or closes it when it is open.</summary>
    public ScienceArchiveWindow OpenScienceArchive(Periapsis.Sim.Presentation.DemoFreePlaySession session, bool? open = null)
    {
        if (_archive is null)
        {
            _archive = new ScienceArchiveWindow(session);
            _root.AddChild(_archive);
        }
        _archive.Toggle(open);
        CallDeferred(nameof(Place));
        return _archive;
    }

    /// <summary>Plan 407: the research building's tech tree window, or null until <see cref="OpenTechTree"/>.</summary>
    public TechTreeWindow? TechTree => _techTree;

    /// <summary>Plan 407: shows the tech tree of <paramref name="session"/> (built on the first call with the icons and the part previews the host made), or closes it when it is open.</summary>
    public TechTreeWindow OpenTechTree(Periapsis.Sim.Presentation.DemoFreePlaySession session, TechIcons? icons, PartPreviewRenderer? previews, bool? open = null)
    {
        if (_techTree is null)
        {
            _techTree = new TechTreeWindow(session, icons, previews, () => OpenScienceArchive(session, true));
            _root.AddChild(_techTree);
        }
        _techTree.Toggle(open);
        CallDeferred(nameof(Place));
        return _techTree;
    }

    /// <summary>Plan 408: the astronaut complex window, or null until <see cref="OpenAstronautComplex"/>.</summary>
    public AstronautComplexWindow? Complex => _complex;

    /// <summary>Plan 408: shows the astronaut complex of <paramref name="session"/> (built on the first call), or closes it when it is open.</summary>
    public AstronautComplexWindow OpenAstronautComplex(Periapsis.Sim.Presentation.DemoFreePlaySession session, bool? open = null, string? dataDirectory = null)
    {
        if (_complex is null)
        {
            _complex = new AstronautComplexWindow(session, dataDirectory);
            _root.AddChild(_complex);
        }
        _complex.Toggle(open);
        CallDeferred(nameof(Place));
        return _complex;
    }

    /// <summary>Plan 422: the Mission Control window, or null until <see cref="OpenMissionControl"/>.</summary>
    public MissionControlWindow? MissionControl => _missionControl;

    /// <summary>Plan 422: shows Mission Control of <paramref name="session"/> (built on the first call), or closes it when it is open.</summary>
    public MissionControlWindow OpenMissionControl(Periapsis.Sim.Presentation.DemoFreePlaySession session, bool? open = null)
    {
        if (_missionControl is null)
        {
            _missionControl = new MissionControlWindow(session);
            _root.AddChild(_missionControl);
        }
        _missionControl.Toggle(open);
        CallDeferred(nameof(Place));
        return _missionControl;
    }

    /// <summary>Plan 424: the Administration window, or null until <see cref="OpenAdministration"/>.</summary>
    public AdministrationWindow? Administration => _administration;

    /// <summary>Plan 424: shows the Administration of <paramref name="session"/> (built on the first call), or closes it when it is open.</summary>
    public AdministrationWindow OpenAdministration(Periapsis.Sim.Presentation.DemoFreePlaySession session, bool? open = null)
    {
        if (_administration is null)
        {
            _administration = new AdministrationWindow(session);
            _root.AddChild(_administration);
        }
        _administration.Toggle(open);
        CallDeferred(nameof(Place));
        return _administration;
    }

    /// <summary>Plan 417: the building info panel, or null until <see cref="OpenFacilityInfo"/>.</summary>
    public FacilityInfoPanel? FacilityInfo => _facilityInfo;

    /// <summary>Plan 417: shows the info and upgrade panel of a building (built on the first call).</summary>
    public FacilityInfoPanel OpenFacilityInfo(Periapsis.Sim.Presentation.DemoFreePlaySession session, string building)
    {
        if (_facilityInfo is null)
        {
            _facilityInfo = new FacilityInfoPanel(session);
            _root.AddChild(_facilityInfo);
        }
        _facilityInfo.ShowFor(building);
        return _facilityInfo;
    }

    /// <summary>Opens or closes the message window (the icon's button).</summary>
    public void ToggleInbox(bool? open = null)
    {
        if (_inbox is null)
            return;
        _inbox.Visible = open ?? !_inbox.Visible;
        UiKit.SetButtonLook(_messageButton, _inbox.Visible ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        if (_inbox.Visible)
            _inbox.Refresh();
        Place();
    }

    /// <summary>Names the game (the line under the title).</summary>
    public void SetGame(string text) => _gameLine.Text = text;

    /// <summary>The mode and difficulty line under the game's name (plan 402), for example "Career, Normal difficulty" or "Sandbox".</summary>
    public void SetMode(string text) => _modeLine.Text = text;

    /// <summary>The mode line as drawn.</summary>
    public string ModeText => _modeLine.Text;

    /// <summary>The status line: how much of the site is built, or empty once it is.</summary>
    public void SetStatus(string text) => _status.Text = text;

    /// <summary>Shows or hides Resume flight (it is there when the session holds a vessel).</summary>
    public void SetResumeVisible(bool visible)
    {
        if (_resume.Visible == visible)
            return;
        _resume.Visible = visible;
        CallDeferred(nameof(Place));
    }

    /// <summary>Shows the cursor label for a facility, or hides it (<paramref name="name"/> null).</summary>
    public void SetHover(string? name, string hint, Vector2 cursor)
    {
        _hover.Visible = name is not null;
        if (name is null)
            return;
        _hoverName.Text = name;
        _hoverHint.Text = hint;
        var size = GetViewport().GetVisibleRect().Size;
        var offset = UiTheme.Px(UiTheme.HubLabelOffset);
        var at = cursor + new Vector2(offset, offset);
        var box = _hover.GetCombinedMinimumSize();
        at.X = Mathf.Min(at.X, size.X - box.X - UiTheme.Px(UiTheme.Margin));
        at.Y = Mathf.Min(at.Y, size.Y - box.Y - UiTheme.Px(UiTheme.Margin));
        _hover.Position = at;
    }

    /// <summary>Shows a notice for a few seconds.</summary>
    public void ShowNotice(string text) => _notice.Show(text, seconds: HubNoticeSeconds);

    /// <summary>How long a notice stays, in seconds (the Unity hub's value).</summary>
    public const double HubNoticeSeconds = 4.0;

    /// <summary>Counts time for the notice.</summary>
    public void Tick(double deltaSeconds) => _notice.Tick(deltaSeconds);

    private void Place()
    {
        var size = GetViewport().GetVisibleRect().Size;
        var margin = UiTheme.Px(UiTheme.Margin);
        _title.Position = new Vector2(margin, margin);
        _messageRail.Position = new Vector2(size.X - margin - _messageRail.Size.X, margin);
        _resourcePill.Position = new Vector2((size.X - _resourcePill.Size.X) * 0.5f, margin);
        if (_inbox is not null && !_inbox.Moved)
            _inbox.Position = new Vector2(size.X - margin - _inbox.Size.X, margin + _messageRail.Size.Y + UiTheme.Px(UiTheme.Gap));
        if (_archive is not null && !_archive.Moved)
            _archive.Position = new Vector2(Mathf.Max(margin, Mathf.Min(_title.Position.X + _title.Size.X + UiTheme.Px(UiTheme.Gap), size.X - margin - _archive.Size.X)), margin);
        if (_complex is { Visible: true })
            _complex.SizeToViewport();
        if (_administration is { Visible: true })
            _administration.SizeToViewport();
        if (_techTree is { Visible: true })
            _techTree.SizeToViewport();
        if (_missionControl is { Visible: true })
            _missionControl.SizeToViewport();
        _warpBar.Position = new Vector2(size.X - margin - _warpBar.Size.X, size.Y - margin - _warpBar.Size.Y);
        var noticeWidth = UiTheme.Px(UiTheme.ToastWidth);
        _notice.Position = new Vector2((size.X - noticeWidth) * 0.5f, size.Y - UiTheme.Px(UiTheme.HubNoticeBottom) - margin);
    }
}
