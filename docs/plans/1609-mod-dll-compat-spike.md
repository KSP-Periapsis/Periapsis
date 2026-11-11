# 1609: spike — load mods' own DLLs through a compatibility layer?

**Status:** done (measurement spike; owner pre-approved 2026-11-11). Recommendation: **no-go for now** (see Outcome).

## Question
Instead of reimplementing each mod's modules under `mods/<ModName>/` (ADR-019), could Periapsis load the mods' own compiled
DLLs by giving them a stand-in for the original game's published modding API plus a thin look-alike of the engine API they
were compiled against, binary-named so the DLLs bind? How big would that layer be, how much of the mod set would it cover,
and what blocks it?

## Provenance rules for this spike (owner, 2026-11-11)
- Never opened, loaded, reflected over or listed the original game's assemblies or the engine's own assemblies. Nothing read
  under the workshop's reconstruction or decompiled folders.
- Read: the third-party mod DLLs in the owner's mod test copy (read-only), with `System.Reflection.Metadata` only — the
  assembly-reference, type-reference and member-reference tables (the *names* a mod uses from other assemblies), the
  `TargetFrameworkAttribute` blob and method *names* (to find `OnGUI`). No method body was read or decompiled.
- Read: the published modder API documentation (Doxygen reference for 1.12.4, formerly at
  `https://www.kerbalspaceprogram.com/ksp/api/`; the site now returns 404, so the Internet Archive copy was used:
  `https://web.archive.org/web/2024/https://www.kerbalspaceprogram.com/ksp/api/classes.html`, `.../class_part_module.html`,
  `.../class_vessel.html`, `.../class_config_node.html`). The member index pages (`functions_*.html`) are not archived.
- Proposed as a standing rule in ADR-020 (`docs/07-architecture-decisions.md`).

## Method
`docs/analysis-tools/modrefcensus` (new): `dotnet run --project docs/analysis-tools/modrefcensus -- <GameData> <out-dir> --exclude Squad --exclude SquadExpansion`.
For every `.dll` under GameData outside the excluded folders it classifies each referenced assembly as *game API*
(`Assembly-CSharp*`, `KSP*`), *engine* (`UnityEngine*`, `Unity.*`), *BCL* (ignored), *another mod in the set* or *other*
(a mod not installed: soft dependency). Every type reference (`T:`) and member reference (`M:`/`F:`, keyed by parent type and
name, overloads folded together) counts as one name. Outputs `members-game.tsv`, `members-unity.tsv` (name, number of DLLs
using it) and `per-dll.tsv` (counts, target framework, corlib, flags). Coverage at N = every DLL whose names in that category
are all in the N most-used names. Nothing is committed from the outputs (they are names from the original API; regenerate them).

## Outcome (2026-11-11, owner's mod test copy: 26 DLLs, 25 mod DLLs + Harmony's library)

**Denominator.** 26 DLLs read; `0Harmony.dll` is a pure library (no game or engine references). 24 DLLs refer to the game API,
24 to the engine (`SCANsat.Unity.dll` is engine-only, `KerKonConConExt.dll` game-only).

**Size of the surface.**
| | distinct names | of which types | names used by only one DLL |
|---|---|---|---|
| game API | 3,075 | 589 | 1,912 (62 %) |
| engine | 1,181 | 225 | 563 (48 %) |
Per DLL: 9 to 1,183 game names (sum 6,551), 0 to 425 engine names (sum 3,467). The big ones: `ContractConfigurator` 1,183/290,
`RasterPropMonitor` 910/425, `SCANsat` 710/294, `DMagic` 617/161, `SystemHeat` 470/263, `B9PartSwitch` 389/128.

**Coverage curve** (DLLs whose every name in the category is in the top N):
| N | game API (of 24) | engine (of 24) | both, top N of each (of 26) |
|---|---|---|---|
| 100 | 0 | 0 | 1 (Harmony only) |
| 200 | 0 | 0 | 1 |
| 500 | 1 | 4 | 1 |
| 1,000 | 2 | 10 | 3 |
| all | 24 (3,075 names) | 24 (1,181 names) | 26 |
There is no knee: the tail is the mods themselves. Even the smallest real part-module DLLs need a few hundred names, and
**zero mod DLLs run on the top 200 game names**. A useful layer means essentially the whole 3,075 + 1,181, with *behaviour*,
not stubs.

**Flags** (of 25 mod DLLs): `PartModule` subclasses 17; `KSPAddon`/`ScenarioModule` 15; immediate-mode or UI GUI 11 (`OnGUI`,
`GUI`/`GUILayout`, `UnityEngine.UI.*`; SCANsat ships a whole `UnityEngine.UI` assembly of prefabs); engine physics
(`Rigidbody` or a `*Joint`) 5 (`DMagic`, `Firespitter`, `NearFutureElectrical`, `SmokeScreen`, `KerbalActuators`); Harmony 1
(`ContractConfigurator`, which patches the original game's methods at run time: impossible to honour against a stand-in);
references to mods not installed 4 (RemoteTech, a base-building mod, MechJeb: soft dependencies, loaded only if present).

**Published documentation.** 445 of the 589 referenced game types (76 %) appear by name in the published class index
(`classes.html`, 4,403 entries); the 144 others are almost all enums and nested types (`Vessel/Situations`,
`PartModule/StartState`, `GameEvents/FromToAction`), which Doxygen documents on the parent's page, not in the index. Members,
sampled on three class pages: `PartModule` 29 of 30 referenced members named, `Vessel` 80 of 91, `ConfigNode` 44 of 44 (153 of 165, 93 %). So the *names and signatures* are publicly documented for most of the surface. The pages carry almost no
*behaviour* (call order, units, what a scene change resets, which event fires when): that is exactly what a compatibility
layer must reproduce for a mod to work, and the docs do not give it. It would have to come from observation and from mods'
open source, one behaviour at a time.

**.NET target.** 22 DLLs carry `TargetFrameworkAttribute`: .NET Framework 4.0 (2), 4.5 (8), 4.6 (1), 4.7.1 (2), 4.7.2 (4),
4.8 (5), 4.8.1 (1); 2 have none (older compilers). All 26 bind `mscorlib 4.0.0.0`. .NET 8 loads such assemblies (it unifies
`mscorlib` to its facade) as long as the code only touches APIs that still exist; Remoting, `AppDomain` creation, code access
security and `System.Windows.Forms` do not, and a mod using them fails at the first call, not at load. Not a blocker by itself;
the binding of `Assembly-CSharp` and `UnityEngine*` is: a stand-in must be named exactly those assemblies, with the types in the
same namespaces, the same member names and signatures (fields stay fields, properties stay properties), or the JIT throws
`MissingMethodException`/`TypeLoadException` at the first call.

**Hard blockers.**
1. **The engine look-alike is not thin.** Mods are `MonoBehaviour`s: they need the object model (`GameObject`, `Transform`
   hierarchy, `Component` lookup, `Destroy`), the lifecycle (`Awake/Start/Update/FixedUpdate/OnDestroy`, coroutines), and the
   value types. 1,181 engine names; 5 DLLs drive physics bodies and joints directly, which our sim does not have (it has its own
   integrator); 11 draw GUI through the engine's GUI systems, one of them through prefabs in engine asset bundles.
2. **The game API is the original game's object model.** `Part`, `Vessel`, `FlightGlobals`, `GameEvents` (hundreds of events),
   `PartModule` reflection fields (`KSPField`, `KSPEvent`, `BaseFieldList`), `ScenarioModule` persistence. A mod reads and writes
   these as live objects every frame; our sim's state would have to be mirrored into them both ways, every step.
3. **Harmony** (1 of 25 here, more in the wider ecosystem) patches the original methods' IL; against a re-implementation it
   patches different code or fails.
4. **Behaviour is undocumented.** The published docs give names (about 76 % of types by index, ~90 % of members sampled) but not
   semantics; every mismatch shows as a mod bug the owner would report against Periapsis.
5. **Provenance and naming.** Feasible under ADR-020 (published docs + open mod source, never original binaries; assembly and type
   names as loader literals) but the layer would be the largest body of code in the repo whose names are the original's, and each
   name has to be justified as "a compiled mod refers to it".

**Size estimate.** About 810 types and 4,250 names to provide, with behaviour behind most of them. At 10 to 40 lines per member
with behaviour that is roughly 40,000 to 150,000 lines, plus the two-way state mirror between the sim and the stand-in object model,
plus a scene-graph and GUI runtime inside the Godot head. Several times today's `mods/` (8 mod projects) and growing with every mod
version, against a target nobody can test except by running the mod.

**Recommendation: no-go** for a general DLL-loading layer. Per-mod reimplementation under `mods/` (ADR-019) stays the path:
measured here, even a small part-module DLL needs ~50 to 100 game names and 20 to 40 engine names, while its Periapsis
reimplementation is one `ModuleBehaviourDefinition`. Revisit only for a narrow target where the curve is short: e.g. a
"config-only" shim (mods whose DLL only reads `ConfigNode`s at load and registers a `PartModule` with `KSPField`s and no
`Update`) — the census can measure that subset if wanted (add a per-DLL "only these 200 names" report).

**Tests.** None touched (no `sim/`, `data/` or test changes); the tool builds with 0 warnings.
