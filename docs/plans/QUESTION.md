# QUESTION — Why PLANETARY-DATA.md Part 2b was blocked

**Status: Largely resolved.** Six classical orbital elements (1, sma/ecc/inc/lpe/lan/mna) are now decoded
and documented in `docs/15-celestial-body-data.md` §8. Items 4, 5, 6 closed. Only SOI (2) genuinely survives
as open and is derivable from known elements.

## Still open (docs/15 §6)

1. **Orbital elements** (sma, ecc, inc, lpe, lan, mna) — **not searched for yet at all.** No byte-pattern scan has been run for these. The offsets are unknown.

2. **Sphere of influence** — not found in `CelestialBody`. Plausibly lives on a different object (an orbit-driver-equivalent) since SOI is a property of an *orbit*, not the body itself. Could be derivable from sma + both bodies' μ once those are known (`r_soi = a·(μ_body/μ_parent)^0.4`).

3. **Body name/description string** — `m_Name` is empty on every CelestialBody instance. Wherever the in-fiction name lives, it's in the still-unmapped custom-data bytes. (Note: we *can* get the name from the GameObject, which is what CelestialBodyReader already does — but the body's own internal name field is unmapped.)

4. **Atmosphere-presence data** — the region exists (atmosphere-bearing bodies have larger custom-data spans) but isn't field-mapped.

5. **Why instances split into two offset groups** (docs/15 §2) — real structural finding, no explanation. Not blocking for radius/gravity (those work fine per-group), but worth closing before trusting offsets for *other* fields, since whatever causes the 4-byte shift might also shift where sma/SOI/etc. would be found.

6. **PQS's own numeric fields are untouched** (docs/14 §8 item 1) — everything found under PQS so far is structural (which objects, materials, shaders), not PQS's own compiled field data. If orbital/physical parameters don't live on `CelestialBody`, PQS is an unstarted second place to look.

7. **The dozen `_Height`/`_HeightNoise` component scriptIds** (docs/14 §7.10) — identified as a closed set but not decoded. Unlikely to hold orbital elements, but if the "converge with observed behaviour" terrain design is ever pursued, their numeric fields would be the target.

## Why it's RE work, not implementation

The technique needed is `docs/05`'s method — blind statistical byte-pattern scanning using the `assetprobe` tooling (`finduniqueperbody` restricted to angle-plausible ranges for inclination/lan/lpe, distinct-per-body scan in the `1e6`–`1e12` range for semi-major axis). This happens in `format-docs/`, not in implementation code. The plan explicitly says: **"Do not write a sim-side orbital catalogue loader against guessed offsets."**

The tooling exists (`diffcustom`, `scandoubles`, `finduniqueperbody` — docs/15 §8) but the scans haven't been run for orbital parameters yet.
