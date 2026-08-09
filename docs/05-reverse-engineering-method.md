# Reverse-Engineering Method

The technique used to produce specifications `01`–`03`, written down because the remaining formats — vessel
files, saves, the archive container, and the undecoded regions of the model container — need the same
treatment, and because the failures below are cheaper to read about than to repeat.

Scope: deriving a **data format** from the shipped data files. Not applicable to deriving program behaviour;
that goes through behavioural observation (`CONTRIBUTING.md` §2).

---

## 1. The core idea: find an oracle

The obstacle in a self-describing binary format is circular: you cannot parse the structure until you know
the layout, and you cannot confirm the layout until you can parse the structure.

**Break it by finding something the format lets you locate independently of the parse.** Then use that as an
oracle to bound and check everything else.

Two oracles carried the entire model container analysis:

**The trailer must end exactly at end-of-file.** Scan every offset for a texture-table tag; at each
candidate, attempt the parse; accept only where it consumes precisely to the final byte. A false positive
would have to coincidentally terminate at EOF, which is vanishingly unlikely. This located the trailer in 654
of 702 files with no structural knowledge of anything before it.

**Object records have a signature no random data satisfies.** A length-prefixed ASCII string, then 40 bytes
of floats in which four consecutive values lie within ±1.01 (a normalised quaternion), then the literal
integer 24, then another valid string, then an integer below 32. This located **5613 objects** and partitioned
the whole object tree into bounded spans.

A good oracle has a property random bytes almost never satisfy — exact termination, a normalisation
constraint, a magic constant in a fixed position, a self-consistent count. Look for that property first.

---

## 2. Derive sizes from distributions, not from single files

With spans bounded by oracles, payload sizes fall out of statistics across thousands of instances rather than
hand-arithmetic on one file.

Collect (tag → span length) over the corpus and look at the distribution:

- **A single dominant value means a fixed-size chunk.** Child-object framing showed span length exactly 4 in
  **1055 of 1055** occurrences — not a tendency, a structural certainty, and strong enough to promote the
  claim to `[C]`.
- **Odd-numbered sizes mean an embedded string**, because strings break four-byte alignment. Three chunk
  types were identified as string-bearing purely from their sizes being odd.
- **Wide variance means the payload scales with a count** — mesh geometry, animation data.

This also validates the oracle: if the derived sizes tile the spans exactly, the span boundaries were right.

---

## 3. Identify arrays by value statistics

When a numeric array's meaning is unknown, sample it across the corpus and compute properties that only one
interpretation satisfies. From the mesh sub-arrays, over 114,459 sampled vertices:

| Evidence | Conclusion |
|---|---|
| 99.7% of values inside `[0,1]` | texture coordinates — nothing else clusters that way |
| Range −92 … +61, only 0.7% unit-length | positions — unbounded model-space magnitude |
| Strictly bounded to `[−1,1]`, 77% unit-length xyz | a normalised direction vector |

**Distinguishing candidates needs a property that separates them, not one they share.** Normals and tangents
are both normalised, so unit-length cannot tell them apart; the discriminator is the fourth component, which
should be ±1 for tangents. It was ±1 in only 15.9% of samples, which fits neither reading cleanly — so the
question was left open rather than resolved by preference. That is the correct outcome when the statistic
refuses to choose.

---

## 4. Test structural hypotheses by exhaustive fit

When several layouts are plausible, encode each and score it against the corpus. Require a strong,
falsifiable success condition — not merely "did not crash."

For the vertex layout the condition was: consume the vertex arrays, then parse index arrays, then require
**every index below the vertex count** and the total to land exactly on the span boundary. Nine candidate
strides were tested. The best scored 709 of 2124 with inconsistent remainders — a clear failure, and the
result that redirected the analysis toward a tagged sub-array stream, which was correct.

**A hypothesis that fits 30% of the corpus is refuted, not partially right.** Resist the temptation to treat
a majority fit as a result with exceptions.

---

## 5. Iterate to zero anomalies

The acceptance bar (`04-specification-standard.md` §3) is the whole corpus with no failures, no unknown
constructs, and no unconsumed bytes. Getting there is a loop:

1. Parse everything with current rules.
2. Where it fails, dump the surrounding bytes with offsets.
3. Find the construct that explains the failure.
4. Add the rule and re-run the whole corpus, not just the failing file.

Step 4 is where regressions get caught. The config container reached zero anomalies across 753 files this
way, and the one bug found en route — multiple braces on a single line — was invisible in every file
inspected by hand and obvious the moment the corpus was scanned.

---

## 6. Traps, all of which cost real time here

**Indentation is not structure.** The config format nests by brace balance alone; the shipped data contains
nodes at column zero that are logically several levels deep. Any parser inferring depth from whitespace
misreads real files.

**Braces are tokens, not lines.** Three files close two nodes on one line. A parser matching
`^\s*\}\s*$` silently loses a nesting level — silently being the problem, since the file still parses.

**Reference counts do not predict file counts.** A texture extension referenced 714 times had **2** files on
disk; another referenced 234 times had **zero**. A whole document section was published calling that format
critical before the directory was listed. **Count the files before ranking the work.**

**Stored names may be fossils.** Only 19 of 1341 texture references resolved by their literal filename; 1322
needed extension substitution. The names record a pre-conversion pipeline state. When a reference does not
resolve, suspect the reference before suspecting missing data.

**Sample the interior, not the edge.** The `.mbm` channel order was ambiguous at the first pixel — where every
candidate ordering reads plausibly — and unambiguous in the middle of the image. Edges and headers are the
least informative region of any bitmap.

**Hand arithmetic on hex dumps is unreliable at this scale.** Several offset calculations in this analysis
were wrong by one to two bytes and produced contradictory readings that took multiple rounds to unpick. Write
the tool early; let it compute offsets. The point at which the analysis started converging was the point at
which it stopped being done by hand.

**A constant is not a mask.** Two header integers were initially read as candidate channel masks. Scanning
the corpus showed both invariant across all 2131 instances — masks vary with content by definition, so the
reading was impossible. **Check whether a field varies before theorising about what its bits mean.**

**Sampling a handful of files invites confident error.** Both published `[C]` claims that were later
overturned came from reading a few files closely and generalising. Closeness of reading does not substitute
for breadth.

---

## 7. Tooling conventions

- Analysis tools live in `tools/`, are committed with the specification, and **take the corpus path as an
  argument**. Never hardcode an install location.
- Prefer many small modes over one monolith — the model prober grew modes for span statistics, header
  distributions, stride fitting, sub-tag chains, and array statistics, each a few dozen lines and each
  answering one question.
- Emit distributions, not samples. `top 8 values with counts` reveals structure; one example does not.
- Report the denominator always. "709 of 2124" is a finding; "709" is noise.

---

## 8. Applying this to the remaining work

| Target | Oracle to look for first |
|---|---|
| Vessel files, saves | Whether they reuse the config container syntax — one look, and it may collapse the whole problem |
| Archive container | Header magic, then an offset/length table that must tile the file exactly |
| Model container tag 25 | Already bounded by the object-header oracle; sizes are in hand, so go straight to §3 statistics |
| Animation data | Payload bounded by span; target-path strings are locatable landmarks inside it |
| Normals vs tangents | Compute face normals from a known mesh's own positions and indices, compare — the mesh is its own oracle |
