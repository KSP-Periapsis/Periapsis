# OBS-2026-10-08 — Object hierarchy of the large radial decoupler model

**Status:** complete — **⚠ provenance exception, read before citing**
**Date of run:** 2026-10-08
**Observer:** the owner's research thread, at the owner's direction; recorded here by Claude (AI assistant)
**Reference install:** **not the reference install.** The readings come from the owner's *decompiled
reconstruction*, running in the editor.
**OS:** Windows

**Question id:** none (raised in plan 079, decision 3)
**Cites / promotes into:** plan 079 (loader tag-8 / tag-2 sizes); `02` §8.8.1, §8.9

---

## 0. Provenance exception

This record departs from `11` §1 in one way, and says so here so that nothing citing it can launder it: **the
source is the decompiled reconstruction, not the shipped game.** The owner waived the rule for this one question
on 2026-10-08. The waiver follows the plan 066 precedent (`OBS-2026-10-03-launch-site-terrain-heights.md`).

The thread was asked for measured values only, and it reports reading the hierarchy through the engine's own
transform API, without reading loader code. No code, no names from the decompiled source, and no parsing logic
entered this record. The object names below are the model file's own strings.

**Confidence ceiling: `[P]`.** Anything promoted from this record is `[P]` at most, until a shipped-game check
agrees. One look at the part in the shipped game's editor is enough: is the plate parallel to the rods?

## 1. Question

`Squad/Parts/Utility/decouplerRadialHDM/model.mu` is the one stock model that `02` cannot parse byte-exactly:
there is a 28-byte span after `base`'s transform (§8.9). Is `base` a child of `anchor`, or its sibling?

- **Reading A**, today's Periapsis loader: `radialDecoupler1 → anchor → base`.
- **Reading B**, the loader with plan 079's corrections, and `muprobe ptree` rule P:
  `radialDecoupler1 → anchor, base`.

## 2. Hypothesis

B. Under B, `base`'s composed +Z in the part frame is (0, 1, 0); under A it is (0, 0, −1). The position is
(−0.1377, 0, 0) under either reading.

**Falsifier:** the running game parents `base` under `anchor`.

## 3. Procedure

1. The research thread loaded the part in the reconstruction's editor.
2. It dumped the built transform hierarchy (parent, local pose) and rendered the model alone with its root at
   identity, from the side and from the front.

## 4. Results

The thread reports that the model's root appears renamed to `model`.

| Object | Parent | Local position | Local rotation (xyzw) | Local scale |
|---|---|---|---|---|
| `model` (the file's root) | part root | (0, 0, 0) | (0, 0, 0, 1) | (1, 1, 1) |
| `anchor` | `model` | (0, 0, 0) | (−0.7071, 0, 0, 0.7071) | (1, 1, 1) |
| `base` | `model` | (−0.1377, 0, 0) | (−0.7071, 0, 0, 0.7071) | (1.2732, 1, 1) |

With the model root at identity, `base` is at (−0.1377, 0, 0), with +Z = (0, 1, 0) and +Y = (0, 0, −1).
`anchor` has the same axes. All three loaded instances agree (the part prefab, its editor icon, and the icon's
inner copy).

The screenshots were not added to this repo:

- **Side view:** a flat plate (`base`) beside a parallel rod assembly (`anchor`).
- **Front view:** a rectangular frame with two rods.

## 5. Conclusion

**Reading B `[P]`.** `anchor` and `base` are siblings. This agrees with:

- the rule-P tree of `02` §8.9.1;
- the loader with plan 079's corrections;
- the composed +Z of (0, 1, 0).

Reading A is what today's loader produces.

**Unchecked:** `base`'s x scale. The thread reports 1.2732; `02` §8.9 quotes the repeated float after this
transform as `1.2716`. That figure is a reading of the bytes in the unparsed span, not a scale measurement. It
does not bear on the parenting question, and is left for the §8.9 residual.

## 6. Follow-ups

- **Shipped-game check, to lift `[P]`:** place the part in the shipped game's editor and confirm the plate sits
  parallel to the rods.
- **Plan 079:** keep the corrected behaviour for this file. No per-file exception is needed.
