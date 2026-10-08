# 078 task — launch clamps

Read `docs/plans/078-launch-clamps.md` first. Branch: `078-launch-clamps`.

**Rules**
- Stop before committing. Block A and Block C have stop points (see the plan's Implementation Order).
- `unity/Assets/**` is C# 9. After any `sim/` or `data/` change run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP. Do not hand checks back to the owner.
  `RunCommand` cannot see `Periapsis.Sim`; put readouts in harness methods.
- Read `docs/23-axes-and-handedness.md` before any code that compares a sim direction with the screen
  (tower axis, ground direction). Test at more than one heading.
- No trademarks (docs/06). Tuning constants public, grouped, doc-commented `[H]` / "our choice".
- Nothing read from or copied out of the install except through `data/` at runtime.

**Read before starting**
- `sim/Presentation/PartCatalogue/PartStagingEligibility.cs`, `sim/World/World.cs` (`DecouplerSplit`,
  `WorldVessel`, `VesselKind`, save writer), `sim/Presentation/DemoFreePlaySession.cs` (staging ~2586,
  `TrySpawnCraftOnSurface` ~2321, landed/pad hold ~4900-4950), `sim/Resources/EcPoolSnapshot.cs` (~215),
  `data/Parts/GeneratorData.cs`, `data/Parts/WheelMotorEcData.cs` (pattern), `data/Parts/DeployAnimationData.cs`,
  `unity/Assets/Periapsis/Scripts/DeployAnimationPresenter.cs`, `PartVesselRenderer.cs`.

## Block A — data

- [x] Harness dump: every part with a `LaunchClamp` module, its key/value pairs, and whether each named
      transform exists in its model. Report the denominator. (`LaunchClampCensus`: 1 part, 5/5 transforms found)
- [x] `docs/21` subsection with the census and confidence labels (§3.6).
- [x] `LaunchClampData` + tests (synthetic configs only; Data tests 681/681).
- [x] **Stop** if the keys contradict the plan. (No contradiction.)

## Block B — sim

- [x] Hold-down while any clamp is attached and landed: position and attitude pinned at any throttle.
- [x] Clamp mass excluded from physics mass while held.
- [x] Release: split-off clamps become `VesselKind.GroundFixture`. They are not stepped, collided or saved,
      and are dropped at scene end.
- [x] While clamped, nothing consumes: engine/RCS propellant and all EC draw are zero; generation still runs.
- [x] EC: ground-fixture generators count while attached only.
- [x] Fixtures removed past `ClampFixtureRemoveDistanceMetres` (2,500 m, our choice) and on scene end,
      recover, revert or vessel switch. No clamp-specific save code.
- [x] Unit tests listed in the plan; full suite green.

## Block C — presentation

- [ ] Identify tower pivot / stretch / anchor roles on the rendered model. Dump to a folder with screenshots;
      **stop and ask** if not clear.
- [x] Stretch the tower to the ground at settle. (anchor at pad, truss vertical, 3.28 m; one height only)
- [ ] Play the release animation on release.
- [ ] Fixtures hidden from map view, target list and vessel switching.

## Block D — editor

- [x] Clamps place radially on a tank and auto-stage into the first stage (check; fix only what is broken). (attach rule verified correct, no change; owner staged and released live)

## Acceptance

- [ ] Live scenario from the plan's Verification, with screenshots and numbers.
- [ ] Regression launches without clamps.
- [ ] Plan status updated with the outcome; known-bugs for anything deferred.
