static class T2Diag2
{
    public static void Run(string[] files)
    {
        int total=0, structFail=0, landedWrong=0, exact=0;
        var gap=new Dictionary<long,int>();
        var clipCounts=new Dictionary<uint,int>();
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
                        total++;
                        uint cc=BitConverter.ToUInt32(b,p+4);
                        clipCounts[cc]=clipCounts.TryGetValue(cc,out var q)?q+1:1;
                        long got=T2Parse.Parse(b,p,e,0,0);
                        if(got<0) structFail++;
                        else
                        {
                            long g=e-got;
                            gap[g]=gap.TryGetValue(g,out var q2)?q2+1:1;
                            bool ok=g%4==0;
                            for(long o=got;ok&&o+4<=e;o+=4){uint t=BitConverter.ToUInt32(b,(int)o); if(t!=0&&t!=1&&t!=22) ok=false;}
                            if(ok) exact++; else landedWrong++;
                        }
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
        }
        Console.WriteLine($"tag-2 chunks: {total}");
        Console.WriteLine($"  structural failure (-1) : {structFail}");
        Console.WriteLine($"  parsed, landed wrong    : {landedWrong}");
        Console.WriteLine($"  parsed, marker-clean    : {exact}");
        Console.WriteLine("\nclip counts:");
        foreach(var kv in clipCounts.OrderByDescending(x=>x.Value)) Console.WriteLine($"   {kv.Key} x{kv.Value}");
        Console.WriteLine("\ngap (spanEnd - parseEnd) for parses that completed:");
        foreach(var kv in gap.OrderByDescending(x=>x.Value).Take(14)) Console.WriteLine($"   {kv.Key,7} x{kv.Value}");
    }
}
