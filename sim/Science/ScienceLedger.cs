// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Science;

/// <summary>What happened to some science data (plan 405).</summary>
public enum ScienceEventKind
{
    /// <summary>An experiment ran and produced a result (the result is in the vessel).</summary>
    Collected,

    /// <summary>A result was sent home through an antenna.</summary>
    Transmitted,

    /// <summary>A result came home with a recovered vessel.</summary>
    Recovered,

    /// <summary>A lab finished processing a datum.</summary>
    LabProcessed,

    /// <summary>Science a lab had stored came home with a recovered vessel (the points are in <see cref="ScienceEvent.ValueEstimate"/>).</summary>
    LabRecovered,
}

/// <summary>
/// One science event for the career (plan 405): what, which subject, how much data, the estimated value (<see cref="ScienceValueEstimate"/>, <c>[P]</c>) and where. Step 06
/// turns these into points; contracts (step 09) listen to the same events.
/// </summary>
/// <param name="Kind">What happened.</param>
/// <param name="UniversalTime">When.</param>
/// <param name="VesselName">The vessel (or person) it happened on.</param>
/// <param name="PartId">The part the data was in, when one.</param>
/// <param name="SubjectId">The subject id (<see cref="ScienceSubject.Id"/>); empty for lab science.</param>
/// <param name="ExperimentId">The experiment id; empty for lab science.</param>
/// <param name="BodyName">The body of the subject.</param>
/// <param name="Situation">The situation of the subject.</param>
/// <param name="DataMits">The data amount in Mits.</param>
/// <param name="ValueEstimate">The estimated science value for this kind of event (0 for <see cref="ScienceEventKind.Collected"/>).</param>
/// <param name="Factor">Plan 406: for a transmission, the transmit scalar plus the lab boost (to at most 1), which the ledger scales the datum's value by; 1 elsewhere.</param>
/// <param name="Source">Plan 1456: the name of the object the data was taken from (<see cref="ScienceData.Source"/>), or null.</param>
public sealed record ScienceEvent(
    ScienceEventKind Kind,
    double UniversalTime,
    string VesselName,
    string PartId,
    string SubjectId,
    string ExperimentId,
    string BodyName,
    ScienceSituation Situation,
    double DataMits,
    double ValueEstimate,
    double Factor = 1.0,
    string? Source = null);

/// <summary>Where science events go (plan 405). The real one is <see cref="ScienceLedger"/> (plan 406); <see cref="StubScienceLedger"/> keeps only the events.</summary>
public interface IScienceLedger
{
    /// <summary>Records one event.</summary>
    void Record(ScienceEvent scienceEvent);
}

/// <summary>A ledger that only keeps what it was told (plan 405): the events in order and running totals. No points, no archive.</summary>
public sealed class StubScienceLedger : IScienceLedger
{
    private readonly List<ScienceEvent> _events = new();

    /// <summary>Every event in order.</summary>
    public IReadOnlyList<ScienceEvent> Events => _events;

    /// <summary>Estimated value of the transmitted results so far.</summary>
    public double TransmittedValue { get; private set; }

    /// <summary>Estimated value of the recovered results (and lab science) so far.</summary>
    public double RecoveredValue { get; private set; }

    /// <summary>Data transmitted, in Mits.</summary>
    public double TransmittedMits { get; private set; }

    /// <summary>Data recovered, in Mits.</summary>
    public double RecoveredMits { get; private set; }

    public void Record(ScienceEvent scienceEvent)
    {
        _events.Add(scienceEvent);
        switch (scienceEvent.Kind)
        {
            case ScienceEventKind.Transmitted:
                TransmittedValue += scienceEvent.ValueEstimate;
                TransmittedMits += scienceEvent.DataMits;
                break;
            case ScienceEventKind.Recovered:
                RecoveredValue += scienceEvent.ValueEstimate;
                RecoveredMits += scienceEvent.DataMits;
                break;
            case ScienceEventKind.LabRecovered:
                RecoveredValue += scienceEvent.ValueEstimate;
                break;
        }
    }

    /// <summary>Forgets everything (a harness reset).</summary>
    public void Clear()
    {
        _events.Clear();
        TransmittedValue = RecoveredValue = TransmittedMits = RecoveredMits = 0.0;
    }
}

/// <summary>
/// Whether a vessel can reach the space centre to transmit, and how fast (plan 405; the comm network, plan 429 commnet step 06, answers it from the link graph: a connection is needed,
/// the rate scales with the signal, and a transmission pauses while the link is gone). <see cref="AlwaysLinked"/> is the link of a game with the network off, and of a fixture.
/// </summary>
public interface IScienceLink
{
    /// <summary>Null when <paramref name="vesselName"/> can transmit now, else why not (a transmission under way pauses with this reason and resumes when it is null again).</summary>
    string? Refusal(string vesselName);

    /// <summary>
    /// The factor on the antenna's packet rate for <paramref name="vesselName"/> now, in (0, 1]: 1 when the signal does not matter, the signal strength when it does
    /// (<see cref="Periapsis.Sim.CommNet.CommNetTuning.TransmitRateScalesWithSignal"/>). Only read while <see cref="Refusal"/> is null.
    /// </summary>
    double RateScale(string vesselName);
}

/// <summary>The link of a game without the network: always available, at the antenna's full rate.</summary>
public sealed class AlwaysLinked : IScienceLink
{
    public static readonly AlwaysLinked Instance = new();

    public string? Refusal(string vesselName) => null;

    public double RateScale(string vesselName) => 1.0;
}
