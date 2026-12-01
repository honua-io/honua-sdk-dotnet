// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using AdminOpsAndMcpConsole;

var summary = await AdminOpsAndMcpDemo.RunAsync(Console.Out);

var ok =
    summary.McpAdaptedFunctions == 1 &&
    summary.McpFeatureCount == 5 &&
    summary.RedrivenDeadLetters == 7 &&
    summary.ScheduledRunJobId == "job-42" &&
    summary.ImportedFeatureCount == 42 &&
    summary.ExportedBytes > 0;

return ok ? 0 : 1;
