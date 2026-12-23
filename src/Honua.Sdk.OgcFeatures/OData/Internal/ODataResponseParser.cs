// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.OData.Models;

namespace Honua.Sdk.OgcFeatures.OData.Internal;

internal static class ODataResponseParser
{
    public static ODataServiceDocument ParseServiceDocument(string body)
    {
        try
        {
            var wire = JsonSerializer.Deserialize(body, ODataJsonContext.Default.ODataServiceDocumentWire);
            return new ODataServiceDocument
            {
                Context = wire?.Context,
                EntitySets = wire?.Value ?? [],
            };
        }
        catch (JsonException ex)
        {
            throw new HonuaODataException(HttpStatusCode.OK, $"Invalid OData service document JSON: {ex.Message}", responseBody: body);
        }
    }

    public static ODataEntityPage ParseEntityPage(string body)
    {
        using var document = ParseJsonDocument(body, "entity page");
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new HonuaODataException(HttpStatusCode.OK, "OData entity page payload must be a JSON object.", responseBody: body);
        }

        var context = TryGetAnnotationString(root, "context");
        var entities = ExtractEntityArray(root, body);
        var nextLink = TryResolveContextUri(context, TryGetAnnotationString(root, "nextLink"));
        return new ODataEntityPage
        {
            Context = context,
            Count = TryGetAnnotationInt64(root, "count"),
            NextLink = nextLink,
            HasMoreResults = nextLink is not null,
            DeltaLink = TryResolveContextUri(context, TryGetAnnotationString(root, "deltaLink")),
            Entities = entities,
        };
    }

    public static ODataDeltaPage ParseDeltaPage(string body)
    {
        using var document = ParseJsonDocument(body, "delta page");
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new HonuaODataException(HttpStatusCode.OK, "OData delta page payload must be a JSON object.", responseBody: body);
        }

        var entities = new List<JsonElement>();
        var removed = new List<ODataRemovedEntity>();
        foreach (var item in ExtractEntityArray(root, body))
        {
            if (ParseRemovedEntity(item) is { } removedEntity)
            {
                removed.Add(removedEntity);
            }
            else if (!IsDeltaLinkEntry(item))
            {
                entities.Add(item);
            }
        }

        var context = TryGetAnnotationString(root, "context");
        return new ODataDeltaPage
        {
            Context = context,
            NextLink = TryResolveContextUri(context, TryGetAnnotationString(root, "nextLink")),
            DeltaLink = TryResolveContextUri(context, TryGetAnnotationString(root, "deltaLink")),
            Entities = entities,
            RemovedEntities = removed,
        };
    }

    public static JsonElement? ParseOptionalEntity(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        using var document = ParseJsonDocument(body, "entity");
        return document.RootElement.Clone();
    }

    public static HonuaODataException CreateErrorException(HttpResponseMessage response, string body)
    {
        var (errorCode, message) = TryExtractODataError(body);
        if (string.IsNullOrWhiteSpace(message))
        {
            message = HonuaProblemDetailsParser.ResolveMessage(
                body,
                $"OData request failed with HTTP {(int)response.StatusCode}.",
                out _);
        }

        var receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body);
        return new HonuaODataException(response.StatusCode, message, errorCode, body, receipt);
    }

    private static (string? Code, string? Message) TryExtractODataError(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return (null, null);
        }

        try
        {
            var envelope = JsonSerializer.Deserialize(body, ODataJsonContext.Default.ODataErrorEnvelopeWire);
            return (envelope?.Error?.Code, envelope?.Error?.Message);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static JsonDocument ParseJsonDocument(string body, string label)
    {
        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new HonuaODataException(HttpStatusCode.OK, $"Invalid OData {label} JSON: {ex.Message}", responseBody: body);
        }
    }

    private static List<JsonElement> ExtractEntityArray(JsonElement root, string body)
    {
        if (!root.TryGetProperty("value", out var valueElement))
        {
            return [];
        }

        if (valueElement.ValueKind != JsonValueKind.Array)
        {
            throw new HonuaODataException(HttpStatusCode.OK, "OData 'value' property must be a JSON array.", responseBody: body);
        }

        var list = new List<JsonElement>(valueElement.GetArrayLength());
        foreach (var item in valueElement.EnumerateArray())
        {
            list.Add(item.Clone());
        }

        return list;
    }

    private static ODataRemovedEntity? ParseRemovedEntity(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (item.TryGetProperty("@removed", out var removedProp))
        {
            var reason = removedProp.ValueKind == JsonValueKind.Object ? TryGetString(removedProp, "reason") : null;
            var removedId = TryGetAnnotationString(item, "id") ?? TryGetString(item, "id");
            return new ODataRemovedEntity { Id = removedId, Reason = reason, Raw = item };
        }

        if (IsOData40DeletedEntity(item))
        {
            return new ODataRemovedEntity
            {
                Id = TryGetString(item, "id") ?? TryGetAnnotationString(item, "id"),
                Reason = TryGetString(item, "reason"),
                Raw = item,
            };
        }

        return null;
    }

    private static bool IsDeltaLinkEntry(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var context = TryGetAnnotationString(item, "context");
        if (context is not null
            && (context.EndsWith("/$link", StringComparison.OrdinalIgnoreCase)
                || context.EndsWith("/$deletedLink", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var type = TryGetAnnotationString(item, "type");
        return type is not null
            && (type.EndsWith("$link", StringComparison.OrdinalIgnoreCase)
                || type.EndsWith("$deletedLink", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsOData40DeletedEntity(JsonElement item)
    {
        var context = TryGetAnnotationString(item, "context");
        if (context is not null && context.EndsWith("/$deletedEntity", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var type = TryGetAnnotationString(item, "type");
        return type is not null && type.EndsWith("$deletedEntity", StringComparison.OrdinalIgnoreCase);
    }

    private static string? TryGetAnnotationString(JsonElement element, string localName)
        => TryGetString(element, $"@odata.{localName}") ?? TryGetString(element, $"@{localName}");

    private static long? TryGetAnnotationInt64(JsonElement element, string localName)
        => TryGetInt64(element, $"@odata.{localName}") ?? TryGetInt64(element, $"@{localName}");

    private static string? TryGetString(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static long? TryGetInt64(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetInt64(out var val)
            ? val
            : null;

    private static Uri? TryResolveContextUri(string? context, string? rawLink)
    {
        if (string.IsNullOrWhiteSpace(rawLink))
        {
            return null;
        }

        if (ODataUriBuilder.ParseRelativeOrHttpUri(rawLink) is not { } linkUri)
        {
            throw new HonuaODataException(
                HttpStatusCode.BadGateway,
                $"Invalid or disallowed OData continuation link '{rawLink}'.");
        }

        if (linkUri.IsAbsoluteUri)
        {
            return linkUri;
        }

        var raw = linkUri.OriginalString;
        if (raw.Length > 0 && raw[0] == '/')
        {
            return linkUri;
        }

        if (GetContextServiceRootPath(context) is { } serviceRootPath)
        {
            return new Uri($"{serviceRootPath}{raw}", UriKind.Relative);
        }

        return linkUri;
    }

    private static string? GetContextServiceRootPath(string? context)
    {
        if (string.IsNullOrWhiteSpace(context))
        {
            return null;
        }

        var withoutFragment = context.Split('#', 2)[0];
        var metadataIdx = withoutFragment.IndexOf("/$metadata", StringComparison.OrdinalIgnoreCase);
        if (metadataIdx < 0)
        {
            return null;
        }

        var rootCandidate = withoutFragment[..(metadataIdx + 1)];
        if (rootCandidate.Length == 0)
        {
            return null;
        }

        if (rootCandidate[0] == '/' && !rootCandidate.StartsWith("//", StringComparison.Ordinal) && !rootCandidate.Contains('\\', StringComparison.Ordinal))
        {
            return rootCandidate;
        }

        return Uri.TryCreate(rootCandidate, UriKind.Absolute, out var absRoot)
            && (absRoot.Scheme == Uri.UriSchemeHttp || absRoot.Scheme == Uri.UriSchemeHttps)
            ? absRoot.AbsolutePath
            : null;
    }
}
