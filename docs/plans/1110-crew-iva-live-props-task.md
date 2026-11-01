# 1110-crew-iva-live-props-task.md

Plan: `1110-crew-iva-live-props.md`. Work one slice at a time; each ends merged on `main` with the stub updated.

## Slice 1 (done)

- [x] `IvaGaugeRules`: `AxisFraction`, `SpeedMode`, `NextSpeedMode`, `SpeedOf`, `SpeedText` (+ tests in `IvaGaugeRulesTests`).
- [x] `InteriorGauges`: axis, speed and button gauges; `PickClickable`; `Update` takes the session's `FlightControls`.
- [x] `IvaView`: click (press and release within 5 px), hover hand over a clickable, controls passed to the gauges.
- [x] Harness: `iva-spaces` press census, `iva-gauges` clicks, speed text and pitch bar.
- [x] Stub `crew-iva-portraits` updated; 0 build warnings.

## Slices 2 to 5

Open; picked up from the stub in order. Each gets its own section here when started.
