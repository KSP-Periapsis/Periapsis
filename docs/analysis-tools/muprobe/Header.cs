// A single, tolerant object-header test used everywhere an object might start: the normal
// 10-float (40-byte) transform, or the variant carrying one extra trailing float before
// tag 24 (seen on some object records, not just roots -- exact meaning still unknown).
static class Header
{
    public static bool Try(byte[] b, int p, int limit, out int afterTag24)
    {
        afterTag24 = -1;
        int q = p;
        if (T2Parse.StrictStr(b, ref q, limit) == null) return false;   // name (may be empty)
        if (q + 40 > limit) return false;
        for (int i = 0; i < 10; i++)
        {
            float f = BitConverter.ToSingle(b, q + i * 4);
            if (float.IsNaN(f) || float.IsInfinity(f)) return false;
            if (i >= 3 && i <= 6 && Math.Abs(f) > 1.01f) return false;   // quaternion components
        }
        foreach (int extra in new[] { 0, 4 })
        {
            int cand = q + 40 + extra;
            if (cand + 4 > limit) continue;
            if (BitConverter.ToUInt32(b, cand) != 24) continue;
            var r = new R(b, cand + 4);
            var tag = r.Str();
            if (tag == null) continue;
            if (!r.Can(4)) continue;
            uint layer = r.U32();
            if (layer > 31) continue;
            afterTag24 = r.P;
            return true;
        }
        return false;
    }

    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    // Like Try, but only reports where the object's own chunk list should start reading
    // from (right after the transform, tolerating the extra float) -- does not require
    // tag 24 to immediately follow. Some objects (seen so far only in format version 0)
    // have no tag 24 at all, going straight from transform (+ optional extra float) into
    // their first real chunk or child -- so literal tag 24 can't always anchor which of
    // the two offsets (40 or 44 bytes) is correct. Score both by whether they land on
    // *anything* recognisable (tag 24 specifically, any other known chunk tag, or a
    // nested object header) and prefer whichever offset is recognisable; default to 40
    // only when neither is.
    public static bool TryLoose(byte[] b, int p, int limit, out int afterTransform)
    {
        afterTransform = -1;
        int q = p;
        if (T2Parse.StrictStr(b, ref q, limit) == null) return false;
        if (q + 40 > limit) return false;
        for (int i = 0; i < 10; i++)
        {
            float f = BitConverter.ToSingle(b, q + i * 4);
            if (float.IsNaN(f) || float.IsInfinity(f)) return false;
            if (i >= 3 && i <= 6 && Math.Abs(f) > 1.01f) return false;
        }
        int cand40 = q + 40, cand44 = q + 44;
        int Score(int cand)
        {
            if (cand + 4 > limit) return -1;
            uint tag = BitConverter.ToUInt32(b, cand);
            if (tag == 24) return 2;
            if (KnownTags.Contains(tag)) return 1;
            if (Try(b, cand, limit, out _)) return 1;   // a naked nested header right here
            return 0;
        }
        int s40 = Score(cand40), s44 = Score(cand44);
        afterTransform = s44 > s40 ? cand44 : cand40;
        return true;
    }
}
