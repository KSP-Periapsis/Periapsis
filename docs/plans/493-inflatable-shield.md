# 493-inflatable-shield.md — the 10 m inflatable heat shield in flight: the heat area follows the inflated cube, the jettison button is named from the install

**Status:** DONE (2026-10-22). Shared sim (Godot head consumes it; Unity frozen).
**Branch:** `493-inflatable-shield`
**Fixes:** the known-bugs entry "Inflated 10 m heat shield: the heat area is not checked against the inflated shape" (deleted from the list). Owner pre-approved; no separate approval stop. Follows plan 490.

## Problem and cause

Plan 490 left the owner's report on the inflatable shield unchecked end to end. Read in flight:

- The inflation (its own button, one shot, `disableAfterPlaying`), the unstaged jettison, the inflated drag cube and the saved state all worked (plans 193, 490).
- **The heat did not follow the shape.** `BuildThermalSnapshot` read the exposed and radiating area from the cached drag occlusion plus the fairing enclosures but never from the deploy cube overrides the drag step applies (`DeployCubeOverrides`). Every deployable (an inflated shield, an open bay, extended gear, panels) was heated by its folded cube: the shield by 28 m2 where it flies 220 m2.
- **The part window's jettison button read "Decouple here"** for the five shields, whose `ModuleDecouple` names the button (`menuName`, `#autoLOC_502004`, "Jettison Heat Shield").

## Solution

- `DemoFreePlaySession.Thermal.cs`: the thermal snapshot applies `DeployCubeOverrides` to the occlusion, the same overrides the drag step uses, so the part that leads into the flow for drag is the part that heats.
- `PartStagingEligibility.DecoupleMenuName` reads `ModuleDecouple.menuName` through the install's localization dictionary; `PartActions` uses it for the decouple button (every other decoupler keeps "Decouple here").

## Outcome

- `InflatableShield493Tests` (install-backed, `PERIAPSIS_KSP_INSTALL` set; the shield on a pod built in the editor, flying tail first at 60 km, 2,500 m/s): folded, the shield's radiating area is cube `B` (27.96 m2) with 3.6 m2 exposed; after the button and 3.5 s it is cube `A` (220.13 m2) with 71.9 m2 exposed; the button reads "Inflate Heat Shield" and is disabled afterwards; three stage presses fire the engine and leave the shield on the craft with no debris vessel; the part window lists "Inflate Heat Shield" and "Jettison Heat Shield"; the saved flight has the shield `Extended` at fraction 1; an 8 s dive at 55 km, 2,800 m/s puts 2.2 MW into the folded shield and 40.6 MW into the inflated one.
- Not done: no harness re-entry scenario (none exists; the sim tests fly the same session). `restrictedNode = top` on the module (inflation blocked while the node is occupied) is not modelled; the install's own meaning of it is unread, so it is not guessed.
