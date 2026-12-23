using System.Reflection;

namespace Honua.Sdk.SharedScenarios.Tests.Suite;

/// <summary>The SDK that the scenarios run: the source of this repository, or a published package.</summary>
internal static class SdkUnderTest
{
    private const string PackageVersionKey = "HonuaSdkPackageVersion";

    /// <summary>The version that this project was built against, or null when it was built against the source.</summary>
    public static string? PublishedVersion => typeof(SdkUnderTest).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(attribute => attribute.Key == PackageVersionKey)?.Value;

    /// <summary>The version to report. A candidate is judged by its package and never by the source.</summary>
    public static string? PackageVersionFor(string tier, string? publishedVersion)
        => tier == "candidate" && publishedVersion is null
            ? throw new InvalidOperationException($"The tier candidate runs a published package. Build with -p:{PackageVersionKey}=<version>.")
            : publishedVersion;
}
