// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.ModHost.Native.Engine;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1948: a message is sent through a delegate made once per (type, message), not by reflection on each call. The delegate must reach the same method
/// the reflection call reached, private ones included, and an exception it throws must reach the caller as the method's own exception.
/// </summary>
[Collection("NativeWorld")]
public sealed class MessageInvokerTests
{
    private class Probe : MonoBehaviour
    {
        public int Updates;

        private void Update() => Updates++;

        public void Explode() => throw new InvalidOperationException("boom");

        public void Takes(int value) => Updates += value;

        public static void Shared() { }
    }

    private sealed class ChildProbe : Probe
    {
    }

    [Fact]
    public void A_private_message_is_called_through_its_delegate_on_the_behaviour_and_on_a_subclass()
    {
        var probe = new GameObject("probe").AddComponent<Probe>();
        var method = MessageCache.Find(typeof(Probe), "Update");
        var invoker = MessageCache.InvokerOf(method);
        Assert.NotNull(invoker);
        invoker!(probe);
        invoker(probe);
        Assert.Equal(2, probe.Updates);

        var child = new GameObject("child").AddComponent<ChildProbe>();
        var childInvoker = MessageCache.InvokerOf(MessageCache.Find(typeof(ChildProbe), "Update"));
        childInvoker!(child);
        Assert.Equal(1, child.Updates);
    }

    [Fact]
    public void A_method_with_arguments_has_no_delegate_form_and_keeps_the_reflection_path()
    {
        Assert.Null(MessageCache.InvokerOf(typeof(Probe).GetMethod(nameof(Probe.Takes))));
        Assert.Null(MessageCache.InvokerOf(typeof(Probe).GetMethod(nameof(Probe.Shared))));
        Assert.Null(MessageCache.InvokerOf(null));
    }

    [Fact]
    public void An_exception_thrown_through_the_delegate_is_the_methods_own_exception()
    {
        var probe = new GameObject("explode").AddComponent<Probe>();
        var invoker = MessageCache.InvokerOf(MessageCache.Find(typeof(Probe), "Explode"));
        Assert.NotNull(invoker);
        InvalidOperationException? thrown = null;
        try
        {
            invoker!(probe);
        }
        catch (InvalidOperationException e)
        {
            thrown = e;
        }
        Assert.NotNull(thrown);
        Assert.Equal("boom", thrown!.Message);
    }
}
