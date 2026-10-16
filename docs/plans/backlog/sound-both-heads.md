# sound-both-heads — engine, staging and UI sound

**Goal.** Neither head plays any sound. Decide the audio design (what the install ships; `.wav` and `.ogg` are specified in the format docs), a shared event list in `sim/Presentation` (engine thrust level, staging, collision, UI clicks) and one player per head. Large; start with the engine loop. **Done when.** Engine volume follows the throttle in both heads in a harness check.

From the parity audit ([`../godot/parity-audit.md`](../godot/parity-audit.md), plan 307).
