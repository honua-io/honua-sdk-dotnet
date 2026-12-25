// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;
using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.AI.Mcp.Internal;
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
            new McpRpcCall(InitializeMethod, paramElement, ProtocolHeaderMode.Omit),
            McpJsonContext.Default.McpInitializeResult,
            cancellationToken).ConfigureAwait(false);

        Volatile.Write(ref _sessionId, string.IsNullOrWhiteSpace(sessionId) ? null : sessionId);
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
            new McpRpcCall(ToolCallMethod, paramElement),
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

        using var response = await _http.SendOrFailAsync(message, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.NotFound)
        {
            var body = await ReadBodyBoundedAsync(response, cancellationToken).ConfigureAwait(false);
            throw new HonuaMcpException(
                $"Failed to terminate MCP session (HTTP {(int)response.StatusCode}).",
                HonuaHttpFailure.FromResponse(response, body));
        }
    }

    private const string ToolCallMethod = "tools/call";
    private const string InitializeMethod = "initialize";

    private static HonuaResponseReader Answers { get; } =
        new(static (message, failure) => new HonuaMcpException(message, failure));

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
        if (call.Method != ToolCallMethod)
        {
            request.MarkRead();
        }

        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        var sessionId = TryReadHeader(response, SessionHeaderName);
        var answers = Answers.AnswerTo(request);
        var body = response.IsSuccessStatusCode && IsEventStream(response)
            ? await ReadStreamedAnswerAsync(response, id, cancellationToken).ConfigureAwait(false)
                ?? throw answers.Invalid($"The MCP event stream ended without an answer to '{call.Method}'.", string.Empty)
            : await ReadBodyBoundedAsync(response, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            ThrowForErrorResponse(response, body);
        }

        var rpc = answers.Read(body, McpJsonContext.Default.McpJsonRpcResponseEnvelope, $"MCP answer to '{call.Method}'");
        if (!McpSseResponseParser.Answers(rpc, id))
        {
            throw answers.Invalid($"The MCP server answered another request than '{call.Method}'.", body);
        }

        if (rpc.Error is { } error)
        {
            var errorMessage = string.IsNullOrWhiteSpace(error.Message)
                ? $"MCP JSON-RPC call '{call.Method}' failed with code {error.Code}."
                : error.Message;
            throw new HonuaMcpException(
                errorMessage,
                HonuaHttpFailure.FromResponse(response, body))
            {
                JsonRpcErrorCode = error.Code,
                ErrorData = error.Data,
            };
        }

        if (rpc.Result is not { } resultElement)
        {
            throw answers.Invalid($"MCP server response for '{call.Method}' did not contain a result.", body);
        }

        var typed = answers.Interpret(body, $"MCP result for '{call.Method}'", () => resultElement.Deserialize(resultTypeInfo));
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
        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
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

        // An initialize that names an expired session is refused like any other call.
        var sessionId = envelope.Method == InitializeMethod ? null : SessionId;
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

    private Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.RequestUri = request.RequestUri is { } address ? RequestAddress.Below(_http.BaseAddress, address) : _http.BaseAddress;
        var timeouts = new RequestTimeouts(_http.Timeout, _options.TotalTimeout, SilenceSetting: "HttpClient.Timeout");
        return _http.SendWithinAsync(request, new RequestLimits(request, timeouts), cancellationToken);
    }

    private Uri CreateEndpointUri() => new(_options.EndpointPath, UriKind.RelativeOrAbsolute);

    private async Task<string> ReadBodyBoundedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var read = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, _options.MaxResponseBytes, cancellationToken).ConfigureAwait(false);
        return read.Text ?? throw TooLarge(response);
    }

    private async Task<string?> ReadStreamedAnswerAsync(HttpResponseMessage response, long id, CancellationToken cancellationToken)
    {
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var read = await McpSseResponseParser
                .ReadAnswerAsync(stream, (id, BoundedHttpContentReader.InText(_options.MaxResponseBytes)), cancellationToken).ConfigureAwait(false);
            return read.Exceeded ? throw TooLarge(response) : read.Answer;
        }
    }

    private HonuaMcpException TooLarge(HttpResponseMessage response) => new(
        $"MCP response exceeded maximum allowed size of {BoundedHttpContentReader.InText(_options.MaxResponseBytes)} bytes.",
        HonuaHttpFailure.ResponseTooLarge(response));

    private static void ThrowForErrorResponse(HttpResponseMessage response, string body)
    {
        var error = TryReadRpcError(response, body);
        throw new HonuaMcpException(
            error switch
            {
                null => HttpProblemResponse.Explain(response, body, "MCP request failed"),
                { Message: { } message } when !string.IsNullOrWhiteSpace(message) => message,
                _ => $"MCP request failed with JSON-RPC error {error.Code}.",
            },
            HonuaHttpFailure.FromResponse(response, body))
        {
            JsonRpcErrorCode = error?.Code,
            ErrorData = error?.Data,
        };
    }

    private static McpJsonRpcErrorPayload? TryReadRpcError(HttpResponseMessage response, string body)
    {
        try
        {
            var payload = IsEventStream(response) ? McpSseResponseParser.FindAnyAnswer(body) : body;
            return string.IsNullOrWhiteSpace(payload)
                ? null
                : JsonSerializer.Deserialize(payload, McpJsonContext.Default.McpJsonRpcResponseEnvelope)?.Error;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsEventStream(HttpResponseMessage response) => string.Equals(
        response.Content.Headers.ContentType?.MediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase);

    private static string? TryReadHeader(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private static JsonElement ParseEmptyObject()
    {
        using var doc = JsonDocument.Parse("{}");
        return doc.RootElement.Clone();
    }
}
