# 211-biome-loading-ticker.md — The loading screen names the biomes it charts

**Status:** DONE (2026-10-13). A loading sub-line shows the biome being charted, then the part being loaded.
**Branch:** `211-biome-loading-ticker`

## Goal

While the game loads, a second line under the status text reads "Charting biomes: <body> — <biome>" and ticks through
every biome as the maps are read (owner request: "fun to see"). Loading takes no longer than before.

## Problem

Plan 210 builds the biome catalogue in `BodyHeightMapLoader.EnsureCatalog`, called from `DemoFreePlayHost.Start` in
the flight scene, not from the LoadingScene. It takes ~155 ms, so a per-map status message would flash by unread.

## Solution

- `BiomeCatalogue.Build` gets an optional per-map callback (body name, map) so a caller can see each map as it binds.
- `LoadingSceneManager.RunPipeline` starts `BodyHeightMapLoader.EnsureCatalog` on a background task at the start of
  loading (it reads `sharedassets9.assets` once; the flight scene then finds the static cache warm). The callback queues
  (body name, biome display text) pairs; display text through the localization dictionary when available, else the
  attribute name.
- A small sub-status line (UI kit font and muted colour, below `_statusText`) shows the queue paced at ~6 names per
  second while the other phases run, independent of them. It hides when the queue is empty and the scene leaves.
  Never blocks or delays a phase; if loading ends first, the remaining names are skipped.
- `EnsureCatalog` becomes thread-safe (a lock), so the host's call in the flight scene waits for, or reuses, the
  background build instead of racing it. Unity API calls (`Debug.Log` is fine) must not run on the background thread.

## Verification

- Live: enter play mode; the sub-line ticks through body/biome names during loading (capture the text at a few
  moments via `Unity_RunCommand` reading the TMP component); the flight scene still binds 15 of 15 biome maps (console
  line) and `CurrentBiome` on the pad still reads `Shores`.
- Loading time: total LoadingScene duration before/after within noise.
- Regression: two `Passed!` lines.

## Outcome

- Owner change mid-plan: no paced queue. The sub-line shows the latest event as it happens: "Charting biomes: <body> —
  <biome>" while the maps bind (fast), then "Loading part: <name>" during part warming and construction and "Rendering
  preview: <name>" during previews. Background threads write a volatile string; a coroutine copies it to the TMP line.
- No disk cache for the biome maps: all 15 build in ~0.2 s from the file the loader already reads.
- Suite: Data 777, Sim 2237. Live: ticker read "Charting biomes: … — South Pole" early in loading and "Loading part:
  airScoop" later; flight scene still binds 15 of 15 maps (206 ms, built on the background thread) and the pad reads
  `Shores`.
- Part lines show the internal part name, not the title (titles need another config parse).
- Follow-up (owner, same day): the facility prewarm names each space-centre building as it is read ("Reading
  facility: <name>") and built ("Building facility: <name>"); connector pieces show "Laying paths between buildings".
  Live: all 13 buildings appeared in the ticker history, in pad-first order.
