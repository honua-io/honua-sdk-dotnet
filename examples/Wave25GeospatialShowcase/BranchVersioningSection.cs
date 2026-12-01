// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.GeoServices.VersionManagement;

namespace Wave25GeospatialShowcase;

internal static class BranchVersioningSection
{
    public static async Task<int> RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var http = InProcessMockHandler.CreateClient(RouteRequest);
        IHonuaVersionManagementClient client = new HonuaVersionManagementClient(http);

        var created = await client.CreateVersionAsync(
            "parcels",
            new CreateVersionRequest
            {
                VersionName = "field-sprint-1",
                AccessPermission = VersionAccessLevel.Protected,
                Description = "Field parcel updates",
            },
            cancellationToken);

        var version = created.VersionInfo;

        await using (var readSession = await client.BeginReadSessionAsync("parcels", version.VersionGuid, cancellationToken))
        {
            await output.WriteLineAsync($"[Branch Versioning] Read session moment={readSession.Moment}", cancellationToken);
        }

        return await ReconcileAndPostAsync(new BranchContext(client, version, output), cancellationToken);
    }

    private sealed record BranchContext(IHonuaVersionManagementClient Client, VersionInfo Version, TextWriter Output);

    private static async Task<int> ReconcileAndPostAsync(BranchContext ctx, CancellationToken cancellationToken)
    {
        await using var editSession = await ctx.Client.BeginEditSessionAsync("parcels", ctx.Version.VersionGuid, cancellationToken);
        var reconciled = await editSession.ReconcileAsync(
            new ReconcileVersionRequest
            {
                ConflictResolution = VersionReconcilePolicy.VersionWins,
                ConflictDetection = VersionConflictDetection.ByAttribute,
            },
            cancellationToken);

        var inspected = await editSession.InspectConflictsAsync(cancellationToken);
        var resolved = await editSession.ResolveConflictsAsync(
            [new VersionConflictResolution { LayerId = 0, ObjectId = 101, Choice = VersionConflictResolutionChoice.TakeVersion }],
            cancellationToken);

        var posted = await editSession.PostAsync(cancellationToken);
        await ctx.Output.WriteLineAsync(
            $"[Branch Versioning] version={ctx.Version.VersionName} conflicts={inspected.Conflicts.Count} canPost={resolved.CanPost} posted={posted.AppliedChanges} (reconcileConflicts={reconciled.HasConflicts})",
            cancellationToken);

        return posted.AppliedChanges;
    }

    private static HttpResponseMessage RouteRequest(HttpRequestMessage request)
    {
        var segment = request.RequestUri!.AbsolutePath.Split('/')[^1];
        return InProcessMockHandler.Json(segment switch
        {
            "create" => """{"success":true,"versionInfo":{"versionGuid":"{22222222-2222-2222-2222-222222222222}","versionName":"alice.field-sprint-1","owner":"alice","access":"protected","status":"active"}}""",
            "reconcile" => """{"success":true,"hasConflicts":true,"canPost":false,"autoResolvedCount":0,"posted":false,"appliedChanges":0,"serverGeneration":9,"conflicts":[{"layerId":0,"objectId":101,"conflictType":"attribute","fieldDiffs":[{"name":"status","base":"open","default":"review","version":"closed"}]}]}""",
            "inspectConflicts" => """{"success":true,"hasConflicts":true,"conflicts":[{"layerId":0,"objectId":101,"conflictType":"attribute","fieldDiffs":[{"name":"status","base":"open","default":"review","version":"closed"}]}]}""",
            "resolveConflicts" => """{"success":true,"resolvedCount":1,"remainingConflicts":0,"canPost":true}""",
            "post" => """{"success":true,"appliedChanges":4,"serverGeneration":12}""",
            _ => """{"success":true,"moment":77}""",
        });
    }
}
