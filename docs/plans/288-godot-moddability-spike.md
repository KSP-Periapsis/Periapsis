# 288-godot-moddability-spike.md — Moddability spike on the Godot head (Godot step 10)

**Status:** DONE (2026-10-16)

**Goal.** Prove the moddability case that ADR-016 rests on, on the Godot head, so ADR-011 can be decided with
evidence.

**What it must show.**
1. A plugin DLL built against `Periapsis.Api` (`docs/12` §3) loads into a collectible `AssemblyLoadContext`,
   registers one part module, runs, and unloads; the context is collected afterwards (measure, do not assume).
2. A mod folder supplies a part model (glTF, or a `.pck` resource pack) and a text shader, loaded at runtime with
   no editor step.
3. A failing plugin is unloaded without affecting the rest of the catalogue (`12` §3.2 "load isolation").

**Depends on.** Plan 258 (the Godot head). `Periapsis.Api` does not exist yet; the spike may start it.

## Constraints for this plan

- Read `docs/12` (moddability requirements) §3 and ADR-011/ADR-016 in `docs/07-architecture-decisions.md` before designing `Periapsis.Api`.
  Keep the API the thinnest surface one custom part module needs; record each API decision and its reason.
- The demo plugin and demo mod folder are test fixtures under `tests/` (or `godot/tests/`), built by the test project — no game content in them.
  A test model for (2) must be authored by the project (a simple glTF made in code or by hand), never taken from the install.
- Measure, don't assume: context collection after unload via `WeakReference` + forced GC loop, reported with numbers; plugin failure isolation shown
  by a deliberately throwing plugin.
- Godot harness scenario `mods` runs all three demonstrations and writes JSON + screenshot.
- Outcome: the evidence for ADR-011 and a recommended ADR-011 text (the decision itself is the owner's; propose, don't accept it).
- Owner rule: targeted runs while working; full `dotnet test` + regression (`launch`, `hub`, `editor`) once at the end.

## Outcome (2026-10-16)

All three demonstrations pass in the running Godot head (`-harness mods`, no install, no game) and in `dotnet test` (`ModHostTests`, four tests). Numbers are from the Godot run (Windows, double-precision build, Debug C#).

**1. Plugin load, run, unload.** `api/Periapsis.Api` (netstandard2.1, no reference to `sim`/`data`) and `modhost/Periapsis.ModHost` (net8.0) are new. The demo plugin DLL registered `ModuleDemoGenerator` (9.5 ms for the first load, a median 3.9 ms over 20 later ones), ran 100 000 module steps in 20.5 ms (0.2 us each; the charge it added matched the hand value 5000 to 1e-8), and unloaded in 6.3 ms. The load context was collected after **2** forced GC rounds (weak reference). 20 load/unload cycles: **20 of 20 collected**, at most 2 rounds each, median unload 1.5 ms, managed heap +5 160 bytes over the 20 cycles. Plugin assemblies in the process: 0 before, 1 loaded, 0 after unload.

**2. Mod folder assets, no editor step.** `b-demo/assets/demo-part.gltf` (a 1 m cube written in code by `tests/Periapsis.Mods.Fixtures`) loads with `GltfDocument.AppendFromFile` in 33 ms: 24 vertices, 36 indices, bounds 1 x 1 x 1, material colour (0.2, 0.4, 0.9) linear read. `demo-part.gdshader` (text) becomes a `Shader` from `File.ReadAllText` (7.9 ms through the API; compilation is lazy, so the cost shows on the first frame). The picture's centre pixel read (0.898, 0.098, 0.098) against the shader's (0.9, 0.1, 0.1) (error 0.002); after `SetShaderParameter("tint", ...)` at run time (0.200, 0.800, 0.298) against (0.2, 0.8, 0.3). A resource pack written at run time with `PCKPacker` (364 bytes), mounted with `ProjectSettings.LoadResourcePack`, gave the shader through `ResourceLoader.Load<Shader>` with identical code. (Only text resources such as shaders were tried that way: a glTF or image inside a `.pck` normally needs the editor's import step, so glTF in the mod folder is the model route.)

**3. Isolation.** Six mod folders, one plugin each: the good plugin loaded; four failed in four ways and were each rejected, unloaded and **collected (4 of 4)**: a non-managed file (`BadImageFormatException`), an assembly asking for API level 99 (refused before any of its code runs), a throw in `OnLoad`, and a module name that clashes with the good plugin's (rejected, and the good plugin's registration was untouched). A fifth plugin loaded and then threw in `OnFixedSimStep` on its third step: only its module was disabled, its plugin was faulted, reaped (`ReapFaulted`) and its context collected, and the good module ran on before and after. Plugins left: the good one.

**Defects found and fixed by measuring** (all are about holding a reference or a context; none shows without the weak-reference check):
- A plugin object read in the same frame as the collection loop (`plugin.Plugin?.OnUnload()` followed by the loop) kept the context alive for ever (0 of 20 collected, also in Release). Calls into plugin code are now made in their own non-inlined methods, so nothing of the plugin is live in the frame that waits for the collection.
- An exception thrown by plugin code and caught in the loading frame kept the context alive the same way (a failed `OnLoad` was never collected). The `try`/`catch` is in its own non-inlined method, and only `Type: message` strings are kept (a stack trace names plugin methods).
- Godot runs game code in its own load context, not the default one: a plugin context that answers "not mine" for `Periapsis.Api` finds nothing there. `PluginLoadContext` returns the host's loaded `Periapsis.Api` assembly itself.

### API surface and decisions (`api/Plugin.cs`)

The thinnest surface one custom part module needs: `ApiInfo.Level` (1); `[assembly: PeriapsisPlugin(id, minApiLevel)]`; `IPlugin { OnLoad(IPluginContext), OnUnload() }`; `IPluginContext { ApiLevel, ModFolder, RegisterPartModule(name, Func<IPartModule>), Log }`; `IPartModule { OnInit(config), OnFixedSimStep(IPartModuleContext) }`; `IPartModuleContext { DeltaTime, UniversalTime, PartName, GetResource, AddResource }`.
- **Engine-free, netstandard2.1, no `sim` reference** (`12` §3.2 "no engine types in sim plugins"): numbers and strings only, so one API assembly serves both heads' builds and a plugin built once runs on any host. The host is net8.0 (`modhost/`), because unloading needs `AssemblyLoadContext`; Unity's Mono cannot do it.
- **Level declared on the assembly, checked before any plugin code runs**; the host never loads a plugin's own copy of `Periapsis.Api`.
- **One `IPlugin` class per assembly, one id per plugin, one owner per module name.** A clash is a rejection, not a merge.
- **Registration is a factory, not a type name**, so the host never reflects over the plugin's types after load, and dropping the delegate is all unloading needs.
- **Modules never get a part or vessel object**: a tank-shaped context (`GetResource`/`AddResource`; the host clamps and returns what moved). Richer contexts (position, orbit, events) are additions that raise nothing. Not designed here: UI affordance, patches, event subscription (`12` §3.3's example mod also wants them; this spike covers the module row only).
- **Plugins are read into memory and loaded from a stream**: the file is never locked, so a mod can be replaced while the game runs (hot reload is unload, copy, load).
- **Faults are per plugin and sticky**: a module that throws once disables its plugin's every module; the catalogue reaps it between steps. No retry.
- **Mod folder convention, no manifest yet**: `<mods>/<mod>/plugins/*.dll` and `<mod>/assets/`. A folder is a mod; the plugin attribute names the plugin. A manifest (`12` §1.3) is separate work.

### Limits of the evidence

- In-process isolation covers load failures and exceptions. It does **not** cover a plugin that loops for ever, allocates without bound, or crashes native code: those take the host with them. A watchdog or a process boundary (R3) is the answer for those and was not tried.
- A context is collected only if nothing leaks out of it: a plugin that starts a thread, subscribes a static event on the host or hands the host an object that references its types blocks collection. `OnUnload` is the hook for it; the host cannot force it. That is a leak, not a crash, and the same weak-reference loop measures it.
- One machine, Debug C#. The GC rounds were 2 every time.
- The glTF path covers a static mesh with a material. Skinned meshes, animation and textures beside the file (the animated parts the stock parts use) were not tried.
- Editor-run Godot only; an exported player was not tried.

### Proposed ADR-011 text (the decision is the owner's)

> **ADR-011 — C# runtime for plugins: unloadable code plugins on .NET; content mods independent of any runtime.**
> **Status:** proposed (plan 288), not accepted.
> **Context.** `12` §4 offered R1 (Mono/JIT player), R2 (AOT, interface only), R3 (out of process) and R4 (hybrid). Unity's Mono player can load a DLL but never unload it, and an asset mod needs the exact Unity editor. Plan 288 showed on the Godot head, on .NET 8: a plugin built against `Periapsis.Api` alone loads into a collectible `AssemblyLoadContext`, registers a part module, runs and unloads with the context collected in 2 GC rounds (20 of 20 cycles, +5 KB managed heap); a failing plugin (bad file, API level too high, throw in load, name clash, throw at run time) is rejected or faulted and collected without touching the others; glTF models, text shaders and `.pck` resource packs load from a mod folder at run time with no editor.
> **Decision.** R4, on the .NET runtime: **content and patches never depend on running mod code** (they load on any head); **code plugins are `Periapsis.Api` assemblies loaded by `Periapsis.ModHost` into one collectible load context each**, on a head whose runtime can unload (the Godot head). The API is versioned by `ApiInfo.Level`; a plugin declares the lowest level it needs. The Unity head loads content mods only until a Unity build can run `Periapsis.ModHost` (it needs `AssemblyLoadContext`, so not Mono). In-process isolation is a guarantee for load failures and exceptions only; a plugin that hangs or crashes native code is outside it, and a process boundary (R3) is the recorded next step if that matters.
> **Consequences.** Mod authors target `netstandard2.1` plus `Periapsis.Api`; one build runs wherever a host exists. The Godot head becomes the plugin-capable head, which sharpens ADR-016. `Periapsis.Api` is a published surface from the first release that carries it (`12` §3.2). Plugin unload is real, so a mod can be disabled or replaced in a running session. Unity parity for plugins is a separate decision, not implied.

### Not run

- `-harness editor` (it needs a `-compare` craft saved by the Unity head's `PeriapsisHarness.EditorScriptedBuild`; none here). `launch` and `hub` were run and exit 0; full `dotnet test`: Data 993 passed, Sim 2725 passed (includes the four `ModHostTests`).
- Unity: no Unity file changed; nothing compiled offline.
- An exported Godot build; Linux and macOS (the host code has no platform branch).
- The new projects are not in `Periapsis.sln` (the Sim tests reference them, so `dotnet test Periapsis.sln` builds them).
