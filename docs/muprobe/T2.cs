// Probe tag 2: [2][u32][string]... — find the repeating unit.
static class T2
{
    public static void Run(string[] files)
    {
        int n=0;
        var firstU32=new Dictionary<uint,int>();
        var samples=new List<string>();
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
            {
                int p=s;
                while(p<e)
                {
                    long end=Walk.ChunkEnd(b,p,e,out uint tag);
                    if(tag==2)
                    {
                        n++;
                        if(p+8<=e) { uint u=BitConverter.ToUInt32(b,p+4); firstU32[u]=firstU32.TryGetValue(u,out var q)?q+1:1; }
                        if(samples.Count<4)
                        {
                            var r=new R(b,p+4);
                            var sb=new System.Text.StringBuilder();
                            sb.Append($"span={e-p}b  ");
                            if(r.Can(4)) sb.Append($"u32={r.U32()}  ");
                            for(int k=0;k<8 && r.P<e;k++)
                            {
                                var st=r.PeekStr();
                                if(st!=null&&st.Length>=2){ r.Str(); sb.Append($"STR\"{st}\" "); }
                                else if(r.Can(4)){ int at=r.P; uint u2=r.U32(); float fl=BitConverter.ToSingle(b,at);
                                    sb.Append(Math.Abs(fl)>1e-6&&Math.Abs(fl)<1e9 ? $"f={fl:0.###} " : $"u={u2} "); }
                                else break;
                            }
                            samples.Add(sb.ToString());
                        }
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
        }
        Console.WriteLine($"tag-2 chunks reached: {n}\n");
        Console.WriteLine("first u32 of payload:");
        foreach(var kv in firstU32.OrderByDescending(x=>x.Value).Take(8)) Console.WriteLine($"   {kv.Key,6} x{kv.Value}");
        Console.WriteLine("\ntoken samples:");
        foreach(var s in samples) Console.WriteLine($"   {s}");
    }
}
