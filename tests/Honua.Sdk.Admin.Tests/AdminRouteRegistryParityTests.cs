// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Honua.Sdk.Admin.Tests;

public sealed partial class AdminRouteRegistryParityTests
{
    private const int MinimumExpectedRouteCalls = 90;

    [Fact]
    public void EveryAdminClientRouteTemplate_ExistsInServerEndpointRegistry()
    {
        var repoRoot = FindRepoRoot();
        var serverRoutes = LoadServerEndpointRegistry(repoRoot);
        var sdkRoutes = ExtractAdminClientRoutes(repoRoot);

        Assert.True(
            sdkRoutes.Count >= MinimumExpectedRouteCalls,
            $"Expected at least {MinimumExpectedRouteCalls} Admin SDK route calls, but extracted {sdkRoutes.Count}.");

        var missing = sdkRoutes
            .Where(route => !serverRoutes.Contains((route.Method, route.NormalizedPath)))
            .Select(route => $"{route.FileName}:{route.LineNumber} {route.Method} {route.NormalizedPath}")
            .ToArray();

        Assert.True(
            missing.Length == 0,
            "Admin SDK routes not served by honua-server EndpointRegistry:" + Environment.NewLine + string.Join(Environment.NewLine, missing));
    }

    [Fact]
    public void RetiredManifestAndMetadataResourceRoutes_AreAbsentFromAdminClientAndRegistry()
    {
        var repoRoot = FindRepoRoot();
        var serverRoutes = LoadServerEndpointRegistry(repoRoot);
        var sdkPaths = ExtractAdminClientRoutes(repoRoot)
            .Select(route => route.NormalizedPath)
            .ToHashSet(StringComparer.Ordinal);

        string[] retiredPaths =
        [
            "/api/v1/admin/manifest",
            "/api/v1/admin/manifest/apply",
            "/api/v1/admin/metadata/resources",
            "/api/v1/admin/metadata/resources/{*}/{*}/{*}",
        ];

        foreach (var path in retiredPaths)
        {
            Assert.DoesNotContain(path, sdkPaths);
            Assert.DoesNotContain(serverRoutes, route => route.Path == path);
        }
    }

    private static HashSet<(string Method, string Path)> LoadServerEndpointRegistry(string repoRoot)
    {
        var snapshotPath = Path.Join(repoRoot, "contracts", "fixtures", "server-admin-endpoints.v1.json");
        using var document = JsonDocument.Parse(File.ReadAllText(snapshotPath));
        var routes = new HashSet<(string Method, string Path)>();
        foreach (var entry in document.RootElement.GetProperty("endpoints").EnumerateArray())
        {
            var method = entry.GetProperty("method").GetString()!;
            var path = NormalizeTemplate(entry.GetProperty("path").GetString()!);
            routes.Add((method, path));
        }

        return routes;
    }

    private static List<ExtractedRoute> ExtractAdminClientRoutes(string repoRoot)
    {
        var adminDir = Path.Join(repoRoot, "src", "Honua.Sdk.Admin");
        var files = Directory.GetFiles(adminDir, "HonuaAdminClient*.cs", SearchOption.TopDirectoryOnly)
            .OrderBy(static path => path, StringComparer.Ordinal);
        var routes = new List<ExtractedRoute>();
        foreach (var file in files)
        {
            ExtractRoutesFromFile(file, routes);
        }

        return routes;
    }

    private static void ExtractRoutesFromFile(string filePath, List<ExtractedRoute> routes)
    {
        var fileName = Path.GetFileName(filePath);
        var lines = File.ReadAllLines(filePath);
        for (var i = 0; i < lines.Length; i++)
        {
            if (IsIgnoredRouteLine(lines, i))
            {
                continue;
            }

            var normalizedPaths = RouteLiteralRegex().Matches(lines[i])
                .Select(static match => TryNormalizeSdkLiteral(match.Value, out var normalized) ? normalized : null)
                .Where(static normalized => normalized is not null);
            foreach (var normalized in normalizedPaths)
            {
                routes.Add(new ExtractedRoute(fileName, i + 1, InferHttpMethod(lines, i), normalized!));
            }
        }
    }

    private static bool IsIgnoredRouteLine(string[] lines, int index)
    {
        var line = lines[index];
        if (line.Contains("const string ", StringComparison.Ordinal)
            || line.TrimStart().StartsWith("//", StringComparison.Ordinal))
        {
            return true;
        }

        return index > 0 && lines[index - 1].Contains("private static string LayersPath(", StringComparison.Ordinal);
    }

    private static bool TryNormalizeSdkLiteral(string rawLiteral, out string normalized)
    {
        normalized = string.Empty;
        if (!ContainsRoutePrefix(rawLiteral))
        {
            return false;
        }

        var value = rawLiteral.TrimStart('$').Trim('"')
            .Replace("{ApiPrefix}", "/api/v1/admin", StringComparison.Ordinal)
            .Replace("{ConsolePrefix}", "/api/v1/console", StringComparison.Ordinal);
        value = LayersPathInterpolationRegex().Replace(value, "/api/v1/admin/connections/{*}/layers");
        value = TrailingQueryInterpolationRegex().Replace(value, string.Empty);
        normalized = NormalizeTemplate(value);
        return normalized is not ("/api/v1/admin" or "/api/v1/console");
    }

    private static bool ContainsRoutePrefix(string literal)
        => literal.Contains("{ApiPrefix}", StringComparison.Ordinal)
            || literal.Contains("{ConsolePrefix}", StringComparison.Ordinal)
            || literal.Contains("{LayersPath(", StringComparison.Ordinal)
            || literal.StartsWith("\"/api/v1/", StringComparison.Ordinal)
            || literal.StartsWith("$\"/api/v1/", StringComparison.Ordinal);

    private static string InferHttpMethod(string[] lines, int lineIndex)
    {
        if (lineIndex > 0 && lines[lineIndex - 1].EndsWith("CreateReadingPost(", StringComparison.Ordinal))
        {
            return "POST";
        }

        var start = Math.Max(0, lineIndex - 4);
        var end = Math.Min(lines.Length - 1, lineIndex + 3);
        var localMethod = MatchHttpMethod(string.Join('\n', lines[start..(end + 1)]));
        if (localMethod != "UNKNOWN")
        {
            return localMethod;
        }

        var headerStart = Math.Max(0, lineIndex - 20);
        return MatchHttpMethod(string.Join('\n', lines[headerStart..(lineIndex + 1)]));
    }

    private static string MatchHttpMethod(string window)
    {
        if (ContainsAny(window, "HttpMethod.Delete", "DeleteEnvelopeAsync", "_http.DeleteOrFailAsync")) return "DELETE";
        if (ContainsAny(window, "HttpMethod.Patch", "PatchAsync")) return "PATCH";
        if (ContainsAny(window, "HttpMethod.Put", "PutAsync", "_http.PutAsync")) return "PUT";
        if (ContainsAny(window, "HttpMethod.Post", "PostAsync", "PostRawAsync", "_http.PostOrFailAsync", "PostMultipartImportAsync", "PostObservabilityAlertLifecycleAsync")) return "POST";
        if (ContainsAny(window, "HttpMethod.Get", "GetAsync", "GetRawAsync", "GetRawTextAsync", "_http.GetOrFailAsync", "GetLayerPublishJobByUrlAsync", "GetImportJobStatusByUrlAsync", "GetExportJobStatusByUrlAsync", "ResolveImportStatusUrl", "ResolveLayerPublishStatusUrl", "BuildExportUrl", "ResolveExportStatusUrl", "GetExportOperationStatusAsync")) return "GET";
        return "UNKNOWN";
    }

    private static bool ContainsAny(string haystack, params string[] needles)
        => needles.Any(needle => haystack.Contains(needle, StringComparison.Ordinal));

    private static string NormalizeTemplate(string template)
    {
        var queryIndex = template.IndexOf('?', StringComparison.Ordinal);
        var pathOnly = queryIndex >= 0 ? template[..queryIndex] : template;
        var collapsed = RouteParameterRegex().Replace(pathOnly, "{*}");
        return collapsed.TrimEnd('/');
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Join(directory.FullName, "Honua.Sdk.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not find the honua-sdk-dotnet repository root.");
    }

    [GeneratedRegex(@"\$?""(?:\\.|[^""\\])*""", RegexOptions.CultureInvariant)]
    private static partial Regex RouteLiteralRegex();

    [GeneratedRegex(@"\{LayersPath\([^)]+\)\}", RegexOptions.CultureInvariant)]
    private static partial Regex LayersPathInterpolationRegex();

    [GeneratedRegex(@"/?\{(?:query|qs|queryString|q|AdminCatalogQuery\.[^}]+)\}$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingQueryInterpolationRegex();

    [GeneratedRegex(@"\{[^}]+\}", RegexOptions.CultureInvariant)]
    private static partial Regex RouteParameterRegex();

    private sealed record ExtractedRoute(string FileName, int LineNumber, string Method, string NormalizedPath);
}
