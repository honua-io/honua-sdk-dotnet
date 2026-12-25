// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Internal;
using Honua.Sdk.OgcFeatures.OData.Models;

namespace Honua.Sdk.OgcFeatures.OData.Internal;

internal static class ODataUriBuilder
{
    public static Uri BuildCollectionUri(string basePath, string entitySet, ODataQueryOptions? query)
    {
        var path = $"{basePath}/{ValidateEntitySetPath(entitySet)}";
        return AppendQuery(path, query);
    }

    public static Uri BuildCountUri(string basePath, string entitySet, ODataQueryOptions? query)
    {
        var path = $"{basePath}/{ValidateEntitySetPath(entitySet)}/$count";
        return AppendQuery(path, query);
    }

    public static Uri BuildEntityUri(string basePath, ODataEntityKey key, ODataQueryOptions? query)
    {
        ArgumentNullException.ThrowIfNull(key);
        var entitySet = ValidateEntitySetPath(key.EntitySet);
        var predicate = ValidateKeyPredicate(key.KeyPredicate);
        var path = $"{basePath}/{entitySet}({predicate})";
        return AppendQuery(path, query);
    }

    public static Uri ResolveContinuationUri(Uri? baseAddress, string basePath, Uri continuationLink)
    {
        ArgumentNullException.ThrowIfNull(continuationLink);
        var original = continuationLink.OriginalString.Trim();
        if (IsAmbiguousOrBackslashPath(original))
        {
            throw ODataResponseParser.Reader.Invalid("Rejected an OData continuation link that names another server or uses a backslash.");
        }

        if (continuationLink.IsAbsoluteUri && continuationLink.IsFile && original.Length > 0 && original[0] == '/')
        {
            continuationLink = new Uri(original, UriKind.Relative);
        }

        if (!continuationLink.IsAbsoluteUri)
        {
            if (original.Length > 0 && original[0] != '/' && basePath.Length > 0)
            {
                return new Uri($"{basePath}/{original}", UriKind.Relative);
            }

            return baseAddress is not null && original is ['/', ..] ? new Uri(baseAddress, original) : continuationLink;
        }

        if (baseAddress is null)
        {
            return continuationLink;
        }

        var sameOrigin = string.Equals(baseAddress.Scheme, continuationLink.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(baseAddress.Host, continuationLink.Host, StringComparison.OrdinalIgnoreCase)
            && baseAddress.Port == continuationLink.Port;
        if (!sameOrigin)
        {
            throw ODataResponseParser.Reader.Invalid(
                $"Rejected cross-origin OData continuation link '{HttpTransport.WithoutCredentials(continuationLink, UriComponents.SchemeAndServer)}'.");
        }

        return continuationLink;
    }

    internal static Uri? ParseRelativeOrHttpUri(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (IsAmbiguousOrBackslashPath(trimmed))
        {
            return null;
        }

        if (trimmed[0] == '/')
        {
            return Uri.TryCreate(trimmed, UriKind.Relative, out var rel) ? rel : null;
        }

        if (!Uri.TryCreate(trimmed, UriKind.RelativeOrAbsolute, out var parsed))
        {
            return null;
        }

        if (parsed.IsAbsoluteUri && parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        return parsed;
    }

    private static bool IsAmbiguousOrBackslashPath(string text)
    {
        if (text.Length == 0)
        {
            return false;
        }

        var pathPart = text.Split('?', 2)[0];
        if (pathPart.Contains('\\', StringComparison.Ordinal))
        {
            return true;
        }

        return text.Length >= 2 && text[0] == '/' && text[1] == '/';
    }

    internal static string ValidateEntitySetPath(string entitySet)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entitySet);
        var trimmed = entitySet.Trim().Trim('/');
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Entity set path must not be empty.", nameof(entitySet));
        }

        if (trimmed.Contains("..", StringComparison.Ordinal)
            || trimmed.Contains('\\', StringComparison.Ordinal)
            || trimmed.Contains('?', StringComparison.Ordinal)
            || trimmed.Contains('#', StringComparison.Ordinal)
            || trimmed.Contains("://", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Entity set path '{entitySet}' contains forbidden characters.", nameof(entitySet));
        }

        return trimmed;
    }

    internal static string ValidateKeyPredicate(string keyPredicate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPredicate);
        var trimmed = keyPredicate.Trim();
        if (trimmed.Contains("..", StringComparison.Ordinal)
            || trimmed.Contains('/', StringComparison.Ordinal)
            || trimmed.Contains('\\', StringComparison.Ordinal)
            || trimmed.Contains('?', StringComparison.Ordinal)
            || trimmed.Contains('#', StringComparison.Ordinal))
        {
            throw new ArgumentException($"Key predicate '{keyPredicate}' contains forbidden path characters.", nameof(keyPredicate));
        }

        // The other characters are escaped with the address, which takes a percent sign for the start of an escape.
        return trimmed.Replace("%", "%25", StringComparison.Ordinal);
    }

    private static Uri AppendQuery(string path, ODataQueryOptions? query)
    {
        if (query is null)
        {
            return new Uri(path, UriKind.Relative);
        }

        var parts = CollectQueryParts(query);
        if (parts.Count == 0)
        {
            return new Uri(path, UriKind.Relative);
        }

        return new Uri($"{path}?{string.Join('&', parts)}", UriKind.Relative);
    }

    private static List<string> CollectQueryParts(ODataQueryOptions query)
    {
        var parts = new List<string>();
        AddCsv(parts, "$select", query.Select);
        OgcClassicClientHelpers.AddQueryParamIfValue(parts, "$filter", query.Filter);
        AddCsv(parts, "$orderby", query.OrderBy);
        AddNonNegativeInt(parts, "$top", query.Top);
        AddNonNegativeInt(parts, "$skip", query.Skip);
        if (query.Count.HasValue)
        {
            parts.Add($"$count={(query.Count.Value ? "true" : "false")}");
        }

        OgcClassicClientHelpers.AddQueryParamIfValue(parts, "$skiptoken", query.SkipToken);
        OgcClassicClientHelpers.AddQueryParamIfValue(parts, "$deltatoken", query.DeltaToken);
        AddCsv(parts, "$expand", query.Expand);
        OgcClassicClientHelpers.AddQueryParamIfValue(parts, "$search", query.Search);
        OgcClassicClientHelpers.AddQueryParamIfValue(parts, "$apply", query.Apply);
        OgcClassicClientHelpers.AddQueryParamIfValue(parts, "$compute", query.Compute);
        OgcClassicClientHelpers.AddExtraParameters(parts, query.ExtraParameters);
        return parts;
    }

    private static void AddCsv(List<string> parts, string key, IReadOnlyList<string>? values)
    {
        if (values is null || values.Count == 0)
        {
            return;
        }

        var joined = string.Join(',', values.Where(static v => !string.IsNullOrWhiteSpace(v)).Select(static v => v.Trim()));
        if (joined.Length > 0)
        {
            parts.Add($"{key}={Uri.EscapeDataString(joined)}");
        }
    }

    private static void AddNonNegativeInt(List<string> parts, string key, int? value)
    {
        if (!value.HasValue)
        {
            return;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(value.Value, key);
        parts.Add($"{key}={value.Value.ToString(CultureInfo.InvariantCulture)}");
    }
}
