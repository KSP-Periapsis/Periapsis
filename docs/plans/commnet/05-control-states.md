# CommNet 05: control and connection states

**Status:** DONE (2026-10-20), plan 429 (with steps 06 to 08). Differences from this draft: partial control is what an uncrewed vessel gets without a signal when the game does not require one (the install's own sentence), not a strength threshold; the matrix of what it keeps is a `[H]` in `ControlRules`; the state follows the connection after a two-solve hold. The record is `docs/38` section 8; the observations needed are items 13 to 15 there.

**Size:** L. **Depends on:** 03, 04. **Ships:** the gameplay effects of connection: full control, partial control (probe control limits) and none, with the messages and the existing hibernation interplay.

## Goal

With the network option on (step 08), an uncrewed vessel needs a home connection to be controlled. Crewed vessels (a command part with crew above the minimum) are always controllable. Without a signal an uncrewed vessel keeps flying on its last commands (an active burn is allowed to continue as the original does, **[VERIFY]**) but cannot accept new control input.

## What exists to build on

Control from command part (plan 089), probe hibernation (plan 197), vessel switching, the staging stack and flight input path (`FlightInputRules`), `ModuleCommand` minimum crew (probe core versus capsule), flight messages, SAS modes and hold, the control-lock concept (a vessel with no control has no pilot input).

## Data to decode

- `ModuleCommand` keys relevant: `minimumCrew` (0 for probes), and any key in the cfg that names a commnet requirement (a `hasHibernation`-like and a command module "needs signal" flag **[census whether the cfg has one]**).
- Probe core variants and which are exempt (some cores carry "crewed or connected" semantic only through minimum crew).

## New shared sim rules

- `ControlState`: Full, Partial, None. **[VERIFY all]**:
  - A vessel with crew meeting a command part's minimum is Full regardless of signal.
  - Uncrewed: with a home connection: Full; with no home connection: None.
  - Partial (a probe control mode limited by signal strength) exists in the original as an optional difficulty setting ("require signal for control" off means no effect; on means loss of control; a further option 'probe control limit' uses signal strength **[VERIFY exact]**). Implement as: partial = connected but signal below a threshold gives reduced control authority (no throttle changes, only SAS hold) **[VERIFY and keep optional in step 08]**.
- Hooks: `FlightInputRules` ignores pilot input (staging, throttle, attitude, manoeuvre node actions) when the vessel is uncontrolled; engine running state persists; SAS hold persists; autopilot-free vessels coast.
- Time warp and map view are never locked.
- Switching to an uncontrolled vessel is allowed (the original lets you view it; just no input).
- Connection-loss and -gain events: `ConnectionChanged` (for messages and for contracts).
- Interplay: a hibernating probe (197) is un-controlled but lights nothing; the network does not wake it.

## UI

Flight HUD indicator of control state (a small icon in the top bar: full signal bars, partial, none) with the text "no signal" overlay; throttle and staging controls greyed with a tooltip "no connection"; a flight message on loss and regain; the signal bars read the connection strength.

## Save format

None (derived). The network option is in `game.json` (step 08).

## Verification

Unit: control state matrix (crewed/uncrewed x connected/not), input gating by state (each action blocked or allowed per the rules), event firing on transitions with hysteresis. Harness: launch a probe without a relay, climb until it goes behind the home body's limb (or beyond antenna range), verify the lock, deploy a relay or fly back into range, verify the regain; a crewed pod is never locked.

## Risks

The exact partial-control behaviour is observation-led [VERIFY]. Locking input mid-burn could strand a player: keep the burn rule (engines continue) and a clear message; keep the whole thing behind the game option (step 08). Autosave and revert interplay: control state does not persist.

## Owner observations needed

[VERIFY] A probe losing signal mid-burn: does the engine continue, and can it be shut down; what the partial state allows; whether SAS holds; which inputs remain usable with no signal; crewed vessels with no signal.
