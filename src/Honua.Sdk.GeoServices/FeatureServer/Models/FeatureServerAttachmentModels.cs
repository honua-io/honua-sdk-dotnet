// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.GeoServices.FeatureServer.Models;

/// <summary>
/// FeatureServer attachment metadata response.
/// </summary>
public sealed class FeatureServerAttachmentQueryResponse
{
    /// <summary>Attachments associated with the requested feature.</summary>
    [JsonPropertyName("attachmentInfos")]
    public IReadOnlyList<FeatureServerAttachmentInfo> AttachmentInfos { get; init; } = [];
}

/// <summary>
/// Layer <c>queryAttachments</c> response: attachment metadata grouped by parent feature.
/// </summary>
public sealed class FeatureServerAttachmentGroupsResponse
{
    /// <summary>One group per parent feature that has attachments.</summary>
    [JsonPropertyName("attachmentGroups")]
    public IReadOnlyList<FeatureServerAttachmentGroup> AttachmentGroups { get; init; } = [];
}

/// <summary>
/// The attachments of one parent feature in a <c>queryAttachments</c> response.
/// </summary>
public sealed class FeatureServerAttachmentGroup
{
    /// <summary>Parent feature object ID.</summary>
    [JsonPropertyName("parentObjectId")]
    public long ParentObjectId { get; init; }

    /// <summary>Parent feature global ID, when the layer has one.</summary>
    [JsonPropertyName("parentGlobalId")]
    public string? ParentGlobalId { get; init; }

    /// <summary>Attachments associated with the parent feature.</summary>
    [JsonPropertyName("attachmentInfos")]
    public IReadOnlyList<FeatureServerAttachmentInfo> AttachmentInfos { get; init; } = [];
}

/// <summary>
/// FeatureServer attachment metadata.
/// </summary>
public sealed class FeatureServerAttachmentInfo
{
    /// <summary>Provider attachment identifier.</summary>
    [JsonPropertyName("id")]
    public long? Id { get; init; }

    /// <summary>Parent feature object ID, when returned by the server.</summary>
    [JsonPropertyName("parentObjectId")]
    public long? ParentObjectId { get; init; }

    /// <summary>Provider global ID, when available.</summary>
    [JsonPropertyName("globalId")]
    public string? GlobalId { get; init; }

    /// <summary>Attachment file name without a path. It is null when the server sent no plain name.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init => field = DownloadFileName.WithoutPath(value); }

    /// <summary>Attachment content type.</summary>
    [JsonPropertyName("contentType")]
    public string? ContentType { get; init; }

    /// <summary>Attachment size in bytes.</summary>
    [JsonPropertyName("size")]
    public long? Size { get; init; }

    /// <summary>Provider keywords or tags.</summary>
    [JsonPropertyName("keywords")]
    public string? Keywords { get; init; }

    /// <summary>Provider URL for direct attachment access.</summary>
    [JsonPropertyName("url")]
    public Uri? Url { get; init; }
}

/// <summary>
/// FeatureServer attachment edit response.
/// </summary>
public sealed class FeatureServerAttachmentEditResponse
{
    /// <summary>Add attachment result.</summary>
    [JsonPropertyName("addAttachmentResult")]
    public FeatureServerAttachmentEditResult? AddAttachmentResult { get; init; }

    /// <summary>Update attachment result.</summary>
    [JsonPropertyName("updateAttachmentResult")]
    public FeatureServerAttachmentEditResult? UpdateAttachmentResult { get; init; }

    /// <summary>Delete attachment results.</summary>
    [JsonPropertyName("deleteAttachmentResults")]
    public IReadOnlyList<FeatureServerAttachmentEditResult>? DeleteAttachmentResults { get; init; }
}

/// <summary>
/// The outcome of a single FeatureServer attachment edit operation.
/// </summary>
public sealed class FeatureServerAttachmentEditResult
{
    /// <summary>Provider attachment identifier.</summary>
    [JsonPropertyName("objectId")]
    public long? ObjectId { get; init; }

    /// <summary>Provider global ID, when available.</summary>
    [JsonPropertyName("globalId")]
    public string? GlobalId { get; init; }

    /// <summary>Whether the operation succeeded.</summary>
    [JsonPropertyName("success")]
    public bool Success { get; init; }

    /// <summary>Error details when the operation failed.</summary>
    [JsonPropertyName("error")]
    public FeatureServerEditError? Error { get; init; }
}
