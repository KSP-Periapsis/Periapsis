# Plan 1599 task

Support near-parabolic conics in `TwoBody`, guard each part of `Boot.UpdateHud`, keep the node burn direction when the chain fold is refused, and add the map and fault cases to `-harness pause`.

Verify: `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` (0 warnings), `NearParabolicTests`, `TwoBodyTests`, quick tier, `-harness pause` (`failures: []`, `mapPause.visible`, `hudFailures` > 0; screenshot `pause-map.png`).

## Outcome

`-harness pause` at 1600x900, low quality, fresh temp saves: `failures: []`; `mapPause` open, visible, layer 30, map active; 8 guarded HUD failures counted with the fault injected, Esc opened and closed the menu through them. `pause-map.png` read: the menu is over the dimmed map with all its entries. `NearParabolicTests` and `TwoBodyTests` 19 of 19. Godot build 0 warnings.

Lesson: the first version took any e within 1e-10 of 1 as near-parabolic; a held vessel at rest (h ≈ 0, bound, radial) also has e ≈ 1 and drifted 1e20 m (`WorldHeldNearStatic165Tests`). Near-parabolic now needs a relative energy under 1e-8 at state level and |a| of at least 1e13 m at elements level; a radial conic keeps its old refusal. Quick tier after the fix: Data 1323 passed, Sim 5963 passed (4 skipped each), `PERIAPSIS_KSP_INSTALL` not set.

Not verified: the owner's own save (the node orbit that produced e ≈ 1 is not in the repo); `Esc` in the tracking station was not re-run; other consumers of elements with e within 1e-10 of 1 (orbit line sampling, apsis readouts) were not audited and may still treat the band as a hyperbola with a huge |a|.
