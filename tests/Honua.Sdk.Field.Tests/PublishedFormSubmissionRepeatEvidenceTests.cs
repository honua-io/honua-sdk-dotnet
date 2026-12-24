// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Tests;

public sealed class PublishedFormSubmissionRepeatEvidenceTests
{
    private static readonly byte[] PhotoRowOne = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p9sAAAAASUVORK5CYII=");

    private static readonly byte[] PhotoRowTwo = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    [Fact]
    public async Task SubmitAsync_WithRepeatRowEnvelope_CorrelatesRepeatRowsAndHashesAcrossReplay()
    {
        var hashOne = Convert.ToHexStringLower(SHA256.HashData(PhotoRowOne));
        var hashTwo = Convert.ToHexStringLower(SHA256.HashData(PhotoRowTwo));
        var submission = PublishedFormSubmission.Create("bridge-inspection", CreateRepeatEnvelope(hashOne, hashTwo),
        [
            new PublishedFormPart("file0", "row1.png", "image/png", () => new MemoryStream(PhotoRowOne)),
            new PublishedFormPart("file1", "row2.png", "image/png", () => new MemoryStream(PhotoRowTwo)),
        ]);

        var requests = 0;
        using var http = CreateHttp(async (request, ct) =>
        {
            await AssertRepeatMultipartPayloadAsync(request, (hashOne, hashTwo), ct);
            return CreateAcceptedRepeatReceipt((hashOne, hashTwo), ++requests);
        });

        var client = new PublishedFormSubmissionClient(http);
        var first = await client.SubmitAsync(submission);
        var replay = await client.SubmitAsync(submission);

        Assert.False(first.IdempotentReplay);
        Assert.True(replay.IdempotentReplay);
        Assert.Equal(["row-1", "row-2"], first.RepeatRowIds!["defects"]);
        var rowOneOutcome = Assert.Single(first.FindRepeatRowAttachments("defects", "row-1"));
        var rowTwoOutcome = Assert.Single(first.FindRepeatRowAttachments("defects", "row-2"));
        Assert.Equal(101L, rowOneOutcome.AttachmentId);
        Assert.Equal(hashOne, rowOneOutcome.Sha256);
        Assert.Equal(102L, rowTwoOutcome.AttachmentId);
        Assert.Equal(hashTwo, rowTwoOutcome.Sha256);
        Assert.Equal(first.AttachmentOutcomes, replay.AttachmentOutcomes);
    }

    [Fact]
    public async Task SubmitAsync_PartWithAnInvalidContentType_IsRefused()
    {
        var submission = PublishedFormSubmission.Create("bridge-inspection", CreateRepeatEnvelope("one", "two"),
            [new PublishedFormPart("file0", "row1.png", "png", () => new MemoryStream(PhotoRowOne))]);
        using var http = CreateHttp((_, _) => throw new InvalidOperationException("The form was sent."));

        await Assert.ThrowsAsync<ArgumentException>(() => new PublishedFormSubmissionClient(http).SubmitAsync(submission));
    }

    private static async Task AssertRepeatMultipartPayloadAsync(
        HttpRequestMessage request,
        (string HashOne, string HashTwo) hashes,
        CancellationToken cancellationToken)
    {
        var multipart = Assert.IsType<MultipartFormDataContent>(request.Content);
        var jsonPart = await multipart.First().ReadAsStringAsync(cancellationToken);
        using var doc = JsonDocument.Parse(jsonPart);
        var root = doc.RootElement;
        var rowIds = root.GetProperty("repeatRowIds").GetProperty("defects").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(["row-1", "row-2"], rowIds);
        var attachments = root.GetProperty("attachments").EnumerateArray().ToArray();
        Assert.Equal("defects", attachments[0].GetProperty("repeatFieldId").GetString());
        Assert.Equal("row-1", attachments[0].GetProperty("repeatRowId").GetString());
        Assert.Equal(hashes.HashOne, attachments[0].GetProperty("sha256").GetString());
        Assert.Equal("row-2", attachments[1].GetProperty("repeatRowId").GetString());
        Assert.Equal(hashes.HashTwo, attachments[1].GetProperty("sha256").GetString());
    }

    private static HttpResponseMessage CreateAcceptedRepeatReceipt((string HashOne, string HashTwo) hashes, int attempt)
        => JsonResponse(HttpStatusCode.OK, $$"""
            {
              "submissionId": "85afc68d-b063-4236-b24c-daed78a6ce2a",
              "formId": "bridge-inspection",
              "formVersion": 2,
              "status": "accepted",
              "operation": "create",
              "targetFeatureId": 55,
              "editOutcome": { "succeeded": true, "created": 1, "updated": 0, "deleted": 0 },
              "repeatRowIds": { "defects": ["row-1", "row-2"] },
              "attachmentOutcomes": [
                { "clientAttachmentId": "att-1", "fieldId": "defect_photo", "repeatFieldId": "defects", "repeatRowId": "row-1", "sha256": "{{hashes.HashOne}}", "status": "accepted", "attachmentId": 101, "privacyApplied": true },
                { "clientAttachmentId": "att-2", "fieldId": "defect_photo", "repeatFieldId": "defects", "repeatRowId": "row-2", "sha256": "{{hashes.HashTwo}}", "status": "accepted", "attachmentId": 102, "privacyApplied": true }
              ],
              "validationIssues": [],
              "idempotentReplay": {{(attempt > 1 ? "true" : "false")}}
            }
            """);

    [Fact]
    public async Task SubmitAsync_WithLegacyServerReceiptOmittingRepeatFields_SucceedsBackwardsCompatibly()
    {
        var hashOne = Convert.ToHexStringLower(SHA256.HashData(PhotoRowOne));
        var hashTwo = Convert.ToHexStringLower(SHA256.HashData(PhotoRowTwo));
        var submission = PublishedFormSubmission.Create("bridge-inspection", CreateRepeatEnvelope(hashOne, hashTwo));

        using var http = CreateHttp((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """
            {
              "submissionId": "85afc68d-b063-4236-b24c-daed78a6ce2a",
              "formId": "bridge-inspection",
              "formVersion": 2,
              "status": "accepted",
              "operation": "create",
              "targetFeatureId": 55,
              "editOutcome": { "succeeded": true, "created": 1, "updated": 0, "deleted": 0 },
              "attachmentOutcomes": [
                { "clientAttachmentId": "att-1", "fieldId": "defect_photo", "status": "accepted", "attachmentId": 101, "privacyApplied": true },
                { "clientAttachmentId": "att-2", "fieldId": "defect_photo", "status": "accepted", "attachmentId": 102, "privacyApplied": true }
              ],
              "validationIssues": [],
              "idempotentReplay": false
            }
            """)));

        var receipt = await new PublishedFormSubmissionClient(http).SubmitAsync(submission);

        Assert.Equal("accepted", receipt.Status);
        Assert.Null(receipt.RepeatRowIds);
        Assert.Equal(2, receipt.AttachmentOutcomes!.Count);
        Assert.Empty(receipt.FindRepeatRowAttachments("defects", "row-1"));
    }

    [Theory]
    [InlineData("row-WRONG", "HASH1", "[\"row-1\",\"row-2\"]")]
    [InlineData("row-1", "0000000000000000000000000000000000000000000000000000000000000000", "[\"row-1\",\"row-2\"]")]
    [InlineData("row-1", "HASH1", "[\"row-2\",\"row-1\"]")]
    [InlineData("row-1", "HASH1", "null")]
    public async Task SubmitAsync_WithMismatchedEchoedCorrelation_ThrowsInvalidResponse(
        string echoedRowId,
        string echoedHashToken,
        string echoedRowIdsJson)
    {
        var hashOne = Convert.ToHexStringLower(SHA256.HashData(PhotoRowOne));
        var hashTwo = Convert.ToHexStringLower(SHA256.HashData(PhotoRowTwo));
        var echoedHash = echoedHashToken == "HASH1" ? hashOne : echoedHashToken;
        var submission = PublishedFormSubmission.Create("bridge-inspection", CreateRepeatEnvelope(hashOne, hashTwo));

        using var http = CreateHttp((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, $$"""
            {
              "formId": "bridge-inspection",
              "formVersion": 2,
              "status": "accepted",
              "repeatRowIds": { "defects": {{echoedRowIdsJson}} },
              "attachmentOutcomes": [
                { "clientAttachmentId": "att-1", "fieldId": "defect_photo", "repeatFieldId": "defects", "repeatRowId": "{{echoedRowId}}", "sha256": "{{echoedHash}}", "status": "accepted", "attachmentId": 101 }
              ]
            }
            """)));

        var error = await Assert.ThrowsAsync<HonuaHttpException>(() => new PublishedFormSubmissionClient(http).SubmitAsync(submission));
        Assert.Equal(HonuaFailureKind.InvalidResponse, error.FailureKind);
    }

    [Theory]
    [InlineData("""{"clientAttachmentId":"att-top","fieldId":"photo","repeatFieldId":"defects","repeatRowId":"row-1","status":"accepted","attachmentId":101}""")]
    [InlineData("""{"clientAttachmentId":"att-top","fieldId":"photo","repeatFieldId":"defects","status":"accepted","attachmentId":101}""")]
    [InlineData("""{"clientAttachmentId":"att-unknown","fieldId":"photo","repeatFieldId":"defects","repeatRowId":"row-1","status":"accepted","attachmentId":101}""")]
    public async Task SubmitAsync_WhenTopLevelAttachmentEchoesRepeatIdentity_ThrowsInvalidResponse(string outcomeJson)
    {
        var envelope = new PublishedFormSubmissionEnvelope
        {
            FormVersion = 2,
            IdempotencyKey = "top-level-key",
            Attachments =
            [
                new PublishedFormSubmissionAttachment
                {
                    ClientAttachmentId = "att-top",
                    FieldId = "photo",
                    PartName = "file0",
                }
            ]
        };
        var submission = PublishedFormSubmission.Create("bridge-inspection", envelope);

        using var http = CreateHttp((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, $$"""
            {
              "formId": "bridge-inspection",
              "formVersion": 2,
              "status": "accepted",
              "attachmentOutcomes": [{{outcomeJson}}]
            }
            """)));

        var error = await Assert.ThrowsAsync<HonuaHttpException>(() => new PublishedFormSubmissionClient(http).SubmitAsync(submission));
        Assert.Equal(HonuaFailureKind.InvalidResponse, error.FailureKind);
    }

    [Fact]
    public void FieldRepeatInstance_And_FieldMediaAttachment_PreserveRepeatRowIdentity()
    {
        var row = new FieldRepeatInstance
        {
            RepeatRowId = "row-uuid-1",
            Values = { ["note"] = "Crack" },
            Media =
            {
                new FieldMediaAttachment
                {
                    AttachmentId = "att-1",
                    FieldId = "defect_photo",
                    RepeatFieldId = "defects",
                    RepeatRowId = "row-uuid-1",
                    MediaType = FieldMediaType.Photo,
                    Sha256 = Convert.ToHexStringLower(SHA256.HashData(PhotoRowOne)),
                }
            }
        };

        Assert.Equal("row-uuid-1", row.RepeatRowId);
        var media = Assert.Single(row.Media);
        Assert.Equal("defects", media.RepeatFieldId);
        Assert.Equal("row-uuid-1", media.RepeatRowId);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(PhotoRowOne)), media.Sha256);
    }

    private static PublishedFormSubmissionEnvelope CreateRepeatEnvelope(string hashOne, string hashTwo)
        => new()
        {
            FormVersion = 2,
            IdempotencyKey = "insp-285-key",
            Values = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
            {
                ["name"] = JsonSerializer.SerializeToElement("Bridge 7")
            },
            RepeatRowIds = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["defects"] = ["row-1", "row-2"]
            },
            Attachments =
            [
                new PublishedFormSubmissionAttachment
                {
                    ClientAttachmentId = "att-1",
                    FieldId = "defect_photo",
                    PartName = "file0",
                    Filename = "row1.png",
                    ContentType = "image/png",
                    SizeBytes = PhotoRowOne.Length,
                    RepeatFieldId = "defects",
                    RepeatRowId = "row-1",
                    Sha256 = hashOne,
                },
                new PublishedFormSubmissionAttachment
                {
                    ClientAttachmentId = "att-2",
                    FieldId = "defect_photo",
                    PartName = "file1",
                    Filename = "row2.png",
                    ContentType = "image/png",
                    SizeBytes = PhotoRowTwo.Length,
                    RepeatFieldId = "defects",
                    RepeatRowId = "row-2",
                    Sha256 = hashTwo,
                }
            ]
        };

    private static HttpClient CreateHttp(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        => new(new StubHandler(send)) { BaseAddress = new Uri("https://test.invalid/") };

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string body)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => send(request, cancellationToken);
    }
}
