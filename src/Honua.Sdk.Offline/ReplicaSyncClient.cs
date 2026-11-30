// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

/// <summary>
/// HTTP-based <see cref="IReplicaSyncClient"/> implementation targeting the GeoServices
/// FeatureServer replica sync endpoints (<c>createReplica</c>, <c>extractChanges</c>,
/// <c>synchronizeReplica</c>, <c>unRegisterReplica</c>).
/// </summary>
public sealed class ReplicaSyncClient : IReplicaSyncClient
{
    /// <summary>Default maximum response body size buffered by <see cref="ReplicaSyncClient"/> (64 MiB).</summary>
    public const long DefaultMaxResponseBytes = 64L * 1024 * 1024;

    private readonly HttpClient _httpClient;
    private readonly long _maxResponseBytes;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReplicaSyncClient"/> class.
    /// </summary>
    /// <param name="httpClient">An <see cref="HttpClient"/> configured with the base address of the feature server.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/> is <see langword="null"/>.</exception>
    public ReplicaSyncClient(HttpClient httpClient)
        : this(httpClient, DefaultMaxResponseBytes)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReplicaSyncClient"/> class with a custom response size ceiling.
    /// </summary>
    /// <param name="httpClient">An <see cref="HttpClient"/> configured with the base address of the feature server.</param>
    /// <param name="maxResponseBytes">Maximum response payload size in bytes.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxResponseBytes"/> is not positive.</exception>
    public ReplicaSyncClient(HttpClient httpClient, long maxResponseBytes)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxResponseBytes, 0L);
        _maxResponseBytes = maxResponseBytes;
    }

    /// <inheritdoc />
    public async Task<CreateReplicaResult> CreateReplicaAsync(
        string serviceId,
        string replicaName,
        IReadOnlyList<int>? layerIds = null,
        CancellationToken cancellationToken = default)
    {
        ValidateServiceId(serviceId);
        var url = $"rest/services/{HonuaPathSegment.Escape(serviceId, nameof(serviceId))}/FeatureServer/createReplica";
        var parameters = new Dictionary<string, string>
        {
            ["replicaName"] = replicaName,
            ["syncModel"] = "perReplica",
            ["f"] = "json",
        };

        if (layerIds is { Count: > 0 })
        {
            parameters["layers"] = string.Join(
                ',',
                layerIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        }

        using var doc = await PostAsync(url, parameters, cancellationToken).ConfigureAwait(false);
        var root = doc.RootElement;

        var replicaId = root.GetProperty("replicaID").GetString()
            ?? throw new ReplicaSyncException("Server did not return a replicaID.");
        var serverGen = root.GetProperty("serverGen").GetInt64();

        return new CreateReplicaResult(replicaId, serverGen);
    }

    /// <inheritdoc />
    public Task<ExtractChangesResult> ExtractChangesAsync(
        string serviceId,
        string replicaId,
        CancellationToken cancellationToken = default)
        => ExtractChangesAsync(serviceId, replicaId, sinceServerGen: null, cancellationToken);

    /// <inheritdoc />
    public async Task<ExtractChangesResult> ExtractChangesAsync(
        string serviceId,
        string replicaId,
        string? sinceServerGen,
        CancellationToken cancellationToken = default)
    {
        ValidateServiceId(serviceId);
        var url = $"rest/services/{HonuaPathSegment.Escape(serviceId, nameof(serviceId))}/FeatureServer/extractChanges";
        var parameters = new Dictionary<string, string>
        {
            ["replicaID"] = replicaId,
            ["f"] = "json",
        };

        // Scope the extract to changes since the supplied server generation. The GeoServices
        // replica protocol expects an array of per-layer generations; a single value is broadcast
        // to all layers by the server. Without it the server uses its stored delivery cursor,
        // which may be ahead of the generation actually applied by the caller.
        if (!string.IsNullOrWhiteSpace(sinceServerGen))
        {
            parameters["serverGens"] = $"[{sinceServerGen}]";
            parameters["replicaServerGen"] = sinceServerGen;
        }

        using var doc = await PostAsync(url, parameters, cancellationToken).ConfigureAwait(false);
        var root = doc.RootElement;

        var serverGen = root.GetProperty("serverGen").GetInt64();
        return new ExtractChangesResult
        {
            LayerChanges = ParseLayerChanges(root, "layerChanges"),
            ServerGen = serverGen,
            ExceededTransferLimit = HasExceededTransferLimit(root),
            LayerServerGens = ParseLayerServerGens(root),
        };
    }

    /// <inheritdoc />
    public Task<SynchronizeResult> SynchronizeReplicaAsync(
        string serviceId,
        string replicaId,
        string syncDirection = "download",
        CancellationToken cancellationToken = default)
        => SynchronizeReplicaCoreAsync(serviceId, replicaId, null, syncDirection, cancellationToken);

    /// <inheritdoc />
    public Task<SynchronizeResult> SynchronizeReplicaAsync(
        string serviceId,
        string replicaId,
        long receivedServerGen,
        string syncDirection = "download",
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(receivedServerGen);
        return SynchronizeReplicaCoreAsync(serviceId, replicaId, receivedServerGen, syncDirection, cancellationToken);
    }

    private async Task<SynchronizeResult> SynchronizeReplicaCoreAsync(
        string serviceId,
        string replicaId,
        long? receivedServerGen,
        string syncDirection,
        CancellationToken cancellationToken)
    {
        ValidateServiceId(serviceId);
        var url = $"rest/services/{HonuaPathSegment.Escape(serviceId, nameof(serviceId))}/FeatureServer/synchronizeReplica";
        var parameters = new Dictionary<string, string>
        {
            ["replicaID"] = replicaId,
            ["syncDirection"] = syncDirection,
            ["f"] = "json",
        };

        if (receivedServerGen is { } generation)
        {
            parameters["replicaServerGen"] = generation.ToString(CultureInfo.InvariantCulture);
        }

        using var doc = await PostAsync(url, parameters, cancellationToken).ConfigureAwait(false);
        var root = doc.RootElement;
        var serverGen = root.GetProperty("serverGen").GetInt64();

        return new SynchronizeResult(replicaId, serverGen)
        {
            LayerChanges = ParseLayerChanges(root, "edits"),
            ExceededTransferLimit = HasExceededTransferLimit(root),
            LayerServerGens = ParseLayerServerGens(root),
        };
    }

    /// <inheritdoc />
    public async Task UnRegisterReplicaAsync(
        string serviceId,
        string replicaId,
        CancellationToken cancellationToken = default)
    {
        ValidateServiceId(serviceId);
        var url = $"rest/services/{HonuaPathSegment.Escape(serviceId, nameof(serviceId))}/FeatureServer/unRegisterReplica";
        var parameters = new Dictionary<string, string>
        {
            ["replicaID"] = replicaId,
            ["f"] = "json",
        };

        using var doc = await PostAsync(url, parameters, cancellationToken).ConfigureAwait(false);
        _ = doc;
    }

    private async Task<JsonDocument> PostAsync(
        string url,
        IDictionary<string, string> parameters,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Relative))
        {
            Content = new FormUrlEncodedContent(parameters),
        };
        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new ReplicaSyncException(
                $"Replica sync HTTP request to '{url}' failed with status {(int)response.StatusCode} ({response.ReasonPhrase}).",
                response.StatusCode,
                serverErrorCode: null);
        }

        using var buffered = await ReadBoundedResponseAsync(response, url, cancellationToken).ConfigureAwait(false);
        var doc = JsonDocument.Parse(buffered.GetBuffer().AsMemory(0, (int)buffered.Length));
        try
        {
            ThrowIfError(doc.RootElement, response.StatusCode);
            return doc;
        }
        catch
        {
            doc.Dispose();
            throw;
        }
    }

    private async Task<MemoryStream> ReadBoundedResponseAsync(
        HttpResponseMessage response,
        string url,
        CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is { } declared && declared > _maxResponseBytes)
        {
            throw new ReplicaSyncException(
                $"Replica sync HTTP response from '{url}' declared {declared} bytes, exceeding the {_maxResponseBytes}-byte limit.",
                response.StatusCode,
                serverErrorCode: null);
        }

        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var buffered = new MemoryStream();
            try
            {
                if (!await TryCopyBoundedBodyAsync(stream, buffered, cancellationToken).ConfigureAwait(false))
                {
                    throw new ReplicaSyncException(
                        $"Replica sync HTTP response from '{url}' exceeded the {_maxResponseBytes}-byte limit.",
                        response.StatusCode,
                        serverErrorCode: null);
                }

                return buffered;
            }
            catch
            {
                await buffered.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }
    }

    private async Task<bool> TryCopyBoundedBodyAsync(
        Stream source,
        MemoryStream destination,
        CancellationToken cancellationToken)
    {
        var chunk = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            int read;
            while ((read = await source.ReadAsync(chunk.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (destination.Length + read > _maxResponseBytes)
                {
                    return false;
                }

                await destination.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }

            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    private static bool HasExceededTransferLimit(JsonElement root)
        => root.TryGetProperty("exceededTransferLimit", out var limit) && limit.ValueKind == JsonValueKind.True;

    private static LayerChangeSet[] ParseLayerChanges(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var changes) || changes.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return changes.EnumerateArray().Select(ParseLayerChangeSet).ToArray();
    }

    private static ReplicaLayerServerGeneration[] ParseLayerServerGens(JsonElement root)
    {
        if (!root.TryGetProperty("layerServerGens", out var generations) || generations.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return generations.EnumerateArray()
            .Select(layer => new ReplicaLayerServerGeneration(
                layer.GetProperty("id").GetInt32(), layer.GetProperty("serverGen").GetInt64()))
            .ToArray();
    }

    private static LayerChangeSet ParseLayerChangeSet(JsonElement element)
    {
        var layerId = element.GetProperty("id").GetInt32();
        string[]? adds = null;
        string[]? updates = null;
        long[]? deletes = null;

        if (element.TryGetProperty("addFeatures", out var addFeatures)
            && addFeatures.ValueKind == JsonValueKind.Array)
        {
            adds = addFeatures.EnumerateArray()
                .Select(f => f.GetRawText())
                .ToArray();
        }

        if (element.TryGetProperty("updateFeatures", out var updateFeatures)
            && updateFeatures.ValueKind == JsonValueKind.Array)
        {
            updates = updateFeatures.EnumerateArray()
                .Select(f => f.GetRawText())
                .ToArray();
        }

        if (element.TryGetProperty("deleteIds", out var deleteIds)
            && deleteIds.ValueKind == JsonValueKind.Array)
        {
            deletes = deleteIds.EnumerateArray()
                .Select(d => d.GetInt64())
                .ToArray();
        }

        return new LayerChangeSet
        {
            LayerId = layerId,
            AddFeaturesJson = adds,
            UpdateFeaturesJson = updates,
            DeleteIds = deletes,
        };
    }

    private static void ThrowIfError(JsonElement root, System.Net.HttpStatusCode statusCode)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (!root.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var message = error.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String
            ? msg.GetString()
            : "Unknown server error";

        var code = error.TryGetProperty("code", out var codeElement) && codeElement.TryGetInt32(out var parsedCode)
            ? parsedCode
            : (int?)null;

        throw new ReplicaSyncException(
            $"Replica sync error{(code.HasValue ? $" ({code.Value})" : string.Empty)}: {message}",
            statusCode,
            code);
    }

    private static void ValidateServiceId(string serviceId)
    {
        if (string.IsNullOrWhiteSpace(serviceId))
        {
            throw new ArgumentException(
                "Service ID must be a non-empty value and cannot consist only of whitespace.",
                nameof(serviceId));
        }
    }
}
