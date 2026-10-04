static class T32
{
    public static void Run(string[] files)
    {
        var best=(size:long.MaxValue,file:"",p:0,e:0,vc:0u,tri:0u);
        var rows=new List<(long size,uint vc,uint tri)>();
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
            {
                int p=s; uint lastVc=0, lastTri=0;
                while(p<e)
                {
                    long end=Walk.ChunkEnd(b,p,e,out uint tag);
                    if(tag==7 && end>0){ lastVc=BitConverter.ToUInt32(b,p+8);
                        // triangle count: first submesh index count sits just before chunk end region; approximate via size
                    }
                    if(tag==32)
                    {
                        int q=e; while(q-4>=p){uint t=BitConverter.ToUInt32(b,q-4); if(t==0||t==1||t==22) q-=4; else break;}
                        long size=q-p;
                        rows.Add((size,lastVc,lastTri));
                        if(size<best.size && size>100) best=(size,f,p,e,lastVc,lastTri);
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
        }
        Console.WriteLine($"tag 32: {rows.Count} instances");
        Console.WriteLine("size vs preceding mesh vertexCount:");
        foreach(var r in rows.OrderBy(x=>x.size).Take(12))
            Console.WriteLine($"   size={r.size,-8} meshVerts={r.vc,-8} size/verts={(r.vc>0? (r.size/(double)r.vc).ToString("0.###"):"-")}");
        Console.WriteLine($"\nsmallest: {Path.GetFileName(best.file)} size={best.size} meshVerts={best.vc}");
        var bb=File.ReadAllBytes(best.file);
        Console.WriteLine("u32 stream (run-length compressed):");
        long prev=-1; int run=0; var outp=new List<string>();
        for(int o=best.p+4;o+4<=best.p+best.size;o+=4)
        {
            uint u=BitConverter.ToUInt32(bb,o);
            if(u==prev) run++;
            else { if(run>0) outp.Add(run>1?$"{Fmt(prev)}x{run}":Fmt(prev)); prev=u; run=1; }
        }
        if(run>0) outp.Add(run>1?$"{Fmt(prev)}x{run}":Fmt(prev));
        Console.WriteLine("   "+string.Join(" ", outp.Take(60)));
        Console.WriteLine($"   ({outp.Count} distinct runs total)");
    }
    static string Fmt(long u){ if(u==4294967295) return "-1"; if(u==0) return "0";
        float f=BitConverter.ToSingle(BitConverter.GetBytes((uint)u),0);
        return (Math.Abs(f)>1e-6&&Math.Abs(f)<1e7)? f.ToString("0.###") : u.ToString(); }
}
