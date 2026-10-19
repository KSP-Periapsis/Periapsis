// animatorscan <file>: every Animator component (classId 95) of one file -- owning node, prefab root, size, and the
// two PPtrs after the enabled flag (avatar, controller) -- so a facility's Animators can be told from ones that drive something (docs/17 section 8.5).
static class AnimatorScanMode
{
    public static void Run(string[] files, string which)
    {
        var f = files.First(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        var m = KscProbe.Load(f)!;
        long D = m.PF.H.DataOffset;
        int n = 0;
        foreach (var o in m.PF.Objects)
        {
            if (o.TypeId < 0 || m.PF.Types[o.TypeId].ClassId != 95) continue;
            long s = D + o.ByteOffset;
            long goPid = BitConverter.ToInt64(m.B, (int)s + 4);
            string go = m.Go.TryGetValue(goPid, out var g) ? g.Name : "?";
            string root = CrewFigure.RootName(m, goPid, out var rp);
            int avF = BitConverter.ToInt32(m.B, (int)s + 16); long avP = BitConverter.ToInt64(m.B, (int)s + 20);
            int ctF = BitConverter.ToInt32(m.B, (int)s + 28); long ctP = BitConverter.ToInt64(m.B, (int)s + 32);
            Console.WriteLine($"animator pathId={o.PathId} size={o.ByteSize} go=\"{go}\" root=\"{root}\"({rp}) avatar=({avF},{avP}) controller=({ctF},{ctP}) tail={Convert.ToHexString(m.B, (int)s + 40, (int)Math.Min(24, o.ByteSize - 40))}");
            n++;
        }
        Console.WriteLine($"{which}: {n} Animators");
    }
}
