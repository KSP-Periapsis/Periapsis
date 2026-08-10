// Raw payload dump for chunks whose bounding size is small and stable.
static class Dump
{
    public static void Run(string[] files)
    {
        var want = new HashSet<uint>{1,23,26,27,28,29,30};
        var samples = new Dictionary<string,List<string>>();
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
            {
                int p=s;
                bool childTail=(e-4>=s)&&BitConverter.ToUInt32(b,e-4)==0;
                int limit=childTail?e-4:e;
                while(p<limit)
                {
                    long end=Sizes.ChunkEnd(b,p,e,out uint tag,out bool known);
                    if(!known||end<0||end>limit)
                    {
                        long span=limit-p;
                        if(want.Contains(tag)&&span<=64)
                        {
                            string key=$"{tag}:{span}";
                            if(!samples.TryGetValue(key,out var l)) samples[key]=l=new();
                            if(l.Count<2)
                            {
                                var sb=new System.Text.StringBuilder();
                                for(long o=p+4;o<p+span;o++){ byte v=b[o];
                                    sb.Append(v>=0x20&&v<0x7F ? $"{v:X2}({(char)v})" : $"{v:X2}   ");
                                    sb.Append(' ');}
                                l.Add(sb.ToString().Trim());
                            }
                        }
                        break;
                    }
                    p=(int)end;
                }
            }
        }
        foreach (var kv in samples.OrderBy(x=>uint.Parse(x.Key.Split(':')[0])).ThenBy(x=>long.Parse(x.Key.Split(':')[1])))
        {
            Console.WriteLine($"--- tag {kv.Key.Split(':')[0]}  boundingSize {kv.Key.Split(':')[1]} ---");
            foreach(var l in kv.Value) Console.WriteLine($"    {l}");
        }
    }
}
