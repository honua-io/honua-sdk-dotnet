// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

public sealed partial class ReplicaSyncClient
{
    /// <summary>Uploads one replica update and returns any conflict withheld for manual review.</summary>
    public async Task<ReplicaUpdateResult> UploadUpdateAsync(
        ReplicaUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateServiceId(request.ServiceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ReplicaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.UploadId);
        ArgumentOutOfRangeException.ThrowIfNegative(request.LayerId);
        ArgumentNullException.ThrowIfNull(request.Feature);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ObjectIdField);
        var objectId = request.Feature.ObjectId ?? throw new ArgumentException("An update must include a numeric object ID.", nameof(request));
        ArgumentOutOfRangeException.ThrowIfNegative(request.BaseGeneration);
        var featureServer = $"rest/services/{HonuaPathSegment.Escape(request.ServiceId, nameof(request.ServiceId))}/FeatureServer";
        var parameters = new Dictionary<string, string>
        {
            ["replicaID"] = request.ReplicaId,
            ["syncDirection"] = "upload",
            ["conflictHandling"] = "manualReview",
            ["editsUploadID"] = request.UploadId,
            ["edits"] = WriteUpdate(request, objectId),
            ["f"] = "json",
        };

        var metadataUrl = $"{featureServer}/replicas/{HonuaPathSegment.Escape(request.ReplicaId, nameof(request.ReplicaId))}?f=json";
        using var get = new HttpRequestMessage(HttpMethod.Get, new Uri(metadataUrl, UriKind.Relative));
        using var metadata = await SendAsync(get, metadataUrl, cancellationToken).ConfigureAwait(false);
        if (!HasUniqueProperties(metadata.RootElement) || !Matches(metadata.RootElement, "replicaID", request.ReplicaId) ||
            !Matches(metadata.RootElement, "syncModel", "perReplica") ||
            ReadNumber(metadata.RootElement, "replicaServerGen") is not long generation || generation < 0)
        {
            throw Answers.Invalid("Replica registration did not confirm its identity, sync model and generation.");
        }

        if (generation != request.BaseGeneration)
        {
            throw new ReplicaSyncException(
                "The registered generation differs from the queued edit generation.",
                HonuaHttpFailure.FromClient(HonuaFailureKind.Conflict, "replica_generation_mismatch"))
            {
                IsBaselineMismatch = true,
            };
        }

        using var response = await PostAsync($"{featureServer}/synchronizeReplica", parameters, cancellationToken).ConfigureAwait(false);
        return ReadUploadResult(response.RootElement, request, objectId);
    }

    private static string WriteUpdate(ReplicaUpdateRequest request, long objectId)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartArray();
        writer.WriteStartObject();
        writer.WriteNumber("id", request.LayerId);
        writer.WriteStartArray("updates");
        writer.WriteStartObject();
        writer.WriteStartObject("attributes");
        writer.WriteNumber(request.ObjectIdField, objectId);
        foreach (var (name, value) in request.Feature.Attributes.OrderBy(attribute => attribute.Key, StringComparer.Ordinal))
        {
            if (string.Equals(name, request.ObjectIdField, StringComparison.OrdinalIgnoreCase))
            {
                ValidateObjectIdAttribute(value, request);
                continue;
            }

            writer.WritePropertyName(name);
            WriteOrderedValue(writer, value);
        }

        writer.WriteEndObject();
        if (request.Feature.Geometry is { } geometry)
        {
            writer.WritePropertyName("geometry");
            WriteOrderedValue(writer, geometry);
        }

        writer.WriteEndObject();
        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WriteEndArray();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void ValidateObjectIdAttribute(JsonElement value, ReplicaUpdateRequest request)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var attributeId) || attributeId != request.Feature.ObjectId)
        {
            throw new ArgumentException("The feature's object ID attribute conflicts with its object ID.", nameof(request));
        }
    }

    // The server fingerprints the edits JSON when associating it with the persisted upload ID.
    private static void WriteOrderedValue(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteOrderedValue(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                {
                    WriteOrderedValue(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    private static bool HasUniqueProperties(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        return element.EnumerateObject().All(property => names.Add(property.Name));
    }

    private static ReplicaUpdateResult ReadUploadResult(JsonElement root, ReplicaUpdateRequest request, long objectId)
    {
        if (!HasUniqueProperties(root) ||
            !Matches(root, "replicaID", request.ReplicaId) ||
            !Matches(root, "syncDirection", "upload") ||
            ReadNumber(root, "appliedAdds") != 0 || ReadNumber(root, "appliedDeletes") != 0 ||
            !root.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True ||
            ReadNumber(root, "appliedUpdates") is not long applied)
        {
            throw WriteAnswers.Invalid("Replica upload did not confirm the update outcome.");
        }

        root.TryGetProperty("conflicts", out var conflicts);
        if (applied == 1 && (conflicts.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ||
            (conflicts.ValueKind == JsonValueKind.Array && conflicts.GetArrayLength() == 0)))
        {
            return new ReplicaUpdateResult(null);
        }

        if (applied == 0 && conflicts.ValueKind == JsonValueKind.Array && conflicts.GetArrayLength() == 1)
        {
            var conflict = conflicts[0];
            if (HasUniqueProperties(conflict) &&
                ReadNumber(conflict, "editIndex") == 0 &&
                ReadNumber(conflict, "layerId") == request.LayerId &&
                ReadNumber(conflict, "objectId") == objectId &&
                conflict.TryGetProperty("applied", out var appliedFlag) && appliedFlag.ValueKind == JsonValueKind.False &&
                conflict.TryGetProperty("conflictId", out var id) && id.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(id.GetString()))
            {
                return new ReplicaUpdateResult(id.GetString());
            }
        }

        throw WriteAnswers.Invalid("Replica upload did not confirm a single applied update or a durable withheld conflict for the submitted feature.");
    }

    private static bool Matches(JsonElement root, string name, string expected) =>
        root.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String && property.ValueEquals(expected);

    private static long? ReadNumber(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out var value)
            ? value
            : null;
    }
}
