// Instruments for doc 16 SS5/SS6: the second AnimationCurve immediately following atmosphereDepth in every
// atmosphere-bearing CelestialBody. doc 16 SS2/SS3 located and delimited that curve but only ever read its
// first two keyframes, for one body (the home body). This mode extends the identical walk -- a count at
// P+72+28N, then 28-byte Keyframes with the same 7-field layout doc 16 SS3.1 confirmed for the first
// (temperature) curve -- to dump the FULL keyframe set for every atmosphere-bearing body, so the meaning
// question (doc 16 SS6 Q1) and the "is a pressure curve stored at all" question (SS6 Q4) can be tested against
// the whole corpus rather than one body's first two samples.
//
// Reuses the same three-step walk PqsProbe.cs already established to go from a scriptId to a named owning
// GameObject (SerializedFileParser, GameObjectParser, MonoBehaviourBaseParser -- Objects.cs/GameObject.cs/
// MonoBehaviourBase.cs). The body-name -> offset-group rule (name rounds to 8 serialized bytes, i.e. 3-4
// characters => Group A, P=customDataStart+396; rounds to 12 bytes, 5-6 characters => Group B, P=+400) is doc
// 15 SS2/SS3's already corpus-validated [C] finding -- not re-derived here. To avoid turning that into an
// unexplained per-body magic number, this mode re-reads the internal-name string at customDataStart+0 itself
// (the same field doc 15 SS3 decoded) and buckets on its ACTUAL length, rather than hardcoding a
// body-name -> group table.
using System.Text;

static class AtmoCurve
{
    public const string CelestialBodyScriptId = "336B6C216939DF4710FA42DF36EECF85"; // doc 14 SS7.6 / doc 16 header

    internal class Body
    {
        public string File = "";
        public long PathId;
        public string Name = "";
        public byte[] B = Array.Empty<byte>();
        public long CustomStart;
        public int CustomLen;
    }

    struct Keyframe
    {
        public float Time, Value, InTangent, OutTangent, InWeight, OutWeight;
        public int WeightedMode;
    }

    static Keyframe ReadKeyframe(byte[] b, int abs) => new()
    {
        Time = BitConverter.ToSingle(b, abs),
        Value = BitConverter.ToSingle(b, abs + 4),
        InTangent = BitConverter.ToSingle(b, abs + 8),
        OutTangent = BitConverter.ToSingle(b, abs + 12),
        WeightedMode = BitConverter.ToInt32(b, abs + 16),
        InWeight = BitConverter.ToSingle(b, abs + 20),
        OutWeight = BitConverter.ToSingle(b, abs + 24),
    };

    // Every CelestialBody-scriptId instance corpus-wide, with the owning GameObject's name resolved the same
    // way GameObjectMode.ScriptIdOwners does it (the scriptId component sits directly on the body's own
    // GameObject, doc 14 SS7.6 -- no ancestry walk needed, unlike the PQS auxiliary scriptIds PqsProbe.cs
    // handles).
    internal static List<Body> LoadBodies(string[] files, string scriptIdHex)
    {
        var target = Convert.FromHexString(scriptIdHex);
        var result = new List<Body>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);

            var scriptInstances = pf.Objects.Where(o =>
                o.TypeId >= 0 && o.TypeId < pf.Types.Count &&
                pf.Types[o.TypeId].ClassId == 114 && pf.Types[o.TypeId].ScriptId != null &&
                pf.Types[o.TypeId].ScriptId!.AsSpan().SequenceEqual(target)).ToDictionary(o => o.PathId);
            if (scriptInstances.Count == 0) continue;

            var ownerOf = new Dictionary<long, string>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                long gs = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, gs, gs + o.ByteSize);
                if (g.Error != null) continue;
                foreach (var c in g.Components)
                    if (c.FileId == 0 && scriptInstances.ContainsKey(c.PathId)) ownerOf[c.PathId] = g.Name;
            }

            foreach (var (pathId, o) in scriptInstances)
            {
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                var mb = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
                if (mb.Error != null) continue;
                result.Add(new Body
                {
                    File = Path.GetFileName(f), PathId = pathId,
                    Name = ownerOf.TryGetValue(pathId, out var n) ? n : $"<unowned pathId {pathId}>",
                    B = b, CustomStart = mb.ParseEnd, CustomLen = (int)(objEnd - mb.ParseEnd),
                });
            }
        }
        return result;
    }

    public static void Run(string[] files, string scriptIdHex, string? nameFilter)
    {
        var all = LoadBodies(files, scriptIdHex);
        Console.WriteLine($"scriptId={scriptIdHex}: {all.Count} CelestialBody instance(s) corpus-wide");

        int withBlock = 0, tooSmall = 0, nameReadFailed = 0;

        foreach (var body in all.OrderBy(x => x.Name))
        {
            if (nameFilter != null && !body.Name.Equals(nameFilter, StringComparison.OrdinalIgnoreCase)) continue;

            // Group determination from the SERIALIZED internal-name field (doc 15 SS3), not from the owning
            // GameObject's own name -- the two happen to always agree in this corpus, but the offset rule is
            // defined on the field's own encoded length, so that is what is measured here.
            if (body.CustomLen < 4) { tooSmall++; continue; }
            int nameLen = BitConverter.ToInt32(body.B, (int)body.CustomStart);
            if (nameLen < 0 || nameLen > 64 || 4 + nameLen > body.CustomLen) { nameReadFailed++; continue; }
            int p = nameLen <= 4 ? 396 : 400; // Group A / Group B anchor, doc 16 SS2

            if (body.CustomLen < p + 72 + 4) { tooSmall++; continue; } // no atmosphere block (doc 16 SS2 negative control)
            withBlock++;

            long cs = body.CustomStart;
            double pressure = BitConverter.ToDouble(body.B, (int)(cs + p));
            int n1 = BitConverter.ToInt32(body.B, (int)(cs + p + 48));
            int preInf = BitConverter.ToInt32(body.B, (int)(cs + p + 52 + 28 * n1));
            int postInf = BitConverter.ToInt32(body.B, (int)(cs + p + 56 + 28 * n1));
            int rotOrder = BitConverter.ToInt32(body.B, (int)(cs + p + 60 + 28 * n1));
            bool headerOk = preInf == 2 && postInf == 2 && rotOrder == 4;
            float atmosphereDepth = BitConverter.ToSingle(body.B, (int)(cs + p + 68 + 28 * n1));
            var kf1Last = ReadKeyframe(body.B, (int)(cs + p + 52 + 28 * (n1 - 1)));
            bool depthOk = Math.Abs(atmosphereDepth - kf1Last.Time) < 0.01f;

            int n2Off = p + 72 + 28 * n1;
            int n2 = BitConverter.ToInt32(body.B, (int)(cs + n2Off));
            int kf2Start = n2Off + 4;
            bool inBounds = n2 >= 0 && n2 < 4096 && kf2Start + 28 * n2 <= body.CustomLen;
            var kf2 = new List<Keyframe>();
            if (inBounds)
                for (int i = 0; i < n2; i++)
                    kf2.Add(ReadKeyframe(body.B, (int)(cs + kf2Start + 28 * i)));
            int trailing = inBounds ? body.CustomLen - (kf2Start + 28 * n2) : -1;

            Console.WriteLine();
            Console.WriteLine($"== {body.Name} == file={body.File} pathId={body.PathId} nameLen={nameLen} group={(nameLen <= 4 ? "A" : "B")} P=+{p}");
            Console.WriteLine($"  sealevelPressure={pressure:G9} kPa   curve1 N={n1}  curve1 header (m_PreInfinity,m_PostInfinity,m_RotationOrder)=({preInf},{postInf},{rotOrder}) {(headerOk ? "OK" : "MISMATCH")}");
            Console.WriteLine($"  atmosphereDepth field={atmosphereDepth}   curve1 last keyframe time={kf1Last.Time}   {(depthOk ? "match" : "MISMATCH")}");
            Console.WriteLine($"  curve2: N2={n2} at customData+{n2Off}, keyframes at +{kf2Start}, in-bounds={inBounds}, trailingBytesAfterCurve2={trailing} (customLen={body.CustomLen})");
            for (int i = 0; i < kf2.Count; i++)
            {
                var k = kf2[i];
                Console.WriteLine($"    [{i + 1,2}] time={k.Time,-14:G9} value={k.Value,-14:G9} inTangent={k.InTangent,-12:G6} outTangent={k.OutTangent,-12:G6} weightedMode={k.WeightedMode} inWeight={k.InWeight:G6} outWeight={k.OutWeight:G6}");
            }
            if (kf2.Count > 0)
            {
                bool allWeightDefault = kf2.All(k => k.WeightedMode == 0 && Math.Abs(k.InWeight - 1f / 3f) < 1e-6f && Math.Abs(k.OutWeight - 1f / 3f) < 1e-6f);
                bool monoNonIncreasing = kf2.Zip(kf2.Skip(1), (a, b2) => b2.Value <= a.Value).All(x => x);
                bool timeStrictlyIncreasing = kf2.Zip(kf2.Skip(1), (a, b2) => b2.Time > a.Time).All(x => x);
                double ratio = pressure != 0 ? kf2[0].Value / pressure : double.NaN;
                Console.WriteLine($"  summary: time[first,last]=({kf2[0].Time:G9},{kf2[^1].Time:G9})  value[first,last]=({kf2[0].Value:G9},{kf2[^1].Value:G9})  value[0]/sealevelPressure={ratio:G6}");
                Console.WriteLine($"  weight/mode fields all match curve1's constants (0 / 1/3 / 1/3): {allWeightDefault}   value monotonically non-increasing across keyframes: {monoNonIncreasing}   time strictly increasing: {timeStrictlyIncreasing}   N2 vs curve1's N1: {(n2 == n1 ? "equal" : $"{n2} (curve1={n1})")}");
            }
        }

        Console.WriteLine();
        Console.WriteLine($"totals: {all.Count} CelestialBody instance(s) scanned corpus-wide, {withBlock} of {all.Count} carry an atmosphere block (curve2 dumped for all {withBlock}), {tooSmall} of {all.Count} too small for the block (doc 16 SS2 negative control), {nameReadFailed} of {all.Count} internal-name read failures");
    }
}
