// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

// Plan 1835: the typed function pointer the collections library returns from BurstCompiler.CompileFunctionPointer (modsigs: FunctionPointer`1 with
// ctor(IntPtr), get_Value() and get_Invoke()). Nothing is compiled, so Invoke is the null delegate and Value is the pointer it was made with.
namespace Unity.Burst
{
    public struct FunctionPointer<T> where T : class
    {
        private readonly IntPtr _value;

        public FunctionPointer(IntPtr ptr)
        {
            _value = ptr;
        }

        public IntPtr Value => _value;

        public T Invoke => null;
    }
}
