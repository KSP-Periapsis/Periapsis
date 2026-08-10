// Finds a literal ASCII needle in a file, then reports which parsed object (by pathId,
// class, and for MonoBehaviours, by scriptId hash) contains that byte offset.
static class Correlate
{
    public static void Run(string[] files, string needle)
    {
        var pattern = System.Text.Encoding.ASCII.GetBytes(needle);
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var hits = new List<int>();
            for (int i = 0; i + pattern.Length <= b.Length; i++)
            {
                bool match = true;
                for (int k = 0; k < pattern.Length; k++) if (b[i + k] != pattern[k]) { match = false; break; }
                if (match) hits.Add(i);
            }
            if (hits.Count == 0) continue;

            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) { Console.WriteLine($"{Path.GetFileName(f)}: {hits.Count} hits but parse failed: {pf.Error}"); continue; }

            Console.WriteLine($"{Path.GetFileName(f)}: {hits.Count} occurrences of \"{needle}\"");
            foreach (var hit in hits)
            {
                long rel = hit - pf.H.DataOffset;
                ObjEntry? owner = null;
                foreach (var o in pf.Objects)
                    if (rel >= o.ByteOffset && rel < o.ByteOffset + o.ByteSize) { owner = o; break; }
                if (owner == null) { Console.WriteLine($"   @{hit}: not inside any object's data span (rel={rel})"); continue; }
                var t = pf.Types[owner.TypeId];
                string className = Types.Known.TryGetValue(t.ClassId, out var n) ? n : $"class{t.ClassId}";
                string script = t.ScriptId != null ? BitConverter.ToString(t.ScriptId).Replace("-", "") : "-";
                Console.WriteLine($"   @{hit} (rel={rel}): pathId={owner.PathId} class={t.ClassId} ({className}) objectSpan=[{owner.ByteOffset},{owner.ByteOffset+owner.ByteSize}) scriptId={script}");
            }
        }
    }
}
