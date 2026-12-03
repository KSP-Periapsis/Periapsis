// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Reflection.Emit;

// Plan 1648: the patching library's instruction type, as the community fixes' transpiler classes name it (modsigs: HarmonyLib.CodeInstruction with the
// fields opcode, operand, labels and the constructor (OpCode, object)). No transpiler runs here (plan 1635 applies no patch); the type exists so those
// classes load.
namespace HarmonyLib
{
    public class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public List<Label> labels = new List<Label>();

        public CodeInstruction(OpCode opcode, object operand = null)
        {
            this.opcode = opcode;
            this.operand = operand;
        }
    }
}
