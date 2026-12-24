// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace Honua.Sdk.Scenes;

internal readonly partial record struct NamedValue(string Name, string Value)
{
    private static readonly FrozenSet<string> CredentialNames = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "auth", "authorization", "bearer", "credential", "credentials", "jwt", "nonce", "otp", "session", "sid", "sig", "ticket");

    private static readonly string[] PassphraseEndings = ["passphrase", "password", "passwd", "passcode", "pwd", "secret", "pin"];

    private static readonly string[] CredentialEndings = ["token", "tokens", "key", "keys", "cookie", "cookies", "signature"];

    private static readonly FrozenSet<string> Suffixes = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "id", "value", "string", "hash");

    // The last word of a name says what the value is: "accessToken" holds a token and "tokenType" does not.
    public bool NamesCredential => NamesPassphrase
        || (Subject is { } word && (CredentialNames.Contains(word) || EndsWithAny(word, CredentialEndings)));

    public bool NamesPassphrase => Subject is { } word && EndsWithAny(word, PassphraseEndings);

    private string? Subject => Words().Matches(Name).Select(static word => word.Value).Reverse().SkipWhile(Suffixes.Contains).FirstOrDefault();

    private static bool EndsWithAny(string word, string[] endings) =>
        endings.Any(ending => word.EndsWith(ending, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"\p{Lu}?\p{Ll}+|\p{Lu}+(?!\p{Ll})")]
    private static partial Regex Words();
}

// Finds the credentials in a sentence: those the caller knows, and those that the sentence itself presents as one.
internal sealed partial class SceneCredentialMask
{
    // A shorter value is no credential, and removing it would only damage the sentence.
    private const int MinCredentialLength = 4;
    private const int MinCredentialPartLength = 8;
    private const int MaxOrdinaryWordLength = 20;

    private static readonly char[] PartSeparators = [' ', '\t', '\r', '\n', '=', ';', ',', '&', '?', '#', '"', '\'', '(', ')', '[', ']', '{', '}', '<', '>'];

    // Words that follow "Bearer" or "token:" in a sentence about a credential.
    private static readonly FrozenSet<string> WordsAboutCredentials = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "token", "tokens", "key", "keys", "scheme", "header", "headers", "auth", "authentication", "authorization", "credential", "credentials",
        "bearer", "basic", "is", "was", "are", "has", "not", "no", "must", "cannot", "can", "may", "and", "or", "for", "in", "of", "to", "with",
        "the", "a", "an", "this", "that", "your", "only", "expired", "invalid", "malformed", "missing", "required", "revoked", "refused",
        "rejected", "unknown", "realm", "error");

    private readonly Regex? _known;

    public SceneCredentialMask(IEnumerable<NamedValue> leftOut)
    {
        var patterns = leftOut
            .SelectMany(CredentialsIn)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(static value => value.Length)
            .Select(PatternOf)
            .ToArray();
        _known = patterns.Length == 0 ? null : new Regex(string.Join('|', patterns), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public string Hide(string sentence)
    {
        var text = UnescapedText.Of(sentence);
        return text.Hide((_known?.Matches(text.Text) ?? Enumerable.Empty<Match>()).Concat(PresentedCredentials(text.Text)));
    }

    // The sentence can repeat a credential without the scheme, the name or the attributes that stand around it in the value.
    private static IEnumerable<string> CredentialsIn(NamedValue leftOut)
    {
        var value = UnescapedText.Of(leftOut.Value).Text.Trim();
        var parts = value.Split(PartSeparators, StringSplitOptions.RemoveEmptyEntries).Where(static part => part.Length >= MinCredentialPartLength);
        return leftOut.NamesCredential
            ? parts.Concat(new[] { value }.Where(static whole => whole.Length >= MinCredentialLength))
            : parts.Where(LooksRandom);
    }

    // Letters alone can be part of an ordinary word, which stays readable.
    private static string PatternOf(string credential) => credential.Length < MinCredentialPartLength && credential.All(char.IsLetter)
        ? $@"(?<!\p{{L}}){Regex.Escape(credential)}(?!\p{{L}})"
        : Regex.Escape(credential);

    private static IEnumerable<Capture> PresentedCredentials(string text) =>
        Schemes().Matches(text).Where(FollowsAsCredential).Select(static match => match.Groups["value"])
            .Concat(Assignments().Matches(text).Where(IsCredential).Select(static match => match.Groups["value"]))
            .Concat(WebTokens().Matches(text));

    private static bool IsCredential(Match assignment)
    {
        var (name, value) = (assignment.Groups["name"].Value, assignment.Groups["value"].Value);
        var named = new NamedValue(name, value);
        if (!named.NamesCredential)
        {
            return LooksRandom(value);
        }

        var isProse = assignment.Groups["prose"].Success && !named.NamesPassphrase;
        return !IsAboutCredentials(value) && !(isProse && IsOrdinaryWord(value));
    }

    // "Basic" and "Digest" are ordinary words too.
    private static bool FollowsAsCredential(Match scheme)
    {
        var value = scheme.Groups["value"].Value;
        return scheme.Groups["bearer"].Success ? !IsAboutCredentials(value) : LooksRandom(value);
    }

    private static bool IsAboutCredentials(string value) => WordsAboutCredentials.Contains(value.TrimEnd('.', '!', '?', ':'));

    private static bool LooksRandom(string part) => part.Length >= MinCredentialPartLength
        && !IsOrdinaryWord(part) && !(part.Contains('/', StringComparison.Ordinal) && OrdinaryWords().IsMatch(part));

    private static bool IsOrdinaryWord(string part) => part.Length < MaxOrdinaryWordLength && OrdinaryWords().IsMatch(part);

    [GeneratedRegex(@"\b(?:(?<bearer>Bearer)|Basic|Digest|ApiKey)[\s:]+(?<value>[^\s,;""'<>()\[\]{}]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Schemes();

    [GeneratedRegex(@"(?<![\p{L}\p{N}_.\-])(?<name>[\p{L}\p{N}_.\-]+)(?:(?<prose>:\s+)|[""']?\s*[=:]\s*[""']?)(?!//)(?<value>[^\s,;&#""'<>()\[\]{}]+)", RegexOptions.CultureInvariant)]
    private static partial Regex Assignments();

    [GeneratedRegex(@"\beyJ[\w\-]+(?:\.[\w\-]*)*", RegexOptions.CultureInvariant)]
    private static partial Regex WebTokens();

    [GeneratedRegex(@"^(?:\p{Lu}+|\p{Lo}+|\p{Lu}?\p{Ll}+|\p{Ll}{3,}(?:\p{Lu}\p{Ll}+)+)?(?:[-'’._:/](?:\p{Lu}+|\p{Lo}+|\p{Lu}?\p{Ll}+|\p{Ll}{3,}(?:\p{Lu}\p{Ll}+)+)?)*$", RegexOptions.CultureInvariant)]
    private static partial Regex OrdinaryWords();
}
