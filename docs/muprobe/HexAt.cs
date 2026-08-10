// Dump raw bytes [start,end) of one named file, for manual inspection.
static class HexAt
{
    public static void Run(string[] files, string target, int start, int end)
    {
        var f = (target.Contains('\\') || target.Contains('/'))
            ? files.First(x => x.EndsWith(target.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase))
            : files.First(x => Path.GetFileName(x).Equals(target, StringComparison.OrdinalIgnoreCase));
        var b = File.ReadAllBytes(f);
        end = Math.Min(end, b.Length);
        Console.WriteLine($"file={Path.GetFileName(f)}  len={b.Length}  dumping [{start},{end})");
        var sb = new System.Text.StringBuilder();
        for (int o = start; o < end; o++)
        {
            if ((o - start) % 16 == 0) { if (o != start) sb.Append('\n'); sb.Append($"{o,7}: "); }
            sb.Append(b[o].ToString("X2")).Append(' ');
        }
        Console.WriteLine(sb.ToString());
    }
}
