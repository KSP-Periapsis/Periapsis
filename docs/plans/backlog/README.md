# Backlog — plan stubs

Features and design gaps that are not defects, each as a stub plan: the goal and the diagnosis collected so far.
When one is picked up it gets the next plan number, moves to `docs/plans/NNN-<slug>.md`, and gets a full plan and
task doc per `../how-to-implement-a-plan.md`; delete the stub and its row here.

Defects stay in `../known-bugs.md`. When an open entry there turns out to be a missing feature, move it here as a stub.

| Stub | Feature |
|---|---|
| [`asteroid-comet-vessels`](asteroid-comet-vessels.md) | Comets, and what is left of asteroids after plan 688 (grab, drill, sample, contracts) |
| [`pod-collect-all`](pod-collect-all.md) | Idea for later (owner, 2026-10-27: not for implementation now): a crewed pod gathers the craft's science, unlocked by a building level. Not in the original (plan 673) |
| [`crew-iva-portraits`](crew-iva-portraits.md) | The crewed part's interior, what remains after plan 403 (rooms, seats and the first-person view are done; live props, window cameras, the room's own lighting, slim-suit rigs remain) |
| [`upscalers-and-frame-generation`](upscalers-and-frame-generation.md) | DLSS (NVIDIA's Godot fork), FSR 3 frame generation, driver-side options; revisit after FSR 2.2 |
| [`robotics-aero-on-links`](robotics-aero-on-links.md) | Engines and joint load on a moving link at their own points (plan 449 loads a joint with the whole vessel's specific force only; the link's air velocity is done, plan 682; owner chose to leave the load side) |
| [`alarm-clock`](alarm-clock.md) | The original's built-in alarm clock (owner, 2026-11-02: stock, not the mod); next free slot |
| [`language-support`](language-support.md) | Game, mod and our own UI text in the player's language (owner, 2026-11-02); take it when the rest of the queue is empty |
| [`mod-support-queue`](mod-support-queue.md) | Mod support after plan 1387, in the owner's order (2026-11-02): Community Tech Tree check, then Contract Configurator investigation, then SCANsat (last) |

Godot head work has its own folder and roadmap: [`../godot/`](../godot/README.md).
