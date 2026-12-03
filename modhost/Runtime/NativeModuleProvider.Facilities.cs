// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Career;
using Periapsis.Sim.World;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1898: the space centre's upgradable buildings as stand-in objects (<c>Upgradeables.UpgradeableFacility</c>), one per building of
/// <see cref="FacilityBuildings.All"/>. A building-levels mod (Custom Barn Kit) finds them in its space-centre addon and sets each one's level costs and
/// level count from its own config; the career then reads those figures back (<see cref="IExternalFacilityLevels"/>).
/// </summary>
public sealed partial class NativeModuleProvider : IExternalFacilityLevels
{
    private readonly Dictionary<string, Upgradeables.UpgradeableFacility> _buildingObjects = new(StringComparer.Ordinal);

    /// <summary>
    /// Plan 1898: makes the buildings' stand-in objects (once; an object the world has destroyed is made again) and sets each one's current level from the
    /// head's levels (<c>ScenarioUpgradeableFacilities.PeriapsisLevels</c>, 1 to 3, read as the stock level 0 to 2). Called before the space centre's addons
    /// start, so an addon's <c>FindObjectsOfType</c> sees them. Their id is the stock form <c>SpaceCenter/&lt;building&gt;</c>.
    /// </summary>
    private void EnsureSpaceCentreBuildings()
    {
        foreach (var building in FacilityBuildings.All)
        {
            if (!_buildingObjects.TryGetValue(building, out var facility) || facility == null)
            {
                var go = new GameObject(building);
                facility = go.AddComponent<Upgradeables.UpgradeableFacility>();
                facility.id = "SpaceCenter/" + building;
                _buildingObjects[building] = facility;
            }
            if (ScenarioUpgradeableFacilities.PeriapsisLevels.TryGetValue(building, out var level))
                facility.setLevel(level - 1);
            // The stock registration: the building's saved node lists its live objects (a mod's addon reads them from there, as well as by a scene search).
            if (!ScenarioUpgradeableFacilities.protoUpgradeables.TryGetValue(facility.id, out var proto))
                ScenarioUpgradeableFacilities.protoUpgradeables[facility.id] = proto = new ScenarioUpgradeableFacilities.ProtoUpgradeable();
            proto.facilityRefs.RemoveAll(f => f == null);
            if (!proto.facilityRefs.Contains(facility))
                proto.facilityRefs.Add(facility);
        }
    }

    /// <summary>
    /// Plan 1898: the upgrade cost of each level of each building the space centre's stand-in objects carry, by roster name (index = level - 1). A building
    /// with no level above the first priced is left out, so the career keeps its install figures for it. Null when none is priced.
    /// </summary>
    public IReadOnlyDictionary<string, double[]>? FacilityCosts()
    {
        var costs = new Dictionary<string, double[]>(StringComparer.Ordinal);
        foreach (var pair in _buildingObjects)
        {
            if (pair.Value == null || pair.Value.UpgradeLevels is not { Length: >= 2 } levels)
                continue;
            var list = new double[levels.Length];
            var priced = false;
            for (var i = 0; i < list.Length; i++)
            {
                list[i] = levels[i] == null ? 0.0 : levels[i].levelCost;
                if (i > 0 && list[i] > 0.0)
                    priced = true;
            }
            if (priced)
                costs[pair.Key] = list;
        }
        return costs.Count == 0 ? null : costs;
    }
}
