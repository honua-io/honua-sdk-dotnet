// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Auth;
using Honua.Sdk.Field.Forms;

namespace Honua.Sdk.Field.Tasks;

/// <summary>Reads explicitly assigned work tasks and submits versioned worker commands.</summary>
public sealed class WorkTaskClient
{
    private const string TaskRoute = "api/v1/tasks";
    private readonly HttpClient _httpClient;
    private readonly IHonuaActorSessionClient _actorSessionClient;

    /// <summary>Uses a caller-configured authenticated Honua Server HTTP client.</summary>
    public WorkTaskClient(HttpClient httpClient)
        : this(httpClient, new HonuaActorSessionClient(httpClient))
    {
    }

    /// <summary>Uses a caller-configured Honua HTTP client and shared authenticated actor session client.</summary>
    public WorkTaskClient(HttpClient httpClient, IHonuaActorSessionClient actorSessionClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _actorSessionClient = actorSessionClient ?? throw new ArgumentNullException(nameof(actorSessionClient));
    }

    /// <summary>Reads the authenticated workflow actor session from <c>GET api/v1/auth/session</c>.</summary>
    public Task<HonuaAuthenticatedActorSession> GetActorSessionAsync(CancellationToken cancellationToken = default)
        => _actorSessionClient.GetSessionAsync(null, cancellationToken);

    /// <summary>Reads a page for an explicit service and assignee handle, verified against the returned records.</summary>
    public async Task<WorkTaskPage> ListAssignedAsync(AssignedWorkTaskQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(query.ServiceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(query.Assignee);
        var serviceId = query.ServiceId.Trim();
        var assignee = query.Assignee.Trim();
        var url = $"{TaskRoute}?serviceId={Uri.EscapeDataString(serviceId)}&assignee={Uri.EscapeDataString(assignee)}";
        if (query.Cursor is { Length: > 0 } cursor)
        {
            url += $"&cursor={Uri.EscapeDataString(cursor)}";
        }

        if (query.Limit is { } limit)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
            url += $"&limit={limit.ToString(CultureInfo.InvariantCulture)}";
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(url, UriKind.Relative));
        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        var page = await ReadSuccessAsync(response, WorkTaskJsonContext.Default.WorkTaskPage, cancellationToken).ConfigureAwait(false);
        if (page.Items is null || page.Items.Any(task => task is null || task.ServiceId != serviceId || task.Assignee != assignee))
        {
            throw InvalidResponse(response, "The task listing contains items outside the requested service or assignee.");
        }

        return page;
    }

    /// <summary>Creates an asset-linked request with stable client-generated task and command identifiers.</summary>
    public async Task<WorkTaskReceipt> CreateAssetRequestAsync(WorkTaskAssetRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfEqual(request.TaskId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(request.CommandId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(request.ProfileId, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ServiceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.AssetId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Title);

        var body = new WorkTaskAssetRequestBody
        {
            CommandId = request.CommandId,
            TaskId = request.TaskId,
            ServiceId = request.ServiceId.Trim(),
            ProfileId = request.ProfileId,
            AssetId = request.AssetId.Trim(),
            Title = request.Title.Trim(),
            Notes = request.Notes,
        };
        return await PostAsync((body.TaskId, body.CommandId, TaskRoute, body),
            JsonContent.Create(body, WorkTaskJsonContext.Default.WorkTaskAssetRequestBody),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Submits a versioned transition with a caller-generated command identifier.</summary>
    public Task<WorkTaskReceipt> TransitionAsync(Guid taskId, WorkTaskTransitionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Action);
        ValidateCommand(taskId, request.CommandId, request.ExpectedVersion);
        return PostAsync(
            (taskId, request.CommandId, $"{TaskRoute}/{taskId:D}/transitions", null),
            JsonContent.Create(request, WorkTaskJsonContext.Default.WorkTaskTransitionRequest), cancellationToken);
    }

    /// <summary>Stages evidence for one task and returns the identifier to persist before completing it.</summary>
    public async Task<Guid> StageAttachmentAsync(Guid taskId, PublishedFormPart attachment, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(taskId, Guid.Empty);
        ArgumentNullException.ThrowIfNull(attachment);
        ArgumentException.ThrowIfNullOrWhiteSpace(attachment.PartName);
        ArgumentException.ThrowIfNullOrWhiteSpace(attachment.FileName);
        cancellationToken.ThrowIfCancellationRequested();
        using var multipart = new MultipartFormDataContent();
        using var field = new StringContent(attachment.PartName);
        multipart.Add(field, "fieldId");
        attachment.AddTo(multipart, "file");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{TaskRoute}/{taskId:D}/attachments", UriKind.Relative))
        {
            Content = multipart,
        };
        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        var receipt = await ReadSuccessAsync(response, WorkTaskJsonContext.Default.WorkTaskAttachmentResponse, cancellationToken).ConfigureAwait(false);
        if (receipt.AttachmentId == Guid.Empty)
        {
            throw InvalidResponse(response, "The attachment response is missing its staged identifier.");
        }

        return receipt.AttachmentId;
    }

    /// <summary>Submits a versioned completion with a caller-generated command identifier.</summary>
    public Task<WorkTaskReceipt> CompleteAsync(Guid taskId, WorkTaskCompletionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateCommand(taskId, request.CommandId, request.ExpectedVersion);
        return PostAsync(
            (taskId, request.CommandId, $"{TaskRoute}/{taskId:D}/completion", null),
            JsonContent.Create(request, WorkTaskJsonContext.Default.WorkTaskCompletionRequest), cancellationToken);
    }

    private async Task<WorkTaskReceipt> PostAsync(
        (Guid TaskId, Guid CommandId, string Route, WorkTaskAssetRequestBody? AssetRequest) command,
        JsonContent content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post, new Uri(command.Route, UriKind.Relative))
        {
            Content = content,
        };
        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Conflict
            && response.Headers.TryGetValues("Honua-Command-Outcome", out var outcomes)
            && outcomes.Contains("conflict", StringComparer.Ordinal))
        {
            var conflict = await ReadBodyAsync(response, WorkTaskJsonContext.Default.WorkTaskConflict, cancellationToken).ConfigureAwait(false);
            if (conflict.CommandId != command.CommandId || string.IsNullOrWhiteSpace(conflict.Reason))
            {
                throw InvalidResponse(response, "The task conflict does not identify the submitted command and reason.");
            }

            throw new WorkTaskVersionConflictException(conflict.CommandId, conflict.Reason, conflict.CurrentVersion)
                .WithFailureReceipt(HonuaFailureReceiptFactory.FromHttpResponse(response, body: null));
        }

        var receipt = await ReadSuccessAsync(response, WorkTaskJsonContext.Default.WorkTaskReceipt, cancellationToken).ConfigureAwait(false);
        if (receipt.CommandId != command.CommandId || receipt.Task?.TaskId != command.TaskId
            || receipt.Outcome is not ("accepted" or "duplicate"))
        {
            throw InvalidResponse(response, "The task receipt does not confirm acceptance of the submitted command.");
        }

        if (command.AssetRequest is { } assetRequest
            && (receipt.Task.ServiceId != assetRequest.ServiceId || receipt.Task.ProfileId != assetRequest.ProfileId
                || receipt.Task.AssetId != assetRequest.AssetId || receipt.Task.Type != assetRequest.Type
                || (assetRequest.Notes is not null && receipt.Task.Notes != assetRequest.Notes)))
        {
            throw InvalidResponse(response, "The task receipt does not match the asset-linked request.");
        }

        return receipt;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new WorkTaskApiException("The task request failed.", (int?)ex.StatusCode, ex);
        }
    }

    private static Task<T> ReadSuccessAsync<T>(HttpResponseMessage response, JsonTypeInfo<T> typeInfo,
        CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            response.EnsureSuccessStatusCode();
        }
        catch (HttpRequestException ex)
        {
            throw new WorkTaskApiException("The task response could not be read.", (int)response.StatusCode, ex)
                .WithFailureReceipt(HonuaFailureReceiptFactory.FromHttpResponse(response, body: null));
        }

        return ReadBodyAsync(response, typeInfo, cancellationToken);
    }

    private static async Task<T> ReadBodyAsync<T>(HttpResponseMessage response, JsonTypeInfo<T> typeInfo,
        CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync(typeInfo, cancellationToken).ConfigureAwait(false)
                ?? throw new JsonException("The server returned a null task response.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or InvalidOperationException)
        {
            throw new WorkTaskApiException("The task response could not be read.", (int)response.StatusCode, ex);
        }
    }

    private static WorkTaskApiException InvalidResponse(HttpResponseMessage response, string message)
        => new(message, (int)response.StatusCode, new JsonException(message));

    private static void ValidateCommand(Guid taskId, Guid commandId, long expectedVersion)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(taskId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(commandId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expectedVersion);
    }
}

/// <summary>The task request failed or the server returned an invalid task response.</summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors",
    Justification = "The protocol failure requires the underlying error and available HTTP status.")]
public sealed class WorkTaskApiException : HonuaException
{
    private HonuaFailureReceipt _failureReceipt;

    internal WorkTaskApiException(string message, int? httpStatus, Exception innerException) : base(message, innerException)
    {
        HttpStatus = httpStatus;
        _failureReceipt = httpStatus is > 0
            ? HonuaFailureReceiptFactory.FromHttpStatus(httpStatus.Value)
            : HonuaFailureReceiptFactory.FromTransportFailure();
    }

    /// <summary>HTTP status associated with the failure, when available.</summary>
    public override int? HttpStatus { get; }

    /// <summary>Normalized machine failure receipt captured from the task request failure.</summary>
    public override HonuaFailureReceipt? FailureReceipt => _failureReceipt;

    internal WorkTaskApiException WithFailureReceipt(HonuaFailureReceipt receipt)
    {
        _failureReceipt = receipt;
        return this;
    }
}

/// <summary>The server rejected a task command with a version conflict.</summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors",
    Justification = "A version conflict requires its server command identifier and version context.")]
public sealed class WorkTaskVersionConflictException : HonuaException
{
    private HonuaFailureReceipt _failureReceipt;

    internal WorkTaskVersionConflictException(Guid commandId, string reason, long? currentVersion) : base(reason)
    {
        CommandId = commandId;
        CurrentVersion = currentVersion;
        _failureReceipt = HonuaFailureReceiptFactory.FromHttpStatus(
            (int)HttpStatusCode.Conflict, protocolCode: "version_conflict");
    }

    /// <summary>Identifier of the rejected command.</summary>
    public Guid CommandId { get; }

    /// <summary>Current server task version, when the server supplies it.</summary>
    public long? CurrentVersion { get; }

    /// <summary>HTTP status associated with the conflict.</summary>
    public override int? HttpStatus => (int)HttpStatusCode.Conflict;

    /// <summary>Normalized machine failure receipt classifying this task version conflict.</summary>
    public override HonuaFailureReceipt? FailureReceipt => _failureReceipt;

    internal WorkTaskVersionConflictException WithFailureReceipt(HonuaFailureReceipt receipt)
    {
        _failureReceipt = receipt;
        return this;
    }
}

internal sealed record WorkTaskAssetRequestBody
{
    public required Guid CommandId { get; init; }
    public required Guid TaskId { get; init; }
    public required string ServiceId { get; init; }
    public required Guid ProfileId { get; init; }
    public required string AssetId { get; init; }
    public required string Title { get; init; }
    public string? Notes { get; init; }
    public string Type { get; } = "request";
}

internal sealed record WorkTaskAttachmentResponse(Guid AttachmentId);

internal sealed record WorkTaskConflict(Guid CommandId, string Reason, long? CurrentVersion);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(WorkTaskAttachmentResponse))]
[JsonSerializable(typeof(WorkTaskPage))]
[JsonSerializable(typeof(WorkTaskReceipt))]
[JsonSerializable(typeof(WorkTaskTransitionRequest))]
[JsonSerializable(typeof(WorkTaskCompletionRequest))]
[JsonSerializable(typeof(WorkTaskConflict))]
[JsonSerializable(typeof(WorkTaskAssetRequestBody))]
internal sealed partial class WorkTaskJsonContext : JsonSerializerContext;
