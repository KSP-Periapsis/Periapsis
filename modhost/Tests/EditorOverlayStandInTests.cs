// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using KSP.UI.Screens;
using UnityEngine.UI;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1839: KerbalEngineer's <c>BuildOverlayPartInfo.Update</c> runs every frame in the editor and reads <c>EditorPanels.Instance.IsMouseOver()</c>
/// and <c>StageManager.Instance.scrollRect</c>. Both <c>Instance</c> members were null in the stand-in, so each frame threw a null reference.
/// </summary>
[Collection("NativeWorld")]
public sealed class EditorOverlayStandInTests
{
    [Fact]
    public void Stage_manager_instance_exists_with_a_scroll_rect_that_mods_can_attach_to()
    {
        var stages = StageManager.Instance;

        Assert.NotNull(stages);
        Assert.Same(stages, StageManager.Instance);
        Assert.NotNull(stages.scrollRect);
        Assert.Same(stages.scrollRect, stages.scrollRect.gameObject.AddOrGetComponent<ScrollRect>());
        var image = stages.scrollRect.gameObject.AddOrGetComponent<Image>();
        Assert.NotNull(image);
        Assert.Same(image, stages.scrollRect.gameObject.AddOrGetComponent<Image>());
    }

    [Fact]
    public void Editor_panels_instance_exists_and_the_pointer_is_never_over_it_in_the_stand_in()
    {
        var panels = EditorPanels.Instance;

        Assert.NotNull(panels);
        Assert.Same(panels, EditorPanels.Instance);
        Assert.False(panels.IsMouseOver());
    }
}
