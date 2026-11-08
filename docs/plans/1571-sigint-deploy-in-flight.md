# Plan 1571: the SIGINT dish deploys in flight, and its relay works only when it is out

**Branch:** `1571-sigint-deploy-in-flight`. Task doc: `1571-sigint-deploy-in-flight-task.md`. Owner report 2026-11-08: DMagic's `dmSIGINT.Small` attaches (plan 1563), "Deploy Dish" works in the editor, but in flight there is no way to deploy it.

## Problem

`dmSIGINT`, `dmSIGINT.End`, `dmSIGINT.Small` carry `DMSIGINT` with `oneShot = true`, `showStartEvent = true`, `animationName = dishDeploy`, and a RELAY `ModuleDataTransmitter` with `DeployFxModules = 0`. Plan 1548 made the DMagic animate module's stock equivalent a toggle only when neither `oneWayAnimation` nor `oneShot` is set, so a one-way clip had no flight button (the editor's open/close choice does not need it). Same gap on the bio drill, the X-ray drill, DAN and the laser (`oneWayAnimation = true`, `showStartEvent = true`; census in `Install_every_dmagic_one_way_deploy_part_has_a_flight_toggle`). The recon scopes hide the button (`showStartEvent = false`) and deploy with their experiment: no gap. Also the relay worked stowed (the transmitter was never tied to the clip), and an experiment reset closed the clip of a one-shot dish.

## Change

- `DMagicScienceModuleDefinition`: a one-way or one-shot clip whose `showStartEvent` (default true) shows the Deploy button writes `periapsisManualToggle = true` and the stock one-shot key `disableAfterPlaying = true` into the stock animate block. The existing one-shot path (plans 193/529) then offers the button, spends it when out ("already played") and refuses a second press. **[H]** that `showStartEvent` defaults to true in the mod's code.
- `ModuleBehaviourRegistry.TransmitterFollowsPartAnimation(part)`: a `ModuleDataTransmitter` that names `DeployFxModules` on a part with a module that drives the clip (plan 1559's `DrivesPartAnimation`). Read once per definition.
- Session: `IsDeployGatedAntenna` (stock deployable antenna or such a part) decides the antenna summary (`AntennaSummaryOf`: not active, no relay) and `BestAntenna` ("the antenna is not extended": no transmission, no packet charge). The antenna Deploy/Retract buttons stay with `IsAntennaName`.
- `PlayExperimentAnimation`: an experiment reset does not close a one-shot clip.

## Outcome

`DMagicScienceTests.Install_the_sigint_dish_deploys_in_flight_and_relays_only_when_out` (modded copy, `dmSIGINT_Small` on a pad): stowed `relay none`, dish antenna inactive, transmit refused "the antenna is not extended"; the part window offers "Deploy Dish" (enabled); after it, deploy phase Extended, `relay 1 Tm`, the button disabled and a second press refused. The census lists dmSIGINT, dmSIGINT.End, dmSIGINT.Small, dmbioDrill, dmDAN, dmsurfacelaser, dmXRay as one-way deploy parts, all toggleable; all three SIGINT dishes tie their relay. No screenshot (sim-only change).
