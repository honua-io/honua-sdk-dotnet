// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

/// <summary>
/// HTTP-based <see cref="IReplicaSyncClient"/> implementation targeting the GeoServices
/// FeatureServer replica sync endpoints (<c>createReplica</c>, <c>extractChanges</c>,
/// <c>synchronizeReplica</c>, <c>unRegisterReplica</c>).
/// </summary>
public sealed partial class ReplicaSyncClient : IReplicaSyncClient, IReplicaUpdateClient
{
    /// <summary>Default maximum response body size buffered by <see cref="ReplicaSyncClient"/> (64 MiB).</summary>
    public const long DefaultMaxResponseBytes = 64L * 1024 * 1024;

    private readonly HttpClient _httpClient;
    private readonly long _maxResponseBytes;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReplicaSyncClient"/> class.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/> is <see langword="null"/>.</exception>
    public ReplicaSyncClient(HttpClient httpClient)
        : this(httpClient, DefaultMaxResponseBytes)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ReplicaSyncClient"/> class with a custom response size ceiling.</summary>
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
        var parameters = new Dictionary<string, string>
        {
            ["replicaName"] = replicaName,
        };

        if (layerIds is { Count: > 0 })
        {
            parameters["layers"] = string.Join(
                ',',
                layerIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        }

        using var doc = await RegisterReplicaAsync(serviceId, parameters, cancellationToken).ConfigureAwait(false);
        var root = doc.RootElement;

        return WriteAnswers.Interpret(null, "createReplica response", () => new CreateReplicaResult(
            root.GetProperty("replicaID").GetString()
                ?? throw WriteAnswers.Invalid("Server did not return a replicaID."),
            root.GetProperty("serverGen").GetInt64()));
    }

    private static HonuaResponseReader Answers { get; } =
        new(static (message, failure) => new ReplicaSyncException(message, failure));

    private static HonuaResponseReader WriteAnswers { get; } = Answers.AnswerToWrite();

    private Task<JsonDocument> RegisterReplicaAsync(string serviceId, Dictionary<string, string> parameters, CancellationToken cancellationToken)
    {
        ValidateServiceId(serviceId);
        var url = $"rest/services/{HonuaPathSegment.Escape(serviceId, nameof(serviceId))}/FeatureServer/createReplica";
        parameters["syncModel"] = "perReplica";
        parameters["f"] = "json";
        return PostAsync(url, parameters, cancellationToken);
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

        using var request = CreateFormRequest(url, parameters);
        request.MarkRead();
        using var doc = await SendAsync(request, url, cancellationToken).ConfigureAwait(false);
        var root = doc.RootElement;

        return Answers.Interpret(null, "extractChanges response", () => new ExtractChangesResult
        {
            LayerChanges = ParseLayerChanges(root, "layerChanges"),
            ServerGen = root.GetProperty("serverGen").GetInt64(),
            ExceededTransferLimit = HasExceededTransferLimit(root),
            LayerServerGens = ParseLayerServerGens(root),
        });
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
        return WriteAnswers.Interpret(
            null,
            "synchronizeReplica response",
            () => new SynchronizeResult(replicaId, root.GetProperty("serverGen").GetInt64())
            {
                LayerChanges = ParseLayerChanges(root, "edits"),
                ExceededTransferLimit = HasExceededTransferLimit(root),
                LayerServerGens = ParseLayerServerGens(root),
            });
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
        using var request = CreateFormRequest(url, parameters);
        return await SendAsync(request, url, cancellationToken).ConfigureAwait(false);
    }

    private static HttpRequestMessage CreateFormRequest(string url, IDictionary<string, string> parameters) =>
        new(HttpMethod.Post, new Uri(url, UriKind.Relative)) { Content = new FormUrlEncodedContent(parameters) };

    private async Task<JsonDocument> SendAsync(HttpRequestMessage request, string url, CancellationToken cancellationToken)
    {
        using var timeoutCts = BoundedHttpContentReader.CreateReadTimeoutSource(_httpClient.Timeout, cancellationToken);
        var effectiveToken = timeoutCts?.Token ?? cancellationToken;
        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, effectiveToken)
            .ConfigureAwait(false);

        using var buffered = await ReadBoundedResponseAsync(response, url, effectiveToken).ConfigureAwait(false);
        var bytes = buffered.GetBuffer().AsMemory(0, (int)buffered.Length);
        if (!response.IsSuccessStatusCode)
        {
            throw new ReplicaSyncException(
                $"Replica sync HTTP request to '{url}' failed with status {(int)response.StatusCode} ({response.ReasonPhrase}).",
                HonuaHttpFailure.FromResponse(response, Encoding.UTF8.GetString(bytes.Span)));
        }

        var doc = Answers.AnswerTo(request).Interpret(null, "replica sync response", () => JsonDocument.Parse(bytes));
        try
        {
            ThrowIfError(doc.RootElement, response);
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
        var readResult = await BoundedHttpContentReader
            .TryReadBytesAsync(response.Content, _maxResponseBytes, cancellationToken)
            .ConfigureAwait(false);
        if (!readResult.Exceeded)
        {
            return readResult.Buffer!;
        }

        var detail = readResult.DeclaredContentLength is { } declared
            ? $"declared {declared} bytes, exceeding the {_maxResponseBytes}-byte limit."
            : $"exceeded the {_maxResponseBytes}-byte limit.";
        throw new ReplicaSyncException(
            $"Replica sync HTTP response from '{url}' {detail}",
            HonuaHttpFailure.ResponseTooLarge(response));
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

    private static void ThrowIfError(JsonElement root, HttpResponseMessage response)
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

        var code = error.TryGetProperty("code", out var codeElement) && codeElement.ValueKind == JsonValueKind.Number && codeElement.TryGetInt32(out var parsedCode)
            ? parsedCode
            : (int?)null;

        throw new ReplicaSyncException(
            $"Replica sync error{(code.HasValue ? $" ({code.Value})" : string.Empty)}: {message}",
            HonuaHttpFailure.FromResponse(response, root.GetRawText(), code))
        {
            ServerErrorCode = code,
        };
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
