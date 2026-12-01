# AdminOpsAndMcpConsole

Self-contained, zero-external-server console sample demonstrating:

- **MCP Client + `Microsoft.Extensions.AI` Bridge** (`IHonuaMcpClient`, `InitializeAsync`,
  `ListToolsAsync`, `CallToolAsync`, `ListResourcesAsync`, `ReadResourceAsync`,
  `AsAIFunctionsAsync`, `AIFunction.InvokeAsync`, and `TerminateSessionAsync`).
- **Admin Ops Automation** (`IHonuaAdminAlertsClient`, `IHonuaAdminWebhookChannelsClient`,
  `IHonuaAdminSchedulesClient`, `IHonuaAdminImportClient.ImportDatasetAsync`, and
  `IHonuaAdminExportClient.ExportLayerAsync`).

## Run

No live Honua Server or environment variables are required:

```bash
dotnet run --project examples/AdminOpsAndMcpConsole/AdminOpsAndMcpConsole.csproj
```

## Related Guides

- [MCP client and Microsoft.Extensions.AI tools](../../docs/mcp-and-ai-tools.md)
- [Admin alerts, webhook channels, schedules, and dataset import/export](../../docs/admin-ops-automation.md)
