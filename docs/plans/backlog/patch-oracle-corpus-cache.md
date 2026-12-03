# The patch oracle tests fail against the mod copy's current cache

**Found by:** plan 1650 (experimental branch). **Code:** `tests/Periapsis.Data.Tests/PatchOracle669Tests.cs`; not checked on `main`.

With `PERIAPSIS_MOD_CORPUS` set to the owner's mod copy (CKAN added the aerodynamics mod and the visual enhancements mod on 2026-11-14), the quick tier's
Data line has 3 failures, all in this class: `Cache_format_is_as_documented` (the cache's first file name is `Physics.cfg`, the test expects
`/Physics.cfg`), `Patched_parts_equal_the_cache_after_the_format_normalisations` (630 parts expected, 0 compared) and
`Every_other_node_of_every_file_equals_the_cache_too` (677 differ). Plan 1650 touches no config reading; the oracle is the copy's
`GameData/ModuleManager.ConfigCache`, which the patcher rewrote for the new mod set [H: its format or path rooting differs from the cache the tests
were written against]. Next step: read the cache's first entries, and run the class on `main` with the same copy.
