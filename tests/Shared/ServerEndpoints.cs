// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Honua.Sdk.Testing;

internal sealed record SentRequest(string Method, Uri Address, string? MediaType, string? Body)
{
    public static async Task<SentRequest> ReadAsync(HttpRequestMessage request) => new(
        request.Method.Method,
        request.RequestUri!,
        request.Content?.Headers.ContentType?.MediaType,
        request.Content?.Headers.ContentType?.MediaType is "application/json" ? await request.Content.ReadAsStringAsync() : null);

    public override string ToString() => $"{Method} {Address.PathAndQuery} {Body}".TrimEnd();
}

/// <summary>The routes of the pinned server, with the query names and JSON bodies its admin and Console APIs read.</summary>
internal sealed class ServerEndpoints
{
    private readonly Endpoint[] _endpoints;

    private ServerEndpoints(string sourceRevision, Endpoint[] endpoints)
    {
        SourceRevision = sourceRevision;
        _endpoints = endpoints;
    }

    public string SourceRevision { get; }

    public static ServerEndpoints Load()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(
            Path.Join(RepositoryRoot(), "contracts", "fixtures", "server-endpoints.v1.json")));
        return new ServerEndpoints(
            document.RootElement.GetProperty("sourceRevision").GetString()!,
            [.. document.RootElement.GetProperty("endpoints").EnumerateArray().Select(Endpoint.Read)]);
    }

    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Join(directory.FullName, "Honua.Sdk.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not find the repository root.");
    }

    /// <summary>What the server cannot do with a request, given which path segments are values that the caller chose.</summary>
    public string? ProblemWith(SentRequest request, Predicate<string> isValue)
    {
        var path = Uri.UnescapeDataString(request.Address.AbsolutePath).TrimEnd('/');
        var candidates = _endpoints.Where(endpoint => endpoint.Serves(path, isValue)).ToArray();
        if (candidates.Length == 0)
        {
            return $"the server has no route for {request}";
        }

        var verbs = candidates.Where(endpoint => endpoint.Method == request.Method).ToArray();
        if (verbs.Length == 0)
        {
            return $"the server answers only {string.Join(", ", candidates.Select(endpoint => endpoint.Method).Distinct())} for {request}";
        }

        var problems = verbs.Select(endpoint => endpoint.ProblemWith(request)).ToArray();
        return problems.Contains(null) ? null : problems[0];
    }

    private sealed record Endpoint(string Method, Regex Path, HashSet<string>? Query, JsonBody? Body)
    {
        private static readonly Regex Parameter = new(@"\\\{(\\\*)*[^}]+\}", RegexOptions.CultureInvariant);

        public static Endpoint Read(JsonElement endpoint) => new(
            endpoint.GetProperty("method").GetString()!,
            PathPattern(endpoint.GetProperty("path").GetString()!.TrimEnd('/')),
            endpoint.TryGetProperty("query", out var query) ? Names(query) : null,
            endpoint.TryGetProperty("body", out var body)
                ? new JsonBody(Names(body.GetProperty("properties")), Names(body.GetProperty("required")))
                : null);

        // A segment that the client wrote itself must be one of the route's own, not the value of a route parameter.
        public bool Serves(string path, Predicate<string> isValue) =>
            Path.Match(path) is { Success: true } match && match.Groups["value"].Captures.All(value => isValue(value.Value));

        public string? ProblemWith(SentRequest request)
        {
            var unread = QueryNames(request.Address).Where(name => Query?.Contains(name) == false).ToArray();
            if (unread.Length > 0)
            {
                return $"the server does not read the query value {string.Join(", ", unread)} of {request}";
            }

            return request.MediaType is null or "application/json" ? Body?.ProblemWith(request) : null;
        }

        private static Regex PathPattern(string template) => new(
            $"^{Parameter.Replace(Regex.Escape(template), match => match.Value.Contains('*', StringComparison.Ordinal) ? ".*" : "(?<value>[^/]+)")}$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static IEnumerable<string> QueryNames(Uri address) => address.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => Uri.UnescapeDataString(pair.Split('=')[0]));

        private static HashSet<string> Names(JsonElement names) =>
            names.EnumerateArray().Select(name => name.GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private sealed record JsonBody(HashSet<string> Properties, HashSet<string> Required)
    {
        public string? ProblemWith(SentRequest request)
        {
            if (string.IsNullOrEmpty(request.Body))
            {
                return Required.Count == 0 ? null : $"the server requires a body for {request}";
            }

            using var document = JsonDocument.Parse(request.Body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return $"the server reads a JSON object from {request}";
            }

            var sent = document.RootElement.EnumerateObject().Select(property => property.Name).ToArray();
            var unread = sent.Where(name => !Properties.Contains(name)).ToArray();
            var missing = Required.Except(sent, StringComparer.OrdinalIgnoreCase).ToArray();
            return (unread, missing) switch
            {
                ({ Length: > 0 }, _) => $"the server does not read {string.Join(", ", unread)} in the body of {request}",
                (_, { Length: > 0 }) => $"the server requires {string.Join(", ", missing)} in the body of {request}",
                _ => null,
            };
        }
    }
}
