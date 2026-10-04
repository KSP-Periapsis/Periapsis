// Why does the mesh parse fail? Count failures per stage.
static class Diag
{
    public static void Run(string[] files)
    {
        int total=0, noHdr=0, no15=0, no17=0, idxBadCount=0, idxOutOfRange=0, notAtEnd=0, good=0;
        var leftoverDist = new Dictionary<int,int>();
        var subDist = new Dictionary<uint,int>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b, treeEnd))
            {
                if (BitConverter.ToUInt32(b,s)!=7 || s+20>e) continue;
                total++;
                if (BitConverter.ToUInt32(b,s+4)!=13 || BitConverter.ToUInt32(b,s+16)!=14) { noHdr++; continue; }
                uint vc = BitConverter.ToUInt32(b,s+8);
                uint sub = BitConverter.ToUInt32(b,s+12);
                subDist[sub] = subDist.TryGetValue(sub, out var sc)?sc+1:1;
                if (vc<3||vc>300000||sub==0||sub>8) { noHdr++; continue; }
                long p = s+20 + (long)vc*12;
                if (p+4>e || BitConverter.ToUInt32(b,(int)p)!=15) { no15++; continue; }
                p += 4 + (long)vc*8;
                if (p+4<=e && BitConverter.ToUInt32(b,(int)p)==16) p += 4 + (long)vc*8;
                if (p+4>e || BitConverter.ToUInt32(b,(int)p)!=17) { no17++; continue; }
                p += 4 + (long)vc*16;
                if (p+4>e) { idxBadCount++; continue; }
                var r = new R(b,(int)p);
                bool bad=false, oor=false;
                for (uint i=0;i<sub;i++)
                {
                    if (!r.Can(4)) { bad=true; break; }
                    uint cnt = r.U32();
                    if (cnt==0||cnt%3!=0||cnt>600000||!r.Can((int)cnt*4)) { bad=true; break; }
                    for (uint k=0;k<cnt;k++) if (r.U32()>=vc) { oor=true; break; }
                    if (oor) break;
                }
                if (bad) { idxBadCount++; continue; }
                if (oor) { idxOutOfRange++; continue; }
                int left = e - r.P;
                leftoverDist[left] = leftoverDist.TryGetValue(left, out var lc)?lc+1:1;
                if (left!=0) { notAtEnd++; continue; }
                good++;
            }
        }
        Console.WriteLine($"tag-7 chunks           : {total}");
        Console.WriteLine($"  bad header           : {noHdr}");
        Console.WriteLine($"  no sub-tag 15        : {no15}");
        Console.WriteLine($"  no sub-tag 17        : {no17}");
        Console.WriteLine($"  index count invalid  : {idxBadCount}");
        Console.WriteLine($"  index out of range   : {idxOutOfRange}");
        Console.WriteLine($"  parsed, leftover != 0: {notAtEnd}");
        Console.WriteLine($"  parsed exactly       : {good}");
        Console.WriteLine("\nsubmeshCount distribution:");
        foreach (var kv in subDist.OrderByDescending(x=>x.Value).Take(8)) Console.WriteLine($"   sub={kv.Key,3} x{kv.Value}");
        Console.WriteLine("\nleftover bytes after successful index parse (top 12):");
        foreach (var kv in leftoverDist.OrderByDescending(x=>x.Value).Take(12)) Console.WriteLine($"   {kv.Key,7} bytes x{kv.Value}");
    }
}
