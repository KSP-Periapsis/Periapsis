// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>
/// The map camera's rules in sim metres, engine-free (plan 269): the zoom limits per mode and focus, what the camera distance becomes when the map is entered
/// and left, the wheel step and the focus cycle order. Moved out of the Unity head's <c>SolarSystemCamera</c>, which calls it; the Godot map camera calls it too.
/// </summary>
public static class MapCameraRules
{
    /// <summary>The map's display scale: display units per metre while the map is shown.</summary>
    public const double MapDisplayFactor = 1e-6;

    /// <summary>Camera distance on a craft sitting on the pad.</summary>
    public const double PadLaunchOrbitMetres = 100.0;

    /// <summary>Flight 1:1: do not zoom out past this.</summary>
    public const double FlightMaxOrbitMetres = 30_000.0;

    /// <summary>Map view: do not zoom in closer than this.</summary>
    public const double MapMinOrbitMetres = 700_000.0;

    /// <summary>Closest zoom on a craft outside the map.</summary>
    public const double CraftMinZoomMetres = 5.0;

    /// <summary>Farthest zoom of the map or of a body view.</summary>
    public const double OrbitMaxMetres = 1e12;

    /// <summary>Closest zoom: in the map <see cref="MapMinOrbitMetres"/>; on a craft <see cref="CraftMinZoomMetres"/>; on a body 1.2 radii (never the crust); else 1 m.</summary>
    public static double OrbitMinMetres(bool mapView, bool hasCraftFocus, double nearbyRadiusMetres)
    {
        if (mapView)
            return MapMinOrbitMetres;
        if (hasCraftFocus)
            return CraftMinZoomMetres;
        if (nearbyRadiusMetres > 0.0)
            return nearbyRadiusMetres * 1.2;
        return 1.0;
    }

    /// <summary>Farthest zoom: <see cref="OrbitMaxMetres"/> in the map or on a body, <see cref="FlightMaxOrbitMetres"/> on a craft.</summary>
    public static double OrbitMaxMetresForMode(bool mapView, bool hasCraftFocus) =>
        mapView || !hasCraftFocus ? OrbitMaxMetres : FlightMaxOrbitMetres;

    /// <summary>A camera distance held inside the limits (NaN or infinity becomes the closest).</summary>
    public static double ClampOrbitMetres(double orbitMetres, bool mapView, bool hasCraftFocus, double nearbyRadiusMetres)
    {
        var min = OrbitMinMetres(mapView, hasCraftFocus, nearbyRadiusMetres);
        var max = OrbitMaxMetresForMode(mapView, hasCraftFocus);
        return double.IsNaN(orbitMetres) || double.IsInfinity(orbitMetres) ? min : Clamp(orbitMetres, min, max);
    }

    /// <summary>The camera distance the map is entered at: the canonical framing of the nearby body, inside the map limits.</summary>
    public static double MapEntryOrbitMetres(double nearbyRadiusMetres) =>
        Clamp(
            CloseUpFactor.MapOrbitMetres(nearbyRadiusMetres),
            OrbitMinMetres(true, true, nearbyRadiusMetres),
            OrbitMaxMetresForMode(true, true));

    /// <summary>The camera distance the map is left at: the one saved on entering (the pad distance when none), inside the craft limits.</summary>
    public static double MapExitOrbitMetres(double? savedOrbitMetres, double nearbyRadiusMetres) =>
        Clamp(
            savedOrbitMetres ?? PadLaunchOrbitMetres,
            OrbitMinMetres(false, true, nearbyRadiusMetres),
            OrbitMaxMetresForMode(false, true));

    /// <summary>The farthest a focused body is framed from, in its radii: farther out the body is a dot.</summary>
    public const double FocusBodyFarthestRadii = 40.0;

    /// <summary>
    /// The camera distance after focusing a body in the map: the current one held between the canonical framing of its radius (never inside it) and
    /// <see cref="FocusBodyFarthestRadii"/> radii, so a tab from the star's view to a moon does not leave the moon a dot. The Unity head keeps the distance as it is.
    /// </summary>
    public static double FocusBodyOrbitMetres(double currentOrbitMetres, double bodyRadiusMetres)
    {
        if (bodyRadiusMetres <= 0.0)
            return currentOrbitMetres;
        var near = CloseUpFactor.MapOrbitMetres(bodyRadiusMetres);
        var far = System.Math.Max(near, FocusBodyFarthestRadii * bodyRadiusMetres);
        return Clamp(currentOrbitMetres, near, far);
    }

    /// <summary>Fraction of the distance one wheel notch changes: a flat 12 % on a craft; on a body 2 % scaled down for display distances under 10 (heightmap work).</summary>
    public static double WheelStepFraction(bool hasCraftFocus, double displayDistance) =>
        hasCraftFocus ? 0.12 : 0.02 * Clamp(displayDistance, 0.01, 10.0) / 10.0;

    /// <summary>The multiplier for one wheel notch; <paramref name="scrollSign"/> is +1 (in: smaller) or -1.</summary>
    public static double WheelZoomMultiplier(bool hasCraftFocus, double displayDistance, double scrollSign) =>
        1.0 - WheelStepFraction(hasCraftFocus, displayDistance) * System.Math.Sign(scrollSign);

    // ---- Focus cycle: every body in world order, then every craft, then "none" ---------------------------------------------------

    /// <summary>The slot count of the cycle: bodies, crafts and one none slot.</summary>
    public static int FocusSlotCount(int bodyCount, int craftCount) => bodyCount + craftCount + 1;

    /// <summary>The slot of the current focus: the craft's, else the body's position in the body list, else the last (none) slot.</summary>
    public static int CurrentFocusSlot(int focusVesselIndex, int focusBodyIndex, int bodyCount, int craftCount)
    {
        if (focusVesselIndex >= 0)
            return bodyCount + System.Math.Clamp(focusVesselIndex, 0, System.Math.Max(0, craftCount - 1));
        if (focusBodyIndex >= 0)
            return focusBodyIndex;
        return bodyCount + craftCount;
    }

    /// <summary>The slot after <paramref name="current"/> in <paramref name="direction"/> (+1 / -1), wrapping.</summary>
    public static int NextFocusSlot(int current, int direction, int bodyCount, int craftCount)
    {
        var n = FocusSlotCount(bodyCount, craftCount);
        var next = (current + direction) % n;
        return next < 0 ? next + n : next;
    }

    /// <summary>Reads a slot: a body index, a craft index, or none (both -1).</summary>
    public static void ResolveFocusSlot(int slot, int bodyCount, int craftCount, out int bodyIndex, out int craftIndex)
    {
        bodyIndex = -1;
        craftIndex = -1;
        if (slot < bodyCount)
            bodyIndex = slot;
        else if (slot < bodyCount + craftCount)
            craftIndex = slot - bodyCount;
    }

    private static double Clamp(double value, double a, double b)
    {
        var lo = a <= b ? a : b;
        var hi = a <= b ? b : a;
        return value < lo ? lo : value > hi ? hi : value;
    }
}
