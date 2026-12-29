// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Reflection;
using Xunit;

namespace Honua.Sdk.Testing;

internal static class ClientInternals
{
    public static HttpClient HttpClientOf(object client)
    {
        var held = client.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Select(field => field.GetValue(client))
            .First(value => value is HttpClient || value?.GetType().Name == "HonuaRestTransport");
        return held as HttpClient ?? HttpClientOf(held!);
    }
}
