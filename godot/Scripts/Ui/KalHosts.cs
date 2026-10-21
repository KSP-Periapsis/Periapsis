// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Robotics;

namespace Periapsis.GodotHead.Ui;

/// <summary>The KAL window's host in the vessel editor (plan 459): the KAL's draft entry. Editing only; the tracks name draft entry ids (the craft writer turns them into the file's part values).</summary>
public sealed class EditorKalHost : IKalHost
{
    private readonly Func<EditorAssemblyDraft> _draft;
    private readonly string _entryId;
    private readonly Func<string, PartDefinition?> _definition;
    private readonly Func<PartDefinition, string> _title;
    private readonly Action<string> _changed;

    public EditorKalHost(Func<EditorAssemblyDraft> draft, string entryId, Func<string, PartDefinition?> definition, Func<PartDefinition, string> title, Action<string> changed)
    {
        _draft = draft;
        _entryId = entryId;
        _definition = definition;
        _title = title;
        _changed = changed;
    }

    /// <summary>The draft entry the window edits.</summary>
    public string EntryId => _entryId;

    public string Title => _draft().TryGetEntry(_entryId, out var entry) && _definition(entry.PartName) is { } part ? _title(part) : "KAL";

    public KalProgram Program => _draft().KalProgramOf(_entryId) ?? KalProgram.Empty;

    public void SetProgram(KalProgram program)
    {
        _draft().SetKalProgram(_entryId, program);
        _changed(_entryId);
    }

    public IReadOnlyList<KalTargetPart> Targets
    {
        get
        {
            var raw = new List<(string Id, string Title, Periapsis.Data.Robotics.RoboticServoSpec? Spec, double Range)>();
            foreach (var entry in _draft().Entries)
            {
                if (_definition(entry.PartName) is not { } part)
                    continue;
                if (part.Robotics?.Servo is { } spec)
                    raw.Add((entry.EntryId, _title(part), spec, 0.0));
                // A rotor's blade: the part whose air is read at a displaced point (all 9 stock blades); its deploy angle is the field the stock programs drive.
                else if (Periapsis.Data.Parts.LiftingSurfaceData.TryReadEntry(part, out var lift) && lift.DisplaceVelocity)
                    raw.Add((entry.EntryId, _title(part), null, lift.ControlRangeDegrees ?? 0.0));
            }
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            var list = new List<KalTargetPart>(raw.Count);
            foreach (var (id, title, spec, range) in raw)
            {
                var total = raw.Count(r => r.Title == title);
                seen[title] = seen.TryGetValue(title, out var n) ? n + 1 : 1;
                list.Add(new KalTargetPart(id, total > 1 ? title + " " + seen[title] : title, spec, range));
            }
            return list;
        }
    }

    public IReadOnlyList<string> Mirrors(string partId) => _draft().GetGroupMembers(partId).Select(e => e.EntryId).ToArray();

    public double InitialValue(KalTargetPart part, KalField field) =>
        part.Spec is null
            ? 0.0
            : KalFields.CurrentValue(field, part.Spec, _draft().TryGetEntry(part.PartId, out var entry) ? entry.LaunchSettings?.Robotics ?? new RoboticSettings() : new RoboticSettings());

    public bool CanPlay => false;

    public KalInfo? Info => null;

    public void Command(string actionId)
    {
    }

    public void Seek(double time)
    {
    }
}

/// <summary>The KAL window's host in flight (plan 459): a KAL part of a vessel in the session. Edits the program and plays it.</summary>
public sealed class FlightKalHost : IKalHost
{
    private readonly DemoFreePlaySession _session;
    private readonly int _vessel;
    private readonly string _partId;

    public FlightKalHost(DemoFreePlaySession session, int vesselIndex, string partId)
    {
        _session = session;
        _vessel = vesselIndex;
        _partId = partId;
    }

    public int VesselIndex => _vessel;

    public string PartId => _partId;

    public string Title => "KAL";

    public KalProgram Program => _session.GetKalState(_vessel, _partId)?.Program ?? KalProgram.Empty;

    public void SetProgram(KalProgram program) => _session.SetKalProgram(_vessel, _partId, program);

    public IReadOnlyList<KalTargetPart> Targets => _session.GetKalTargets(_vessel);

    public IReadOnlyList<string> Mirrors(string partId) => new[] { partId };

    public double InitialValue(KalTargetPart part, KalField field) => _session.KalFieldValue(_vessel, part.PartId, field);

    public bool CanPlay => _vessel == DemoFreePlaySession.PrimaryVesselIndex;

    public KalInfo? Info => _session.GetKalInfo(_vessel, _partId);

    public void Command(string actionId) => _session.ExecuteAction(_vessel, _partId, actionId);

    public void Seek(double time) => _session.ChangeKalState(_vessel, _partId, s => KalPlayback.Seek(s, time));
}
