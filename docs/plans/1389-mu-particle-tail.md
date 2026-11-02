# Plan 1389: the `.mu` particle-emitter tail and the "nesting depth" failures (items F2 and F3 of plan 1387)

**Branch:** `1389-mu-particle-tail`
**Fixes:** the 114 modded-install `.mu` read failures of plan 1387 section 1 (111 "unrecognised file-level token after the objects", 3 "object nesting depth exceeded").
**Spec:** `docs/02` section 8.8.4 (new) and the corrected tag-31 rows.

## Outcome

| Measure | Before | After |
|---|---|---|
| modded copy (NF packs + dependencies), `.mu` byte-exact | 657 of 771 | **771 of 771** |
| failures: particle FX meshes | 111 | 0 |
| failures: reflector antennas (depth) | 3 | 0 |
| stock install, `.mu` byte-exact (`MuReader`) | 701 of 702 | 701 of 702 (the one residual of docs/02 section 8.9 unchanged; test `MuStockExactnessTests`) |
| modded copy through `MuMeshExtractor` (every `.mu` under `GameData`, stock + mods) | not measured | 1473 of 1473 extract without error |

Remaining failures with cause: none in the corpus.

## Findings (method: the 05 method; oracle = end of file, every chunk must end where the next record begins)

1. **F2 was not a new material layout.** The "tail" of the 111 files is the ordinary tag-10 material table and tag-12 texture table. The
   file's object tree ends with a tag-31 particle emitter and the table follows directly. The reader skipped the emitter as 298 bytes; the
   real chunk is **294 bytes with its tag** (290 payload). The extra 4 bytes were the tag-1 close marker that follows the emitter in most
   files (so stock, where it follows, read exactly), and in these 111 files it ate the table's tag word. All 111 files and their 143 to 183
   unconsumed bytes are explained by that one number. The emitter layout (21 fields, 290 bytes) follows the community's public description
   (Taniwha's `io_object_mu`, https://github.com/taniwha/io_object_mu, `mu.py` class `MuParticles`; layout only, GPL code not copied) and was
   checked against the bytes (sample decodes to plausible values, field by field). Size `[C]`, field meanings `[P]`.
2. **F3 was a reader error, not a deep model.** The reader read tag 1 as a payload-less chunk and carried on, so every following tag-0
   sibling became a child of the previous one. `docs/02` section 8.9.1 already says tag 1 ends the object (and that byte consumption does not
   change); the reader had never implemented it. The reflector dishes are 300+ siblings. With tag 1 closing the object the three files read
   byte-exact; the 256 limit stays as a runaway guard.

## Changes

- `data/Model/MuReader.cs`: tag 31 is `MuParticleEmitter.Skip` (290 payload), counted in `MuParseResult.ParticleEmitterCount`; tag 1 ends an
  object; a stray tag 1 after the tree is skipped.
- `data/Model/MuParticleEmitter.cs` (new): the decoded emitter record, `MuParticleEmitter.Read`.
- `data/Model/MuMeshExtractor.cs`: same tag-31 size, stray tag 1 after the tree skipped (it used to stop the extract and lose the tables).
- `docs/02`: section 8.8.4, table rows corrected in place with the reason.
- Tests: `tests/Periapsis.Data.Tests/MuParticleTailTests.cs`.
- Instrument: `docs/analysis-tools/installprobes/ModCensus.cs` unchanged (it already reports the .mu failures).

## Follow-ups (not done here)

- **Draw model-embedded emitters.** The Godot head chooses an engine plume by effect name (`EngineEffects.StyleOfEntry`, `PlumeStyle`) and has
  no path that spawns particles from the `MuParticleEmitter` of a `MODEL_MULTI_PARTICLE` model. Parsing is done (`MuParticleEmitter`); drawing
  the 70 parts' plumes and RCS puffs from it is a presentation plan of its own (emitters, colour ramp, additive material from the model's
  `KSP/Particles/Additive` material, length/velocity scale, a cone from the shape fields). Until then those mod parts keep the style-based
  plume, and their `.mu` files are no longer unreadable.
- A shipped-game check that the field meanings (shape codes, render mode) match.
