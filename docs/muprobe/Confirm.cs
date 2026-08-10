// Confirm array 17 = normals and 18 = tangents, using the now-correct offsets.
static class Confirm
{
    static readonly Dictionary<uint,int> Comps = new(){ {14,3},{15,2},{16,2},{17,3},{18,4} };
    struct V3 { public double X,Y,Z; }
    static V3 Cr(V3 a,V3 b)=>new V3{X=a.Y*b.Z-a.Z*b.Y,Y=a.Z*b.X-a.X*b.Z,Z=a.X*b.Y-a.Y*b.X};
    static double Dt(V3 a,V3 b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    static V3 Sb(V3 a,V3 b)=>new V3{X=a.X-b.X,Y=a.Y-b.Y,Z=a.Z-b.Z};
    static V3 Nm(V3 a){double l=Math.Sqrt(Dt(a,a));return l<1e-12?new V3():new V3{X=a.X/l,Y=a.Y/l,Z=a.Z/l};}

    public static void Run(string[] files)
    {
        var h17=new int[11]; var h18=new int[11];
        long n17=0,n18=0; double s17=0,s18=0;
        int w1=0,wOther=0; long len17unit=0,len18unit=0,c17=0,c18=0;
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
            {
                if (BitConverter.ToUInt32(b,s)!=7||s+20>e) continue;
                if (BitConverter.ToUInt32(b,s+4)!=13) continue;
                uint vc=BitConverter.ToUInt32(b,s+8), sub=BitConverter.ToUInt32(b,s+12);
                if (vc<3||vc>400000||sub<1||sub>16) continue;
                long p=s+16; var off=new Dictionary<uint,long>(); bool bad=false;
                while(true){
                    if(p+4>e){bad=true;break;}
                    uint t=BitConverter.ToUInt32(b,(int)p);
                    if(t==19){p+=4;break;}
                    if(!Comps.TryGetValue(t,out int c)){bad=true;break;}
                    off[t]=p+4; p+=4+(long)vc*c*4;
                }
                if(bad||!off.ContainsKey(14)||!off.ContainsKey(17)) continue;
                var r=new R(b,(int)p); var tris=new List<(uint,uint,uint)>();
                for(uint i=0;i<sub&&!bad;i++){
                    if(!r.Can(4)){bad=true;break;}
                    uint cnt=r.U32();
                    if(cnt==0||cnt%3!=0||!r.Can((int)cnt*4)){bad=true;break;}
                    for(uint k=0;k<cnt;k+=3){uint a=r.U32(),b2=r.U32(),c2=r.U32();
                        if(a>=vc||b2>=vc||c2>=vc){bad=true;break;} tris.Add((a,b2,c2));}
                }
                if(bad||tris.Count==0) continue;
                long po=off[14];
                V3 P(uint i)=>new V3{X=BitConverter.ToSingle(b,(int)(po+i*12)),Y=BitConverter.ToSingle(b,(int)(po+i*12+4)),Z=BitConverter.ToSingle(b,(int)(po+i*12+8))};
                var acc=new V3[vc];
                foreach(var t in tris){var fn=Cr(Sb(P(t.Item2),P(t.Item1)),Sb(P(t.Item3),P(t.Item1)));
                    foreach(var i in new[]{t.Item1,t.Item2,t.Item3}){acc[i].X+=fn.X;acc[i].Y+=fn.Y;acc[i].Z+=fn.Z;}}
                long o17=off[17]; long o18=off.TryGetValue(18,out var v18)?v18:-1;
                int taken=0;
                for(uint i=0;i<vc&&taken<48;i++){
                    if(Math.Sqrt(Dt(acc[i],acc[i]))<1e-12) continue;
                    var fnn=Nm(acc[i]);
                    var a17=new V3{X=BitConverter.ToSingle(b,(int)(o17+i*12)),Y=BitConverter.ToSingle(b,(int)(o17+i*12+4)),Z=BitConverter.ToSingle(b,(int)(o17+i*12+8))};
                    double l17=Math.Sqrt(Dt(a17,a17)); if(l17<1e-6) continue;
                    if(Math.Abs(l17-1.0)<0.02) len17unit++; c17++;
                    double d=Math.Abs(Dt(Nm(a17),fnn)); if(d>1)d=1;
                    h17[(int)(d*10)]++; s17+=d; n17++; taken++;
                    if(o18>=0){
                        var a18=new V3{X=BitConverter.ToSingle(b,(int)(o18+i*16)),Y=BitConverter.ToSingle(b,(int)(o18+i*16+4)),Z=BitConverter.ToSingle(b,(int)(o18+i*16+8))};
                        float w=BitConverter.ToSingle(b,(int)(o18+i*16+12));
                        double l18=Math.Sqrt(Dt(a18,a18));
                        if(l18>1e-6){ if(Math.Abs(l18-1.0)<0.02) len18unit++; c18++;
                            double d2=Math.Abs(Dt(Nm(a18),fnn)); if(d2>1)d2=1; h18[(int)(d2*10)]++; s18+=d2; n18++; }
                        if(Math.Abs(Math.Abs(w)-1f)<0.02f) w1++; else wOther++;
                    }
                }
            }
        }
        Console.WriteLine($"ARRAY 17  samples={n17}  mean|dot(faceNormal)|={(n17>0?s17/n17:0):0.####}  unit-length={(c17>0?len17unit*100.0/c17:0):0.#}%");
        Console.Write("   histogram: "); for(int i=0;i<11;i++) Console.Write($"{h17[i]} "); Console.WriteLine();
        Console.WriteLine($"ARRAY 18  samples={n18}  mean|dot(faceNormal)|={(n18>0?s18/n18:0):0.####}  unit-length={(c18>0?len18unit*100.0/c18:0):0.#}%");
        Console.Write("   histogram: "); for(int i=0;i<11;i++) Console.Write($"{h18[i]} "); Console.WriteLine();
        Console.WriteLine($"ARRAY 18 fourth component: |w|==1 -> {w1}   other -> {wOther}");
    }
}
