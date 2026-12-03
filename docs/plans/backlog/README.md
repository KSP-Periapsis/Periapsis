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
| [`near-future-isp-curve-tangents`](near-future-isp-curve-tangents.md) | Main branch: the Near Future Propulsion port builds its Isp-thrust curve with the mod's zero tangents and its atmosphere curve with the mod's keys 0, 1, 4 (found by plan 1624; our curve evaluator is right) |
| [`modset-round-trip-flake`](modset-round-trip-flake.md) | Main branch: `ModSetTests.The_list_round_trips...` failed once under load (plan 1635); a file-sharing race in `ModSet.Write`/`Read` [H], not reproduced by plan 1636 |
| [`part-model-in-absent-mod`](part-model-in-absent-mod.md) | Main branch: the catalogue lists parts whose model lives in a mod the install lacks (DMagic's 13 storage-system parts; found by plan 1638) |
| [`restock-clamp-measure-outside-tree`](restock-clamp-measure-outside-tree.md) | Main branch: `LaunchClampNodes.MeasureMeshLength` reads a global transform before the node is in the tree (4 errors with ReStock; found by plan 1638) |
| [`tracking-pad-click-timeout`](tracking-pad-click-timeout.md) | The `tracking` harness scenario's last step (the flight from the pad click) times out, on the stock install too (found by plan 1641; not checked on main) |
| [`patch-oracle-corpus-cache`](patch-oracle-corpus-cache.md) | The patch oracle tests fail 3 of their checks against the mod copy's rewritten cache (found by plan 1650; not checked on main) |
| [`mod-support-queue`](mod-support-queue.md) | The modules of the modded test copy that plans 1452 and 1464 left unbuilt (the WBI sample arm and crane servos, the hidden legacy reactors; multi-jettison done by plan 1534) and plan 1476 (DMagic's anomaly, asteroid and seismic modules) |
| [`mod-branch-merge-followups`](mod-branch-merge-followups.md) | What the overnight check of the mod branch (plans 2104 to 2107, 2026-11-29) left: the suite state at the push, one open question on the patch reader, unmeasured envelope points, stale docs |
| [`eva-carry-in-hands-stock`](eva-carry-in-hands-stock.md) | Paused 2026-11-30 (owner): the stock carry-in-hands plan 2117 (branch `2117-eva-carry-in-hands`, commit 5dedf18c) in favour of KIS's own EVA grab (plan 2119); its stock rules are unconfirmed |
| [`kis-eva-followups`](kis-eva-followups.md) | What plan 2119 left of KIS on a person outside: attach with a tool, the pointer's own keys, equip as a part and a helmet item, a grab of several parts, a pod inventory and `onCrewTransferred`, a carried KAS connector into a hook or harpoon and the hose connector, a real keyboard and mouse |
| [`modded-startup-log-clean`](modded-startup-log-clean.md) | Owner's goal (2026-12-03): a clean save with all mods logs no warnings or errors; 10 remaining kinds of line from the owner's run, easiest first (own warnings at the wrong level, Kerbal Changelog's save, missing stand-ins for FAR and KSPTextureLoader, ReStock's missing urls, a patch reference form) |

Godot head work has its own folder and roadmap: [`../godot/`](../godot/README.md).
