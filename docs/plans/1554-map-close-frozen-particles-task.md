# 1554 task: frozen particles behind the map

Done directly by the owner-approved agent (no delegation).

- [x] Extend `MapPlumeCheck` with `-site orbit` (burn, map open, rails warp, long wait, close; per-frame counts of tubes, engines, emitters, glow, a stand-in emitter, pose path).
- [x] Run before the change: stand-in emitter drawn for 38 frames after the close, exit 1.
- [x] `ModelEmitterNodes.ClearStopped` (group `model-emitter`), called from `Boot` when the map closes; `Apply` shows a restarted emitter.
- [x] Run after: 0 frames, exit 0.
- [x] known-bugs entry narrowed, README row, plan doc.
