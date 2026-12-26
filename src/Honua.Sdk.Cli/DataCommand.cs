// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Honua.Sdk.Cli;

internal sealed record DataCommandContext(CliStreams Streams, HttpClient Client);

internal sealed record DataInvocation(string Verb, string Target, IReadOnlyDictionary<string, string> Options)
{
    internal bool Has(string name) => Options.ContainsKey(name);

    internal string? Get(string name) => CliOptions.Get(Options, name);
}

internal readonly record struct DataEndpoint(Uri BaseUri, TimeSpan Timeout, HttpClient Client);

internal static class DataCommand
{
    internal const string LayersVerb = "layers";
    internal const string DescribeVerb = "describe";
    internal const string QueryVerb = "query";
    internal const string ExportVerb = "export";

    private const int MaxResponseBytes = 16 * 1024 * 1024;
    private const int DefaultQueryLimit = 20;
    private const string ApiKeyVariable = "HONUA_API_KEY";

    private static readonly HashSet<string> Flags = new(StringComparer.Ordinal) { "help", "json" };
    private static readonly HashSet<string> ValueOptions = new(StringComparer.Ordinal)
    {
        "base-url", "bbox", "limit", "output", "timeout-ms", "where"
    };
    private static readonly OptionGrammar Grammar = new(
        Flags,
        ValueOptions.Contains,
        static name => $"honua received an unknown option --{name}.");

    internal static bool Handles(string verb)
        => verb is LayersVerb or DescribeVerb or QueryVerb or ExportVerb;

    internal static async Task<int> RunAsync(
        string verb,
        string[] args,
        DataCommandContext context,
        CancellationToken cancellationToken)
    {
        (TextWriter output, TextWriter error) = context.Streams;
        try
        {
            if (args.Length > 0 && args[0] is "--help" or "-h")
            {
                await output.WriteLineAsync(Usage.AsMemory(), cancellationToken).ConfigureAwait(false);
                return 0;
            }

            DataInvocation invocation = Parse(verb, args);
            if (invocation.Has("help"))
            {
                await output.WriteLineAsync(Usage.AsMemory(), cancellationToken).ConfigureAwait(false);
                return 0;
            }

            return await ExecuteAsync(invocation, context, cancellationToken).ConfigureAwait(false);
        }
        catch (CliArgumentException exception)
        {
            await error.WriteLineAsync(exception.Message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 2;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or OperationCanceledException or ArgumentException)
        {
            await error.WriteLineAsync(($"honua {verb} failed: " + exception.Message).AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 1;
        }
    }

    private static async Task<int> ExecuteAsync(
        DataInvocation invocation,
        DataCommandContext context,
        CancellationToken cancellationToken)
    {
        Uri baseUri = ResolveBaseUri(invocation);
        TimeSpan timeout = TimeSpan.FromMilliseconds(CliOptions.ReadInteger(
            invocation.Get("timeout-ms"),
            new IntegerBounds
            {
                Name = "timeout-ms",
                DefaultValue = 60_000,
                Minimum = 1,
                Maximum = 300_000,
                Message = "--timeout-ms must be between 1 and 300000."
            }));

        string destination = string.Empty;
        if (invocation.Verb == ExportVerb)
        {
            destination = CliOptions.Require(invocation.Options, "output", "honua export requires --output <file.geojson>.");
        }

        string path = BuildRelativePath(invocation);
        DataEndpoint endpoint = new(baseUri, timeout, context.Client);
        (HttpStatusCode status, byte[] body) = await SendGetAsync(endpoint, path, cancellationToken).ConfigureAwait(false);
        if (status != HttpStatusCode.OK)
        {
            await context.Streams.Error.WriteLineAsync(
                $"honua {invocation.Verb} failed: server returned HTTP {(int)status}.".AsMemory(),
                cancellationToken).ConfigureAwait(false);
            return 1;
        }

        if (invocation.Verb == ExportVerb)
        {
            string written = CliFiles.WriteAtomically(destination, body);
            await context.Streams.Output.WriteLineAsync(written.AsMemory(), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (invocation.Has("json"))
        {
            await context.Streams.Output.WriteLineAsync(System.Text.Encoding.UTF8.GetString(body).AsMemory(), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        return await WriteSummaryAsync(invocation.Verb, body, context.Streams.Output, cancellationToken).ConfigureAwait(false);
    }

    private static DataInvocation Parse(string verb, string[] args)
    {
        Dictionary<string, string> options = new(StringComparer.Ordinal);
        List<string> positional = [];
        for (int index = 0; index < args.Length; index++)
        {
            string argument = args[index];
            if (argument is "-h")
            {
                options.TryAdd("help", "true");
            }
            else if (argument.StartsWith("--", StringComparison.Ordinal))
            {
                index = CliOptions.Read(new OptionRead(new OptionCursor(args, index, argument[2..]), options, Grammar));
            }
            else
            {
                positional.Add(argument);
            }
        }

        if (options.ContainsKey("help"))
        {
            return new DataInvocation(verb, string.Empty, options);
        }

        if (verb == LayersVerb && positional.Count > 0)
        {
            throw new CliArgumentException("honua layers does not accept positional arguments.");
        }

        if (verb != LayersVerb && (positional.Count != 1 || string.IsNullOrWhiteSpace(positional[0])))
        {
            throw new CliArgumentException($"honua {verb} requires a collection id.");
        }

        if (verb != LayersVerb && positional[0] is "." or "..")
        {
            throw new CliArgumentException("Collection id cannot be '.' or '..'.");
        }

        if (verb == ExportVerb && CliOptions.Get(options, "output") is null)
        {
            throw new CliArgumentException("honua export requires --output <file.geojson>.");
        }

        return new DataInvocation(verb, positional.Count == 1 ? positional[0] : string.Empty, options);
    }

    private static Uri ResolveBaseUri(DataInvocation invocation)
    {
        string baseValue = CliOptions.RequireBaseUrl(
            invocation.Get("base-url"),
            $"honua {invocation.Verb} requires --base-url or HONUA_BASE_URL.");
        Uri baseUri = DiagnosticReplay.ValidateBaseUri(baseValue);
        return baseUri.AbsolutePath is [.., '/'] ? baseUri : new Uri(baseUri.AbsoluteUri + "/");
    }

    private static string BuildRelativePath(DataInvocation invocation)
    {
        if (invocation.Verb == LayersVerb)
        {
            return "ogc/collections?f=json";
        }

        string encodedId = Uri.EscapeDataString(invocation.Target);
        if (invocation.Verb == DescribeVerb)
        {
            return $"ogc/collections/{encodedId}?f=json";
        }

        List<string> query = ["f=json"];
        if (invocation.Verb == QueryVerb || invocation.Get("limit") is not null)
        {
            int limit = CliOptions.ReadInteger(
                invocation.Get("limit"),
                new IntegerBounds
                {
                    Name = "limit",
                    DefaultValue = DefaultQueryLimit,
                    Minimum = 1,
                    Maximum = 10_000,
                    Message = "--limit must be between 1 and 10000."
                });
            query.Add(string.Create(CultureInfo.InvariantCulture, $"limit={limit}"));
        }

        if (invocation.Get("bbox") is { } bbox)
        {
            ValidateBbox(bbox);
            query.Add("bbox=" + Uri.EscapeDataString(bbox));
        }

        if (invocation.Get("where") is { } where)
        {
            query.Add("filter=" + Uri.EscapeDataString(where));
            query.Add("filter-lang=cql2-text");
        }

        return $"ogc/collections/{encodedId}/items?{string.Join('&', query)}";
    }

    private static void ValidateBbox(string bbox)
    {
        string[] parts = bbox.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length is not (4 or 6) ||
            parts.Any(part => !double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value)))
        {
            throw new CliArgumentException("--bbox must be 4 or 6 comma-separated finite numbers.");
        }
    }

    private static async Task<(HttpStatusCode Status, byte[] Body)> SendGetAsync(
        DataEndpoint endpoint,
        string relativePath,
        CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, new Uri(endpoint.BaseUri, relativePath));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/geo+json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        string? apiKey = Environment.GetEnvironmentVariable(ApiKeyVariable);
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            if (apiKey.Any(char.IsControl))
            {
                throw new CliArgumentException("HONUA_API_KEY contains a control character.");
            }

            request.Headers.TryAddWithoutValidation("X-API-Key", apiKey);
        }

        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(endpoint.Timeout);
        using HttpResponseMessage response = await endpoint.Client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token)
            .ConfigureAwait(false);
        if (response.Content.Headers.ContentLength > MaxResponseBytes)
        {
            throw new ContentTooLargeException("The server response exceeds 16 MiB.");
        }

        Stream stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            byte[] body = await CliFiles.ReadBoundedAsync(stream, MaxResponseBytes, cts.Token).ConfigureAwait(false);
            return (response.StatusCode, body);
        }
    }

    private static async Task<int> WriteSummaryAsync(
        string verb,
        byte[] body,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        using JsonDocument doc = JsonDocument.Parse(body);
        JsonElement root = doc.RootElement;
        if (verb == LayersVerb && root.TryGetProperty("collections", out JsonElement collections) && collections.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement collection in collections.EnumerateArray())
            {
                string id = collection.TryGetProperty("id", out JsonElement idEl) ? idEl.GetString() ?? string.Empty : string.Empty;
                string title = collection.TryGetProperty("title", out JsonElement titleEl) ? titleEl.GetString() ?? string.Empty : string.Empty;
                string line = string.IsNullOrWhiteSpace(title) ? id : $"{id}\t{title}";
                await output.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
            }

            return 0;
        }

        if (verb == DescribeVerb)
        {
            string id = root.TryGetProperty("id", out JsonElement idEl) ? idEl.GetString() ?? string.Empty : string.Empty;
            string title = root.TryGetProperty("title", out JsonElement titleEl) ? titleEl.GetString() ?? string.Empty : string.Empty;
            string desc = root.TryGetProperty("description", out JsonElement descEl) ? descEl.GetString() ?? string.Empty : string.Empty;
            await output.WriteLineAsync($"{id}{(string.IsNullOrWhiteSpace(title) ? string.Empty : $"\t{title}")}".AsMemory(), cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(desc))
            {
                await output.WriteLineAsync(desc.AsMemory(), cancellationToken).ConfigureAwait(false);
            }

            return 0;
        }

        int count = root.TryGetProperty("features", out JsonElement features) && features.ValueKind == JsonValueKind.Array
            ? features.GetArrayLength()
            : 0;
        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{count} feature(s)").AsMemory(), cancellationToken).ConfigureAwait(false);
        return 0;
    }

    internal const string Usage = """
        Usage:
          honua layers [--base-url <url>] [--json] [--timeout-ms <ms>]
          honua describe <collection> [--base-url <url>] [--json] [--timeout-ms <ms>]
          honua query <collection> [--base-url <url>] [--limit <n>] [--bbox <minx,miny,maxx,maxy>] [--where <cql2>] [--json]
          honua export <collection> --output <file.geojson> [--base-url <url>] [--limit <n>] [--bbox <minx,miny,maxx,maxy>] [--where <cql2>]
        """;
}
