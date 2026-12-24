// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class HonuaFeatureServerClientEditValidationTests
{
    [Fact]
    public async Task ApplyEditsAsync_ValidateOnly_RejectsBeforeMetadataOrEdits()
    {
        var client = TestHelpers.CreateFeatureServerClient(_ => throw new InvalidOperationException("Unexpected HTTP request."));
        var request = new FeatureEditRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            ValidateOnly = true,
            Adds = [new FeatureEditFeature()],
            Updates = [new FeatureEditFeature { ObjectId = 1 }],
            DeleteObjectIds = [42],
        };

        await Assert.ThrowsAsync<NotSupportedException>(() => client.ApplyEditsAsync(request));
    }

    [Fact]
    public async Task ApplyEditsAsync_UpdateClearingTheGeometry_ThrowsInsteadOfReportingSuccess()
    {
        var client = TestHelpers.CreateFeatureServerClient(_ => throw new InvalidOperationException("Unexpected HTTP request."));
        var request = new FeatureEditRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            Updates = [new FeatureEditFeature { ObjectId = 1, Geometry = JsonElement.Parse("null") }],
        };

        await Assert.ThrowsAsync<NotSupportedException>(() => client.ApplyEditsAsync(request));
    }

    [Theory]
    [InlineData("ROW_ID", "7")]
    [InlineData("row_id", "7")]
    [InlineData("Row_Id", "null")]
    [InlineData("Row_Id", "\"invalid\"")]
    public async Task ApplyEditsAsync_ConflictingObjectId_RejectsEntireBatch(string field, string value)
    {
        var client = TestHelpers.CreateFeatureServerClient(req =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            return Task.FromResult(TestHelpers.CreateRawJsonResponse("""{"id":0,"objectIdField":"ROW_ID"}"""));
        });
        var request = new FeatureEditRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            Adds = [new FeatureEditFeature()],
            Updates = [new FeatureEditFeature
            {
                ObjectId = 42,
                Attributes = new Dictionary<string, JsonElement>
                {
                    ["ROW_ID"] = JsonSerializer.SerializeToElement(42),
                    [field] = JsonSerializer.Deserialize<JsonElement>(value),
                },
            }],
        };

        var error = await Assert.ThrowsAsync<ArgumentException>(() => client.ApplyEditsAsync(request));
        Assert.Contains("ROW_ID", error.Message);
    }

    [Fact]
    public async Task ApplyEditsAsync_LayerDescribesNoObjectIdField_ThrowsAnSdkExceptionAndSendsNothing()
    {
        var client = TestHelpers.CreateFeatureServerClient(req =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            return Task.FromResult(TestHelpers.CreateRawJsonResponse("""{"id":0}"""));
        });
        var request = new FeatureEditRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            Updates = [new FeatureEditFeature { ObjectId = 42 }],
        };

        var error = await Assert.ThrowsAsync<HonuaFeatureServerException>(() => client.ApplyEditsAsync(request));

        Assert.Equal(("object_id_field_missing", false), (error.MachineCode, error.Retryable));
    }

    [Fact]
    public async Task ApplyEditsAsync_MatchingObjectId_EmitsConfiguredFieldOnce()
    {
        var client = TestHelpers.CreateFeatureServerClient(async req =>
        {
            if (req.Method == HttpMethod.Get)
            {
                return TestHelpers.CreateRawJsonResponse("""{"id":0,"objectIdField":"ROW_ID"}""");
            }

            var body = await req.Content!.ReadAsStringAsync().ConfigureAwait(false);
            var form = System.Web.HttpUtility.ParseQueryString(body);
            using var updates = JsonDocument.Parse(form["updates"]!);
            var attributes = updates.RootElement[0].GetProperty("attributes");
            Assert.Single(attributes.EnumerateObject());
            Assert.Equal(42, attributes.GetProperty("ROW_ID").GetInt64());
            return TestHelpers.CreateRawJsonResponse("""{"updateResults":[{"objectId":42,"success":true}]}""");
        });
        var request = new FeatureEditRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            Updates = [new FeatureEditFeature
            {
                Id = "42",
                Attributes = new Dictionary<string, JsonElement>
                {
                    ["row_id"] = JsonSerializer.SerializeToElement("42"),
                    ["Row_Id"] = JsonSerializer.SerializeToElement(42),
                },
            }],
        };

        Assert.True((await client.ApplyEditsAsync(request)).Succeeded);
    }
}
