# Backlog — plan stubs

Features and design gaps that are not defects, each as a stub plan: the goal and the diagnosis collected so far.
When one is picked up it gets the next plan number, moves to `docs/plans/NNN-<slug>.md`, and gets a full plan and
task doc per `../how-to-implement-a-plan.md`; delete the stub and its row here.

Defects stay in `../known-bugs.md`. When an open entry there turns out to be a missing feature, move it here as a stub.

| Stub | Feature |
|---|---|
| [`mach-effects`](mach-effects.md) | Mach streaks and re-entry plasma around fast craft, plus part glow from skin temperature |
| [`pod-collect-all`](pod-collect-all.md) | Idea (owner): a crewed pod gathers the craft's science, unlocked by a building level |
| [`grapple-capture`](grapple-capture.md) | Armed grabbing units latch onto what they touch (plan 531 added only the arm toggle) |
| [`crew-and-eva-part-two`](crew-and-eva-part-two.md) | Crew and EVA, part two (plan 395 built run, lamp, helmet, traits shown; experience and g blackout remain, no data) |
| [`electric-charge-part-two`](electric-charge-part-two.md) | Electric charge, what remains: the lab, a seeded abundance field and scanner, the rest of core heat (plan 394 did the rest) |
| [`deployed-drag-cubes`](deployed-drag-cubes.md) | Drag follows deployment state (only comet/asteroid `TypeA`..`TypeI` left, waits for asteroid vessels) |
| [`crew-iva-portraits`](crew-iva-portraits.md) | The crewed part's interior, what remains after plan 403 (rooms, seats and the first-person view are done; live props, window cameras, the room's own lighting, slim-suit rigs remain) |
| [`upscalers-and-frame-generation`](upscalers-and-frame-generation.md) | DLSS (NVIDIA's Godot fork), FSR 3 frame generation, driver-side options; revisit after FSR 2.2 |
| [`robotics-aero-on-links`](robotics-aero-on-links.md) | Air flow, wings, drag and thrust on a moving link at their own points and on their own joint (plan 449 loads a joint with the whole vessel's specific force only) |

Godot head work has its own folder and roadmap: [`../godot/`](../godot/README.md).
