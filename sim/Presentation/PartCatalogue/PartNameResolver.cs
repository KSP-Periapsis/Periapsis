// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Localization;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Resolves a catalogue <see cref="PartDefinition"/> to a human-readable display name
/// (docs/plans/017d-enhanced-part-catalogue.md §1).
///
/// A part's <c>title</c> is a localization key (e.g. <c>#autoLOC_500442</c>) in stock content;
/// the shipped <c>LocalizationDictionary</c> maps that key to the display string
/// ("Mk1-2 Pod"). Some parts (or modded parts) ship a literal title instead, or no title at all —
/// in that case fall back to the part's <c>Name</c> (type id).
///
/// The rules, in priority order:
/// <list type="number">
///   <item><c>DisplayName</c> (from <c>title</c>) is non-empty, starts with <c>#</c>, and the
///     dictionary resolves it → the resolved string.</item>
///   <item>Otherwise, if <c>DisplayName</c> is non-empty → it as-is (literal title).</item>
///   <item>Otherwise → <c>PartName</c> (type id, e.g. <c>mk1pod_v2</c>).</item>
/// </list>
///
/// Zero Unity types — pure data mapping over <see cref="PartDefinition"/> and
/// <see cref="LocalizationDictionary"/>, so it is unit-testable headlessly (ADR-002: <c>sim/</c>
/// has no <c>UnityEngine</c>).
/// </summary>
public static class PartNameResolver
{
    /// <summary>
    /// The language tag used to resolve stock keys. The shipped dictionary only ships <c>en-us</c>
    /// (01 §4.4 / 10 §5); pass a different tag when a modded dictionary adds one.
    /// </summary>
    public static string DefaultLanguage => LocalizationDictionary.ActiveLanguage;

    /// <summary>
    /// Resolve <paramref name="part"/> to its display name per the class rules.
    /// <paramref name="localization"/> may be <c>null</c> — every lookup then falls through to
    /// the literal-title or part-name fallback. Never returns null/empty.
    /// </summary>
    public static string ResolveDisplayName(
        PartDefinition part,
        LocalizationDictionary? localization = null,
        string? language = null)
    {
        language ??= DefaultLanguage;
        if (part is null)
            throw new ArgumentNullException(nameof(part));

        var display = part.Title;

        // Rule 1 — localization reference that the dictionary actually resolves.
        // LocalizationDictionary.Resolve returns the *key itself* when the key is missing, so we
        // gate on KeyExists first to implement the acceptance criterion: "falls back to PartName
        // when the dictionary does not resolve the reference".
        if (!string.IsNullOrEmpty(display) && display[0] == '#' && localization is not null
            && LocalizationDictionary.IsAutoLocReference(display) && localization.KeyExists(language, display))
        {
            var resolved = localization.Resolve(language, display);
            if (!string.IsNullOrWhiteSpace(resolved))
                return resolved;
        }

        // Rule 2 — literal title (modded parts often ship plain-text titles, not a #autoLOC key).
        if (!string.IsNullOrEmpty(display) && display[0] != '#')
            return display;

        // Rule 3 — type id (covers no title, or a #autoLOC key the dictionary did not resolve).
        return part.Name;
    }

    /// <summary>
    /// Plan 1517: the part's config <c>description</c>, localised as the title is (a key the dictionary resolves, or a literal text); null when the part has none
    /// or the key does not resolve (a key is never shown as text).
    /// </summary>
    public static string? ResolveDescription(PartDefinition part, LocalizationDictionary? localization = null, string? language = null)
    {
        if (part is null)
            throw new ArgumentNullException(nameof(part));
        language ??= DefaultLanguage;
        var values = part.SourceNode.GetValues("description");
        var raw = values.Count > 0 ? values[0]?.Trim() : null;
        if (string.IsNullOrEmpty(raw))
            return null;
        if (raw[0] == '#')
        {
            if (localization is null || !LocalizationDictionary.IsAutoLocReference(raw) || !localization.KeyExists(language, raw))
                return null;
            raw = localization.Resolve(language, raw)?.Trim();
            return string.IsNullOrEmpty(raw) ? null : raw;
        }
        return raw;
    }
}