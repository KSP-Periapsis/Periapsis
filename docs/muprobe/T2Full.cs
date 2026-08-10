// Full token dump of one small tag-2 chunk, to work out the clip/curve/keyframe layout.
static class T2Full
{
    public static void Run(string[] files)
    {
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
                        int q=e; while(q-4>=p){uint t=BitConverter.ToUInt32(b,q-4); if(t==0||t==1||t==22) q-=4; else break;}
                        long size=q-p;
                        if(size>200 && size<340)
                        {
                            Console.WriteLine($"file={Path.GetFileName(f)}  chunkSize(upper bound)={size}  spanEnd={e}");
                            var r=new R(b,p+4);
                            int n=0;
                            while(r.P<q && n<90)
                            {
                                int at=r.P;
                                var st=r.PeekStr();
                                if(st!=null&&st.Length>=2){ r.Str(); Console.WriteLine($"  +{at-p,-4} STR  \"{st}\""); n++; continue; }
                                if(!r.Can(4)) break;
                                uint u=r.U32(); float fl=BitConverter.ToSingle(b,at);
                                string fs=(Math.Abs(fl)>1e-7&&Math.Abs(fl)<1e9)?fl.ToString("0.####"):"";
                                Console.WriteLine($"  +{at-p,-4} u32={u,-12} {(fs==""?"":"f="+fs)}");
                                n++;
                            }
                            Console.WriteLine($"  --- ends at +{q-p}, then markers to +{e-p} ---");
                            return;
                        }
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
        }
    }
}
