// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.AI.Mcp;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(McpJsonRpcRequestEnvelope))]
[JsonSerializable(typeof(McpJsonRpcResponseEnvelope))]
[JsonSerializable(typeof(McpInitializeParamsWire))]
[JsonSerializable(typeof(McpCursorParamsWire))]
[JsonSerializable(typeof(McpCallToolParamsWire))]
[JsonSerializable(typeof(McpReadResourceParamsWire))]
[JsonSerializable(typeof(McpInitializeResult))]
[JsonSerializable(typeof(McpListToolsResult))]
[JsonSerializable(typeof(McpCallToolResult))]
[JsonSerializable(typeof(McpListResourcesResult))]
[JsonSerializable(typeof(McpReadResourceResult))]
internal sealed partial class McpJsonContext : JsonSerializerContext;
