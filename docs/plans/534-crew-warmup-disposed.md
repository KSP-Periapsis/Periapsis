# 534 - crew warm-up used a freed figure after a scene change

**Problem.** Plan 532's `-harness pause` run (hub, flight, main menu, load) logged `ObjectDisposedException` from `CrewWarmup.DrawOnce`.
`CrewFigureLibrary` keeps the prebuilt walking figures in a static pool. A figure that was inside a scene (the warm-up's draw viewport)
when the scene was freed is freed with it, yet stayed in the pool, so the next warm-up's `DrawOnce` used a disposed actor.

**Change.**
- `CrewFigureLibrary.Held` (and so `Prebuild`) checks `GodotObject.IsInstanceValid`; a freed figure is dropped from the pool and built again.
- `CrewWarmup._ExitTree` takes the figure out of its viewport and frees the viewport, so a scene change in the middle of a draw no longer frees the pooled figure.

**Outcome.** `-harness pause` with temp saves, low quality: passed, no `ObjectDisposedException` in the log. Not done: the baseline was not re-run
to see the exception again, and the harness does not fail on it (the engine log is not readable from the scenario without a logger hook).
