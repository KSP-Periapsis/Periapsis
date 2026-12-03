# 1877: a stretched KAS rope pulls the craft together (and lets them part to its length)

**Status:** on branch `1877-kas-rope-pull` (from `1871-kis-slots-kas-events`). Committed locally, not pushed, not merged.

## What was asked

Plan 1785 (`known-bugs.md`): the `kas-cable` port started inside the rope's rest length, so the rope was slack and the pull of a stretched rope was
never tested. Make the scenario place the port farther than the rope, then check that the rope pulls the two craft together, that the forces are
opposite, that there is no explosion or jitter, and that extending lets them part only up to the rope length.

## Causes

1. **Time mismatch in the rope solve (sim, `DemoFreePlaySession.VesselLinks.cs`).** The rope solves in the step that has just advanced the primary's
   physics state, which is one tick ahead of the world clock until the step commits. A held craft was placed at `World.UniversalTime`, so on a
   Kerbin-sized pad (175 m/s of turn) the held end sat one tick (about 5.8 m) behind the free end. Measured: the solver saw 2.17 m between the
   craft where the harness measured 8.00 m (`apart`), so a rope with rest 8.11 m was never stretched and never pulled. Fix: `LinkTime()` returns the
   primary physics state's UT (the world clock when nothing is in physics), used by `TryLinkEnd`, `StoreLinkEnd` and `TryRelativePosition`.
2. **The harness's rope was slack by construction.** KAS sets the cable length to the gap at link time (8.11 m for an 8.0 m gap; 4.22 m for 4.01 m
   in plan 1785). Reeling in (`IWinchControl.StretchCable`) stops at about that length, so a winch alone cannot stretch the rope. A stretch has to come
   from the craft moving apart.

## Scenario (`godot/Scripts/Harness/Flight/KasCableCheck.cs`)

- The port is put 8 m east of the winch craft (`PortMetres`).
- 2 s: `LinkToTarget` (KAS API).
- 4 s: the port's held point is moved to 12 m (a pull on the port: the rope is stretched by about 4 m).
- 10 s: `ReleaseCable` (KAS pays out; the rest goes to 50 m).
- 12 s: the port's held point is moved to 20 m (inside the 50 m rope).
- 16 s: `StretchCable` (KAS reels in; the rest goes to 20.33 m, under the 21.35 m gap).
- 20 s: picture and end. `PERIAPSIS_KAS_SHOT_SECONDS` sets the end; `PERIAPSIS_KAS_TRACE=1` logs the primary's mode, speed and separation every 0.25 s.

## Measured (`-harness kas-cable -install KSP-modtest`, the 60-mod list, `PERIAPSIS_MODHOST_NATIVE=1`, sun 80 degrees, `PERIAPSIS_SITE_CLOSE=cable`, `PERIAPSIS_HUD=off`, `PERIAPSIS_QUALITY=0`, `--max-fps 30`)

Before the fix (run 4, port at 8 m, rope 8.11 m, the stretch from the port moving out, before the rope pulled):

- Separation (`apart`, from the harness's inertial positions) at 4.0 s: 12.16 m; the rope rest 8.11 m. The solver's own view of the gap was 2.2 to 3.6 m, so the rope did nothing.

After the fix (run 6, the final scenario):

- 4.0 s, port moved to 12 m: `apart` 12.16 m; by 4.13 s 8.11 m; then 8.107 to 8.114 m, held (rest 8.11 m). The pull takes about four ticks (0.13 s) and does not overshoot.
- 10 s, release: rest 8.11 to 50.00 m within one second. Gap 8.108 m: nothing pulls (slack).
- 12 s, port moved to 20 m: gap 21.349 m (the port is held, so it stays there); rest 50 m; 12 to 15 s: gap 21.349 m, no movement. The rope does not pull a gap inside its length.
- 16 s, reel in: rest 50 to 20.33 m. Gap 21.349 m goes to 20.332 m within 0.13 s and holds (20.3319 m at 16.13 to 17.2 s). No jitter.
- Forces: `Tether.Solve` applies the same impulse to both ends in opposite directions. The winch craft is on the pad deck, a fixed end (inverse mass 0,
  `IsOnPadDeck`), so its share goes to the pad; its motion is only the body's turn (`vessel 0 moved`, equal to the port's to 0.01 m a second).
  The rope's impulse is not logged separately; the per-tick positions above are the evidence.

Not from the rope: the primary's speed drops from 174.9 to 173.4 m/s at about 5.2 s and recovers at 5.5 s in every run, before any rope pull
and with the port held at 8 m. This is the surface hold, not the link (`PinToPad`); not investigated here.

The picture (`kas-cable.png`) is a close view of a structure, not of the two craft; the numbers above are the evidence. A picture that shows the
pair needs the camera framed on both craft (`PERIAPSIS_SITE_CLOSE` does not do it for this scene).

## Checks

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- Quick tier (`PERIAPSIS_KSP_INSTALL="<install>"`): see the hand-back for the `Passed!` counts.
- No new unit test: the existing `VesselLinkTests.RopeFromAPadCraftToAHeldCraft_PullsTheStretchedGapToItsRestLength` passed before and after, so it
  does not reach the one-tick mismatch. The harness scenario is the check.

## Open

- The surface hold's speed kick at 5.2 s (above).
- The picture does not frame the two craft.
