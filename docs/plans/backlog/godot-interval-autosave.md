# godot-interval-autosave — flight autosave every 300 s

**Goal.** Godot autosaves during flight on the same cadence as Unity (`DemoFreePlayHost.flightAutosaveIntervalSeconds`, 300 s, and on quit), not only on quit and on going to the hub. Move the cadence and triggers into a `sim/Presentation` policy first. **Done when.** A harness run with a short interval shows the persistent save point rewritten.

From the parity audit ([`../godot/parity-audit.md`](../godot/parity-audit.md), plan 307).
