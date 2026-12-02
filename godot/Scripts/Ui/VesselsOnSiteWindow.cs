// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 2145: the window the space centre opens when the launch pad or the runway is clicked with vessels standing on it: every vessel on the site (its type icon, name and class), each
/// with a Fly button that takes control of it and goes to the flight. A flyable row is offered; one that cannot be flown (debris, a stranded vessel) says why. It decides nothing: the
/// hub moves control and leaves for the flight. Closing it (its Close button, Escape or the title bar's X) raises <see cref="Closed"/>.
/// </summary>
public sealed partial class VesselsOnSiteWindow : DraggablePanel
{
    private readonly string _title;
    private readonly IReadOnlyList<SiteVessel> _vessels;
    private readonly Dictionary<int, Button> _fly = new();

    /// <summary>Raised with the index of the vessel the player chose to fly.</summary>
    public event Action<int>? FlyRequested;

    /// <summary>Raised once when the window closes by any way (Close, Escape, the title bar's X).</summary>
    public event Action? Closed;

    /// <summary>The vessels the window lists, in the order it shows them.</summary>
    public IReadOnlyList<SiteVessel> Vessels => _vessels;

    public VesselsOnSiteWindow(string title, IReadOnlyList<SiteVessel> vessels)
    {
        _title = title;
        _vessels = vessels;
        WindowKey = "vessels-on-site";
        CloseOnEscape = true;
        MouseFilter = MouseFilterEnum.Stop;
        Name = "VesselsOnSiteWindow";
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        VisibilityChanged += () =>
        {
            if (!Visible)
                Closed?.Invoke();
        };
    }

    /// <summary>The Fly button of a vessel (the harness presses it), or null when the window does not list it.</summary>
    public Button? FlyButtonFor(int index) => _fly.TryGetValue(index, out var button) ? button : null;

    public override void _Ready()
    {
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        // The title bar's X hides the window, which raises Closed like the other ways out.
        column.AddChild(UiKit.TitleBar(this, _title, out _, (System.Action?)null));
        var sub = UiKit.Text(Txt.Get("#PERI_pvs_sub"), UiTheme.FontCaption, UiTheme.TextDim);
        sub.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(sub);

        var list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Vessels" };
        list.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var vessel in _vessels)
            list.AddChild(RowFor(vessel));
        column.AddChild(list);

        column.AddChild(UiKit.HorizontalDivider());
        var close = UiKit.ActionButton(Txt.Get("#PERI_pvs_close"));
        close.Name = "Close";
        close.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        close.Pressed += () => Visible = false;
        column.AddChild(close);

        AddChild(column);
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.PickerWidth * 0.6f), 0);
        Size = new Vector2(UiTheme.Px(UiTheme.PickerWidth * 0.6f), 0);
        CallDeferred(nameof(PlaceCentred));
    }

    /// <summary>Sizes the window to its contents and centres it in the view (deferred one frame, once laid out).</summary>
    public void PlaceCentred()
    {
        var view = GetViewport().GetVisibleRect().Size;
        FitToScreen(GetCombinedMinimumSize(), new Vector2(UiTheme.Px(240f), UiTheme.Px(160f)));
        Position = new Vector2((view.X - Size.X) * 0.5f, (view.Y - Size.Y) * 0.5f).Round();
    }

    private Control RowFor(SiteVessel vessel)
    {
        var row = new HBoxContainer { Name = "Row_" + vessel.Index, MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var cls = TrackingStationModel.ClassOf(vessel.Kind, vessel.Name, vessel.TypeName) ?? TrackingClass.Craft;
        var icon = UiKit.Icon(ToolIcons.Get(VesselTypeFilterRow.IconOf(cls)), 18f, UiTheme.IconTint);
        icon.Name = "Icon";
        icon.TooltipText = TrackingStationModel.ClassText(cls);
        row.AddChild(icon);

        var names = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        var name = UiKit.Text(vessel.IsControlled ? vessel.Name + "  •" : vessel.Name, UiTheme.FontBody, UiTheme.Text);
        name.Name = "Name";
        names.AddChild(name);
        var kind = UiKit.Text(TrackingStationModel.ClassText(cls), UiTheme.FontCaption, UiTheme.TextDim);
        kind.Name = "Class";
        names.AddChild(kind);
        row.AddChild(names);

        var fly = UiKit.ActionButton(Txt.Get("#PERI_pvs_fly"), vessel.FlyRefusal ?? "");
        fly.Name = "Fly_" + vessel.Index;
        fly.Disabled = vessel.FlyRefusal is not null;
        fly.CustomMinimumSize = new Vector2(UiTheme.Px(84f), UiTheme.Px(UiTheme.MenuButtonHeight));
        var index = vessel.Index;
        fly.Pressed += () => FlyRequested?.Invoke(index);
        _fly[index] = fly;
        row.AddChild(fly);
        return row;
    }
}
