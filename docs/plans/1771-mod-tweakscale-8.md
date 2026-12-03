# Plan 1771: TweakScale through the native host, round 8 (the resources, the mass, the attach nodes)

Status: partly done. Continues `1768-mod-tweakscale-7.md` (its "Not done (for round 8)" list). Branch `mod-tweakscale-8`
(from `origin/experimental-native-modssupport` at `0cdd4acd`). Target `experimental-native-modssupport`, never `main`.

## Goal

Four steps: (1) the stand-in part carries its RESOURCE list, so TweakScale scales the capacities and the draft gets them; (2) the mass
of a stock tank set to 2.5 is about 8x its stock dry mass; (3) the attach nodes move with the scale, and the draft's node offsets follow;
(4) a harness run (editor, reload, launch) with pictures. This round does (2) fully, (1) and (3) partly, and not (4).

## Step 2: the dry mass (done)

`TweakScale.IPartMassModifier.GetModuleMass` (read from `Scale.dll`'s IL with a throwaway metadata dumper outside the repo) returns
`prefab.mass * (MassScale - 1)` when `IsScaled && scaleMass && scaler != null`, else 0. `MassScale` is 1 in the host, so the result was 0.
`MassScale` is written only by the module's exponent block (`TWEAKSCALEEXPONENTS { name = TweakScale, MassScale = ... }` made by
`ScaleExponents.treatMassAndCost` from the Part's `mass = 3`). Four causes, each measured:

1. **The exponent block never loaded.** `GameDatabase.GetConfigs("TWEAKSCALEEXPONENTS")` returned 0 nodes: `patches/020_ScaleExponents.cfg`
   did not parse (`Unclosed node 'TWEAKSCALEEXPONENTS:NEEDS[TweakScaleExperimental]' (reached end of file)`). The cause is in the file:
   its last closing brace is written as a comment (`//}`, line 776), so the node never closes. KSP reads the file (lenient at end of file);
   the data layer refuses a file with an unclosed node, by design (`UnparsedConfigWarningsTests`, and the owner's rule on broken mod files).
   **Owner decision needed:** the reference install's copy of this file cannot be read by the native host as shipped. This round
   corrected the one line in the test copy `C:\tmp\ts8-install` (`//}` to `}`) and changed nothing in the parser. Without that line the
   mass test is not reached and the mass stays 0.25 t.
2. **`FloatCurve.Curve` had no setter** (`MissingMethodException: FloatCurve.set_Curve`), so TweakScale's `TSGenericUpdater.OnRescale` threw
   before any exponent was written. Added the setter to the stand-in (`modhost/Stubs/Assembly-CSharp/Converters.cs`).
3. **The prefab was not the part's original.** TweakScale's `TSGenericUpdater` takes its base part from
   `PartLoader.getPartInfoByName(name).partPrefab`; the host never registered a part there, so the base was null. `PrefabOf` now sets the
   prefab on the registered `AvailablePart` (or adds the part's own `partInfo` to the loader's list when none exists).
4. **The prefab had no attach nodes or resources.** A rescale reads each node of the instance in the original; the prefab now gets the
   config's nodes (`EnsureConfigAttachNodes`) and its RESOURCE list (see step 1).

Result: `MassScale` 8 after the set (probe), `PartScale.MassTonnes` 2.0 t against the stock 0.25 t. Test:
`Tank_set_to_2_5_weighs_eight_times_its_stock_dry_mass` (install-backed, with the corrected copy).

## Step 1: the resources (partly done)

Done: `NativePartHost.AddConfigResources` (`modhost/Runtime/NativeWorld.cs`) builds the stand-in part's `PartResource` list from the config
(name, amount, maxAmount), on the instance and on the prefab. `PartScale` reports those capacities (`LiquidFuel=180, Oxidizer=220`), so the
host reports what the config says. Flight parts also carry the list now (the editor ship already did); the native suite passes.

Not done: TweakScale does not rescale the list. The Part exponent block is loaded and applied (no exception, the module's `MassScale` is
written), the `Resources` child exists, but `amount` and `maxAmount` stay at 180 and 220 at 2.5. Not found which step of
`ScaleExponents.UpdateEnumerable` / `UpdateFields` (for the `Resources` child with `!amount = 3`, `!maxAmount = 3`, `-ignore = ModuleFuelTanks`)
drops the items. The test `Tank_set_to_2_5_holds_eight_times_its_stock_fuel` is kept and skipped with that reason. The draft does not apply
the capacities either: the sim builds tanks from the catalogue's RESOURCE nodes (`CraftResourceBuilder.ResourcesForInstance`), and no
per-entry capacity exists in the draft.

## Step 3: the attach nodes (partly done)

Done: the prefab's nodes exist (the "Node top does not have counterpart in base part" warnings are gone).

Not done: the nodes do not move. After the set and `UpdateModules`, `top` is still at (0, 1, 0) and `bottom` at (0, -0.9, 0) in the stand-in
part, and the model child is at 2.0. TweakScale's `MoveAttachmentNodes` is reached (its warnings are gone) but writes no position; its cause is
not found. The draft's node offsets are not touched.

## Step 4: harness (not run)

No harness run and no pictures. `C:\tmp\ts8-shots` does not exist.

## Numbers

- Install-backed TweakScale tests (`--filter TweakScale`, test copy with the corrected line): all pass except the one skipped resources test
  (11 of 12 ran; plan 1768 had 11 of 11 before the mass test was added).
- Native host project (install-backed, with `PERIAPSIS_MOD_CORPUS` set): 103 passed, 0 failed, 104 skipped.
- Tank at 2.5: drawn size ratio 2.0 (plan 1768), dry mass 0.25 t to 2.0 t (8x), resources 180/220 (not scaled), node offsets unmoved.

## Not done (for round 9)

- Resources: why `ScaleExponents` leaves the `Resources` items unchanged (see step 1), then the draft's per-entry capacity.
- Attach nodes: TweakScale's `MoveAttachmentNodes` on the reload path, then the draft's node offsets.
- The owner's decision on `020_ScaleExponents.cfg` (the unclosed node at its end): tolerate KSP's behaviour for this known file, or keep the
  refusal and ship a corrected copy of the mod's file under the mod's own support folder.
- The harness steps (scaled tank in the editor, reload, launch mass = draft mass, pictures).

## Outcome

Step 2 done: the stock tank at 2.5 weighs 2.0 t (8x), by four fixes in the host and one line in the test copy of the mod's data (the
exponent file's unclosed node; the owner decides how that file is handled). Step 1 partly: the stand-in carries the config's capacities, but
TweakScale does not rescale them yet and the draft does not apply them. Step 3 partly: the prefab has the nodes, the nodes do not move. Step 4
not done.
