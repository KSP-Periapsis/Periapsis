// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2139: <see cref="NativeModuleProvider.KisFlightIl"/> is an opt-in reader of a loaded mod's IL. It uses no instance state, so the test builds the
/// provider without its constructor (which needs an install). With no KIS assembly loaded, or a type that the assembly does not have, it reports the name it
/// could not find and throws nothing. The test's own check is that the message names the type it was asked for.
/// </summary>
[Collection("NativeWorld")]
public sealed class KisIlReaderTests
{
    [Fact]
    public void A_missing_type_is_reported_by_name_and_nothing_is_thrown()
    {
        var provider = (NativeModuleProvider)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(NativeModuleProvider));
        var text = provider.KisFlightIl("KIS.NoSuchTypeForReaderTest", "NoSuchMethod");
        Assert.Contains("no type KIS.NoSuchTypeForReaderTest", text);
    }
}
