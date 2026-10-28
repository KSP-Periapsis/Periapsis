# Plan 728 - leftovers from plans 722 and 723

**Fixes:** the CA2013, CS8073 warnings plan 722 left open (abundance cache, mirror test tilts, hibernation test).

1. **Abundance cache never hit.** `WorldVessel` is a record struct, so `ReferenceEquals(vessels[i], entry)` was always false and
   `IndexOfVessel` returned -1. It now compares the entry's `RailsVessel` (a class; the entry is read from `World.Vessels`, so the
   object is the same). `AbundanceAt`, `AbundanceCacheCount` and `BodyFixedDirectionOf` are public for the test
   (`The_abundance_cache_hits_and_reads_bit_identical_to_the_field`: a miss stores one entry, a hit adds none, both readings equal
   the field's own value to the bit). The same defect in `EditorMirrorImage561Tests` (`ReferenceEquals(tilt, tilts[0])` on a `Quat`
   struct made every case "wide") now uses the tilt index; the test still passes. The never-run `part == null` early return in
   `CommNetSession429Tests` (CS8073, a struct) is removed.
2. **`data/Shaders` removed.** Plan 216's part-shader bundle builder had no consumer after plan 723 removed the Unity head's
   `PartShaderLibrary` (`git grep` found no use in `godot/`, `sim/`, `tools/` or the rest of `data/`; only tests). Removed with
   `ShaderBundleTests` and the install-reading test methods that used it (`MaterialShaderSources_ResolveToPlayerShaderObjects`,
   `ShaderObjectName_ReadsEveryPlayerFileShader`, `BlendSummary_*`, `TheRule_AgreesWithTheShadersOwnBlendState_*`,
   `TheFlares_AreAlphaBlended_*`, `Every_old_material_property_is_declared_by_*`). AGENTS.md had no part-shader rule left to remove.
   Plan 216 stays as history.
