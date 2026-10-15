# Godot head: moddability spike

**Goal.** Prove the moddability case that ADR-016 rests on, on the Godot head, so ADR-011 can be decided with
evidence.

**What it must show.**
1. A plugin DLL built against `Periapsis.Api` (`docs/12` §3) loads into a collectible `AssemblyLoadContext`,
   registers one part module, runs, and unloads; the context is collected afterwards (measure, do not assume).
2. A mod folder supplies a part model (glTF, or a `.pck` resource pack) and a text shader, loaded at runtime with
   no editor step.
3. A failing plugin is unloaded without affecting the rest of the catalogue (`12` §3.2 "load isolation").

**Depends on.** Plan 258 (the Godot head). `Periapsis.Api` does not exist yet; the spike may start it.
