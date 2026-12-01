// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.AI.Mcp;

/// <summary>AOT-safe Streamable-HTTP JSON-RPC 2.0 MCP client consumer.</summary>
public sealed class HonuaMcpClient : IHonuaMcpClient
{
    private const string SessionHeaderName = "Mcp-Session-Id";
    private const string ProtocolVersionHeaderName = "MCP-Protocol-Version";

    private readonly HttpClient _http;
    private readonly HonuaMcpClientOptions _options;
    private long _nextRequestId;
    private string? _sessionId;
    private string _negotiatedProtocolVersion;

    /// <summary>Initializes a new <see cref="HonuaMcpClient"/> using DI-managed <see cref="HttpClient"/> and options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaMcpClient(HttpClient httpClient, IOptions<HonuaMcpClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    /// <summary>Initializes a new <see cref="HonuaMcpClient"/> with an <see cref="HttpClient"/> and optional configuration.</summary>
    public HonuaMcpClient(HttpClient httpClient, HonuaMcpClientOptions? options = null)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? new HonuaMcpClientOptions();
        _negotiatedProtocolVersion = _options.ProtocolVersion;
    }

    /// <summary>Active <c>Mcp-Session-Id</c> negotiated during <see cref="InitializeAsync"/>, when present.</summary>
    public string? SessionId => Volatile.Read(ref _sessionId);

    /// <summary>Performs the MCP <c>initialize</c> handshake and sends <c>notifications/initialized</c>.</summary>
    public async Task<McpInitializeResult> InitializeAsync(
        McpInitializeRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var protocolVersion = string.IsNullOrWhiteSpace(request?.ProtocolVersion)
            ? _options.ProtocolVersion
            : request.ProtocolVersion.Trim();
        var clientInfo = request?.ClientInfo ?? new McpImplementationInfo
        {
            Name = _options.ClientName,
            Version = _options.ClientVersion,
        };
        var capabilities = request?.Capabilities ?? ParseEmptyObject();

        var wireParams = new McpInitializeParamsWire
        {
            ProtocolVersion = protocolVersion,
            Capabilities = capabilities,
            ClientInfo = clientInfo,
        };

        var paramElement = JsonSerializer.SerializeToElement(wireParams, McpJsonContext.Default.McpInitializeParamsWire);
        var (result, sessionId) = await SendRpcAsync(
            new McpRpcCall("initialize", paramElement, ProtocolHeaderMode.Omit),
            McpJsonContext.Default.McpInitializeResult,
            cancellationToken).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            Volatile.Write(ref _sessionId, sessionId);
        }

        if (!string.IsNullOrWhiteSpace(result.ProtocolVersion))
        {
            Volatile.Write(ref _negotiatedProtocolVersion, result.ProtocolVersion);
        }

        await SendNotificationAsync("notifications/initialized", null, cancellationToken).ConfigureAwait(false);
        return result with { SessionId = SessionId };
    }

    /// <summary>Lists tools exposed by the remote MCP server via <c>tools/list</c>.</summary>
    public async Task<McpListToolsResult> ListToolsAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        var wireParams = cursor is null
            ? (JsonElement?)null
            : JsonSerializer.SerializeToElement(new McpCursorParamsWire { Cursor = cursor }, McpJsonContext.Default.McpCursorParamsWire);
        var (result, _) = await SendRpcAsync(
            new McpRpcCall("tools/list", wireParams),
            McpJsonContext.Default.McpListToolsResult,
            cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Invokes a remote MCP tool via <c>tools/call</c>.</summary>
    public async Task<McpCallToolResult> CallToolAsync(
        string name,
        JsonElement? arguments = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var wireParams = new McpCallToolParamsWire
        {
            Name = name,
            Arguments = arguments ?? ParseEmptyObject(),
        };
        var paramElement = JsonSerializer.SerializeToElement(wireParams, McpJsonContext.Default.McpCallToolParamsWire);
        var (result, _) = await SendRpcAsync(
            new McpRpcCall("tools/call", paramElement),
            McpJsonContext.Default.McpCallToolResult,
            cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Lists resources exposed by the remote MCP server via <c>resources/list</c>.</summary>
    public async Task<McpListResourcesResult> ListResourcesAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        var wireParams = cursor is null
            ? (JsonElement?)null
            : JsonSerializer.SerializeToElement(new McpCursorParamsWire { Cursor = cursor }, McpJsonContext.Default.McpCursorParamsWire);
        var (result, _) = await SendRpcAsync(
            new McpRpcCall("resources/list", wireParams),
            McpJsonContext.Default.McpListResourcesResult,
            cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Reads a remote MCP resource by URI via <c>resources/read</c>.</summary>
    [SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "MCP resource URIs preserve exact wire strings across custom schemes.")]
    public async Task<McpReadResourceResult> ReadResourceAsync(
        string uri,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(uri);
        var wireParams = new McpReadResourceParamsWire { Uri = uri };
        var paramElement = JsonSerializer.SerializeToElement(wireParams, McpJsonContext.Default.McpReadResourceParamsWire);
        var (result, _) = await SendRpcAsync(
            new McpRpcCall("resources/read", paramElement),
            McpJsonContext.Default.McpReadResourceResult,
            cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Terminates the active Streamable-HTTP MCP session via HTTP <c>DELETE</c>, when a session ID is present.</summary>
    public async Task TerminateSessionAsync(CancellationToken cancellationToken = default)
    {
        var sessionId = Interlocked.Exchange(ref _sessionId, null);
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return;
        }

        using var message = new HttpRequestMessage(HttpMethod.Delete, CreateEndpointUri());
        message.Headers.TryAddWithoutValidation(SessionHeaderName, sessionId);
        message.Headers.TryAddWithoutValidation(ProtocolVersionHeaderName, Volatile.Read(ref _negotiatedProtocolVersion));

        using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.NotFound)
        {
            var body = await ReadBodyBoundedAsync(response, cancellationToken).ConfigureAwait(false);
            throw new HonuaMcpException(
                $"Failed to terminate MCP session (HTTP {(int)response.StatusCode}).",
                response.StatusCode,
                failureReceipt: HonuaFailureReceiptFactory.FromHttpResponse(response, body));
        }
    }

    private async Task<(TResult Result, string? SessionId)> SendRpcAsync<TResult>(
        McpRpcCall call,
        JsonTypeInfo<TResult> resultTypeInfo,
        CancellationToken cancellationToken)
    {
        var id = Interlocked.Increment(ref _nextRequestId);
        var envelope = new McpJsonRpcRequestEnvelope
        {
            Id = id,
            Method = call.Method,
            Params = call.Parameters,
        };

        using var request = CreatePostRequest(envelope, call.ProtocolHeader);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var body = await ReadBodyBoundedAsync(response, cancellationToken).ConfigureAwait(false);

        var sessionId = TryReadHeader(response, SessionHeaderName);
        if (!response.IsSuccessStatusCode)
        {
            ThrowForErrorResponse(response, body);
        }

        var jsonPayload = ExtractJsonPayload(response, body);
        var rpc = JsonSerializer.Deserialize(jsonPayload, McpJsonContext.Default.McpJsonRpcResponseEnvelope)
            ?? throw new HonuaMcpException($"MCP server returned an empty JSON-RPC envelope for '{call.Method}'.", response.StatusCode);

        if (rpc.Error is { } error)
        {
            throw new HonuaMcpException(
                error.Message ?? $"MCP JSON-RPC call '{call.Method}' failed with code {error.Code}.",
                response.StatusCode,
                error.Code,
                error.Data,
                HonuaFailureReceiptFactory.FromHttpResponse(response, body));
        }

        if (rpc.Result is not { } resultElement)
        {
            throw new HonuaMcpException($"MCP server response for '{call.Method}' did not contain a result.", response.StatusCode);
        }

        var typed = resultElement.Deserialize(resultTypeInfo)
            ?? throw new HonuaMcpException($"Failed to deserialize MCP result for '{call.Method}'.", response.StatusCode);
        return (typed, sessionId);
    }

    private async Task SendNotificationAsync(
        string method,
        JsonElement? parameters,
        CancellationToken cancellationToken)
    {
        var envelope = new McpJsonRpcRequestEnvelope
        {
            Id = null,
            Method = method,
            Params = parameters,
        };

        using var request = CreatePostRequest(envelope, ProtocolHeaderMode.Include);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var body = await ReadBodyBoundedAsync(response, cancellationToken).ConfigureAwait(false);
            ThrowForErrorResponse(response, body);
        }
    }

    private HttpRequestMessage CreatePostRequest(McpJsonRpcRequestEnvelope envelope, ProtocolHeaderMode protocolHeader)
    {
        var json = JsonSerializer.Serialize(envelope, McpJsonContext.Default.McpJsonRpcRequestEnvelope);
        var request = new HttpRequestMessage(HttpMethod.Post, CreateEndpointUri())
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        if (protocolHeader == ProtocolHeaderMode.Include)
        {
            var version = Volatile.Read(ref _negotiatedProtocolVersion);
            if (!string.IsNullOrWhiteSpace(version))
            {
                request.Headers.TryAddWithoutValidation(ProtocolVersionHeaderName, version);
            }
        }

        var sessionId = SessionId;
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            request.Headers.TryAddWithoutValidation(SessionHeaderName, sessionId);
        }

        return request;
    }

    private enum ProtocolHeaderMode
    {
        Include,
        Omit,
    }

    private readonly record struct McpRpcCall(
        string Method,
        JsonElement? Parameters,
        ProtocolHeaderMode ProtocolHeader = ProtocolHeaderMode.Include);

    private Uri CreateEndpointUri() => new(_options.EndpointPath, UriKind.RelativeOrAbsolute);

    private async Task<string> ReadBodyBoundedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is { } declared && declared > _options.MaxResponseBytes)
        {
            throw new HonuaMcpException(
                $"MCP response exceeded maximum allowed size of {_options.MaxResponseBytes} bytes.",
                response.StatusCode);
        }

        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var output = new MemoryStream();
            var buffer = new byte[16384];
            long total = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (read > _options.MaxResponseBytes - total)
                {
                    throw new HonuaMcpException(
                        $"MCP response exceeded maximum allowed size of {_options.MaxResponseBytes} bytes.",
                        response.StatusCode);
                }

                total += read;
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }

            return Encoding.UTF8.GetString(output.GetBuffer(), 0, (int)output.Length);
        }
    }

    private static string ExtractJsonPayload(HttpResponseMessage response, string body)
    {
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (string.Equals(mediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
        {
            return ExtractSseMessageData(body)
                ?? throw new HonuaMcpException("MCP SSE stream did not contain a JSON-RPC data event.", response.StatusCode);
        }

        return body;
    }

    private static string? ExtractSseMessageData(string sseBody)
    {
        var dataLines = new List<string>();
        using var reader = new StringReader(sseBody);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0)
            {
                if (dataLines.Count > 0)
                {
                    return string.Join('\n', dataLines);
                }

                continue;
            }

            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                var value = line.Length > 5 && line[5] == ' ' ? line[6..] : line[5..];
                dataLines.Add(value);
            }
        }

        return dataLines.Count > 0 ? string.Join('\n', dataLines) : null;
    }

    private static void ThrowForErrorResponse(HttpResponseMessage response, string body)
    {
        var receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body);
        try
        {
            var payload = ExtractJsonPayload(response, body);
            var rpc = JsonSerializer.Deserialize(payload, McpJsonContext.Default.McpJsonRpcResponseEnvelope);
            if (rpc?.Error is { } error)
            {
                throw new HonuaMcpException(
                    error.Message ?? $"MCP request failed with JSON-RPC error {error.Code}.",
                    response.StatusCode,
                    error.Code,
                    error.Data,
                    receipt);
            }
        }
        catch (JsonException)
        {
        }

        throw new HonuaMcpException(
            $"MCP HTTP request failed with status {(int)response.StatusCode}.",
            response.StatusCode,
            failureReceipt: receipt);
    }

    private static string? TryReadHeader(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private static JsonElement ParseEmptyObject()
    {
        using var doc = JsonDocument.Parse("{}");
        return doc.RootElement.Clone();
    }
}
