// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Reflection;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.Admin.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.Admin.Tests;

public sealed class AdminMigrationClientInterfaceTests
{
    public interface ITestAdminMigrationClient : IHonuaAdminClient, IHonuaAdminMigrationClient
    {
    }

    [Fact]
    public async Task MigrationExtensions_DispatchThroughIHonuaAdminMigrationClientWithoutConcreteDowncast()
    {
        var expectedInventory = new MigrationSourceInventoryArtifact
        {
            SourceKind = "geoservices-rest",
            Source = new MigrationSourceIdentity { DisplayName = "Fake", BaseUrl = "https://gis.example.com" },
        };
        var expectedBatch = new MigrationBatchResponse
        {
            BatchId = "batch-1",
            SourceKind = "geoservices-rest",
            Status = "running",
        };

        var fake = new FakeMigrationClient(expectedInventory, expectedBatch);
        var proxy = DispatchProxy.Create<ITestAdminMigrationClient, ForwardingProxy>();
        Assert.IsAssignableFrom<ForwardingProxy>(proxy).Target = fake;

        IHonuaAdminClient client = proxy;
        var scanResult = await client.ScanMigrationSourceAsync(
            new MigrationInventoryScanRequest { SourceKind = "geoservices", SourceUrl = "https://source.example.test" },
            exportJson: true);
        var batchResult = await client.StartMigrationBatchAsync(new MigrationBatchStartRequest
        {
            SourceKind = "geoservices-rest",
            Layers =
            [
                new MigrationBatchLayerSpec
                {
                    SourceResourceId = "resource:test:layer:0",
                    ServiceUrl = "https://gis.example.com/rest/services/Test/FeatureServer",
                    LayerId = 0,
                    TableName = "parcels",
                },
            ],
        });

        Assert.Same(expectedInventory, scanResult);
        Assert.Same(expectedBatch, batchResult);
        Assert.Equal(1, fake.ScanCalls);
        Assert.Equal(1, fake.BatchStartCalls);
    }

    [Fact]
    public async Task MigrationExtensions_ThrowNotSupportedWhenClientDoesNotImplementMigrationFacet()
    {
        var adminOnly = DispatchProxy.Create<IHonuaAdminClient, ForwardingProxy>();

        var ex = await Assert.ThrowsAsync<NotSupportedException>(() =>
            adminOnly.ListGeoservicesImportJobsAsync());

        Assert.Contains(nameof(IHonuaAdminMigrationClient), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddHonuaAdmin_RegistersIHonuaAdminMigrationClient()
    {
        var services = new ServiceCollection();
        services.AddHonuaAdmin(options =>
        {
            options.BaseAddress = new Uri("https://admin.example.com");
            options.ApiKey = "test-key";
        });

        using var provider = services.BuildServiceProvider();
        var migrationClient = provider.GetRequiredService<IHonuaAdminMigrationClient>();

        Assert.IsType<HonuaAdminClient>(migrationClient);
    }

    public class ForwardingProxy : DispatchProxy
    {
        public IHonuaAdminMigrationClient? Target { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod is null || Target is null)
            {
                throw new NotImplementedException();
            }

            return targetMethod.Invoke(Target, args);
        }
    }

    private sealed class FakeMigrationClient(
        MigrationSourceInventoryArtifact inventory,
        MigrationBatchResponse batch) : IHonuaAdminMigrationClient
    {
        public int ScanCalls { get; private set; }
        public int BatchStartCalls { get; private set; }

        public Task<MigrationSourceInventoryArtifact> ScanMigrationSourceAsync(
            MigrationInventoryScanRequest request,
            bool exportJson = false,
            CancellationToken cancellationToken = default)
        {
            ScanCalls++;
            return Task.FromResult(inventory);
        }

        public Task<MigrationScanArtifactSet> ScanMigrationSourceAsync(
            MigrationInventoryScanRequest request,
            string artifactSet,
            bool exportJson = false,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<GeoservicesDiscoverResponse> DiscoverGeoservicesServiceAsync(
            GeoservicesDiscoverRequest request,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<GeoservicesImportJobResponse> StartGeoservicesImportAsync(
            GeoservicesStartImportRequest request,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<IReadOnlyList<GeoservicesImportProgress>> ListGeoservicesImportJobsAsync(
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<GeoservicesImportProgress> GetGeoservicesImportJobStatusAsync(
            string jobId,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<GeoservicesImportCancelResponse> CancelGeoservicesImportJobAsync(
            string jobId,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<GeoservicesImportProgress> WaitForGeoservicesImportJobAsync(
            string jobId,
            TimeSpan? pollInterval = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<MigrationBatchResponse> StartMigrationBatchAsync(
            MigrationBatchStartRequest request,
            CancellationToken cancellationToken = default)
        {
            BatchStartCalls++;
            return Task.FromResult(batch);
        }

        public Task<MigrationBatchResponse> GetMigrationBatchAsync(
            string batchId,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<MigrationRunListResponse> ListMigrationRunsAsync(
            MigrationRunListQuery? query = null,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<MigrationRunDto> GetMigrationRunAsync(
            string runId,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<MigrationRunDto> CancelMigrationRunAsync(
            string runId,
            string? reason = null,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<MigrationRunArtifactDownload> GetMigrationRunEvidencePackAsync(
            string runId,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<MigrationReconciliationScorecard> GetMigrationRunReconciliationScorecardAsync(
            string runId,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }
}
