// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 793: the place a contract asks for (biome and situation) as a raster for the map and tracking station overlay.</summary>
public sealed partial class DemoFreePlaySession
{
    private readonly Dictionary<ContractArea, Task<ContractAreaMap?>> _contractAreaMaps = new();

    /// <summary>The place of contract <paramref name="contractId"/> (offered or accepted), or null when the contract is gone or asks for no place.</summary>
    public ContractArea? ContractAreaOf(int contractId) =>
        ContractsActive && Contracts!.Book.Find(contractId) is { IsAlive: true } contract ? ContractArea.Of(contract) : null;

    /// <summary>Plan 805: the accepted contracts that ask for a place, in book order (id and title), for the flight map's choice of which area to show.</summary>
    public List<(int Id, string Title)> ActiveContractsWithArea()
    {
        var list = new List<(int Id, string Title)>();
        if (!ContractsActive)
            return list;
        foreach (var contract in Contracts!.Active)
        {
            if (contract.IsAlive && ContractArea.Of(contract) is not null)
                list.Add((contract.Id, MissionControl.TitleOf(contract)));
        }
        return list;
    }

    /// <summary>
    /// The raster of a place, made once on a worker thread and kept for the session (a place is the same until the game ends). The task completes with null when the body has no biome map or no biome of that name;
    /// callers poll <see cref="Task.IsCompleted"/> each frame and never wait.
    /// </summary>
    public Task<ContractAreaMap?> ContractAreaMapTask(ContractArea area)
    {
        lock (_contractAreaMaps)
        {
            if (_contractAreaMaps.TryGetValue(area, out var existing))
                return existing;
            var sampler = ElevationSampler;
            var biomes = _biomes;
            var bodyId = BodyNamed(area.Body) is { } body ? body.Id : -1;
            var radius = BodyNamed(area.Body)?.EquatorialRadius ?? 0.0;
            var task = area.Discs is not null
                ? Task.FromResult(ContractAreaMap.BuildDiscs(area, radius))
                : sampler is null || biomes is null || bodyId < 0
                ? Task.FromResult<ContractAreaMap?>(null)
                : Task.Run(() => ContractAreaMap.Build(sampler, biomes, bodyId, area));
            _contractAreaMaps[area] = task;
            return task;
        }
    }
}
