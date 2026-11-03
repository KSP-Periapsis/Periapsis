# Task 1442: ModuleManager semantics

Done on the branch (see the plan): parser (`DialectParser`: `#` header, path no longer an issue, numeric `:HAS` no longer an issue, `key,N` on an insert), model (`IsHashCopy`,
`HashAbsolute`, support flags), applier (`PatchApplier`: `RunTopPath`, `ApplyStep`, `ApplyHashCopy`, `InsertAmong`, rename, value copy, numeric compare), tests in `PatchApply660Tests`
(Rename, Value_copy, Hash_node_copy, Path_headers, Numeric_has, Insert_with_an_index) and `PatchDialect659Tests` (flags). Acceptance: quick tier green, modded copy counts unchanged.
