// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Grpc;

// A gRPC channel drops the path of its address, so the path is added to each call.
internal sealed class GrpcBasePathHandler(string basePath) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var address = new UriBuilder(request.RequestUri!);
        address.Path = basePath + address.Path;
        request.RequestUri = address.Uri;
        return base.SendAsync(request, cancellationToken);
    }
}
