// Does the number of consecutive tag-0 (uint32 0) words immediately preceding a real
// object header vary? If nesting pops were encoded as "N zeros = pop N-1 levels then
// attach", we'd expect runs of length >1 to be common and structurally meaningful.
static class ZeroRun
{
    public static void Run(string[] files)
    {
        var runLen = new Dictionary<int,int>();
        int total = 0;
        var examples = new List<string>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            int guard = -1;
            for (int o = 8; o < treeEnd; o++)
            {
                if (!Spans.LooksLikeObjectHeader(b, o, out int aft, out _)) continue;
                if (o < guard) continue;
                guard = aft;
                total++;
                int run = 0;
                int q = o - 4;
                while (q >= 8 && BitConverter.ToUInt32(b, q) == 0) { run++; q -= 4; }
                runLen[run] = runLen.TryGetValue(run, out var c) ? c + 1 : 1;
                if (run >= 2 && examples.Count < 10)
                    examples.Add($"{Path.GetFileName(f)} @ {o}: run={run}");
            }
        }
        Console.WriteLine($"real object headers examined: {total}\n");
        Console.WriteLine("consecutive-zero-u32 run length immediately before header:");
        foreach (var kv in runLen.OrderBy(x => x.Key))
            Console.WriteLine($"   run={kv.Key,2}  x{kv.Value}  ({kv.Value*100.0/total:0.0}%)");
        if (examples.Count > 0)
        {
            Console.WriteLine("\nexamples with run>=2:");
            foreach (var e in examples) Console.WriteLine($"   {e}");
        }
    }
}
