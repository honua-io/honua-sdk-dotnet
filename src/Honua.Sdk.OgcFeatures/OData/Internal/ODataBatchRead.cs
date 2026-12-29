// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.OgcFeatures.OData.Internal;

// OData sends a read whose address is too long inside the body of a $batch request.
internal static class ODataBatchRead
{
    private const string OperationId = "1";

    public static HttpRequestMessage? WrapTooLong(HttpRequestMessage read, ODataAddress address)
    {
        if (read.Method != HttpMethod.Get || !IsTooLong(read.RequestUri!, address, out var target))
        {
            return null;
        }

        var operation = new ODataBatchOperationWire
        {
            Id = OperationId,
            Method = read.Method.Method,
            Url = target,
            Headers = read.Headers.ToDictionary(header => header.Key, header => string.Join(", ", header.Value)),
        };
        var json = JsonSerializer.Serialize(
            new ODataBatchRequestWire { Requests = [operation] }, ODataJsonContext.Default.ODataBatchRequestWire);
        var batch = new HttpRequestMessage(HttpMethod.Post, new Uri($"{address.BasePath}/$batch", UriKind.Relative))
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        batch.Headers.Accept.ParseAdd("application/json");
        batch.MarkRead();
        return batch;
    }

    public static bool IsTooLong(Uri uri, ODataAddress address) => IsTooLong(uri, address, out _);

    public static HttpResponseMessage Unwrap(HttpResponseMessage batchResponse, string batchBody)
    {
        var batch = ODataResponseParser.Reader.Read(batchBody, ODataJsonContext.Default.ODataBatchResponseWire, "OData batch response");
        var answer = batch.Responses?.FirstOrDefault(response => response.Id == OperationId);
        if (answer is not { Status: >= 200 and <= 599 })
        {
            throw ODataResponseParser.Reader.Invalid("The OData batch response does not hold an answer to the read.", batchBody);
        }

        var response = new HttpResponseMessage((HttpStatusCode)answer.Status)
        {
            RequestMessage = batchResponse.RequestMessage,
            Content = new StringContent(TextOf(answer.Body), Encoding.UTF8),
        };
        foreach (var (name, value) in answer.Headers ?? [])
        {
            if (!response.Headers.TryAddWithoutValidation(name, value))
            {
                response.Content.Headers.Remove(name);
                response.Content.Headers.TryAddWithoutValidation(name, value);
            }
        }

        return response;
    }

    private static bool IsTooLong(Uri uri, ODataAddress address, [NotNullWhen(true)] out string? target)
    {
        target = null;
        if (address.BaseAddress is null)
        {
            return false;
        }

        var absolute = RequestAddress.Below(address.BaseAddress, uri);
        var root = RequestAddress.Below(address.BaseAddress, new Uri($"{address.BasePath}/", UriKind.Relative)).AbsolutePath;
        if (absolute.AbsoluteUri.Length <= IdListLimit.MaximumAddressLength
            || !absolute.PathAndQuery.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        target = absolute.PathAndQuery[root.Length..];
        return true;
    }

    private static string TextOf(JsonElement? body) => body switch
    {
        null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => string.Empty,
        { ValueKind: JsonValueKind.String } text => text.GetString()!,
        { } json => json.GetRawText(),
    };
}

internal readonly record struct ODataAddress(Uri? BaseAddress, string BasePath);
