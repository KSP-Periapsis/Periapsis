# 1922: KSPCommunityFixes `HasModuleImplementingFast` NRE in the MechJeb ascent run (traced, not fixed)

Branch `1922-kspcf-hasmodule-nre`, from `origin/experimental-native-modssupport` (85a765d9). Findings only, no code change. Committed locally, not pushed.

## Goal

Plan 1917 left one KSPCommunityFixes site open: `HasModuleImplementingFast`, 1 NRE in the MechJeb ascent scenario. Trace it with
`PERIAPSIS_FAULT_SITES=1`, find the null, and fix it in the stand-ins. Then take the next-largest mod exception site (not TweakScale, not
Kopernicus `StarLightSwitcher`/`ShadowMan`) if time allows.

## Run

Command as plan 1917 (`editor-part-mods -mods-flight-computers -mods-autopilot ascent`, `-ascent-until 12400`), mod list of plan 1891, with
`PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=<list>` and `PERIAPSIS_FAULT_SITES=1`. Install is the read-only reference copy.
Output under a run folder outside the repo (not committed).

Result of the run:

- Check fails with `no mod exception: 23` (plan 1917's count). The KSPCommunityFixes NRE is still one of them.
- The scenario ended at UT 11736 s, about 60 s into the ascent (the ascent starts near UT 11673 s). Last sample: alt 2386 m, ap 4363 m,
  pe -597745 m (mid-ascent, not an orbit). The run did not reach `-ascent-until 12400`, so **this run does not confirm that the ascent closes**.
  Plan 1917's base reported apoapsis 80,117 m for the same command; the cause of the early end is not established. It happened after the
  check failed, and the harness JSON (`harness-editor-part-mods.json`) was not written.
- The per-group digest was not written by this run, so the per-site counts beyond the fault-site lines are not available.

## The fault site, traced

The stack at the NRE (stdout, the first mod frame above the fault):

```
System.NullReferenceException at KSPCommunityFixes.KSPObjectsExtensions.HasModuleImplementingFast[T](Part part)
   at FerramAerospaceResearch.FARAeroComponents.FARVesselAero.VesselUpdate(Boolean recalcGeoModules)
   at FerramAerospaceResearch.FARAeroComponents.FARVesselAero.FixedUpdate()
fault site: KSPCommunityFixes.KSPObjectsExtensions.HasModuleImplementingFast +IL 0 opcode 0x02 candidates [Part.cachedModules]
```

- The fault is at IL offset 0: the first `ldfld` on the `part` argument, so the argument is null. The member the NRE names is `Part.cachedModules`
  (the stand-in field, `modhost/Stubs/Assembly-CSharp/Aerodynamics.cs`, initialised, so the field itself is not null).
- **The caller is FAR's `FARVesselAero.VesselUpdate`, not an unknown frame.** Plan 1917 said the caller was not identified; it is now.
- FAR calls `HasModuleImplementingFast` once per part of the vessel it updates, so the null is a part-list entry (or a part read from a
  vessel field) that is null when FAR walks the craft. Candidates, not yet checked: an entry of `Vessel.parts` during a staging or a
  debris split (the scene had 6 vessels: the Kerbal X and 5 debris, all `rails`), or a `vessel.rootPart` that the stand-in leaves null
  for a vessel that is still being built.

## Not done, and why

- **The exact null in FAR's loop is not pinned.** Doing it needs the IL of `FARVesselAero.VesselUpdate` (the `call` sites and the
  `ldfld`/`callvirt` that produce the `part`), read with an opcode walk over the mod's metadata. `docs/analysis-tools/modsigs` lists member
  references and signatures but does not walk method bodies, so it cannot give that sequence. A small opcode walker over
  `System.Reflection.Metadata` is the next step (not written here).
- **No fix in the stand-ins.** The candidate fixes (skip null parts in the stand-in list, or return a non-null root for debris vessels) would
  change what FAR sees for every vessel; they should follow the walk, not precede it.
- **The next-largest site** (after the KSPCF site) was not attempted: the digest of this run was not written (see above).

## Second pass: the caller's null, and a fix (not verified in a full run)

- **The null is `Vessel.rootPart`.** An IL walk of `FARVesselAero.VesselUpdate` (a small `System.Reflection.Metadata` opcode walker, kept in the
  scratch folder, not the repo) shows the call at IL 0x0092 takes `ldarg.0; ldfld VesselModule::vessel; ldfld Vessel::rootPart; call
  HasModuleImplementingFast`. The `rootPart` read is a field read, so a null root reaches KSPCF unchanged.
- **Why the root is null.** `FARVesselAero.FixedUpdate` has no `loaded` guard. The stand-in gives every vessel its mods' vessel modules when the vessel
  is made (`NativeWorld.EnsureVesselModules`), and `NativeWorld.Runs` enables a module from the loaded flag alone. A vessel that stays loaded while
  its last part leaves keeps FAR's `FixedUpdate` running with no root. The activation refresh runs only on a change of the loaded flag, so it never
  noticed.
- **Change (`modhost/Runtime/NativeWorld.cs`, `SyncRootlessVesselModules`, called in `Tick`).** A vessel with no root part has its vessel modules
  disabled; when the root returns they are enabled again by the same `Runs` rule. It acts only on a change of root presence, so a steady vessel costs
  nothing. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- **Not verified.** Three MechJeb ascent runs with the change each ended at the harness's 90 s editor watchdog ("no frame of the scenario for 104 s")
  during the hub's body loading, before any ascent sample. Plan 1917's base run passed that point on a quieter machine. So: no ascent result, no
  digest, no check of the KSPCF count with this change. The fix is reasoned, not measured.
- **Tests.** The existing `VesselModuleTests` (Install tier) skipped (no corpus found this session), so they show nothing. No new targeted test: the
  new method is private and needs the flight fixture. The next step is a test that flies a vessel, empties its parts, and asserts its module is disabled.

## Next steps

1. Write the IL opcode walk for `FerramAerospaceResearch.FARAeroComponents.FARVesselAero.VesselUpdate` (in a scratch folder, not the repo),
   find the `part` source for the `HasModuleImplementingFast` call, and name the stand-in member that returns null there.
2. Re-run the MechJeb ascent to `-ascent-until 12400` and check whether the scenario ends at the check failure or at the time limit; record
   the final apoapsis and periapsis from the harness JSON.
3. Then take the next-largest site from that run's digest (not TweakScale, not Kopernicus `StarLightSwitcher`/`ShadowMan`).

## Outcome (plan 1924: the fix cherry-picked and run, not completed)

Plan 1924 cherry-picked `f0828a45` and `60fbc53b` (this change) onto its branch and ran the MechJeb ascent with `PERIAPSIS_HARNESS_STALL_S=300`
(the stall limit is now settable, see plan 1924). Command as plan 1917 with `-ascent-until 12400`, the 60-entry list of plan 1891, fresh saves and
content settings, one run under `C:\tmp\p1924-runs\ascent-1`.

- **The run did not reach the target.** The machine was at 100 % CPU (several agents), and the run advanced about 1 UT second per 40 wall
  seconds. It was stopped by its own PID at UT 11754.4 s (about 80 s into the ascent). The harness JSON (`harness-editor-part-mods.json`) is
  written only at the end of a run, so **there is no final apoapsis or periapsis and no digest JSON for this run**. The 1917 base figures
  (ap 80,086 m, pe 79,385 m, 23 exceptions) are not reproduced here.
- **What the partial log shows** (`godot.log` of that run): the check line `no mod exception: 23` (the same count as plan 1917's fix); 22 `NullReferenceException` blocks in the modhost log, of which 21 are the warning sink in `Boot.cs:769`
  and one each at TweakScale `SetupFromConfig` (via `OnAwake`), Kopernicus `ShadowMan.Init` and `StarLightSwitcher`. **No stack through
  `HasModuleImplementingFast` or `FARVesselAero.VesselUpdate` appears in the partial log**, and the FAR lines near the flight are start-up
  messages, not exceptions. Whether the 1922 change removed that NRE is therefore **not measured**: the run had not reached the point (plan 1917's trace: after the launch, with debris
  vessels) where the NRE was seen before.
- **Not done:** the digest by site from a finished run, the final ap/pe, and a comparison with plan 1917's base. Next: run the same command on an
  idle machine (or with `-ascent-until` lower, since the staging comes first) and read `harness-editor-part-mods.json`.

## Outcome (plan 1927: confirmed on the full ascent)

Plan 1927 ran the MechJeb ascent (`editor-part-mods`, `-ascent-until 12400`, the mod list of plan 1891, `PERIAPSIS_HARNESS_STALL_S=600`) on
branch head `61ef05e3` (which carries fix `60fbc53b`). The run finished on an idle machine:

- Apoapsis 80,081 m, periapsis 79,433 m (`harness-editor-part-mods.json`), orbit closed above the atmosphere.
- `modExceptions`: 0, `exceptionGroups` empty, check `passed: true`. Plan 1917's base was 43, its after3 23.
- `HasModuleImplementingFast` NullReferenceException: 0 lines in the run's `godot.log`, through the staging and the debris vessels. The fix holds.
- The NRE count in `godot.log` is 0 overall (`NullReferenceException` grep), so no other mod exception was logged either.

Run folder `C:/tmp/p1927-runs/ascent-1` (deleted at the end of plan 1927).

## Verification

No code changed in this plan. The fix itself, `60fbc53b`, is built into the godot head (`dotnet build godot/Periapsis.Godot.csproj
--no-incremental`, 0 warnings, 0 errors) and into `modhost/Runtime/Periapsis.ModHost.Native.csproj` (0 warnings, 0 errors), both on the 1924 branch.
