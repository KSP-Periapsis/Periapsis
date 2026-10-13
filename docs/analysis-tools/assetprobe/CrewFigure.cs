// Instruments for doc 30 (the crew figure model and its animation clips).
//
//   animcomp  -- every legacy `Animation` component (classId 111) in the corpus, parsed against the public
//                Unity 2019.4 layout and checked for exact consumption; for each one, the owning node, its
//                scene/prefab root, and the clip list it references.
//
// Starting hypothesis for the Animation layout (public Unity engine type tree, same provenance category as
// GameObject.cs / Transform.cs; no game code consulted):
//   PPtr<GameObject> m_GameObject           12
//   uint8 m_Enabled, align 4                 4
//   PPtr<AnimationClip> m_Animation          12
//   vector<PPtr<AnimationClip>> m_Animations 4 + n*12
//   int32 m_WrapMode                          4
//   bool m_PlayAutomatically, bool m_AnimatePhysics, align 4   4
//   int32 m_CullingType                       4
// => 44 + 12n bytes. The falsifiable prediction: byteSize == 44 + 12n for every object.
using System.Text;

static class CrewFigure
{
    internal class AnimComp
    {
        public long PathId; public ComponentRef Go = new(); public byte Enabled;
        public ComponentRef Default = new(); public List<ComponentRef> Clips = new();
        public int WrapMode; public byte PlayAuto, AnimPhys; public int Culling;
        public bool Exact; public string? Error;
    }

    internal static AnimComp ParseAnim(byte[] b, long s, long e)
    {
        var a = new AnimComp();
        try
        {
            var r = new LE(b, (int)s);
            a.Go = new ComponentRef { FileId = r.I32(), PathId = r.I64() };
            a.Enabled = r.U8(); r.P += 3;
            a.Default = new ComponentRef { FileId = r.I32(), PathId = r.I64() };
            int n = r.I32();
            if (n < 0 || n > 4096) { a.Error = "count"; return a; }
            for (int i = 0; i < n; i++) a.Clips.Add(new ComponentRef { FileId = r.I32(), PathId = r.I64() });
            a.WrapMode = r.I32(); a.PlayAuto = r.U8(); a.AnimPhys = r.U8(); r.P += 2; a.Culling = r.I32();
            a.Exact = r.P == e;
            if (!a.Exact) a.Error = $"slop {e - r.P}";
        }
        catch (Exception ex) { a.Error = ex.GetType().Name; }
        return a;
    }

    internal static string NameAt(byte[] b, long s, long e)
    {
        if (s + 4 > e) return "";
        int len = BitConverter.ToInt32(b, (int)s);
        if (len < 0 || len > 512 || s + 4 + len > e) return "";
        return Encoding.ASCII.GetString(b, (int)s + 4, len);
    }

    internal static string RootName(KscProbe.Maps m, long goPid, out long rootPid)
    {
        rootPid = goPid;
        for (int guard = 0; guard < 256; guard++)
        {
            if (!m.TrOfGo.TryGetValue(rootPid, out var tp) || !m.Tr.TryGetValue(tp, out var t)) break;
            if (t.Father.FileId != 0 || t.Father.PathId == 0 || !m.Tr.TryGetValue(t.Father.PathId, out var ft)) break;
            rootPid = ft.GameObject.PathId;
        }
        return m.Go.TryGetValue(rootPid, out var g) ? g.Name : "?";
    }

    public static void RunAnimComp(string[] files, string? only)
    {
        int total = 0, exact = 0;
        foreach (var f in files)
        {
            var m = KscProbe.Load(f);
            if (m == null) continue;
            bool list = only != null && Path.GetFileName(f).Equals(only, StringComparison.OrdinalIgnoreCase);
            int ft = 0, fe = 0;
            foreach (var o in m.PF.Objects)
            {
                if (o.TypeId < 0 || m.PF.Types[o.TypeId].ClassId != 111) continue;
                long s = m.PF.H.DataOffset + o.ByteOffset;
                var a = ParseAnim(m.B, s, s + o.ByteSize);
                ft++; if (a.Exact) fe++;
                if (a.Error != null) Console.WriteLine($"  {Path.GetFileName(f)} pathId={o.PathId} size={o.ByteSize} ERROR {a.Error}");
                if (!list) continue;
                string go = m.Go.TryGetValue(a.Go.PathId, out var g) ? g.Name : "?";
                string root = RootName(m, a.Go.PathId, out var rp);
                var names = a.Clips.Select(c => c.FileId != 0 ? $"<ext{c.FileId}>" : c.PathId == 0 ? "<null>" :
                    m.ByPathId.TryGetValue(c.PathId, out var co) ? $"{c.PathId}:" + NameAt(m.B, m.PF.H.DataOffset + co.ByteOffset, m.PF.H.DataOffset + co.ByteOffset + co.ByteSize) : "<dangling>");
                Console.WriteLine($"anim pathId={o.PathId} go=\"{go}\" root=\"{root}\"({rp}) clips={a.Clips.Count} wrap={a.WrapMode} auto={a.PlayAuto} cull={a.Culling}");
                if (a.Clips.Count > 0) Console.WriteLine("    " + string.Join(", ", names));
            }
            total += ft; exact += fe;
            if (ft > 0) Console.WriteLine($"{Path.GetFileName(f),-26} Animation components: {ft}, exact consumption: {fe}");
        }
        Console.WriteLine($"\nTOTAL Animation components: {total}, consumed exactly: {exact}");
    }
}
