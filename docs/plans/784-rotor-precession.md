# 784: rotor blade `precessionControl`

**Fixes:** the known-bugs entry "Rotor blades: `precessionControl` is read nowhere" (removed).

## Problem

The stock Val-Thopter saves `precessionControl = True` on 4 blades; no part config sets it. It was kept through load and save as nothing and read nowhere (plan 470).

## What was done

- `BladeControl.PrecessionControl` reads and keeps the saved flag (`Keys`, `Parse`, `DifferingPairs`, so the editor round-trips it).
- `RotorAero.SampleBlade`: a steering blade with the flag reads the signs of its response at the pose a quarter turn ahead along the spin (`RotorAero.Advance`, the sense of `Omega`); the deflection acts at the blade's own pose. `[H]`: the install gives no direction or angle; 90 degrees is the textbook phase of a gyroscopic rotor.
- The steering authority (a mean over a revolution) is unchanged. A stopped rotor takes no advance.

## Tests

`Helicopter470Tests`: parse, the four saved blades of the stock craft (install-backed), `Advance` by numbers for both spin senses.
