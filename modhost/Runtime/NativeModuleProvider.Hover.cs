// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2119 (slice 3): what a mod can touch with the pointer. The head gives the flight camera (<see cref="SetCamera"/>) while a person with a mod that reads the
/// mouse is controlled; the stand-in cameras follow it, <c>Mouse.HoveredPart</c> is the part under the pointer (the ray through it against the loaded parts' own
/// colliders, nothing when the pointer is over a window), and a ray a mod casts (<c>Physics.Raycast</c> with the parts' layer) meets those same colliders as well
/// as the ground. Outside that time the parts take no rays (a mod that casts down for the ground never meets its own craft).
/// </summary>
public sealed partial class NativeModuleProvider
{
    /// <summary>How long after a camera the parts still take rays and the hover stays (a head sends one every frame; a harness frame may be slower).</summary>
    private const long CameraFreshMilliseconds = 500;

    /// <summary>The hover is worked out at most this often (the parts move slowly against the player's eye; the ray costs a pass over the part colliders).</summary>
    private const long HoverIntervalMilliseconds = 40;

    private (double X, double Y, bool OverUi) _pointerTopLeft;
    // Plan 2123: "long ago", not long.MinValue: the difference to the clock overflowed to a negative number, so the hover read as just worked out (the throttle skipped
    // every call that was not forced: the hover never ran in the head) and the parts took rays before any camera had been sent.
    private long _cameraAt = long.MinValue / 2;
    private long _hoverAt = long.MinValue / 2;

    /// <summary>The distance KIS's own rays reach (the pointer casts 500 units).</summary>
    internal const float HoverRayLength = 500f;

    /// <summary>True while a head's camera is current, so the parts take rays.</summary>
    private bool PartRaysOn => Environment.TickCount64 - _cameraAt < CameraFreshMilliseconds;

    /// <inheritdoc />
    public void SetCamera(ExternalCameraState camera)
    {
        if (_world is null)
            return;
        var position = NativeWorld.ToWorld(camera.Position.X, camera.Position.Y, camera.Position.Z);
        var forward = NativeWorld.ToWorld(camera.Forward.X, camera.Forward.Y, camera.Forward.Z);
        var up = NativeWorld.ToWorld(camera.Up.X, camera.Up.Y, camera.Up.Z);
        if (forward.sqrMagnitude < 1e-12f)
            return;
        var rotation = Quaternion.LookRotation(forward.normalized, up.sqrMagnitude < 1e-12f ? Vector3.up : up.normalized);
        PoseCameras(position, rotation, (float)camera.VerticalFovDegrees);
        _cameraAt = Environment.TickCount64;
        UpdateHover(force: false);
    }

    /// <summary>Points <c>Camera.main</c> and the flight camera's camera at a pose with a field of view (a zero one keeps the camera's own).</summary>
    private static void PoseCameras(Vector3 position, Quaternion rotation, float verticalFov)
    {
        var cameras = new List<UnityEngine.Camera> { UnityEngine.Camera.main };
        if (FlightCamera.fetch?.mainCamera is { } flight)
            cameras.Add(flight);
        foreach (var camera in cameras)
        {
            camera.transform.position = position;
            camera.transform.rotation = rotation;
            if (verticalFov > 1f && verticalFov < 179f)
                camera.fieldOfView = verticalFov;
        }
    }

    /// <summary>The colliders of every loaded vessel's parts, while the parts take rays (the hook <see cref="Physics.PeriapsisColliders"/> reads).</summary>
    private IEnumerable<Collider> PartColliders()
    {
        if (!PartRaysOn)
            yield break;
        var held = KisHeldPart();
        foreach (var p in _parts)
        {
            var part = p.Host.Part;
            if (!TakesRay(part, held))
                continue;
            foreach (var collider in part.GetComponentsInChildren<Collider>(true))
                if (collider is not WheelCollider)
                    yield return collider;
        }
        // Plan 2146: a part KIS dropped into the world is not in _parts (its vessel list lets go of it, the sim probe is the item), but the player sees it
        // on the ground and KIS's grab cursor must be able to hover it (KISAddonCursor reads Mouse.HoveredPart).
        foreach (var part in _kisDroppedParts)
        {
            if (part == null)
                continue;
            foreach (var collider in part.GetComponentsInChildren<Collider>(true))
                if (collider is not WheelCollider)
                    yield return collider;
        }
    }

    /// <summary>
    /// Whether a part's colliders take rays: the part is loaded on a vessel and is not the part KIS holds in its hand. KIS aims its pointer at what the ray hits
    /// (<c>UpdateHoverDetect</c> casts from the mouse, and <c>UpdatePointer</c> turns the held part to the hit's normal), so a held part that the ray can hit turns
    /// to its own face while it is picked up (plan 2143). The held part is the pick-up's <c>grabbedPart</c>, or null when none is held.
    /// </summary>
    internal static bool TakesRay(Part? part, Part? held) =>
        part != null && part.vessel != null && part.vessel.loaded && !ReferenceEquals(part, held);

    /// <summary>The part KIS holds in its hand (its pick-up's <c>grabbedPart</c>), or null: read through the KIS assembly; reads only.</summary>
    private static Part? KisHeldPart()
    {
        var kis = NativeModLoadContext.LiveAssembly("KIS");
        var pickupType = kis?.GetType("KIS.KISAddonPickup", throwOnError: false);
        return pickupType?.GetField("grabbedPart", AnyMember)?.GetValue(null) as Part;
    }

    /// <summary>
    /// Sets <c>Mouse.HoveredPart</c> from the pointer: the ray through it from the main camera against the parts' colliders (the part layer, the nearest), none while
    /// the pointer is over a control of the head's or a mod's window, or no camera is current. Throttled unless <paramref name="force"/>.
    /// </summary>
    private void UpdateHover(bool force)
    {
        var now = Environment.TickCount64;
        if (!PartRaysOn)
        {
            Mouse.HoveredPart = null;
            return;
        }
        if (!force && now - _hoverAt < HoverIntervalMilliseconds)
            return;
        _hoverAt = now;
        Mouse.HoveredPart = PartUnderPointer();
    }

    /// <summary>
    /// Whether the pointer (pixels from the top left) is on a mod's GUI: inside a window's rectangle, or on a control (one with a key) of a screen-level pass (a mod's
    /// tooltip or cursor label is drawn there and takes nothing from the world; a window made by <c>GUI.Window</c> does).
    /// </summary>
    private static bool PointerOnWindow(ExternalGuiWindow w, double x, double y)
    {
        if (!w.Screen)
            return x >= w.X && x <= w.X + w.Width && y >= w.Y && y <= w.Y + w.Height;
        return w.Elements.Any(e => e.Key.Length > 0 && x >= w.X + e.X && x <= w.X + e.X + e.Width && y >= w.Y + e.Y && y <= w.Y + e.Y + e.Height);
    }

    /// <summary>The part under the pointer (see <see cref="UpdateHover"/>), or null.</summary>
    internal Part? PartUnderPointer()
    {
        var (x, y, overUi) = _pointerTopLeft;
        if (overUi || _guiWindows.Any(w => PointerOnWindow(w, x, y)))
            return null;
        var ray = UnityEngine.Camera.main.ScreenPointToRay(UnityEngine.Input.mousePosition);
        Part? best = null;
        var bestDistance = HoverRayLength;
        foreach (var collider in PartColliders())
            if (collider.Raycast(ray, out var hit, bestDistance) && hit.distance <= bestDistance && collider.GetComponentInParent<Part>() is { } part)
            {
                best = part;
                bestDistance = hit.distance;
            }
        return best;
    }

    /// <summary>
    /// Plan 2119 (slice 3, diagnostic): the part under the pointer now as its stand-in name and id, or "none"; works it out at once. Reads only. The harness checks that
    /// what KIS sees (<c>Mouse.HoveredPart</c>) is what it aims at.
    /// </summary>
    public string KisFlightHover()
    {
        UpdateHover(force: true);
        var part = Mouse.HoveredPart;
        if (part == null)
            return "none";
        var id = _parts.FirstOrDefault(p => ReferenceEquals(p.Host.Part, part))?.PartId;
        return $"{part.name} ({id ?? "?"})";
    }

    /// <summary>Plan 2119 (slice 3, diagnostic): the centre of the part's first collider's bounds in the stand-in world, or null when it has none. Reads only.</summary>
    public (float X, float Y, float Z)? KisFlightPartCentre(string partId)
    {
        var part = _parts.FirstOrDefault(p => p.PartId == partId)?.Host.Part;
        var collider = part?.GetComponentsInChildren<Collider>(true).FirstOrDefault(c => c is not WheelCollider);
        if (collider == null)
            return null;
        var centre = collider.bounds.center;
        return (centre.x, centre.y, centre.z);
    }

    /// <summary>The first part the last <see cref="KisFlightDrop"/> put in the world, or null (a test's handle on it).</summary>
    internal Part? KisFlightDroppedPart() => _kisDroppedParts.FirstOrDefault(p => p != null);

    /// <summary>
    /// Plan 2146 (harness): puts the part the last <see cref="KisFlightDrop"/> made at a point of the provider's world (where KIS's own placement would have put it,
    /// at the pointer's click), so a grab click can reach it and not the container it was made inside.
    /// </summary>
    public bool KisFlightMoveDropped(float x, float y, float z)
    {
        if (_kisDroppedParts.FirstOrDefault(p => p != null) is not { } part)
            return false;
        part.transform.position = new Vector3(x, y, z);
        return true;
    }

    /// <summary>Plan 2146 (diagnostic): why the dropped part is or is not under the pointer (colliders, bounds, the ray, who is hit first). Reads only.</summary>
    public string KisFlightHoverWhy()
    {
        var (x, y, overUi) = _pointerTopLeft;
        var part = _kisDroppedParts.FirstOrDefault(p => p != null);
        var sb = new System.Text.StringBuilder();
        sb.Append($"rays on {PartRaysOn}, pointer {x:0},{y:0} overUi {overUi}, mouse {UnityEngine.Input.mousePosition}, windows over pointer {_guiWindows.Count(w => PointerOnWindow(w, x, y))}, ");
        sb.Append($"dropped parts {_kisDroppedParts.Count}, ");
        if (part == null)
            return sb.Append("no dropped part").ToString();
        var colliders = part.GetComponentsInChildren<Collider>(true);
        sb.Append($"part {part.name} at {part.transform.position}, colliders {colliders.Length} [");
        foreach (var c in colliders)
            sb.Append($"{c.GetType().Name} enabled {c.enabled} layer {c.gameObject.layer} centre {c.bounds.center} size {c.bounds.size}; ");
        sb.Append("] ");
        var ray = UnityEngine.Camera.main.ScreenPointToRay(UnityEngine.Input.mousePosition);
        sb.Append($"ray {ray.origin} -> {ray.direction}, ");
        foreach (var c in colliders)
            sb.Append($"hit {c.Raycast(ray, out var h, HoverRayLength)} at {(c.Raycast(ray, out h, HoverRayLength) ? h.distance : -1f):0.00}; ");
        sb.Append($"part colliders overall {PartColliders().Count()}, under pointer {(PartUnderPointer() is { } p ? p.name : "none")}");
        return sb.ToString();
    }

    /// <summary>
    /// Plan 2146 (diagnostic): the screen point of the centre of the first part that the last <see cref="KisFlightDrop"/> put in the world, or null when it has
    /// no collider or is behind the camera. Reads only.
    /// </summary>
    public (float X, float Y)? KisFlightDroppedScreenPoint()
    {
        var part = _kisDroppedParts.FirstOrDefault(p => p != null);
        var collider = part?.GetComponentsInChildren<Collider>(true).FirstOrDefault(c => c is not WheelCollider);
        if (collider == null)
            return null;
        var camera = UnityEngine.Camera.main;
        var point = camera.WorldToScreenPoint(collider.bounds.center);
        if (point.z <= 0f)
            return null;
        // The collider is a thin mesh: the centre of its bounds can be a gap. Take the pixel nearest the centre whose ray meets the collider.
        for (var r = 0; r <= 40; r++)
            for (var dy = -r; dy <= r; dy++)
                for (var dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
                        continue;
                    var ray = camera.ScreenPointToRay(new Vector3(point.x + dx, point.y + dy, 0f));
                    if (collider.Raycast(ray, out _, HoverRayLength))
                        return (point.x + dx, camera.pixelHeight - (point.y + dy));
                }
        return (point.x, camera.pixelHeight - point.y);
    }

    /// <summary>
    /// Plan 2119 (slice 3, diagnostic): the screen point (pixels from the top left) where the main camera sees the centre of the part with id <paramref name="partId"/>
    /// (its first collider's bounds), or null when it is behind the camera or the part has no collider. Reads only.
    /// </summary>
    public (float X, float Y)? KisFlightScreenPointOf(string partId)
    {
        var part = _parts.FirstOrDefault(p => p.PartId == partId)?.Host.Part;
        var collider = part?.GetComponentsInChildren<Collider>(true).FirstOrDefault(c => c is not WheelCollider);
        if (collider == null)
            return null;
        var camera = UnityEngine.Camera.main;
        var point = camera.WorldToScreenPoint(collider.bounds.center);
        if (point.z <= 0f)
            return null;
        return (point.x, camera.pixelHeight - point.y);
    }
}
