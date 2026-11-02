# Task 1389: `.mu` particle emitter size and tag-1 close marker

Read `docs/plans/1389-mu-particle-tail.md` and `docs/02` sections 8.8.4 and 8.9.1.

1. `MuReader` and `MuMeshExtractor`: tag 31 is 294 bytes with its tag (`MuParticleEmitter.PayloadBytes` = 290 after it).
2. `MuReader`: tag 1 ends the object (consume, return); a stray tag 1 at file level is skipped (reader and extractor).
3. Tests in `MuParticleTailTests.cs`: emitter last then material table; emitter then close marker; emitter field order; 400 closed siblings;
   100-deep chain; stock install stays within the one known residual.
4. Acceptance: stock 701 of 702 unchanged; a modded copy 771 of 771 byte-exact.
5. Not in scope: drawing emitters, config parsing, ModuleManager, B9PartSwitch.
