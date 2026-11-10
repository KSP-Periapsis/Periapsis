# Backlog — plan stubs

Features and design gaps that are not defects, each as a stub plan: the goal and the diagnosis collected so far.
When one is picked up it gets the next plan number, moves to `docs/plans/NNN-<slug>.md`, and gets a full plan and
task doc per `../how-to-implement-a-plan.md`; delete the stub and its row here.

Defects stay in `../known-bugs.md`. When an open entry there turns out to be a missing feature, move it here as a stub.

| Stub | Feature |
|---|---|
| [`asteroid-comet-vessels`](asteroid-comet-vessels.md) | What is left of asteroids and comets: the comet pack and unpack range overrides (no effect), and the open `[H]` design of `SpaceObjectRules` (`Q-ast-spawn`, needs the owner's readings); drill heat and rate (1385), the telescope's switch (1465) and geysers and near dust (1535) are done |
| [`pod-collect-all`](pod-collect-all.md) | Idea for later (owner, 2026-10-27: not for implementation now): a crewed pod gathers the craft's science, unlocked by a building level. Not in the original (plan 673) |
| [`threaded-fuel-drain`](threaded-fuel-drain.md) | Idea for later (owner, 2026-11-10): spread the fuel drain over cores inside a tick; measure its cost first, drop it if under about 1 ms a frame |
| [`crew-iva-portraits`](crew-iva-portraits.md) | The crewed part's interior, what remains after plans 403 to 1469 (rooms, seats, gauges, window cameras, lighting, normal maps and the slim suit everywhere are done; other rooms, switches and screens, unbound clips remain) |
| [`upscalers-and-frame-generation`](upscalers-and-frame-generation.md) | DLSS (NVIDIA's Godot fork), FSR 3 and FSR 4, frame generation, driver-side options; upscalers (custom-upscaler API, XeSS and DLSS test branch; FSR 3/4 wait for upstream) are planned in [`1601-fsr3-fsr4`](../1601-fsr3-fsr4.md) |
| [`robotics-aero-on-links`](robotics-aero-on-links.md) | Engines and joint load on a moving link at their own points (plan 449 loads a joint with the whole vessel's specific force only; the link's air velocity is done, plan 682; owner chose to leave the load side) |
| [`mod-support-queue`](mod-support-queue.md) | The modules of the modded test copy that plans 1452 and 1464 left unbuilt (the WBI sample arm and crane servos, the hidden legacy reactors; multi-jettison done by plan 1534) and plan 1476 (DMagic's anomaly, asteroid and seismic modules) |

Godot head work has its own folder and roadmap: [`../godot/`](../godot/README.md).
