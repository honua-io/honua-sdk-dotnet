// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    /// <summary>Lists attachments for a feature in a FeatureServer layer.</summary>
    public async Task<IReadOnlyList<FeatureAttachmentInfo>> ListAttachmentsAsync(
        FeatureAttachmentListRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (serviceId, layerId) = GetAttachmentSource(request.Source);
        var path = $"{ServicePath(serviceId)}/{layerId}/{request.ObjectId}/attachments?f=json";
        var body = await GetStringAsync(path, cancellationToken).ConfigureAwait(false);
        var response = JsonSerializer.Deserialize(body, FeatureServerJsonContext.Default.FeatureServerAttachmentQueryResponse)
            ?? throw new HonuaFeatureServerException(HttpStatusCode.OK, "Failed to deserialize attachment response.", body);

        return response.AttachmentInfos
            .Select(info => ToFeatureAttachmentInfo(info, request.Source, request.ObjectId))
            .ToList();
    }

    /// <summary>Queries attachment groups for one or more object IDs in a FeatureServer layer.</summary>
    public async Task<FeatureServerAttachmentGroupsResponse> QueryAttachmentsAsync(
        string serviceId,
        int layerId,
        IReadOnlyList<long> objectIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(objectIds);
        if (objectIds.Count == 0)
        {
            return new FeatureServerAttachmentGroupsResponse();
        }

        var basePath = $"{ServicePath(serviceId)}/{layerId}/queryAttachments";
        var ids = string.Join(',', objectIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        var body = await ExecuteQueryAsync(basePath, AttachmentQueryParameters(ids, "false"), cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize(body, FeatureServerJsonContext.Default.FeatureServerAttachmentGroupsResponse)
            ?? throw new HonuaFeatureServerException(HttpStatusCode.OK, "Failed to deserialize queryAttachments response.", body);
    }

    /// <summary>Queries one feature's attachment metadata and URLs, accepting grouped and flat layer query responses.</summary>
    public async Task<IReadOnlyList<FeatureAttachmentInfo>> QueryAttachmentsAsync(
        FeatureAttachmentListRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (serviceId, layerId) = GetAttachmentSource(request.Source);
        var basePath = $"{ServicePath(serviceId)}/{layerId}/queryAttachments";
        var parameters = AttachmentQueryParameters(request.ObjectId.ToString(CultureInfo.InvariantCulture), "true");
        var body = await ExecuteQueryAsync(basePath, parameters, cancellationToken).ConfigureAwait(false);
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            return AttachmentQueryReader.Read(document.RootElement, request);
        }
        catch (JsonException ex)
        {
            throw new HonuaFeatureServerException(HttpStatusCode.BadGateway, "Invalid JSON in queryAttachments response.", body, ex);
        }
    }

    private static List<(string Key, string? Value)> AttachmentQueryParameters(string objectIds, string returnUrl) =>
        [("objectIds", objectIds), ("returnUrl", returnUrl), ("f", "json")];

    /// <summary>Downloads attachment content and metadata for a feature attachment.</summary>
    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "Response ownership is transferred to FeatureAttachmentContent.Content.")]
    public async Task<FeatureAttachmentContent> DownloadAttachmentAsync(
        FeatureAttachmentDownloadRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (serviceId, layerId) = GetAttachmentSource(request.Source);
        var path = $"{ServicePath(serviceId)}/{layerId}/{request.ObjectId}/attachments/{request.AttachmentId}";
        var response = await _http.GetAsync(
            CreateRequestUri(path), HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        await EnsureAttachmentSuccessOrDisposeAsync(response, cancellationToken).ConfigureAwait(false);

        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return BuildAttachmentContent(request, response, stream);
    }

    /// <summary>Uploads and attaches a new file to a feature in a FeatureServer layer.</summary>
    public async Task<FeatureAttachmentResult> AddAttachmentAsync(
        FeatureAttachmentAddRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (serviceId, layerId) = GetAttachmentSource(request.Source);
        var path = $"{ServicePath(serviceId)}/{layerId}/{request.ObjectId}/addAttachment";
        var spec = new AttachmentUploadSpec
        {
            Path = path,
            Content = request.Content,
            Name = request.Name,
            ContentType = request.ContentType,
            Keywords = request.Keywords,
        };
        var response = await PostAttachmentAsync(spec, cancellationToken).ConfigureAwait(false);

        return ToFeatureAttachmentResult(response.AddAttachmentResult)
            ?? throw new HonuaFeatureServerException(HttpStatusCode.OK, "FeatureServer did not return addAttachmentResult.");
    }

    /// <summary>Replaces an existing attachment on a feature in a FeatureServer layer.</summary>
    public async Task<FeatureAttachmentResult> UpdateAttachmentAsync(
        FeatureAttachmentUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (serviceId, layerId) = GetAttachmentSource(request.Source);
        var path = $"{ServicePath(serviceId)}/{layerId}/{request.ObjectId}/updateAttachment";
        var spec = new AttachmentUploadSpec
        {
            Path = path,
            Content = request.Content,
            Name = request.Name,
            ContentType = request.ContentType,
            Keywords = request.Keywords,
            AttachmentId = request.AttachmentId,
        };
        var response = await PostAttachmentAsync(spec, cancellationToken).ConfigureAwait(false);

        return ToFeatureAttachmentResult(response.UpdateAttachmentResult)
            ?? throw new HonuaFeatureServerException(HttpStatusCode.OK, "FeatureServer did not return updateAttachmentResult.");
    }

    /// <summary>Deletes an attachment from a feature in a FeatureServer layer.</summary>
    public async Task<FeatureAttachmentResult> DeleteAttachmentAsync(
        FeatureAttachmentDeleteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (serviceId, layerId) = GetAttachmentSource(request.Source);
        var path = $"{ServicePath(serviceId)}/{layerId}/{request.ObjectId}/deleteAttachments";
        var body = await PostFormAsync(
            path,
            [
                ("f", "json"),
                ("attachmentIds", request.AttachmentId.ToString(CultureInfo.InvariantCulture))
            ],
            cancellationToken).ConfigureAwait(false);
        var response = JsonSerializer.Deserialize(body, FeatureServerJsonContext.Default.FeatureServerAttachmentEditResponse)
            ?? throw new HonuaFeatureServerException(HttpStatusCode.OK, "Failed to deserialize delete attachment response.", body);

        var result = response.DeleteAttachmentResults is { Count: > 0 } results ? results[0] : null;
        return ToFeatureAttachmentResult(result)
            ?? throw new HonuaFeatureServerException(HttpStatusCode.OK, "FeatureServer did not return deleteAttachmentResults.");
    }

    private async Task EnsureAttachmentSuccessOrDisposeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        try
        {
            var body = await GeoServicesHttp.ReadStringWithLimitAsync(response, _maxResponseBytes, cancellationToken).ConfigureAwait(false);
            GeoServicesHttp.EnsureSuccess(response, body);
        }
        finally
        {
            response.Dispose();
        }
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "Response ownership is transferred to ResponseOwningStream.")]
    private static FeatureAttachmentContent BuildAttachmentContent(
        FeatureAttachmentDownloadRequest request,
        HttpResponseMessage response,
        Stream stream)
    {
        var disposition = response.Content.Headers.ContentDisposition;
        var fileName = disposition?.FileNameStar ?? disposition?.FileName;
        return new FeatureAttachmentContent
        {
            Info = new FeatureAttachmentInfo
            {
                Source = request.Source,
                ParentObjectId = request.ObjectId,
                AttachmentId = request.AttachmentId,
                Name = TrimHeaderFileName(fileName),
                ContentType = response.Content.Headers.ContentType?.MediaType,
                Size = response.Content.Headers.ContentLength,
            },
            Content = new ResponseOwningStream(stream, response),
        };
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "MultipartFormDataContent owns and disposes child HttpContent instances.")]
    private async Task<FeatureServerAttachmentEditResponse> PostAttachmentAsync(
        AttachmentUploadSpec spec,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec.Content);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.ContentType);

        using var form = BuildAttachmentMultipartForm(spec);
        using var uploadStream = new NonDisposingStream(spec.Content);
        using var attachment = new StreamContent(uploadStream);
        attachment.Headers.ContentType = MediaTypeHeaderValue.Parse(spec.ContentType);
        form.Add(attachment, "attachment", spec.Name);

        using var request = new HttpRequestMessage(HttpMethod.Post, CreateRequestUri(spec.Path)) { Content = form };
        using var response = await _http.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var body = await GeoServicesHttp.ReadStringWithLimitAsync(response, _maxResponseBytes, cancellationToken).ConfigureAwait(false);
        GeoServicesHttp.EnsureSuccess(response, body);
        return JsonSerializer.Deserialize(body, FeatureServerJsonContext.Default.FeatureServerAttachmentEditResponse)
            ?? throw new HonuaFeatureServerException(HttpStatusCode.OK, "Failed to deserialize attachment edit response.", body);
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "MultipartFormDataContent owns and disposes child HttpContent instances.")]
    private static MultipartFormDataContent BuildAttachmentMultipartForm(AttachmentUploadSpec spec)
    {
        var form = new MultipartFormDataContent();
        form.Add(new StringContent("json"), "f");

        if (!string.IsNullOrWhiteSpace(spec.Keywords))
        {
            form.Add(new StringContent(spec.Keywords), "keywords");
        }

        if (spec.AttachmentId.HasValue)
        {
            form.Add(new StringContent(spec.AttachmentId.Value.ToString(CultureInfo.InvariantCulture)), "attachmentId");
        }

        return form;
    }

    private static (string ServiceId, int LayerId) GetAttachmentSource(FeatureSource source)
    {
        if (string.IsNullOrWhiteSpace(source.ServiceId))
        {
            throw new ArgumentException("A service ID is required for FeatureServer attachments.", nameof(source));
        }

        if (!source.LayerId.HasValue)
        {
            throw new ArgumentException("A layer ID is required for FeatureServer attachments.", nameof(source));
        }

        return (source.ServiceId, source.LayerId.Value);
    }

    private static FeatureAttachmentInfo ToFeatureAttachmentInfo(
        FeatureServerAttachmentInfo info,
        FeatureSource source,
        long fallbackParentObjectId)
    {
        return new FeatureAttachmentInfo
        {
            Source = source,
            ParentObjectId = info.ParentObjectId ?? fallbackParentObjectId,
            AttachmentId = info.Id,
            GlobalId = info.GlobalId,
            Name = info.Name,
            ContentType = info.ContentType,
            Size = info.Size,
            Keywords = info.Keywords,
            Url = info.Url,
        };
    }

    private static FeatureAttachmentResult? ToFeatureAttachmentResult(FeatureServerAttachmentEditResult? result)
    {
        return result is null
            ? null
            : new FeatureAttachmentResult
            {
                AttachmentId = result.ObjectId,
                GlobalId = result.GlobalId,
                Succeeded = result.Success,
                Error = result.Error is not null ? ToFeatureEditError(result.Error) : null,
            };
    }

    private static string? TrimHeaderFileName(string? fileName)
        => string.IsNullOrWhiteSpace(fileName) ? null : fileName.Trim('"');

    private readonly record struct AttachmentUploadSpec
    {
        public required string Path { get; init; }
        public required Stream Content { get; init; }
        public required string Name { get; init; }
        public required string ContentType { get; init; }
        public string? Keywords { get; init; }
        public long? AttachmentId { get; init; }
    }
}
