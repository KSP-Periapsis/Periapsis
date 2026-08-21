// Print one model's object hierarchy under the rule-P attachment rule established by
// `parenting` (a tag-1 chunk closes the current object's chunk list), with the composed
// rotation and position each object ends up with. The companion of `xforms`, which prints
// the same thing under the greedy rule doc 02 SS8.9 originally published.
//
// Usage: ptree <file|pathSuffix> [A]      -- optional trailing "A" prints the greedy tree
static class PTree
{
    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
    static string N(float f) => f.ToString("0.####", Inv);
    static string V(float[] v, int o = 0) => $"({N(v[o])},{N(v[o + 1])},{N(v[o + 2])})";

    public static void Run(string[] files, string selector, bool greedy)
    {
        string want = selector.Replace('/', Path.DirectorySeparatorChar);
        var chosen = files.Where(x => Path.GetFileName(x).Equals(selector, StringComparison.OrdinalIgnoreCase)
                                   || x.EndsWith(want, StringComparison.OrdinalIgnoreCase));
        foreach (var f in chosen)
        {
            var b = File.ReadAllBytes(f);
            var t = Parenting.Parse(b, !greedy, greedy ? 5 : 1);
            Console.WriteLine($"=== {Path.GetFileName(f)}  rule={(greedy ? "A (greedy)" : "P (tag 1 closes the object)")}  " +
                              $"objects={t.Objs.Count}  tag1={t.Tag1}  endDepth={t.EndDepth}  exact={(t.Exact ? "yes" : "NO")}");
            foreach (var o in t.Objs)
            {
                var z = Xform.QRot(o.Comp, new float[] { 0, 0, 1 });
                Console.WriteLine($"{new string(' ', o.Depth * 2)}{o.Name}   local {V(o.T, 0)} " +
                                  $"rot({N(o.T[3])},{N(o.T[4])},{N(o.T[5])},{N(o.T[6])}) scale {V(o.T, 7)}   " +
                                  $"composed+Z {V(z)}   composedPos {V(o.CPos)}");
            }
        }
    }
}
