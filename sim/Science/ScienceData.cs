// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;

namespace Periapsis.Sim.Science;

/// <summary>
/// One experiment result held in a part (plan 405). Not a score: the points are step 06's. It is the data the original calls a result
/// of a subject, with the amount in Mits (<c>baseValue x dataScale</c> from the definition).
/// </summary>
/// <param name="SubjectId">The plan 404 subject id (<c>experiment@BodyNameSituationBiome</c>).</param>
/// <param name="ExperimentId">The experiment id.</param>
/// <param name="Title">The experiment's display title.</param>
/// <param name="Amount">Mits of data.</param>
/// <param name="LabBoost">Raised by a lab, 0 when none (<see cref="ScienceTuning"/>).</param>
/// <param name="TransmitScalar">The module's <c>xmitDataScalar</c> (1 when it states none).</param>
/// <param name="ResultKey">The stored text key (an install <c>#autoLOC_</c> key) of the result text, or empty.</param>
/// <param name="BodyName">The body the subject is at.</param>
/// <param name="Situation">The situation of the subject.</param>
/// <param name="Source">Plan 1456: the name of the object the sample was taken from (an asteroid or a comet), or null; ours [H] (the subject id carries no object, so a contract that names a comet needs it).</param>
public sealed record ScienceData(
    string SubjectId,
    string ExperimentId,
    string Title,
    double Amount,
    double LabBoost,
    double TransmitScalar,
    string ResultKey,
    string BodyName,
    ScienceSituation Situation,
    string? Source = null);

/// <summary>What one <c>ModuleScienceExperiment</c> of a part holds (plan 405): deployed, inoperable and the data of its last run.</summary>
/// <param name="Module">The module's index among the part's experiment modules.</param>
/// <param name="Deployed">The experiment has run and not been reset (a rerunnable one clears it when its data leaves).</param>
/// <param name="Inoperable">Spent for good (an experiment that cannot be reset, after its data left).</param>
/// <param name="Data">The result it holds, or null.</param>
public sealed record ExperimentModuleState(int Module, bool Deployed, bool Inoperable, ScienceData? Data);

/// <summary>The state of a lab part (plan 405): whether research runs, the science stored and the time spent on the current datum.</summary>
/// <param name="Researched">Plan 791: the subject ids filed into this lab for research (a lab takes a subject once; the filed result stays as a spent record when its data is used up).</param>
public sealed record LabState(bool Running, double StoredScience, double ProgressMits, IReadOnlyList<string>? Researched = null)
{
    /// <summary>True when <paramref name="subjectId"/> was filed into this lab.</summary>
    public bool Has(string subjectId) => Researched is not null && Researched.Contains(subjectId, StringComparer.Ordinal);
}

/// <summary>
/// Everything science keeps for one part (plan 405): its experiment modules' states, the data its container holds and its lab's state.
/// Immutable; the world stores it as text (<see cref="ScienceStateCodec"/>) in <c>WorldVessel.ScienceStates</c>, so splits, docks and saves treat it like
/// any other per-part map. A part with nothing to keep has no entry.
/// </summary>
public sealed class PartScienceState
{
    public static readonly PartScienceState Empty = new(Array.Empty<ExperimentModuleState>(), Array.Empty<ScienceData>(), null);

    public PartScienceState(IReadOnlyList<ExperimentModuleState> experiments, IReadOnlyList<ScienceData> stored, LabState? lab)
    {
        Experiments = experiments;
        Stored = stored;
        Lab = lab;
    }

    /// <summary>Experiment modules that have something to keep (sparse, ordered by module index).</summary>
    public IReadOnlyList<ExperimentModuleState> Experiments { get; }

    /// <summary>The container's data, in the order stored.</summary>
    public IReadOnlyList<ScienceData> Stored { get; }

    /// <summary>The lab's state, or null.</summary>
    public LabState? Lab { get; }

    /// <summary>True when there is nothing to keep (the part gets no map entry).</summary>
    public bool IsEmpty => Experiments.Count == 0 && Stored.Count == 0 && Lab is null;

    /// <summary>The state of module <paramref name="module"/> (a default, undeployed one when it has none).</summary>
    public ExperimentModuleState Module(int module)
    {
        foreach (var e in Experiments)
            if (e.Module == module)
                return e;
        return new ExperimentModuleState(module, false, false, null);
    }

    /// <summary>A copy with module <paramref name="state"/> replaced; a default state is dropped.</summary>
    public PartScienceState WithModule(ExperimentModuleState state)
    {
        var list = new List<ExperimentModuleState>(Experiments.Where(e => e.Module != state.Module));
        if (state.Deployed || state.Inoperable || state.Data is not null)
            list.Add(state);
        list.Sort((a, b) => a.Module.CompareTo(b.Module));
        return new PartScienceState(list, Stored, Lab);
    }

    /// <summary>A copy with the container's data replaced.</summary>
    public PartScienceState WithStored(IReadOnlyList<ScienceData> stored) => new(Experiments, stored, Lab);

    /// <summary>A copy with the lab state replaced (null clears it).</summary>
    public PartScienceState WithLab(LabState? lab) => new(Experiments, Stored, lab);

    /// <summary>Every datum the part holds: its experiment modules' results, then its container's.</summary>
    public IEnumerable<ScienceData> AllData()
    {
        foreach (var e in Experiments)
            if (e.Data is not null)
                yield return e.Data;
        foreach (var d in Stored)
            yield return d;
    }
}

/// <summary>
/// Text form of <see cref="PartScienceState"/> (plan 405): records separated by <c>;</c>, fields by <c>|</c>, every text field percent-escaped, so a part's state is one
/// string for the sparse per-part maps. <c>E</c> = experiment module, <c>S</c> = stored datum, <c>L</c> = lab. No other form of this exists in the original's saves
/// (no stock save in the install carries a result to census), so it is ours; see <c>docs/33</c> section 12.
/// </summary>
public static class ScienceStateCodec
{
    public static string Format(PartScienceState state)
    {
        var parts = new List<string>();
        foreach (var e in state.Experiments)
            parts.Add("E|" + Num(e.Module) + "|" + (e.Deployed ? "1" : "0") + "|" + (e.Inoperable ? "1" : "0") + "|" + (e.Data is null ? "-" : Data(e.Data)));
        foreach (var d in state.Stored)
            parts.Add("S|" + Data(d));
        if (state.Lab is { } lab)
            parts.Add("L|" + (lab.Running ? "1" : "0") + "|" + Num(lab.StoredScience) + "|" + Num(lab.ProgressMits)
                + (lab.Researched is { Count: > 0 } r ? "|" + string.Join(",", r.Select(Esc)) : ""));
        return string.Join(";", parts);
    }

    /// <summary>Parses a state; null for null or empty text. Unreadable records are skipped.</summary>
    public static PartScienceState? Parse(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return null;
        var experiments = new List<ExperimentModuleState>();
        var stored = new List<ScienceData>();
        LabState? lab = null;
        foreach (var record in text!.Split(';'))
        {
            var f = record.Split('|');
            switch (f[0])
            {
                case "E" when f.Length >= 5 && int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var module):
                    experiments.Add(new ExperimentModuleState(module, f[2] == "1", f[3] == "1", f[4] == "-" ? null : ParseData(f, 4)));
                    break;
                case "S" when f.Length >= 2:
                    if (ParseData(f, 1) is { } d)
                        stored.Add(d);
                    break;
                case "L" when f.Length >= 4:
                    lab = new LabState(f[1] == "1", Dbl(f[2]), Dbl(f[3]),
                        f.Length >= 5 && f[4].Length > 0 ? f[4].Split(',').Select(Unesc).ToList() : null);
                    break;
            }
        }
        var state = new PartScienceState(experiments, stored, lab);
        return state.IsEmpty ? null : state;
    }

    private static string Data(ScienceData d) =>
        Esc(d.SubjectId) + "|" + Esc(d.ExperimentId) + "|" + Esc(d.Title) + "|" + Num(d.Amount) + "|" + Num(d.LabBoost) + "|" + Num(d.TransmitScalar) + "|"
        + Esc(d.ResultKey) + "|" + Esc(d.BodyName) + "|" + Num((int)d.Situation) + (d.Source is { Length: > 0 } source ? "|" + Esc(source) : "");

    // A datum is nine fields starting at f[start], a tenth (the source object's name, plan 1456) when it has one; an experiment record has its datum after four fields, a stored one after one. The datum is the last
    // thing in its record, so the tenth field can only be the source.
    private static ScienceData? ParseData(string[] f, int start)
    {
        if (f.Length < start + 9)
            return null;
        if (!int.TryParse(f[start + 8], NumberStyles.Integer, CultureInfo.InvariantCulture, out var situation))
            return null;
        return new ScienceData(Unesc(f[start]), Unesc(f[start + 1]), Unesc(f[start + 2]), Dbl(f[start + 3]), Dbl(f[start + 4]), Dbl(f[start + 5]),
            Unesc(f[start + 6]), Unesc(f[start + 7]), (ScienceSituation)situation, f.Length > start + 9 && f[start + 9].Length > 0 ? Unesc(f[start + 9]) : null);
    }

    private static string Num(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    private static string Num(int v) => v.ToString(CultureInfo.InvariantCulture);

    private static double Dbl(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : 0.0;

    private static string Esc(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            switch (c)
            {
                case '%': sb.Append("%25"); break;
                case ';': sb.Append("%3B"); break;
                case '|': sb.Append("%7C"); break;
                case ',': sb.Append("%2C"); break;
                case '=': sb.Append("%3D"); break;
                case '\n': sb.Append("%0A"); break;
                case '\r': sb.Append("%0D"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }

    private static string Unesc(string s)
    {
        if (s.IndexOf('%') < 0)
            return s;
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '%' && i + 2 < s.Length && int.TryParse(s.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
            {
                sb.Append((char)code);
                i += 2;
            }
            else
            {
                sb.Append(s[i]);
            }
        }
        return sb.ToString();
    }
}
