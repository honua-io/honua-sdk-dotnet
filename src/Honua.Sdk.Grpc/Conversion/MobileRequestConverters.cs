// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Collections;
using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using GrpcModels = Honua.Sdk.Grpc.Models;

namespace Honua.Sdk.Grpc.Conversion;


/// <summary>
/// Converts abstractions request DTOs and gRPC response models for legacy
/// <c>JsonDocument</c>-returning surfaces.
/// </summary>
/// <remarks>
/// Migrated from <c>Honua.Mobile.Sdk.SdkGrpcTransportMappings</c>. Exposed as
/// public surface so cross-assembly transport adapters (notably the mobile
/// runtime) can compose these conversions without duplicating logic.
/// </remarks>
public static class MobileRequestConverters
{
    private static readonly string[] ObjectIdNames = ["OBJECTID", "FID"];

    /// <summary>Converts an abstractions feature query request to its gRPC counterpart.</summary>
    public static GrpcModels.QueryFeaturesRequest ToGrpcQueryRequest(QueryFeaturesRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        RefuseVersion(request.GdbVersion);
        return new GrpcModels.QueryFeaturesRequest
        {
            ServiceId = request.ServiceId,
            LayerId = request.LayerId,
            Where = request.Where,
            Ids = request.Ids,
            Fields = request.Fields,
            IncludeGeometry = request.IncludeGeometry,
            Offset = request.Offset ?? 0,
            Limit = request.Limit,
            OrderBy = request.OrderBy,
            ReturnDistinct = request.ReturnDistinct,
            ReturnCountOnly = request.ReturnCountOnly,
            ReturnIdsOnly = request.ReturnIdsOnly,
            ReturnExtentOnly = request.ReturnExtentOnly,
        };
    }

    /// <summary>Converts an abstractions apply-edits request to its gRPC counterpart.</summary>
    public static GrpcModels.ApplyEditsRequest ToGrpcApplyEditsRequest(ApplyEditsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        RefuseVersion(request.GdbVersion);
        return new GrpcModels.ApplyEditsRequest
        {
            ServiceId = request.ServiceId,
            LayerId = request.LayerId,
            Adds = EditsOf(request.Adds, request.AddsJson)?.Select(WithIdFromAttributes).Select(HonuaGrpcClient.ToGrpcAddFeature).ToArray(),
            Updates = EditsOf(request.Updates, request.UpdatesJson)?.Select(WithIdFromAttributes).Select(HonuaGrpcClient.ToGrpcUpdateFeature).ToArray(),
            Deletes = ToGrpcDeleteObjectIds(request.Deletes, request.DeletesCsv),
            RollbackOnFailure = request.RollbackOnFailure,
            ForceWrite = request.ForceWrite,
        };
    }

    private static void RefuseVersion(string? version)
    {
        if (!string.IsNullOrWhiteSpace(version))
        {
            throw new NotSupportedException("The gRPC feature service has no branch versions. Send the request with the FeatureServer client.");
        }
    }

    /// <summary>Serializes a gRPC feature query response to a legacy <see cref="JsonDocument"/> payload.</summary>
    public static JsonDocument ToJsonDocument(GrpcModels.QueryFeaturesResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var payload = new Dictionary<string, object?>
        {
            ["objectIdFieldName"] = response.ObjectIdFieldName,
            ["geometryType"] = response.GeometryType.ToString(),
            ["spatialReference"] = ToSpatialReference(response.SpatialReference),
            ["fields"] = response.Fields.Select(ToField).ToArray(),
            ["features"] = response.Features.Select(ToFeature).ToArray(),
            ["exceededTransferLimit"] = response.ExceededTransferLimit,
            ["count"] = response.Count,
            ["objectIds"] = response.ObjectIds.ToArray(),
            ["extent"] = ToExtent(response.Extent),
        };

        return SerializePayload(payload);
    }

    /// <summary>Serializes a gRPC streaming feature page to a legacy <see cref="JsonDocument"/> payload.</summary>
    public static JsonDocument ToJsonDocument(GrpcModels.FeaturePage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var payload = new Dictionary<string, object?>
        {
            ["objectIdFieldName"] = page.ObjectIdFieldName,
            ["geometryType"] = page.GeometryType.ToString(),
            ["spatialReference"] = ToSpatialReference(page.SpatialReference),
            ["fields"] = page.Fields.Select(ToField).ToArray(),
            ["features"] = page.Features.Select(ToFeature).ToArray(),
            ["isLastPage"] = page.IsLastPage,
        };

        return SerializePayload(payload);
    }

    /// <summary>Serializes a gRPC apply-edits response to a legacy <see cref="JsonDocument"/> payload.</summary>
    public static JsonDocument ToJsonDocument(GrpcModels.ApplyEditsResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var payload = new Dictionary<string, object?>
        {
            ["addResults"] = response.AddResults.Select(ToEditResult).ToArray(),
            ["updateResults"] = response.UpdateResults.Select(ToEditResult).ToArray(),
            ["deleteResults"] = response.DeleteResults.Select(ToEditResult).ToArray(),
            ["error"] = response.Error is null ? null : ToEditError(response.Error),
        };

        return SerializePayload(payload);
    }

    private static IReadOnlyList<FeatureEditFeature>? EditsOf(IReadOnlyList<FeatureEditFeature>? features, string? json)
    {
        if (features is { Count: > 0 })
        {
            return features;
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        var root = JsonElement.Parse(json);
        return root.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.Array => root.EnumerateArray().Select(ReadFeature).ToArray(),
            _ => [ReadFeature(root)],
        };
    }

    private static FeatureEditFeature ReadFeature(JsonElement feature)
    {
        if (feature.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("A feature edit must be a JSON object.");
        }

        return new FeatureEditFeature
        {
            Id = ReadId(feature, "id") ?? ReadId(feature, "objectId"),
            Attributes = feature.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object
                ? attributes.EnumerateObject().ToDictionary(static property => property.Name, static property => property.Value)
                : new Dictionary<string, JsonElement>(),
            Geometry = feature.TryGetProperty("geometry", out var geometry) ? geometry : null,
        };
    }

    private static string? ReadId(JsonElement feature, string propertyName)
        => feature.TryGetProperty(propertyName, out var id) ? TextOf(id) : null;

    private static string? TextOf(JsonElement value)
        => value.ValueKind is JsonValueKind.Null || value.ToString() is not { Length: > 0 } text ? null : text;

    private static FeatureEditFeature WithIdFromAttributes(FeatureEditFeature feature)
        => feature.ObjectId is null && string.IsNullOrWhiteSpace(feature.Id)
            ? feature with
            {
                Id = ObjectIdNames
                    .SelectMany(name => feature.Attributes.Where(attribute => name.Equals(attribute.Key, StringComparison.OrdinalIgnoreCase)))
                    .Select(attribute => TextOf(attribute.Value))
                    .FirstOrDefault(id => id is not null),
            }
            : feature;

    private static IReadOnlyList<long>? ToGrpcDeleteObjectIds(IReadOnlyList<long>? deletes, string? deletesCsv)
    {
        if (deletes is { Count: > 0 })
        {
            return deletes;
        }

        return string.IsNullOrWhiteSpace(deletesCsv)
            ? null
            : deletesCsv.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(ReadObjectId).ToList();
    }

    private static long ReadObjectId(string text)
        => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var objectId)
            ? objectId
            : throw new ArgumentException($"'{text}' is not a numeric object ID.");

    private static Dictionary<string, object?> ToFeature(GrpcModels.Feature source)
        => new()
        {
            ["id"] = source.Id,
            ["attributes"] = source.Attributes,
            ["geometry"] = source.Geometry,
        };

    private static Dictionary<string, object?> ToField(GrpcModels.FieldDefinition source)
        => new()
        {
            ["name"] = source.Name,
            ["fieldType"] = source.FieldType.ToString(),
            ["length"] = source.Length,
            ["nullable"] = source.Nullable,
        };

    private static Dictionary<string, object?>? ToSpatialReference(GrpcModels.SpatialReference? source)
    {
        if (source is null ||
            (source.Wkid == 0 && source.LatestWkid == 0 && string.IsNullOrWhiteSpace(source.Wkt)))
        {
            return null;
        }

        return new Dictionary<string, object?>
        {
            ["wkid"] = source.Wkid,
            ["latestWkid"] = source.LatestWkid,
            ["wkt"] = source.Wkt,
        };
    }

    private static Dictionary<string, object?>? ToExtent(GrpcModels.Extent? source)
    {
        if (source is null)
        {
            return null;
        }

        return new Dictionary<string, object?>
        {
            ["xmin"] = source.Xmin,
            ["ymin"] = source.Ymin,
            ["xmax"] = source.Xmax,
            ["ymax"] = source.Ymax,
            ["spatialReference"] = ToSpatialReference(source.SpatialReference),
        };
    }

    private static Dictionary<string, object?> ToEditResult(GrpcModels.EditResult source)
        => new()
        {
            ["objectId"] = source.ObjectId,
            ["success"] = source.Success,
            ["error"] = source.Error is null ? null : ToEditError(source.Error),
        };

    private static Dictionary<string, object?> ToEditError(GrpcModels.EditError source)
        => new()
        {
            ["code"] = source.Code,
            ["message"] = source.Message,
        };

    // TODO: Callers that only need a JsonElement should bypass this hop entirely by
    // consuming the gRPC response types directly. The Utf8JsonWriter -> JsonDocument.Parse
    // round-trip below remains for legacy compatibility with JsonDocument-returning surfaces.
    // We write into a pooled IBufferWriter<byte> rather than a MemoryStream + ToArray() to
    // skip one allocation/copy of the serialized payload.
    private static JsonDocument SerializePayload(IReadOnlyDictionary<string, object?> payload)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteObject(writer, payload);
        }

        return JsonDocument.Parse(buffer.WrittenMemory);
    }

    private static void WriteObject(Utf8JsonWriter writer, IReadOnlyDictionary<string, object?> values)
    {
        writer.WriteStartObject();
        foreach (var (name, value) in values)
        {
            writer.WritePropertyName(name);
            WriteValue(writer, value);
        }

        writer.WriteEndObject();
    }

    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case string stringValue:
                writer.WriteStringValue(stringValue);
                break;
            case bool boolValue:
                writer.WriteBooleanValue(boolValue);
                break;
            case int intValue:
                writer.WriteNumberValue(intValue);
                break;
            case long longValue:
                writer.WriteNumberValue(longValue);
                break;
            case float floatValue:
                GrpcJsonSerializer.WriteFloatingPoint(writer, floatValue);
                break;
            case double doubleValue:
                GrpcJsonSerializer.WriteFloatingPoint(writer, doubleValue);
                break;
            case decimal decimalValue:
                writer.WriteNumberValue(decimalValue);
                break;
            case JsonElement element:
                element.WriteTo(writer);
                break;
            case IReadOnlyDictionary<string, object?> objectDictionary:
                WriteObject(writer, objectDictionary);
                break;
            case IEnumerable enumerable:
                writer.WriteStartArray();
                foreach (var item in enumerable)
                {
                    WriteValue(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                writer.WriteStringValue(value.ToString());
                break;
        }
    }
}

