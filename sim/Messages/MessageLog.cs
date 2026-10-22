// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;

namespace Periapsis.Sim.Messages;

/// <summary>What a message is about (plan 364): the head shows a different icon for each. Contract and Science are hooks: nothing posts them yet.</summary>
public enum MessageCategory
{
    /// <summary>Anything that fits no other category.</summary>
    General,

    /// <summary>A vessel was recovered, terminated, destroyed or removed.</summary>
    Vessel,

    /// <summary>A person was lost, went missing or is back in the roster.</summary>
    Crew,

    /// <summary>A contract was offered, completed or failed (hook for the career mode; nothing posts it yet).</summary>
    Contract,

    /// <summary>A science result or a technology step (hook; nothing posts it yet).</summary>
    Science,
}

/// <summary>How much a message matters (plan 364): the head tints the icon with it.</summary>
public enum MessageSeverity
{
    /// <summary>For information.</summary>
    Info,

    /// <summary>Something went well (a vessel recovered, a person back).</summary>
    Good,

    /// <summary>Something was lost that the player may want to know about.</summary>
    Warning,

    /// <summary>People or a whole vessel were lost.</summary>
    Critical,
}

/// <summary>One entry of the message log (plan 364).</summary>
/// <param name="Id">Unique within the log, rising with each post (the order of the list and the handle of Read and Delete).</param>
/// <param name="UniversalTime">The game's universal time when it was posted (the head shows it as a date).</param>
/// <param name="Category">What it is about.</param>
/// <param name="Severity">How much it matters.</param>
/// <param name="Title">One line.</param>
/// <param name="Body">The detail (may be empty; may span lines).</param>
/// <param name="Read">False until the player has looked at it.</param>
public sealed record GameMessage(long Id, double UniversalTime, MessageCategory Category, MessageSeverity Severity, string Title, string Body, bool Read);

/// <summary>
/// The game's message log (plan 364): what the game tells the player that does not fit a toast, newest first, with a read flag, kept per game (the head writes
/// <see cref="ToCfg"/> into the game's folder, see <c>GameFolder.ReadMessages</c>). Anything may post through <see cref="Post"/>: the session for vessels and crew, and later the
/// career's contracts and the science tree. At most <see cref="Capacity"/> messages are kept; the oldest go first.
/// </summary>
public sealed class MessageLog
{
    private readonly List<GameMessage> _messages = new();
    private long _nextId = 1;

    /// <summary>The most messages kept.</summary>
    public const int Capacity = 200;

    /// <summary>Raised after any change (a post, a read flag, a delete, a clear, a replace).</summary>
    public event Action? Changed;

    /// <summary>How many messages are in the log.</summary>
    public int Count => _messages.Count;

    /// <summary>How many have not been read.</summary>
    public int UnreadCount
    {
        get
        {
            var unread = 0;
            foreach (var message in _messages)
            {
                if (!message.Read)
                    unread++;
            }
            return unread;
        }
    }

    /// <summary>The messages, newest first (a new list each call).</summary>
    public IReadOnlyList<GameMessage> NewestFirst()
    {
        var list = new List<GameMessage>(_messages);
        list.Reverse();
        return list;
    }

    /// <summary>The message with this id, or null.</summary>
    public GameMessage? Find(long id)
    {
        foreach (var message in _messages)
        {
            if (message.Id == id)
                return message;
        }
        return null;
    }

    /// <summary>Posts a new, unread message and returns it. The oldest message goes when the log is over <see cref="Capacity"/>.</summary>
    public GameMessage Post(double universalTime, MessageCategory category, MessageSeverity severity, string title, string body = "")
    {
        var message = new GameMessage(_nextId++, universalTime, category, severity, title ?? "", body ?? "", Read: false);
        _messages.Add(message);
        while (_messages.Count > Capacity)
            _messages.RemoveAt(0);
        Changed?.Invoke();
        return message;
    }

    /// <summary>Marks one message read (or unread); false when there is no such message.</summary>
    public bool SetRead(long id, bool read = true)
    {
        var i = _messages.FindIndex(m => m.Id == id);
        if (i < 0)
            return false;
        if (_messages[i].Read != read)
        {
            _messages[i] = _messages[i] with { Read = read };
            Changed?.Invoke();
        }
        return true;
    }

    /// <summary>Marks every message read; returns how many were unread.</summary>
    public int MarkAllRead()
    {
        var changed = 0;
        for (var i = 0; i < _messages.Count; i++)
        {
            if (_messages[i].Read)
                continue;
            _messages[i] = _messages[i] with { Read = true };
            changed++;
        }
        if (changed > 0)
            Changed?.Invoke();
        return changed;
    }

    /// <summary>Deletes one message; false when there is no such message.</summary>
    public bool Delete(long id)
    {
        var i = _messages.FindIndex(m => m.Id == id);
        if (i < 0)
            return false;
        _messages.RemoveAt(i);
        Changed?.Invoke();
        return true;
    }

    /// <summary>The id of the newest message posted so far (0 before the first).</summary>
    public long LastId => _nextId - 1;

    /// <summary>Plan 519: deletes every message posted after <paramref name="id"/>; returns how many went.</summary>
    public int DeleteAfter(long id)
    {
        var removed = _messages.RemoveAll(m => m.Id > id);
        if (removed > 0)
            Changed?.Invoke();
        return removed;
    }

    /// <summary>Deletes every message (the ids keep rising, so a stale handle never names a later message).</summary>
    public void Clear()
    {
        if (_messages.Count == 0)
            return;
        _messages.Clear();
        Changed?.Invoke();
    }

    /// <summary>Takes <paramref name="other"/>'s messages as this log's own (a game's log loaded from its folder).</summary>
    public void ReplaceWith(MessageLog other)
    {
        _messages.Clear();
        _messages.AddRange(other._messages);
        _nextId = other._nextId;
        Changed?.Invoke();
    }

    // ---- the file ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The file text: one line per message, oldest first, <c>id | ut | category | severity | read | title | body</c> with a backslash, a bar and a line break written as
    /// <c>\\</c>, <c>\p</c> and <c>\n</c>. Numbers use the invariant culture.
    /// </summary>
    public string ToCfg()
    {
        var inv = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        foreach (var m in _messages)
        {
            text.Append(m.Id.ToString(inv)).Append('|').Append(m.UniversalTime.ToString("R", inv)).Append('|').Append(m.Category).Append('|').Append(m.Severity).Append('|')
                .Append(m.Read ? '1' : '0').Append('|').Append(Escape(m.Title)).Append('|').Append(Escape(m.Body)).Append('\n');
        }
        return text.ToString();
    }

    /// <summary>Parses a message file. Lines that do not parse are skipped; null or empty text gives an empty log.</summary>
    public static MessageLog Parse(string? text)
    {
        var log = new MessageLog();
        if (string.IsNullOrEmpty(text))
            return log;
        var inv = CultureInfo.InvariantCulture;
        foreach (var line in text.Split('\n'))
        {
            var parts = line.TrimEnd('\r').Split('|');
            if (parts.Length != 7
                || !long.TryParse(parts[0], NumberStyles.Integer, inv, out var id) || id <= 0
                || !double.TryParse(parts[1], NumberStyles.Float, inv, out var ut) || !double.IsFinite(ut)
                || !Enum.TryParse<MessageCategory>(parts[2], out var category) || !Enum.IsDefined(typeof(MessageCategory), category)
                || !Enum.TryParse<MessageSeverity>(parts[3], out var severity) || !Enum.IsDefined(typeof(MessageSeverity), severity))
                continue;
            if (log.Find(id) is not null)
                continue;
            log._messages.Add(new GameMessage(id, ut, category, severity, Unescape(parts[5]), Unescape(parts[6]), parts[4] == "1"));
            if (id >= log._nextId)
                log._nextId = id + 1;
        }
        log._messages.Sort((a, b) => a.Id.CompareTo(b.Id));
        while (log._messages.Count > Capacity)
            log._messages.RemoveAt(0);
        return log;
    }

    private static string Escape(string text) =>
        text.Replace("\\", "\\\\").Replace("|", "\\p").Replace("\r", "").Replace("\n", "\\n");

    private static string Unescape(string text)
    {
        if (text.IndexOf('\\') < 0)
            return text;
        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\\' || i + 1 >= text.Length)
            {
                result.Append(text[i]);
                continue;
            }
            i++;
            result.Append(text[i] switch { 'n' => '\n', 'p' => '|', '\\' => '\\', var other => other });
        }
        return result.ToString();
    }
}
