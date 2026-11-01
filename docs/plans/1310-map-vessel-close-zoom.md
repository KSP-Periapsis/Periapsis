# 1310 - Map: a focused vessel zooms as close as a small body

**Owner report (2026-11-01):** near a small moon the map cannot zoom in close on a vessel, but can with the moon in focus.

## Diagnosis
`MapCameraRules.OrbitMinMetres(mapView: true, ...)` gave a craft focus `MapMinOrbitMetres` (700 km), a body focus 1.05 radii (a 60 km moon: 63 km). A vessel is tiny, so its floor must not scale with the map.

## Change
New `MapCameraRules.MapCraftMinZoomMetres = 20` (2e-5 display units): the map floor for a craft focus. Body focus and no-focus floors are unchanged. `MapEntryOrbitMetres` is unaffected (its canonical framing was above both floors).
Near plane (`MapCamera.Rig`): `max(distance * 0.001, 1e-6)` = 1e-6 at 2e-5 units, so the craft (2e-5 away) is not clipped; the far plane is unchanged.

## Numbers (map, small moon of 60 km radius)
Vessel focus floor: 700 000 m before, 20 m after. Body focus floor: 63 000 m (unchanged).

## Tests
`OrbitLines269Tests` (floors per focus, craft floor below the body floor).
