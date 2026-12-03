// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Gui;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2139: the engine's <c>Event.current</c> outside a GUI pass carries the head's pointer. A mod's hover test read from Update (KIS's over-window check
/// reads <c>Event.current.mousePosition</c>) saw the input pass's reset (-1, -1) after every press, so a release over an open window was taken as over the
/// world. Negative control: the first assertion is the reset itself (what the input pass gives its windows); the test fails if the pass leaves that value
/// behind, which is what the pre-fix stub did.
/// </summary>
[Collection("NativeWorld")]
public sealed class GuiPointerBetweenPassesTests
{
    [Fact]
    public void An_input_pass_resets_the_windows_event_and_the_pointer_is_back_after_it()
    {
        var before = GuiRecorder.PointerTopLeft;
        try
        {
            GuiRecorder.PublishPointer(855f, 420f);
            GuiRecorder.BeginPass(EventType.MouseDown);
            // Negative control: inside an input pass the windows see the reset, not the pointer (a control does not take a press meant for another).
            Assert.Equal(new Vector2(-1f, -1f), Event.current.mousePosition);
            GuiRecorder.EndPass();
            // The fix: between passes the ambient event is the pointer, so a hover test read from Update reads where the pointer is.
            Assert.Equal(new Vector2(855f, 420f), Event.current.mousePosition);
        }
        finally
        {
            GuiRecorder.PublishPointer(before.x, before.y);
        }
    }

    [Fact]
    public void A_later_publish_moves_the_position_a_hover_read_sees()
    {
        var before = GuiRecorder.PointerTopLeft;
        try
        {
            GuiRecorder.PublishPointer(647f, 95f);
            Assert.Equal(new Vector2(647f, 95f), Event.current.mousePosition);
        }
        finally
        {
            GuiRecorder.PublishPointer(before.x, before.y);
        }
    }
}
