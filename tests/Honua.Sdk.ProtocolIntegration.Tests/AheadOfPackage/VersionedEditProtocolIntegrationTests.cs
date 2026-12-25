// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.VersionManagement;

namespace Honua.Sdk.ProtocolIntegration.Tests;

// Kept under AheadOfPackage because the published packages cannot name a version in shared queries and edit helpers.
[Trait("Category", "ProtocolIntegration")]
public sealed class VersionedEditProtocolIntegrationTests(ProtocolIntegrationFixture fixture) : IClassFixture<ProtocolIntegrationFixture>
{
    private string Service => fixture.Options.ServiceName!;

    [ProtocolIntegrationFact]
    public async Task EditInAnEditSession_IsInItsVersionOnly()
    {
        using var timeout = fixture.CreateTimeoutScope();
        var versions = fixture.VersionManagementClient;
        var name = $"sdk-{Guid.NewGuid():N}";
        var created = await versions.CreateVersionAsync(Service, new CreateVersionRequest { VersionName = name }, timeout.Token);
        var versionGuid = created.VersionInfo.VersionGuid;
        try
        {
            await using var session = await versions.BeginEditSessionAsync(Service, versionGuid, timeout.Token);
            var response = await ((IHonuaFeatureEditClient)fixture.FeatureServerClient).ApplyEditsAsync(AddIn(session.FeatureEdits, name), timeout.Token);

            Assert.True(Assert.Single(response.AddResults).Succeeded);
            Assert.Equal(1, await CountAsync(name, versionGuid, timeout.Token));
            Assert.Equal(0, await CountAsync(name, gdbVersion: null, timeout.Token));
            Assert.Equal(name, await ReadNameAsync(name, versionGuid, timeout.Token));
            Assert.Null(await ReadNameAsync(name, versionName: null, timeout.Token));

            await fixture.FeatureServerEditClient.DeleteFeaturesAsync(
                Service, fixture.Options.LayerId, [response.AddResults[0].ObjectId!.Value], new FeatureServerEditOptions { GdbVersion = versionGuid }, timeout.Token);
            Assert.Equal(0, await CountAsync(name, versionGuid, timeout.Token));
        }
        finally
        {
            await versions.DeleteVersionAsync(Service, versionGuid, CancellationToken.None);
        }
    }

    private Task<long> CountAsync(string name, string? gdbVersion, CancellationToken cancellationToken)
        => fixture.FeatureServerClient.QueryCountAsync(
            Service,
            fixture.Options.LayerId,
            new FeatureServerQueryParams { Where = $"name = '{name}'", GdbVersion = gdbVersion },
            cancellationToken);

    private async Task<string?> ReadNameAsync(string name, string? versionName, CancellationToken cancellationToken)
    {
        var result = await ((IHonuaFeatureQueryClient)fixture.FeatureServerClient).QueryAsync(
            new FeatureQueryRequest
            {
                Source = new FeatureSource { ServiceId = Service, LayerId = fixture.Options.LayerId },
                Filter = $"name = '{name}'",
                VersionName = versionName,
            },
            cancellationToken);
        return result.Features.Count == 0 ? null : result.Features[0].Attributes["name"].GetString();
    }

    private FeatureEditRequest AddIn(FeatureEditSession session, string name) => new()
    {
        Source = new FeatureSource { ServiceId = Service, LayerId = fixture.Options.LayerId },
        Session = session,
        Adds =
        [
            new FeatureEditFeature
            {
                Attributes = new Dictionary<string, JsonElement> { ["name"] = JsonSerializer.SerializeToElement(name) },
                Geometry = JsonElement.Parse("""{"x":-157.8,"y":21.3,"spatialReference":{"wkid":4326}}"""),
            },
        ],
    };
}
