# 531 - Grabbing unit arm / disarm

Owner request 2026-10-23: the Advanced Grabbing Unit (`GrapplingDevice`) and the Small Grabbing Unit (`smallClaw`) get a toggle to arm them; default is shielded (disarmed).

## Findings

- Both parts carry `ModuleGrappleNode` plus a `ModuleAnimateGeneric` (`animationName = Deploy`, `startEventGUIName` Arm, `endEventGUIName` Disarm, `actionGUIName` Toggle Arming). The original's arming is that animation.
- The sim has **no capture / latching at all** today (no contact-latch code for claws; plan 193 only excluded grapples from the open/close toggle). So there is nothing to gate yet.
- The original allows no arming in the editor row (plans 521/529 exclusion kept).

## Change

- `AnimateGenericDeploy.IsGrapple`, `IsArmable` (claw with animate module; needs no drag cubes), `IsArmed(DeployState)` (animation position 1 only; arming in progress does not latch).
- Flight part window: the claw gets the Arm / Disarm button (module's own names via `ButtonLabel`); the existing "Toggle Arming" action-group entry (`ActionCatalogue`) drives the same toggle. The deploy animation steps and plays like the other generic animations.
- Saved with the vessel as `animTime` (existing writer / `CraftDeployStates`); absent means disarmed. A saved fraction snaps to the nearer end for a claw.
- Capture contact code is future work: it must call `AnimateGenericDeploy.IsArmed(state)` before latching.

## Outcome

`GrappleArming531Tests` (4) plus the plan 193 and 521 suites: 23 passed. Not verified: the claw's arm animation in a Godot harness run, and no latch test (no latch exists).
