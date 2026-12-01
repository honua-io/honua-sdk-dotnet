// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions;

/// <summary>Associates a registered SDK client role with a live base-address resolver for origin inspection.</summary>
public sealed class HonuaClientOrigin
{
    private readonly Func<IServiceProvider, Uri?> _resolver;

    /// <summary>Creates a client origin descriptor for the specified client role key and resolver.</summary>
    public HonuaClientOrigin(string clientKey, Func<IServiceProvider, Uri?> resolver)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientKey);
        ArgumentNullException.ThrowIfNull(resolver);
        ClientKey = clientKey;
        _resolver = resolver;
    }

    /// <summary>Logical client role key (for example a client interface name).</summary>
    public string ClientKey { get; }

    /// <summary>Resolves the current configured base address from the service provider.</summary>
    public Uri? ResolveBaseAddress(IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
        return _resolver(serviceProvider);
    }
}
