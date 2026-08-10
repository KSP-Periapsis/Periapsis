static class Stop
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};
    public static void Run(string[] files)
    {
        var stopVal=new Dictionary<uint,int>();
        var afterTag=new Dictionary<string,int>();
        int shown=0;
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            int q=8;
            if(T2Parse.StrictStr(b,ref q,treeEnd)==null) continue;
            q+=40;
            uint prev=uint.MaxValue;
            Walk.LastVertexCount=0;
            while(q+4<=treeEnd)
            {
                uint tag=BitConverter.ToUInt32(b,q);
                if(!KnownTags.Contains(tag))
                { stopVal[tag]=stopVal.TryGetValue(tag,out var v)?v+1:1;
                  string k=$"after {prev}"; afterTag[k]=afterTag.TryGetValue(k,out var v2)?v2+1:1;
                  if(shown<3){shown++;
                    Console.WriteLine($"{Path.GetFileName(f)}: root stops at {q} (treeEnd {treeEnd}) value={tag} prevTag={prev}");
                    var sb=new System.Text.StringBuilder();
                    for(int o=Math.Max(8,q-16);o<Math.Min(q+32,treeEnd);o++){ if(o==q) sb.Append("|| "); sb.Append(b[o].ToString("X2")+" "); }
                    Console.WriteLine($"   {sb}");}
                  break; }
                if(tag==0){ // descend into child: skip its name+transform then continue at its chunks
                    int c=q+4; if(T2Parse.StrictStr(b,ref c,treeEnd)==null) break; c+=40; prev=0; q=c; continue; }
                long end=Walk.ChunkEnd(b,q,treeEnd,out _);
                if(end<0||end>treeEnd){ stopVal[999999]=stopVal.TryGetValue(999999,out var v3)?v3+1:1; break; }
                prev=tag; q=(int)end;
            }
        }
        Console.WriteLine("\nvalues that stop the walk (999999 = chunk parse failed):");
        foreach(var kv in stopVal.OrderByDescending(x=>x.Value).Take(12)) Console.WriteLine($"   {kv.Key,10} x{kv.Value}");
        Console.WriteLine("\ntag consumed immediately before the stop:");
        foreach(var kv in afterTag.OrderByDescending(x=>x.Value).Take(10)) Console.WriteLine($"   {kv.Key,-16} x{kv.Value}");
    }
}
