// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Periapsis.Sim.Updates;

/// <summary>
/// The <c>channel.json</c> an experimental channel's release carries (plan 1602): what the picker shows about the channel. Display data only, English only, every text capped in length: nothing
/// in it is executed or trusted for an install. <see cref="Listed"/> decides whether the picker shows the channel without its code being typed (false when the field is missing);
/// <see cref="Successor"/> is only ever <c>stable</c> or <c>dev</c>.
/// </summary>
public sealed record ChannelInfo(string Id, string Title, string Description, string Engine, string Notes, bool Ended, string Successor, bool Listed)
{
    public const int MaxTitle = 60;
    public const int MaxDescription = 400;
    public const int MaxEngine = 80;
    public const int MaxNotes = 600;

    /// <summary>The longest <c>channel.json</c> read; a bigger file is not parsed.</summary>
    public const int MaxFileLength = 16 * 1024;

    /// <summary>Parses the file; null for malformed JSON, a non-object, a missing or malformed <c>id</c>, or a reserved id.</summary>
    public static ChannelInfo? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json!.Length > MaxFileLength)
            return null;
        JObject obj;
        try
        {
            obj = JObject.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
        var id = Text(obj, "id", 64).ToLowerInvariant();
        if (!UpdateChannelId.IsExperimental(id))
            return null;
        var title = Text(obj, "title", MaxTitle);
        var successor = Text(obj, "successor", 16).ToLowerInvariant();
        return new ChannelInfo(
            id, title.Length > 0 ? title : id, Text(obj, "description", MaxDescription), Text(obj, "engine", MaxEngine), Text(obj, "notes", MaxNotes),
            Flag(obj, "ended"), successor == UpdateChannelId.Dev ? UpdateChannelId.Dev : UpdateChannelId.Stable, Flag(obj, "listed"));
    }

    private static string Text(JObject obj, string name, int max)
    {
        if (obj[name] is not JValue { Type: JTokenType.String } value)
            return "";
        var text = (value.Value<string>() ?? "").Replace("\r\n", "\n").Trim();
        // Control characters other than a newline are dropped: the text is shown as a label.
        var clean = new string(text.Where(c => c == '\n' || !char.IsControl(c)).ToArray());
        return clean.Length > max ? clean.Substring(0, max).TrimEnd() + "..." : clean;
    }

    private static bool Flag(JObject obj, string name) => obj[name] is JValue { Type: JTokenType.Boolean } v && v.Value<bool>();
}
