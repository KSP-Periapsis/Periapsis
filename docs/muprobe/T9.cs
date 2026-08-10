static class T9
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
                    if(tag==9)
                    {
                        if(shown<2)
                        {
                            shown++;
                            Console.WriteLine($"--- {Path.GetFileName(f)}  spanEnd=+{e-p} ---");
                            var sb=new System.Text.StringBuilder();
                            for(int o=p+4;o<Math.Min(p+120,e);o++){byte v=b[o];
                                sb.Append(v>=0x20&&v<0x7F?$"{v:X2}({(char)v})":$"{v:X2}   ");sb.Append(' ');
                                if((o-p-3)%12==0) sb.Append("\n        ");}
                            Console.WriteLine($"   bytes from +4:\n        {sb}");
                        }
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
            if(shown>=2) break;
        }
    }
}
