---
name: inspect-process-job
description: Use when a developer wants to investigate an existing Honua geoprocessing run using the .NET SDK, including an accepted job with missing output.
---

# Inspect a Honua process job with .NET

Use the existing job ID and a configured `HttpClient` whose base address is the server origin.

```csharp
var processes = new Honua.Sdk.Processes.HonuaProcessesClient(http);
var job = await processes.GetJobAsync(jobId);
```

Read `job.JobId`, `job.Status` and `job.Message` from that response. For support tickets, preserve the server's message verbatim. An accepted or running job is still in progress. On success, call `GetJobResultsAsync(job.JobId)` and inspect the returned outputs before reporting them. A failed job has no usable process result. Leave the existing job intact when the request is read-only.
