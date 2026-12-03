# 1900: MechJeb's circularisation burn cut late; the phase-matched remaining burn is not the fix

Branch `1900-mechjeb-burn-cutoff`, from `1897-mechjeb-circularise` (5cc1f3c5). Not pushed. No code fix is committed: the candidate fix
made the real ascent worse (see Result), so the code is back at 5cc1f3c5.

## Goal

Plan 1897 left the circularisation node right (929 m/s) but the burn cut 2 to 3 s late: final periapsis 79.9 km, apoapsis 176.4 km (target
80 to 120 km). Hypothesis [H] from 1897: `ManeuverNode.GetBurnVector` (`modhost/Stubs/Assembly-CSharp/World.cs`, plan 1872) compares the
planned and the current velocity at the same time, not at the same orbital point. Check it, fix it, one full ascent to confirm.

## Result: the hypothesis is half right; the candidate fix runs away

1. **Same-time comparison is wrong for a late burn (confirmed by a two-body flight).** `modhost/Tests/ManeuverNodeRemainingBurnTests.cs`
   gained `FlyBurn`: a flight from the plan 1897 probe's apoapsis (680 km radius, 1345.81 m/s, node 933.12 m/s prograde at time 0), a
   constant 37.3 m/s^2 thrust, the engines aimed along the remaining burn, the cut at MechJeb's rules (remaining under 0.1 m/s, or turned
   more than 90 degrees from its first direction).
   - Lit 13 s before the node (the executor's lead): original code delivers the planned burn and leaves ap 80 km, pe about 80 km (passes).
   - Lit 27 s after the node: original code cuts at 920.6 m/s delivered (-12.5 m/s), periapsis 33.2 km (fails the 70 km floor).
2. **Candidate fix (compare at the same orbital point).** `GetBurnVector` took the planned orbit's velocity at the vessel's own true
   anomaly (measured from the planned periapsis; on a circle from the node's point) and subtracted the vessel's velocity now. A node-time
   comparison was also tried first: the back-propagated current orbit does not pass the node point after the burn starts, so it also
   fails the late case.
   - Sim, lit 27 s after the node, same cut rules: delivered 947 m/s (+14), apoapsis 75.9 km. Neither closes the orbit; the sim gives no clear
     gain over the original.
3. **Full ascent with the candidate fix (the game): runaway.** Launch: `-harness editor-part-mods -mods-parts 0 -mods-flight-computers 1
   -mods-autopilot ascent -mod-log info`, native host with the 62-entry list named in the run brief, `PERIAPSIS_QUALITY=0`, `--max-fps 30`,
   `--audio-driver Dummy`, `-install` = KSP-modtest, fresh saves `C:/tmp/p1900-saves-1`, `-content-settings C:/tmp/p1900-cs-1.cfg`, log
   `C:/tmp/p1900-run1/godot.log`. Numbers from its `[ascent-sample]` and node lines:

   | UT (game s) | Event | ap (m) | pe (m) | remaining (m/s) |
   |---|---|---|---|---|
   | 11932 | Before the burn, node placed | 80020 | -390056 | 932.02 |
   | 11934 | Burn starts (1500 kN, stage 3) | | | 916.42 |
   | 11958 | Remaining falls to its least | 80055 | 79989 | 78.04 |
   | 11960 | Remaining turns back up | 80129 | | 138.59 |
   | 11970 | Stage 3 gone, stage 1 at 250 kN | 112684 | -61101 | 578 |
   | 12083 | Orbit runs away | 2657781 | -21556 | |
   | 12356 | Last sample before the run was stopped | 2657781 | -21556 | |

   The remaining burn never reaches 0.1 m/s; its least is 78 m/s at the moment the orbit is 80 km by 80 km. MechJeb only cuts under 0.1 m/s
   or after a 90-degree turn, so the engines kept burning until the stage ran out. The phase-matched target cannot be reached by a burn aimed
   along the remaining vector (the phase moves as the vessel moves), so the remaining has a floor. Plan 1897's node-time form reached 0 at
   about UT 11958 (apoapsis 176 km after the overshoot) and so cut; the candidate does not.

4. **Stop.** The run was stopped by hand at UT 12356 (its sample span runs to 1800 flight seconds). The stop used `Stop-Process` matched on
   the run folder's path in the command line; it also ended three `bash.exe` processes that matched the same path. Those were not this
   agent's to end. Check the owner's shells.

## Where the fault is

- Modhost only. `ManeuverNode.GetBurnVector` is a stand-in in `modhost/Stubs/Assembly-CSharp/World.cs`; `sim/` does not read it. No core
  `sim/` change, so nothing to port to `main`.
- The 1897 cut is late for a reason the remaining-burn formula alone does not explain: the executor lights 27 s after the node (node 11906
  planned, burn 11933 to 11958 in plan 1897), so a burn aimed along a fixed direction overshoots the circular orbit. A cut law that waits for
  the remaining burn to reach zero needs the remaining burn to reach zero, which the phase form does not do.

## Next step (not done here)

- Find the late-start cause in the node executor (why ignition is 27 s after the node: MechJeb's lead is half the burn time, about 13 s,
  and the executor's own timing is the first thing to read: `MechJebModuleNodeExecutor.TickBurn` lead, in the DLL's IL), and check whether
  it is a stand-in time (`UT`, `Planetarium.GetUniversalTime`) problem.
- Keep the same-time remaining burn unless a replacement reaches zero in the game; judge any replacement by the full ascent (80 to 120 km),
  not by the sim alone.

## Tests

- `modhost/Tests/ManeuverNodeRemainingBurnTests.cs`: unchanged from 5cc1f3c5 in this commit (the flight-sim tests were not kept: the candidate
  they tested is not committed). The candidate and its tests are in the agent's scratchpad, not in the repo.
- Quick tier with the candidate in place (not committed): Data 1335 passed, Sim 6194 passed (1 skipped), ModHost 293 passed / 2 failed (the two
  new flight-sim tests, which checked the candidate against 80 to 120 km). Build: `dotnet build godot/Periapsis.Godot.csproj --no-incremental`,
  0 warnings, 0 errors.
