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

        var entities = ExtractEntityArray(root, body);
        return new ODataEntityPage
        {
            Context = TryGetString(root, "@odata.context"),
            Count = TryGetInt64(root, "@odata.count"),
            NextLink = TryGetUri(root, "@odata.nextLink"),
            DeltaLink = TryGetUri(root, "@odata.deltaLink"),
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
            if (TryParseRemovedEntity(item, out var removedEntity))
            {
                removed.Add(removedEntity);
            }
            else
            {
                entities.Add(item);
            }
        }

        return new ODataDeltaPage
        {
            Context = TryGetString(root, "@odata.context"),
            NextLink = TryGetUri(root, "@odata.nextLink"),
            DeltaLink = TryGetUri(root, "@odata.deltaLink"),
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

    private static bool TryParseRemovedEntity(JsonElement item, out ODataRemovedEntity removed)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("@removed", out var removedProp))
        {
            removed = null!;
            return false;
        }

        var reason = removedProp.ValueKind == JsonValueKind.Object
            ? TryGetString(removedProp, "reason")
            : null;
        removed = new ODataRemovedEntity
        {
            Id = TryGetString(item, "@odata.id"),
            Reason = reason,
            Raw = item,
        };
        return true;
    }

    private static string? TryGetString(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static long? TryGetInt64(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetInt64(out var val)
            ? val
            : null;

    private static Uri? TryGetUri(JsonElement element, string propertyName)
    {
        var raw = TryGetString(element, propertyName);
        return !string.IsNullOrWhiteSpace(raw) && Uri.TryCreate(raw, UriKind.RelativeOrAbsolute, out var uri)
            ? uri
            : null;
    }
}
