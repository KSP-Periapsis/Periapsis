// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Curves;

namespace Periapsis.Sim.Resources;

/// <summary>One intake part's gathering figures and the inventory tank that holds what it gathers (plan 091).</summary>
/// <param name="TankIndex">Index in <see cref="ResourceInventory.Tanks"/> of the part's own intake-air tank.</param>
/// <param name="Area">The <c>area</c> key of <c>ModuleResourceIntake</c>.</param>
/// <param name="IntakeSpeed">The <c>intakeSpeed</c> key, m/s.</param>
/// <param name="MachCurve">The <c>machCurve</c> node, or null (factor 1).</param>
public sealed record IntakeEntry(int TankIndex, double Area, double IntakeSpeed, HermiteCurve? MachCurve);

/// <summary>
/// Intake air production (plan 091). Pure: an inventory, the intakes and the air in, an inventory out.
/// </summary>
/// <remarks>
/// Everything here is <c>[H]</c>: the part files give the keys (<c>area</c>, <c>intakeSpeed</c>, <c>machCurve</c>) and
/// their values, not the formula. The rule is the simplest one consistent with them and with the stock plane: units per
/// second are <c>K · area · ρ · (airspeed + intakeSpeed) · machCurve(Mach)</c>, which is proportional to the mass of air
/// swept through the opening and still gathers some at rest (the <c>intakeSpeed</c> term). Orientation and angle of
/// attack are ignored. Every atmosphere is treated as breathable: the part files carry <c>checkForOxygen = true</c> on 12
/// of 12 intakes, but no body data this repository reads carries an oxygen flag, so there is nothing to test it against.
/// <para><b>The two rules to change together (plan 369, open question).</b> Supply is <see cref="K"/> and <see cref="UnitsPerSecond"/>; draw is the engine's
/// propellant flow times its jet scale (<c>PoweredPhysics</c>, the <c>IntakeAir</c> entry of the propellant mix), so draw falls with the same
/// <c>atmCurve</c> as supply and the buffer stays full. Whether the original's intake air drains toward 0 before the flame-out is not known (the owner
/// is to observe it). The buffer is not shown to the player (plan 369: the resources window shows a "Jet air" row instead); a later observation
/// changes <see cref="K"/> and the draw rule here, nothing else.</para>
/// </remarks>
public static class IntakeAir
{
    /// <summary>The resource all stock intakes gather; a byte-matched literal.</summary>
    public const string ResourceName = "IntakeAir";

    /// <summary>
    /// The scale between the config's <c>area · ρ · (airspeed + intakeSpeed)</c> and units of air per second. <c>[H]</c>,
    /// calibrated, not observed: the stock plane (2 shock-cone intakes, <c>area</c> 0.0075,
    /// <c>intakeSpeed</c> 5; two 130 kN, Isp 4000 s turbofans at <c>IntakeAir</c> ratio 8) needs
    /// <c>2 · 8 · 130000 / (4000 · 9.80665) / 5 kg per unit = 10.6</c> units/s at full throttle. Standing at rest at sea
    /// level (ρ 1.225) the rule gives <c>K · 2 · 0.0075 · 1.225 · 5 = 0.0919 K</c> units/s, so 120 is the smallest round
    /// value that lets it stand on the runway and hold full thrust (supply 11.0 against demand 10.6). A later
    /// observation of the original replaces this constant and the formula in <see cref="UnitsPerSecond"/>.
    /// </summary>
    public const double K = 120.0;

    /// <summary>Units per second one intake gathers in <paramref name="air"/>; 0 without air.</summary>
    public static double UnitsPerSecond(IntakeEntry intake, AirState air)
    {
        if (air.Density <= 0)
            return 0;
        var mach = intake.MachCurve?.Evaluate(air.Mach) ?? 1.0;
        return System.Math.Max(0.0, K * intake.Area * air.Density * (air.Airspeed + intake.IntakeSpeed) * mach);
    }

    /// <summary>Units per second all <paramref name="intakes"/> gather together (uncapped by tank space).</summary>
    public static double TotalUnitsPerSecond(IReadOnlyList<IntakeEntry> intakes, AirState air)
    {
        var sum = 0.0;
        foreach (var i in intakes)
            sum += UnitsPerSecond(i, air);
        return sum;
    }

    /// <summary>
    /// The inventory with each intake's own tank raised by its production over <paramref name="deltaTime"/>, capped at the
    /// tank's capacity. The same instance when nothing changes (no air, no intakes, full tanks).
    /// </summary>
    public static ResourceInventory Produce(
        ResourceInventory inventory, IReadOnlyList<IntakeEntry> intakes, AirState air, double deltaTime)
    {
        if (intakes.Count == 0 || deltaTime <= 0 || air.Density <= 0)
            return inventory;

        ResourceTank[]? tanks = null;
        foreach (var intake in intakes)
        {
            if (intake.TankIndex < 0 || intake.TankIndex >= inventory.Tanks.Count)
                continue;
            var tank = (tanks ?? (IReadOnlyList<ResourceTank>)inventory.Tanks)[intake.TankIndex];
            var raised = tank.WithAmount(tank.Amount + UnitsPerSecond(intake, air) * deltaTime);
            if (raised.Amount <= tank.Amount)
                continue;
            tanks ??= inventory.Tanks.ToArray();
            tanks[intake.TankIndex] = raised;
        }

        return tanks is null ? inventory : inventory.WithTanks(tanks);
    }

    /// <summary>The inventory with every <see cref="ResourceName"/> tank full (the harness's unlimited-propellant mode).</summary>
    public static ResourceInventory Fill(ResourceInventory inventory)
    {
        ResourceTank[]? tanks = null;
        for (var i = 0; i < inventory.Tanks.Count; i++)
        {
            var t = inventory.Tanks[i];
            if (t.Definition.Name != ResourceName || t.Amount >= t.MaxAmount)
                continue;
            tanks ??= inventory.Tanks.ToArray();
            tanks[i] = t.WithAmount(t.MaxAmount);
        }
        return tanks is null ? inventory : inventory.WithTanks(tanks);
    }
}
