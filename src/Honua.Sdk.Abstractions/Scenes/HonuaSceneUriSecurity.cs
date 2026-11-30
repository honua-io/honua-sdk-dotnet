// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Scenes;

internal static class HonuaSceneUriSecurity
{
    private const int DefaultHttpPort = 80;
    private const int DefaultHttpsPort = 443;

    private static readonly string[] ForbiddenEncodedPathSequences =
    [
        "%2e",
        "%2f",
        "%5c",
        "%25",
        "%00",
    ];

    public static bool HasUserInfo(Uri uri)
    {
        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return true;
        }

        var original = uri.OriginalString;
        var schemeSep = original.IndexOf("://", StringComparison.Ordinal);
        if (schemeSep < 0)
        {
            return false;
        }

        var authorityStart = schemeSep + 3;
        var authorityEnd = original.IndexOfAny(['/', '?', '#'], authorityStart);
        var authority = authorityEnd < 0
            ? original.AsSpan(authorityStart)
            : original.AsSpan(authorityStart, authorityEnd - authorityStart);

        return authority.Contains('@');
    }

    public static bool TryCanonicalizeTargetUri(Uri rawUri, out Uri? canonicalUri)
    {
        canonicalUri = null;
        if (!rawUri.IsAbsoluteUri || HasUserInfo(rawUri) || HasAmbiguousRawPath(rawUri))
        {
            return false;
        }

        var scheme = ToAsciiLower(rawUri.Scheme);
        if (!IsHttpScheme(scheme))
        {
            return false;
        }

        var canonicalPath = rawUri.AbsolutePath;
        if (string.IsNullOrEmpty(canonicalPath) ||
            canonicalPath[0] != '/' ||
            ContainsForbiddenPathTokens(canonicalPath))
        {
            return false;
        }

        var normalizedHost = ToAsciiLower(rawUri.IdnHost);
        if (string.IsNullOrEmpty(normalizedHost))
        {
            return false;
        }

        var authority = FormatAuthority(rawUri, scheme, normalizedHost);
        return Uri.TryCreate($"{scheme}://{authority}{canonicalPath}{rawUri.Query}", UriKind.Absolute, out canonicalUri);
    }

    public static bool TryNormalizeScopeHost(string rawHost, out string normalizedHost)
    {
        normalizedHost = string.Empty;
        var trimmed = rawHost.Trim();
        if (string.IsNullOrEmpty(trimmed) || ContainsInvalidHostChar(trimmed))
        {
            return false;
        }

        var probeHost = trimmed.Contains(':', StringComparison.Ordinal) && trimmed[0] != '['
            ? $"[{trimmed}]"
            : trimmed;

        if (!Uri.TryCreate($"https://{probeHost}/", UriKind.Absolute, out var probeUri) ||
            HasUserInfo(probeUri) ||
            string.IsNullOrEmpty(probeUri.IdnHost))
        {
            return false;
        }

        normalizedHost = ToAsciiLower(probeUri.IdnHost);
        return true;
    }

    public static bool TryNormalizeScopePathPrefix(string rawPathPrefix, out string normalizedPathPrefix)
    {
        normalizedPathPrefix = string.Empty;
        var trimmed = rawPathPrefix.Trim();
        if (trimmed.Length == 0 ||
            trimmed[0] != '/' ||
            trimmed.Contains('?', StringComparison.Ordinal) ||
            trimmed.Contains('#', StringComparison.Ordinal) ||
            ContainsForbiddenPathTokens(trimmed))
        {
            return false;
        }

        normalizedPathPrefix = trimmed[^1] == '/' ? trimmed : $"{trimmed}/";
        return true;
    }

    public static Uri StripQueryParameters(Uri uri, IReadOnlyList<string> parameterNames)
    {
        if (string.IsNullOrEmpty(uri.Query) || parameterNames.Count == 0)
        {
            return uri;
        }

        var kept = new List<string>();
        var removedAny = false;

        foreach (var part in uri.Query[1..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            if (MatchesAnyQueryName(part.AsSpan(), parameterNames))
            {
                removedAny = true;
            }
            else
            {
                kept.Add(part);
            }
        }

        if (!removedAny)
        {
            return uri;
        }

        var basePart = uri.GetLeftPart(UriPartial.Path);
        var rebuilt = kept.Count == 0 ? basePart : $"{basePart}?{string.Join('&', kept)}";
        return new Uri(rebuilt, UriKind.Absolute);
    }

    public static Uri AppendQueryParameter(Uri uri, string name, string value)
    {
        var separator = string.IsNullOrEmpty(uri.Query) ? "?" : "&";
        var baseUri = uri.GetComponents(UriComponents.HttpRequestUrl, UriFormat.UriEscaped);
        return new Uri(
            $"{baseUri}{separator}{Uri.EscapeDataString(name)}={Uri.EscapeDataString(value)}",
            UriKind.Absolute);
    }

    public static string? ScrubSecret(string? text, string? secret)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(secret))
        {
            return text;
        }

        var scrubbed = text.Replace(secret, "[redacted]", StringComparison.Ordinal);
        var escapedSecret = Uri.EscapeDataString(secret);
        return string.Equals(escapedSecret, secret, StringComparison.Ordinal)
            ? scrubbed
            : scrubbed.Replace(escapedSecret, "[redacted]", StringComparison.Ordinal);
    }

    public static HonuaFailureReceipt ScrubReceipt(HonuaFailureReceipt receipt, string? secret)
    {
        if (string.IsNullOrEmpty(secret))
        {
            return receipt;
        }

        return new HonuaFailureReceipt
        {
            TransportStatus = receipt.TransportStatus,
            ProtocolCode = ScrubSecret(receipt.ProtocolCode, secret),
            Kind = receipt.Kind,
            Code = ScrubSecret(receipt.Code, secret),
            Retryable = receipt.Retryable,
            RetryAfter = receipt.RetryAfter,
            CorrelationId = ScrubSecret(receipt.CorrelationId, secret),
            FieldErrors = ScrubFieldErrors(receipt.FieldErrors, secret),
            ProtocolMetadata = new HonuaProtocolMetadata
            {
                Initial = ScrubMetadata(receipt.ProtocolMetadata.Initial, secret),
                Trailing = ScrubMetadata(receipt.ProtocolMetadata.Trailing, secret),
            },
        };
    }

    private static IReadOnlyList<HonuaFieldFailure> ScrubFieldErrors(
        IReadOnlyList<HonuaFieldFailure> fieldErrors,
        string secret)
    {
        if (fieldErrors.Count == 0)
        {
            return fieldErrors;
        }

        return fieldErrors
            .Select(error => new HonuaFieldFailure
            {
                Code = ScrubSecret(error.Code, secret),
                Severity = error.Severity,
                Path = ScrubSecret(error.Path, secret),
                FieldId = ScrubSecret(error.FieldId, secret),
                ItemIndex = error.ItemIndex,
                Message = ScrubSecret(error.Message, secret),
            })
            .ToArray();
    }

    private static Dictionary<string, IReadOnlyList<string>> ScrubMetadata(
        IReadOnlyDictionary<string, IReadOnlyList<string>> source,
        string secret)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(source.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, values) in source)
        {
            result[key] = values
                .Select(value => ScrubSecret(value, secret) ?? string.Empty)
                .ToArray();
        }

        return result;
    }

    public static bool IsValidHttpToken(string value)
        => !string.IsNullOrEmpty(value) && value.All(IsHttpTokenChar);

    public static bool IsHttpScheme(string scheme)
        => string.Equals(scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

    public static string ToAsciiLower(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var sb = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            sb.Append(c is >= 'A' and <= 'Z' ? (char)(c + ('a' - 'A')) : c);
        }

        return sb.ToString();
    }

    private static string FormatAuthority(Uri rawUri, string scheme, string normalizedHost)
    {
        var isDefaultPort =
            (string.Equals(scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && rawUri.Port == DefaultHttpsPort) ||
            (string.Equals(scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) && rawUri.Port == DefaultHttpPort);

        var formattedHost = rawUri.HostNameType == UriHostNameType.IPv6 && normalizedHost[0] != '['
            ? $"[{normalizedHost}]"
            : normalizedHost;

        return isDefaultPort
            ? formattedHost
            : string.Create(CultureInfo.InvariantCulture, $"{formattedHost}:{rawUri.Port}");
    }

    private static bool MatchesAnyQueryName(ReadOnlySpan<char> part, IReadOnlyList<string> parameterNames)
    {
        var equalsIndex = part.IndexOf('=');
        var rawKey = equalsIndex < 0 ? part : part[..equalsIndex];
        var decodedKey = Uri.UnescapeDataString(rawKey.ToString());
        return parameterNames.Any(name => string.Equals(decodedKey, name, StringComparison.OrdinalIgnoreCase));
    }

    private static bool ContainsInvalidHostChar(string value)
        => value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '@' or '/' or '\\' or '?' or '#');

    private static bool IsHttpTokenChar(char c)
        => (c is >= 'A' and <= 'Z') ||
            (c is >= 'a' and <= 'z') ||
            (c is >= '0' and <= '9') ||
            c is '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~';

    private static bool HasAmbiguousRawPath(Uri uri)
    {
        if (ContainsForbiddenPathTokens(uri.GetComponents(UriComponents.Path, UriFormat.UriEscaped)))
        {
            return true;
        }

        var rawPath = ExtractRawPath(uri.OriginalString);
        return rawPath is not null &&
            (rawPath.Contains('\\', StringComparison.Ordinal) || ContainsForbiddenEncodedSequence(rawPath));
    }

    private static string? ExtractRawPath(string original)
    {
        var schemeSep = original.IndexOf("://", StringComparison.Ordinal);
        if (schemeSep < 0)
        {
            return null;
        }

        var relativePathStart = original.AsSpan(schemeSep + 3).IndexOf('/');
        var pathStart = relativePathStart < 0 ? -1 : schemeSep + 3 + relativePathStart;
        if (pathStart < 0)
        {
            return null;
        }

        var pathEnd = original.IndexOfAny(['?', '#'], pathStart);
        return pathEnd < 0 ? original[pathStart..] : original[pathStart..pathEnd];
    }

    private static bool ContainsForbiddenPathTokens(string path)
        => path.Contains('\\', StringComparison.Ordinal) ||
            path.Contains("..", StringComparison.Ordinal) ||
            ContainsForbiddenEncodedSequence(path);

    private static bool ContainsForbiddenEncodedSequence(string value)
        => ForbiddenEncodedPathSequences.Any(seq => value.Contains(seq, StringComparison.OrdinalIgnoreCase));
}
