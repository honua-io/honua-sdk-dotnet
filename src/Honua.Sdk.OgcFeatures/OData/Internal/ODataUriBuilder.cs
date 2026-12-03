// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using Honua.Sdk.OgcFeatures.OData.Models;

namespace Honua.Sdk.OgcFeatures.OData.Internal;

internal static class ODataUriBuilder
{
    public static string NormalizeBasePath(string? basePath)
    {
        if (string.IsNullOrWhiteSpace(basePath))
        {
            return string.Empty;
        }

        var trimmed = basePath.Trim().TrimEnd('/');
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        return trimmed[0] == '/' ? trimmed : "/" + trimmed;
    }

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

    public static Uri ResolveContinuationUri(Uri? baseAddress, Uri continuationLink)
    {
        ArgumentNullException.ThrowIfNull(continuationLink);
        if (!continuationLink.IsAbsoluteUri)
        {
            return continuationLink;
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
            throw new HonuaODataException(
                HttpStatusCode.BadGateway,
                $"Rejected cross-origin OData continuation link '{continuationLink.GetLeftPart(UriPartial.Authority)}'.");
        }

        return continuationLink;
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

        return trimmed;
    }

    private static Uri AppendQuery(string path, ODataQueryOptions? query)
    {
        if (query is null)
        {
            return new Uri(path, UriKind.RelativeOrAbsolute);
        }

        var parts = CollectQueryParts(query);
        if (parts.Count == 0)
        {
            return new Uri(path, UriKind.RelativeOrAbsolute);
        }

        return new Uri($"{path}?{string.Join('&', parts)}", UriKind.RelativeOrAbsolute);
    }

    private static List<string> CollectQueryParts(ODataQueryOptions query)
    {
        var parts = new List<string>();
        AddCsv(parts, "$select", query.Select);
        AddIfValue(parts, "$filter", query.Filter);
        AddCsv(parts, "$orderby", query.OrderBy);
        AddNonNegativeInt(parts, "$top", query.Top);
        AddNonNegativeInt(parts, "$skip", query.Skip);
        if (query.Count.HasValue)
        {
            parts.Add($"$count={(query.Count.Value ? "true" : "false")}");
        }

        AddIfValue(parts, "$skiptoken", query.SkipToken);
        AddIfValue(parts, "$deltatoken", query.DeltaToken);
        AddCsv(parts, "$expand", query.Expand);
        AddIfValue(parts, "$search", query.Search);
        AddIfValue(parts, "$apply", query.Apply);
        AddIfValue(parts, "$compute", query.Compute);
        AddExtraParameters(parts, query.ExtraParameters);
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

    private static void AddIfValue(List<string> parts, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parts.Add($"{key}={Uri.EscapeDataString(value)}");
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

    private static void AddExtraParameters(List<string> parts, IReadOnlyDictionary<string, string>? extra)
    {
        if (extra is null || extra.Count == 0)
        {
            return;
        }

        foreach (var (key, value) in extra)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value ?? string.Empty)}");
        }
    }
}
