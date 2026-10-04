// Mode `combine <csv>`: observed terrain (OBS-2026-10-03, [P] ceiling) against the planet-wide sampler alone
// (Periapsis.Data BodyElevationSampler with no decals and no flattens), per point, with the decal bytes at
// the point under the `radius` scale (+28 = disc radius, 14.65 m/px at the space centre) and each of the
// candidate orientations. Prints residual = observed - global, which is what a decal must supply.
using Periapsis.Data.Scene;
static class CombineMode
{
    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

    public static void Run(string dir, string csv, double rotDeg, bool mirror)
    {
        var sf = SerializedFile.Parse(File.ReadAllBytes(Path.Combine(dir, "sharedassets9.assets")));
        var global = BodyElevationSampler.BuildFromBindings(BodyHeightMapCatalog.ReadAll(sf));
        var decals = LaunchSiteDecalCatalog.ReadAll(sf);
        const int home = 5;
        var rows = File.ReadAllLines(csv).Skip(1).Select(l => l.Split(','))
            .Select(c => (id: c[0], lat: double.Parse(c[1], Inv), lon: double.Parse(c[2], Inv), h: double.Parse(c[3], Inv)))
            .Where(r => r.id.StartsWith("K-") || r.id.StartsWith("I-") || (r.id.StartsWith("A-") && System.Math.Abs(r.lat) < 2 && r.lon < -71 && r.lon > -75)).ToList();
        var hb = BodyHeightMapCatalog.ReadAll(sf).First(b => b.Map.Name == "kerbin_height_new");
        global.SetSeaLevelCorrection(hb.Map.Name, BodyElevationSampler.HomeSeaLevelByteShift / 255.0 * hb.A);
        // Which longitude convention does the sampler need? Score each candidate against the observed rows.
        var maps = new (string name, Func<double, double> f)[]
        {
            ("lon", l => l), ("-lon", l => -l), ("90-lon", l => 90 - l), ("90+lon", l => 90 + l),
            ("lon-90", l => l - 90), ("-90-lon", l => -90 - l), ("180-lon", l => 180 - l), ("lon+180", l => l + 180),
        };
        var lonMap = maps[0].f;
        double bestR = -2;
        foreach (var (name, f) in maps)
        {
            var xs = new List<double>(); var ys = new List<double>();
            foreach (var r in rows)
            {
                global.TryGetElevationMetres(home, r.lat * Math.PI / 180, f(r.lon) * Math.PI / 180, out var gg);
                xs.Add(gg); ys.Add(r.h);
            }
            double mx = xs.Average(), my = ys.Average(), sxy = 0, sxx = 0, syy = 0;
            for (int i = 0; i < xs.Count; i++) { sxy += (xs[i] - mx) * (ys[i] - my); sxx += (xs[i] - mx) * (xs[i] - mx); syy += (ys[i] - my) * (ys[i] - my); }
            double rr = sxx > 0 ? sxy / Math.Sqrt(sxx * syy) : 0;
            Console.WriteLine($"  lon mapping {name,-8}: r(global, observed) over {xs.Count} = {rr:F3}, global range {xs.Min():F0}..{xs.Max():F0}");
            if (rr > bestR) { bestR = rr; lonMap = f; }
        }
        const double mPerDeg = 600000 * Math.PI / 180;
        if (Environment.GetEnvironmentVariable("DECALFIT_SCAN") == "1")
        {
            // Scan orientation for the model terrain = lerp(global', P, (255 - b0) / 19), global' = c0 + c1 * global
            // calibrated on points outside the disc. Reports RMS over the points inside each disc, per site.
            foreach (var siteKsc in new[] { true, false })
            {
                var d = decals.First(x => x.Map.Width == (siteKsc ? 1024 : 256));
                int W = d.Map.Width;
                double cr = Math.Sqrt((double)d.CentreX * d.CentreX + (double)d.CentreY * d.CentreY + (double)d.CentreZ * d.CentreZ);
                double clat = Math.Asin(d.CentreY / cr) * 180 / Math.PI, clon = Math.Atan2(d.CentreZ, d.CentreX) * 180 / Math.PI;
                var site = rows.Where(r => siteKsc ? !(r.id.StartsWith("I-") || r.id.Contains("Island")) : (r.id.StartsWith("I-") || r.id.Contains("Island")))
                    .Select(r => { global.TryGetElevationMetres(home, r.lat * Math.PI / 180, lonMap(r.lon) * Math.PI / 180, out var gg); return (r, g: gg); }).ToList();
                var results = new List<(double rms, double deg, bool mir, double P, int n)>();
                foreach (var mir in new[] { false, true })
                    for (double deg = 0; deg < 360; deg += double.Parse(Environment.GetEnvironmentVariable("DECALFIT_STEP") ?? "2", System.Globalization.CultureInfo.InvariantCulture))
                    {
                        var samp = new List<(double obs, double g, double al)>();
                        foreach (var (r, g) in site)
                        {
                            double n = (r.lat - clat) * mPerDeg, e = (r.lon - clon) * mPerDeg * Math.Cos(clat * Math.PI / 180);
                            if (mir) e = -e;
                            double th = deg * Math.PI / 180, mpp = 2 * d.DiscRadiusMetres / W;
                            double a = Math.Cos(th) * e - Math.Sin(th) * -n, b = Math.Sin(th) * e + Math.Cos(th) * -n;
                            double u = W / 2.0 + a / mpp, v = W / 2.0 + b / mpp;
                            double al = 0;
                            if (u >= 0 && v >= 0 && u < W && v < W)
                            {
                                int px = 2 * ((int)v * W + (int)u);
                                al = Environment.GetEnvironmentVariable("DECALFIT_ALPHA") switch
                                {
                                    "b1" => d.Map.Payload[px + 1] / 255.0,
                                    "b0" => d.Map.Payload[px] / 255.0,
                                    "b0inv" => (255 - d.Map.Payload[px]) / 255.0,
                                    _ => (255 - d.Map.Payload[px]) / 19.0,
                                };
                            }
                            samp.Add((r.h, g, Math.Clamp(al, 0, 1)));
                        }
                        var calib = samp.Where(x => x.al == 0).ToList();
                        if (calib.Count < 3) continue;
                        double mx = calib.Average(x => x.g), my = calib.Average(x => x.obs);
                        double c1 = calib.Sum(x => (x.g - mx) * (x.obs - my)) / calib.Sum(x => (x.g - mx) * (x.g - mx)), c0 = my - c1 * mx;
                        // P by least squares on the inside points: obs - (1-al) gc = al * P
                        var ins = samp.Where(x => x.al > 0).ToList();
                        if (ins.Count < 3) continue;
                        double P = ins.Sum(x => x.al * (x.obs - (1 - x.al) * (c0 + c1 * x.g))) / ins.Sum(x => x.al * x.al);
                        double rms = Math.Sqrt(ins.Average(x => Math.Pow(x.obs - ((1 - x.al) * (c0 + c1 * x.g) + x.al * P), 2)));
                        results.Add((rms, deg, mir, P, ins.Count));
                    }
                Console.WriteLine($"== {(siteKsc ? "space centre" : "island")}: best orientations by inside RMS");
                foreach (var x in results.OrderBy(x => x.rms).Take(10))
                    Console.WriteLine($"   rot {x.deg,3} mirror={x.mir,-5} rms {x.rms,7:F1} m  P {x.P,7:F1}  inside n={x.n}");
            }
            return;
        }
        Console.WriteLine($"orientation rot={rotDeg} mirror={mirror}; columns: id obs global resid | dist(m) b0 b1");
        foreach (var r in rows)
        {
            global.TryGetElevationMetres(home, r.lat * Math.PI / 180, lonMap(r.lon) * Math.PI / 180, out var g);
            var d = decals.First(x => x.Map.Width == (r.lon > -73 ? 256 : 1024));
            int W = d.Map.Width;
            double cr = Math.Sqrt((double)d.CentreX * d.CentreX + (double)d.CentreY * d.CentreY + (double)d.CentreZ * d.CentreZ);
            double clat = Math.Asin(d.CentreY / cr) * 180 / Math.PI, clon = Math.Atan2(d.CentreZ, d.CentreX) * 180 / Math.PI;
            double n = (r.lat - clat) * mPerDeg, e = (r.lon - clon) * mPerDeg * Math.Cos(clat * Math.PI / 180);
            double dist = Math.Sqrt(n * n + e * e);
            if (mirror) e = -e;
            double th = rotDeg * Math.PI / 180, mpp = 2 * d.DiscRadiusMetres / W;
            double a = Math.Cos(th) * e - Math.Sin(th) * -n, b = Math.Sin(th) * e + Math.Cos(th) * -n;
            double u = W / 2.0 + a / mpp, v = W / 2.0 + b / mpp;
            string bytes = u >= 0 && v >= 0 && u < W && v < W
                ? $"{d.Map.Payload[2 * ((int)v * W + (int)u)],3} {d.Map.Payload[2 * ((int)v * W + (int)u) + 1],3}"
                : "out";
            Console.WriteLine($"{r.id,-24} {r.h,9:F1} {g,9:F1} {r.h - g,9:F1} | {dist,7:F0} {bytes}");
        }
    }
}
