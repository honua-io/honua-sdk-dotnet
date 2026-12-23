// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Grpc;

// The gRPC library turns a redirect or a refused HTTP request into a status that is retried. A negative pushback stops it.
internal sealed class GrpcHttpErrorHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode && !HonuaFailureReceiptFactory.FromHttpStatus((int)response.StatusCode).Retryable)
        {
            response.Headers.Remove("grpc-retry-pushback-ms");
            response.Headers.Add("grpc-retry-pushback-ms", "-1");
        }

        return response;
    }
}
