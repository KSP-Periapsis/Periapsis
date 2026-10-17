# 331 task

Branch `331-map-view` (Godot head; Unity is frozen). Read `AGENTS.md`, `docs/plans/how-to-implement-a-plan.md`, plans 265/266, 269/270 (map and manoeuvres) and 279 (camera input), `godot/README.md` (map section and the `map` / `manoeuvre` scenarios).

1. Apsis markers on the planned orbit after a manoeuvre node (shared `OrbitLines`, drawn by `MapView` like the vessel's own).
2. Map frame cost: add the measurement to the `map` harness scenario first (frame time, renderer time, where the map update spends its time, main-viewport draw calls), run it for the before numbers, fix the main costs, run it again.
3. Map camera turns on a right drag; a right click that does not move still opens a node's menu.
4. The bodies are lit by the sun in the map (day side, night side).
5. Harness pictures and numbers for each; targeted tests while working, the full `dotnet test` once at the end; regression scenarios `map` and `manoeuvre`. Temp saves, content settings and game settings for every harness run. Do not commit to main.
