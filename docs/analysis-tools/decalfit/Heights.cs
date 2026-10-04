// Mode `points <csv>`: compare measured terrain heights (doc 11 observation record) with decal bytes
// under each scale/orientation hypothesis. Prints r and the least-squares line per hypothesis.
using Periapsis.Data.Scene;
static class HeightsMode
{
    public static void Run(string dir, string csv)
    {
        var mem = SerializedFile.Parse(File.ReadAllBytes(Path.Combine(dir, "sharedassets9.assets")));
        var rows = File.ReadAllLines(csv).Skip(1).Select(l => l.Split(','))
            .Where(c => !c[0].StartsWith("A-")).Select(c => (id: c[0], lat: double.Parse(c[1], System.Globalization.CultureInfo.InvariantCulture),
                lon: double.Parse(c[2], System.Globalization.CultureInfo.InvariantCulture), h: double.Parse(c[3], System.Globalization.CultureInfo.InvariantCulture))).ToList();
        foreach (var d in LaunchSiteDecalCatalog.ReadAll(mem))
        {
            bool ksc = d.Map.Width == 1024; int W = d.Map.Width;
            double r = Math.Sqrt((double)d.CentreX * d.CentreX + (double)d.CentreY * d.CentreY + (double)d.CentreZ * d.CentreZ);
            double clat = Math.Asin(d.CentreY / r) * 180 / Math.PI, clon = Math.Atan2(d.CentreZ, d.CentreX) * 180 / Math.PI;
            var pts = rows.Where(p => p.id.StartsWith(ksc ? "K-" : "I-")).ToList();
            Console.WriteLine($"== {d.Map.Name} centre ({clat:F5},{clon:F5}) +28={d.DiscRadiusMetres}");
            const double mPerDeg = 600000 * Math.PI / 180;
            foreach (var (label, mpp) in new[] { ("radius", 2 * d.DiscRadiusMetres / W), ("fullwidth", d.DiscRadiusMetres / W) })
                for (int rot = 0; rot < 4; rot++) for (int mir = 0; mir < 2; mir++)
                {
                    var xs = new List<double>(); var ys = new List<double>(); var desc = new List<string>();
                    foreach (var p in pts)
                    {
                        double n = (p.lat - clat) * mPerDeg, e = (p.lon - clon) * mPerDeg * Math.Cos(clat * Math.PI / 180);
                        if (mir == 1) e = -e;
                        double a = e, b = -n; for (int k = 0; k < rot; k++) (a, b) = (-b, a);   // image u,v before rotation: east = +u, north = -v
                        double u = W / 2.0 + a / mpp, v = W / 2.0 + b / mpp;
                        if (u < 0 || v < 0 || u >= W || v >= W) { desc.Add($"{p.id}:out"); continue; }
                        int b1 = d.Map.Payload[2 * ((int)v * W + (int)u) + 1];
                        xs.Add(b1); ys.Add(p.h); desc.Add($"{p.id}:{b1}/{p.h:F0}");
                    }
                    if (xs.Count < 3) continue;
                    double mx = xs.Average(), my = ys.Average(), sxy = 0, sxx = 0, syy = 0;
                    for (int i = 0; i < xs.Count; i++) { sxy += (xs[i] - mx) * (ys[i] - my); sxx += (xs[i] - mx) * (xs[i] - mx); syy += (ys[i] - my) * (ys[i] - my); }
                    double rr = sxx > 0 && syy > 0 ? sxy / Math.Sqrt(sxx * syy) : 0, slope = sxx > 0 ? sxy / sxx : 0;
                    Console.WriteLine($"{label,-9} rot={rot * 90,3} mirror={mir} n={xs.Count,2} r={rr:F3} h={my - slope * mx:F1}+{slope:F3}*b1");
                    if (rr > 0.8) Console.WriteLine("    " + string.Join(" ", desc));
                }
        }
    }
}
