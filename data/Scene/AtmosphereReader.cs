// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Reads the per-body atmosphere block out of the <c>CelestialBody</c> <c>MonoBehaviour</c> instances in
/// a Unity SerializedFile, per <c>docs/16-atmosphere-data.md</c> (draft 2).
/// </summary>
/// <remarks>
/// <para>
/// <b>Anchor, and it is not the same one <see cref="CelestialBodyReader"/> uses.</b> docs/16 §2 states its
/// offsets relative to <b>customDataStart</b> (the start of the script's own data, after the
/// <c>MonoBehaviour</c> base), whereas docs/15's radius/gravity offsets (100/104/108/112, implemented in
/// <see cref="CelestialBodyReader"/>) are relative to <b>object start</b>. Two anchors, two field groups,
/// one object. This reader uses <c>customDataStart</c> exclusively.
/// </para>
/// <para>
/// The Group A / Group B four-byte shift is the same one docs/15 §3 established, and has the same cause:
/// the body's own name string at <c>customDataStart+0</c> occupies 8 bytes for a 3–4 character name
/// (Group A) and 12 bytes for a 5–6 character one (Group B). Sea-level pressure therefore sits at
/// <c>customDataStart+396</c> for Group A and <c>+400</c> for Group B.
/// </para>
/// <para>
/// <b>Alignment warning (docs/16 §2).</b> The three leading <c>double</c>s sit at 4-byte-aligned but
/// <i>not</i> 8-byte-aligned offsets, and the 28-byte Unity <c>Keyframe</c> record makes every following
/// field 4-byte-phased as well. Nothing in this block may be read assuming 8-byte alignment.
/// </para>
/// <para>
/// <b>Presence test.</b> A body carries atmosphere data when <i>both</i> curves are populated: the
/// temperature curve's keyframe count <c>N &gt; 0</c> <i>and</i> the second curve's count
/// <c>N2 &gt; 1</c> (Unity's empty-curve default serialises as a single <c>(0,0)</c> keyframe, so
/// <c>N2 == 1</c> means "empty"). Object size is deliberately <b>not</b> used as the test: <c>Sun</c> is a
/// large object carrying a genuinely populated temperature curve but a default second curve, and is not
/// atmosphere-bearing for this project's purposes. A body failing the test yields no entry — that is the
/// normal case for 12 of the 17 stock bodies, not an error.
/// </para>
/// <para>
/// The second curve is read but <b>not interpreted</b>. docs/16 §5 (draft 2) refutes both the
/// "pressure curve" and "keyed by altitude in metres" readings; it is narrowed to a bias curve over a
/// fixed 0–90 domain, <c>[H]</c>, undecided. It is kept raw here purely so the block's extent is known.
/// </para>
/// <para>
/// <b>Draft 3 (docs/16 §5.5):</b> the block holds eight curves, not two; the eighth is a stored pressure profile,
/// read by walking the fixed gaps after curve 2 and validated (every curve's <c>(2,2,4)</c> trailer; the
/// pressure curve's domain). Curves 3–7 are walked over, not interpreted.
/// </para>
/// <para>
/// Derived from the bytes of the shipped asset files only. No loader, decompiled or otherwise, was
/// consulted.
/// </para>
/// </remarks>
public static class AtmosphereReader
{
    /// <summary>Offset of sea-level pressure from <c>customDataStart</c> for a 3–4 character body name.</summary>
    private const int GroupASeaLevelPressureOffset = 396;

    /// <summary>Offset of sea-level pressure from <c>customDataStart</c> for a 5–6 character body name.</summary>
    private const int GroupBSeaLevelPressureOffset = 400;

    /// <summary>Serialized size of a Unity <c>Keyframe</c> in this corpus (docs/16 §3.1).</summary>
    internal const int KeyframeSize = 28;

    /// <summary>Longest keyframe count treated as plausible rather than a misread offset.</summary>
    private const int MaxPlausibleKeyframeCount = 4096;

    /// <summary>
    /// Reads the atmosphere block for every <c>CelestialBody</c> instance in <paramref name="sf"/> that
    /// passes the both-curves-populated presence test. Bodies without atmosphere data are simply absent
    /// from the result.
    /// </summary>
    public static IReadOnlyList<AtmosphereData> ReadAtmospheres(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);

        var results = new List<AtmosphereData>();
        foreach (var entry in Survey(sf))
        {
            if (entry.Data != null)
                results.Add(entry.Data);
        }

        return results;
    }

    /// <summary>
    /// Walks <b>every</b> <c>CelestialBody</c> instance and reports what the presence test found for each,
    /// atmosphere-bearing or not. This exists so a caller can state the corpus denominator (17 bodies →
    /// 5 atmosphere-bearing, 11 with no readable curve pair, 1 — <c>Sun</c> — with a populated temperature
    /// curve but a default second curve) rather than only the positive results.
    /// </summary>
    public static IReadOnlyList<AtmosphereSurveyEntry> Survey(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);

        var results = new List<AtmosphereSurveyEntry>();
        foreach (var body in CelestialBodyReader.EnumerateBodyObjects(sf))
            results.Add(TryReadAtmosphere(sf.RawBytes, body));

        return results;
    }

    /// <summary>
    /// Reads the atmosphere block for one located body. The returned entry always names the body; its
    /// <see cref="AtmosphereSurveyEntry.Data"/> is <c>null</c> when the body fails the presence test or
    /// the block does not fit inside the object.
    /// </summary>
    internal static AtmosphereSurveyEntry TryReadAtmosphere(byte[] data, CelestialBodyReader.BodyObjectRef body)
    {
        // docs/16 §2 / docs/15 §3: the group split is purely the body name's serialized length.
        int pressureOffset = body.Name.Length <= 4
            ? GroupASeaLevelPressureOffset
            : GroupBSeaLevelPressureOffset;

        long p = body.CustomDataStart + pressureOffset;
        long objEnd = body.ObjectEnd;

        var absent = new AtmosphereSurveyEntry(body.Name, -1, -1, null);

        // P+0 .. P+47: three doubles then six int32s.
        if (p + 48 > objEnd)
            return absent;

        double seaLevelPressureKPa = ReadDoubleUnaligned(data, p + 0);
        double meanMolarMass = ReadDoubleUnaligned(data, p + 8);
        double adiabaticIndex = ReadDoubleUnaligned(data, p + 16);

        var leading = new int[6];
        for (int i = 0; i < 6; i++)
            leading[i] = BitConverter.ToInt32(data, (int)(p + 24 + i * 4));

        // P+48: temperature AnimationCurve.
        long cursor = p + 48;
        var temperature = TryReadCurve(data, ref cursor, objEnd);
        if (temperature == null)
            return absent;

        // Curve trailer: m_PreInfinity, m_PostInfinity, m_RotationOrder, 0.
        if (cursor + 16 + 4 > objEnd)
            return new AtmosphereSurveyEntry(body.Name, temperature.Count, -1, null);
        int preInfinity = BitConverter.ToInt32(data, (int)(cursor + 0));
        int postInfinity = BitConverter.ToInt32(data, (int)(cursor + 4));
        int rotationOrder = BitConverter.ToInt32(data, (int)(cursor + 8));
        int trailingZero = BitConverter.ToInt32(data, (int)(cursor + 12));
        cursor += 16;

        float atmosphereDepth = BitConverter.ToSingle(data, (int)cursor);
        cursor += 4;

        // The second, uninterpreted AnimationCurve (docs/16 §5).
        var second = TryReadCurve(data, ref cursor, objEnd);
        if (second == null)
            return new AtmosphereSurveyEntry(body.Name, temperature.Count, -1, null);

        // The stored pressure curve, the eighth of eight (docs/16 §5.5). `cursor` is at the end of curve 2's
        // keyframes. A body whose chain does not validate keeps its other data and simply has no pressure curve.
        var pressure = TryReadPressureCurve(data, cursor, objEnd, atmosphereDepth);

        // Presence test (docs/16 draft 2): both curves must be populated. N2 == 1 is Unity's empty-curve
        // default (a single (0,0) keyframe) — that is what excludes `Sun`, whose temperature curve is real.
        if (temperature.Count == 0 || second.Count <= 1)
            return new AtmosphereSurveyEntry(body.Name, temperature.Count, second.Count, null);

        if (!double.IsFinite(seaLevelPressureKPa) || seaLevelPressureKPa <= 0 ||
            !double.IsFinite(meanMolarMass) || meanMolarMass <= 0 ||
            !double.IsFinite(adiabaticIndex) || adiabaticIndex <= 0 ||
            !float.IsFinite(atmosphereDepth) || atmosphereDepth <= 0)
        {
            return new AtmosphereSurveyEntry(body.Name, temperature.Count, second.Count, null);
        }

        var block = new AtmosphereData(
            body.Name,
            seaLevelPressureKPa,
            meanMolarMass,
            adiabaticIndex,
            leading,
            temperature,
            preInfinity,
            postInfinity,
            rotationOrder,
            trailingZero,
            atmosphereDepth,
            second,
            body.CustomDataStart,
            pressureOffset,
            pressure);

        return new AtmosphereSurveyEntry(body.Name, temperature.Count, second.Count, block);
    }

    /// <summary>Bytes between the end of curve <c>k</c>'s trailer and curve <c>k+1</c>'s count, k = 2…7 (docs/16 §5.5).</summary>
    private static readonly int[] CurveGaps = { 8, 8, 8, 8, 16, 64 };

    /// <summary>Size of a curve's <c>(m_PreInfinity, m_PostInfinity, m_RotationOrder)</c> trailer.</summary>
    private const int CurveTrailerSize = 12;

    /// <summary>
    /// Walks curves 3…8 from the end of curve 2's keyframes (docs/16 §5.5) and returns the eighth — the stored
    /// pressure-against-altitude profile, kilopascals against metres — or <c>null</c> when the chain does not
    /// validate. Every curve in the chain must end in Unity's <c>(2, 2, 4)</c> trailer; the pressure curve must
    /// also start at altitude 0, have strictly increasing times ending at <paramref name="atmosphereDepth"/>,
    /// and finite non-negative values. Validation failure is not an error: the body just has no pressure curve.
    /// </summary>
    private static IReadOnlyList<UnityKeyframe>? TryReadPressureCurve(
        byte[] data, long cursor, long objEnd, float atmosphereDepth)
    {
        IReadOnlyList<UnityKeyframe>? curve = null;
        foreach (int gap in CurveGaps)
        {
            if (!HasCurveTrailer(data, cursor, objEnd))
                return null;
            cursor += CurveTrailerSize + gap;
            curve = TryReadCurve(data, ref cursor, objEnd);
            if (curve == null)
                return null;
        }

        if (!HasCurveTrailer(data, cursor, objEnd) || curve == null || curve.Count < 2)
            return null;
        if (curve[0].Time != 0f || Math.Abs(curve[^1].Time - atmosphereDepth) > 0.01f)
            return null;
        for (int i = 0; i < curve.Count; i++)
        {
            if (!float.IsFinite(curve[i].Value) || curve[i].Value < 0f ||
                !float.IsFinite(curve[i].InTangent) || !float.IsFinite(curve[i].OutTangent))
                return null;
            if (i > 0 && !(curve[i].Time > curve[i - 1].Time))
                return null;
        }

        return curve;
    }

    private static bool HasCurveTrailer(byte[] data, long at, long objEnd) =>
        at + CurveTrailerSize <= objEnd &&
        BitConverter.ToInt32(data, (int)at) == 2 &&
        BitConverter.ToInt32(data, (int)(at + 4)) == 2 &&
        BitConverter.ToInt32(data, (int)(at + 8)) == 4;

    /// <summary>
    /// Reads <c>int32 count</c> followed by <c>count</c> 28-byte <c>Keyframe</c> records, advancing
    /// <paramref name="cursor"/> past both. Returns <c>null</c> if the count is implausible or the
    /// records would run past <paramref name="objEnd"/>.
    /// </summary>
    private static IReadOnlyList<UnityKeyframe>? TryReadCurve(byte[] data, ref long cursor, long objEnd)
    {
        if (cursor + 4 > objEnd)
            return null;

        int count = BitConverter.ToInt32(data, (int)cursor);
        if (count < 0 || count > MaxPlausibleKeyframeCount)
            return null;

        long payload = cursor + 4;
        if (payload + (long)count * KeyframeSize > objEnd)
            return null;

        var keyframes = new UnityKeyframe[count];
        for (int i = 0; i < count; i++)
        {
            int at = (int)(payload + i * KeyframeSize);
            keyframes[i] = new UnityKeyframe(
                BitConverter.ToSingle(data, at + 0),
                BitConverter.ToSingle(data, at + 4),
                BitConverter.ToSingle(data, at + 8),
                BitConverter.ToSingle(data, at + 12),
                BitConverter.ToInt32(data, at + 16),
                BitConverter.ToSingle(data, at + 20),
                BitConverter.ToSingle(data, at + 24));
        }

        cursor = payload + (long)count * KeyframeSize;
        return keyframes;
    }

    /// <summary>
    /// Reads a <c>double</c> that is only guaranteed 4-byte-aligned (docs/16 §2). <c>BitConverter</c>
    /// handles unaligned reads on every platform this targets; the helper exists to make the
    /// alignment assumption explicit at each call site rather than implicit.
    /// </summary>
    private static double ReadDoubleUnaligned(byte[] data, long offset) =>
        BitConverter.ToDouble(data, (int)offset);
}

/// <summary>
/// What the presence test found for one <c>CelestialBody</c> instance, whether or not it carries
/// atmosphere data — so the corpus denominator can be reported, not just the positive results.
/// </summary>
/// <param name="Name">Body name (data literal).</param>
/// <param name="TemperatureKeyframeCount">
/// <c>N</c>, the temperature curve's keyframe count, or <c>-1</c> when no curve could be read at the
/// expected offset at all (the 11 bodies whose object is far too small to contain the block).
/// </param>
/// <param name="SecondCurveKeyframeCount">
/// <c>N2</c>, the second curve's keyframe count, or <c>-1</c> when it could not be reached.
/// <c>1</c> is Unity's empty-curve default and means "no atmosphere" — that is the <c>Sun</c> case.
/// </param>
/// <param name="Data">The decoded block, or <c>null</c> when the body failed the presence test.</param>
public readonly record struct AtmosphereSurveyEntry(
    string Name,
    int TemperatureKeyframeCount,
    int SecondCurveKeyframeCount,
    AtmosphereData? Data)
{
    /// <summary>True when both curves were populated and the block decoded.</summary>
    public bool HasAtmosphere => Data != null;
}

/// <summary>
/// One serialized Unity <c>Keyframe</c> as it appears in this corpus (docs/16 §3.1): seven fields,
/// 28 bytes, all 4-byte-aligned. Stored verbatim; interpretation is the caller's job.
/// </summary>
/// <param name="Time">Curve domain coordinate. For the temperature curve this is altitude in metres.</param>
/// <param name="Value">Curve value. For the temperature curve this is kelvin.</param>
/// <param name="InTangent">Incoming tangent (dValue/dTime).</param>
/// <param name="OutTangent">Outgoing tangent (dValue/dTime).</param>
/// <param name="WeightedMode">Unity <c>WeightedMode</c>; <c>0</c> in every keyframe observed.</param>
/// <param name="InWeight">Unity tangent weight; <c>1/3</c> in every keyframe observed.</param>
/// <param name="OutWeight">Unity tangent weight; <c>1/3</c> in every keyframe observed.</param>
public readonly record struct UnityKeyframe(
    float Time,
    float Value,
    float InTangent,
    float OutTangent,
    int WeightedMode,
    float InWeight,
    float OutWeight);

/// <summary>
/// The decoded atmosphere block for one celestial body (docs/16 §2–§5). Present only for bodies that
/// pass <see cref="AtmosphereReader"/>'s both-curves-populated presence test.
/// </summary>
public sealed class AtmosphereData
{
    /// <summary>Body name as it appears in the data files (a data literal, e.g. "Kerbin").</summary>
    public string Name { get; }

    /// <summary>Sea-level pressure in kilopascals (docs/16 §4 — exact against published figures).</summary>
    public double SeaLevelPressureKPa { get; }

    /// <summary>Mean molar mass of the atmosphere, kilograms per mole (docs/16 §4.1).</summary>
    public double MeanMolarMass { get; }

    /// <summary>Ratio of specific heats, dimensionless (docs/16 §4.1).</summary>
    public double AdiabaticIndex { get; }

    /// <summary>
    /// The six <c>int32</c>s between the adiabatic index and the temperature curve, stored raw and
    /// deliberately uninterpreted (docs/16 §6 open question 2 — constant <c>0,0,0,0,1,0</c> across the
    /// corpus, so it offers no variation to reason from).
    /// </summary>
    public IReadOnlyList<int> LeadingInts { get; }

    /// <summary>Temperature against altitude, in kelvin against metres (docs/16 §3).</summary>
    public IReadOnlyList<UnityKeyframe> TemperatureCurve { get; }

    /// <summary>Unity <c>m_PreInfinity</c> of the temperature curve (<c>2</c> corpus-wide).</summary>
    public int PreInfinity { get; }

    /// <summary>Unity <c>m_PostInfinity</c> of the temperature curve (<c>2</c> corpus-wide).</summary>
    public int PostInfinity { get; }

    /// <summary>Unity <c>m_RotationOrder</c> of the temperature curve (<c>4</c> corpus-wide).</summary>
    public int RotationOrder { get; }

    /// <summary>The <c>int32</c> following <c>m_RotationOrder</c> (<c>0</c> corpus-wide).</summary>
    public int CurveTrailingInt { get; }

    /// <summary>Top-of-atmosphere altitude above the datum, metres (docs/16 §3.3, <c>[P]</c>).</summary>
    public float AtmosphereDepthMetres { get; }

    /// <summary>
    /// The second <c>AnimationCurve</c>, read for byte-consistency and stored raw. <b>Not interpreted
    /// anywhere.</b> docs/16 §5 (draft 2) refutes both the pressure-curve and the altitude-keyed
    /// readings; its meaning is an open question, not a decoded field.
    /// </summary>
    public IReadOnlyList<UnityKeyframe> SecondCurve { get; }

    /// <summary>
    /// The stored pressure-against-altitude curve (docs/16 §5.5): kilopascals against metres, from altitude 0 to
    /// <see cref="AtmosphereDepthMetres"/>, last value 0. <c>null</c> if the curve chain did not validate.
    /// <c>[P]</c> that it is the pressure profile the original uses (docs/16 §5.5; observation
    /// Q-16-pressure-model). Its first value equals <see cref="SeaLevelPressureKPa"/> on four of the five bodies;
    /// <c>Jool</c>'s is 10/3 of it (docs/16 §6 Q7).
    /// </summary>
    public IReadOnlyList<UnityKeyframe>? PressureCurve { get; }

    /// <summary>The body's <c>customDataStart</c> — the anchor docs/16's offsets are relative to.</summary>
    public long CustomDataStart { get; }

    /// <summary>
    /// The sea-level-pressure offset actually used (<c>396</c> Group A, <c>400</c> Group B) — recorded so
    /// a caller can report which group a body fell in without re-deriving it.
    /// </summary>
    public int SeaLevelPressureOffset { get; }

    public AtmosphereData(
        string name,
        double seaLevelPressureKPa,
        double meanMolarMass,
        double adiabaticIndex,
        IReadOnlyList<int> leadingInts,
        IReadOnlyList<UnityKeyframe> temperatureCurve,
        int preInfinity,
        int postInfinity,
        int rotationOrder,
        int curveTrailingInt,
        float atmosphereDepthMetres,
        IReadOnlyList<UnityKeyframe> secondCurve,
        long customDataStart,
        int seaLevelPressureOffset,
        IReadOnlyList<UnityKeyframe>? pressureCurve = null)
    {
        Name = name;
        SeaLevelPressureKPa = seaLevelPressureKPa;
        MeanMolarMass = meanMolarMass;
        AdiabaticIndex = adiabaticIndex;
        LeadingInts = leadingInts;
        TemperatureCurve = temperatureCurve;
        PreInfinity = preInfinity;
        PostInfinity = postInfinity;
        RotationOrder = rotationOrder;
        CurveTrailingInt = curveTrailingInt;
        AtmosphereDepthMetres = atmosphereDepthMetres;
        SecondCurve = secondCurve;
        CustomDataStart = customDataStart;
        SeaLevelPressureOffset = seaLevelPressureOffset;
        PressureCurve = pressureCurve;
    }

    /// <summary>
    /// The temperature curve as shared <see cref="Periapsis.Sim.Curves.Keyframe"/>s, ready for
    /// <c>HermiteCurve</c>. Unity stores real in/out tangents, so every keyframe is built as the
    /// explicit-tangent form — no tangent inference is involved.
    /// </summary>
    public IReadOnlyList<Periapsis.Sim.Curves.Keyframe> TemperatureCurveKeyframes()
    {
        var result = new Periapsis.Sim.Curves.Keyframe[TemperatureCurve.Count];
        for (int i = 0; i < result.Length; i++)
        {
            var k = TemperatureCurve[i];
            result[i] = Periapsis.Sim.Curves.Keyframe.Explicit(k.Time, k.Value, k.InTangent, k.OutTangent);
        }
        return result;
    }

    /// <summary>
    /// The stored pressure curve as shared <see cref="Periapsis.Sim.Curves.Keyframe"/>s (kilopascals against
    /// metres), or <c>null</c> when the body has none. Explicit tangents, as for the temperature curve.
    /// </summary>
    public IReadOnlyList<Periapsis.Sim.Curves.Keyframe>? PressureCurveKeyframes()
    {
        if (PressureCurve == null)
            return null;
        var result = new Periapsis.Sim.Curves.Keyframe[PressureCurve.Count];
        for (int i = 0; i < result.Length; i++)
        {
            var k = PressureCurve[i];
            result[i] = Periapsis.Sim.Curves.Keyframe.Explicit(k.Time, k.Value, k.InTangent, k.OutTangent);
        }
        return result;
    }

    /// <summary>Temperature at the altitude-zero keyframe, kelvin (docs/16 §3.3).</summary>
    public double SeaLevelTemperatureK =>
        TemperatureCurve.Count > 0 ? TemperatureCurve[0].Value : 0;

    public override string ToString() =>
        $"{Name}: P0={SeaLevelPressureKPa} kPa, M={MeanMolarMass} kg/mol, γ={AdiabaticIndex}, " +
        $"T0={SeaLevelTemperatureK} K, depth={AtmosphereDepthMetres} m, " +
        $"N={TemperatureCurve.Count}, N2={SecondCurve.Count}";
}
