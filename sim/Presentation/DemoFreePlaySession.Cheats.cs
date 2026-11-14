// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>Plan 1679: the debug window's cheats for this session (unlimited electricity and propellant, no heating).</summary>
    public CheatOptions Cheats { get; } = new();

    /// <summary>Plan 1679: fills every tank the resource cheats keep full, on every craft. Runs before and after a step, only while a resource cheat is on.</summary>
    private void ApplyResourceCheats()
    {
        if (!Cheats.AnyResource)
            return;
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (World.Vessels[i].Inventory is not { } inventory)
                continue;
            var tanks = inventory.Tanks;
            ResourceTank[]? copy = null;
            for (var t = 0; t < tanks.Count; t++)
            {
                var tank = tanks[t];
                if (tank.MaxAmount - tank.Amount <= 1e-12 || !Cheats.Refills(tank.Definition.Name))
                    continue;
                copy ??= System.Linq.Enumerable.ToArray(tanks);
                copy[t] = tank.WithAmount(tank.MaxAmount);
            }
            if (copy is not null)
                World.ReplaceInventory(i, inventory.WithTanks(copy));
        }
    }
}
