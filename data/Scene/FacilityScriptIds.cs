// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// ScriptId data literals for facility-related MonoBehaviours (docs/17 §2, §5).
/// Each value is cited to its spec section. These are byte-match targets a loader must recognise.
/// </summary>
internal static class FacilityScriptIds
{
    /// <summary>
    /// Facility upgrade controller — holds the three tier-prefab PPtrs and the Facility child reference
    /// (docs/17 §5.1). 18 instances corpus-wide (9 real + 9 stubs in level scenes).
    /// </summary>
    public static readonly byte[] FacilityUpgrade = HexToBytes("842C23C19809C203793975D1088363E6");

    /// <summary>
    /// Non-upgradable structure controller — same shape as <see cref="FacilityUpgrade"/> but for
    /// FlagPole and Crawlerway (docs/17 §5.1). 12 instances corpus-wide.
    /// </summary>
    public static readonly byte[] NonUpgradableStructure = HexToBytes("1DA4B41FE0597984FB842C97BEA785A4");

    /// <summary>
    /// Static surface object placement — carries a float32 direction vector for the site's surface
    /// position (docs/17 §3.1). 45 instances corpus-wide.
    /// </summary>
    public static readonly byte[] StaticObjectPlacement = HexToBytes("0C1973EC2A24A94F288A1D3586AE9978");

    /// <summary>
    /// Named surface location — carries display name and localization key (docs/17 §2.3).
    /// 8 instances corpus-wide, 7 on the home body.
    /// </summary>
    public static readonly byte[] NamedLocation = HexToBytes("6A102EB8F4CA19603AA13FC80EF65F8A");

    /// <summary>
    /// Generic prefab instantiation / wreck spawner (docs/17 §2.4). 77 instances corpus-wide;
    /// only 1 is the space-centre's link to the prefab template.
    /// </summary>
    public static readonly byte[] PrefabInstantiation = HexToBytes("126E5F3BDECDFC43F54B991C067D87ED");

    /// <summary>netstandard2.1-compatible hex string to byte array converter.</summary>
    private static byte[] HexToBytes(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] = System.Convert.ToByte(hex.Substring(i * 2, 2), 16);
        return bytes;
    }
}
