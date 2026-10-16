# godot-view-mode-cycle — the V key cycles the flight view mode

**Goal.** The Godot head cycles Surface / Orbit / Docking with V (Shift+V reverses), as Unity does (`SolarSystemCamera.cs`, `Session.CycleViewMode`). Today `Ui/NavballView.cs` shows the mode but no key changes it. **Done when.** A harness scenario presses V and reads the navball speed caption change; the key is rebindable (`camera.cycle_view_mode`).

From the parity audit ([`../godot/parity-audit.md`](../godot/parity-audit.md), plan 307).
