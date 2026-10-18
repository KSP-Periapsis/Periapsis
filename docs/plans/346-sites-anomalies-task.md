# 346 task - the island airfield, the anomalies and the other launch sites

Read `docs/plans/346-sites-anomalies.md` and `docs/17-ksc-facility-data.md` section 13 first. Godot head and shared `data/`, `sim/` only (Unity frozen).

Done (2026-10-18): the research and the spec; `SurfaceObjectCatalogue`/`SurfaceObjectSource`; the place and heading rule; the ground levelling; per-object collision worlds attached per body; the objects drawn on every
body; the launch sites in the craft picker and `-site`; Go to site in the debug window; the `surface-objects` harness scenario; tests.

Run:
- `PERIAPSIS_KSP_INSTALL=<install> dotnet test Periapsis.sln` (two `Passed!` lines), `dotnet build godot/Periapsis.Godot.csproj`.
- Harness (double-precision engine, temp `-saves`, `-content-settings`, `-game-settings`, `-out`): `-harness surface-objects` (all views and the Go to site tour), `-harness contacts -site island -craft "<install>/Ships/SPH/Aeris 4A.craft" -settle 3`.
- Tool: `dotnet run --project docs/analysis-tools/placedscan -- <install root> list|fields|ground|tree|extent|widths|markers`.

Files: see the plan's table.
