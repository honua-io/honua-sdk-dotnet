using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;

namespace Honua.Sdk.Admin.Tests;

public sealed class MissingDataReplyTests
{
    private static readonly Guid Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Fact]
    public async Task BulkWriteAnsweredWithoutData_IsNotReportedAsAnEmptyResult()
    {
        var client = ClientWithoutData();

        var permissions = await Assert.ThrowsAsync<HonuaAdminOperationException>(
            () => client.SetRolePermissionsAsync(Id, new SetPermissionsRequest { Permissions = [] }));
        var layers = await Assert.ThrowsAsync<HonuaAdminOperationException>(
            () => client.SetServiceLayersEnabledAsync(Id.ToString(), enabled: true));

        Assert.Equal((true, true), (permissions.FailureReceipt.WriteMayHaveCommitted, layers.FailureReceipt.WriteMayHaveCommitted));
    }

    [Fact]
    public async Task ListAnsweredWithoutData_IsNotReportedAsAnEmptyList()
    {
        var client = ClientWithoutData();
        Func<Task>[] reads =
        [
            () => client.GetRolePermissionsAsync(Id),
            () => client.ListRolesAsync(),
            () => client.ListConnectionsAsync(),
            () => client.ListServicesAsync(),
            () => client.ListAlertZonesAsync(),
            () => client.ListUsersAsync(),
        ];

        foreach (var read in reads)
        {
            await Assert.ThrowsAsync<HonuaAdminOperationException>(read);
        }
    }

    [Fact]
    public async Task FailedFolderListing_IsNotAWriteThatMayHaveBeenSaved()
    {
        var missing = await Assert.ThrowsAsync<HonuaAdminOperationException>(() => ClientWithoutData().ListFoldersAsync());
        var unreadable = await Assert.ThrowsAnyAsync<HonuaHttpException>(() => TestHelpers.CreateClient(
            _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{") })).ListFoldersAsync());

        Assert.Equal((false, false), (missing.FailureReceipt.WriteMayHaveCommitted, unreadable.FailureReceipt.WriteMayHaveCommitted));
    }

    private static HonuaAdminClient ClientWithoutData() => TestHelpers.CreateClient(
        _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"success":true}""") }));
}
