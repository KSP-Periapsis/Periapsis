# 667-body-rotation-flag.md: the body spin flag (format work, plan 666) and the generator fix

**Status:** DONE (2026-10-26). Branch `667-body-rotation-flag`. Shared `data/`; no head changes.
**Fixes:** `known-bugs.md` entry "Five bodies turn with an assumed day: owner measurement needed" (deleted; replaced by a short `[P]` entry that needs one shipped-game reading, Q-15-11).

## Part 1: the format work (plan 666)

Question: what separates the four bodies that store a 100 s rotation period from the rest, and does the stored period always mean the day?

Method (`docs/analysis-tools/assetprobe`, `procmods cbspin [full]`): every 4-aligned word of all 17 `CelestialBody` objects, keyed by offset from the object start and by offset from the rotation double (the position of the period, `docs/15` §11.1), filtered to positions present in all 17 that vary and hold only 0/1-sized values.

Evidence (`docs/15` §11.2a-b):

- An int32 bool at rotation+100 is `1` in 7 of 17 objects: ids 6, 9, 12, 13, 14, 15, 16 (`[C]`, exhaustive). The four `100` bodies are among them; ids 12, 15, 16 store real-looking periods (21,600, 12,950, 14,800).
- Second source, community wiki body pages (`[P]`): the 7 flagged bodies show a sidereal rotation equal to their orbital period (7 of 7); the 10 unflagged show the stored value (10 of 10), except the home body.
- The home body stores its solar day (21,600 s); the sidereal day shown is 21,549.425 s, which is `1/(1/21,600 + 1/9,203,545)`. It is the only body with the bool at rotation+24 set (`[H]` meaning "stored value is a solar day").
- Open: a shipped-game reading of the day of id 15 or 16 would make the flag meaning `[C]` (Q-15-11).

## Part 2: the fix

Bug: `StockBodyConfigGenerator.ResolveRotationPeriod` decided "synchronous" by "stored equals 100", so ids 12, 15 and 16 spun 2.5x, 42x and 61x too fast, and the home body used 21,600 s as a sidereal day (0.24 % fast).

Change:

- `data/Scene/BodyRotationReader.cs`: `ReadRotations` returns `BodyRotation(StoredSeconds, Synchronous, StoredIsSolarDay)` per body, from the bools at rotation+100 and rotation+24. `ReadStoredPeriods` is kept.
- `data/Scene/StockBodyConfigGenerator.cs`: `ResolveRotationPeriod` takes the flags: synchronous gives the orbital period about the parent; solar-day gives `1/(1/stored + 1/orbit)`; otherwise the stored value. The `RotationPeriods` override table still wins; its home body row (21,600 s) was removed because it would otherwise shadow the derived value, so the table is empty.
- `HomeBodySiderealDaySeconds` keeps its 21,600 value and name (it is the stored solar day); its doc comment says so.

Other uses of 21,600 s checked: `TrackingStationModel.DaySeconds` and `StrategyTexts.DaySeconds` are the clock/day length shown to the player (6 h solar, unchanged); `SiteDaylight` and `DemoFreePlaySession.HubClock` compute the solar day from the body's rotation and orbit, so the sunrise and clock now follow the true solar day (6 h) with the shorter sidereal spin; `HubCheck` bounds the sun button at 21,700 s (still holds). Test fixtures with `rotPeriod = 21600` are self-contained configs and unaffected.

Tests: `Install_RotationFlags_SevenSynchronousBodies_HomeBodyStoresASolarDay` (the flagged set is exactly 6, 9, 12, 13, 14, 15, 16; the +24 bool is the home body only), `Install_GeneratedBodyConfig_GivesEveryOrbitingBodyAPeriod` (home 21,549.425 within 1e-3; ids 12, 15, 16 equal the wiki orbital periods within 1 s; id 8 keeps its stored value), `Install_generated_session_turns_the_procedural_bodies_with_their_stored_day` updated.
