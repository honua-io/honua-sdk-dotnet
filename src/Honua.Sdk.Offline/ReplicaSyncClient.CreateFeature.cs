// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

public sealed partial class ReplicaSyncClient
{
    /// <summary>Registers a feature replica and reads its snapshot at the registered generation.</summary>
    public async Task<ReplicaFeatureSnapshot> CreateFeatureReplicaAsync(
        ReplicaFeatureRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ReplicaName);
        ArgumentOutOfRangeException.ThrowIfNegative(request.LayerId);
        var field = request.ObjectIdField;
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        if (!(char.IsAsciiLetter(field[0]) || field[0] == '_') ||
            !field.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
        {
            throw new ArgumentException("The object ID field must be an unquoted identifier.", nameof(request));
        }

        var layer = request.LayerId.ToString(CultureInfo.InvariantCulture);
        var filter = new JsonObject
        {
            [layer] = new JsonObject
            {
                ["queryOption"] = "useFilter",
                ["where"] = string.Create(CultureInfo.InvariantCulture, $"{field}={request.ObjectId}"),
            },
        };
        var parameters = new Dictionary<string, string>
        {
            ["replicaName"] = request.ReplicaName,
            ["layers"] = layer,
            ["layerQueries"] = filter.ToJsonString(),
        };
        using var registration = await RegisterReplicaAsync(request.ServiceId, parameters, cancellationToken).ConfigureAwait(false);
        var root = registration.RootElement;
        try
        {
            return ReadFeatureSnapshot(root, request);
        }
        catch (ReplicaSyncException) when (ReadCleanupReplicaId(root) is { } replicaId)
        {
            await ReleaseMalformedRegistrationAsync(request.ServiceId, replicaId).ConfigureAwait(false);
            throw;
        }
    }

    private static string? ReadCleanupReplicaId(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var matches = root.EnumerateObject().Where(property => property.NameEquals("replicaID")).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].Value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var id = matches[0].Value.GetString();
        return string.IsNullOrWhiteSpace(id) ? null : id;
    }

    private async Task ReleaseMalformedRegistrationAsync(string serviceId, string replicaId)
    {
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await UnRegisterReplicaAsync(serviceId, replicaId, cleanup.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ReplicaSyncException or HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            // Preserve the original malformed snapshot error if registration cleanup fails.
        }
    }

    private static ReplicaFeatureSnapshot ReadFeatureSnapshot(JsonElement root, ReplicaFeatureRequest request)
    {
        if (!HasUniqueProperties(root) || !root.TryGetProperty("replicaID", out var id) || id.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(id.GetString()) || (root.TryGetProperty("syncModel", out _) && !Matches(root, "syncModel", "perReplica")) ||
            ReadNumber(root, "serverGen") is not long generation || generation < 0 ||
            !root.TryGetProperty("layers", out var layers) || layers.ValueKind != JsonValueKind.Array || layers.GetArrayLength() != 1)
        {
            throw new ReplicaSyncException("Registration did not return the requested replica snapshot.");
        }

        var layer = layers[0];
        if (!HasUniqueProperties(layer) || ReadNumber(layer, "id") != request.LayerId ||
            (layer.TryGetProperty("serverGen", out _) && ReadNumber(layer, "serverGen") != generation) ||
            !layer.TryGetProperty("features", out var features) || features.ValueKind != JsonValueKind.Array || features.GetArrayLength() > 1)
        {
            throw new ReplicaSyncException("Registration did not return a snapshot scoped to the requested layer and feature.");
        }

        string? featureJson = null;
        if (features.GetArrayLength() == 1)
        {
            var feature = features[0];
            if (!HasUniqueProperties(feature) || !feature.TryGetProperty("attributes", out var attributes) || !HasUniqueProperties(attributes))
            {
                throw new ReplicaSyncException("Registration returned a feature without a valid attribute set.");
            }

            var ids = attributes.EnumerateObject().Where(property =>
                string.Equals(property.Name, request.ObjectIdField, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (ids.Length != 1 || ids[0].Value.ValueKind != JsonValueKind.Number || !ids[0].Value.TryGetInt64(out var objectId) ||
                objectId != request.ObjectId)
            {
                throw new ReplicaSyncException("Registration returned a feature with an unexpected object ID.");
            }

            featureJson = feature.GetRawText();
        }

        var registrationLimit = ReadSnapshotLimit(root);
        var layerLimit = ReadSnapshotLimit(layer);
        return new ReplicaFeatureSnapshot
        {
            ReplicaId = id.GetString()!,
            ServerGen = generation,
            FeatureJson = featureJson,
            ExceededTransferLimit = registrationLimit || layerLimit,
        };
    }

    private static bool ReadSnapshotLimit(JsonElement element)
        => element.TryGetProperty("exceededTransferLimit", out var limit) && limit.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new ReplicaSyncException("Registration returned an invalid transfer-limit flag."),
        };
}
