# Plan 547: "Save as…" is a normal pause menu entry

Owner decision 2026-10-23. Plan 532 put a small "v" button beside Save that opened the named-save dialog. It is now
a full-width entry labelled "Save as…", right below Save, built like every other pause menu entry; it opens the same
`SaveAsDialog`. `PauseMenu.SaveAsButton` stays (now the entry's button), so `PauseCheck` needed only wording changes.

Verification: `-harness pause` passes.
