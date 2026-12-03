// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.ModHost.Native.Engine;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1879: a wrapper exception thrown without its inner one (Kopernicus's "Failed to load Body") is logged with the first-chance exception it wraps,
/// so the throw site of the null reference is in the log.
/// </summary>
[Collection("NativeWorld")]
public sealed class WrappedExceptionsTests
{
    private static void P1879NullMember(object? value) => _ = value!.GetHashCode();

    private static Exception CaughtFrom(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            return e;
        }
        throw new InvalidOperationException("the action did not throw");
    }

    [Fact]
    public void Wrapper_without_an_inner_exception_is_described_with_the_exception_its_message_ends_with()
    {
        WrappedExceptions.Install();
        var inner = CaughtFrom(() => P1879NullMember(null));
        // The shape Kopernicus's loader throws: the inner's message, no InnerException.
        var wrapper = new Exception("Failed to load Body: Squad/Sun: " + inner.Message);
        var text = WrappedExceptions.Describe(wrapper);
        Assert.Contains("NullReferenceException", text);
        Assert.Contains("P1879NullMember", text);
        Assert.Contains("IL 0x", text);
    }

    [Fact]
    public void Wrapper_with_an_inner_exception_needs_no_description()
    {
        WrappedExceptions.Install();
        var inner = CaughtFrom(() => P1879NullMember(null));
        Assert.Equal("", WrappedExceptions.Describe(new Exception("Failed to load Body: Squad/Sun: " + inner.Message, inner)));
    }

    [Fact]
    public void Wrapper_whose_message_matches_no_recent_exception_gets_no_description()
    {
        WrappedExceptions.Install();
        Assert.Equal("", WrappedExceptions.Describe(new Exception("Failed to load Body: Squad/Sun: a message no exception in this test ever had 1879")));
    }

    [Fact]
    public void Logged_wrapper_carries_the_cause_into_the_engine_log()
    {
        WrappedExceptions.Install();
        var runtime = EngineRuntime.Reset();
        var inner = CaughtFrom(() => P1879NullMember(null));
        Debug.LogException(new Exception("Failed to load Body: Squad/Sun: " + inner.Message));
        var (kind, text) = runtime.Log[^1];
        Assert.Equal(LogKind.Error, kind);
        Assert.StartsWith("System.Exception: Failed to load Body: Squad/Sun:", text, StringComparison.Ordinal);
        Assert.Contains("NullReferenceException", text);
        Assert.Contains("P1879NullMember", text);
    }
}
