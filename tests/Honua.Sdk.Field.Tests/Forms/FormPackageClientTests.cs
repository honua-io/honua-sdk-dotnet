// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Forms.Expressions;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Tests.Forms;

public sealed class FormPackageClientTests
{
    private const string SamplePackage = """
        {
          "formId": "inspection",
          "title": "Site Inspection",
          "version": "3",
          "sections": [
            { "sectionId": "main", "label": "Main", "repeatable": false,
              "minInstances": null, "maxInstances": null,
              "fieldIds": ["name", "status", "pic"] },
            { "sectionId": "samples", "label": "Samples", "repeatable": true,
              "minInstances": 0, "maxInstances": null,
              "fieldIds": ["depth"] }
          ],
          "fields": [
            { "fieldId": "name", "label": "Name", "type": "text",
              "required": true, "sectionId": "main" },
            { "fieldId": "status", "label": "Status", "type": "select_one",
              "required": true, "sectionId": "main",
              "domain": { "choices": [
                { "code": "new", "label": "New" },
                { "code": "done", "label": "Done" } ] } },
            { "fieldId": "pic", "label": "Photo", "type": "photo",
              "required": false, "sectionId": "main" },
            { "fieldId": "depth", "label": "Depth", "type": "decimal",
              "required": false, "sectionId": "samples" }
          ]
        }
        """;

    private const string PublishedPackage = """
        {
          "formId": "inspection",
          "version": 7,
          "status": "published",
          "package": {
            "formId": "inspection",
            "schemaVersion": "honua.form-package.v1",
            "offlinePolicy": { "enabled": true },
            "submitPolicy": { "requiresGeometry": false },
            "attachmentPolicy": { "fields": [
              { "fieldId": "clip", "allowedContentTypes": ["video/mp4"], "maxCount": 1 }
            ] },
            "fields": [
              { "fieldId": "status", "type": "multiChoice", "defaultValue": [1, "ok"],
                "domain": { "choices": [{ "code": 1 }, { "code": "ok" }] } },
              { "fieldId": "quantity", "type": "number", "defaultValue": 3,
                "constraintExpression": ". > 0", "constraintMessage": "Enter a positive number" },
              { "fieldId": "total", "type": "number", "readOnly": true,
                "calculatedExpression": "$quantity * 2", "relevanceExpression": "$quantity > 0" },
              { "fieldId": "clip", "type": "media" },
              { "fieldId": "location", "type": "geometry" }
            ]
          }
        }
        """;

    [Fact]
    public async Task DownloadAsync_requests_expected_url()
    {
        var handler = new StubHandler(SamplePackage);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://server.example") };

        await new FormPackageClient(client).DownloadAsync("svc1", "inspection");

        Assert.NotNull(handler.LastRequestUri);
        Assert.Equal(
            "https://server.example/rest/services/svc1/FormServer/inspection?f=json",
            handler.LastRequestUri!.ToString());
        Assert.Equal(HttpMethod.Get, handler.LastMethod);
    }

    [Fact]
    public async Task DownloadAsync_maps_package_to_form_definition()
    {
        var handler = new StubHandler(SamplePackage);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://server.example") };

        var form = await new FormPackageClient(client).DownloadAsync("svc1", "inspection");

        Assert.Equal("inspection", form.FormId);
        Assert.Equal("Site Inspection", form.Name);
        Assert.Equal("3", form.Version);
        Assert.Equal(2, form.Sections.Count);
        Assert.False(form.Sections[0].Repeatable);
        Assert.True(form.Sections[1].Repeatable);

        var fields = form.Sections.SelectMany(s => s.Fields).ToDictionary(f => f.FieldId);
        Assert.Equal(FormFieldType.Text, fields["name"].Type);
        Assert.True(fields["name"].Required);
        Assert.Equal(FormFieldType.SingleChoice, fields["status"].Type);
        Assert.Equal(FormFieldType.Photo, fields["pic"].Type);
        Assert.Equal(FormFieldType.Numeric, fields["depth"].Type);
        Assert.Equal(["new", "done"], fields["status"].Choices.Select(c => c.Value));
        Assert.Equal(["New", "Done"], fields["status"].Choices.Select(c => c.Label));
        Assert.Equal(["name", "status", "pic"], form.Sections[0].Fields.Select(f => f.FieldId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{ not json")]
    [InlineData("{ \"title\": \"No form id\" }")]
    public async Task DownloadAsync_throws_on_empty_or_invalid_body(string body)
    {
        var handler = new StubHandler(body);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://server.example") };

        await Assert.ThrowsAsync<FormPackageException>(
            () => new FormPackageClient(client).DownloadAsync("svc1", "inspection"));
    }

    [Fact]
    public async Task DownloadAsync_throws_on_non_success_status()
    {
        var handler = new StubHandler("server exploded", HttpStatusCode.InternalServerError);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://server.example") };

        var error = await Assert.ThrowsAsync<FormPackageException>(
            () => new FormPackageClient(client).DownloadAsync("svc1", "inspection"));
        Assert.Equal(HttpStatusCode.InternalServerError, error.StatusCode);
    }

    [Fact]
    public async Task DownloadAsync_surfaces_geoservices_error_body_returned_with_http_200()
    {
        const string errorBody = """{"error":{"code":403,"message":"Token required.","details":[]}}""";
        var handler = new StubHandler(errorBody);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://server.example") };

        var ex = await Assert.ThrowsAsync<FormPackageException>(
            () => new FormPackageClient(client).DownloadAsync("svc1", "inspection"));

        Assert.Equal(403, ex.ErrorCode);
        Assert.Contains("Token required", ex.Message);
    }

    [Theory]
    [InlineData("""{"error":"Form inspection is not published."}""", "Form inspection is not published.")]
    [InlineData("""{"error":{"code":400,"message":"Invalid request.","details":["CorrelationId: 7","Unknown form."]}}""", "Invalid request: Unknown form.")]
    public async Task DownloadAsync_carries_the_servers_explanation(string errorBody, string explanation)
    {
        using var client = new HttpClient(new StubHandler(errorBody)) { BaseAddress = new Uri("https://server.example") };

        var ex = await Assert.ThrowsAsync<FormPackageException>(
            () => new FormPackageClient(client).DownloadAsync("svc1", "inspection"));

        Assert.EndsWith(explanation, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public async Task DownloadAsync_validates_arguments(string? bad)
    {
        var handler = new StubHandler(SamplePackage);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://server.example") };
        var packageClient = new FormPackageClient(client);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => packageClient.DownloadAsync(bad!, "form"));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => packageClient.DownloadAsync("svc", bad!));
    }

    [Theory]
    [InlineData("integer", FormFieldType.Numeric)]
    [InlineData("number", FormFieldType.Numeric)]
    [InlineData("date", FormFieldType.Date)]
    [InlineData("time", FormFieldType.Time)]
    [InlineData("datetime", FormFieldType.DateTime)]
    [InlineData("yesno", FormFieldType.YesNo)]
    [InlineData("boolean", FormFieldType.YesNo)]
    [InlineData("select_multiple", FormFieldType.MultipleChoice)]
    [InlineData("video", FormFieldType.Video)]
    [InlineData("audio", FormFieldType.Audio)]
    [InlineData("signature", FormFieldType.Signature)]
    [InlineData("barcode", FormFieldType.Barcode)]
    [InlineData("geopoint", FormFieldType.Location)]
    [InlineData("location", FormFieldType.Location)]
    [InlineData("calculate", FormFieldType.Calculated)]
    [InlineData("file", FormFieldType.File)]
    [InlineData("  TEXT  ", FormFieldType.Text)]
    [InlineData("totally-unknown", FormFieldType.Text)]
    public void ParseFormDefinition_maps_known_and_unknown_types(string token, FormFieldType expected)
    {
        var json = $$"""
            { "formId": "f", "sections": [ { "sectionId": "s", "label": "S", "fieldIds": ["x"] } ],
              "fields": [ { "fieldId": "x", "label": "X", "type": "{{token}}", "sectionId": "s" } ] }
            """;

        var form = FormPackageClient.ParseFormDefinition(json);
        Assert.Equal(expected, form.Sections.Single().Fields.Single().Type);
    }

    [Fact]
    public void ParseFormDefinition_honors_fieldIds_defaults_and_skips_incomplete_items()
    {
        const string package = """
            {
              "formId": "form-7",
              "version": "  ",
              "sections": [
                { "label": "No id" },
                { "sectionId": "s", "fieldIds": ["b", "a"] }
              ],
              "fields": [
                { "label": "no field id", "type": "text", "sectionId": "s" },
                { "fieldId": "a", "type": "select_one", "sectionId": "s",
                  "domain": { "choices": [ { "label": "blank" }, { "code": "k", "label": "K" } ] } },
                { "fieldId": "b", "label": "B", "type": "text", "sectionId": "other" },
                { "fieldId": "c", "label": "C", "type": "text", "sectionId": "s" }
              ]
            }
            """;

        var form = FormPackageClient.ParseFormDefinition(package);

        Assert.Equal("form-7", form.Name);
        Assert.Null(form.Version);
        var section = Assert.Single(form.Sections);
        Assert.Equal("s", section.Label);
        Assert.Equal(["b", "a"], section.Fields.Select(f => f.FieldId));
        Assert.Equal(["k"], section.Fields[1].Choices.Select(c => c.Value));
    }

    [Fact]
    public async Task DownloadPublishedAsync_maps_envelope_and_reopens_offline_cache()
    {
        var cachePath = Path.Join(Path.GetTempPath(), $"honua-form-cache-{Guid.NewGuid():N}.json");
        var handler = new StubHandler(PublishedPackage);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://s.example") };

        try
        {
            var package = await new FormPackageClient(client).DownloadPublishedAsync("inspection", cachePath);
            Assert.Equal("https://s.example/api/v1/forms/inspection", handler.LastRequestUri!.ToString());
            Assert.Equal(7, package.Version);
            Assert.False(package.RequiresGeometry);
            Assert.True(package.OfflineEnabled);

            var cached = Assert.IsType<PublishedFormPackage>(PublishedFormPackage.LoadCached("inspection", cachePath));
            var fields = Assert.Single(cached.Definition.Sections).Fields.ToDictionary(f => f.FieldId);
            Assert.Equal(FormFieldType.MultipleChoice, fields["status"].Type);
            Assert.Equal(FormFieldType.Calculated, fields["total"].Type);
            Assert.Equal(FormFieldType.Video, fields["clip"].Type);
            Assert.Equal(1, fields["clip"].Validation.MaxMediaCount);
            Assert.Equal(FormFieldType.Location, fields["location"].Type);

            var resolved = Assert.IsType<object[]>(cached.GetValueForSubmission("status", new[] { "1", "ok" }));
            Assert.Equal(1, Assert.IsType<JsonElement>(resolved[0]).GetInt32());
            Assert.Equal("ok", Assert.IsType<JsonElement>(resolved[1]).GetString());
            Assert.Equal(3L, cached.Defaults["quantity"]);
        }
        finally
        {
            if (File.Exists(cachePath))
            {
                File.Delete(cachePath);
            }
        }
    }

    [Fact]
    public async Task DownloadPublishedAsync_removes_cache_on_offline_disabled_or_not_found()
    {
        var cachePath = Path.Join(Path.GetTempPath(), $"honua-form-cache-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(cachePath, PublishedPackage);
        try
        {
            var disabledJson = PublishedPackage.Replace("\"enabled\": true", "\"enabled\": false", StringComparison.Ordinal);
            using var disabledClient = new HttpClient(new StubHandler(disabledJson)) { BaseAddress = new Uri("https://s.example") };
            var disabled = await new FormPackageClient(disabledClient).DownloadPublishedAsync("inspection", cachePath);

            Assert.False(disabled.OfflineEnabled);
            Assert.False(File.Exists(cachePath));

            await File.WriteAllTextAsync(cachePath, PublishedPackage);
            using var notFoundClient = new HttpClient(new StubHandler("{}", HttpStatusCode.NotFound)) { BaseAddress = new Uri("https://s.example") };
            var notFound = await Assert.ThrowsAsync<FormPackageException>(
                () => new FormPackageClient(notFoundClient).DownloadPublishedAsync("inspection", cachePath));
            Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
            Assert.False(File.Exists(cachePath));
        }
        finally
        {
            if (File.Exists(cachePath))
            {
                File.Delete(cachePath);
            }
        }
    }

    [Fact]
    public async Task DownloadAsync_preserves_base_address_path_prefix()
    {
        var handler = new StubHandler(SamplePackage);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://server.example/honua/") };

        await new FormPackageClient(client).DownloadAsync("svc1", "inspection");
        Assert.Equal(
            "https://server.example/honua/rest/services/svc1/FormServer/inspection?f=json",
            handler.LastRequestUri!.ToString());

        var publishedHandler = new StubHandler(PublishedPackage);
        using var publishedClient = new HttpClient(publishedHandler) { BaseAddress = new Uri("https://server.example/honua/") };
        await new FormPackageClient(publishedClient).DownloadPublishedAsync("inspection");
        Assert.Equal(
            "https://server.example/honua/api/v1/forms/inspection",
            publishedHandler.LastRequestUri!.ToString());
    }

    [Theory]
    [InlineData("""[{"code": "1", "label": "Text One"}, {"code": 1, "label": "Num One"}]""")]
    [InlineData("""[{"code": 1, "label": "Num One"}, {"code": "1", "label": "Text One"}]""")]
    public void PublishedFormPackage_handles_string_and_numeric_choice_code_collisions_in_either_order(string choicesJson)
    {
        var json = $$"""
            {
              "formId": "inspection",
              "version": 1,
              "status": "published",
              "package": {
                "formId": "inspection",
                "schemaVersion": "honua.form-package.v1",
                "fields": [
                  { "fieldId": "code", "type": "choice", "domain": { "choices": {{choicesJson}} } }
                ]
              }
            }
            """;

        var package = PublishedFormPackage.Parse("inspection", json);
        var field = Assert.Single(Assert.Single(package.Definition.Sections).Fields);
        Assert.Equal(2, field.Choices.Count);
        Assert.NotEqual(field.Choices[0].Value, field.Choices[1].Value);

        var firstRaw = Assert.IsType<JsonElement>(package.GetValueForSubmission("code", field.Choices[0].Value));
        var secondRaw = Assert.IsType<JsonElement>(package.GetValueForSubmission("code", field.Choices[1].Value));
        Assert.NotEqual(firstRaw.ValueKind, secondRaw.ValueKind);
    }

    [Fact]
    public void PublishedXlsFormExpressions_compiles_selected_and_clears_deselected_answers()
    {
        var expressions = new PublishedXlsFormExpressions(["status"], ["status", "total", "detail"]);
        var compiled = expressions.Compile("if(selected(${status}, \"open\"), 10 div 2, 7 mod 4)", "total");

        Assert.NotNull(compiled);
        var record = new FieldRecord { RecordId = "r1", FormId = "inspection" };
        var scope = PublishedXlsFormExpressions.CreateScope(record);

        expressions.SetAnswer(scope.Values, "status", new[] { "reopened" });
        Assert.Equal(3d, ExpressionEvaluator.Evaluate(compiled!, scope.Values));

        expressions.SetAnswer(scope.Values, "status", new[] { "open", "closed" });
        Assert.Equal(5d, ExpressionEvaluator.Evaluate(compiled!, scope.Values));

        expressions.SetAnswer(scope.Values, "status", Array.Empty<string>());
        Assert.False(scope.Values.ContainsKey("status"));
        Assert.Equal(3d, ExpressionEvaluator.Evaluate(compiled!, scope.Values));

        expressions.SetAnswer(scope.Values, "detail", "note");
        Assert.Equal("note", scope.Values["detail"]);
        expressions.SetAnswer(scope.Values, "detail", "");
        Assert.False(scope.Values.ContainsKey("detail"));
    }

    [Fact]
    public void FormFieldTypes_classifies_media_and_scalar_types()
    {
        Assert.True(FormFieldTypes.IsMedia(FormFieldType.Photo));
        Assert.True(FormFieldTypes.IsMedia(FormFieldType.Video));
        Assert.True(FormFieldTypes.IsMedia(FormFieldType.Audio));
        Assert.True(FormFieldTypes.IsMedia(FormFieldType.Signature));
        Assert.True(FormFieldTypes.IsMedia(FormFieldType.Sketch));
        Assert.True(FormFieldTypes.IsMedia(FormFieldType.File));
        Assert.False(FormFieldTypes.IsMedia(FormFieldType.Text));
        Assert.False(FormFieldTypes.IsMedia(FormFieldType.Location));
    }

    private sealed class StubHandler(string body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public Uri? LastRequestUri { get; private set; }
        public HttpMethod? LastMethod { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri;
            LastMethod = request.Method;
            var response = new HttpResponseMessage(status);
            response.Content = new StringContent(body, Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }
    }
}
