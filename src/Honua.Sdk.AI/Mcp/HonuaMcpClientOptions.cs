// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.AI.Mcp;

/// <summary>Configuration options for <see cref="HonuaMcpClient"/>.</summary>
public sealed class HonuaMcpClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default maximum bytes accepted for a single MCP JSON-RPC or SSE response (16 MiB).</summary>
    public const long DefaultMaxResponseBytes = 16L * 1024 * 1024;

    /// <summary>Default Streamable-HTTP MCP endpoint path (<c>/mcp</c>).</summary>
    public string EndpointPath { get; set; } = "/mcp";

    /// <summary>Default MCP protocol version sent during initialization and in <c>MCP-Protocol-Version</c> headers.</summary>
    public string ProtocolVersion { get; set; } = "2025-06-18";

    /// <summary>Client application name advertised during MCP initialization.</summary>
    public string ClientName { get; set; } = "Honua.Sdk.AI";

    /// <summary>Client version advertised during MCP initialization.</summary>
    public string ClientVersion { get; set; } = "6.0.1";

    /// <summary>Maximum allowed bytes for a single MCP response payload.</summary>
    public long MaxResponseBytes { get; set; } = DefaultMaxResponseBytes;

    internal static void Validate(HonuaMcpClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateBaseAddress(options.BaseAddress);
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua MCP");
        if (string.IsNullOrWhiteSpace(options.EndpointPath))
        {
            throw new HonuaConfigurationException("Honua MCP EndpointPath must not be empty.");
        }

        if (options.MaxResponseBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua MCP MaxResponseBytes must be positive.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua MCP");
}
