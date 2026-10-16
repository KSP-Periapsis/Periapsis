# 300 task — Double-precision positions in the Godot head

Read `docs/plans/300-godot-double-positions.md`, `AGENTS.md`, plan 258 (double-precision engine build), `docs/23` §1. Branch `300-godot-double-positions`.

## Blocks

1. Additive `CameraLocalPositionExact` on `RenderBodySnapshot` / `RenderVesselSnapshot`, filled by `SimPresentationAdapter.Capture`; unit tests.
2. Godot: `GodotFrames.ExactPositions` / `SceneOrigin`, consumers through `GodotFrames.Position(snapshot)`, `-precision` flag.
3. Harness scenario `precision`: markers, metre / CPU-pixel / GPU-pixel readings, pose time; 4 modes x pad / orbit, with and without read-back, 3 cost runs.
4. Decide; flip the default if decisive; regression runs; full `dotnet test Periapsis.sln` once; docs (`godot/README.md`, plan, README links).

## Acceptance criteria

- [x] Jitter in metres and pixels for pad and 600 km orbit, float and double, rebased and not
- [x] Frame cost (pose ms, frame ms, GPU ms) for the same cells; run-to-run spread reported
- [x] Recommendation on dropping the floating origin, with the pixel-identity evidence
- [x] Unity unchanged; Godot builds; two `Passed!` lines
