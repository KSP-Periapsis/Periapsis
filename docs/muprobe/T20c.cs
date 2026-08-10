static class T20c
{
    public static void Run(string[] files)
    {
        var known = new Dictionary<uint,int>(){ {14,3},{15,2},{16,2},{17,3},{18,4} };
        Console.WriteLine("vc     bones  bytesFrom20To19   /vc      (bytes-4)/vc   /bones");
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
            {
                int p=s;
                while(p<e)
                {
                    long end=Walk.ChunkEnd(b,p,e,out uint tag);
                    if(tag==9)
                    {
                        int q=p+4+8+24+4+1;
                        uint bones=BitConverter.ToUInt32(b,q); q+=4;
                        bool bad=false;
                        for(uint i=0;i<bones;i++) if(T2Parse.StrictStr(b,ref q,e)==null){bad=true;break;}
                        if(!bad && q+16<=e && BitConverter.ToUInt32(b,q)==13)
                        {
                            uint vc=BitConverter.ToUInt32(b,q+4);
                            long r=q+12;
                            while(r+4<=e)
                            {
                                uint t=BitConverter.ToUInt32(b,(int)r);
                                if(t==19||t==20) break;
                                if(known.TryGetValue(t,out int c)){ r+=4+(long)vc*c*4; continue; }
                                break;
                            }
                            if(r+4<=e && BitConverter.ToUInt32(b,(int)r)==20)
                            {
                                // scan forward for the first 19 that is followed by a plausible index count
                                long found=-1;
                                for(long o=r+4;o+8<=e;o+=4)
                                {
                                    if(BitConverter.ToUInt32(b,(int)o)!=19) continue;
                                    uint cnt=BitConverter.ToUInt32(b,(int)o+4);
                                    if(cnt>0&&cnt%3==0&&cnt<vc*6&&o+8+(long)cnt*4<=e){ found=o; break; }
                                }
                                if(found>0)
                                {
                                    long span=found-r;
                                    Console.WriteLine($"{vc,-6} {bones,-6} {span,-17} {(span/(double)vc):0.####}  {((span-4)/(double)vc):0.####}       {(span/(double)bones):0.##}");
                                }
                                else Console.WriteLine($"{vc,-6} {bones,-6} (no 19 found)");
                            }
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
