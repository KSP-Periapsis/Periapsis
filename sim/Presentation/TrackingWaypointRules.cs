// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>Plan 484: which survey waypoints the tracking station draws (the offered contracts' waypoints clutter it, as the install's own station does).</summary>
public enum WaypointFilter
{
    /// <summary>The waypoints of offered and accepted contracts.</summary>
    All,

    /// <summary>Only the waypoints of accepted contracts (the default).</summary>
    Accepted,

    /// <summary>None.</summary>
    Off,
}

/// <summary>Plan 484: the tracking station's waypoint rules, apart from the screen.</summary>
public static class TrackingWaypointRules
{
    /// <summary>The filter's words, in the order of <see cref="WaypointFilter"/>.</summary>
    public static string Label(WaypointFilter filter) => filter switch
    {
        WaypointFilter.All => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_wp_all"),
        WaypointFilter.Accepted => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_wp_accepted"),
        _ => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_wp_off"),
    };

    /// <summary>
    /// True when a waypoint is drawn: the filter lets it through, or its contract is the one that was chosen (<paramref name="highlighted"/>, from "View in tracking station" or a click on a waypoint): every
    /// waypoint of the chosen contract stays visible whatever the filter says.
    /// </summary>
    public static bool Visible(WaypointFilter filter, bool offered, bool highlighted) => highlighted || filter switch
    {
        WaypointFilter.All => true,
        WaypointFilter.Accepted => !offered,
        _ => false,
    };
}
