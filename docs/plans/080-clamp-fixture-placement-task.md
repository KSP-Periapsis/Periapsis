# 080 task — split pieces stay where they were drawn

Read `docs/plans/080-clamp-fixture-placement.md` first for the measurements and reasoning, and
`docs/23-axes-and-handedness.md` §1.2 for the mirror. Follow `CLAUDE.md` / `AGENTS.md` (C# 9 under `unity/Assets`,
no `==` on floats, no trademarks, stay inside the repo). Branch `080-clamp-fixture-placement` is already checked out.
**Do not commit.** The harness methods `MarkPartPositions` / `PartJumpReport` and renderer accessors
`GetVesselChildren` / `GetGroundResidualMetres` are already in the working tree; keep them.

## Context to read

- `sim/Craft/CraftAssembly.cs` — `AssemblyToBodyPosition`, `AssemblyToBodyPose`, `AssemblyToBodyBasis`
- `sim/World/World.cs` — `DecouplerSplit` (~919), `RemoveParts` (~1402), `ShiftRailsToCombinedCom` (~2265),
  `ComputeSplitStates` (~2341)
- `tests/Periapsis.Sim.Tests/DecouplerSplitTests.cs` and the docking/undock tests
- `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` — `_groundResidualsMetres`, `RebuildChildren`,
  `PoseRoot`, the vessel-destroy path that removes per-vessel state (~line 450–485)
- `unity/Assets/Periapsis/Scripts/LaunchClampPresenter.cs` — `Apply`, `Unfold`, `TryFindGround`

## Block A — mirrored placement helper (sim)

- [x] Add a static function to `CraftAssembly` next to `AssemblyToBodyPosition`: assembly offset → body offset
      with X negated. Name it so the frame and purpose are clear (e.g. `AssemblyOffsetToDrawnBody`). Doc comment:
      why (docs/23 §1.2, the root is body with X negated), and when to use it (only to place something in inertial
      space that must appear where the parts are drawn; never for torque, CoM, docking alignment or collision).
- [x] Use it in `DecouplerSplit` for each piece's position **and** for the ejection direction, in `RemoveParts`
      for each piece's position, in `ShiftRailsToCombinedCom` for the CoM shift, and in `ComputeSplitStates` for
      both states. Leave every other `AssemblyToBodyPosition` call alone.
- [x] Unit tests: identity attitude, a piece whose CoM is at assembly +x relative to the parent CoM ends at
      inertial body −x relative to the parent's position (and +y/+z unchanged in sign, i.e. only X flips). The
      ejection push points the same way as the placement offset. One test each for `RemoveParts` and the dock
      merge shift (or undock), as far as existing fixtures make it reasonable.
- [x] Tests that encoded the old unmirrored offset: update them and add a one-line comment saying the placement
      now follows the drawn frame (plan 080). Do not delete them.
- [x] `dotnet test Periapsis.sln` all green; then `powershell -File unity/sync-plugins.ps1`.

## Block B — ground residual follows the parts (Unity)

- [x] Add a dictionary part instance id → residual metres beside `_groundResidualsMetres`.
- [x] In `RebuildChildren`, before measuring: look up the vessel's parts in that dictionary. If the root part
      (render part 0) has an entry use it; else the first part that has one; else measure as today. Then write the
      chosen residual into `_groundResidualsMetres[i]` and record it for every part of the vessel.
- [x] Never prune the id map just because a vessel index was rebuilt; prune ids only for parts no longer present
      in any vessel of the current frame (cheap: do it when a vessel is destroyed, using the live frame), and clear
      it with the rest of the renderer state on scene teardown.
- [x] Extend the `_groundResidualsMetres` doc comment with one paragraph: inherited across splits and merges
      (plan 080), so staging does not move the drawn craft.

## Block C — a released clamp stays unfolded (Unity)

- [x] `LaunchClampPresenter.Apply`: when `isFixture` and not yet released, call `Unfold` once (if the body
      transform is available), then start the release clip as today. Update the comment that says fixtures are not
      unfolded.
- [x] `TryFindGround`: skip hits on colliders under **any** vessel root. Vessel roots are the `Vessel_N` children
      of the object that holds `PartVesselRenderer`; walking up from the hit to see if any ancestor is a vessel root
      is fine (or pass the renderer's root transforms in). Terrain and facility colliders must still hit.
- [x] If the unfold cannot find ground, log once (not every frame) and leave the clamp folded.

## Acceptance (implementer)

- [x] `dotnet test Periapsis.sln` green, counts reported.
- [x] `sync-plugins.ps1` run.
- [x] Unity scripts compile: if the Unity MCP is available, `AssetDatabase.Refresh` and read the console unfiltered
      for errors; otherwise compile-check per `AGENTS.md` "Verifying Unity-side changes".
- [x] Report the diff summary. The reviewer runs the live acceptance in the plan's Verification table.
