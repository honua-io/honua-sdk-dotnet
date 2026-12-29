namespace Honua.Sdk.SharedScenarios.Tests.Suite;

internal static class ProcessOutput
{
    /// <summary>The feature collection that is the only output of a process.</summary>
    public static JsonElement LayerIn(Dictionary<string, JsonElement> outputs) => Assert.Single(outputs).Value.GetProperty("value");
}
