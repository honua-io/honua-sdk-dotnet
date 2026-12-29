// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Grpc;

// The gRPC library turns a redirect or a refused HTTP request into a status that is retried. A negative pushback stops it.
// It also drops the body of an answer that is not gRPC, so the explanation in that body travels on in a header.
internal sealed class GrpcHttpErrorHandler : DelegatingHandler
{
    // The gRPC library decodes the value of a header with this ending from Base64.
    public const string ExplanationHeader = "honua-sdk-http-explanation-bin";

    // The status is the answer, so an explanation that does not arrive is left out.
    private static readonly TimeSpan ExplanationWait = TimeSpan.FromSeconds(2);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        try
        {
            if (!response.IsSuccessStatusCode && !HonuaFailureReceiptFactory.FromHttpStatus((int)response.StatusCode).Retryable)
            {
                response.Headers.Remove("grpc-retry-pushback-ms");
                response.Headers.Add("grpc-retry-pushback-ms", "-1");
            }

            response.Headers.Remove(ExplanationHeader);
            if (await ReadExplanationAsync(response.Content, cancellationToken).ConfigureAwait(false) is { } explanation)
            {
                response.Headers.Add(ExplanationHeader, Convert.ToBase64String(Encoding.UTF8.GetBytes(explanation)));
            }

            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private static async Task<string?> ReadExplanationAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (!IsJson(content.Headers.ContentType))
        {
            return null;
        }

        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        wait.CancelAfter(ExplanationWait);
        try
        {
            return ServerExplanation.In(
                await BoundedHttpContentReader.ReadBoundedErrorStringAsync(content, wait.Token).ConfigureAwait(false));
        }
        catch (Exception cutOff) when (cutOff is HttpRequestException or IOException
            || (cutOff is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    private static bool IsJson(MediaTypeHeaderValue? contentType) => contentType?.MediaType is { } mediaType
        && (mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || (mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase)
                && !mediaType.StartsWith("application/grpc", StringComparison.OrdinalIgnoreCase)));
}
