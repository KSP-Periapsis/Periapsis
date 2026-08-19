// One-shot: dump Transform.m_LocalScale / m_LocalPosition for every GameObject at
// m_Layer == 10 (scaled-space bodies, 14 §7.12) and m_Layer == 15 (PQS / local space).
// Used by plan 013 Block 0 / 14 §8 item 18. No game logic — prints raw floats.
static class ScaledSpaceScale
{
    public static void Run(string[] files)
    {
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);

            var transforms = new Dictionary<long, TransformInfo>();
            var goOfTransform = new Dictionary<long, long>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 4) continue;
                long ts = pf.H.DataOffset + o.ByteOffset;
                var t = TransformParser.Parse(b, ts, ts + o.ByteSize);
                if (t.Error != null) continue;
                transforms[o.PathId] = t;
                if (t.GameObject.FileId == 0) goOfTransform[o.PathId] = t.GameObject.PathId;
            }

            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                long gs = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, gs, gs + o.ByteSize);
                if (g.Error != null) continue;
                if (g.Layer != 10 && g.Layer != 15) continue;

                TransformInfo? tr = null;
                foreach (var c in g.Components)
                {
                    if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co)) continue;
                    if (co.TypeId < 0 || co.TypeId >= pf.Types.Count) continue;
                    if (pf.Types[co.TypeId].ClassId != 4) continue;
                    if (transforms.TryGetValue(c.PathId, out var found)) { tr = found; break; }
                }
                if (tr == null)
                {
                    Console.WriteLine($"{Path.GetFileName(f)}\tlayer={g.Layer}\t\"{g.Name}\"\tNO_TRANSFORM");
                    continue;
                }

                float? colliderR = null;
                foreach (var c in g.Components)
                {
                    if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co)) continue;
                    if (co.TypeId < 0 || co.TypeId >= pf.Types.Count) continue;
                    if (pf.Types[co.TypeId].ClassId != 135) continue;
                    long cs = pf.H.DataOffset + co.ByteOffset;
                    if (co.ByteSize < 32) continue;
                    colliderR = BitConverter.ToSingle(b, (int)cs + 28);
                    break;
                }

                var sx = tr.Scale[0]; var sy = tr.Scale[1]; var sz = tr.Scale[2];
                var px = tr.Pos[0]; var py = tr.Pos[1]; var pz = tr.Pos[2];
                var scaleMag = Math.Sqrt((double)sx * sx + (double)sy * sy + (double)sz * sz);
                var posMag = Math.Sqrt((double)px * px + (double)py * py + (double)pz * pz);
                var world = ComposeWorld(tr, transforms);
                var col = colliderR.HasValue ? colliderR.Value.ToString("G9") : "none";
                Console.WriteLine(
                    $"{Path.GetFileName(f)}\tlayer={g.Layer}\t\"{g.Name}\"\t" +
                    $"scale=({sx:G9},{sy:G9},{sz:G9})\tcolliderR={col}\t" +
                    $"pos=({px:G9},{py:G9},{pz:G9})\tposMag={posMag:G9}\t" +
                    $"worldMag={world.mag:G9}");
            }
        }
    }

    static (double x, double y, double z, double mag) ComposeWorld(
        TransformInfo leaf, Dictionary<long, TransformInfo> transforms)
    {
        // Walk father chain. Positions are local; for this dump we only accumulate
        // translation (ignore rotation) so worldMag is a lower-bound / same-as-local
        // when parents sit at the origin. Full TRS is recorded as local anyway.
        double x = leaf.Pos[0], y = leaf.Pos[1], z = leaf.Pos[2];
        var cur = leaf;
        int guard = 0;
        while (cur.Father.FileId == 0 && cur.Father.PathId != 0 &&
               transforms.TryGetValue(cur.Father.PathId, out var parent) && guard++ < 32)
        {
            x += parent.Pos[0];
            y += parent.Pos[1];
            z += parent.Pos[2];
            cur = parent;
        }
        var mag = Math.Sqrt(x * x + y * y + z * z);
        return (x, y, z, mag);
    }
}
