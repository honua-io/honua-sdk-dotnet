// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace Honua.Sdk.Scenes;

// Tells the words, numbers and dates of a sentence from the random text of a credential.
internal static partial class OrdinaryText
{
    private const int MinRandomLength = 8;

    private static readonly FrozenSet<string> WordsAboutCredentials = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "a", "access", "active", "again", "allowed", "already", "an", "and", "are", "auth", "authentication", "authorization", "basic", "bearer",
        "can", "cannot", "closed", "credential", "credentials", "denied", "disabled", "empty", "error", "expired", "expires", "for", "has", "have",
        "header", "headers", "in", "incorrect", "invalid", "is", "key", "keys", "login", "long", "malformed", "may", "missing", "must", "no", "not",
        "null", "of", "only", "or", "please", "realm", "refused", "rejected", "required", "reset", "revoked", "scheme", "session", "sessions",
        "short", "that", "the", "this", "to", "token", "tokens", "too", "unknown", "used", "was", "weak", "with", "wrong", "your");

    public static bool IsAboutCredentials(string word) => WordsAboutCredentials.Contains(word.TrimEnd('.', ',', ';', '!', '?', ':'));

    public static bool IsWords(string text) => Units().Matches(text).All(static unit => Word().IsMatch(unit.Value) && !unit.Value.Any(char.IsDigit));

    public static bool LooksRandom(string text) => text.Length >= MinRandomLength && !IsReadable(text);

    public static IEnumerable<Capture> RandomPartsOf(string text) => Pieces().Matches(text)
        .Where(static piece => !IsAddress(piece.Value))
        .Concat(Pieces().Matches(text).Where(static piece => IsAddress(piece.Value)).SelectMany(piece => SegmentsOf(text, piece)))
        .Where(static part => LooksRandom(part.Value));

    private static IEnumerable<Capture> SegmentsOf(string text, Match address) =>
        Segments().Matches(text, address.Index).TakeWhile(segment => segment.Index < address.Index + address.Length);

    private static bool IsAddress(string piece) => piece is ['/', ..] || piece.Contains("://", StringComparison.Ordinal);

    // The path of a member starts with "$.".
    private static bool IsReadable(string text) =>
        Time().IsMatch(text) || Units().Matches(text is ['$', '.', ..] ? text[1..] : text).All(static unit => Word().IsMatch(unit.Value) || Number().IsMatch(unit.Value));

    // A full stop, a colon or an exclamation mark at the end belongs to the sentence.
    [GeneratedRegex(@"[^\s=,;&?#""'<>()\[\]{}@.:!]+(?:[.:!]+[^\s=,;&?#""'<>()\[\]{}@.:!]+)*", RegexOptions.CultureInvariant)]
    private static partial Regex Pieces();

    [GeneratedRegex(@"[^\s=,;&?#""'<>()\[\]{}@/.:!]+(?:[.:!]+[^\s=,;&?#""'<>()\[\]{}@/.:!]+)*", RegexOptions.CultureInvariant)]
    private static partial Regex Segments();

    // Punctuation, a plus or degree sign and the letters of scripts without case stand between the units.
    [GeneratedRegex(@"[^+°\p{P}\p{Lo}\p{Lm}\p{M}]+", RegexOptions.CultureInvariant)]
    private static partial Regex Units();

    // "scene", "GeoJSONSeq", "MaximumSessionsExceeded", "tilesetJSON", "layer12", "scene3d", "b3dm"
    [GeneratedRegex(@"^(?:(?:\p{L}{1,10}|\p{Lu}{1,30}|\p{Lu}?\p{Ll}{1,30}|\p{Lu}?\p{Ll}{2,30}(?:\p{Lu}\p{Ll}{2,30})*(?:\p{Lu}\p{Ll}|\p{Lu}{1,5})?)(?:\d{1,4}\p{L}?)?|\p{Ll}\d\p{Ll}{2})$", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    // "2024", "1000ms", "64MB", "3D", "1st", "30seconds", "1920x1080" and milliseconds since 1970
    [GeneratedRegex(@"^(?:\d{1,13}|\d{1,10}(?:[kmg]?b|[kmn]?[ms]|[dhx]|min|px|st|nd|rd|th)|\d{1,4}\p{L}|\d{1,2}\p{L}{3,12}|\d{1,5}x\d{1,5})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    [GeneratedRegex(@"^\d{4}-\d\d-\d\dT[\d:.]+(?:Z|[+-]\d\d:?\d\d)?\p{P}*$", RegexOptions.CultureInvariant)]
    private static partial Regex Time();
}
