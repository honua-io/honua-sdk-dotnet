namespace Honua.Sdk.SharedScenarios.Tests.Suite;

/// <summary>A test that needs a running conformance environment.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute() => Skip = LiveTests.SkipReason;
}

/// <summary>A test with several cases that needs a running conformance environment.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class LiveTheoryAttribute : TheoryAttribute
{
    public LiveTheoryAttribute() => Skip = LiveTests.SkipReason;
}

/// <summary>Skips live tests in a plain test run. A run with <c>SDK_CONFORMANCE_REQUIRED</c> fails instead.</summary>
internal static class LiveTests
{
    public const string RequiredVariable = "SDK_CONFORMANCE_REQUIRED";

    public static string? SkipReason
        => string.IsNullOrEmpty(Environment.GetEnvironmentVariable(ConformanceEnvironment.PathVariable))
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable(RequiredVariable))
            ? $"{ConformanceEnvironment.PathVariable} names no running conformance environment."
            : null;
}
