# Backlog — plan stubs

Features and design gaps that are not defects, each as a stub plan: the goal and the diagnosis collected so far.
When one is picked up it gets the next plan number, moves to `docs/plans/NNN-<slug>.md`, and gets a full plan and
task doc per `../how-to-implement-a-plan.md`; delete the stub and its row here.

Defects stay in `../known-bugs.md`. When an open entry there turns out to be a missing feature, move it here as a stub.

| Stub | Feature |
|---|---|
| [`transfer-to-target`](transfer-to-target.md) | Transfer window plans to the current target, a body or a vessel (owner, 2026-10-31) |
| [`contract-condition-checks`](contract-condition-checks.md) | Every condition of a contract line (distance, altitude, situation, experiment) as its own live checkbox, all contract types (owner, 2026-10-31) |
| [`comm-overlay-active-link`](comm-overlay-active-link.md) | Communication overlay option to show only the active (shortest) link path (owner, 2026-10-31) |
| [`pause-menu-load`](pause-menu-load.md) | Esc menu Load: pick persistent, autosave, quicksave or a named save (owner, 2026-10-31) |
| [`contract-rebalance`](contract-rebalance.md) | What plans 782 and 789 left of contract pricing: time and risk of hand-flown goals, capacity as a count (ports, power, a lab), tuning by play |
| [`contract-missing-types`](contract-missing-types.md) | What plans 783 and 789 left of expansion, mobile outposts, asteroid stations and field research: an accept-time baseline for an expansion, a driven mobile outpost, measuring the science of a research line (owner, 2026-10-29) |
| [`asteroid-comet-vessels`](asteroid-comet-vessels.md) | Comets, and what is left of asteroids after plan 688 (grab, drill, sample, contracts) |
| [`pod-collect-all`](pod-collect-all.md) | Idea for later (owner, 2026-10-27: not for implementation now): a crewed pod gathers the craft's science, unlocked by a building level. Not in the original (plan 673) |
| [`electric-charge-part-two`](electric-charge-part-two.md) | Electric charge: emptied (plans 394, 687, 788 did it) |
| [`crew-iva-portraits`](crew-iva-portraits.md) | The crewed part's interior, what remains after plan 403 (rooms, seats and the first-person view are done; live props, window cameras, the room's own lighting, slim-suit rigs remain) |
| [`upscalers-and-frame-generation`](upscalers-and-frame-generation.md) | DLSS (NVIDIA's Godot fork), FSR 3 frame generation, driver-side options; revisit after FSR 2.2 |
| [`robotics-aero-on-links`](robotics-aero-on-links.md) | Engines and joint load on a moving link at their own points (plan 449 loads a joint with the whole vessel's specific force only; the link's air velocity is done, plan 682; owner chose to leave the load side) |

Godot head work has its own folder and roadmap: [`../godot/`](../godot/README.md).
