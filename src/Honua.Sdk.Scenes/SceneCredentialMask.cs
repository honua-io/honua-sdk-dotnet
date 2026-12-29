// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.RegularExpressions;

namespace Honua.Sdk.Scenes;

// Finds the credentials in a sentence: those the caller knows, those that the sentence itself presents as one, and random text.
internal sealed partial class SceneCredentialMask
{
    // A shorter value is no credential, and removing it would only damage the sentence.
    private const int MinCredentialLength = 4;
    private const int MinCredentialPartLength = 8;

    // The time to compile a pattern grows faster than its length. Beyond this length, the whole text is hidden.
    private const int MaxPatternLength = 16 * 1024;

    private static readonly char[] PartSeparators = [' ', '\t', '\r', '\n', '=', ';', ',', '&', '?', '#', '"', '\'', '(', ')', '[', ']', '{', '}', '<', '>'];

    private readonly Regex? _known;

    public SceneCredentialMask(IEnumerable<NamedValue> leftOut)
    {
        var credentials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var length = 0;
        foreach (var credential in leftOut.SelectMany(CredentialsIn).Where(credentials.Add))
        {
            length += credential.Length;
            if (length > MaxPatternLength)
            {
                _known = AnyText();
                return;
            }
        }

        var patterns = credentials.OrderByDescending(static value => value.Length).Select(PatternOf);
        _known = credentials.Count == 0 ? null : new Regex(string.Join('|', patterns), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public string Hide(string sentence)
    {
        var text = UnescapedText.Of(sentence);
        return text.Hide(Credentials(text.Text).Concat(OrdinaryText.RandomPartsOf(text.Text)), Credentials(sentence));
    }

    // An identifier is random text that is no credential.
    public string HideInIdentifier(string identifier)
    {
        var text = UnescapedText.Of(identifier);
        return text.Hide(Credentials(text.Text), Credentials(identifier));
    }

    // The sentence can repeat a credential without the scheme, the name or the attributes that stand around it in the value.
    private static IEnumerable<string> CredentialsIn(NamedValue leftOut)
    {
        var value = UnescapedText.Of(leftOut.Value).Text.Trim();
        var parts = value.Split(PartSeparators, StringSplitOptions.RemoveEmptyEntries).Where(static part => part.Length >= MinCredentialPartLength);
        var presented = PresentedCredentials(value).Select(static found => found.Value).Where(static found => found.Length >= MinCredentialLength);
        return leftOut.NamesCredential
            ? parts.Concat(new[] { value, SchemeAndValue().Match(value).Groups["value"].Value }.Where(static whole => whole.Length >= MinCredentialLength))
                .Concat(presented)
                .Where(static part => !OrdinaryText.IsAboutCredentials(part))
            : parts.Where(OrdinaryText.LooksRandom).Concat(presented);
    }

    // Letters alone can be part of an ordinary word, which stays readable.
    private static string PatternOf(string credential) => credential.Length < MinCredentialPartLength && credential.All(char.IsLetter)
        ? $@"(?<!\p{{L}}){Regex.Escape(credential)}(?!\p{{L}})"
        : Regex.Escape(credential);

    private IEnumerable<Capture> Credentials(string text) =>
        (_known?.Matches(text) ?? Enumerable.Empty<Match>()).Concat(PresentedCredentials(text));

    private static IEnumerable<Capture> PresentedCredentials(string text) =>
        Enumerable.Empty<Capture>()
            .Concat(Schemes().Matches(text).Where(FollowsAsCredential).Select(static match => match.Groups["value"]))
            .Concat(Assignments().Matches(text).Where(IsCredential).Select(static match => match.Groups["value"]))
            .Concat(AddressParts().Matches(text).Select(static match => match.Groups["value"]))
            .Concat(WebTokens().Matches(text));

    private static bool IsCredential(Match assignment)
    {
        var (name, value) = (assignment.Groups["name"].Value, assignment.Groups["value"].Value);
        var named = new NamedValue(name, value);
        if (!named.NamesCredential || OrdinaryText.IsAboutCredentials(value))
        {
            return false;
        }

        var isSentence = assignment.Groups["prose"].Success && !assignment.Groups["opening"].Success && !named.NamesPassphrase;
        return !(isSentence && OrdinaryText.IsWords(value));
    }

    // "Basic" and "Digest" are ordinary words too.
    private static bool FollowsAsCredential(Match scheme)
    {
        var value = scheme.Groups["value"].Value;
        return scheme.Groups["certain"].Success ? !OrdinaryText.IsAboutCredentials(value) : OrdinaryText.LooksRandom(value);
    }

    [GeneratedRegex(
        @"\b(?:(?<certain>Bearer|(?<=\bauthorization[""']?\s*[:=]\s*[""']?)(?:ApiKey|Basic|Digest|HMAC|Key|Negotiate|OAuth|Signature|Token))|ApiKey|Basic|Digest)[\s:]+[""'<(\[]*(?<value>[^\s""'<>()\[\]{}]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Schemes();

    // A quoted value ends at its closing quote, any other value at a space, a quote or a bracket. A value can hold another name with its value.
    [GeneratedRegex(
        @"(?<![\p{L}\p{N}_.\-])(?<name>[\p{L}\p{N}_.\-]+)(?=(?:(?<prose>:\s+)|[""'\]]?\s*[=:]\s*)(?!//)(?:(?<opening>[<(\[{]*(?<quote>[""']))(?<value>(?:(?!\k<quote>).)+)|(?<opening>[<(\[{]+)?(?<value>[^\s""'<>()\[\]{}]*[^\s""'<>()\[\]{}.,;:!?])))",
        RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Assignments();

    // The password of an address and the code that a sign-in page returns in one.
    [GeneratedRegex(@"://[^\s/@:]*:(?<value>[^\s/@]+)@|[?&]code=(?<value>[^\s&#""'<>()\[\]{}]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AddressParts();

    [GeneratedRegex(".+", RegexOptions.Singleline)]
    private static partial Regex AnyText();

    [GeneratedRegex(@"\beyJ[\w\-]+(?:\.[\w\-]*)*", RegexOptions.CultureInvariant)]
    private static partial Regex WebTokens();

    [GeneratedRegex(@"^[\w\-]+\s+(?<value>\S+)$", RegexOptions.CultureInvariant)]
    private static partial Regex SchemeAndValue();
}
