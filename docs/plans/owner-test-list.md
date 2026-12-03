# Owner test list

Things the owner checks in the game by hand, because a test or a harness run cannot settle them. Each item says what changed,
what to do and what to expect. Tick an item when it is checked; delete it once it is confirmed (or move a failure to
`known-bugs.md` with what you saw). Newest batch first.

## Batch of 2026-12-03 evening: log clean-up and your reports (plans 2162 to 2168)

Full mod set unless an item says otherwise.

- [ ] **Quieter log.** After a session with all mods, the log should have only these warnings left: ReStock's 11 "No files found"
  lines and B9's three "tank type already exists" lines (both printed by the original too), KSPTextureLoader's "Failed to initialize
  DebugUIManager", Kopernicus's "No main menu object!" (your decision pending), and the "not loaded: it needs ..." lines now at info
  level. Plans 2162 to 2164.
- [ ] **Kerbal Changelog remembers its settings** after a quit and restart. Plan 2163.
- [ ] **FuelTanksPlus tanks** offer their fuel-switch setups in the editor (a patch that was skipped now applies). Plan 2164.
- [ ] **NFLV and SCANsat category icons** are visible in the editor (they were dark on the dark button). The kit's own Containers,
  Life Support, Rovers and Lights icons are brighter too. Plan 2165. Category membership: still yours to check once parts are unlocked.
- [ ] **Backpack flag patch** stays on the pack while the person walks, runs, climbs and flies the jetpack. It still shows the
  model's own picture, not your agency flag (known bug). Plan 2166.
- [ ] **Person's menu on EVA.** Board and Grab ladder are gone (B and F keys only; there is no on-screen ladder prompt yet), Take data
  is only on a craft's parts with a person in reach, and a held sample or report is kept, taken or discarded from its Review window.
  Board is also gone from a pod's own menu: say if you want it back there. Your open calls (keys-only for Plant flag, Jetpack, Lamp,
  Open parachute; the greyed rows; the "board the craft to use this" rows on parts) are listed in `docs/plans/2167-eva-context-menu.md`.
  Plan 2167.
- [ ] **TweakScale size in flight.** A scaled-up small solid booster is drawn at its size on the pad and after a quickload, and the part
  above sits on it. Known: its flame keeps the stock size. Plan 2168.
- [ ] **Chute descent at 5x physics warp.** Fall in a pod under a parachute at 5x physics warp, full mod set: fewer yellow or orange
  warp-marker flashes than before. Orange means a frame took over about 20 to 27 ms; the agent could not reproduce your orange here
  (frames were about 10 ms), cut the allocation by a quarter and two hitch sources, and names the collector's pauses (6 to 14 ms) as
  what is left (known bug). Say whether you still see orange, and how often. Plan 2169.

## Batch of 2026-12-03: mod support gaps (plans 2151 to 2161) and the updater

Play with the full mod set (the modded install, native host on) unless an item says otherwise. Confirmed 2026-12-03: no TweakScale or
Kopernicus windows, no KSPBurst error, no ShadowMan line, EVA Items lists the KIS items.

### Editor
- [ ] **Community Category Kit filters.** In the part list, new icon buttons sit between the categories and Subassemblies (Containers,
  Kerbal Attachment System, EVA Items, NFLV, SCANsat with this mod set). Hover shows the name; a click lists that filter's parts
  (NFLV: 76 parts). In the original these sit inside "Filter by function"; here they are flat buttons. Plan 2158.

### Flight
- [ ] **Near Future blanket arm** (`nfs-panel-deploying-blanket-arm-1`, stowed) on a craft on the pad: the craft is not destroyed and
  launches. Known: with the arm alone beside a probe, the craft tips over on the 10 m deck (about 62 degrees in 7 s) without breaking;
  say whether the original does the same. Plan 2153.
- [ ] **FAR** flies as before; the log has no "Could not find asset CountPixels" line. Watch for "Collection was modified" in FAR's
  LoadGlobals during a launch load (rare, still open). Plan 2152 also changed how a coroutine a mod starts from a background thread
  begins (on the next frame, on the main thread): watch for any mod that behaves differently at load.
- [ ] **Clouds up close (EVE).** Low over the clouds the detail texture shows and fades with distance. Nothing was changed (it already
  worked); this confirms it by eye. Plan 2156.
- [ ] **Aeris 4A on the runway** (restored entry from 2026-11-29): do its wheels still fall through the runway on main?

### Career with Custom Barn Kit
- [ ] **Upgrade prices** are the mod's: the launch pad to level 2 costs 75,000 (stock 50,000). Plan 2157.
- [ ] **Limits** are the mod's: at assembly building level 1 a craft of 31 parts is refused before loading, with the window naming
  the limit (30). Plan 2160.
- [ ] **Runway size at level 1 (please check this one).** The mod gives the runway 15 x 20 x 15 m, read here as width x height x
  length; the stock table has height 15 and length 20. Try a plane about 18 m long on the level-1 runway: if the original allows it
  and Periapsis refuses it ("length 18 m: the Runway (level 1) takes 15 m"), the axis order is wrong. Plan 2160.
- [ ] Without Custom Barn Kit, prices and limits are the stock ones.

### Updater (code scanning fix)
- [ ] **Settings, Updates, Check now** still finds and offers a newer build, and an update installs. Only the test-only fake server and a
  dead command-line branch changed, so this is a sanity check.
