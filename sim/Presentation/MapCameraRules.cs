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

    /// <summary>Plan 1310: closest zoom on a focused craft in the map, in metres (a craft is tiny; the old 700 km floor kept a craft at a small moon far out while the moon itself zoomed to 1.05 radii). 20 m is 2e-5 display units; the camera's near plane follows the distance.</summary>
    public const double MapCraftMinZoomMetres = 20.0;

    /// <summary>Plan 342: closest zoom on a focused body in the map, in its radii from the centre (a small moon then fills most of the screen).</summary>
    public const double MapBodyMinRadii = 1.05; // plan 508: was 1.5; a contract's marker on the ground could not be read from 1.5 radii

    /// <summary>Closest zoom on a craft outside the map.</summary>
    public const double CraftMinZoomMetres = 5.0;

    /// <summary>Farthest zoom of the map or of a body view.</summary>
    public const double OrbitMaxMetres = 1e12;

    /// <summary>Closest zoom: in the map <see cref="MapMinOrbitMetres"/> on a craft (or with no radius known), <see cref="MapBodyMinRadii"/> radii on a body (plan 342); on a craft <see cref="CraftMinZoomMetres"/>; on a body 1.2 radii (never the crust); else 1 m.</summary>
    public static double OrbitMinMetres(bool mapView, bool hasCraftFocus, double nearbyRadiusMetres)
    {
        if (mapView)
        {
            if (hasCraftFocus)
                return MapCraftMinZoomMetres;
            return nearbyRadiusMetres > 0.0 ? nearbyRadiusMetres * MapBodyMinRadii : MapMinOrbitMetres;
        }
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

    /// <summary>Plan 548: the share of the camera's half field of view the farthest waypoint may take when waypoints are framed (the rest is margin, and room for the station's side panels). [H]</summary>
    public const double WaypointFrameFillFraction = 0.65;

    /// <summary>The farthest the framing of waypoints goes, in radii.</summary>
    public const double WaypointFrameFarthestRadii = 8.0;

    /// <summary>
    /// Plan 548: the camera distance, in the body's radii from its centre, that shows every waypoint when the camera looks at the middle of them: a point <paramref name="spreadRadians"/> of arc from the middle
    /// appears <see cref="WaypointFrameFillFraction"/> of the half field of view <paramref name="halfFovRadians"/> from the screen centre (the point's angle seen from distance d is atan(sin s / (d - cos s))).
    /// Never closer than <paramref name="nearestRadii"/>, never past <see cref="WaypointFrameFarthestRadii"/>.
    /// </summary>
    public static double WaypointFrameRadii(double spreadRadians, double halfFovRadians, double nearestRadii)
    {
        var s = System.Math.Clamp(spreadRadians, 0.0, System.Math.PI);
        var allowed = System.Math.Tan(halfFovRadians * WaypointFrameFillFraction);
        var radii = System.Math.Cos(s) + (System.Math.Sin(s) / allowed);
        radii = System.Math.Clamp(radii, nearestRadii, WaypointFrameFarthestRadii);
        // A spread past the horizon of the chosen distance (sites on opposite sides of the globe) cannot all show: frame the whole globe from the farthest.
        return radii * System.Math.Cos(s) <= 1.0 && s > 0.5 ? WaypointFrameFarthestRadii : radii;
    }

    /// <summary>Plan 342: fraction of the distance one wheel notch removes on a body or in the open map: a flat 18 %, so system view to a small moon takes a dozen notches at most.</summary>
    public const double BodyWheelStepFraction = 0.18;

    /// <summary>Fraction of the distance one wheel notch changes: a flat 12 % on a craft, <see cref="BodyWheelStepFraction"/> otherwise (plan 342; was 2 % scaled down near the body).</summary>
    public static double WheelStepFraction(bool hasCraftFocus, double displayDistance) =>
        hasCraftFocus ? 0.12 : BodyWheelStepFraction;

    /// <summary>
    /// The multiplier for one wheel notch; <paramref name="scrollSign"/> is +1 (in: smaller) or -1. On a craft the step is linear (0.88 in, 1.12 out); on a body it is
    /// logarithmic, out being the exact inverse of in, so a notch in and a notch out return to the same distance (plan 342).
    /// </summary>
    public static double WheelZoomMultiplier(bool hasCraftFocus, double displayDistance, double scrollSign)
    {
        var fraction = WheelStepFraction(hasCraftFocus, displayDistance);
        var sign = System.Math.Sign(scrollSign);
        if (hasCraftFocus)
            return 1.0 - fraction * sign;
        return sign > 0 ? 1.0 - fraction : sign < 0 ? 1.0 / (1.0 - fraction) : 1.0;
    }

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

    // ---- Focus keys and clicks (plan 308): Tab, the keyboard zoom and the double click, for the flight camera of either head ----------

    /// <summary>What the camera is focused on: a craft (its index in the world), else a body (its id), else nothing (both -1).</summary>
    public readonly record struct CameraFocus(int VesselIndex, int BodyId)
    {
        /// <summary>No focus: the camera stays on the last body.</summary>
        public static CameraFocus None => new(-1, -1);

        /// <summary>A craft.</summary>
        public static CameraFocus OnCraft(int vesselIndex) => new(vesselIndex, -1);

        /// <summary>A body.</summary>
        public static CameraFocus OnBody(int bodyId) => new(-1, bodyId);

        /// <summary>True while a craft is focused.</summary>
        public bool HasCraft => VesselIndex >= 0;
    }

    /// <summary>
    /// The focus after one Tab (<paramref name="direction"/> +1) or Shift+Tab (-1): every body in <paramref name="bodyIds"/> order, then every craft, then none, wrapping
    /// (the slot rules above). A focused body the list does not hold counts as none.
    /// </summary>
    public static CameraFocus CycleFocus(CameraFocus current, int direction, System.Collections.Generic.IReadOnlyList<int> bodyIds, int craftCount)
    {
        var bodyIndex = -1;
        if (current.VesselIndex < 0 && current.BodyId >= 0)
        {
            for (var i = 0; i < bodyIds.Count; i++)
            {
                if (bodyIds[i] == current.BodyId)
                {
                    bodyIndex = i;
                    break;
                }
            }
        }
        var slot = CurrentFocusSlot(current.VesselIndex, bodyIndex, bodyIds.Count, craftCount);
        var next = NextFocusSlot(slot, direction, bodyIds.Count, craftCount);
        ResolveFocusSlot(next, bodyIds.Count, craftCount, out var body, out var craft);
        return body >= 0 ? CameraFocus.OnBody(bodyIds[body]) : craft >= 0 ? CameraFocus.OnCraft(craft) : CameraFocus.None;
    }

    /// <summary>Zoom speed of the PageUp and PageDown keys: the fraction of the distance per second at full rate.</summary>
    public const double KeyboardZoomSpeed = 2.5;

    /// <summary>
    /// The distance multiplier of one frame of the zoom keys: <paramref name="zoomDirection"/> is -1 (zoom in, PageUp), +1 (out, PageDown) or 0 (both or neither).
    /// A craft zooms at full rate; a body slows down inside 5 display units (heightmap work), as the wheel does.
    /// </summary>
    public static double KeyboardZoomMultiplier(double zoomDirection, double deltaSeconds, bool hasCraftFocus, double displayDistance)
    {
        var rate = hasCraftFocus ? 1.0 : System.Math.Min(displayDistance / 5.0, 1.0);
        return 1.0 + zoomDirection * KeyboardZoomSpeed * deltaSeconds * rate;
    }

    /// <summary>The farthest from a double click a body or craft may sit on screen and still be the one focused, in pixels.</summary>
    public const double FocusClickPixels = 40.0;

    /// <summary>Plan 705: a body whose disc radius is at least this fraction of the view height is seen up close and gets no name on hover.</summary>
    public const double HoverNameMaxRadiusFraction = 0.25;

    /// <summary>Plan 705: whether pointing at a body shows its name: only while the body is seen from afar (its disc radius under <see cref="HoverNameMaxRadiusFraction"/> of the view height).</summary>
    public static bool HoverNameAllowed(double radiusPixels, double viewHeightPixels) => radiusPixels < HoverNameMaxRadiusFraction * viewHeightPixels;

    /// <summary>Longest time between the two clicks of a double click, in seconds.</summary>
    public const double DoubleClickSeconds = 0.35;

    /// <summary>Longest distance between the two clicks of a double click, in pixels.</summary>
    public const double DoubleClickPixels = 12.0;

    /// <summary>One thing a double click may focus, and where it is on screen (a craft's index or a body's id, the other -1).</summary>
    public readonly record struct FocusCandidate(int VesselIndex, int BodyId, double ScreenX, double ScreenY);

    /// <summary>The candidate nearest to a click, within <paramref name="tolerancePixels"/>; null when none is. Compares screen positions, so a small far body is as easy to hit as a large one.</summary>
    public static FocusCandidate? NearestFocusCandidate(System.Collections.Generic.IReadOnlyList<FocusCandidate> candidates, double clickX, double clickY, double tolerancePixels)
    {
        FocusCandidate? best = null;
        var bestSquared = tolerancePixels * tolerancePixels;
        foreach (var c in candidates)
        {
            var dx = c.ScreenX - clickX;
            var dy = c.ScreenY - clickY;
            var squared = dx * dx + dy * dy;
            if (squared <= bestSquared)
            {
                bestSquared = squared;
                best = c;
            }
        }
        return best;
    }

    private static double Clamp(double value, double a, double b)
    {
        var lo = a <= b ? a : b;
        var hi = a <= b ? b : a;
        return value < lo ? lo : value > hi ? hi : value;
    }
}
