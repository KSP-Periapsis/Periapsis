// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Runtime.InteropServices;

// Plan 1835: the compiler's static entry point the mods reference (modsigs of KSPBurst.dll and the collections library: get_IsEnabled,
// CompileFunctionPointer<T>, CompileILPPMethod2, GetILPPMethodFunctionPointer2 and the nested StaticTypeReinitAttribute). Nothing is compiled ahead of
// time here (plan 1648): IsEnabled is false, so a caller takes its managed path, and the compile calls return a null pointer.
namespace Unity.Burst
{
    public static class BurstCompiler
    {
        public static bool IsEnabled => false;

        public static FunctionPointer<T> CompileFunctionPointer<T>(T delegateMethod) where T : class => new FunctionPointer<T>(IntPtr.Zero);

        public static IntPtr CompileILPPMethod2(RuntimeMethodHandle methodHandle) => IntPtr.Zero;

        public static unsafe void* GetILPPMethodFunctionPointer2(IntPtr ilpp, RuntimeMethodHandle methodHandle, RuntimeTypeHandle delegateTypeHandle) => null;

        // Plan 1835: the collections library names it as BurstCompiler/StaticTypeReinitAttribute (a nested type, so its reference has the enclosing type as
        // scope, not a namespace). A marker only.
        [AttributeUsage(AttributeTargets.All)]
        public sealed class StaticTypeReinitAttribute : Attribute
        {
            public StaticTypeReinitAttribute(Type type) { }
        }
    }
}
