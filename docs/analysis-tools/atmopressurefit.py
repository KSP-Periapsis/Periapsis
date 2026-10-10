#!/usr/bin/env python3
"""Tests the stored pressure curve (doc 16 SS5.5) against the physical models the project could have used
instead of it.  Input is the text printed by `assetprobe <KSP_x64_Data> curvescan` (committed alongside as
curvescan-output.txt); no game file is read here.

    python atmopressurefit.py curvescan-output.txt

For each atmosphere body (the 5 with a temperature curve, a pressure curve and a surface) it reports the worst
relative error, over the stored pressure keyframes, of:

  (a) an isothermal exponential  P = P0 exp(-h/H)  with the single best-fit H (least squares on ln P);
  (b) the hydrostatic integral of the stored temperature curve  dP/dh = -P M g / (R T(h))  with CONSTANT g equal
      to the body's surface gravity (doc 15 SS5: g_ASL x 9.80665);
  (c) the same integral with g chosen to fit the first key (what a "gravity-like constant" model could do at best);
  (d) for the home body only, an Earth reference atmosphere with its altitudes multiplied by a single scale s
      (best-fit s), the explanation the implied-gravity ratio of ~1.25 suggested.

A model that cannot reproduce the stored keys within a few percent is not what the curve encodes, and the
stored curve is then the only source of the pressure profile.  Standard library only.
"""
import math
import re
import sys

R = 8.314462618
G0 = 9.80665
# doc 15 SS5 g_ASL (units of standard gravity), the values the corpus actually stores.
G_ASL = {"Kerbin": 1.00034, "Laythe": 0.800273, "Eve": 1.70058, "Duna": 0.300102, "Jool": 0.800273}


def parse(path):
    bodies, cur = {}, None
    for line in open(path, encoding="utf-8", errors="replace"):
        m = re.match(r"== (\w+) == .*sealevelPressure=(\S+) kPa meanMolarMass=(\S+)", line)
        if m:
            cur = bodies.setdefault(m.group(1), {"M": float(m.group(3)), "P": [], "T": []})
            continue
        m = re.match(r"\s+([PT])\[\s*\d+\] h=(\S+)\s+[pt]=(\S+)\s+in=(\S+)\s+out=(\S+)", line)
        if m and cur is not None:
            cur[m.group(1)].append(tuple(float(m.group(i)) for i in (2, 3, 4, 5)))
    return bodies


def hermite(keys, t):
    if t <= keys[0][0]:
        return keys[0][1]
    if t >= keys[-1][0]:
        return keys[-1][1]
    for a, b in zip(keys, keys[1:]):
        if t <= b[0]:
            dt = b[0] - a[0]
            u = (t - a[0]) / dt
            u2, u3 = u * u, u * u * u
            return ((2 * u3 - 3 * u2 + 1) * a[1] + (u3 - 2 * u2 + u) * dt * a[3]
                    + (-2 * u3 + 3 * u2) * b[1] + (u3 - u2) * dt * b[2])


def integrate(T, M, g, p0, hs):
    out, h, i_sum = {0.0: p0}, 0.0, 0.0
    for target in hs[1:]:
        n = max(1, int((target - h) / 10))
        dh = (target - h) / n
        for i in range(n):
            a = M * g / (R * hermite(T, h + i * dh))
            b = M * g / (R * hermite(T, h + (i + 1) * dh))
            i_sum += 0.5 * (a + b) * dh
        h = target
        out[target] = p0 * math.exp(-i_sum)
    return out


def worst(model, keys):
    w, wh = 0.0, 0.0
    for h, p, _, _ in keys[:-1]:  # the last key is exactly zero by construction
        e = abs(model[h] - p) / p
        if e > w:
            w, wh = e, h
    return w, wh


ISA = [(0, 288.15, -0.0065), (11000, 216.65, 0), (20000, 216.65, 0.001), (32000, 228.65, 0.0028),
       (47000, 270.65, 0), (51000, 270.65, -0.0028), (71000, 214.65, -0.002)]


def isa_pressure(H):
    p = 101.325
    for i, (h0, t0, lapse) in enumerate(ISA):
        h1 = ISA[i + 1][0] if i + 1 < len(ISA) else 1e9
        top = min(H, h1)
        if lapse == 0:
            p *= math.exp(-G0 * 0.0289644 * (top - h0) / (R * t0))
        else:
            p *= ((t0 + lapse * (top - h0)) / t0) ** (-G0 * 0.0289644 / (R * lapse))
        if H <= h1:
            return p


def main(path):
    bodies = parse(path)
    print(f"{'body':8} {'(a) isothermal':>16} {'(b) hydro, surface g':>22} {'(c) hydro, fitted g':>21}")
    for name in ("Kerbin", "Laythe", "Eve", "Duna", "Jool"):
        b = bodies.get(name)
        if not b or not b["P"] or not b["T"]:
            print(f"{name:8} (not in input)")
            continue
        P, T, M = b["P"], b["T"], b["M"]
        p0 = P[0][1]
        pts = [(h, math.log(p)) for h, p, _, _ in P[:-1]]
        # least-squares slope of ln P against h through the first key (anchored at p0)
        slope = sum((h) * (lp - math.log(p0)) for h, lp in pts) / sum(h * h for h, _ in pts)
        iso = {h: p0 * math.exp(slope * h) for h, _, _, _ in P}
        hs = [k[0] for k in P]
        gs = G_ASL[name] * G0
        hyd_s = integrate(T, M, gs, p0, hs)
        # fit g by bisection on the log error at the middle key
        mid = P[len(P) // 2]
        lo, hi = 0.01, 400.0
        for _ in range(60):
            g = 0.5 * (lo + hi)
            if integrate(T, M, g, p0, [0.0, mid[0]])[mid[0]] > mid[1]:
                lo = g
            else:
                hi = g
        hyd_f = integrate(T, M, g, p0, hs)
        ea, ha = worst(iso, P)
        eb, hb = worst(hyd_s, P)
        ec, hc = worst(hyd_f, P)
        print(f"{name:8} {100 * ea:8.1f}% @{ha:7.0f} {100 * eb:12.1f}% @{hb:7.0f} {100 * ec:11.1f}% @{hc:7.0f} (g={g:.3f})")
    k = bodies.get("Kerbin")
    if k:
        keys = k["P"]
        def sse(s):
            return sum(math.log(isa_pressure(h / s) / p) ** 2 for h, p, _, _ in keys[1:-1])
        s = min((x / 10000 for x in range(7000, 9000)), key=sse)
        errs = [(h, isa_pressure(h / s) / p - 1) for h, p, _, _ in keys[1:-1]]
        print(f"\n(d) Kerbin vs Earth reference atmosphere with altitudes x{s:.4f}: worst "
              f"{100 * max(abs(e) for _, e in errs):.2f}%, rms ln err {math.sqrt(sse(s) / len(errs)):.4f}")
        t = k["T"]
        print(f"    temperature-curve knees / reference layer tops: {t[1][0]:.2f}/11000 = {t[1][0] / 11000:.4f}, "
              f"{t[2][0]:.2f}/20000 = {t[2][0] / 20000:.4f}")


if __name__ == "__main__":
    main(sys.argv[1])
