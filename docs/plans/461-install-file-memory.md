# 461-install-file-memory.md - the hub's working set: five whole reads of a 526 MB install file and a catalogue that kept two of them (shared `data/` and the Godot head)

**Status:** DONE (2026-10-21). `data/` (engine-free, used by both heads) and a harness measurement in the Godot head. Branch `461-install-file-memory`.
**Fixes:** the "Godot hub: a fresh hub holds 3.4 GB of working set" entry of `known-bugs.md` (rewritten to what is left); the "space centre's buildings keep the CPU at about 16 ms" entry is rewritten with what was tried (below), not removed.

## Problem

A fresh hub held 3.4 GB of working set (plan 345: "1.36 GB managed, the rest native, not examined"), 4.4 GB on the laptop after the JIT warm-up of plan 401. The tour harness now reports `managed live` (the heap after a full collection) beside the working set: **1,277 MB live** at the fresh hub, with a managed heap that peaked at **2,416 MB** during the load.

## Diagnosis

`PERIAPSIS_ASSET_TRACE` (a temporary line in `SerializedFile.Parse`, not kept) listed every whole-file read of the load: the install's `sharedassets9.assets` (526 MB) was read into a new array **five times within two seconds** (the body catalogue, the elevation bindings, the science values, the atmospheres and the stored rotations; each `File.ReadAllBytes` then `SerializedFile.Parse`), and `BodyTextureCatalog` read every `.assets` file whole (the same 526 MB, `sharedassets0.assets` 201 MB and some twenty small ones) and **kept the array in every `TextureEntry`** (`AssetsData`, for the inline pixel reads later): 727 MB of the live heap for the life of the catalogue, to serve the handful of textures that are read afterwards. The five transient copies were the peak (about 2.4 GB of large-object-heap garbage the collector had not returned) and about a second of reading and zeroing 526 MB each.

## Change

- `BodyTextureCatalog.ScanFile` opens each file (`SerializedFile.Open`, file-backed) and reads only the Texture2D objects' own bytes to parse their headers; an entry keeps the file's path and the object's offsets, and `ReadPixelBytes` reads an inline texture's object from the file when it is asked (a streamed texture's pixels come from its `.resS` file as before). `TextureEntry.AssetsData` is gone.
- `SharedAssetBytes.Read` (`data/Scene`): one read of a file of 64 MB or more, kept for six seconds after its last use and let go; the five readers of `sharedassets9.assets` (`BodyCatalogue`, `BodyElevationCatalog`, `BodyScienceReader`, `StockBodyConfigGenerator` twice) take it from there. Readers only read the array.
- Tour harness (`TourCheck`): `managedLiveMB` (heap after a full collection) and `workingSetAfterGcMB` in each row and in the log line.

## Outcome

Laptop (shared with other agents), `-harness tour -tour-bodies 1 -tour-quality 0`, fresh hub, the same build before and after:

| | before | after |
|---|---|---|
| managed heap live (after a full collection) | **1,277 MB** | **470 MB** (470 to 578 over the whole tour) |
| managed heap as the harness read it | 1,771 MB | 965 to 971 MB |
| peak managed heap during the load | 2,416 MB | 618 MB |
| process working set, fresh hub | 4,379 MB (4,504 and 4,258 in two other runs) | 3,281 to 3,565 MB |
| process working set over the tour (steps 2 to 6) | 4,571 to 4,891 MB | 3,378 to 3,442 MB |
| load of a new game's hub | 18.8 s ("Loading the game's data" 3,478 ms) | 17.0 s (2,807 ms) |

The held conditions of the tour pass (hub after the tour: frame time 1.04 of the fresh hub, scene nodes 1.025). Harness `hub` and `editor-catalogue` pass.

## The hub's CPU time: tried, not kept

The entry said "batching or merging the static facility meshes per material is the lever". It was built and measured (`FacilityTreeBuild` merging the opaque, unanimated objects of a building into one mesh with a surface per material in the holder's space, a grid in `MeshRayCast` so a merged building is not ray-cast triangle by triangle) and **removed again**: the 11 buildings draw **301 surfaces** and 283 after merging, because each object carries its own materials (the R&D building: 38 meshes, 102 surfaces before and 102 after; the Administration building 33 before and after). In the hub view the draw calls went 522 to 506 and the render thread's CPU time 4.5 to 3.4 ms (inside the run-to-run noise of this machine), while a merged building is one instance that culling can no longer drop in parts and a ray from the clamp towers meets all of it. A merge needs one material per building (a texture atlas), which is a different plan. On this laptop the hub is GPU-bound (17 of 19.9 ms at 1920x1175, Low); the CPU-bound 16 ms of the owner's desktop was not measured here.

## Tests

`BodyTextureCatalogFileBacked461Tests` (Data, install-backed): for the smaller `.assets` files, an inline and a streamed texture each give the same pixels from the file-backed catalogue as from the whole-file read. The texture-name tests (the install catalogue) pass. Full `dotnet test` with `PERIAPSIS_KSP_INSTALL` set: Data 1,395 of 1,395, Sim 4,520 of 4,520.
