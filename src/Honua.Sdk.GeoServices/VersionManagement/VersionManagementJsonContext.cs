// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.VersionManagement;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(VersionManagementServiceInfo))]
[JsonSerializable(typeof(VersionManagementCapabilities))]
[JsonSerializable(typeof(VersionInfo))]
[JsonSerializable(typeof(VersionListResponse))]
[JsonSerializable(typeof(VersionInfosEntry))]
[JsonSerializable(typeof(VersionInfosResponse))]
[JsonSerializable(typeof(CreateVersionResponse))]
[JsonSerializable(typeof(VersionMomentResponse))]
[JsonSerializable(typeof(VersionConflictFieldDiffInfo))]
[JsonSerializable(typeof(VersionConflictInfo))]
[JsonSerializable(typeof(ReconcileVersionResponse))]
[JsonSerializable(typeof(InspectConflictsResponse))]
[JsonSerializable(typeof(ResolveConflictsResponse))]
[JsonSerializable(typeof(PostVersionResponse))]
[JsonSerializable(typeof(VersionJobResponse))]
[JsonSerializable(typeof(VersionConflictResolutionWire[]))]
internal sealed partial class VersionManagementJsonContext : JsonSerializerContext
{
}
