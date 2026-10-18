// objat <file> <absOffset,...> -- for each absolute file offset, name the object that contains it:
// pathId, classId, scriptId, object start/size, and the offset relative to the object's custom data
// (MonoBehaviour base fields parsed per doc 14 SS7.8). Used to attribute raw string hits (doc 14 SS7.22).
static class ObjAt
{
    public static void Run(string[] files, string which, IEnumerable<long> offsets)
    {
        var f = files.First(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        var b = File.ReadAllBytes(f);
        var pf = SerializedFileParser.Parse(b);
        foreach (var off in offsets)
        {
            var o = pf.Objects.FirstOrDefault(x => off >= pf.H.DataOffset + x.ByteOffset && off < pf.H.DataOffset + x.ByteOffset + x.ByteSize);
            if (o == null) { Console.WriteLine($"{off}: no object"); continue; }
            var te = pf.Types[o.TypeId];
            long start = pf.H.DataOffset + o.ByteOffset;
            string rel = "";
            if (te.ClassId == 114)
            {
                var mb = MonoBehaviourBaseParser.Parse(b, start, start + o.ByteSize);
                if (mb.Error == null) rel = $" custom+{off - mb.ParseEnd} name={mb.Name} go={mb.GameObject.PathId}";
            }
            Console.WriteLine($"{off}: pathId={o.PathId} class={te.ClassId} script={(te.ScriptId == null ? "-" : Convert.ToHexString(te.ScriptId))} start={start} size={o.ByteSize}{rel}");
        }
    }
}
