# 260-godot-seam-host-logic.md — Host logic out of DemoFreePlayHost (Godot step 1, part B)

**Status:** DONE (2026-10-15). Resume, runway respawn, launch crew, orbital craft choice and diagnostics moved to `sim/`; Godot `asymmetric` harness scenario added. Deferred: Unity play-mode regression runs and the Unity half of the asymmetric check.

## Goal

The game rules still living in the Unity host script (`unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs`) move to
`sim/`, so the Godot head can call them when it reaches saves (step 6), the hub and spawn menus, and crew (step 9),
without copying them. Unity behaves exactly as before. Also closes the last open check of plan 258: an asymmetric craft
shows its radial parts on the same side in both heads. Part A was plan 259; roadmap `docs/plans/godot/README.md` step 1.

## Problem

Remaining rows of plan 258's seam audit (`258-godot-presentation-head-task.md`, end):

- **Resume** (`Start`, resume branch): parse the save with `World.FromFlightSave`, clear the session's vessels, add the
  loaded ones, set the roster, `SetUniversalTime` (deliberately not `AdvanceRails` — see the comment there), then
  `ApplyLoadedVesselState`; skipped-vessel reporting; "a save with no vessel resumes into the hub".
- **Second runway path**: `SpawnVesselFromPath` + `TryResolveRunwaySpawn` re-derive the runway threshold and nose that
  `FlightSessionBootstrap` already computes, from `ResolveRunwayBodyFixedPosition`/`ResolveRunwayNoseBodyFixed`.
- **Crew**: `LaunchManifestByPartId` (editor manifest by part index → part instance ids of vessel 0) and
  `UseGameRosterForLaunch` (roster from the game's persistent save, else the default; when to apply it).
- **Orbital spawn craft choice**: `ResolveDockingPairCraftPath` (the game's `Ships/VAB/dock.craft`, else the selected craft).
- **Diagnostics**: the craft mass/thrust/TWR/tank log in `Start` and `DescribeTorqueBalance` read only session data
  (plus the last render frame's force snapshot) and format text.

## Solution

Each item becomes a pure or session-level function in `sim/`; the Unity host keeps only file reading, scene loading,
camera, UI messages and `WorldState` writes, and calls the shared code.

- **`sim/Save` (or `sim/Presentation`): flight resume.** One entry point that takes the session and the persistent
  save text, performs the resume steps in today's order, and returns a result (vessel count, UT, skipped references,
  whether the save held no vessel). Exceptions propagate as today so the host's error UI is unchanged.
- **Runway respawn.** A session method that spawns a craft at a named launch site, resolving the runway from the
  session's own pad body and `ElevationSampler` with the same functions the bootstrap uses, and reports whether it fell
  back to the pad. The host's `TryResolveRunwaySpawn` is deleted.
- **`sim/Crew`: launch crew.** A function mapping a manifest-by-part-index onto a vessel's part ids, and one choosing the
  launch roster from optional save text (falls back to the session's default; a parse failure returns the default plus a
  warning message for the host to log). The "apply only when a manifest or a game exists" rule moves with it.
- **Orbital spawn craft choice.** A pure function over (game VAB folder or null, selected craft path or null) with a
  file-exists check.
- **`sim/Presentation` diagnostics.** Text builders for the craft summary and the torque balance, taking the session
  (and the force snapshot for the torque part). Unity logs their output; the Godot head logs the craft summary at boot.
- **Asymmetric craft check.** A Godot harness scenario and the matching Unity harness capture of one stock craft with
  off-centre radial parts, from the same viewpoint; the check is which screen side a known radial part falls on, compared
  with its sim body-frame position (`docs/23`).

Out of scope, staying in Unity for now: `HandleCrewInput` (EVA, step 9), `AutosaveFlight` and quicksave (step 6),
`EnterSpaceCenterMode`/`ExitHubCamera` (camera/scene), KSC anchor placement. The pad contact-height rule moves to step 2
(terrain and facilities), where the real pad exists in Godot.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Save/FlightResume.cs` (or Presentation) | New | Resume steps |
| `sim/Presentation/DemoFreePlaySession*.cs` | Modify | Site spawn incl. runway |
| `sim/Crew/LaunchCrew.cs` | New | Manifest mapping, roster choice |
| `sim/Presentation/OrbitalSpawnCraft.cs`, `SessionDiagnostics.cs` | New | Craft choice, diagnostics text |
| `unity/.../DemoFreePlayHost.cs` | Modify | Call shared code |
| `godot/Scripts/Boot.cs`, `Harness.cs` | Modify | Craft summary log; asymmetric scenario |
| `unity/.../PeriapsisHarness.cs` | Modify | Matching capture |
| `tests/…` | New | One test file per moved rule |
| Seam audit, roadmap, `godot/README.md` | Modify | Close step 1 |

## Implementation Order

1. Baseline: Unity harness numbers for pad, runway and a resume (MCP), recorded before any change.
2. Diagnostics and orbital craft choice (smallest).
3. Crew helpers.
4. Runway site spawn; delete the host copy.
5. Resume.
6. Asymmetric craft scenario in both heads.
7. Sync plugins, compile, rerun baselines, docs.

## Verification

- **Unit:** resume of a save fixture: vessel count, UT equals the save's UT (not fresh UT + save UT), roster names, lit
  engines restored; empty save reports no vessel. Runway spawn: position equals the bootstrap's runway spawn for the
  same body (two independent paths agreeing); unknown body falls back to pad. Manifest mapping with an out-of-range index
  dropped. Craft choice: all four presence combinations.
- **Regression:** `dotnet test` green; Unity offline C# 9 compile; Unity pad, runway, revert-to-runway and resume give
  the baseline numbers; Godot `pad-idle`/`launch` unchanged.
- **Visual:** the asymmetric screenshots from both heads, with the numeric side check.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Resume ordering subtle (UT vs rails) | High | Move verbatim; test asserts UT equals save UT |
| Unity MCP unavailable for baselines | Medium | Offline compile + unit tests; report unrun checks plainly |
| Session API growth | Low | Keep methods small, partial-class file per topic |

## Future Enhancements

1. Godot quicksave/resume using `FlightResume` (step 6).
2. Crew input rules out of `HandleCrewInput` (step 9).

## Outcome

- `dotnet test`: 851 + 2460 passed (26 new). Plugins synced; Unity scripts compile offline as C# 9; positive `Unity_RunCommand` check called the moved `DescribeTorqueBalance`.
- Godot `pad-idle`/`launch` identical to baseline (launch 30 s: 3895.4942 m, 264.8431 m/s).
- Asymmetric (`Orbiter One`, lone radial booster at body X −1.09 m): expected right of screen from sim numbers alone, rendered right (x 595.8 vs centre 576). Unity capture not run.
- Not run: Unity play-mode pad/runway/revert/resume before-and-after. Reviewer checked the resume order is verbatim and that the runway respawn uses the same elevation sampler the host used.
