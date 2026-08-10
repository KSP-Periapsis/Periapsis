// Where does the tag-2 parse diverge? Dump a failing chunk's token stream around the divergence.
static class T2Diag
{
    public static void Run(string[] files)
    {
        int dumped=0;
        var keyCountDist=new Dictionary<uint,int>();
        var midDist=new Dictionary<string,int>();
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
                        // walk manually, collecting the three u32 between property name and keyCount
                        var r=new R(b,p+4);
                        if(!r.Can(4)) break;
                        uint clips=r.U32();
                        bool broke=false;
                        for(uint c=0;c<clips&&!broke;c++)
                        {
                            if(r.Str()==null){broke=true;break;}
                            if(!r.Can(32)){broke=true;break;}
                            for(int i=0;i<7;i++) r.U32();
                            uint curves=r.U32();
                            if(curves>4096){broke=true;break;}
                            for(uint k=0;k<curves&&!broke;k++)
                            {
                                if(r.Str()==null){broke=true;break;}
                                if(r.Str()==null){broke=true;break;}
                                if(!r.Can(16)){broke=true;break;}
                                uint a=r.U32(),b2=r.U32(),c2=r.U32(); uint keys=r.U32();
                                string mk=$"{a},{b2},{c2}";
                                midDist[mk]=midDist.TryGetValue(mk,out var q)?q+1:1;
                                keyCountDist[keys]=keyCountDist.TryGetValue(keys,out var q2)?q2+1:1;
                                if(keys==0||keys>100000){broke=true;break;}
                                long need=(long)keys*20;
                                if(r.P+need>e){broke=true;break;}
                                r.P+=(int)need;
                            }
                        }
                        if(broke && dumped<2)
                        {
                            dumped++;
                            Console.WriteLine($"--- diverged: {Path.GetFileName(f)} at +{r.P-p} (span {e-p}) ---");
                            var rr=new R(b,Math.Max(p+4,r.P-40));
                            for(int n=0;n<22&&rr.P<e;n++)
                            {
                                int at=rr.P; var st=rr.PeekStr();
                                if(st!=null&&st.Length>=2){rr.Str();Console.WriteLine($"   +{at-p,-5} STR \"{st}\"");continue;}
                                if(!rr.Can(4))break;
                                uint u=rr.U32(); float fl=BitConverter.ToSingle(b,at);
                                Console.WriteLine($"   +{at-p,-5} u32={u,-12} {(Math.Abs(fl)>1e-7&&Math.Abs(fl)<1e9?"f="+fl.ToString("0.####"):"")}");
                            }
                        }
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
        }
        Console.WriteLine("\nthe three u32 between property name and keyCount:");
        foreach(var kv in midDist.OrderByDescending(x=>x.Value).Take(10)) Console.WriteLine($"   ({kv.Key})  x{kv.Value}");
        Console.WriteLine("\nkeyCount values:");
        foreach(var kv in keyCountDist.OrderByDescending(x=>x.Value).Take(12)) Console.WriteLine($"   {kv.Key,8} x{kv.Value}");
    }
}
