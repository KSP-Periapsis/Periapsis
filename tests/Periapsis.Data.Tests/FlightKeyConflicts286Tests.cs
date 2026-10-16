// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Settings;

namespace Periapsis.Data.Tests;

/// <summary>Plan 286: the actions a player can press in the flight scene (flight, camera and crew contexts; the debug toggles are the part viewer's and may share a letter) have distinct default keys.</summary>
public sealed class FlightKeyConflicts286Tests
{
    private static readonly string[] FlightContexts = { "flight", "camera", "crew" };

    [Fact]
    public void No_two_flight_scene_actions_share_a_default_key()
    {
        var byKey = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in InputActionCatalog.All.Where(a => FlightContexts.Contains(a.Context)))
        {
            if (!byKey.TryGetValue(action.DefaultKeyName, out var ids))
                byKey[action.DefaultKeyName] = ids = new List<string>();
            ids.Add(action.Id);
        }
        var clashes = byKey.Where(kv => kv.Value.Count > 1).Select(kv => kv.Key + ": " + string.Join(", ", kv.Value)).ToList();
        Assert.True(clashes.Count == 0, "shared default keys: " + string.Join("; ", clashes));
    }
}
