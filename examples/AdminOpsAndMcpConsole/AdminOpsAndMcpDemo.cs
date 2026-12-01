// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace AdminOpsAndMcpConsole;

public sealed record AdminOpsAndMcpSummary(
    int McpAdaptedFunctions,
    int McpFeatureCount,
    int RedrivenDeadLetters,
    string ScheduledRunJobId,
    int ImportedFeatureCount,
    int ExportedBytes);

public static class AdminOpsAndMcpDemo
{
    public static async Task<AdminOpsAndMcpSummary> RunAsync(
        TextWriter output,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);

        await output.WriteLineAsync("Honua .NET SDK MCP + Admin Ops Showcase (in-process mocks)", cancellationToken);
        await output.WriteLineAsync(string.Empty, cancellationToken);

        var (mcpFunctions, mcpCount) = await McpBridgeSection.RunAsync(output, cancellationToken);
        var (redriven, runJobId, importedCount, exportedBytes) = await AdminOpsSection.RunAsync(output, cancellationToken);

        return new AdminOpsAndMcpSummary(
            mcpFunctions,
            mcpCount,
            redriven,
            runJobId,
            importedCount,
            exportedBytes);
    }
}
