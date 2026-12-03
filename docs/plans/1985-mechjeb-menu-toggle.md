# 1985: the MechJeb menu toggle after two presses (the stand-in is right; the test waited too little)

Branch `1985-mechjeb-menu-toggle`, from `origin/experimental-native-modssupport` (f25c674a, plan 1984).

**Result: fixed in the test, no stand-in change.** `FlightComputerModsTests.After_the_editor_the_flight_autopilot_menu_opens` and
`The_pod_modules_run_in_flight_and_their_toolbar_buttons_open_windows` now pass. Plans 1972 and 1975 left both open as "the menu toggle of
plan 1965"; it is not plan 1965's work (no RunSimulation, no background job).

## Goal

Plans 1972 and 1975 saw that after two toolbar presses MechJeb's main menu stays HIDDEN, so its `Ascent Guidance` window never shows. Find
which answer of the stand-ins keeps it hidden and fix it, without touching MechJeb's RunSimulation (plan 1965) or the DMagic and animation
sampling (plan 1983).

## Cause

MechJeb's `MechJebModuleMenu.SetupAppLauncher` adds one toolbar button with `onTrue` and `onFalse` both set to `ShowHideMasterWindow`, so
every press runs one call of `ShowHideWindow` (IL: `MechJeb2.dll`, read with the committed `docs/analysis-tools/modil`). The window state
is `windowStat`, and `ShowHideWindow` acts only on two states:

- HIDDEN (0): becomes OPENING (3), `windowProgr` = 0.
- NORMAL (2): becomes CLOSING (4). Any other state (OPENING, CLOSING) is a no-op.

`DrawGUI` then moves the progress with `Time.deltaTime` once per GUI pass: OPENING adds it until NORMAL, CLOSING subtracts it until HIDDEN
(`windowProgr` starts at 1 for a close).

The stand-in does exactly this. Traced with `windowProgr` read by reflection (`Time.deltaTime` 0.02, one GUI pass per 0.02 s step):

    PRESS1      stat=CLOSING progr=0.98
    P1TRACE 29  stat=CLOSING progr=0.38      (30 steps after the press)
    PRESS2      stat=CLOSING progr=0.36      (the second press: ignored, CLOSING)
    after 0.5s  stat=HIDDEN  progr=0

The test waited 0.5 s after the first press and pressed again. A close takes 1 s, so the second press landed mid-close and the mod ignored
it. Same for the pod test, whose "was up" case is the same two presses. The stand-in and the mod's code agree; a player pressing during the
close gets the same nothing.

## Fix

`modhost/Tests/FlightComputerModsTests.cs`:

- `StepUntilMenuSettles`: steps 0.02 s until the state is neither CLOSING nor OPENING (bounded at 4 s; the animation is 50 steps). Both tests
  use it after every press in place of `Step(s, 0.5)`.
- The pod test's readout entry: it clicks "Orbit Info", "Vessel Info" or "Surface Info" and expects the window to open. Orbit Info is already
  open at the flight's start (the first dump lists it open before any press: `Ascent Guidance`, `Ascent Settings`, `Orbit Info`,
  `Delta-V Stats`), and a click on an open entry closes it. The test now picks an entry whose window is shut. This failure only showed once
  the menu assertion passed; plan 1975 never reached it.

No change under `modhost/Stubs` or `modhost/Runtime`.

## Open, not checked

- [H] The real game may run two GUI passes a frame (layout and repaint events), which would halve the close to about 0.5 s of wall time.
  Plan 1987 made the stand-in send the engine's model (a Layout and a Repaint call a frame, each input its own call), so the stand-in's close
  now takes half the frames. Whether the shipped game's close is 0.5 s or 1 s of wall time still needs a shipped-game reading; nothing here
  depends on it, since the test now waits for the animation whatever its length.
- [H] Why Orbit Info, Ascent Settings and Delta-V Stats are open at the flight's start: presumably the mod's saved window state, carried into
  the copy. Not investigated.

## Checks

- `FlightComputerModsTests` with `PERIAPSIS_MOD_CORPUS` set: 4 of 4 (was 2 of 4). Before: `After_...` failed at line 150 (`Ascent Guidance`
  not shown), the pod test at line 100. After: both pass; the readout step runs and passes.
- Quick tier and the 0-warning build: see the hand-back.
