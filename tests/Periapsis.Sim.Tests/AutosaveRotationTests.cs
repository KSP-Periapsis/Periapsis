// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Save;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 850: the last three autosaves are kept (persistent, autosave-1, autosave-2), every file of a point moving together, the oldest dropped.</summary>
public class AutosaveRotationTests
{
    private static void Autosave(GameFolder folder, string slug, int number, bool aged = true)
    {
        // The rotation leaves a point written a moment ago in place; age the previous one as an autosave five minutes earlier would be.
        var previous = Path.Combine(folder.GameDirectoryPath(slug), GameFolder.PersistentName + ".sfs");
        // An unaged point is stamped now, not left to the clock: a slow disk or a loaded machine between the previous write and this call
        // (more than AutosaveRotateMinSeconds) made "right after" untrue and the test flaky.
        if (File.Exists(previous))
            File.SetLastWriteTimeUtc(previous, aged ? DateTime.UtcNow.AddMinutes(-5) : DateTime.UtcNow);
        folder.RotateAutosaves(slug);
        folder.WriteSavePoint(slug, GameFolder.PersistentName, "GAME\n{\n// autosave " + number + "\n}\n", new GameSave(number * 100.0, 0, "Flight"));
    }

    [Fact]
    public void Four_autosaves_keep_the_last_three_newest_first_and_drop_the_oldest()
    {
        var root = Path.Combine(Path.GetTempPath(), "periapsis-850-" + Guid.NewGuid().ToString("N"));
        try
        {
            var folder = new GameFolder(root);
            var slug = folder.CreateGame("Rotate", "Sandbox");
            for (var n = 1; n <= 4; n++)
                Autosave(folder, slug, n);

            Assert.Contains("autosave 4", folder.ReadSavePointSfs(slug, GameFolder.PersistentName));
            Assert.Contains("autosave 3", folder.ReadSavePointSfs(slug, GameFolder.Autosave2Name));
            Assert.Contains("autosave 2", folder.ReadSavePointSfs(slug, GameFolder.Autosave3Name));
            var points = folder.ListSavePoints(slug).Where(p => GameFolder.AutosaveNames.Contains(p.Name)).ToList();
            Assert.Equal(3, points.Count);
            Assert.Equal(new[] { 400.0, 300.0, 200.0 }, points.Select(p => p.Meta.UniversalTime).OrderByDescending(u => u).ToArray());
            Assert.Equal(3, Directory.GetFiles(folder.GameDirectoryPath(slug), "*.sfs").Length);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Fact]
    public void A_point_moves_with_its_career_and_message_copies_and_picture()
    {
        var root = Path.Combine(Path.GetTempPath(), "periapsis-850-" + Guid.NewGuid().ToString("N"));
        try
        {
            var folder = new GameFolder(root);
            var slug = folder.CreateGame("Companions", "Sandbox");
            Autosave(folder, slug, 1);
            var dir = folder.GameDirectoryPath(slug);
            File.WriteAllText(Path.Combine(dir, "persistent.career.snap"), "career 1");
            File.WriteAllText(Path.Combine(dir, "persistent.messages.snap"), "messages 1");
            File.WriteAllText(Path.Combine(dir, "persistent.png"), "picture 1");
            Autosave(folder, slug, 2);

            Assert.Equal("career 1", File.ReadAllText(Path.Combine(dir, "autosave-1.career.snap")));
            Assert.Equal("messages 1", File.ReadAllText(Path.Combine(dir, "autosave-1.messages.snap")));
            Assert.Equal("picture 1", File.ReadAllText(Path.Combine(dir, "autosave-1.png")));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Fact]
    public void An_autosave_right_after_another_replaces_it_without_pushing_the_older_ones_down()
    {
        var root = Path.Combine(Path.GetTempPath(), "periapsis-850-" + Guid.NewGuid().ToString("N"));
        try
        {
            var folder = new GameFolder(root);
            var slug = folder.CreateGame("Quick", "Sandbox");
            Autosave(folder, slug, 1);
            Autosave(folder, slug, 2);
            Autosave(folder, slug, 3, aged: false);

            Assert.Contains("autosave 3", folder.ReadSavePointSfs(slug, GameFolder.PersistentName));
            Assert.Contains("autosave 1", folder.ReadSavePointSfs(slug, GameFolder.Autosave2Name));
            Assert.Null(folder.ReadSavePointSfs(slug, GameFolder.Autosave3Name));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Theory]
    [InlineData("autosave-1")]
    [InlineData("autosave-2")]
    [InlineData("persistent")]
    [InlineData("quicksave")]
    public void The_autosave_names_are_reserved(string name) => Assert.True(GameFolder.IsReservedName(name));
}
