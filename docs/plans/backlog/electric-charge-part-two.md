# electric-charge-part-two.md — Electric charge, part two

**Status:** STUB; plan 245 (2026-10-14) added the part-window generation line (solar EC/s) and the reaction-wheel / drive-motor draw lines (open: per-part constant draws, which the EC step pools); plan 208 (2026-10-13) did drills and ore processors (open: core heat for them, a seeded abundance field, a scanner); plan 195 (2026-10-12) did the fuel cells and plan 197 probe hibernation; plan 121 (2026-10-10) did the control-loss rule, lights (draw, switch, save) and the tracking angle (wrap, save). Was: STUB (2026-10-09). Not planned yet. When picked up, give it the next plan number, rename it to
`docs/plans/NNN-electric-charge-part-two.md`, and write the full plan and task doc per `how-to-implement-a-plan.md`.
**Moved from:** `known-bugs.md` (the entries below, verbatim) — this is a missing feature, not a defect.

## Goal

Finish what plan 076 deferred: generation and draw lines in the part window, lights that draw power and can be switched, fuel cells, drills/ISRU, the lab and probe hibernation, the unmanned-unpowered control-loss rule, and tracking angles saved in flight saves.

## Already done (checked 2026-10-09)

- **HUD EC readout:** the Resources tool (plan 077) shows ElectricCharge and its net rate.
- **Generation from each panel's tracked normal:** `DemoFreePlaySession` rotates each panel's normal by its tracking
  angle (plan 076), so the old "visible sun tracking disagrees with generation's body +Y" entry is dropped.
- **Ion engines and rover motors on EC:** plans 082 and 077.

## Background (from known-bugs)

#### Plan 076 deferred — electric charge items not built — [recorded 2026-10-07, plan 076]

Plan 076 closed with these open (task doc has the detail): HUD EC readout; part-window generation/draw lines;
`DeployAnimationPresenter` rendering the sim's tracking angle (visual and generation can disagree); tracking
angles not saved in flight saves; light on/off action and draw (lights currently draw nothing); ~~ion engines
on EC~~ (done 2026-10-09, plan 082); ~~rover motor draw~~ (done 2026-10-08 on the 077
branch, with the empty-pool cutoff for wheels and rover drive); the unmanned-unpowered control-loss rule
(ticked in 076 but never enforced); drills/ISRU and the lab; the per-step EC benchmark (the step still allocates, because the inventory is
immutable); live checks of unfocused catch-up, EC save/load and empty-probe control loss.

#### The panel tracking angle is never wrapped — [seen 2026-10-08, plan 077]

`PanelTrackingState` keeps `CurrentAngleRadians` unwrapped (read 630° for an effective −90°). Harmless
now (the renderer uses the facing direction, not the angle), but it grows without bound.

## Before planning

- Re-measure: the numbers above were true when recorded; check them against current `main` first.
- Read the specs and earlier plans the background cites before choosing an approach.
