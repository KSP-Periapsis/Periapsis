// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Mods;
using Periapsis.GodotHead.Ui;
using Periapsis.Mod.AlarmClock;
using Periapsis.Mod.AlarmClock.Head;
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
    private readonly Label _date;
    private readonly Button _sun;
    private readonly TimeWarpBar _warpBar;
    private readonly PanelContainer _hover;
    private readonly Label _hoverName;
    private readonly Label _hoverHint;
    private readonly FlightMessages _notice = new();
    private Control _root = null!;
    private readonly ToolRail _messageRail;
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
    private readonly CareerBar _resourcePill = new();
    private string? _resourceMode;
    private double _frameSeconds;

    /// <summary>Plan 427: where the bar reads the strategies in force from (the session's engine; null in a game without strategies).</summary>
    public Func<Periapsis.Sim.Career.StrategyEngine?>? StrategySource { get; set; }

    public HubView()
    {
        // Plan 2015: the hub's right-hand rail is a ToolRail, the flight's rail class (the same tiles and the same layout: it wraps or shrinks when the window is
        // short, so nothing overlaps). Messages (with the unread count, plan 364), the contracts icon (career games, plan 510), then the mods' tools (plan 1808
        // pass A); the mods' toolbar buttons join it after them (ExternalSceneHost, through the same rail).
        _messageRail = new ToolRail(HubRailPressed, stock: false) { Name = "MessageRail" };
        _messageButton = _messageRail.AddExtra("Messages", Txt.Get("#PERI_tool_messages"), ToolIcons.Get(ToolIcons.Message), Txt.Get("#PERI_tool_messages_tip"));
        _messageButton.Name = "Messages";
        _messageBadge = UiKit.AttachBadge(_messageButton);
        _contractsButton = _messageRail.AddExtra("Contracts", Txt.Get("#PERI_ed_contracts"), ToolIcons.Get(ToolIcons.Contract), Txt.Get("#PERI_hub_contracts_the_accepted_contracts_and"));
        _contractsButton.Visible = false;
        // The mods' tools of the hub: a press toggles the tool's window (the window is made by BindAlarms, once the view is in the tree).
        foreach (var tool in ModUi.ToolsFor(ModSurface.Hub))
        {
            var button = _messageRail.AddExtra(tool.Key, Txt.Get(tool.LabelKey), tool.Icon(), Txt.Get(tool.TooltipKey));
            button.Name = tool.ToolId;
            _modButtons[tool.Key] = button;
        }

        Layer = 2;
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        column.AddChild(UiKit.Text(Txt.Get("#PERI_hub_space_centre"), UiTheme.FontHeading));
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
        clockText.AddChild(UiKit.Text(Txt.Get("#PERI_hub_local_time"), UiTheme.FontCaption, UiTheme.TextDim));
        _clock = UiKit.Text("--:--", UiTheme.FontHeading);
        _clock.Name = "LocalTime";
        clockText.AddChild(_clock);
        // Plan 562: the date (year, day, time of the home planet) under the local time; it follows the clock live.
        _date = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _date.Name = "DateLine";
        clockText.AddChild(_date);
        clockRow.AddChild(clockText);
        _sun = UiKit.IconButton(ToolIcons.Get(ToolIcons.Sun), "", Txt.Get("#PERI_hub_warp_to_the_next_morning"));
        _sun.Name = "WarpToDay";
        _sun.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        clockRow.AddChild(_sun);
        column.AddChild(clockRow);
        _warpBar = new TimeWarpBar(rate => WarpRequested?.Invoke(rate));
        _resume = UiKit.ActionButton(Txt.Get("#PERI_hub_resume_flight"), Txt.Get("#PERI_hub_back_to_the_flight_in_progress"));
        _resume.Name = "ResumeFlight";
        _resume.Visible = false;
        column.AddChild(_resume);
        _flag = new Button
        {
            Name = "AgencyFlag",
            ExpandIcon = true,
            TooltipText = Txt.Get("#PERI_hub_change_the_agency_flag"),
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.ActionButtonHeight + 18f)),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.None,
            ClipText = true,
        };
        _flag.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        column.AddChild(_flag);
        _settings = UiKit.ActionButton(Txt.Get("#PERI_pause_settings"), Txt.Get("#PERI_pause_settings_tip"));
        _settings.Name = "Settings";
        column.AddChild(_settings);
        _title = UiKit.Panel(column, active: true);
        ModReservedHud.Add(_title); // plan 2036: the space centre card is not covered by a mod window's first show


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

    /// <summary>Plan 412 and 427: the game's mode for the career bar (Sandbox shows none, Science the science points, Career all three).</summary>
    public void SetResourceMode(string? mode)
    {
        _resourceMode = mode;
        _resourcePill.Invalidate();
        _resourcePill.Poll(() => CareerSummary.Build(_resourceMode, CareerFiles.State, StrategySource?.Invoke()), 0.0);

    }

    /// <summary>Plan 412 and 427: draws the career bar for <paramref name="state"/> (hidden in a sandbox game or with no state); the change deltas age by the last <see cref="Tick"/>.</summary>
    public void SetResources(CareerState? state)
    {
        _resourcePill.Poll(() => CareerSummary.Build(_resourceMode, state, StrategySource?.Invoke()), _frameSeconds);
    }

    /// <summary>The career bar (top centre), for the harness.</summary>
    public CareerBar ResourcePill => _resourcePill;

    /// <summary>The science points as drawn, or null while that cell is hidden.</summary>
    public string? ScienceText => _resourcePill.ScienceText;

    /// <summary>The funds as drawn, or null while that cell is hidden.</summary>
    public string? FundsText => _resourcePill.FundsText;

    /// <summary>Plan 426: the reputation arrow's direction (1 up, -1 down, 0 none), or null while that cell is hidden.</summary>
    public int? ReputationTrendDirection => _resourcePill.ReputationText is null ? null : _resourcePill.TrendDirection;

    /// <summary>Plan 426: the reputation cell's tooltip (the log), or null while that cell is hidden.</summary>
    public string? ReputationTooltip => _resourcePill.ReputationText is null ? null : _resourcePill.ReputationTooltip;

    /// <summary>The reputation as drawn, or null while that cell is hidden.</summary>
    public string? ReputationText => _resourcePill.ReputationText;

    /// <summary>The local solar time text ("06:30").</summary>
    public string ClockText => _clock.Text;

    /// <summary>The sun button (warp to the next morning).</summary>
    public Button SunButton => _sun;

    /// <summary>The compact time-warp bar, the same one the flight HUD has.</summary>
    public TimeWarpBar WarpBar => _warpBar;

    /// <summary>Shows the local solar time.</summary>
    public void SetClock(string text) => _clock.Text = text;

    /// <summary>Plan 562: the date line under the local time ("Year 1, Day 3, 04:12:07").</summary>
    public void SetDate(string text) => _date.Text = text;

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
        _flag.TooltipText = Txt.Get("#PERI_ed_change_flag");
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
        _resourcePill.LayoutChanged += () => CallDeferred(nameof(Place));
        _root.AddChild(_hover);
        _notice.ZIndex = 20; // plan 427: a toast is over the building windows, not under their edge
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

    /// <summary>Plan 2015: the hub's right-hand rail (the stock tools and the mods' toolbar buttons are in it).</summary>
    public ToolRail Rail => _messageRail;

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
        // Plan 2021: the button lights while the window is shown, however it closed (its toggle, its title bar's X, Escape).
        _inbox.VisibilityChanged += () => UiKit.SetButtonLook(_messageButton, _inbox.Visible ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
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

    /// <summary>Plan 484: raised with a contract's id when Mission Control's "View in tracking station" is pressed (the host opens the station on it).</summary>
    public event System.Action<int>? ViewContractInStationRequested;

    /// <summary>Plan 422: the Mission Control window, or null until <see cref="OpenMissionControl"/>.</summary>
    public MissionControlWindow? MissionControl => _missionControl;

    /// <summary>Plan 422: shows Mission Control of <paramref name="session"/> (built on the first call), or closes it when it is open.</summary>
    public MissionControlWindow OpenMissionControl(Periapsis.Sim.Presentation.DemoFreePlaySession session, bool? open = null)
    {
        if (_missionControl is null)
        {
            _missionControl = new MissionControlWindow(session);
            _missionControl.ViewInTrackingStationRequested += id => ViewContractInStationRequested?.Invoke(id);
            _root.AddChild(_missionControl);
        }
        _missionControl.Toggle(open);
        CallDeferred(nameof(Place));
        return _missionControl;
    }

    private readonly Button _contractsButton;
    private ContractsWindow? _contractsPanel;

    /// <summary>Plan 486: the Contracts button of the title panel (shown in a career game).</summary>
    public Button ContractsButton => _contractsButton;

    /// <summary>Plan 486: the contracts panel, or null until first opened.</summary>
    public ContractsWindow? ContractsPanel => _contractsPanel;

    /// <summary>Plan 486: where the Contracts button reads the game from (null result: no contracts, the button hides). Set by the host.</summary>
    public Func<Periapsis.Sim.Presentation.DemoFreePlaySession?>? ContractsSource { get; set; }

    /// <summary>Plan 486: shows the contracts panel of <paramref name="session"/> (built on the first call), or closes it when it is up.</summary>
    public ContractsWindow ToggleContracts(Periapsis.Sim.Presentation.DemoFreePlaySession session, bool? open = null)
    {
        if (_contractsPanel is null)
        {
            _contractsPanel = new ContractsWindow(session) { AutoRefresh = true, WindowKey = "hub-contracts", CanViewInStation = true };
            _contractsPanel.ViewInTrackingStationRequested += id => ViewContractInStationRequested?.Invoke(id); // plan 636
            _root.AddChild(_contractsPanel);
            _contractsPanel.VisibilityChanged += () => UiKit.SetButtonLook(_contractsButton, _contractsPanel.Visible ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle); // plan 2021: the button follows the window
        }
        _contractsPanel.Visible = open ?? !_contractsPanel.Visible;
        UiKit.SetButtonLook(_contractsButton, _contractsPanel.Visible ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        if (_contractsPanel.Visible)
            _contractsPanel.Refresh();
        CallDeferred(nameof(Place));
        return _contractsPanel;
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
    public void Tick(double deltaSeconds)
    {
        _frameSeconds = deltaSeconds;
        _notice.Tick(deltaSeconds);
        var contracts = ContractsSource?.Invoke() is { ContractsActive: true };
        if (_contractsButton.Visible != contracts)
        {
            _contractsButton.Visible = contracts;
            if (!contracts && _contractsPanel is not null)
                _contractsPanel.Visible = false;
            CallDeferred(nameof(Place));
        }
    }

    /// <summary>Plan 1808 pass A: the hub's mod tool windows, by the tool's key (null until <see cref="BindAlarms"/>).</summary>
    private ModToolWindows? _modWindows;

    /// <summary>Plan 1808 pass A: the hub rail's button of each mod tool, by the tool's key.</summary>
    private readonly Dictionary<string, Button> _modButtons = new();

    /// <summary>Plan 1566: the alarm clock window (null until <see cref="BindAlarms"/>): the clock's window among the hub's mod tools.</summary>
    public AlarmClockWindow? AlarmClock => _modWindows?.Window(AlarmClockHead.Key) as AlarmClockWindow;

    /// <summary>
    /// Plan 1566: the rail's Alarms button (the clock's button, one of the hub rail's mod tool buttons), or null when the bundled alarm clock is switched
    /// off (plan 2051: the indexer threw KeyNotFoundException there, and the load failed in the space centre's step).
    /// </summary>
    public Button? AlarmsButton => _modButtons.TryGetValue(AlarmClockHead.Key, out var button) ? button : null;

    /// <summary>Plan 1642: the clock's hub button, for a scene host that hides it under the stock-clock disabler; null with the alarm clock off.</summary>
    public Button? ClockButton => AlarmsButton;

    /// <summary>
    /// Plan 1566 (plan 1808 pass A: the hub's mod tools): makes the windows of the tools that appear on the hub, for <paramref name="session"/> (call once, after the view is in
    /// the tree). <paramref name="switchTo"/> and <paramref name="warpTo"/> are the hub's own callbacks: a window's Warp to on each alarm calls <paramref name="warpTo"/>.
    /// </summary>
    public void BindAlarms(Periapsis.Sim.Presentation.DemoFreePlaySession session, Func<int, string?> switchTo, Func<Alarm, string?> warpTo)
    {
        // Step 1: bound once; a second call (a harness rebuild) is ignored, as before.
        if (_modWindows is not null)
            return;
        // Step 2: the hub's windows read the hub's warp; the alarm is the payload the window passes, so a non-alarm payload is refused (no warp).
        _modWindows = new ModToolWindows(ModSurface.Hub, session, switchTo, payload => payload is Alarm alarm ? warpTo(alarm) : null);
        // Step 3: each window joins the tree, is placed when resized, and lights its button while open (plan 1566's look).
        foreach (var tool in _modWindows.Tools)
        {
            var window = _modWindows.Window(tool.Key)!;
            var button = _modButtons[tool.Key];
            window.Resized += Place;
            window.VisibilityChanged += () => UiKit.SetButtonLook(button, window.Visible ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
            _root.AddChild(window);
        }
        CallDeferred(nameof(Place));
    }

    /// <summary>Plan 1566: opens or closes the alarm clock window (the harness's handle on the clock's button).</summary>
    public void ToggleAlarms(bool? open = null) => ToggleTool(AlarmClockHead.Key, open);

    /// <summary>
    /// Plan 1808 pass A: opens or closes a mod tool's window on the hub (by its key); <paramref name="open"/> null toggles. Nothing happens until the windows are bound,
    /// or for a tool the hub does not show.
    /// </summary>
    public void ToggleTool(string key, bool? open = null)
    {
        if (_modWindows?.Window(key) is not { } window)
            return;
        window.Visible = open ?? !window.Visible;
        Place();
    }

    /// <summary>Plan 1808 pass A: opens a mod tool's window on the hub (a fired alarm asks for it); the head calls this, not the clock.</summary>
    public void OpenModTool(string key) => ToggleTool(key, true);

    /// <summary>
    /// Plan 2015: a press on the hub's rail. Messages opens the inbox, Contracts the contracts window (career games); any other id is a mod tool (its key),
    /// which toggles its window.
    /// </summary>
    private void HubRailPressed(string id)
    {
        if (id == "Messages")
            ToggleInbox();
        else if (id == "Contracts")
        {
            if (ContractsSource?.Invoke() is { } contractsSession)
                ToggleContracts(contractsSession);
        }
        else
            ToggleTool(id);
    }

    /// <summary>Plan 1488: draw order, bottom to top: the building windows (as created), then the messages and contracts windows, then the right-hand button row. Moves only what is out of order.</summary>
    private void RestackAboveBuildings()
    {
        if (_root is null)
            return;
        var order = new List<Control>(3);
        // Plan 1808 pass A: the mods' windows stand with the messages and contracts windows (a window of any mod is restacked like the clock's was).
        var tops = new List<Control?> { _inbox, _contractsPanel };
        if (_modWindows is not null)
            tops.AddRange(_modWindows.Windows);
        tops.Add(_messageRail);
        foreach (Control? top in tops)
            if (top is not null && top.GetParent() == _root)
                order.Add(top);
        var inOrder = true;
        for (var i = 0; i < order.Count; i++)
            inOrder &= order[i].GetIndex() == _root.GetChildCount() - order.Count + i;
        if (inOrder)
            return;
        foreach (var top in order)
            _root.MoveChild(top, -1);
    }

    private void Place()
    {
        var size = GetViewport().GetVisibleRect().Size;
        var margin = UiTheme.Px(UiTheme.Margin);
        _title.Position = new Vector2(margin, margin);
        // Plan 485: the career bar is the top right corner's (it was the top centre, in the middle of the view); the message rail and the inbox go under it.
        _resourcePill.Position = new Vector2(size.X - margin - _resourcePill.Size.X, margin);
        var railTop = _resourcePill.Visible ? margin + _resourcePill.Size.Y + UiTheme.Px(UiTheme.Gap) : margin;
        // Plan 2015: the rail fits the space from its top to the window's bottom margin (it wraps or shrinks in a short window, never runs off it).
        _messageRail.FitTo(Mathf.Max(0f, (float)(size.Y - margin - railTop)));
        _messageRail.Position = new Vector2(size.X - margin - _messageRail.Size.X, railTop);
        // Plan 533: the contracts panel opens left of the right-hand rail (beside its button, as the flight places it), level with the rail's top, inside the screen.
        if (_contractsPanel is not null && !_contractsPanel.Moved)
        {
            var left = _messageRail.Position.X - UiTheme.Px(UiTheme.Gap) - _contractsPanel.Size.X;
            var top = Mathf.Max(railTop, UiTheme.Px(UiTheme.WindowTopInset));
            _contractsPanel.Position = new Vector2(
                Mathf.Clamp(left, margin, Mathf.Max(margin, size.X - margin - _contractsPanel.Size.X)),
                Mathf.Clamp(top, margin, Mathf.Max(margin, size.Y - margin - _contractsPanel.Size.Y)));
        }
        if (_inbox is not null && !_inbox.Moved)
            _inbox.Position = new Vector2(size.X - margin - _inbox.Size.X, railTop + _messageRail.Size.Y + UiTheme.Px(UiTheme.Gap));
        // Plan 1566: the alarm clock opens left of the rail, level with its top (as the contracts panel does), inside the screen.
        // Plan 1808 pass A: every mod window of the hub (the clock's among them) gets the same placement, unless the player moved it.
        if (_modWindows is not null)
        {
            foreach (var window in _modWindows.Windows)
            {
                if (window is not DraggablePanel { Moved: false } panel)
                    continue;
                var left = _messageRail.Position.X - UiTheme.Px(UiTheme.Gap) - panel.Size.X;
                var top = Mathf.Max(railTop, UiTheme.Px(UiTheme.WindowTopInset));
                panel.Position = new Vector2(
                    Mathf.Clamp(left, margin, Mathf.Max(margin, size.X - margin - panel.Size.X)),
                    Mathf.Clamp(top, margin, Mathf.Max(margin, size.Y - margin - panel.Size.Y)));
            }
        }
        if (_archive is not null && !_archive.Moved)
            _archive.Position = new Vector2(Mathf.Max(margin, Mathf.Min(_title.Position.X + _title.Size.X + UiTheme.Px(UiTheme.Gap), size.X - margin - _archive.Size.X)), UiTheme.Px(UiTheme.WindowTopInset));
        // Plan 1488: the building windows leave the right-hand button row free, and the rail-opened windows (messages, contracts) and the row draw above them.
        var reserve = (float)(_messageRail.Size.X + UiTheme.Px(UiTheme.Gap) + margin);
        foreach (var building in new DraggablePanel?[] { _complex, _administration, _techTree, _missionControl })
            if (building is not null)
                building.RightReserve = reserve;
        RestackAboveBuildings();
        if (_complex is { Visible: true })
            _complex.SizeToViewport();
        if (_administration is { Visible: true })
            _administration.SizeToViewport();
        if (_techTree is { Visible: true })
            _techTree.SizeToViewport();
        if (_missionControl is { Visible: true })
            _missionControl.SizeToViewport();
        _warpBar.Position = new Vector2(size.X - margin - _warpBar.Size.X, size.Y - margin - _warpBar.Size.Y);
        // Plan 477: the notice sits in the bottom left corner (it was the bottom centre, in the middle of the view); it grows upward from there.
        _notice.GrowUp = true;
        _notice.Position = new Vector2(margin, size.Y - margin);
    }
}
