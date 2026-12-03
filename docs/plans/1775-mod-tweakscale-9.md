# Plan 1775: TweakScale through the native host, round 9 (the resources, the attach nodes, the harness)

Status: partly done. Continues `1771-mod-tweakscale-8.md` (its "Not done (for round 9)" list). Branch `mod-tweakscale-9` (from
`origin/experimental-native-modssupport`, rebased onto `30641402` = plan 1774). Target `experimental-native-modssupport`, never `main`.

## Goal

Three steps: (1) the stand-in part's resource capacities follow a rescale (the 8x tank holds 8x its stock fuel), and the draft and the flight
carry them; (2) the attach nodes move with the rescale, and the draft's node offsets follow; (3) a harness run (editor, save, reload, launch)
with pictures. This round does (1) fully, (2) by measurement only (not fixed), and (3) not at all.

## Step 1: the resources (done)

Cause, measured (probes in the stand-in's `PartResource` and `PartResourceList`, since removed):

- TweakScale's Part exponent block has `Resources { !amount = 3, !maxAmount = 3, -ignore = ModuleFuelTanks }`. The `!` prefix sets
  `UseRelativeScaling`, so the factor is relative: the new rescale factor over the factor the part already has.
- The walk does reach both fields (`MemberUpdater.Create` finds them; the list is enumerated: `ScaleExponents.UpdateEnumerable` calls `ToArray`
  on `PartResourceList`). The stock 2.5 set does scale them: `amount` and `maxAmount` 180 to 1440 (the factor 2 cubed, the exponent 3).
- A reload does not. `PartScale(def, saved)` builds the part from the config (180) while the saved module already holds the 2.5 factor, so the
  relative factor is 1 and nothing changes. The reload test (`Tank_set_to_2_5_holds_eight_times_its_stock_fuel`) read 180.

Fix (the way the stock craft works: its RESOURCE nodes hold the rescaled capacity, and a load restores them before the mods run):

- `NativeModuleProvider.EditorSetField` returns, beside the module nodes, a RESOURCE node per resource of the part (name, amount, maxAmount).
- The craft, the editor's kept nodes and the flight's `CraftModules` pass RESOURCE nodes to `NativePartHost.Create` (`saved`), and
  `NativeWorld.AddConfigResources` restores each saved capacity before the modules load. The prefab never takes one. The module-matching loop
  in `Create` only matches MODULE nodes.
- Draft writer (`EditorAssemblyDraftCraftWriter`): kept RESOURCE nodes are written as kept (a fill rewrites the kept node's amount); a fill
  for a resource with a kept node no longer emits a second RESOURCE node (`KeptResourceNames`).
- Draft loader (`EditorAssemblyDraftCraftLoader`): a part's RESOURCE nodes ride with its kept modules, so a reloaded draft keeps them.
- The sim already reads instance RESOURCE nodes first (`CraftResourceBuilder.ResourcesForInstance`), so the flight tank holds the rescaled
  capacity without a sim change.

Test: `Tank_set_to_2_5_holds_eight_times_its_stock_fuel` unskipped and passing (LiquidFuel 180 to 1440, Oxidizer 220 to 1760).

## Step 2: the attach nodes (measured, not fixed)

Measured (`Tank_set_to_2_5_moves_its_attach_nodes_with_it`, skipped with its reason): the stock fuelTank's nodes `top` (0, 0.98, 0) and
`bottom` (0, -0.91, 0) do not move on the editor's own set to 2.5, nor on the reload. `ExternalPartScale.AttachNodePositions` (new, sim
record property, default null) reports the positions; the test reads them.

What is known:

- The derived `TweakScale.PartDB.StandardPartScaler` (in `Scale.PartDB.19x.dll`, the one the stand-in's KSP 1.12 selects; the base
  `Scaler::MoveAttachmentNodes` in `Scale.dll` is empty) does the move: for each node of `part.attachNodes` it finds the base node with
  the same id and calls `MoveNode`, which sets `position` to `base.position * absolute` (relative flag off) or `position * relative`
  (relative flag on). `ScalePart` passes the flags: `DoScale` (1,1), `DoRestore` (1,0), `VariantPartScaler.DoScale` (1,0), editor
  `DoFirstUpdate` (0,1).
- A probe on `Vector3.op_Multiply` (called by `MoveNode`) saw no multiply in any frame with `Scaler` on the stack, in the editor set or the
  reload. So the node loop does not run for this part: either `part.attachNodes` is empty for the scaler's `part`, or the scaler does not
  reach `MoveAttachmentNodes` for this part. Not measured further (the position field is written with `stfld`, so a property probe cannot
  see the write).
- The draft's stacking offsets come from the config's node positions, not the host's, so they do not follow even when the host moves the
  nodes. That seam is not built.

Next: find the scaler instance for the fuelTank (log its `part` and `part.attachNodes.Count` from a probe on `Part.attachNodes`'s owner, or
read `ScaleAndUpdate`'s caller), then the restore of node positions (same shape as Step 1) and the draft seam.

## Step 3: harness (not run)

No harness run, no pictures, no `C:\tmp\ts9-shots`. Not reached: the round stopped at Step 2.

## Numbers

- TweakScale install-backed tests (`--filter TweakScaleFromDllTests`, install copy at `C:\tmp\ts9-install`, the one-line fix in
  `GameData/TweakScale/patches/020_ScaleExponents.cfg` applied to that copy only): 7 tests, 6 pass, 1 fails:
  `TweakScale_dlls_are_counted_with_their_denominators` (expected 4 DLLs, found 7). The install copy holds the whole zip's
  `GameData/TweakScale` (including `Scale.PartDB.*` plugins), which the census counts. This happens with the copy the brief specified, not
  with the round's code.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1313 passed, ModHost native 95 passed, Sim 6186
  passed (1 skipped).
- `godot/Periapsis.Godot.csproj` built with `--no-incremental`: 0 warnings, 0 errors.

## Not done (for round 10)

- Step 2: why the scaler's node loop does not run for the fuelTank (see above), then node positions restored like the capacities, then
  the draft's stacking offsets from the host's positions.
- Step 3: the harness run (tank at 2.5 in the editor, save, reload, launch; mass equals draft mass) and the pictures.
- The census test's count with the full `GameData/TweakScale` copy (the owner decides which DLLs a test copy holds).

## Outcome

Step 1 done: the tank at 2.5 holds 8x its stock capacity after a reload, by saving the part's RESOURCE nodes beside its modules and restoring
them before the mods' rescale (the cause: TweakScale's relative resource exponents with no saved capacity). The flight reads the capacities
through the craft's instance RESOURCE nodes. Step 2 not fixed: the nodes do not move on either path, and the probe shows the scaler's node
loop does not run for this part. Step 3 not done.
