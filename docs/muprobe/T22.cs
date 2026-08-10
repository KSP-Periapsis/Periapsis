// Decode tag 22 (renderer). Its exact extent is known where a child follows: size = spanEnd-4-meshEnd.
static class T22
{
    public static void Run(string[] files)
    {
        var samples = new Dictionary<int,List<string>>();
        var byteAt = new Dictionary<int,Dictionary<byte,int>>();
        int n=0;
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            var spans=MeshProbe.EnumSpans(b,treeEnd).ToList();
            for(int i=0;i<spans.Count-1;i++)
            {
                var (s,e)=spans[i];
                long me=Next.MeshEnd(b,s,e);
                if(me<0||me+4>e) continue;
                if(BitConverter.ToUInt32(b,(int)me)!=22) continue;
                if(BitConverter.ToUInt32(b,e-4)!=0) continue;   // tag 0 introduces next child
                int size=(int)(e-4-me);
                if(size<8||size>64) continue;
                n++;
                // record raw bytes of the chunk (after the tag)
                if(!samples.TryGetValue(size,out var l)) samples[size]=l=new();
                if(l.Count<3)
                {
                    var sb=new System.Text.StringBuilder();
                    for(long o=me+4;o<me+size;o++) sb.Append(b[o].ToString("X2")+" ");
                    l.Add(sb.ToString().Trim());
                }
                for(int k=0;k<size-4 && k<12;k++)
                {
                    if(!byteAt.TryGetValue(k,out var d)) byteAt[k]=d=new();
                    byte v=b[me+4+k]; d[v]=d.TryGetValue(v,out var q)?q+1:1;
                }
            }
        }
        Console.WriteLine($"tag-22 chunks with exact extent: {n}\n");
        Console.WriteLine("payload byte-position value distributions (offset from just after the tag):");
        foreach(var kv in byteAt.OrderBy(x=>x.Key))
        {
            var top=kv.Value.OrderByDescending(x=>x.Value).Take(4).Select(x=>$"0x{x.Key:X2}x{x.Value}");
            Console.WriteLine($"   +{kv.Key,2}: {string.Join("  ",top)}");
        }
        Console.WriteLine("\nraw payload samples by chunk size:");
        foreach(var kv in samples.OrderBy(x=>x.Key))
        {
            Console.WriteLine($"  size {kv.Key}:");
            foreach(var l in kv.Value) Console.WriteLine($"     {l}");
        }
    }
}
