// Search the sub-array component counts. The success condition is strong:
// index arrays must follow, all indices < vertexCount, and consumption must land
// exactly on the span boundary.
static class Solve2
{
    public static void Run(string[] files)
    {
        Console.WriteLine("c15 c16 c17  extraTagsAllowed  exactFit / candidates   chainsSeen\n");
        foreach (int c17 in new[]{3,4})
        foreach (int c15 in new[]{2})
        foreach (bool allowExtra in new[]{false,true})
        {
            int exact=0, cand=0;
            var chains = new Dictionary<string,int>();
            foreach (var f in files)
            {
                var b = File.ReadAllBytes(f);
                int treeEnd = Anchor.ObjectTreeEnd(b);
                foreach (var (s,e) in MeshProbe.EnumSpans(b, treeEnd))
                {
                    if (BitConverter.ToUInt32(b,s)!=7 || s+20>e) continue;
                    if (BitConverter.ToUInt32(b,s+4)!=13 || BitConverter.ToUInt32(b,s+16)!=14) continue;
                    uint vc = BitConverter.ToUInt32(b,s+8);
                    uint sub = BitConverter.ToUInt32(b,s+12);
                    if (vc<3||vc>300000||sub==0||sub>8) continue;
                    cand++;
                    long p = s+20 + (long)vc*12;      // 14 positions
                    var seq = new List<string>{"14"};
                    if (p+4>e) continue;
                    if (BitConverter.ToUInt32(b,(int)p)!=15) continue;
                    p += 4 + (long)vc*c15*4; seq.Add("15");
                    if (p+4<=e && BitConverter.ToUInt32(b,(int)p)==16) { p += 4 + (long)vc*2*4; seq.Add("16"); }
                    if (p+4>e) continue;
                    if (BitConverter.ToUInt32(b,(int)p)!=17) continue;
                    p += 4 + (long)vc*c17*4; seq.Add("17");
                    if (allowExtra)
                    {
                        // accept further sub-arrays with small tags, guessing comps by fit
                        for (int guard=0; guard<4 && p+4<=e; guard++)
                        {
                            uint t = BitConverter.ToUInt32(b,(int)p);
                            if (t>40) break;
                            int found=-1;
                            foreach (int cc in new[]{1,2,3,4})
                            {
                                long q = p + 4 + (long)vc*cc*4;
                                if (q+4>e) continue;
                                uint nxt = BitConverter.ToUInt32(b,(int)q);
                                if (nxt!=0 && nxt%3==0 && nxt<=600000) { found=cc; break; }
                            }
                            if (found<0) break;
                            p += 4 + (long)vc*found*4; seq.Add($"{t}:{found}");
                        }
                    }
                    if (p+4>e) continue;
                    var r = new R(b,(int)p);
                    bool ok=true;
                    for (uint i=0;i<sub && ok;i++)
                    {
                        if (!r.Can(4)) { ok=false; break; }
                        uint cnt = r.U32();
                        if (cnt==0||cnt%3!=0||cnt>600000||!r.Can((int)cnt*4)) { ok=false; break; }
                        for (uint k=0;k<cnt;k++) if (r.U32()>=vc) { ok=false; break; }
                    }
                    if (!ok) continue;
                    if (r.P==e) { exact++; var key=string.Join(",",seq); chains[key]=chains.TryGetValue(key,out var q2)?q2+1:1; }
                }
            }
            var top = chains.OrderByDescending(x=>x.Value).Take(3).Select(x=>$"[{x.Key}]x{x.Value}");
            Console.WriteLine($"{c15,3} {2,3} {c17,3}  {allowExtra,-16}  {exact,6} / {cand,-8}  {string.Join("  ", top)}");
        }
    }
}
