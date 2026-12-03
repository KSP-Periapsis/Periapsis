// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.ModHost.Native.Game;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2163: what the game database says about its files. A config the database gave by type has a file whose full path is the mods' root, GameData and the
/// url, so a mod's <c>SaveConfigs</c> (Kerbal Changelog's seen versions, on quit) writes there instead of throwing "The value cannot be an empty string".
/// The tests write only under a temp folder of their own.
/// </summary>
[Collection("NativeWorld")]
public sealed class GameDatabaseFilesTests
{
    [Fact]
    public void A_file_given_by_url_has_a_full_path_under_the_mods_root_and_save_configs_writes_there()
    {
        var temp = Path.Combine(Path.GetTempPath(), "periapsis-tests", "gdb-files-" + System.Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(temp);
        using var restore = ModWriteOverlay.Restoring();
        try
        {
            GameHooks.InstallRoot = temp;
            ModWriteOverlay.ModsRootFor(temp, temp, null);
            GameHooks.DatabaseConfigs = type => new List<(string Url, ConfigNode Node)> { ("ModA/Settings/" + type, new ConfigNode(type)) };

            var config = Assert.Single(GameDatabase.Instance.GetConfigs("SEEN"));
            var file = config.parent;

            Assert.Equal(Path.Combine(Path.GetFullPath(temp), "GameData", "ModA", "Settings.cfg"), Path.GetFullPath(file.fullPath));

            var node = new ConfigNode("SEEN");
            node.AddValue("version", "1.2.3");
            file.configs.Clear();
            file.configs.Add(new UrlDir.UrlConfig(file, node));
            file.SaveConfigs();

            Assert.Contains("version = 1.2.3", File.ReadAllText(file.fullPath));
        }
        finally
        {
            GameHooks.DatabaseConfigs = null;
            Directory.Delete(temp, true);
        }
    }

    private sealed class QuitProbe : UnityEngine.MonoBehaviour
    {
        public readonly List<string> Calls = new();

        private void OnApplicationQuit() => Calls.Add("OnApplicationQuit");

        private void OnDisable() => Calls.Add("OnDisable");

        private void OnDestroy() => Calls.Add("OnDestroy");
    }

    [Fact]
    public void Quitting_sends_on_application_quit_before_on_disable_and_on_destroy_as_the_engine_does()
    {
        var rt = Periapsis.ModHost.Native.Engine.EngineRuntime.Reset();
        var probe = new UnityEngine.GameObject("quit-probe").AddComponent<QuitProbe>();
        rt.Tick(0.02f);

        rt.DisableAll();

        Assert.Equal(new[] { "OnApplicationQuit", "OnDisable", "OnDestroy" }, probe.Calls);
    }

    [Fact]
    public void Walking_the_database_root_lists_every_folder_and_file_once()
    {
        var temp = Path.Combine(Path.GetTempPath(), "periapsis-tests", "gdb-walk-" + System.Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(temp, "ModA", "Sub"));
        File.WriteAllText(Path.Combine(temp, "ModA", "Sub", "a.dds"), "x");
        var stock = GameHooks.StockGameData; // another test's install must not add its stock folders to the root
        GameHooks.StockGameData = null;
        try
        {
            var root = new UrlDir(null, temp, UrlDir.DirectoryType.GameData);

            var files = new List<string>();
            foreach (var f in root.AllFiles)
                files.Add(f.url);
            var directories = new List<string>();
            foreach (var d in root.AllDirectories)
                directories.Add(d.url);

            Assert.Equal(new[] { "ModA/Sub/a" }, files);
            Assert.Single(directories, "ModA");
            // The root's marker child still lists the same folders when it is walked itself (ReStock resolves its urls from it).
            var marker = root.children.Find(c => c.type == UrlDir.DirectoryType.GameData && c.name.Length == 0);
            Assert.NotNull(marker);
            Assert.Equal(new[] { "ModA/Sub/a" }, new List<string>(marker!.AllFiles.Select(f => f.url)));
        }
        finally
        {
            GameHooks.StockGameData = stock;
            Directory.Delete(temp, true);
        }
    }

    [Fact]
    public void A_file_with_no_url_saves_nothing_and_does_not_throw()
    {
        GameHooks.DatabaseConfigs = type => new List<(string Url, ConfigNode Node)> { (type, new ConfigNode(type)) };
        try
        {
            var file = Assert.Single(GameDatabase.Instance.GetConfigs("SEEN")).parent;
            file.SaveConfigs();
            Assert.Equal("", file.fullPath);
        }
        finally
        {
            GameHooks.DatabaseConfigs = null;
        }
    }
}
