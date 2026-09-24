// BoxCollider (65) / SphereCollider (135) / CapsuleCollider (136) field layout, doc 14 SS7.21.
// Unity 2019.4.18f1, SerializedFile version 21. Derived from the bytes of the shipped .assets files only:
// no decompiled game code, no type-tree dump source. Prints distributions with denominators.
//
// Oracles:
//   1. size        -- every object of a class has one byteSize (the layout is fixed-width).
//   2. references  -- m_GameObject resolves in-file to classId 1; m_Material is null or resolves to 134.
//   3. value domain-- trigger/enabled bytes in {0,1}, pad bytes zero, box size non-negative, radius > 0,
//                     capsule direction in {0,1,2}.
//   4. semantics   -- every GameObject named PadFXReceiver (doc 14 SS8 table: a trigger volume) has +24 == 1.
static class ColliderMode
{
    public static void Run(string[] files)
    {
        var st = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void C(string k) => st[k] = st.GetValueOrDefault(k) + 1;
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPid = pf.Objects.ToDictionary(o => o.PathId);
            int Cls(long pid) => byPid.TryGetValue(pid, out var o) && o.TypeId >= 0 && o.TypeId < pf.Types.Count ? pf.Types[o.TypeId].ClassId : -1;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                int id = pf.Types[o.TypeId].ClassId;
                if (id != 65 && id != 135 && id != 136) continue;
                int s = (int)(pf.H.DataOffset + o.ByteOffset);
                C($"{id} byteSize={o.ByteSize}");
                if (o.ByteSize < 28) { C($"{id} SHORT"); continue; }
                int goF = BitConverter.ToInt32(b, s); long goP = BitConverter.ToInt64(b, s + 4);
                int mF = BitConverter.ToInt32(b, s + 12); long mP = BitConverter.ToInt64(b, s + 16);
                C($"{id} m_GameObject " + (goF == 0 ? $"local class={Cls(goP)}" : "external"));
                C($"{id} m_Material " + (mF == 0 && mP == 0 ? "null" : mF == 0 ? $"local class={Cls(mP)}" : "external"));
                C($"{id} +24={b[s + 24]}"); C($"{id} +25={b[s + 25]}"); C($"{id} pad={b[s + 26]},{b[s + 27]}");
                float F(int i) => BitConverter.ToSingle(b, s + 28 + 4 * i);
                if (id == 65)
                {
                    C($"65 size nonneg={F(0) >= 0 && F(1) >= 0 && F(2) >= 0}");
                    if (!(F(0) >= 0 && F(1) >= 0 && F(2) >= 0)) Console.WriteLine($"NEGSIZE {Path.GetFileName(f)} pid={o.PathId} size=({F(0)},{F(1)},{F(2)}) center=({F(3)},{F(4)},{F(5)})");
                    C($"65 center has negative={F(3) < 0 || F(4) < 0 || F(5) < 0}");
                }
                if (id == 135) { C($"135 radius>0={F(0) > 0}"); C($"135 center zero={F(1) == 0 && F(2) == 0 && F(3) == 0}"); }
                if (id == 136)
                {
                    C($"136 direction={BitConverter.ToInt32(b, s + 36)}");
                    C($"136 radius>0={F(0) > 0}"); C($"136 height>=2r={F(1) >= 2 * F(0)}");
                }
                if (goF == 0 && Cls(goP) == 1)
                {
                    var g = GameObjectParser.Parse(b, pf.H.DataOffset + byPid[goP].ByteOffset, pf.H.DataOffset + byPid[goP].ByteOffset + byPid[goP].ByteSize);
                    if (g.Error == null && g.Name == "PadFXReceiver") C($"PadFXReceiver {id} +24={b[s + 24]}");
                }
            }
        }
        foreach (var kv in st) Console.WriteLine($"{kv.Key}\t{kv.Value}");
    }
}
