// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Mods.Fixtures;

if (args.Length != 1)
{
    Console.Error.WriteLine("usage: Periapsis.Mods.Fixtures <output dir>");
    return 2;
}
var written = ModFixtures.Write(args[0]);
Console.WriteLine(written);
return 0;
