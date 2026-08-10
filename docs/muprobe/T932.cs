// Tags 9 and 32: hunt for internal structure. Both have large payloads.
static class T932
{
    public static void Run(string[] files)
    {
        foreach (uint target in new uint[]{9,32})
        {
            Console.WriteLine($"================ TAG {target} ================");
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
                        if(tag==target)
                        {
                            if(shown<2)
                            {
                                shown++;
                                Console.WriteLine($"--- {Path.GetFileName(f)}  bytesToSpanEnd={e-p} ---");
                                // strings present in the first 400 bytes
                                var strs=new List<string>();
                                for(int o=p+4;o<Math.Min(p+400,e);o++)
                                {
                                    var rr=new R(b,o); var st=rr.PeekStr();
                                    if(st!=null&&st.Length>=4){ strs.Add($"+{o-p}:\"{st}\""); o+=st.Length; }
                                }
                                Console.WriteLine("  strings: "+(strs.Count>0?string.Join("  ",strs.Take(10)):"(none in first 400B)"));
                                // small ints that could be sub-tags, at 4-byte offsets
                                var small=new List<string>();
                                for(int o=p+4;o+4<=Math.Min(p+200,e);o+=4){ uint u=BitConverter.ToUInt32(b,o); if(u<=64) small.Add($"+{o-p}:{u}"); }
                                Console.WriteLine("  small u32s: "+string.Join(" ",small.Take(20)));
                                // does the payload end with a recognisable landmark?
                                Console.WriteLine($"  last 3 u32 before span end: {BitConverter.ToUInt32(b,e-12)} {BitConverter.ToUInt32(b,e-8)} {BitConverter.ToUInt32(b,e-4)}");
                            }
                            break;
                        }
                        if(end<0||end>e) break;
                        p=(int)end;
                    }
                    if(shown>=2) break;
                }
                if(shown>=2) break;
            }
            Console.WriteLine();
        }
    }
}
