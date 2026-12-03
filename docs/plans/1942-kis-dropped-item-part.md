# 1942: KIS dropped item carries its own part, placed where KIS put it

**Status:** partly done. Done: the refusal rollback exercised (plan 1937 item 4), the harness flag for it, a sim path for a free-floating item (`World.AddDroppedPart`, `DemoFreePlaySession.SpawnDroppedPart`), and the drop uses it at KIS's offset from the container. Not done: a picture of the item resting on the ground (the close-up does not show it; see Findings), and the GUI context-menu drop.

## Runs

Harness: `editor-part-mods -mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide -mods-kis-drop 0 -sun-elevation 70`, the 1891 list plus `KIS` (`-mods` and `PERIAPSIS_MODHOST_NATIVE_MODS`), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_HARNESS_STALL_S=600`, `--max-fps 30 --audio-driver Dummy`, install read only, fresh `-saves` and `-content-settings` per run.

| run | change | result |
|---|---|---|
| 1 | none (baseline) | drop done, 0 exceptions; sim probe spawned by name `KIS_wrench` (mass 2 kg from its config), 1 part; sim vessels 1 -> 2; pick-back done, 3 items after 5 s |
| 2 | `-mods-kis-refuse` (forced refusal first) | refused: the stand-in load threw in `KIS_Shared.CreatePart`; items 3 after the refusal; then the normal drop, pick-back, 3 items |
| 3 | sim item at KIS's offset (`SpawnDroppedPart`) | forced refusal as run 2; offset from the container (stand-in axes) -0.017, 0, 0.024 m; the sim item spawned as `KIS_wrench_dropped_…` from vessel 0; pick-back removed it; 3 items again |
| 4 | close-up camera pulled back (1.6, 1.4, 1.6 m) | same drop; close-up target (0.44, -1.24, 1.67) |

Picture `p1942-wrench.png` (run 4, in the run folder): dark, looking up at the pad's grate. The wrench is not identifiable in it. Run 3's close-up (0.45, 0.30, 0.45 m) was dark too.

## Findings

- The sim probe is spawned with part name `KIS_wrench`, not `probeCoreOcto.v2`. The name `probeCoreOcto.v2` appears only in the container's own vessel list (`[probeCoreOcto.v2, KIS.Container2]`), which is the craft's root.
- The item's drawn position is not confirmed. The close-up target sits at about y = -1.24 in scene axes, near the pad's surface level, so the item may rest under the pad grate rather than on the ground. Check it against the sim's surface height.
- Falling is not confirmed: the item is unpacked by the bubble like debris (a rails vessel within range), but no run recorded its altitude over time.
- The drop offset is read in the stand-in world's axes and taken as the sim's Godot axes (sim = (x, -z, y)). The KIS rotation of the stand-in is not transferred: the item starts with the craft's attitude.
- The GUI context-menu drop is not driven: the harness calls `KIS_Item.Drop` directly, the call the context menu makes; the menu itself is not reached.

## Checks

- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`, the install set): Data 1335 passed; ModHost 361 passed, 7 skipped; Sim 6210 passed, 1 skipped; 0 failed.
- `--no-incremental`, 0 warnings and 0 errors: `modhost/Runtime`, `modhost/Tests`, `sim`, `godot`.
- No unit test for `AddDroppedPart` was added; the new path mirrors the debris spawn, which the Sim suite covers.
