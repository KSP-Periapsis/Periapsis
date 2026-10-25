# plasma-blackout

**Idea (owner, 2026-10-24):** a game option, off by default, that cuts the radio link while a craft is wrapped in re-entry plasma.

## Diagnosis so far

Plan 646 draws the plasma and exposes its strength: `AeroFxLevels.Plasma` (0..1, from the install's `aeroFX*` keys, `sim/Presentation/AeroFxRules.cs`;
`DemoFreePlaySession.PrimaryAeroFx`) and, as drawn and smoothed, `PlasmaFxNodes.Intensity` in the Godot head. A blackout needs a threshold on that value
(and a hysteresis so the link does not flicker), the signal rule of the comm network to take it as a reason to be down (`CommNet`, plan 425), a message when it
starts and ends, and the option in the game settings. Nothing of it is built.
