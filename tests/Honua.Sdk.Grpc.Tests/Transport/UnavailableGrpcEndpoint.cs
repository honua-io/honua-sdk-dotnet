// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Globalization;
using Grpc.Core;
using Microsoft.AspNetCore.Http;

namespace Honua.Sdk.Grpc.Tests.Transport;

public sealed class UnavailableGrpcEndpoint
{
    public const string ScopeHeader = "x-test-unavailable-scope";

    private readonly ConcurrentDictionary<(string Scope, string Path), int> _calls = new();

    public int CallsReceived(string scope, string path) => _calls.GetValueOrDefault((scope, path));

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var scope = context.Request.Headers[ScopeHeader].ToString();
        if (scope.Length == 0)
        {
            await next(context);
            return;
        }

        _calls.AddOrUpdate((scope, context.Request.Path.Value!), 1, (_, calls) => calls + 1);
        context.Response.ContentType = "application/grpc";
        context.Response.Headers["grpc-status"] = ((int)StatusCode.Unavailable).ToString(CultureInfo.InvariantCulture);
        await context.Response.StartAsync();
    }
}
