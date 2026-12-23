// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Internal;
using Honua.Sdk.Cog.Models;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.Cog;

/// <summary>Lazy bounded Cloud-Optimized GeoTIFF session for direct HTTP Range reads and managed Honua COG tiles.</summary>
public sealed class HonuaCogSession : IDisposable, IAsyncDisposable
{
    private static readonly HashSet<string> SensitiveHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization",
        "X-API-Key",
        "Cookie",
        "Proxy-Authorization",
    };

    private readonly Uri? _cogUri;
    private readonly long? _cloudRasterId;
    private readonly IHonuaCogClient? _cogClient;
    private readonly HttpClient? _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly IReadOnlyDictionary<string, string>? _headers;
    private readonly CogRangeLedgerTracker _tracker;
    private readonly string _defaultTileMatrixSet;
    private readonly TimeSpan _timeout;
    private CogMetadata? _metadata;

    private HonuaCogSession(
        Uri? cogUri,
        long? cloudRasterId,
        SessionTransport transport)
    {
        _cogUri = cogUri;
        _cloudRasterId = cloudRasterId;
        _cogClient = transport.CogClient;
        _httpClient = transport.HttpClient;
        _ownsHttpClient = transport.OwnsHttpClient;
        _headers = transport.Headers;
        _tracker = new CogRangeLedgerTracker(transport.Limits);
        _defaultTileMatrixSet = transport.TileMatrixSet;
        _timeout = transport.Timeout;
    }

    private sealed record SessionTransport
    {
        public IHonuaCogClient? CogClient { get; init; }

        public HttpClient? HttpClient { get; init; }

        public bool OwnsHttpClient { get; init; }

        public IReadOnlyDictionary<string, string>? Headers { get; init; }

        public required HonuaCogTransferLimits Limits { get; init; }

        public required string TileMatrixSet { get; init; }

        public TimeSpan Timeout { get; init; } = System.Threading.Timeout.InfiniteTimeSpan;
    }

    /// <summary>Opens a lazy Range-bounded session against an HTTP(S) Cloud-Optimized GeoTIFF URL.</summary>
    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of the internally created HttpClient transfers to HonuaCogSession.Dispose().")]
    public static HonuaCogSession Open(Uri cogUri, HonuaCogSessionOptions? options = null)
    {
        var validated = ValidateCogUri(cogUri);
        var cfg = options ?? new HonuaCogSessionOptions();
        ValidateHeaderTransport(validated, cfg.Headers);

        var ownsClient = cfg.HttpClient is null;
        var client = cfg.HttpClient ?? CreateOwnedHttpClient(cfg.Timeout);
        try
        {
            var transport = new SessionTransport
            {
                HttpClient = client,
                OwnsHttpClient = ownsClient,
                Headers = cfg.Headers,
                Limits = cfg.Limits,
                TileMatrixSet = cfg.TileMatrixSet,
                Timeout = cfg.Timeout,
            };
            return new HonuaCogSession(validated, null, transport);
        }
        catch
        {
            if (ownsClient)
            {
                client.Dispose();
            }

            throw;
        }
    }

    /// <summary>Creates a session bound to a Honua-managed cloud raster for direct tile requests.</summary>
    public static HonuaCogSession FromCloudRaster(
        IHonuaCogClient client,
        long cloudRasterId,
        HonuaCogSessionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (cloudRasterId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cloudRasterId), cloudRasterId, "Cloud raster identifier must be positive.");
        }

        var cfg = options ?? new HonuaCogSessionOptions();
        return new HonuaCogSession(
            null,
            cloudRasterId,
            new SessionTransport
            {
                CogClient = client,
                Headers = cfg.Headers,
                Limits = cfg.Limits,
                TileMatrixSet = cfg.TileMatrixSet,
            });
    }

    /// <summary>Returns an immutable snapshot of all HTTP Range requests issued by this session.</summary>
    public CogTransferLedger GetTransferLedger() => _tracker.Snapshot();

    /// <summary>Probes the COG header and IFD chain via bounded HTTP Range requests only.</summary>
    public async Task<CogMetadata> InspectAsync(CancellationToken cancellationToken = default)
    {
        if (_metadata is not null)
        {
            return _metadata;
        }

        using var buffer = new MemoryStream(_tracker.Limits.InitialHeaderBytes);
        var initial = await ReadRangeAsync(new RangeRead("metadata", 0, _tracker.Limits.InitialHeaderBytes), cancellationToken)
            .ConfigureAwait(false);
        buffer.Write(initial);

        var needed = CogTiffParser.RequiredHeaderExtent(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
        while (needed is { } extent && extent > buffer.Length)
        {
            var chunk = await ReadRangeAsync(new RangeRead("metadata", buffer.Length, extent - buffer.Length), cancellationToken)
                .ConfigureAwait(false);
            if (chunk.Length == 0)
            {
                throw new HonuaCogException("invalid-metadata", "COG header extension range returned no bytes.");
            }

            buffer.Write(chunk);
            needed = CogTiffParser.RequiredHeaderExtent(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
        }

        _metadata = CogTiffParser.ParseIfdChain(
            buffer.GetBuffer().AsSpan(0, (int)buffer.Length),
            _tracker.SizeBytes,
            _tracker.Validator);
        return _metadata;
    }

    /// <summary>Inspects this COG and evaluates compatibility against Honua's managed direct-serve support matrix.</summary>
    public async Task<CogSupportEvaluation> CheckSupportAsync(
        CogTileOutputFormat format = CogTileOutputFormat.Png,
        CancellationToken cancellationToken = default)
    {
        var metadata = await InspectAsync(cancellationToken).ConfigureAwait(false);
        return CogSupportMatrix.Evaluate(metadata, format);
    }

    /// <summary>Reads a bounded spatial window via minimal tile HTTP Range requests.</summary>
    public Task<CogWindowData> ReadWindowAsync(
        CogWindowRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ReadWindowAsync(request, CogWindowSampling.Default, cancellationToken);
    }

    internal async Task<CogWindowData> ReadWindowAsync(
        CogWindowRequest request,
        CogWindowSampling sampling,
        CancellationToken cancellationToken)
    {
        CogWindowReader.ValidateWindowRequest(request, _tracker.Limits);
        var metadata = await InspectAsync(cancellationToken).ConfigureAwait(false);
        var plan = CogWindowReader.PlanWindowRead(metadata, request, sampling);
        CogWindowReader.ValidateDecodedBudget(plan, metadata, _tracker.Limits);

        var decodedTiles = await ReadTilesAsync(plan, metadata, cancellationToken).ConfigureAwait(false);
        var window = new CogWindowAssembler(plan, metadata, decodedTiles).Assemble();
        return new CogWindowData
        {
            Width = request.Width,
            Height = request.Height,
            BandCount = sampling.OutputBandCount(metadata.BandCount),
            PixelType = metadata.PixelType,
            Bounds = request.Bounds,
            Crs = HonuaSpatialReference.LabelFor(metadata.Srid),
            RawSamples = window.Samples,
            ValidityMask = window.Validity,
            Transfer = _tracker.Snapshot(),
        };
    }

    private async Task<CogDecodedTiles> ReadTilesAsync(
        CogWindowPlan plan,
        CogMetadata metadata,
        CancellationToken cancellationToken)
    {
        var decodeSpec = new CogTileDecodeSpec(metadata, plan.Overview, _tracker.Limits.MaxDecodedBytes);
        return new CogDecodedTiles
        {
            Samples = await ReadTilesAsync(
                plan.Tiles,
                compressed => CogTileCodec.DecodeTileBytes(compressed, decodeSpec),
                cancellationToken).ConfigureAwait(false),
            Mask = await ReadTilesAsync(
                plan.MaskTiles,
                compressed => CogTileCodec.DecodeMaskTileBytes(compressed, plan.Overview.Mask!),
                cancellationToken).ConfigureAwait(false),
        };
    }

    private async Task<Dictionary<(int Column, int Row), byte[]>> ReadTilesAsync(
        IReadOnlyList<CogTileSliceTarget> targets,
        Func<byte[], byte[]> decode,
        CancellationToken cancellationToken)
    {
        var tiles = new Dictionary<(int Column, int Row), byte[]>(targets.Count);
        foreach (var target in targets)
        {
            var compressed = await ReadRangeAsync(new RangeRead("window", target.Offset, target.Length), cancellationToken)
                .ConfigureAwait(false);
            tiles[(target.TileCol, target.TileRow)] = decode(compressed);
        }

        return tiles;
    }

    /// <summary>Fetches a managed server-rendered tile for a cloud-raster-bound session.</summary>
    public Task<CogTileResponse> GetTileAsync(
        CogTileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_cogClient is null || _cloudRasterId is not { } id)
        {
            throw new HonuaCogException("invalid-candidate", "Server tile requests require a cloud-raster-bound session.");
        }

        var effective = string.IsNullOrWhiteSpace(request.TileMatrixSet)
            ? request with { TileMatrixSet = _defaultTileMatrixSet }
            : request;
        return _cogClient.GetTileAsync(id, effective, cancellationToken);
    }

    /// <summary>Disposes the session's owned HTTP client, when created internally.</summary>
    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient?.Dispose();
        }
    }

    /// <summary>Asynchronously disposes the session's owned HTTP client, when created internally.</summary>
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    private readonly record struct RangeRead(string Purpose, long Offset, long Length);

    private async Task<byte[]> ReadRangeAsync(RangeRead range, CancellationToken cancellationToken)
    {
        if (_cogUri is null || _httpClient is null)
        {
            throw new HonuaCogException("invalid-candidate", "Direct HTTP Range reads require a COG URL session.");
        }

        var meta = _tracker.PrepareRange(range.Purpose, range.Offset, range.Length);
        using var request = BuildRangeRequest(_cogUri, meta, _headers);
        using var timeoutCts = CreateRequestTimeoutSource(cancellationToken);
        var effectiveToken = timeoutCts?.Token ?? cancellationToken;
        try
        {
            using var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, effectiveToken)
                .ConfigureAwait(false);
            await _tracker.ValidateResponseHeadAsync(meta, response, effectiveToken).ConfigureAwait(false);
            var bytes = await ReadBoundedStreamAsync(meta, response, effectiveToken).ConfigureAwait(false);
            return _tracker.RecordResponseBody(meta, response, bytes);
        }
        catch (OperationCanceledException ex) when (timeoutCts is not null && !cancellationToken.IsCancellationRequested)
        {
            throw new HonuaTransportException("COG Range request timed out.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new HonuaTransportException("COG Range request failed.", ex, (int?)ex.StatusCode);
        }
    }

    private CancellationTokenSource? CreateRequestTimeoutSource(CancellationToken cancellationToken)
    {
        if (_timeout == Timeout.InfiniteTimeSpan || _timeout <= TimeSpan.Zero)
        {
            return null;
        }

        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(_timeout);
        return linked;
    }

    private async Task<byte[]> ReadBoundedStreamAsync(
        CogRangeRequestMeta meta,
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var output = new MemoryStream((int)Math.Min(meta.Length, 65_536));
            var chunk = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (output.Length + read > meta.Length)
                {
                    _tracker.RejectOverflow(meta, response, output.Length + read);
                }

                await output.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }

            return output.ToArray();
        }
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of the HttpClient and its primary handler transfers to HonuaCogSession.Dispose().")]
    private static HttpClient CreateOwnedHttpClient(TimeSpan timeout)
    {
        var handler = HonuaHttpHandlerDefaults.CreateNoRedirectPrimaryHandler();
        try
        {
            return new HttpClient(handler, disposeHandler: true) { Timeout = timeout };
        }
        catch
        {
            handler.Dispose();
            throw;
        }
    }

    private static HttpRequestMessage BuildRangeRequest(
        Uri uri,
        CogRangeRequestMeta meta,
        IReadOnlyDictionary<string, string>? headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Range = new RangeHeaderValue(meta.Offset, meta.Offset + meta.Length - 1);
        if (headers is null)
        {
            return request;
        }

        foreach (var (key, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(key, value);
        }

        return request;
    }

    private static Uri ValidateCogUri(Uri cogUri)
    {
        ArgumentNullException.ThrowIfNull(cogUri);
        if (!cogUri.IsAbsoluteUri)
        {
            throw new HonuaCogException("unsafe-asset-url", "COG URL must be an absolute http(s) URL.");
        }

        if (!string.IsNullOrEmpty(cogUri.UserInfo))
        {
            throw new HonuaCogException("unsafe-asset-url", "COG URL must not contain embedded credentials (user-info).");
        }

        if (!string.Equals(cogUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(cogUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new HonuaCogException("unsafe-asset-url", "COG URL must use the http or https scheme.");
        }

        return cogUri;
    }

    private static void ValidateHeaderTransport(Uri cogUri, IReadOnlyDictionary<string, string>? headers)
    {
        if (headers is null || headers.Count == 0)
        {
            return;
        }

        var hasSensitive = headers.Keys.Any(SensitiveHeaders.Contains);
        if (hasSensitive && HonuaAuthenticationSupport.RequiresHttpsForAuthentication(cogUri))
        {
            throw new InvalidOperationException(HonuaAuthenticationSupport.InsecureTransportRejectedMessage);
        }
    }
}
