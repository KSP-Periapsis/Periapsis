// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Text;
using Godot;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The stage stack (plan 267): one card per <see cref="StageStackRow"/> in firing order, each with "Stage N", the stage's delta-v (the sim's
/// number, <see cref="HudText.FormatStageDeltaV"/>) and its icon tiles wrapping to further lines. The card that fires on the next Space press
/// (<see cref="StageStackRow.IsNextStageToFire"/>) has the accent outline and glow. A thin fuel bar sits on the row the shared rule
/// <see cref="StageStack.FuelBarRowIndex"/> picks. Rows and text are the shared sim rules; only the drawing is here.
/// </summary>
public sealed partial class StageStackView : VBoxContainer
{
    /// <summary>What one card shows (the harness reads it).</summary>
    public readonly record struct CardState(int Stage, bool Active, string Title, string DeltaVText, int TileCount, bool FuelBarShown, double FuelFraction);

    private sealed class Card
    {
        public int Stage;
        public PanelContainer Panel = null!;
        public Label Title = null!;
        public Label DeltaV = null!;
        public ProgressBar Fuel = null!;
        public HFlowContainer Tiles = null!;
        public List<TileNodes> TileNodes = new();
        public string Signature = "";
        public bool Active;
        public int TileCount;
    }

    private readonly StageIconAtlas _atlas;
    private readonly List<Card> _cards = new();
    private float _cardWidth = UiTheme.Px(UiTheme.StageCardWidth);

    /// <summary>The cards' width in pixels (plan 321: the HUD narrows them on a screen too small for the full width without entering the clear centre).</summary>
    public float CardWidth => _cardWidth;

    /// <summary>The stack's height with the cards at their full spacing, whatever <see cref="Squeeze"/> has done (the layout works from this, so squeezing does not feed back into itself).</summary>
    public float NaturalHeight
    {
        get
        {
            double height = 0;
            foreach (var card in _cards)
                height += card.Panel.Size.Y;
            return (float)(height + System.Math.Max(0, _cards.Count - 1) * UiTheme.PxI(UiTheme.StageCardGap));
        }
    }

    /// <summary>Closes up the gap between cards by up to <paramref name="pixels"/> in all (plan 321: a stack a little too tall for the room under the data panel); returns the stack's height after that.</summary>
    public float Squeeze(float pixels)
    {
        var gaps = System.Math.Max(1, _cards.Count - 1);
        var full = UiTheme.PxI(UiTheme.StageCardGap);
        var separation = System.Math.Max(0, full - (int)System.Math.Ceiling(System.Math.Max(0f, pixels) / gaps));
        if (GetThemeConstant("separation") != separation)
            AddThemeConstantOverride("separation", separation);
        return NaturalHeight - (full - separation) * System.Math.Max(0, _cards.Count - 1);
    }

    /// <summary>Sets the cards' width in pixels; the tiles wrap to more lines when it is narrower.</summary>
    public void SetCardWidth(float pixels)
    {
        if (System.Math.Abs(pixels - _cardWidth) < 0.5f)
            return;
        _cardWidth = pixels;
        foreach (var card in _cards)
            card.Panel.CustomMinimumSize = new Vector2(pixels, UiTheme.Px(UiTheme.StageCardHeight));
    }

    public StageStackView(StageIconAtlas atlas)
    {
        ModReservedHud.Add(this); // plan 2036: the flight's staging panel is not covered by a mod window's first show
        _atlas = atlas;
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.StageCardGap));
    }

    /// <summary>The cards as drawn now, top (next to fire) first.</summary>
    public IReadOnlyList<CardState> Cards
    {
        get
        {
            var list = new List<CardState>(_cards.Count);
            foreach (var card in _cards)
                list.Add(new CardState(card.Stage, card.Active, card.Title.Text, card.DeltaV.Text, card.TileCount, card.Fuel.Visible, card.Fuel.Value));
            return list;
        }
    }

    /// <summary>Updates the cards from the snapshot's rows: builds or removes cards when the stages change, otherwise only text and looks.</summary>
    public void Refresh(IReadOnlyList<StageStackRow>? rows)
    {
        var count = rows?.Count ?? 0;
        var changed = count != _cards.Count;
        for (var i = 0; i < count && !changed; i++)
            changed = _cards[i].Stage != rows![i].Stage;
        if (changed)
            Rebuild(rows);

        var fuelRow = StageStack.FuelBarRowIndex(rows);
        for (var i = 0; i < count; i++)
        {
            var row = rows![i];
            var card = _cards[i];
            card.DeltaV.Text = "Δv " + HudText.FormatStageDeltaV(row.DeltaVMetresPerSecond);
            if (card.Active != row.IsNextStageToFire)
            {
                card.Active = row.IsNextStageToFire;
                card.Panel.AddThemeStyleboxOverride("panel", CardStyle(card.Active));
            }
            card.Fuel.Visible = i == fuelRow;
            card.Fuel.Value = row.DeltaVFraction ?? row.FuelFraction; // plan 1540: the bar follows the Δv text
            SyncTiles(card, row);
        }
    }

    private void Rebuild(IReadOnlyList<StageStackRow>? rows)
    {
        // Plan 401: a staging removes a card (or adds one) and leaves the others as they were; the cards of the stages that are still there are kept (building all of them again was 15 ms).
        var kept = new Dictionary<int, Card>();
        foreach (var card in _cards)
            kept[card.Stage] = card;
        _cards.Clear();
        if (rows is null)
        {
            foreach (var old in kept.Values)
            {
                RemoveChild(old.Panel);
                old.Panel.QueueFree();
            }
            return;
        }
        foreach (var row in rows)
        {
            if (kept.Remove(row.Stage, out var existing))
            {
                _cards.Add(existing);
                MoveChild(existing.Panel, _cards.Count - 1);
                continue;
            }
            var card = new Card { Stage = row.Stage };
            card.Title = UiKit.Text(Periapsis.Data.Localization.OwnText.Get("#PERI_stg_title", row.Stage.ToString(System.Globalization.CultureInfo.InvariantCulture)), UiTheme.FontBody, UiTheme.Text);
            card.DeltaV = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
            card.Fuel = UiKit.Bar(0, UiTheme.ResourceTint("LiquidFuel"));
            card.Fuel.Visible = false;
            var left = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.StageTitleWidth), 0) };
            left.AddThemeConstantOverride("separation", 0);
            left.AddChild(card.Title);
            left.AddChild(card.DeltaV);
            left.AddChild(card.Fuel);
            card.Tiles = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            card.Tiles.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.TileGap));
            card.Tiles.AddThemeConstantOverride("v_separation", UiTheme.PxI(UiTheme.TileGap));
            var inner = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            inner.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
            inner.AddChild(left);
            inner.AddChild(card.Tiles);
            card.Panel = new PanelContainer
            {
                MouseFilter = MouseFilterEnum.Stop, // a click on a card must not reach the 3D view
                CustomMinimumSize = new Vector2(_cardWidth, UiTheme.Px(UiTheme.StageCardHeight)),
            };
            card.Panel.AddThemeStyleboxOverride("panel", CardStyle(false));
            card.Panel.AddChild(inner);
            AddChild(card.Panel);
            MoveChild(card.Panel, _cards.Count);
            _cards.Add(card);
        }
        foreach (var old in kept.Values)
        {
            RemoveChild(old.Panel);
            old.Panel.QueueFree();
        }
    }

    private static StyleBoxFlat CardStyle(bool active)
    {
        var box = UiKit.PanelStyle(active);
        box.ContentMarginTop = box.ContentMarginBottom = UiTheme.Px(UiTheme.Gap);
        return box;
    }

    private void SyncTiles(Card card, StageStackRow row)
    {
        var groups = row.IconGroups ?? System.Array.Empty<StageIconGroup>();
        var signature = new StringBuilder();
        foreach (var g in groups)
            signature.Append((int)g.Kind).Append(':').Append((int)g.EngineState).Append(':').Append((int)g.ChuteState).Append(':').Append(g.Count).Append(':').Append(g.Safety is { } sf ? (int)sf : -1).Append(';');
        var text = signature.ToString();
        if (text == card.Signature)
            return;
        card.Signature = text;
        card.TileCount = groups.Count;
        // Plan 401: the tiles are kept and updated (a staging changed the counts of most cards, and building some 80 tiles took 15 ms); only a missing tile is built and a spare one removed.
        for (var i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            if (i >= card.TileNodes.Count)
            {
                var made = BuildTile(g);
                card.Tiles.AddChild(made.Panel);
                card.TileNodes.Add(made);
                continue;
            }
            var tile = card.TileNodes[i];
            tile.Panel.TooltipText = g.Kind + (g.Count > 1 ? " x" + g.Count : "");
            if (tile.Kind != g.Kind)
            {
                tile.Kind = g.Kind;
                tile.Icon.Texture = _atlas.IconFor(g.Kind);
            }
            tile.Icon.Modulate = TintFor(g.EngineState, g.ChuteState, g.Safety);
            tile.Panel.TooltipText = g.Kind + (g.Count > 1 ? " x" + g.Count : "") + (g.Safety is { } tipSafety ? ": " + ParachuteSafety.SafetyText(tipSafety) : "");
            SetBadge(tile, g.Count);
        }
        for (var i = card.TileNodes.Count - 1; i >= groups.Count; i--)
        {
            var spare = card.TileNodes[i];
            card.Tiles.RemoveChild(spare.Panel);
            spare.Panel.QueueFree();
            card.TileNodes.RemoveAt(i);
        }
    }

    private static void SetBadge(TileNodes tile, int count)
    {
        if (count > 1)
        {
            if (tile.Badge is null)
            {
                tile.Badge = UiKit.Text("", UiTheme.FontTile, UiTheme.Text);
                tile.Badge.HorizontalAlignment = HorizontalAlignment.Right;
                tile.Badge.VerticalAlignment = VerticalAlignment.Bottom;
                tile.Panel.AddChild(tile.Badge);
            }
            tile.Badge.Text = "×" + count;
            tile.Badge.Visible = true;
        }
        else if (tile.Badge is not null)
        {
            tile.Panel.RemoveChild(tile.Badge);
            tile.Badge.QueueFree();
            tile.Badge = null;
        }
    }

    private sealed class TileNodes
    {
        public PanelContainer Panel = null!;
        public TextureRect Icon = null!;
        public Label? Badge;
        public StageIconKind Kind;
    }

    private TileNodes BuildTile(StageIconGroup group)
    {
        var tile = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TileSize), UiTheme.Px(UiTheme.TileSize)),
            TooltipText = group.Kind + (group.Count > 1 ? " x" + group.Count : ""),
        };
        tile.AddThemeStyleboxOverride("panel", UiKit.TileStyle());
        var icon = UiKit.Icon(_atlas.IconFor(group.Kind), UiTheme.TileSize - 6f, TintFor(group.EngineState, group.ChuteState, group.Safety));
        icon.StretchMode = TextureRect.StretchModeEnum.Scale;
        tile.AddChild(icon);
        var nodes = new TileNodes { Panel = tile, Icon = icon, Kind = group.Kind };
        SetBadge(nodes, group.Count);
        return nodes;
    }

    /// <summary>The icon tint of a state: an engine by its burn state, a chute by its phase (the Unity tile builder's rule).</summary>
    public static Color TintFor(EngineIconState engine, ChuteIconState chute, ChuteSafety? safety = null)
    {
        // Plan 693: a chute not yet out (stowed or armed) shows how safe it is to open now: green, yellow, red.
        if (engine == EngineIconState.NotFired && safety is { } s && chute is ChuteIconState.Stowed or ChuteIconState.Armed)
            return s switch { ChuteSafety.Risky => UiTheme.TintChuteRisky, ChuteSafety.Unsafe => UiTheme.TintChuteUnsafe, _ => UiTheme.TintChuteSafe };
        switch (engine)
        {
            case EngineIconState.Burning: return UiTheme.TintBurning;
            case EngineIconState.FiredIdle: return UiTheme.TintFiredIdle;
            case EngineIconState.Dry: return UiTheme.TintDry;
            default:
                return chute switch
                {
                    ChuteIconState.Armed => UiTheme.TintFiredIdle,
                    ChuteIconState.Open => UiTheme.TintChuteOpen,
                    ChuteIconState.Cut => UiTheme.TintDry,
                    _ => UiTheme.TintNotFired,
                };
        }
    }
}
