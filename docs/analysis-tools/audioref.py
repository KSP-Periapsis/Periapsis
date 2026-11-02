"""audioref.py -- which shipped audio clips does the install's config data name, and which name nothing? (doc 29 SS8 Q2, doc 08 SS2.2)

Cross-references three sources, reading only the bytes of the shipped files:
  1. AudioClip assets (embedded FSB5 clips): the table printed by `assetprobe <KSP_x64_Data> audiores list`,
     passed in as a file (see --audiores). This tool never runs assetprobe itself.
  2. Loose audio files under GameData (.wav, .ogg): headers only (WAV fmt chunk, Ogg Vorbis identification
     header and last Ogg page granule). No sample is read or printed.
  3. Config references in GameData .cfg files: every `clip`, `idleClip`, `burstClip` value and every part-level
     legacy `sound_<clip> = <event>` key (doc 29 SS3, SS5). Each reference is reduced to its basename without
     extension, so `Squad/Sounds/foo.wav` and `foo` count as the same clip name.

Output: per-source tables, then the denominators for "referenced by config" vs "named by nothing".
Clip names are identifiers and are printed; payload is not.

No install path is hardcoded; both inputs are arguments.

Usage:
    python audioref.py <GameData-path> --audiores <file-with-audiores-list-output> [--unreferenced-only]
"""
import argparse
import collections
import os
import re
import struct
import sys


def read_audiores(path):
    """Parse lines of `assetprobe ... audiores list`: "<file>  "<name>" mode=.. ch=N hz=N len=X.XXXs size=N ...".
    Returns list of dicts, one per AudioClip record (the tool prints one record per line)."""
    out = []
    pat = re.compile(r'^\s*(\S+)\s+"(.*)" mode=(\S+) ch=(\d+) hz=(\d+) len=([0-9.]+)s')
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            m = pat.match(line)
            if m:
                out.append({"file": m.group(1), "name": m.group(2), "codec": m.group(3),
                            "ch": int(m.group(4)), "hz": int(m.group(5)), "len": float(m.group(6))})
    return out


def wav_header(path):
    """Return (channels, rate, bits, seconds) from a RIFF/WAVE header; None if not parseable."""
    with open(path, "rb") as f:
        head = f.read(64)
        if len(head) < 12 or head[:4] != b"RIFF" or head[8:12] != b"WAVE":
            return None
        f.seek(12)
        fmt = None
        data_size = None
        while True:
            hdr = f.read(8)
            if len(hdr) < 8:
                break
            cid, csz = hdr[:4], struct.unpack("<I", hdr[4:])[0]
            if cid == b"fmt ":
                body = f.read(csz)
                fmt = struct.unpack("<HHIIHH", body[:16])
            elif cid == b"data":
                data_size = csz
                break
            else:
                f.seek(csz + (csz & 1), 1)
        if fmt is None or data_size is None:
            return None
        _tag, ch, rate, byterate, _align, bits = fmt
        secs = data_size / byterate if byterate else 0.0
        return ch, rate, bits, secs


def ogg_header(path):
    """Return (channels, rate, seconds) for an Ogg Vorbis file from its identification header and last page granule."""
    with open(path, "rb") as f:
        b = f.read(4096)
        i = b.find(b"\x01vorbis")
        if i < 0:
            return None
        ch = b[i + 11]
        rate = struct.unpack("<I", b[i + 12:i + 16])[0]
        size = os.path.getsize(path)
        f.seek(max(0, size - 65536))
        tail = f.read()
        j = tail.rfind(b"OggS")
        secs = 0.0
        if j >= 0 and j + 14 <= len(tail) and rate:
            gran = struct.unpack("<q", tail[j + 6:j + 14])[0]
            secs = gran / rate if gran > 0 else 0.0
        return ch, rate, secs


def config_refs(gamedata):
    """Collect config references: clip-valued keys and part-level sound_<clip> legacy keys.
    Returns Counter of clip basenames -> reference count, and a dict basename -> set of cfg files."""
    refs = collections.Counter()
    where = collections.defaultdict(set)
    key_re = re.compile(r"^\s*(clip|idleClip|burstClip|sound_[A-Za-z0-9_]+)\s*=\s*(.+?)\s*(//.*)?$")
    for root, _dirs, files in os.walk(gamedata):
        for fn in files:
            if not fn.lower().endswith(".cfg"):
                continue
            p = os.path.join(root, fn)
            try:
                with open(p, encoding="utf-8-sig", errors="replace") as f:
                    lines = f.readlines()
            except OSError:
                continue
            for line in lines:
                if line.lstrip().startswith("//"):
                    continue
                m = key_re.match(line)
                if not m:
                    continue
                key, val = m.group(1), m.group(2).strip()
                if key.startswith("sound_"):
                    # legacy form: sound_<clip> = <event>; the clip name is the key tail
                    name = key[len("sound_"):]
                    name = "sound_" + name
                else:
                    name = os.path.splitext(os.path.basename(val.replace("\\", "/")))[0]
                refs[name] += 1
                where[name].add(os.path.relpath(p, gamedata))
    return refs, where


def loose_audio(gamedata):
    out = []
    for root, _dirs, files in os.walk(gamedata):
        for fn in files:
            low = fn.lower()
            if low.endswith(".wav") or low.endswith(".ogg"):
                p = os.path.join(root, fn)
                rel = os.path.relpath(p, gamedata).replace("\\", "/")
                try:
                    info = wav_header(p) if low.endswith(".wav") else ogg_header(p)
                except (OSError, struct.error):
                    info = None
                out.append({"rel": rel, "base": os.path.splitext(fn)[0], "ext": low[-3:], "info": info})
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("gamedata")
    ap.add_argument("--audiores", required=True, help="output file of `assetprobe <KSP_x64_Data> audiores list`")
    ap.add_argument("--unreferenced-only", action="store_true")
    a = ap.parse_args()

    emb = read_audiores(a.audiores)
    refs, where = config_refs(a.gamedata)
    loose = loose_audio(a.gamedata)
    loose_bases = collections.Counter(x["base"] for x in loose)

    print(f"AudioClip records (embedded): {len(emb)}   distinct names: {len({e['name'] for e in emb})}")
    print(f"Loose audio files under GameData: {len(loose)} (wav {sum(x['ext']=='wav' for x in loose)}, ogg {sum(x['ext']=='ogg' for x in loose)})")
    print(f"Distinct config clip/sound_ reference names: {len(refs)} (total references {sum(refs.values())})")

    print("\n-- embedded clips, by name --")
    seen = set()
    n_ref_rec = 0
    for e in emb:
        r = e["name"] in refs
        n_ref_rec += r
        if args_skip(a, r):
            continue
        dup = " (name also loose)" if loose_bases.get(e["name"]) else ""
        cfg = ",".join(sorted(where.get(e["name"], []))) if r else ""
        print(f"  {'REF' if r else '---'}  {e['file']:<22} \"{e['name']}\" {e['codec']} ch={e['ch']} hz={e['hz']} len={e['len']:.3f}s{dup} {cfg}")
        seen.add(e["name"])
    print(f"  embedded records referenced by config: {n_ref_rec} of {len(emb)}")
    print(f"  distinct embedded names referenced: {len({e['name'] for e in emb if e['name'] in refs})} of {len({e['name'] for e in emb})}")

    print("\n-- loose audio files, by basename --")
    n_loose_ref = 0
    for x in loose:
        r = x["base"] in refs
        n_loose_ref += r
        if args_skip(a, r):
            continue
        info = x["info"]
        desc = "unparsed" if info is None else (
            f"ch={info[0]} hz={info[1]} bits={info[2]} len={info[3]:.3f}s" if x["ext"] == "wav"
            else f"ch={info[0]} hz={info[1]} len={info[2]:.3f}s")
        emb_hit = " (also embedded)" if any(e["name"] == x["base"] for e in emb) else ""
        print(f"  {'REF' if r else '---'}  {x['rel']} {desc}{emb_hit}")
    print(f"  loose files referenced by config (by basename): {n_loose_ref} of {len(loose)}")

    # clips named by nothing: neither embedded-referenced nor loose-referenced
    unnamed_emb = sorted({e["name"] for e in emb if e["name"] not in refs})
    unnamed_loose = sorted({x["base"] for x in loose if x["base"] not in refs})
    print(f"\nEmbedded clip names named by no config: {len(unnamed_emb)} of {len({e['name'] for e in emb})}")
    print(f"Loose audio basenames named by no config: {len(unnamed_loose)} of {len({x['base'] for x in loose})}")
    return 0


def args_skip(a, referenced):
    return a.unreferenced_only and referenced


if __name__ == "__main__":
    sys.exit(main())
