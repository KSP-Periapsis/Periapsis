# 247-eva-chute-canopy.md — A person's open chute is drawn

**Status:** DONE (2026-10-14). One item of `backlog/crew-and-eva-part-two` (plan 196 opened the chute in the sim but
drew no canopy). No steering yet.

## What changed

- `EvaChuteCanopy` (added beside the smoke on the host by `BodyRenderer.Awake`): while the controlled person's chute
  is open (`Session.EvaChuteState.IsOpen`), a project-authored dome in alternating orange and white gores with four
  risers, 3 m above the person, pointing away from the centre of the body below. Radius 0.35 × 2 m semi-deployed growing
  to 2 m deployed with the deploy fraction, flatter when full. Sizes in metres through the person's vessel root;
  three `Standard` materials (orange, white, risers), every face in both windings so it shows from below. Values are
  project choices.

## Verification (2026-10-14, Editor, harness)

| Check | Result |
|---|---|
| Drop and open (`Eva`, `PlaceAboveVessel(1, 600, 0)`, `DeployEvaChute`) | Deployed 1.00 at 523 m, descending 2.4 m/s; striped canopy above the person, risers meeting at the harness |
| Hidden when not open | Canopy object inactive unless `IsOpen` |
| Header test | Passes (new file carries the header) |

Not checked: the semi-deployed size on the way down (the chute went straight to deployed below 1,000 m).
