# 1450 - modding doc test vs the shared module registry

**Problem.** `ModdingSurfaceDocTests` passed alone and failed in a full Sim run ("module 'OtherModScanner' is in the registry but has no note"). `ScanCoverageTests` registers a stand-in module into the process-wide `ModuleBehaviourRegistry` and, having no unregister, left a second stand-in under that name.

**Fix.** `ModuleBehaviourRegistry.BuiltInNames` (fresh built-in set) is what `ModdingSurfaceDoc` reads, so the generated reference no longer depends on what was registered at run time. `ModuleBehaviourRegistry.Unregister(name)` removes a registration (a built-in name returns to its built-in definition); the scanner test uses it in its `finally` and the inert stand-in class is gone.

**Verify.** Both test classes together, quick tier, full Sim project.
