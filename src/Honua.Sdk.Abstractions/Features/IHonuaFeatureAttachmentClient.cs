// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Features;

/// <summary>
/// Shared feature attachment contract implemented by attachment-capable Honua clients.
/// </summary>
public interface IHonuaFeatureAttachmentClient
{
    /// <summary>
    /// Provider name for diagnostics and provider selection.
    /// </summary>
    string ProviderName { get; }

    /// <summary>
    /// Provider attachment capabilities exposed by this client.
    /// </summary>
    FeatureAttachmentCapabilities AttachmentCapabilities { get; }

    /// <summary>
    /// Lists attachments for one feature.
    /// </summary>
    Task<IReadOnlyList<FeatureAttachmentInfo>> ListAttachmentsAsync(
        FeatureAttachmentListRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Downloads one attachment.
    /// </summary>
    Task<FeatureAttachmentContent> DownloadAttachmentAsync(
        FeatureAttachmentDownloadRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds an attachment to one feature.
    /// </summary>
    Task<FeatureAttachmentResult> AddAttachmentAsync(
        FeatureAttachmentAddRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates one attachment.
    /// </summary>
    Task<FeatureAttachmentResult> UpdateAttachmentAsync(
        FeatureAttachmentUpdateRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes one attachment.
    /// </summary>
    Task<FeatureAttachmentResult> DeleteAttachmentAsync(
        FeatureAttachmentDeleteRequest request,
        CancellationToken cancellationToken = default);
}
