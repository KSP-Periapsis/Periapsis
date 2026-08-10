static class T9Dbg
{
    public static void Run(string[] files)
    {
        int shown=0;
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
            {
                int p=s;
                while(p<e)
                {
                    long end=Walk.ChunkEnd(b,p,e,out uint tag);
                    if(tag==9 && shown<3)
                    {
                        shown++;
                        int q=p+4+8+24+4+1;
                        uint bones=BitConverter.ToUInt32(b,q);
                        Console.WriteLine($"{Path.GetFileName(f)}: chunk@{p} spanEnd={e} boneCountAt=+{q-p} bones={bones}");
                        int r=q+4;
                        for(uint i=0;i<bones && i<12;i++){
                            int before=r; var st=T2Parse.StrictStr(b,ref r,e);
                            Console.WriteLine($"   bone[{i}] at +{before-p}: {(st==null?"NULL":"\""+st+"\"")}");
                            if(st==null) break;
                        }
                        Console.WriteLine($"   after bones: +{r-p}, u32 there = {BitConverter.ToUInt32(b,r)}");
                        long mb=T9Parse.MeshBody(b,r,e,out uint vc);
                        Console.WriteLine($"   MeshBody -> {(mb<0?"FAIL":"+"+(mb-p))}  vc={vc}");
                        if(mb<0){
                            Console.WriteLine($"      13? {BitConverter.ToUInt32(b,r)}  vc? {BitConverter.ToUInt32(b,r+4)}  sub? {BitConverter.ToUInt32(b,r+8)}  next? {BitConverter.ToUInt32(b,r+12)}");
                        }
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
            if(shown>=3) break;
        }
    }
}
