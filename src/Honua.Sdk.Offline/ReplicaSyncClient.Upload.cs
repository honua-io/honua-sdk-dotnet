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
        var objectId = request.Feature.ObjectId ?? throw new ArgumentException("An update must include a numeric object ID.", nameof(request));
        var url = $"rest/services/{HonuaPathSegment.Escape(request.ServiceId, nameof(request.ServiceId))}/FeatureServer/synchronizeReplica";
        var parameters = new Dictionary<string, string>
        {
            ["replicaID"] = request.ReplicaId,
            ["syncDirection"] = "upload",
            ["conflictHandling"] = "manualReview",
            ["editsUploadID"] = request.UploadId,
            ["edits"] = WriteUpdate(request, objectId),
            ["f"] = "json",
        };

        using var response = await PostAsync(url, parameters, cancellationToken).ConfigureAwait(false);
        return ReadUploadResult(response.RootElement, request.LayerId, objectId);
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
        writer.WriteNumber("objectid", objectId);
        foreach (var (name, value) in request.Feature.Attributes)
        {
            if (string.Equals(name, "objectid", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var attributeId) || attributeId != objectId)
                {
                    throw new ArgumentException("The feature's objectid attribute conflicts with its object ID.", nameof(request));
                }

                continue;
            }

            writer.WritePropertyName(name);
            value.WriteTo(writer);
        }

        writer.WriteEndObject();
        if (request.Feature.Geometry is { } geometry)
        {
            writer.WritePropertyName("geometry");
            geometry.WriteTo(writer);
        }

        writer.WriteEndObject();
        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WriteEndArray();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static ReplicaUpdateResult ReadUploadResult(JsonElement root, int layerId, long objectId)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True ||
            ReadNumber(root, "appliedUpdates") is not long applied)
        {
            throw new ReplicaSyncException("Replica upload did not confirm the update outcome.");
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
            if (conflict.ValueKind == JsonValueKind.Object &&
                ReadNumber(conflict, "layerId") == layerId &&
                ReadNumber(conflict, "objectId") == objectId &&
                conflict.TryGetProperty("applied", out var appliedFlag) && appliedFlag.ValueKind == JsonValueKind.False &&
                conflict.TryGetProperty("conflictId", out var id) && id.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(id.GetString()))
            {
                return new ReplicaUpdateResult(id.GetString());
            }
        }

        throw new ReplicaSyncException("Replica upload did not confirm a single applied update or a durable withheld conflict for the submitted feature.");
    }

    private static long? ReadNumber(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out var value)
            ? value
            : null;
    }
}
