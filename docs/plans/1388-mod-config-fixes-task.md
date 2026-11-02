# Task 1388: mod config fixes

Done by the author of the plan (small, one area). Files: `data/Content/ConfigDatabase.cs`, `data/Parts/ModuleSupport.cs`, `data/Parts/PartCatalogue.cs`, `data/Config/ConfigParser.cs`,
`data/Patch/Dialect/DialectParser.cs`, `data/Patch/Dialect/PatchApplier.cs`, tests `tests/Periapsis.Data.Tests/ModConfigTolerance.cs`.

Checks: quick tier; targeted `ModConfigTolerance`, config, patch and part-catalogue tests; stock regressions with `PERIAPSIS_KSP_INSTALL`; F0 on the modded copy
(`-harness editor-part-mods`, `ModParts629Tests`, `installprobes mod-census`).
