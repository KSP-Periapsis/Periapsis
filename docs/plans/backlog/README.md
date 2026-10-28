# Backlog — plan stubs

Features and design gaps that are not defects, each as a stub plan: the goal and the diagnosis collected so far.
When one is picked up it gets the next plan number, moves to `docs/plans/NNN-<slug>.md`, and gets a full plan and
task doc per `../how-to-implement-a-plan.md`; delete the stub and its row here.

Defects stay in `../known-bugs.md`. When an open entry there turns out to be a missing feature, move it here as a stub.

| Stub | Feature |
|---|---|
| [`asteroid-comet-vessels`](asteroid-comet-vessels.md) | Comets, and what is left of asteroids after plan 688 (grab, drill, sample, contracts) |
| [`ground-crash-breakup`](ground-crash-breakup.md) | A ground crash breaks the craft up as in the original: parts over their `crashTolerance` explode, overloaded joints break, the survivors scatter as debris with their own physics (contact model and joint breaking; plan 727 diagnosed it) |
| [`pod-collect-all`](pod-collect-all.md) | Idea for later (owner, 2026-10-27: not for implementation now): a crewed pod gathers the craft's science, unlocked by a building level. Not in the original (plan 673) |
| [`electric-charge-part-two`](electric-charge-part-two.md) | Electric charge, what remains: the lab, an abundance scanner, the rest of core heat (plan 394 did the rest) |
| [`crew-iva-portraits`](crew-iva-portraits.md) | The crewed part's interior, what remains after plan 403 (rooms, seats and the first-person view are done; live props, window cameras, the room's own lighting, slim-suit rigs remain) |
| [`upscalers-and-frame-generation`](upscalers-and-frame-generation.md) | DLSS (NVIDIA's Godot fork), FSR 3 frame generation, driver-side options; revisit after FSR 2.2 |
| [`robotics-aero-on-links`](robotics-aero-on-links.md) | Engines and joint load on a moving link at their own points (plan 449 loads a joint with the whole vessel's specific force only; the link's air velocity is done, plan 682; owner chose to leave the load side) |
| [`load-craft-taller-rows`](load-craft-taller-rows.md) | Load-craft menu rows twice as tall, thumbnails twice the size (owner, 2026-10-28: queued) |
| [`mod-api-net8`](mod-api-net8.md) | Retarget the mod API and test plugins from netstandard2.1 to net8.0 now that the Unity head is gone (owner, 2026-10-28: queued) |

Godot head work has its own folder and roadmap: [`../godot/`](../godot/README.md).
