# Owner test list

Things the owner checks in the game by hand, because a test or a harness run cannot settle them. Each item says what changed,
what to do and what to expect. Tick an item when it is checked; delete it once it is confirmed (or move a failure to
`known-bugs.md` with what you saw). Newest batch first.

## Batch of 2026-12-03: mod support gaps (plans 2151 to 2161) and the updater

Play with the full mod set (the modded install, native host on) unless an item says otherwise.

### Startup and windows
- [ ] **No error windows at startup or on the pad.** TweakScale's "Houston, we have a Problem!" window and the Kopernicus warning window
  should not appear anywhere (space centre, editor, pad). Plans 2151, 2154.
- [ ] **No KSPBurst error at startup.** The log should have no "Burst compiler terminated with an exception". KSPBurst's addon no longer
  starts (Burst is not compiled here by design); mods that use Burst jobs should behave as before. Plan 2159.
- [ ] **Planets with Kopernicus and Outer Planets Mod** look as before; the log has no "ShadowMan instance already existed?" line. Plan 2154.

### Editor
- [ ] **Community Category Kit filters.** In the part list, new icon buttons sit between the categories and Subassemblies (Containers,
  Kerbal Attachment System, EVA Items, NFLV, SCANsat with this mod set). Hover shows the name; a click lists that filter's parts
  (NFLV: 76 parts). In the original these sit inside "Filter by function"; here they are flat buttons. Plan 2158.
- [ ] **TweakScale** rescales a part in the editor and the scale holds after launch. Plan 2151 (regression test only; nothing changed).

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
