# 004 — Solar Lighting with Correct Shadows

## Goal

Make sunlight come from the Sun toward all planets, with proper shadow casting. Planets between the camera and Sun should be lit on their sun-facing side; planets behind the Sun should be in shadow on that side.

## Problem

Current approach uses a **Point light** at the Sun's position. This has issues:
1. Point lights have limited range — outer planets may not be lit at all
2. Point lights are expensive for shadow casting
3. At solar system scale (3000+ units), the Sun is far from most planets

A **Directional light** shines from infinity in one direction, but can only have ONE direction at a time. If we point it toward the focused body, that body gets correct shadows but other bodies get wrong lighting.

## Solution: Hybrid Directional + Per-Body Sun Direction

Use a **Directional light** that dynamically updates its direction each frame to point from the Sun toward the **currently focused body**. This gives:

- **Focused body**: Correct lighting + shadows (sun-facing side lit, far side dark)
- **Other bodies**: Approximate lighting (not perfect, but reasonable)
- **System view**: All bodies get some illumination; focused body has correct shadows

### Why this works

When the camera focuses on Kerbin:
- Light direction = from Sun → Kerbin
- Kerbin's sun-facing side is lit, shadow side faces away
- Other planets get light from roughly the same direction (close enough for visual plausibility)

When the camera focuses on the Sun:
- Light direction = arbitrary (Sun is at origin, no meaningful direction)
- All planets get uniform lighting from one direction

### Implementation

1. **Keep `_sunLight` as Directional** (revert from Point back to Directional)
2. **Update direction each frame**: Compute vector from Sun's display position to focused body's display position
3. **Set light rotation**: `LookRotation(sunToFocus)` so light shines from Sun toward focus
4. **Handle edge cases**: 
   - If focus is the Sun itself, use a default direction (e.g., toward camera)
   - If focus is a vessel, use vessel position instead of body position

### Fallback for system view

When viewing the whole solar system (System tier), the focused body might be far from the Sun. The directional light will point from Sun toward that body, giving correct shadows for the focus but approximate lighting for others. This is acceptable — at system scale, the visual difference is minimal.

## File Changes

### `BodyRenderer.cs`

**`UpdateSunLightDirection` method:**

```csharp
private void UpdateSunLightDirection(Dictionary<int, Vector3> displayPositions, int focusBodyId)
{
    if (_sunLight == null) return;
    
    // Get the sun's display position (body 1).
    if (!displayPositions.TryGetValue(1, out var sunPos))
        return;

    // Get the focused body's display position.
    Vector3 focusPos;
    if (focusBodyId >= 0 && displayPositions.TryGetValue(focusBodyId, out var bodyPos))
    {
        focusPos = bodyPos;
    }
    else
    {
        // Focus is vessel or unknown — use camera origin (0,0,0) as fallback.
        focusPos = Vector3.zero;
    }

    // Compute direction from Sun to focus.
    var sunToFocus = focusPos - sunPos;
    if (sunToFocus.sqrMagnitude < 1e-6f)
    {
        // Sun and focus are at the same position (focus IS the Sun).
        // Use a default direction (e.g., toward camera or along +Z).
        _sunLight.transform.rotation = Quaternion.LookRotation(Vector3.forward);
        return;
    }

    // Point the directional light from Sun toward focus.
    _sunLight.transform.rotation = Quaternion.LookRotation(sunToFocus.normalized);
}
```

**`LateUpdate` method:**

Pass `focusBodyId` to `UpdateSunLightDirection`:

```csharp
var focusBodyId = camera != null ? camera.focusBodyId : -1;
// ... existing code ...
UpdateSunLightDirection(displayPositions, focusBodyId);
```

**`Awake` method:**

Ensure `_sunLight` is a Directional light:

```csharp
void Awake()
{
    _host = GetComponent<DemoFreePlayHost>();
    _sunLight = FindFirstObjectByType<Light>();
    if (_sunLight != null)
    {
        _sunLight.type = LightType.Directional;
        _sunLight.intensity = 1.0f;
    }
    _camera = GetComponent<SolarSystemCamera>();
}
```

## Verification

### Visual tests

1. **Focus on Kerbin**: Kerbin's sun-facing side is lit, far side is dark. Shadows fall away from the Sun.
2. **Focus on the Sun**: All planets get uniform lighting from one direction (acceptable approximation).
3. **Focus on Mun (moon)**: Mun is lit from the Sun's direction. Kerbin (parent) also gets reasonable lighting.
4. **System view (zoomed out)**: All planets visible. Focused planet has correct shadows; others have approximate lighting.
5. **Vessel focus**: Light points from Sun toward vessel. Nearby bodies get correct lighting.

### Edge cases

- **Sun focus**: Light direction defaults to `Vector3.forward` (or camera direction). All bodies lit uniformly.
- **Vessel focus**: Uses vessel position (from `camera.CameraOriginInertial` converted to display space).
- **No focus**: Uses camera origin (0,0,0) as fallback.

## Risk / Trade-offs

| Concern | Mitigation |
|---------|-----------|
| Non-focused bodies get approximate lighting | Acceptable for visual plausibility. At system scale, the difference is minimal. |
| Light direction changes abruptly when focus changes | Smooth transition not implemented yet. Future: interpolate light direction over several frames. |
| Directional light doesn't cast shadows from Sun's position | Directional lights cast parallel shadows, not radial. For a star, this is actually correct (Sun is very far away). |
| Performance | Directional lights are cheap. No performance impact vs current Point light. |

## Future Enhancements

1. **Smooth light direction transitions**: Interpolate light direction over 0.5–1 second when focus changes to avoid jarring snaps.
2. **Per-body sun direction in shader**: Pass sun direction as a material property per body for pixel-perfect lighting. More complex but gives correct lighting for all bodies simultaneously.
3. **Multiple directional lights**: Use 2–3 directional lights at different angles to approximate the Sun's light from multiple directions. More expensive but better system-view lighting.
