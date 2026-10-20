// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Newtonsoft.Json;

namespace Periapsis.Sim.Career;

/// <summary>
/// Loads and saves a game's <see cref="CareerState"/> as <c>career.json</c> in the game folder (plan 402). A missing, empty or unreadable file reads as an empty state (a sandbox game
/// has none, and a damaged file must not stop the game from starting); a write goes through a temporary file so a crash never leaves half a file.
/// </summary>
public static class CareerStore
{
    /// <summary>The file name, beside <c>game.json</c>.</summary>
    public const string FileName = "career.json";

    private static readonly JsonSerializerSettings Settings = new()
    {
        Formatting = Formatting.Indented,
        NullValueHandling = NullValueHandling.Ignore,
    };

    /// <summary>The path of the file in the game folder <paramref name="gameDirectory"/>.</summary>
    public static string PathIn(string gameDirectory) => Path.Combine(gameDirectory, FileName);

    /// <summary>True when the game folder has a <c>career.json</c>.</summary>
    public static bool Exists(string gameDirectory) => File.Exists(PathIn(gameDirectory));

    /// <summary>The stored state, or an empty one when the file is missing or cannot be read (<paramref name="error"/> says why in the second case).</summary>
    public static CareerState Load(string gameDirectory, out string? error)
    {
        error = null;
        var path = PathIn(gameDirectory);
        if (!File.Exists(path))
            return CareerState.Empty();
        try
        {
            return JsonConvert.DeserializeObject<CareerState>(File.ReadAllText(path), Settings) ?? CareerState.Empty();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return CareerState.Empty();
        }
    }

    /// <summary>The stored state, or an empty one (as <see cref="Load(string, out string?)"/>, without the reason).</summary>
    public static CareerState Load(string gameDirectory) => Load(gameDirectory, out _);

    /// <summary>Writes the state to the game folder (the folder must exist).</summary>
    public static void Save(string gameDirectory, CareerState state)
    {
        var path = PathIn(gameDirectory);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonConvert.SerializeObject(state, Settings));
        if (File.Exists(path))
            File.Replace(tmp, path, null);
        else
            File.Move(tmp, path);
    }
}
