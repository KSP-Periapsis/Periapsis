static class T2Tail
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
                    if(tag==2)
                    {
                        long got=T2Parse.Parse(b,p,e,0,0);
                        if(got>0 && shown<6)
                        {
                            shown++;
                            long g=e-got;
                            var sb=new System.Text.StringBuilder();
                            for(long o=got;o<e;o++){byte v=b[o];
                                sb.Append(v>=0x20&&v<0x7F ? $"{v:X2}({(char)v})" : $"{v:X2}   "); sb.Append(' ');}
                            Console.WriteLine($"{Path.GetFileName(f),-22} clips={BitConverter.ToUInt32(b,p+4)} gap={g}");
                            Console.WriteLine($"   {sb}");
                        }
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
            if(shown>=6) break;
        }
    }
}
