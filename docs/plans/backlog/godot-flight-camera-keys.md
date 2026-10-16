# godot-flight-camera-keys — flight camera focus and zoom keys

**Goal.** Tab cycles bodies then craft then none in flight, Backspace clears focus, double-click on a target focuses it, PageUp/PageDown zoom (`SolarSystemCamera.cs`). In Godot Tab works only in the map and `camera.clear_focus`, `camera.zoom_in`, `camera.zoom_out` are unbound. Use the shared `MapCameraRules` focus order. **Done when.** Each key has a harness check against the focus index or camera distance.

From the parity audit ([`../godot/parity-audit.md`](../godot/parity-audit.md), plan 307).
