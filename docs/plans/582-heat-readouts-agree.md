# 582 - Heat readouts state the temperature their percentage comes from

**Problem.** Since plan 578 a part has a skin and an interior temperature with separate limits. The heat line read "Heat 78 %  Barometer 413 K": the percentage came from the skin, the kelvin from the interior; the part window printed the interior 413 K / 1200 K (34 %). Second report: a barometer surface-mounted inside a closed service bay behind a heat shield still heated, because its mesh poked through the bay wall and the bay's all-corners-inside test rejected it.

**Change.**
- `PartThermalReadout.CriticalIsSkin/CriticalKelvin/CriticalLimitKelvin`; `HeatWarning.Text(readout)` prints "Heat 78 %  Barometer skin 1560 K / 2000 K" (" interior" when that node is the hotter; no node name for a part without a skin). The `Describe` path uses it.
- Part window: a part with a skin shows "Skin: x K / y K" and "Interior: x K / y K" rows (replacing "Temp"); others keep "Temp". `DemoFreePlaySession.FindThermalReadout` feeds it.
- `CargoBayAero.MountedInside`: a part surface-attached to the bay (either side of the link) whose origin lies in the closed box (same side inset, end margin and lookup radius) is inside even when its mesh pokes out [H, follows the original's attach-based shielding].
- Harness expected text in `AnimationCheck` updated to the new format.

**Tests.** `HeatWarningTests` (skin-critical and interior-critical text), `BayMountedPart582Tests` (inner-wall sensor shielded; no link not shielded; origin on the outer skin not shielded).

**Outcome.** Targeted tests 55/55 pass. Visual check not run.
