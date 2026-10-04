// Every Unity object descending from NamedObject serialises m_Name first: a 4-byte
// length-prefixed string, padded to 4-byte alignment. This is generic, publicly-known
// Unity object layout (not derived from the game's own code), the same category of
// background knowledge doc 08 already relies on for the UnityFS container itself.
// Reading it directly is far more targeted than a raw string search across the whole file.
static class NamedObjects
{
    public static void Run(string[] files, int classId, string? nameFilter)
    {
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) { Console.WriteLine($"{System.IO.Path.GetFileName(f)}: parse failed: {pf.Error}"); continue; }

            var names = new List<(string name, long size, long pathId)>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                if (pf.Types[o.TypeId].ClassId != classId) continue;
                long abs = pf.H.DataOffset + o.ByteOffset;
                if (abs + 4 > b.Length) continue;
                int len = System.BitConverter.ToInt32(b, (int)abs);
                if (len < 0 || len > 512 || abs + 4 + len > b.Length) continue;
                bool printable = true;
                for (int k = 0; k < len; k++) { byte c = b[(int)abs + 4 + k]; if (c < 0x20 || c > 0x7E) { printable = false; break; } }
                if (!printable) continue;
                string name = System.Text.Encoding.ASCII.GetString(b, (int)abs + 4, len);
                names.Add((name, o.ByteSize, o.PathId));
            }
            if (names.Count == 0) continue;
            var filtered = nameFilter == null ? names : names.Where(n => n.name.Contains(nameFilter, System.StringComparison.OrdinalIgnoreCase)).ToList();
            if (filtered.Count == 0) continue;
            Console.WriteLine($"{System.IO.Path.GetFileName(f)}: {names.Count} class-{classId} objects with a readable name" + (nameFilter != null ? $", {filtered.Count} matching \"{nameFilter}\"" : ""));
            foreach (var (name, size, pathId) in filtered.OrderByDescending(x => x.size).Take(60))
                Console.WriteLine($"   pathId={pathId,-8} size={size,-10} name=\"{name}\"");
        }
    }
}
