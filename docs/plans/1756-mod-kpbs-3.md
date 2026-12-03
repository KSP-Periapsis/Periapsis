# 1756: KPBS, third pass: the landing leg, the corridor and the fuel cell's power

**Status:** done on branch `mod-kpbs-3` (squash-merged into `experimental-native-modssupport`, never `main`).
**Builds on:** plan 1752 (`1752-mod-kpbs.md`).

## Goal
Three questions left open by 1752: why the landing leg's window shows no "Toggle gear", what the corridor's nodes module does, and whether the fuel cell makes electric charge once started.

## Outcome

1. **Landing leg (`KKAOSS_Landing_Leg_g`): it has a toggle; the sweep did not show it.** The flight window's Deploy row is built from `PartActions` (`isLeg`, `AddDeployToggle`), and it reads **"Deploy leg"**, turning into **"Retract leg"** once extended. The data layer's `Toggle gear` label is the catalogue's name for the Gear action group (the G key), which the window never shows. The harness sweep counted only the window's action buttons, so the leg read "0 buttons" and its Deploy row was never pressed. Measured after this plan's harness change: the row is "Deploy leg", pressing it gives "Extending 0,23", and `kpbs-leg-window.png` shows "Retract leg" under DEPLOY. No flight-path code changed. Whether the label should read "Toggle gear" is a wording choice for the owner.

2. **Corridor nodes (`ModuleKPBSCorridorNodes`, 4 parts: `corridor_4end`, `corridor_6end`, `CrossSection_g`, `Drill_g`).** Its fields are `nodeNames = front`, `transormNames = Base_Front`, `showAllWithNoAttachment = false`: an "adaptive part" that shows or hides its front mesh (the `Base_Front` transform) according to whether something is attached at the `front` node. It has no action and no readout, so its window is empty by design. Nothing in the core hides or shows the transform by attachment, so the front end is always drawn. That is a visual gap, not a window gap: recorded in `docs/plans/known-bugs.md`, not fixed (it needs a per-node mesh visibility rule, which is more than a small change).

3. **Fuel cell (`KKAOSS_Fuelcell_Tank`): it does not make charge in this setup.** Stacked under a stock `fuelTank` (LiquidFuel 180, Oxidizer 220) and started with "Start Fuel Cell", the window reads "Status: Missing resources or no room" and the button turns to "Stop Fuel Cell". Electric charge on the craft falls rather than rises: 252.01, 251.90, 251.79 of 260 at 0, 2 and 4 s. The fuel cell's own inventory holds ElectricCharge only. The earlier 1752 line that the converter "actually runs" is not confirmed here: the DLL does run and reports its status, but it does not see the stacked propellant. The cause is not diagnosed (the DLL's resource reads through the host, or the sim's delivery to a mod converter). Recorded in `docs/plans/known-bugs.md`, replacing the older "stays inert" entry.

## Changes
- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`: the sweep's window row names the deploy row (`deploy [...]`) and presses an enabled deploy row like an action; `KKAOSS_Fuelcell_Tank` joins the stack-fed parts (under the stock `fuelTank`); `-mods-kpbs-power` (with `-mods-part-sweep`) samples the craft's electric charge every 2 s after the presses and writes the fuel cell and leg windows as `kpbs-fuelcell-window.png` and `kpbs-leg-window.png`.
- `docs/plans/known-bugs.md`: the fuel cell entry rewritten from the measurement; the landing-leg entry deleted (no longer open: the toggle is there); the corridor's visual gap written under the fuel-cell entry.
- Probe files `modhost/Tests/KpbsProbeTmp.cs` and `tests/Periapsis.Sim.Tests/KpbsProbeTmp.cs` deleted.

## Runs
- `editor-part-mods -mods-part-sweep -mods-kpbs-power -mods-part-list KKAOSS_Fuelcell_Tank,KKAOSS_Landing_Leg_g` with `-mods ModuleManager,CommunityCategoryKit,CommunityResourcePack,PlanetaryBaseInc` and `PERIAPSIS_MODHOST_NATIVE=1 PERIAPSIS_MODHOST_NATIVE_MODS=PlanetaryBaseInc`: scenario passed, JSON `C:/tmp/kpbs3-run/out2/harness-editor-part-mods.json`.
- Pictures in `C:/tmp/kpbs3-shots/`: `kpbs-leg-window.png` (leg window, Deploy row "Retract leg"), `kpbs-fuelcell-window.png` (fuel cell window: 242.0 of 250.0 ElectricCharge, "Missing resources or no room", "Stop Fuel Cell"), `partsweep-editor.png`, `partsweep-throttle.png`, `partsweep-flight.png`, `partsweep-b9.png` (the sweep's own pictures).

## Not done
- The fuel cell does not make charge: the cause is not diagnosed (see known-bugs).
- The corridor's front mesh is not hidden or shown by attachment.
- The leg's deploy animation is not checked beyond the extend press (the leg reached "Extending 0,23" in the run).
- Tests: no sim code changed, so the quick tier is the check (see the hand-back).
