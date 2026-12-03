// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1884: a Kopernicus star's light shifter is attached under the body the star names (<c>Sun.sun</c>) before its Start. The spawn attached it to
/// its own star body, which is not always the body the star reads (the sun's load, plan 1879's run: the star's Start threw an index error).
/// </summary>
[Collection("NativeWorld")]
public sealed class KopernicusStarHookTests
{
    [Fact]
    public void Before_start_attaches_the_light_shifter_under_the_body_the_star_names()
    {
        var body = new GameObject("p1884-star-body").AddComponent<CelestialBody>();
        var star = new GameObject("p1884-star").AddComponent<Kopernicus.Components.KopernicusStar>();
        star.sun = body;

        KopernicusStarLight.BeforeStart(star);

        var shifters = body.scaledBody.GetComponentsInChildren<Kopernicus.Components.LightShifter>(true);
        Assert.Single(shifters);
        Assert.Equal(body.bodyName, shifters[0].gameObject.name);
    }

    [Fact]
    public void Before_start_is_idempotent_for_a_body_that_already_holds_a_light_shifter()
    {
        var body = new GameObject("p1884-star-body-2").AddComponent<CelestialBody>();
        var star = new GameObject("p1884-star-2").AddComponent<Kopernicus.Components.KopernicusStar>();
        star.sun = body;

        KopernicusStarLight.BeforeStart(star);
        KopernicusStarLight.BeforeStart(star);

        Assert.Single(body.scaledBody.GetComponentsInChildren<Kopernicus.Components.LightShifter>(true));
    }

    [Fact]
    public void Before_start_leaves_other_behaviours_alone()
    {
        var body = new GameObject("p1884-star-body-3").AddComponent<CelestialBody>();
        var other = new GameObject("p1884-other").AddComponent<Sun>();
        other.sun = body;

        KopernicusStarLight.BeforeStart(other);

        Assert.Empty(body.scaledBody.GetComponentsInChildren<Kopernicus.Components.LightShifter>(true));
    }

    [Fact]
    public void Before_start_with_no_star_body_does_nothing()
    {
        var star = new GameObject("p1884-star-none").AddComponent<Kopernicus.Components.KopernicusStar>();
        star.sun = null;

        KopernicusStarLight.BeforeStart(star);

        Assert.Null(star.sun);
    }

    [Fact]
    public void Adopt_loader_sun_lists_the_loader_scaled_body_with_its_star_component()
    {
        // Plan 1926: the listed Sun (the spawn's) takes the scaled body of the loader's Sun, the one that holds the star component.
        var listed = new GameObject("p1926-listed-sun").AddComponent<CelestialBody>();
        var loader = new GameObject("p1926-loader-sun").AddComponent<CelestialBody>();
        loader.scaledBody.AddComponent<Kopernicus.RuntimeUtility.StarComponent>();
        var loaderScaled = loader.scaledBody;
        var listedScaled = listed.scaledBody;

        var adopted = KopernicusStarLight.AdoptLoaderSun(loader, listed, new[] { typeof(KopernicusStarHookTests).Assembly });

        Assert.True(adopted);
        Assert.Same(loaderScaled, listed.scaledBody);
        Assert.NotSame(listedScaled, listed.scaledBody);
        Assert.NotNull(listed.scaledBody.GetComponent<Kopernicus.RuntimeUtility.StarComponent>());
        Assert.Same(listed, listed.scaledBody.GetComponent<Kopernicus.RuntimeUtility.StarComponent>().CelestialBody);
        Assert.Single(listed.scaledBody.GetComponentsInChildren<Kopernicus.Components.LightShifter>(true));
    }

    [Fact]
    public void Adopt_loader_sun_leaves_the_listed_sun_alone_without_a_star_component_on_the_loader_body()
    {
        var listed = new GameObject("p1926-listed-sun-2").AddComponent<CelestialBody>();
        var loader = new GameObject("p1926-loader-sun-2").AddComponent<CelestialBody>();
        var listedScaled = listed.scaledBody;

        var adopted = KopernicusStarLight.AdoptLoaderSun(loader, listed, new[] { typeof(KopernicusStarHookTests).Assembly });

        Assert.False(adopted);
        Assert.Same(listedScaled, listed.scaledBody);
    }

    [Fact]
    public void Adopt_loader_sun_does_nothing_when_there_is_no_loader_body()
    {
        var listed = new GameObject("p1926-listed-sun-3").AddComponent<CelestialBody>();
        var listedScaled = listed.scaledBody;

        Assert.False(KopernicusStarLight.AdoptLoaderSun(null, listed, new[] { typeof(KopernicusStarHookTests).Assembly }));
        Assert.Same(listedScaled, listed.scaledBody);
    }
}
