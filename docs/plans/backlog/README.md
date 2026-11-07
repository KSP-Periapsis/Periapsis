# Backlog — plan stubs

Features and design gaps that are not defects, each as a stub plan: the goal and the diagnosis collected so far.
When one is picked up it gets the next plan number, moves to `docs/plans/NNN-<slug>.md`, and gets a full plan and
task doc per `../how-to-implement-a-plan.md`; delete the stub and its row here.

Defects stay in `../known-bugs.md`. When an open entry there turns out to be a missing feature, move it here as a stub.

| Stub | Feature |
|---|---|
| [`mods-folder-restructure`](mods-folder-restructure.md) | What plans 1522, 1525, 1531 and 1532 left of moving mod support into `mods/<ModName>/` (registry, `Head/` mechanism, DMagic, ReStock, WBI, Animated Intakes, SCANsat, Firespitter, SystemHeat and the Near Future state drivers are done): the other Near Future modules, the antenna feed family (needs a core hook), the heat loop model's name, the compatibility rows of mods with no project |
| [`asteroid-comet-vessels`](asteroid-comet-vessels.md) | Comets, and what is left of asteroids after plan 688 (grab, drill, sample, contracts); plan 1456 added Sentinel's near-a-body filter and the named comet sample; left: the telescope's toggle and per-body spawn groups |
| [`pod-collect-all`](pod-collect-all.md) | Idea for later (owner, 2026-10-27: not for implementation now): a crewed pod gathers the craft's science, unlocked by a building level. Not in the original (plan 673) |
| [`crew-iva-portraits`](crew-iva-portraits.md) | The crewed part's interior, what remains after plans 403 to 1469 (rooms, seats, gauges, window cameras, lighting, normal maps and the slim suit everywhere are done; other rooms, switches and screens, unbound clips remain) |
| [`upscalers-and-frame-generation`](upscalers-and-frame-generation.md) | DLSS (NVIDIA's Godot fork), FSR 3 frame generation, driver-side options; revisit after FSR 2.2 |
| [`robotics-aero-on-links`](robotics-aero-on-links.md) | Engines and joint load on a moving link at their own points (plan 449 loads a joint with the whole vessel's specific force only; the link's air velocity is done, plan 682; owner chose to leave the load side) |
| [`language-support`](language-support.md) | Game, mod and our own UI text in the player's language (owner, 2026-11-02); take it when the rest of the queue is empty |
| [`mod-support-queue`](mod-support-queue.md) | The modules of the modded test copy that plans 1452 and 1464 left unbuilt (multi-jettison, the WBI sample arm and crane servos, the hidden legacy reactors) and plan 1476 (DMagic's anomaly, asteroid and seismic modules) |

Godot head work has its own folder and roadmap: [`../godot/`](../godot/README.md).
