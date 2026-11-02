// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

public partial class Boot
{
    private ContractDialogHost? _contractDialogs;

    /// <summary>Plan 1417: shows the story dialogs configured contracts have raised (accepted in the space centre, a parameter met in flight), one after another.</summary>
    private void PumpContractDialogs()
    {
        if (_session is null)
            return;
        var raised = _session.TakeContractDialogs();
        if (raised.Count > 0)
            ShowContractDialogs(raised);
    }

    /// <summary>The window of the story dialog being shown, or null (the harness reads it).</summary>
    public ContractDialogWindow? OpenContractDialog => _contractDialogs?.Open;

    /// <summary>Queues dialogs for the screen.</summary>
    public void ShowContractDialogs(System.Collections.Generic.IReadOnlyList<Periapsis.Sim.Contracts.Config.ContractDialog> raised)
    {
        if (_contractDialogs is null || !IsInstanceValid(_contractDialogs))
        {
            _contractDialogs = new ContractDialogHost(_installRoot);
            AddChild(_contractDialogs);
        }
        _contractDialogs.Enqueue(raised);
    }
}
