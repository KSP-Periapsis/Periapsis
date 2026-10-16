// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Something in the staging column that can be picked up (plan 275): a part chip or a stage card's header. It carries a payload (a string the drop zone reads) and shows
/// a small label under the cursor while dragged. It takes the press (so the drag starts here and not on the card behind it) and hands a drop over it on to the
/// <see cref="StagingDropZone"/> it sits in.
/// </summary>
public sealed partial class StagingDragSource : PanelContainer
{
    /// <summary>How many drags the engine started on sources of this kind (the harness reads it to tell a drag that began from one that never did).</summary>
    public static int DragsStarted { get; private set; }

    private readonly string _payload;
    private readonly string _preview;

    /// <param name="payload">What a drop zone reads: <c>part:&lt;entry id&gt;</c> or <c>stage:&lt;raw index&gt;</c>.</param>
    /// <param name="preview">The text shown under the cursor while dragged.</param>
    public StagingDragSource(string payload, string preview)
    {
        _payload = payload;
        _preview = preview;
        MouseFilter = MouseFilterEnum.Stop;
    }

    private StagingDropZone? Zone()
    {
        for (var node = GetParent(); node is not null; node = node.GetParent())
        {
            if (node is StagingDropZone zone)
                return zone;
        }
        return null;
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data) => Zone()?._CanDropData(atPosition, data) ?? false;

    public override void _DropData(Vector2 atPosition, Variant data) => Zone()?._DropData(atPosition, data);

    /// <summary>The payload (the harness reads it).</summary>
    public string Payload => _payload;

    public override Variant _GetDragData(Vector2 atPosition)
    {
        DragsStarted++;
        var label = UiKit.Text(_preview, UiTheme.FontBody);
        var pill = UiKit.Panel(label, active: true);
        pill.MouseFilter = MouseFilterEnum.Ignore;
        SetDragPreview(pill);
        return _payload;
    }
}
