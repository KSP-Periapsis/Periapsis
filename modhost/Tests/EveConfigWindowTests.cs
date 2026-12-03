// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.ModHost.Native.Game;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2020: the visual enhancements mod's config editor. Its managers read their configs with <c>GameDatabase.GetConfigs(type)</c> and build each
/// config's file name from <c>UrlConfig.parent.url</c>; the host gave a config no parent, so the editor threw and listed nothing ("No config!"). Its body
/// selector also calls <c>PlanetariumCamera.SetTarget(string)</c>, which the stand-in lacked. The tests hold the host's answers to those calls.
/// </summary>
[Collection("NativeWorld")]
public sealed class EveConfigWindowTests
{
    [Fact]
    public void A_config_given_by_type_has_its_file_as_parent_so_its_url_is_the_path_without_the_node_name()
    {
        GameHooks.DatabaseConfigs = type => type == "PQS_MANAGER"
            ? new List<(string Url, ConfigNode Node)> { ("BoulderCo/pqs/PQS_MANAGER", new ConfigNode("PQS_MANAGER")) }
            : new List<(string Url, ConfigNode Node)>();
        try
        {
            var configs = GameDatabase.Instance.GetConfigs("PQS_MANAGER");

            var config = Assert.Single(configs);
            Assert.Equal("BoulderCo/pqs/PQS_MANAGER", config.url);
            Assert.NotNull(config.parent);
            Assert.Equal("BoulderCo/pqs", config.parent.url);
            Assert.Equal("pqs", config.parent.name);
            Assert.Empty(GameDatabase.Instance.GetConfigs("EVE_CLOUDS"));
        }
        finally
        {
            GameHooks.DatabaseConfigs = null;
        }
    }

    [Fact]
    public void Two_configs_of_one_file_share_its_parent()
    {
        GameHooks.DatabaseConfigs = type => type == "EVE_CLOUDS"
            ? new List<(string Url, ConfigNode Node)>
            {
                ("BoulderCo/Atmosphere/clouds/EVE_CLOUDS", new ConfigNode("EVE_CLOUDS")),
                ("BoulderCo/Atmosphere/clouds/EVE_CLOUDS", new ConfigNode("EVE_CLOUDS")),
            }
            : new List<(string Url, ConfigNode Node)>();
        try
        {
            var configs = GameDatabase.Instance.GetConfigs("EVE_CLOUDS");

            Assert.Equal(2, configs.Length);
            Assert.Same(configs[0].parent, configs[1].parent);
            Assert.Equal("BoulderCo/Atmosphere/clouds", configs[0].parent.url);
        }
        finally
        {
            GameHooks.DatabaseConfigs = null;
        }
    }

    [Fact]
    public void The_map_camera_takes_a_body_name_without_throwing()
    {
        var camera = new GameObject("PlanetariumCamera").AddComponent<PlanetariumCamera>();

        Assert.Equal(0, camera.SetTarget("Kerbin"));
    }
}
