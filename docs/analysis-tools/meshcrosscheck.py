#!/usr/bin/env python3
"""A/B cross-check of doc 19's Unity `Mesh` decode against an independent third-party reader.

WHAT THIS IS, AND WHAT IT IS NOT
--------------------------------
`20-unity-mesh-format.md` derives the `Mesh` on-disk layout from the bytes of the shipped corpus, and
validates it with corpus-internal oracles (exact object-span consumption, the stored-vs-decoded
`m_LocalAABB` check, submesh tiling of the index buffer).  This script is a *supplementary* oracle: it
drives UnityPy (MIT, github.com/K0lb3/UnityPy) -- an independent, public implementation of Unity's OWN
engine serialization, with no relationship to the original game -- strictly as a BLACK BOX, and compares
its decoded output against `assetprobe meshdigest`'s.

The distinction matters and is the reason this is permissible under `CONTRIBUTING.md` §2, which draws the
line for a far more sensitive artefact (the game's own decompilation) in exactly these terms: "It is a
**testing** asset. Comparing observable behaviour is legitimate. Reading it to find out how to write
something is not."  No UnityPy source was read; only its public runtime API is called.  Nothing in
`20`'s layout derivation comes from it, and if this script were deleted every claim in `20` would still
stand on the corpus-internal evidence.

AssetRipper is deliberately NOT used here: it is GPL-3.0, and even black-box use is avoided to keep the
Apache-2.0 product repository's provenance uncomplicated.

NO GEOMETRY IS WRITTEN OR PRINTED.  Both sides reduce a mesh's positions and indices to a 64-bit FNV-1a
hash in memory; this script prints only counts, hashes and agreement statistics (CLAUDE.md rule 6).

USAGE
-----
    dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data-dir> meshdigest > digest.tsv
    python analysis-tools/meshcrosscheck.py <KSP_x64_Data-dir> digest.tsv [--only <file.assets>]

Requires UnityPy in the active environment (`pip install UnityPy`); install it outside the repository.
The corpus path is always an argument -- never hardcoded (`CONTRIBUTING.md` §4).
"""

import os
import struct
import sys
from collections import Counter

FNV_OFFSET = 0xCBF29CE484222325
FNV_PRIME = 0x100000001B3
MASK64 = (1 << 64) - 1


def fnv_u32(h, v):
    for i in range(4):
        h = ((h ^ ((v >> (8 * i)) & 0xFF)) * FNV_PRIME) & MASK64
    return h


def fnv_f32(h, value):
    """Hash a float32 by its raw bits, so the comparison is exact rather than decimal-formatted."""
    (bits,) = struct.unpack("<I", struct.pack("<f", value))
    return fnv_u32(h, bits)


def flatten3(vertices):
    """UnityPy hands back either a flat sequence of floats or a sequence of 3/4-component tuples."""
    if not vertices:
        return []
    first = vertices[0]
    if isinstance(first, (int, float)):
        return list(vertices)
    out = []
    for v in vertices:
        if hasattr(v, "x"):
            out.extend((v.x, v.y, v.z))
        else:
            out.extend(v[:3])
    return out


def read_expected(path):
    rows = {}
    with open(path, "r", encoding="utf-8") as fh:
        header = fh.readline()
        if not header.startswith("file\t"):
            sys.exit("digest file does not look like `assetprobe meshdigest` output")
        for line in fh:
            parts = line.rstrip("\n").split("\t")
            if len(parts) < 8:
                continue
            rows[(parts[0], int(parts[1]))] = {
                "name": parts[2],
                "verts": int(parts[3]),
                "idx": int(parts[4]),
                "subs": int(parts[5]),
                "pos": parts[6],
                "ihash": parts[7],
            }
    return rows


def main():
    args = [a for a in sys.argv[1:]]
    only = None
    if "--only" in args:
        i = args.index("--only")
        only = args[i + 1]
        del args[i:i + 2]
    if len(args) < 2:
        sys.exit(__doc__)
    corpus, digest_path = args[0], args[1]

    try:
        import UnityPy
        from UnityPy.helpers.MeshHelper import MeshHandler
    except ImportError:
        sys.exit("UnityPy is not installed in this environment; see the module docstring")

    expected = read_expected(digest_path)
    files = sorted(
        os.path.join(corpus, n)
        for n in os.listdir(corpus)
        if not n.endswith((".resS", ".resource")) and (n.endswith(".assets") or "." not in n)
    )
    if only:
        files = [f for f in files if os.path.basename(f) == only]

    seen = matched = 0
    agree_counts = agree_pos = agree_idx = 0
    unmatched_rows = 0
    reader_failures = Counter()
    disagreements = []

    for path in files:
        base = os.path.basename(path)
        try:
            env = UnityPy.load(path)
        except Exception as exc:                                  # noqa: BLE001 - report, don't crash
            reader_failures[f"{base}: load {type(exc).__name__}"] += 1
            continue
        for obj in env.objects:
            if obj.type.name != "Mesh":
                continue
            seen += 1
            key = (base, int(obj.path_id))
            want = expected.get(key)
            if want is None:
                unmatched_rows += 1
                continue
            try:
                data = obj.read()
                handler = MeshHandler(data)
                handler.process()
                verts = flatten3(handler.m_Vertices)
                indices = list(handler.m_IndexBuffer or [])
            except Exception as exc:                              # noqa: BLE001
                reader_failures[f"{type(exc).__name__}"] += 1
                continue
            matched += 1

            n_verts = len(verts) // 3
            counts_ok = n_verts == want["verts"] and len(indices) == want["idx"]
            if counts_ok:
                agree_counts += 1

            h = FNV_OFFSET
            for value in verts:
                h = fnv_f32(h, value)
            pos_ok = f"{h:016X}" == want["pos"]
            if pos_ok:
                agree_pos += 1

            h = FNV_OFFSET
            for value in indices:
                h = fnv_u32(h, int(value))
            idx_ok = f"{h:016X}" == want["ihash"]
            if idx_ok:
                agree_idx += 1

            if not (counts_ok and pos_ok and idx_ok) and len(disagreements) < 40:
                disagreements.append(
                    f'{base} pathId={obj.path_id} "{want["name"]}": '
                    f'counts {n_verts}/{len(indices)} vs {want["verts"]}/{want["idx"]} '
                    f"(countsOk={counts_ok} posOk={pos_ok} idxOk={idx_ok})"
                )

    print(f"Mesh objects the third-party reader enumerated : {seen}")
    print(f"  with a corresponding assetprobe digest row   : {matched} of {seen}"
          f"   (no digest row: {unmatched_rows})")
    print(f"  vertex count and index count agree           : {agree_counts} of {matched}")
    print(f"  position hash agrees (raw float32 bits)      : {agree_pos} of {matched}")
    print(f"  index hash agrees                            : {agree_idx} of {matched}")
    if reader_failures:
        print("  third-party reader failures (not assetprobe failures):")
        for reason, count in reader_failures.most_common():
            print(f"     {reason} x{count}")
    if disagreements:
        print(f"\nfirst {len(disagreements)} disagreements:")
        for line in disagreements:
            print("   " + line)


if __name__ == "__main__":
    main()
