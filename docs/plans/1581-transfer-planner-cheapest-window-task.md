# Task 1581: the transfer planner plans the cheapest transfer at the alarm's window

Do not re-delegate. Work in the worktree only. Plan: `1581-transfer-planner-cheapest-window.md`.

1. `sim/Orbit/Lambert.cs` (new), `sim/Vessel/CheapestTransfer.cs` (new), `sim/Vessel/OrbitOverlapTransfer.cs` (new), `sim/Vessel/HohmannPlanner.cs` (`TryPlanToBody(..., asap)`, cheapest first, overlap fallback), `sim/Vessel/InterplanetaryAim.cs` (`SecondsToSphereEdge` internal).
2. `sim/Alarms/TransferWindows.cs`: `RefineMinimumExcessSpeed` in `Next`, `TryPhaseAngles`.
3. `sim/Presentation/DemoFreePlaySession.TransferTarget.cs` (`TransferAsap`, `IsInterplanetaryTarget`, `TransferPhaseReadout`), `DemoFreePlaySession.cs`, `FlightToolRules.cs` (ASAP strings).
4. `godot/Scripts/Ui/TransferPanel.cs` (ASAP checkbox for planets, in-plane for moons), `godot/Scripts/Map/MapView.TransferPhase.cs` and `MapView.cs` (read-out and overlay row), harness `PERIAPSIS_MAP_ASAP=1` and `transferPhaseText` in the map scenario's encounter report.
5. Strings in `data/Strings/*.cfg` (seven languages).
6. Tests `InnerPlanetTransferTests`, `AlarmClockTests` (window precision, the next window after one).

## Outcome

Stock bodies, 100 km circular home orbit (planet radius + 100 km), the clock at the alarm's window, the innermost planet. Before = origin/main planner at its own alarm window; after = this branch at its (refined) window. Node time is after the window's time; delta-v is the departure burn (the chart's 1690 m/s from 80 km; within 10 percent with the 100 km allowance is 1884 m/s).

| window (start UT searched from) | planner | node after the window | delta-v m/s | flight | encounter |
|---|---|---|---|---|---|
| 1st (0) before | default | +103.5 d | 1807 | | |
| 1st before | "in-plane" | +846.6 d | 1860 | | |
| 1st after | **default (cheapest)** | **+767 s (under one 1958 s orbit)** | **1697 (0.4 % over the chart)** | 35.0 d | yes |
| 1st after | ASAP | +767 s | 1697 | 35.0 d | yes |
| 2nd (5e6) before | default | +35.7 d | 1942 | | |
| 2nd after | default | +1.9 d | 2052 | 27.3 d | yes |
| 2nd after | ASAP | +169 s | 2203 | 29.6 d | yes |
| 3rd (2e7) before | default | +139.4 d | 2118 (normal 1236) | | |
| 3rd after | default | +0.44 d | 1463 | 31.9 d | yes |
| 3rd after | ASAP | +1093 s | 1633 | 31.9 d | yes |

- The cheapest transfer at the first window reaches the target 0.4 % over the chart figure; the ASAP result there equals the default (the window's first row is already within the tie). The second window is a poor one for this tilted, eccentric orbit (2052 against a ten-year mean of good windows).
- The alarm's window moved by 0.28, 0.8 and 1.1 days (112417 to 88472, 6210816 to 6280640 on the next, 20430287 to 20334149) because it is now the least-excess-speed time near the phase-angle time; the circular coplanar test fixture agrees with the Hohmann phase to 0.01 radian.
- Planning time 0.13 to 0.5 s (grid 3577 cells, 3 to 15 shots, each three rounds), unchanged by the earlier aim's 0.3 to 3 s.
- Star-orbit case (peri 4.29 Gm, apo 6.44 Gm, planet's own orbit shape, 100 Mm larger semi-major axis, a radian further round): before, refused ("The orbit reaches the target orbit radius..."); after, a node at +25.0 d, 767 m/s, arrival at +51.3 d, closest approach 0.96e6 m (0.1 of the planet's sphere aimed), an encounter patch in the plan.
- Tests: `InnerPlanetTransferTests` (13 sim and install-backed), `AlarmClockTests` 160 of 160 across the transfer-related filters. The quick tier ran once earlier with two `AlarmClockTests` window cases failing on the tolerance and the next-window behaviour: both fixed (a window whose refined time is already past is skipped), re-run on the transfer, alarm and Hohmann filters only.

Not verified: the Godot harness run (`-harness map` with `PERIAPSIS_MAP_ENCOUNTER=planet`, `PERIAPSIS_MAP_ASAP=1`) and a picture of the Transfer window and the phase read-out; no engine binary was at hand. `godot/Periapsis.Godot.csproj` builds with 0 warnings and 0 errors. A play session on the owner's save.
