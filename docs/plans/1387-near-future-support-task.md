# Task 1387: Near Future support, follow-up plans

Investigation plan `1387-near-future-support.md` is complete (stage 1 to 3). No implementation is delegated from this plan.

When the owner picks a follow-up (F0 to F13 in the plan), it becomes its own plan with the next number. Each one:

1. Starts from section 6's row and the census (`dotnet run --project docs/analysis-tools/installprobes -- <modded install> mod-census`), and repeats the census as its acceptance number
   (denominator: the part counts in section 5).
2. Is generic: a module name maps to data-driven behaviour, never a branch on a mod name in `sim/` (owner, 2026-11-02).
3. Reads published source only for the questions listed in section 8, cites the URL, labels `[P]`, and never opens a DLL.
4. Runs `-harness editor-part-mods` (plan 629) on the modded copy with `PERIAPSIS_KSP_INSTALL`, temp `-saves`/`-content-settings`/`-game-settings`, `--audio-driver Dummy --max-fps 30`.
