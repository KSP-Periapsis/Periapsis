# 040-electric-charge.md — Electricity generation and consumption

> **Status: placeholder — not started, not scoped.** Reserved as a slot in the plan numbering so it
> isn't picked up by something else. Write the real plan when this becomes the next thing to build.

**Created:** 2026-09-16
**Relationship to `039-rover-driving.md`:** deliberately sequenced after. Discussed while writing 039:
wheel motors drawing power is a real gap that plan leaves unfilled, but nothing in the project currently
models electrical consumption at all — RCS, gimbals and reaction wheels all ignore it too — so rovers
are not inconsistent by also ignoring it for now. `sim/Resources/ResourceInventory.cs` already models
resources generically (named tanks, `m_dry + Σ ρ_i q_i`), so `ElectricCharge` is just another resource
name whenever this plan starts; no part of 039 needs to change to make room for it. When this plan does
start, retrofitting a power-draw term into 039's wheel motor model is expected to be small — one field
plus a tank lookup, the same shape as 039's own `Brake` addition — not a rework.

## Scope, provisionally

Not yet investigated against the corpus. Expected to cover at least:

- Generation: solar panels (sun-angle/occlusion dependent), RTGs or equivalent (constant), fuel cells
  (resource-consuming).
- Storage: battery parts as `ElectricCharge` tanks via the existing `ResourceInventory`/`ResourceTank`
  machinery.
- Consumption: reaction wheels, RCS, gimbals, probe cores/command pods (idle drain), lights — and,
  picking up 039's deferred gap, wheel motors.
- Failure mode: what happens on depletion (loss of control authority is the obvious stock answer; needs
  its own investigation before assuming).

## Before writing the real plan

Follow `docs/plans/how-to-implement-a-plan.md` Stage 1 investigation: check the corpus for how the stock
solar panel / battery / generator modules declare their rates, whether `data/Parts/` has any partial
groundwork already (it does not, as of this placeholder), and which of the currently-power-blind systems
(RCS, gimbals, reaction wheels, wheels) should be retrofitted in the same plan versus left as documented
follow-ups.
