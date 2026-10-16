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
            card.Fuel.Value = row.FuelFraction;
            SyncTiles(card, row);
        }
    }

    private void Rebuild(IReadOnlyList<StageStackRow>? rows)
    {
        foreach (var card in _cards)
        {
            RemoveChild(card.Panel);
            card.Panel.QueueFree();
        }
        _cards.Clear();
        if (rows is null)
            return;
        foreach (var row in rows)
        {
            var card = new Card { Stage = row.Stage };
            card.Title = UiKit.Text("Stage " + row.Stage, UiTheme.FontBody, UiTheme.Text);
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
            _cards.Add(card);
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
            signature.Append((int)g.Kind).Append(':').Append((int)g.EngineState).Append(':').Append((int)g.ChuteState).Append(':').Append(g.Count).Append(';');
        var text = signature.ToString();
        if (text == card.Signature)
            return;
        card.Signature = text;
        card.TileCount = groups.Count;
        foreach (var child in card.Tiles.GetChildren())
        {
            card.Tiles.RemoveChild(child);
            child.QueueFree();
        }
        foreach (var g in groups)
            card.Tiles.AddChild(BuildTile(g));
    }

    private Control BuildTile(StageIconGroup group)
    {
        var tile = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TileSize), UiTheme.Px(UiTheme.TileSize)),
            TooltipText = group.Kind + (group.Count > 1 ? " x" + group.Count : ""),
        };
        tile.AddThemeStyleboxOverride("panel", UiKit.TileStyle());
        var icon = UiKit.Icon(_atlas.IconFor(group.Kind), UiTheme.TileSize - 6f, TintFor(group.EngineState, group.ChuteState));
        icon.StretchMode = TextureRect.StretchModeEnum.Scale;
        tile.AddChild(icon);
        if (group.Count > 1)
        {
            var badge = UiKit.Text("×" + group.Count, UiTheme.FontTile, UiTheme.Text);
            badge.HorizontalAlignment = HorizontalAlignment.Right;
            badge.VerticalAlignment = VerticalAlignment.Bottom;
            tile.AddChild(badge);
        }
        return tile;
    }

    /// <summary>The icon tint of a state: an engine by its burn state, a chute by its phase (the Unity tile builder's rule).</summary>
    public static Color TintFor(EngineIconState engine, ChuteIconState chute)
    {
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
