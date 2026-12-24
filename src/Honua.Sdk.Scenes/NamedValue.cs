// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace Honua.Sdk.Scenes;

internal readonly partial record struct NamedValue(string Name, string Value)
{
    private static readonly FrozenSet<string> CredentialNames = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "assertion", "auth", "authorization", "bearer", "credential", "credentials", "csrf", "grant", "jwt", "nonce", "otp", "pass", "session", "sid", "sig", "ticket", "xsrf");

    private static readonly FrozenSet<string> MeasureNames = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "active", "allowed", "count", "expires", "expiry", "limit", "max", "maximum", "min", "minutes", "quota", "remaining", "seconds", "size",
        "state", "status", "timeout", "total", "type", "used");

    private static readonly FrozenSet<string> PublicCodes = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase, "country", "currency", "error", "http", "language", "machine", "postal", "problem", "reason", "result", "status");

    private static readonly string[] PassphraseEndings = ["passphrase", "password", "passwd", "passcode", "pwd", "secret", "pin"];

    private static readonly string[] CredentialEndings = ["token", "tokens", "key", "keys", "psk", "cookie", "cookies", "signature", "sessionid", "accesscode", "authcode"];

    private static readonly FrozenSet<string> Suffixes = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "id", "value", "string", "hash", "v");

    // The last word of a name says what the value is: "accessToken" holds a token and "tokenType" does not.
    public bool NamesCredential => NamesPassphrase
        || "value".Equals(Name, StringComparison.OrdinalIgnoreCase)
        || (Subject is { } word && (CredentialNames.Contains(word) || EndsWithAny(word, CredentialEndings) || IsAccessCode(word)));

    public bool NamesPassphrase => Subject is { } word && EndsWithAny(word, PassphraseEndings);

    public bool NamesMeasure => Subject is { } word && MeasureNames.Contains(word);

    private string? Subject => WordsFromTheLast().SkipWhile(Suffixes.Contains).FirstOrDefault();

    private bool IsAccessCode(string subject) => "code".Equals(subject, StringComparison.OrdinalIgnoreCase)
        && WordsFromTheLast().ElementAtOrDefault(1) is { } kind && !PublicCodes.Contains(kind);

    private IEnumerable<string> WordsFromTheLast() => Words().Matches(Name).Select(static word => word.Value).Reverse();

    private static bool EndsWithAny(string word, string[] endings) =>
        endings.Any(ending => word.EndsWith(ending, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"\p{Lu}?\p{Ll}+|\p{Lu}+(?!\p{Ll})")]
    private static partial Regex Words();
}
