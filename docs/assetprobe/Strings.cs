// Raw byte-offset search for an ASCII needle, printing surrounding context. Used to locate
// celestial-body name strings and figure out what object structure surrounds them.
static class Strings
{
    public static void Run(string[] files, string needle)
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes(needle);
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int count = 0;
            var firstFew = new List<int>();
            for (int i = 0; i + bytes.Length <= b.Length; i++)
            {
                bool match = true;
                for (int k = 0; k < bytes.Length; k++) if (b[i + k] != bytes[k]) { match = false; break; }
                if (match) { count++; if (firstFew.Count < 10) firstFew.Add(i); }
            }
            if (count == 0) continue;
            Console.WriteLine($"{System.IO.Path.GetFileName(f)}: {count} occurrences of \"{needle}\"");
            foreach (var off in firstFew)
            {
                int from = System.Math.Max(0, off - 24), to = System.Math.Min(b.Length, off + bytes.Length + 24);
                var sb = new System.Text.StringBuilder();
                for (int o = from; o < to; o++) { if (o == off) sb.Append("|| "); sb.Append(b[o].ToString("X2") + " "); }
                Console.WriteLine($"   @{off}: {sb}");
            }
        }
    }
}
