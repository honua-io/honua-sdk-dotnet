// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Conversion;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Tests.Fixtures;
using Honua.Sdk.GeoServices.VersionManagement;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class FeatureServerVersionTests
{
    private const string VersionGuid = "bd3f4817-9a00-41ac-b0cc-58f78dbae0a1";
    private static readonly FeatureSource Parcels = new() { ServiceId = "parcels", LayerId = 0 };
    private static readonly SourceDescriptor ParcelsDescriptor = new()
    {
        Id = "parcels",
        Protocol = FeatureProtocolIds.GeoServicesFeatureService,
        Locator = new SourceLocator { ServiceId = "parcels", LayerId = 0 },
    };
    private static readonly ApplyEditsRequest EditInVersion = new() { ServiceId = "parcels", LayerId = 0, Deletes = [1], GdbVersion = VersionGuid };
    private static readonly FeatureServerQueryParams InVersion = new() { GdbVersion = VersionGuid };

    public static TheoryData<Func<HonuaFeatureServerClient, Task>> VersionedReads =>
    [
        client => client.QueryAsync("parcels", 0, InVersion),
        client => client.QueryCountAsync("parcels", 0, InVersion),
        client => client.QueryIdsAsync("parcels", 0, InVersion),
        client => client.QueryExtentAsync("parcels", 0, InVersion),
        client => client.QueryPagesAsync("parcels", 0, InVersion).ToListAsync().AsTask(),
        client => client.QueryRawAsync("parcels", 0, InVersion),
        client => client.QueryStatisticsAsync("parcels", 0, new FeatureServerStatisticsParams { GdbVersion = VersionGuid }),
        client => client.QueryAsync(new FeatureQueryRequest { Source = Parcels, VersionName = VersionGuid }),
        client => new HonuaSource(ParcelsDescriptor, client).QueryAsync(new SourceQuery { VersionName = VersionGuid }),
        client => client.QueryAsync("parcels", 0, RequestConverters.ToFeatureServerQueryParams(
            new QueryFeaturesRequest { ServiceId = "parcels", LayerId = 0, GdbVersion = VersionGuid })),
    ];

    public static TheoryData<Func<HonuaFeatureServerClient, Task>> VersionedEdits =>
    [
        client => client.AddFeaturesAsync("parcels", 0, [new FeatureServerFeature()], new FeatureServerEditOptions { GdbVersion = VersionGuid }),
        client => client.UpdateFeaturesAsync("parcels", 0, [new FeatureServerFeature()], new FeatureServerEditOptions { GdbVersion = VersionGuid }),
        client => client.DeleteFeaturesAsync("parcels", 0, [1], new FeatureServerEditOptions { GdbVersion = VersionGuid }),
        client => client.ApplyEditsAsync("parcels", 0, RequestConverters.ToFeatureServerEditRequest(EditInVersion)),
    ];

    [Fact]
    public async Task EditSession_SendsSharedEditsToItsVersion()
    {
        var sent = new List<string>();
        var versions = new HonuaVersionManagementClient(Server("""{"success":true,"moment":7}""", sent));
        await using var session = await versions.BeginEditSessionAsync("parcels", VersionGuid);
        var request = new FeatureEditRequest
        {
            Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
            Session = session.FeatureEdits,
            DeleteObjectIds = [1],
        };
        var features = new HonuaFeatureServerClient(Server("""{"deleteResults":[{"objectId":1,"success":true}]}""", sent));

        await features.ApplyEditsAsync(request);
        await features.ApplyIdempotentEditsAsync(request, "key");

        Assert.All(sent.TakeLast(2), body => Assert.Contains($"gdbVersion={VersionGuid}", body, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("alice.sprint", null, "alice.sprint")]
    [InlineData(null, "alice.branch", "alice.branch")]
    public async Task SessionNamedByVersionOrBranch_IsSent(string? versionName, string? branchName, string expected)
    {
        var sent = new List<string>();

        await Client(sent).ApplyEditsAsync(DeleteIn(new FeatureEditSession { SessionId = "s", VersionName = versionName, BranchName = branchName }));

        Assert.Contains($"gdbVersion={expected}", Assert.Single(sent), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task SessionWithoutAVersion_IsRefusedBeforeARequestIsSent(string? versionName)
    {
        var sent = new List<string>();

        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => Client(sent).ApplyEditsAsync(DeleteIn(new FeatureEditSession { SessionId = "s", VersionName = versionName })));

        Assert.Empty(sent);
    }

    [Fact]
    public async Task EditWithoutASession_NamesNoVersion()
    {
        var sent = new List<string>();

        await Client(sent).ApplyEditsAsync(DeleteIn(null));

        Assert.DoesNotContain("gdbVersion", Assert.Single(sent), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(VersionedReads))]
    public async Task Read_NamesItsVersion(Func<HonuaFeatureServerClient, Task> read)
    {
        var sent = new List<string>();
        var client = new HonuaFeatureServerClient(Server("""{"count":1,"objectIds":[1],"extent":{"xmin":0,"ymin":0,"xmax":1,"ymax":1},"features":[]}""", sent));

        await read(client);

        Assert.Contains($"gdbVersion={VersionGuid}", Assert.Single(sent), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(VersionedEdits))]
    public async Task EditHelper_NamesItsVersion(Func<HonuaFeatureServerClient, Task> edit)
    {
        var sent = new List<string>();

        await edit(Client(sent));

        Assert.Contains($"gdbVersion={VersionGuid}", Assert.Single(sent), StringComparison.Ordinal);
    }

    [Fact]
    public void EditFormParameters_NameTheVersion()
        => Assert.Equal(VersionGuid, RequestConverters.ToFeatureServerEditFormParameters(EditInVersion)["gdbVersion"]);

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public async Task Descriptor_SaysWhetherTheLayerTakesVersionedEdits(string isVersioned, bool expected)
    {
        var schema = await DescribeAsync($$"""{"id":0,"name":"Parcels","capabilities":"Query,Update","isDataBranchVersioned":{{isVersioned}}}""");

        Assert.Equal(expected, schema.EditCapabilities!.SupportsVersionedEditSessions);
    }

    [Fact]
    public async Task Descriptor_LeavesOutWhatTheLayerDoesNotSayAboutAField()
    {
        var schema = await DescribeAsync("""
            {"id":0,"name":"Parcels","capabilities":"Query,Update","fields":[
                {"name":"UNSAID","type":"esriFieldTypeString"},
                {"name":"NEEDED","type":"esriFieldTypeString","nullable":false,"editable":true}]}
            """);

        Assert.Equal(
            [(null, null, false), (false, true, true)],
            schema.Fields.Select(field => (field.Nullable, field.Editable, field.Required)));
    }

    private static async Task<SourceSchema> DescribeAsync(string layer)
    {
        var descriptor = await new HonuaFeatureServerClient(Server(layer, [])).GetDescriptorAsync(new SourceDescriptor
        {
            Id = "parcels",
            Protocol = FeatureProtocolIds.GeoServicesFeatureService,
            Locator = new SourceLocator { ServiceId = "parcels", LayerId = 0 },
        });
        return descriptor.Schema!;
    }

    private static HonuaFeatureServerClient Client(List<string> sent)
        => new(Server("""{"deleteResults":[{"objectId":1,"success":true}]}""", sent));

    private static FeatureEditRequest DeleteIn(FeatureEditSession? session) => new()
    {
        Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
        Session = session,
        DeleteObjectIds = [1],
    };

    private static HttpClient Server(string answer, List<string> sent) => new(new RecordingHandler(answer, sent))
    {
        BaseAddress = new Uri("https://gis.example.test"),
    };

    private sealed class RecordingHandler(string answer, List<string> sent) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            sent.Add(request.RequestUri!.Query + (request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
            return TestHelpers.CreateRawJsonResponse(answer, HttpStatusCode.OK);
        }
    }
}
