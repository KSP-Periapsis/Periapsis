# Terminology and Naming

The canonical vocabulary for Periapsis. Required reading alongside `CONTRIBUTING.md` §3, which states the
naming rule; this document supplies the words to use instead.

**This is the single place where the mapping between project-authored names and data-file literals lives.**
It must not be duplicated. Code that needs the mapping reads it from one table in one module, generated from
or checked against §3 below.

---

## 1. Referring to the original

| Use | Not |
|---|---|
| the original game | its title or abbreviation |
| the reference install | — |
| the original's sequel | that title |
| the reference implementation *(when discussing observed behaviour)* | — |
| crew, crew member, pilot, engineer, scientist | the species name |
| the original's mods, existing mods | — |

"The reference install" is the preferred term in specifications and tooling, because it carries the right
implication: a copy the *user* owns, used as a source of truth for comparison, never redistributed.

---

## 2. The rule in one line

**Did we choose this string, or must we match it?**

Chosen by us → marks must not appear. Must be matched → quote it verbatim as a code literal.

This is not a loophole. Data-contract identifiers are quoted *as data*; renaming them would make the
specifications wrong and the loaders non-functional. See `07-architecture-decisions.md` ADR-009.

In prose, a matched literal always appears in backticks, never as a bare word.

---

## 3. Celestial bodies

Project-authored code and prose use **role names**. Data-file literals are matched verbatim.

The role names below are descriptive of orbital and physical role only, so they carry no marks and remain
meaningful to a reader who has never played the original.

| Role name (project-authored) | Data literal | Orbital role |
|---|---|---|
| the star | `Sun` | system primary |
| the inner scorched world | `Moho` | innermost planet |
| the veiled world | `Eve` | dense-atmosphere planet |
| the veiled world's captured moon | `Gilly` | irregular minor moon |
| **the home body** | `Kerbin` | starting planet, has atmosphere and ocean |
| the home body's major moon | `Mun` | large airless moon |
| the home body's minor moon | `Minmus` | small airless moon |
| the rust world | `Duna` | thin-atmosphere planet |
| the rust world's moon | `Ike` | tidally-locked moon |
| the lone belt world | `Dres` | small isolated planet |
| **the outer gas giant** | `Jool` | gas giant |
| the ocean moon | `Laythe` | atmospheric, oceanic moon |
| the ice moon | `Vall` | icy moon |
| the great moon | `Tylo` | large high-gravity airless moon |
| the tumbling moon | `Bop` | irregular moon |
| the polar moon | `Pol` | small moon |
| the far world | `Eeloo` | outermost body |

**Verified facts about these literals** (measured across all `.cfg` files in a reference install):

- The star's data literal is `Sun`. The in-fiction star name that appears in community usage **never occurs as
  a `Body`/`Name`/`BodyName`/`PlanetName` value in any `.cfg` file** — a loader must not look for it there.
  **Correction:** an earlier draft of this line claimed the name "does not occur anywhere in the data files,"
  which was broader than what had actually been measured (`.cfg` files only). It does occur four times as a
  `Texture2D` object name in the `KSP_x64_Data/sharedassets9.assets` `SerializedFile` — an artist's decorative
  name for a scenery structure, not a body-identifier value — so the claim is now scoped to where it was
  actually checked. See `14-planetary-scene-data.md` §7.2 for the evidence.
- Body names never appear as node names. They occur only as *values*.
- Keys observed carrying a body-name value: `Body`, `Name`, `BodyName`, `PlanetName`.

### 3.1 Pseudo-values — and a case-sensitivity finding

Three values in body-name position are **not** body names but selectors, and any loader must handle them:

| Literal | Occurrences | Meaning |
|---|---|---|
| `_NotSun` | 130 | any body except the system primary |
| `_NotHome` | 28 | any body except the home body |
| `_Home` | 7 | the home body |

**Case is load-bearing here, which is a genuinely useful finding:** lowercase `body` takes *only* these three
pseudo-values (165 occurrences, no real body names), while capitalised `Body` takes *only* real body names
(96 occurrences, no pseudo-values). The two keys are disjoint in both name-case and value domain.

This is direct evidence bearing on the case-sensitivity question left open in `01` §9 — at minimum, a loader
that folds key case would merge two keys with different value domains. Not conclusive about the original's
comparison behaviour, but it makes case-folding demonstrably unsafe.

---

## 4. Format vocabulary

Terms used consistently across the specifications.

| Term | Meaning |
|---|---|
| **corpus** | the complete set of shipped files of one type in a reference install; the unit of validation |
| **node** | a named brace-delimited group in the configuration container |
| **pair** | a `key = value` line |
| **chunk** | a tag-introduced record in the model container |
| **sub-array** | a tagged vertex-attribute array inside a mesh chunk |
| **span** | the byte range between two located landmarks, used to bound an undecoded chunk |
| **oracle** | a structure locatable independently of the parse, used to validate or bound it (`05` §1) |
| **stem** | a filename without its extension; the unit of texture reference resolution (`03` §3) |
| **fossil** | a stored string recording a pipeline state that no longer holds, e.g. a texture extension that was later converted |
| **data literal** | a string a loader must byte-match; quoted verbatim, exempt from the naming rule |
| **behavioural observation** | a dated, reproducible measurement taken from the reference implementation |

---

## 5. Confidence labels

Used in every specification. Defined in `04-specification-standard.md` §2.

| Label | Meaning |
|---|---|
| `[C]` | confirmed — verified across the corpus, or structurally unambiguous |
| `[P]` | probable — consistent with all data, single plausible reading, not exhaustively verified |
| `[H]` | hypothesis — fits samples examined, needs verification |

---

## 6. Project-internal names

| Term | Meaning |
|---|---|
| **Periapsis** | the project |
| **`sim`** | the engine-independent simulation core |
| **`data`** | format loaders |
| **`unity`** | the presentation layer |
| **`tools`** | analysis and validation harnesses |
| **validation harness** | the tool that walks a reference install and reports parse coverage |
| **the projection boundary** | the seam where float64 simulation state becomes camera-local float32 render state |

---

## 7. Enforcement

- [ ] A CI check rejects marks in project-authored files, with an allowlist for backticked data literals.
- [ ] The role-name ↔ data-literal mapping exists in exactly one module, checked against §3 by a test.
- [ ] New specifications are reviewed against this vocabulary before merge.
