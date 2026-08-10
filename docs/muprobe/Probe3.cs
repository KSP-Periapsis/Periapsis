// Token dump for the three remaining undecoded chunk types.
static class Probe3
{
    public static void Run(string[] files)
    {
        var shown=new Dictionary<uint,int>();
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
            {
                int p=s;
                while(p<e)
                {
                    long end=Walk.ChunkEnd(b,p,e,out uint tag);
                    if(tag==2||tag==9||tag==32)
                    {
                        shown.TryGetValue(tag, out int c);
                        if(c<2)
                        {
                            shown[tag]=c+1;
                            Console.WriteLine($"=== tag {tag}  file={Path.GetFileName(f)}  bytesToSpanEnd={e-p} ===");
                            var r=new R(b,p+4);
                            for(int k=0;k<34 && r.P<e;k++)
                            {
                                int at=r.P;
                                var st=r.PeekStr();
                                if(st!=null&&st.Length>=2){ r.Str(); Console.WriteLine($"   +{at-p,-5} STR \"{st}\""); continue; }
                                if(!r.Can(4)) break;
                                uint u=r.U32(); float fl=BitConverter.ToSingle(b,at);
                                string fs=(Math.Abs(fl)>1e-7&&Math.Abs(fl)<1e9)?fl.ToString("0.#####"):"-";
                                Console.WriteLine($"   +{at-p,-5} u32={u,-12} f32={fs}");
                            }
                            Console.WriteLine();
                        }
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
            if(shown.Count>=3 && shown.Values.All(v=>v>=2)) break;
        }
    }
}
