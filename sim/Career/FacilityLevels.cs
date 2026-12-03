// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Career;

/// <summary>
/// The levels of the nine buildings in one running game (plan 417, career step 03; replaces plan 310's one tier for the buildings). In a career game each building has its own level, saved in
/// <see cref="CareerState.FacilityLevels"/> and raised by <see cref="TryUpgrade"/> for funds; in sandbox and science every building is at one fixed level (the game's stored tier,
/// <see cref="GameInfo.FacilityTier"/>, the original's top level by default) and nothing is limited, upgraded or priced. A career game with no stored levels reads the stored tier for every
/// building (so a game made before this step looks as it did); a new career game is written with every building at level 1.
/// </summary>
public sealed class FacilityLevels
{
    private readonly string? _mode;
    private readonly CareerState? _state;
    private readonly int _fixedTier;
    private FacilityPrices _prices;
    private readonly FacilityLimitsTable? _limits;
    private readonly FundsAccount? _funds;
    private readonly System.Action? _save;
    private readonly System.Func<double>? _priceMultiplier;

    /// <param name="mode">The game's mode (<see cref="GameModeRules"/>).</param>
    /// <param name="state">The game's career state (levels are saved in it); null in sandbox and science.</param>
    /// <param name="fixedTier">The game's stored tier: every building's level where levels are not kept, and the level of a career game that has none stored.</param>
    /// <param name="prices">The install's upgrade prices.</param>
    /// <param name="funds">The account upgrades are paid from; null: upgrades are refused.</param>
    /// <param name="save">Called after each change so the head writes <c>career.json</c>.</param>
    /// <param name="limits">The limit figures; null reads <see cref="FacilityLimitsTable.Current"/> at each use.</param>
    /// <param name="priceMultiplier">The difficulty's funds-penalties multiplier (<see cref="GameDifficulty.FundsLossMultiplier"/>, read at each use); null is 1. Prices are shown and charged times it (plan 423).</param>
    public FacilityLevels(string? mode, CareerState? state, int fixedTier, FacilityPrices prices, FundsAccount? funds = null, System.Action? save = null, FacilityLimitsTable? limits = null, System.Func<double>? priceMultiplier = null)
    {
        _mode = mode;
        _state = state;
        _fixedTier = System.Math.Clamp(fixedTier, FacilityBuildings.MinLevel, FacilityBuildings.MaxLevel);
        _prices = prices;
        _funds = funds;
        _save = save;
        _limits = limits;
        _priceMultiplier = priceMultiplier;
    }

    private Dictionary<string, int>? _overrides;
    private System.Action? _saveOverrides;

    /// <summary>
    /// Plan 736: where a game with no levels of its own (sandbox, science) keeps the levels the debug window sets one by one: the map (read from the game, null for none yet) and what writes it back.
    /// Without this a <see cref="DebugSetLevel"/> there changes nothing.
    /// </summary>
    public void UseDebugOverrides(Dictionary<string, int>? overrides, System.Action save)
    {
        _overrides = overrides;
        _saveOverrides = save;
    }

    /// <summary>The map of debug levels in use (null when none were set); the head writes it into the game's <c>game.json</c>.</summary>
    public IReadOnlyDictionary<string, int>? DebugOverrides => _overrides;

    /// <summary>
    /// Plan 736, the debug window's level control: sets one building's level with no payment, in any game mode. A career game writes the level into <c>career.json</c> exactly as an upgrade
    /// does (<see cref="SetLevel"/>); a mode with no levels of its own stores it as an override of the game's one tier. Raises <see cref="Changed"/> when the level changed.
    /// </summary>
    public void DebugSetLevel(string building, int level)
    {
        if (!FacilityBuildings.IsUpgradable(building))
            return;
        if (Leveled)
        {
            SetLevel(building, level);
            return;
        }
        var clamped = System.Math.Clamp(level, FacilityBuildings.MinLevel, MaxLevelOf(building));
        var before = LevelOf(building);
        _overrides ??= new Dictionary<string, int>();
        _overrides[building] = clamped;
        _saveOverrides?.Invoke();
        if (clamped != before)
            Changed?.Invoke(building, clamped);
    }

    /// <summary>Raised after a building's level changed: the building and its new level.</summary>
    public event System.Action<string, int>? Changed;

    /// <summary>True when each building has its own level and the limits and upgrades apply: a career game with a state.</summary>
    public bool Leveled => _state is not null && GameModeRules.HasFacilityLevels(_mode);

    /// <summary>The limit figures in use.</summary>
    public FacilityLimitsTable Table
    {
        get
        {
            var baseTable = _limits ?? FacilityLimitsTable.Current;
            if (_hostLimitRows is null)
                return baseTable;
            if (!ReferenceEquals(baseTable, _mergedBase) || _merged is null)
            {
                _merged = baseTable.WithRows(_hostLimitRows);
                _mergedBase = baseTable;
            }
            return _merged;
        }
    }

    private IReadOnlyList<FacilityLimitRow>? _hostLimitRows;
    private FacilityLimitsTable? _merged, _mergedBase;

    /// <summary>
    /// Plan 2160: the limit rows a host's mod answers (<see cref="Periapsis.Sim.World.IExternalFacilityLevels.FacilityLimitRows"/>) replace the table's figures for the
    /// stats they name; every other stat keeps the table's. Null puts the table back.
    /// </summary>
    public void ReplaceLimitRows(IReadOnlyList<FacilityLimitRow>? rows)
    {
        _hostLimitRows = rows is { Count: > 0 } ? rows : null;
        _merged = null;
        _mergedBase = null;
    }

    /// <summary>Plan 2160: the host rows in use, or null.</summary>
    public IReadOnlyList<FacilityLimitRow>? HostLimitRows => _hostLimitRows;

    /// <summary>
    /// Plan 1666: how many levels the building has (the prices' count, which a facility-level mod sets per building; stock three). A node drawn at another
    /// building's level answers for that building.
    /// </summary>
    public int MaxLevelOf(string building) => _prices.LevelCount(FacilityBuildings.LevelSourceOf(building) ?? building);

    /// <summary>Plan 1898: the prices in use (the install's, or those a host's mod re-priced through <see cref="ReplacePrices"/>).</summary>
    public FacilityPrices Prices => _prices;

    /// <summary>
    /// Plan 1898: replaces the prices. Levels, limits and charges read them at each use, so an upgrade after this call costs and counts the new figures.
    /// </summary>
    public void ReplacePrices(FacilityPrices prices) => _prices = prices ?? throw new System.ArgumentNullException(nameof(prices));

    /// <summary>The stored tier (1 to 3) read on a building with its own level count, at the same fraction of the range (plan 1666).</summary>
    private int FixedLevelOf(string building) => FacilityPrices.FromStockLevel(_fixedTier, MaxLevelOf(building));

    /// <summary>
    /// The level (1 to the building's <see cref="MaxLevelOf"/>) of an upgradable building, or of a node that is drawn at another building's level
    /// (<see cref="FacilityBuildings.LevelSourceOf"/>); the stored tier for anything else.
    /// </summary>
    public int LevelOf(string building)
    {
        var source = FacilityBuildings.LevelSourceOf(building) ?? building;
        if (!Leveled)
            return _overrides is not null && _overrides.TryGetValue(source, out var forced) ? System.Math.Clamp(forced, FacilityBuildings.MinLevel, MaxLevelOf(source)) : FixedLevelOf(source);
        if (_state!.FacilityLevels is not { } stored)
            return FixedLevelOf(source);
        return stored.TryGetValue(source, out var level) ? System.Math.Clamp(level, FacilityBuildings.MinLevel, MaxLevelOf(source)) : FacilityBuildings.MinLevel;
    }

    /// <summary>
    /// Plan 1666: the stock level (1 to 3) the building is drawn and judged at by anything that knows only three (its model, its biomes): the level at the
    /// same fraction of the range. Equal to <see cref="LevelOf"/> for a three-level building.
    /// </summary>
    public int StockLevelOf(string building) => FacilityPrices.ToStockLevel(LevelOf(building), MaxLevelOf(building));

    /// <summary>What a building's level allows: the table's figures in a career game, no limit at all elsewhere.</summary>
    public FacilityLimits LimitsOf(string building) => Leveled ? Table.For(building, LevelOf(building)) : FacilityLimits.None;

    /// <summary>The limits of the level after the building's current one, or null at the top level (or where levels are not kept).</summary>
    public FacilityLimits? NextLimitsOf(string building) => Leveled && LevelOf(building) < MaxLevelOf(building) ? Table.For(building, LevelOf(building) + 1) : null;

    /// <summary>True when the building is at its top level.</summary>
    public bool IsMaxLevel(string building) => LevelOf(building) >= MaxLevelOf(building);

    /// <summary>What an upgrade of the building costs now, or null at the top level, where levels are not kept, or where the install gave no price.</summary>
    public double? UpgradeCost(string building) => UpgradeBasePrice(building) is { } b ? b * (_priceMultiplier?.Invoke() ?? 1.0) : null;

    /// <summary>The install's price of the next level before the funds-penalties multiplier (the Normal-difficulty price), or null as for <see cref="UpgradeCost"/>.</summary>
    public double? UpgradeBasePrice(string building) => Leveled && !IsMaxLevel(building) ? _prices.UpgradeCost(building, LevelOf(building) + 1) : null;

    /// <summary>Why the building cannot be upgraded now, or null when it can.</summary>
    public string? UpgradeRefusal(string building)
    {
        var name = HubFacilityRules.DisplayName(building);
        if (!Leveled)
            return "Buildings are not upgraded in this game mode.";
        if (!FacilityBuildings.IsUpgradable(building))
            return name + " cannot be upgraded.";
        if (IsMaxLevel(building))
            return name + " is fully upgraded.";
        if (UpgradeCost(building) is not { } cost)
            return "The price of this upgrade is not known.";
        if (_funds is null)
            return "There are no funds to pay with.";
        if (!_funds.CanAfford(cost))
            return "Not enough funds to upgrade " + name + ": it costs " + Money(cost) + " and " + Money(_funds.Balance) + " is in hand.";
        return null;
    }

    /// <summary>Buys the next level of the building: takes its price from the funds and raises the level at once. Returns null, or why not (nothing is taken).</summary>
    public string? TryUpgrade(string building)
    {
        if (UpgradeRefusal(building) is { } refusal)
            return refusal;
        var cost = UpgradeCost(building)!.Value;
        if (!_funds!.TrySpend(cost, FundsReason.Facility))
            return "Not enough funds.";
        SetLevel(building, LevelOf(building) + 1);
        Upgraded?.Invoke(building, cost);
        return null;
    }

    /// <summary>Plan 424: raised after a paid upgrade with the building and the price taken (a strategy's discount carries its price in reputation).</summary>
    public event System.Action<string, double>? Upgraded;

    /// <summary>Sets a building's level with no payment (the debug cheat and a game's creation). Ignored where levels are not kept.</summary>
    public void SetLevel(string building, int level)
    {
        if (!Leveled || !FacilityBuildings.IsUpgradable(building))
            return;
        var clamped = System.Math.Clamp(level, FacilityBuildings.MinLevel, MaxLevelOf(building));
        var before = LevelOf(building);
        Materialise();
        _state!.FacilityLevels![building] = clamped;
        _save?.Invoke();
        if (clamped != before)
            Changed?.Invoke(building, clamped);
    }

    /// <summary>Writes every building's current level into the state, so a stored map exists from now on (a game with none keeps reading the stored tier until its first change).</summary>
    private void Materialise()
    {
        if (_state!.FacilityLevels is not null)
            return;
        var map = new Dictionary<string, int>();
        foreach (var building in FacilityBuildings.All)
            map[building] = FixedLevelOf(building);
        _state.FacilityLevels = map;
    }

    /// <summary>"1,234 funds".</summary>
    public static string Money(double amount) => Periapsis.Data.Localization.OwnText.Get("#PERI_mc_x_funds", amount.ToString("N0", CultureInfo.InvariantCulture));
}
