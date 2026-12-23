// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.Field.Forms;

/// <summary>Submits saved, versioned published-form records to Honua Server.</summary>
public sealed class PublishedFormSubmissionClient
{
    private readonly HttpClient _httpClient;

    /// <summary>Uses a caller-configured Honua Server HTTP client.</summary>
    public PublishedFormSubmissionClient(HttpClient httpClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    private static HonuaResponseReader Receipts { get; } = HonuaResponseReader.Default.AnswerToWrite();

    /// <summary>Submits the original JSON and opens fresh streams for each evidence part.</summary>
    public async Task<PublishedFormSubmissionReceipt> SubmitAsync(
        PublishedFormSubmission submission,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(submission);
        ArgumentException.ThrowIfNullOrWhiteSpace(submission.FormId);
        ArgumentException.ThrowIfNullOrWhiteSpace(submission.RequestJson);
        ArgumentNullException.ThrowIfNull(submission.Files);
        var envelope = ReadSavedEnvelope(submission.RequestJson);
        var route = $"api/v1/forms/{Uri.EscapeDataString(submission.FormId)}/submissions";
        var uri = _httpClient.BaseAddress is { } server
            ? new Uri(server.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/" + route, UriKind.Absolute)
            : new Uri(route, UriKind.Relative);
        using var request = new HttpRequestMessage(HttpMethod.Post, uri);
        SetRequestContent(request, submission);

        using var deadline = submission.Files.Count > 0 && submission.CreateUploadDeadline is not null
            ? submission.CreateUploadDeadline(request.Content!.Headers.ContentLength
                ?? throw new ArgumentException("Multipart length is required to create an upload deadline.", nameof(submission)))
            : null;
        using var linkedCancellation = deadline is null
            ? null
            : CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, cancellationToken);
        var requestToken = linkedCancellation?.Token ?? cancellationToken;
        try
        {
            using var response = await _httpClient.SendOrFailAsync(request, requestToken).ConfigureAwait(false);
            var receipt = await ReadReceiptAsync(response, requestToken).ConfigureAwait(false);
            ValidateReceiptCorrelation(submission.FormId, envelope, receipt);
            return receipt;
        }
        catch (OperationCanceledException ex) when (deadline is { IsCancellationRequested: true } && !cancellationToken.IsCancellationRequested)
        {
            throw new HonuaHttpException(
                $"The upload to {HttpTransport.Origin(request)} did not finish within the deadline set by {nameof(submission.CreateUploadDeadline)}.",
                HonuaHttpFailure.FromTimeout(ex, request));
        }
    }

    private static async Task<PublishedFormSubmissionReceipt> ReadReceiptAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.BadRequest)
        {
            HttpProblemResponse.EnsureSuccess(response, body, "The form submission failed.");
        }

        var receipt = Receipts.AnswerIn(response).ReadOrDefault(
            body, PublishedFormReceiptJsonContext.Default.PublishedFormSubmissionReceipt, "form submission receipt");
        if (receipt?.Status is not ("accepted" or "rejected" or "failed"))
        {
            throw response.IsSuccessStatusCode
                ? Receipts.Invalid("The response is not a receipt for the submitted form version.", body)
                : HttpProblemResponse.CreateException(response, body, "The form submission failed.");
        }

        if (response.StatusCode == HttpStatusCode.BadRequest && receipt.Status == "accepted")
        {
            throw Receipts.Invalid("The response is not a receipt for the submitted form version.", body);
        }

        receipt.HttpStatusCode = response.StatusCode;
        return receipt;
    }

    private static SavedSubmissionMetadata ReadSavedEnvelope(string requestJson)
    {
        try
        {
            using var envelope = JsonDocument.Parse(requestJson);
            var body = envelope.RootElement;
            var formVersion = body.Property("formVersion").Integer() is > 0 and var version
                ? version
                : throw InvalidSubmission("formVersion", "must be a positive integer");
            if (string.IsNullOrWhiteSpace(body.Text("idempotencyKey")))
            {
                throw InvalidSubmission("idempotencyKey", "must be a string that is not empty");
            }

            return new SavedSubmissionMetadata(formVersion, ReadSentRepeatRowIds(body), ReadSentAttachments(body));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw InvalidSubmission(nameof(PublishedFormSubmission.RequestJson), "is not valid JSON", ex);
        }
    }

    private static HonuaHttpException InvalidSubmission(string field, string problem, Exception? cause = null)
    {
        var message = $"The saved form submission was not sent: {field} {problem}.";
        var failure = HonuaHttpFailure.FromClient(HonuaFailureKind.Validation, "invalid_form_submission");
        return new HonuaHttpException(message, failure with
        {
            Receipt = failure.Receipt! with { FieldErrors = [new HonuaFieldFailure { FieldId = field, Path = field, Message = message }] },
            InnerException = cause,
        });
    }

    private static Dictionary<string, string[]>? ReadSentRepeatRowIds(JsonElement body)
    {
        if (!body.TryGetProperty("repeatRowIds", out var repeatRowIds) || repeatRowIds.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var map = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var section in repeatRowIds.EnumerateObject())
        {
            if (section.Value.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            map[section.Name] = section.Value.EnumerateArray()
                .Where(static item => item.ValueKind == JsonValueKind.String)
                .Select(static item => item.GetString()!)
                .ToArray();
        }

        return map;
    }

    private static Dictionary<string, SentAttachmentMetadata> ReadSentAttachments(JsonElement body)
    {
        var map = new Dictionary<string, SentAttachmentMetadata>(StringComparer.Ordinal);
        if (!body.TryGetProperty("attachments", out var attachments) || attachments.ValueKind != JsonValueKind.Array)
        {
            return map;
        }

        foreach (var item in attachments.EnumerateArray())
        {
            var clientAttachmentId = item.Text("clientAttachmentId");
            if (string.IsNullOrWhiteSpace(clientAttachmentId))
            {
                continue;
            }

            map[clientAttachmentId] = new SentAttachmentMetadata
            {
                FieldId = item.Text("fieldId"),
                RepeatFieldId = item.Text("repeatFieldId"),
                RepeatRowId = item.Text("repeatRowId"),
                Sha256 = item.Text("sha256"),
            };
        }

        return map;
    }

    private static void ValidateReceiptCorrelation(
        string formId,
        SavedSubmissionMetadata sent,
        PublishedFormSubmissionReceipt receipt)
    {
        if (receipt.FormId != formId || receipt.FormVersion != sent.FormVersion)
        {
            throw Receipts.Invalid("The response is not a receipt for the submitted form version.");
        }

        ValidateRepeatRowIdsEcho(sent.RepeatRowIds, receipt.RepeatRowIds);
        ValidateAttachmentOutcomeEcho(sent.Attachments, receipt.AttachmentOutcomes);
    }

    private static void ValidateRepeatRowIdsEcho(
        Dictionary<string, string[]>? sent,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? echoed)
    {
        if (sent is null || echoed is null)
        {
            return;
        }

        foreach (var (sectionId, expectedIds) in sent)
        {
            if (!echoed.TryGetValue(sectionId, out var actualIds)
                || actualIds is null
                || !expectedIds.SequenceEqual(actualIds, StringComparer.Ordinal))
            {
                throw Receipts.Invalid("The server receipt repeatRowIds did not match the submitted repeat rows.");
            }
        }
    }

    private static void ValidateAttachmentOutcomeEcho(
        Dictionary<string, SentAttachmentMetadata> sent,
        IReadOnlyList<PublishedFormAttachmentOutcome>? outcomes)
    {
        if (outcomes is null)
        {
            return;
        }

        foreach (var outcome in outcomes)
        {
            ValidateAttachmentOutcome(sent, outcome);
        }
    }

    private static void ValidateAttachmentOutcome(
        Dictionary<string, SentAttachmentMetadata> sent,
        PublishedFormAttachmentOutcome outcome)
    {
        var hasEchoedRepeatField = !string.IsNullOrWhiteSpace(outcome.RepeatFieldId);
        var hasEchoedRepeatRow = !string.IsNullOrWhiteSpace(outcome.RepeatRowId);
        var hasCorrelationMetadata = hasEchoedRepeatField || hasEchoedRepeatRow || !string.IsNullOrWhiteSpace(outcome.Sha256);
        if (hasEchoedRepeatField != hasEchoedRepeatRow)
        {
            throw Receipts.Invalid("The server receipt attachment correlation was incomplete.");
        }

        if (string.IsNullOrWhiteSpace(outcome.ClientAttachmentId)
            || !sent.TryGetValue(outcome.ClientAttachmentId, out var expected))
        {
            if (hasCorrelationMetadata)
            {
                throw Receipts.Invalid("The server receipt referenced an unrecognized attachment identity.");
            }

            return;
        }

        if (MismatchesText(outcome.FieldId, expected.FieldId, StringComparison.OrdinalIgnoreCase)
            || MismatchesRepeatIdentity(outcome.RepeatFieldId, expected.RepeatFieldId, StringComparison.OrdinalIgnoreCase)
            || MismatchesRepeatIdentity(outcome.RepeatRowId, expected.RepeatRowId, StringComparison.Ordinal)
            || MismatchesText(outcome.Sha256, expected.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw Receipts.Invalid("The server receipt attachment correlation did not match the submitted evidence.");
        }
    }

    private static bool MismatchesRepeatIdentity(string? actual, string? expected, StringComparison comparison)
        => !string.IsNullOrWhiteSpace(actual)
            && (string.IsNullOrWhiteSpace(expected)
                || !string.Equals(actual.Trim(), expected.Trim(), comparison));

    private static bool MismatchesText(string? actual, string? expected, StringComparison comparison)
        => !string.IsNullOrWhiteSpace(actual)
            && !string.IsNullOrWhiteSpace(expected)
            && !string.Equals(actual.Trim(), expected.Trim(), comparison);

    private sealed record SavedSubmissionMetadata(
        int FormVersion,
        Dictionary<string, string[]>? RepeatRowIds,
        Dictionary<string, SentAttachmentMetadata> Attachments);

    private sealed class SentAttachmentMetadata
    {
        public string? FieldId { get; init; }
        public string? RepeatFieldId { get; init; }
        public string? RepeatRowId { get; init; }
        public string? Sha256 { get; init; }
    }

    private static void SetRequestContent(HttpRequestMessage request, PublishedFormSubmission submission)
    {
        var json = new StringContent(submission.RequestJson, Encoding.UTF8, "application/json");
        request.Content = json;
        if (submission.Files.Count > 0)
        {
            var multipart = new MultipartFormDataContent();
            multipart.Add(json, "submission");
            request.Content = multipart;
            foreach (var file in submission.Files)
            {
                ArgumentNullException.ThrowIfNull(file);
                file.AddTo(multipart, file.PartName);
            }
        }
    }
}

/// <summary>A saved submission and its replayable evidence.</summary>
public sealed class PublishedFormSubmission
{
    /// <summary>The published form identifier.</summary>
    public required string FormId { get; init; }

    /// <summary>The unchanged saved JSON envelope with its positive version and stable idempotency key.</summary>
    public required string RequestJson { get; init; }

    /// <summary>Named evidence parts whose bytes must remain unchanged across retries.</summary>
    public IReadOnlyList<PublishedFormPart> Files { get; init; } = [];

    /// <summary>Creates an optional upload deadline from the complete multipart length, requiring seekable streams.</summary>
    public Func<long, CancellationTokenSource>? CreateUploadDeadline { get; init; }

    /// <summary>Creates a replayable submission from a typed envelope and optional evidence parts.</summary>
    public static PublishedFormSubmission Create(
        string formId,
        PublishedFormSubmissionEnvelope envelope,
        IReadOnlyList<PublishedFormPart>? files = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formId);
        ArgumentNullException.ThrowIfNull(envelope);
        return new PublishedFormSubmission
        {
            FormId = formId,
            RequestJson = envelope.ToJson(),
            Files = files ?? [],
        };
    }
}

/// <summary>An evidence part whose opener returns a fresh stream owned and disposed by the client.</summary>
public sealed record PublishedFormPart(string PartName, string FileName, string ContentType, Func<Stream> OpenRead)
{
    internal void AddTo(MultipartFormDataContent multipart, string partName)
    {
        var contentType = MediaTypeHeaderValue.Parse(ContentType);
        // MultipartFormDataContent owns the content after Add succeeds.
#pragma warning disable CA2000
        var content = new StreamContent(OpenRead());
#pragma warning restore CA2000
        try
        {
            content.Headers.ContentType = contentType;
            multipart.Add(content, partName, FileName);
        }
        catch
        {
            content.Dispose();
            throw;
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PublishedFormSubmissionReceipt))]
internal sealed partial class PublishedFormReceiptJsonContext : JsonSerializerContext;
