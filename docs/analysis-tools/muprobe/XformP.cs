// Emit the same tab-separated dump as the `xforms` mode, but with the tree built under the
// rule-P attachment rule established by `parenting` (a tag-1 chunk closes the current
// object's chunk list) instead of the greedy rule doc 02 SS8.9 originally published.
//
// The schema is deliberately byte-for-byte the schema `xforms` emits, so the existing
// cross-check `analysis-tools/enginethrustaxis.py` can be pointed at this dump unchanged and
// re-run doc 18 SS10.6's composed-rotation-versus-node-geometry oracle against the new tree
// with no change to the scoring code. The five "rule B" columns carry the rule-P values
// again rather than a second rule, since rule B is superseded (doc 18 SS10.1).
//
// Usage: xformsp <file|pathSuffix|*> [nameSubstr,...]
static class XformP
{
    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
    static string N(float f) => f.ToString("0.######", Inv);
    static string V3(float[] t, int off) => $"{N(t[off])},{N(t[off + 1])},{N(t[off + 2])}";
    static string V4(float[] t, int off) => $"{N(t[off])},{N(t[off + 1])},{N(t[off + 2])},{N(t[off + 3])}";
    static string V(float[] v) => $"{N(v[0])},{N(v[1])},{N(v[2])}";

    public static void Run(string[] files, string root, string selector, string filter)
    {
        string rootFull = Path.GetFullPath(root).TrimEnd('\\', '/');
        string want = selector.Replace('/', Path.DirectorySeparatorChar);
        IEnumerable<string> chosen = selector is "*" or ""
            ? files
            : files.Where(x => Path.GetFileName(x).Equals(selector, StringComparison.OrdinalIgnoreCase)
                            || x.EndsWith(want, StringComparison.OrdinalIgnoreCase));
        var names = filter.Length == 0 ? Array.Empty<string>() : filter.Split(',', StringSplitOptions.RemoveEmptyEntries);

        int nFiles = 0, nExact = 0, nObjs = 0, nPrinted = 0;
        Console.WriteLine("# FILE\tpath\tversion\tobjects\texact\tgot\ttreeEnd");
        Console.WriteLine("# OBJ\tpath\tdepth\tparent\tname\tlocalPos\tlocalRot(x,y,z,w)\tlocalScale\t" +
                          "composedRot(x,y,z,w)\tcomposed+X\tcomposed+Y\tcomposed+Z\t" +
                          "naked\truleBdepth\truleBparent\truleBcomposedRot\truleBcomposed+Z\tcomposedPos");
        foreach (var f in chosen)
        {
            var b = File.ReadAllBytes(f);
            if (b.Length < 12) continue;
            uint ver = BitConverter.ToUInt32(b, 4);
            var t = Parenting.Parse(b, true, 1);
            nFiles++; if (t.Exact) nExact++; nObjs += t.Objs.Count;
            string rel = Path.GetFullPath(f).StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)
                ? Path.GetFullPath(f).Substring(rootFull.Length).TrimStart('\\', '/').Replace('\\', '/')
                : Path.GetFileName(f);
            Console.WriteLine($"FILE\t{rel}\t{ver}\t{t.Objs.Count}\t{(t.Exact ? "yes" : "NO")}\t{t.Got}\t{Anchor.ObjectTreeEnd(b)}");
            foreach (var o in t.Objs)
            {
                if (names.Length > 0 &&
                    !names.Any(n => o.Name.Contains(n, StringComparison.OrdinalIgnoreCase))) continue;
                string parent = o.Parent < 0 ? "-" : t.Objs[o.Parent].Name;
                var ax = Xform.QRot(o.Comp, new float[] { 1, 0, 0 });
                var ay = Xform.QRot(o.Comp, new float[] { 0, 1, 0 });
                var az = Xform.QRot(o.Comp, new float[] { 0, 0, 1 });
                Console.WriteLine($"OBJ\t{rel}\t{o.Depth}\t{parent}\t{o.Name}\t{V3(o.T, 0)}\t{V4(o.T, 3)}\t{V3(o.T, 7)}\t" +
                                  $"{V4(o.Comp, 0)}\t{V(ax)}\t{V(ay)}\t{V(az)}\t" +
                                  $"{(o.Naked ? 1 : 0)}\t{o.Depth}\t{parent}\t{V4(o.Comp, 0)}\t{V(az)}\t{V(o.CPos)}");
                nPrinted++;
            }
        }
        Console.WriteLine($"# files={nFiles} byteExact={nExact} objects={nObjs} printed={nPrinted}");
    }
}
