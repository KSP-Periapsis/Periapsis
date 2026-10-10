#!/usr/bin/env python3
"""Compares PressureProbe recordings (analysis-tools/pressureprobe) with the stored pressure curve of doc 16 SS5.5.

    python pressureprobe-compare.py curvescan-output.txt flight-*.csv sweep-*.csv

Reads the curves from the committed `assetprobe curvescan` output (no game file is read), evaluates the stored
pressure (and temperature) curve at each recorded altitude with cubic-Hermite interpolation (doc 01 SS6), and
prints the relative error per file: row count, median / max error, and the altitude of the worst row.
A flight-log file (columns ut,body,altitude_m,static_pressure_kPa,...) is the observation; a sweep file
(body,altitude_m,pressure_kPa,...) is a function-output probe - report them under those names.

Rows are skipped, and counted, when the body is not in the curve file or the altitude is at or above the
atmosphere depth (the stored curve is exactly 0 there). Standard library only.
"""
import csv
import statistics
import sys

sys.path.insert(0, __import__("os").path.dirname(__file__) or ".")
from atmopressurefit import hermite, parse  # noqa: E402


def main(curve_file, files):
    bodies = parse(curve_file)
    for path in files:
        with open(path, newline="", encoding="utf-8") as fh:
            rows = list(csv.DictReader(fh))
        kind = "flight log" if rows and "static_pressure_kPa" in rows[0] else "sweep (function output)"
        pcol = "static_pressure_kPa" if kind == "flight log" else "pressure_kPa"
        errs, terrs, skipped = [], [], 0
        for r in rows:
            b = bodies.get(r.get("body", ""))
            if not r.get("altitude_m") or not b:
                skipped += 1
                continue
            h, p = float(r["altitude_m"]), float(r[pcol])
            if h >= b["P"][-1][0] or h < 0:
                skipped += 1
                continue
            want = hermite(b["P"], h)
            errs.append((abs(p - want) / want, h, p, want))
            tcol = "external_temp_K" if kind == "flight log" else "temperature_K"
            if r.get(tcol):
                terrs.append(abs(float(r[tcol]) - hermite(b["T"], h)))
        print(f"{path}: {kind}, {len(rows)} rows, {len(errs)} compared, {skipped} skipped")
        if not errs:
            continue
        rel = [e[0] for e in errs]
        worst = max(errs)
        print(f"  pressure rel. error: median {100 * statistics.median(rel):.4f}%  max {100 * worst[0]:.4f}% "
              f"at {worst[1]:.0f} m (read {worst[2]:.6g} kPa, stored curve {worst[3]:.6g} kPa)")
        if terrs:
            print(f"  temperature abs. error vs stored curve 1: median {statistics.median(terrs):.3f} K  max {max(terrs):.3f} K")


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2:])
