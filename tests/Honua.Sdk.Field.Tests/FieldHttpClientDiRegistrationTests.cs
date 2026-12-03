// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.Field.Tests;

public sealed class FieldHttpClientDiRegistrationTests
{
    [Fact]
    public async Task AddHonuaWorkTask_AndPublishedFormSubmission_WireAuthAndResilience()
    {
        var seenHeaders = new List<string?>();
        var services = new ServiceCollection();
        services.AddHonuaWorkTask(new Uri("https://honua.example.test/"), o =>
        {
            o.ApiKey = "task-key";
            o.EnableRetry = false;
            o.PrimaryHttpMessageHandlerFactory = () => new StubHandler(req =>
            {
                seenHeaders.Add(req.Headers.TryGetValues("X-API-Key", out var values) ? values.FirstOrDefault() : null);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"items":[],"nextCursor":null}""", Encoding.UTF8, "application/json"),
                };
            });
        });
        services.AddHonuaPublishedFormSubmission(new Uri("https://honua.example.test/"), o =>
        {
            o.BearerToken = "form-token";
            o.EnableRetry = false;
            o.PrimaryHttpMessageHandlerFactory = () => new StubHandler(req =>
            {
                seenHeaders.Add(req.Headers.Authorization?.ToString());
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"formId":"f1","formVersion":1,"status":"accepted","submissionId":"11111111-2222-3333-4444-555555555555"}""",
                        Encoding.UTF8,
                        "application/json"),
                };
            });
        });

        await using var provider = services.BuildServiceProvider();
        var workTasks = provider.GetRequiredService<WorkTaskClient>();
        var submissions = provider.GetRequiredService<PublishedFormSubmissionClient>();

        var page = await workTasks.ListAssignedAsync(new AssignedWorkTaskQuery { ServiceId = "svc", Assignee = "tech-1" });
        Assert.Empty(page.Items);

        var receipt = await submissions.SubmitAsync(new PublishedFormSubmission
        {
            FormId = "f1",
            RequestJson = """{"formVersion":1,"idempotencyKey":"k-1","answers":{}}""",
            Files = [],
        });
        Assert.Equal("accepted", receipt.Status);
        Assert.Equal(["task-key", "Bearer form-token"], seenHeaders);
    }

    [Fact]
    public void FieldDiRegistration_RejectsMissingBaseAddress()
    {
        Assert.Throws<HonuaConfigurationException>(() =>
            new ServiceCollection().AddHonuaWorkTask(o => o.BaseAddress = null));
        Assert.Throws<HonuaConfigurationException>(() =>
            new ServiceCollection().AddHonuaPublishedFormSubmission(o => o.BaseAddress = null));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
