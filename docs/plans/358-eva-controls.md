# 358-eva-controls.md - EVA jump, the person's right-click menu with Plant flag, the jetpack on R, the original's EVA keys

**Status:** DONE (2026-10-19). Godot head; shared rules in `sim/` and `data/`. Unity is frozen (ADR-017): nothing under `unity/` was touched or checked. Branch `358-eva-controls`.

## Request

Owner's reports from testing a person outside: (1) Space does not make them jump; (2) a right click on them offers no "Plant flag"; (3) R (RCS) does not turn the jetpack on. Follow the original's behaviour and its default keys (`GameData/Squad/Controls/Qwerty.cfg`, by physical key, as plan 323 does).

## Causes

1. Space was the craft's stage key (`flight.stage`, craft only); a person's jump was Shift (the craft's throttle-up key) and the ground step ignored the up input anyway (`StepGround` never left the ground).
2. The person's part (`kerbalEVA`) had no actions in `GetAvailableActions`; its window opened (plan 268) with no buttons. Plant flag existed only as the U key.
3. R was `flight.toggle_rcs`, read only after the crew rules had returned for a person outside, and the person's pack had no on/off state: in free flight it always fired, on the ground it did nothing.

## What the original does (read from the install, not from any source)

`Qwerty.cfg` `EVA_*` (all with `modeMask = -1`): `EVA_forward/back/left/right` = W/S/A/D, `EVA_yaw_left/right` = Q/E, `EVA_Pack_up/down` = LeftShift/LeftControl, `EVA_Jump` = Space, `EVA_Run` = LeftShift, `EVA_TogglePack` = R, `EVA_Use` = F, `EVA_Board` = B, `EVA_Lights` = U, `EVA_ChuteDeploy` = P. The person part's module in `Squad/Parts/Prebuilt/kerbalEVA.cfg` carries `maxJumpForce = 10`, `linPower = 8.63`, `rotPower = 1`, `PropellantConsumption = 0.025`, `walkSpeed 0.8`, `strafeSpeed 0.5`, `runSpeed 2.2`.

## Design

- **Keys.** New actions `crew.eva_forward/back/left/right/yaw_left/yaw_right/up/down/jump` and `crew.toggle_jetpack` (control state Eva, defaults above), tested against `Qwerty.cfg` (`OriginalDefaultKeys323Tests`). The craft's own `flight.pitch_*`, `yaw_*`, `roll_*`, `throttle_up/down` are now Craft-only so they no longer double as the person's keys; I/K and J/L stay Both (the person's free-flight pitch and roll, our own [H], labelled so). `crew.plant_flag` stays U (the original's U is the EVA lights key; there is no EVA lights action yet).
- **Jump.** `EvaInput.Jump` (Space held); a fresh press while standing adds `EvaMotion.JumpSpeedMetresPerSecond(g)` along up and runs the step as a free one; holding the key does not bounce on landing; nothing in the air. The strength is `MaxJumpForce (10, cfg) x 0.05 s x g` [H] (the cfg gives the number, not how the original turns it into a speed): 4.9 m/s and a 1.2 m hop on the home body, proportional to gravity as the owner described. Walking velocity carries into the jump.
- **Jetpack = the RCS switch.** `RcsEnabled` is the person's jetpack while they are outside, so R, the RCS button and its lit state are one thing. Out of a craft in the air or in space the pack starts on, out of a craft standing on the ground off; boarding gives the craft its own RCS state back (`_craftRcsEnabled`). Off: no lift, thrust or turning (an open canopy still steers). On: thrust along the person's axes from the cfg `linPower` (read as m/s^2 with a full tank [P]), propellant `0.025` units/s per axis (cfg), turn `rotPower` 1 rad/s. Works in atmosphere too (drag is in the step). On the ground a pack that cannot beat gravity does not lift (plan 156).
- **Ground controls.** W/S walk, A/D strafe (`strafeSpeed` over `walkSpeed` times our walk speed [P]), Q/E turn, Space jump, Shift the pack's lift. Free flight: W/S/A/D thrust, Shift/Ctrl up/down, Q/E turn, I/K pitch, J/L roll.
- **Right and turn corrected.** The body frame is right-handed (+Z ahead, +Y up), so +X is the person's left: the free-flight "right" input pushed left, and a positive turn in the air was a left turn while on the ground it is a right turn. Both now match what the keys say (found when the new strafe check measured the drawn person; the older orbit check compared against the root's own axis and could not see it).
- **Menu.** Right (or left) click on the person opens their part window with: Plant flag (enabled on the ground, not holding a ladder; plan 350's `PlantFlag` with the next flag name), Board (the board key's rule; disabled with its reason out of reach), Jetpack on/off, Grab ladder / Let go of ladder, Open / Cut parachute. A person's window is titled with their name. Each runs `ExecuteAction` with `EvaPlantFlag`, `Board`, `EvaToggleJetpack`, `EvaLadder`, `EvaChute`.
- **Animation (plan 348's table).** Jump: `jumpStill_start` (`jump_forward_start` when moving) played once and its last pose held in the air, the matching `_end` clip once on landing (kept while walking on); with the pack on the `jp_` variants of every clip (idle, walk, side, back, turn, jump, float) and `openJetpack` / `closeJetpack` once on a switch. All `[H]` like the rest of the table.
- **Effects.** The person's pack is six nozzles (`DemoFreePlaySession.EvaPackThrusters`, placement [H]) driven through the existing RCS puff drawing: a puff at each nozzle whose axis is held while propellant lasts.

## Evidence

Tests (`EvaControls358Tests`, `CrewAnimationRules348Tests`, `CrewInputRulesTests`, `OriginalDefaultKeys323Tests`, `InputActionCatalogTests`): jump speed from the formula; a jump rises 1.19 m against 1.23 m expected and lands (bare sphere pod); no re-jump while held, a new press jumps; none in the air; pack off: no thrust or turn; pack on: dv 8.6 to 9.9 m/s over a second, propellant `0.025` units/s; strafe speed, no faster diagonally, to the right hand; right input and right turn agree on the ground and in the air; the menu lists the five entries, Plant flag plants one flag and is refused in the air, Board refused far away, Jetpack flips the switch, boarding restores the craft's RCS; the clip sequences for jumps and the pack.

Godot harness (`-harness eva -site pad -eva-script controls`, Crater Crawler, temp roots): jetpack starts off (RCS button faded); jump 1.186 m against 1.226 m, clips `jumpStill_start` then `jumpStill_end`; a real right click opens the person's window with the five buttons (`eva-menu.png`) and its Plant flag button plants one flag, drawn; D and A strafe to the person's right and left (1.52 m, clips `wkC_sideRight` and `wkC_sideLeft`); E turns toward the right hand; R switches the pack on (RCS lit, `openJetpack` then `jp_idle`, `jp_wkC_forward` walking, `eva-pack-ground.png`) and off. `-site orbit`: the pack starts on and lit; the four jetpack keys 8.8 m/s a second along the drawn axes (right now along the right hand); R off, W holds the velocity (0.0003 m/s) in `suspended`; R on, W 10.4 m/s in a second (expected 10.4) in `jp_suspended` with puffs (`eva-pack-flight.png`); E turns right in the air.

## Not done

- A run key (Shift on the ground, `runSpeed`), the walk speed is still the plan 348 value (2 m/s) and not the cfg's 0.8, and no EVA lights action (U): left for a pass over the person's speeds.
- Grab ladder in the menu is always enabled (a refusal is logged); there is no read-only "ladder in reach" query.
- Unity untouched.
