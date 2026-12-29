using System.Net.Http.Json;
using System.Text.RegularExpressions;

namespace Honua.Sdk.SharedScenarios.Tests.Suite;

/// <summary>Arms faults on the proxy and reads what the proxy and the second origin received.</summary>
internal sealed class TrafficRecorder(Uri proxyControl, Uri secondOriginControl)
{
    private static readonly HttpClient Http = new();

    public async Task ArmAsync(object fault, CancellationToken cancellationToken)
    {
        using var content = JsonContent.Create(fault);
        using var response = await Http
            .PostAsync(new Uri(proxyControl, "/faults"), content, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    public Task ClearFaultsAsync(CancellationToken cancellationToken)
        => DeleteAsync(new Uri(proxyControl, "/faults"), cancellationToken);

    /// <summary>Counts the requests that the armed faults of one kind acted on.</summary>
    public async Task<int> CountFaultsAsync(string kind, CancellationToken cancellationToken)
        => (await ListFaultsAsync(kind, cancellationToken).ConfigureAwait(false))
            .Sum(fault => fault.GetProperty("fired").GetInt32());

    /// <summary>Whether the proxy lists a fault of the kind.</summary>
    public async Task<bool> IsArmedAsync(string kind, CancellationToken cancellationToken)
        => (await ListFaultsAsync(kind, cancellationToken).ConfigureAwait(false)).Any();

    /// <summary>Counts the requests to run a process that the server accepted.</summary>
    public async Task<int> CountAcceptedRunsAsync(CancellationToken cancellationToken)
        => (await ReadLogAsync(proxyControl, "response", cancellationToken).ConfigureAwait(false))
            .Count(entry => entry.GetProperty("method").GetString() == "POST"
                && entry.GetProperty("path").GetString()!.EndsWith("/execution", StringComparison.Ordinal)
                && entry.GetProperty("upstreamStatus") is { ValueKind: JsonValueKind.Number } status
                && status.GetInt32() is >= 200 and < 300);

    public async Task StartAfreshAsync(CancellationToken cancellationToken)
    {
        await ClearFaultsAsync(cancellationToken).ConfigureAwait(false);
        await DeleteAsync(new Uri(proxyControl, "/log"), cancellationToken).ConfigureAwait(false);
        await DeleteAsync(new Uri(secondOriginControl, "/log"), cancellationToken).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<RecordedRequest>> FirstOriginAsync(CancellationToken cancellationToken)
        => ReadAsync(proxyControl, cancellationToken);

    public Task<IReadOnlyList<RecordedRequest>> SecondOriginAsync(CancellationToken cancellationToken)
        => ReadAsync(secondOriginControl, cancellationToken);

    /// <summary>Reads the raw request and response entries recorded by the fault proxy.</summary>
    public async Task<IReadOnlyList<ProxyLogEntry>> LogAsync(CancellationToken cancellationToken)
    {
        var log = await Http
            .GetFromJsonAsync<JsonElement>(new Uri(proxyControl, "/log"), cancellationToken)
            .ConfigureAwait(false);
        return log.EnumerateArray().Select(ProxyLogEntry.From).ToArray();
    }

    private static async Task DeleteAsync(Uri address, CancellationToken cancellationToken)
    {
        using var response = await Http.DeleteAsync(address, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    private async Task<IEnumerable<JsonElement>> ListFaultsAsync(string kind, CancellationToken cancellationToken)
    {
        var faults = await Http
            .GetFromJsonAsync<JsonElement>(new Uri(proxyControl, "/faults"), cancellationToken)
            .ConfigureAwait(false);
        return faults.EnumerateArray().Where(fault => fault.GetProperty("kind").GetString() == kind);
    }

    private static async Task<IReadOnlyList<RecordedRequest>> ReadAsync(Uri control, CancellationToken cancellationToken)
        => (await ReadLogAsync(control, "request", cancellationToken).ConfigureAwait(false)).Select(RecordedRequest.From).ToArray();

    private static async Task<IEnumerable<JsonElement>> ReadLogAsync(
        Uri control, string eventName, CancellationToken cancellationToken)
    {
        var log = await Http
            .GetFromJsonAsync<JsonElement>(new Uri(control, "/log"), cancellationToken)
            .ConfigureAwait(false);
        return log.EnumerateArray().Where(entry => entry.GetProperty("event").GetString() == eventName);
    }
}

internal sealed record RecordedRequest(string Method, string Path, bool HasCredential)
{
    private static readonly Regex EditPath = new(
        "/(applyEdits|addFeatures|updateFeatures|deleteFeatures|ApplyServiceEdits)$|/items(/[^/]+)?$|/odata/Features",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public string? IdempotencyKeyHash { get; init; }

    public bool IsEdit => Method is not ("GET" or "HEAD" or "OPTIONS") && EditPath.IsMatch(Path);

    public static RecordedRequest From(JsonElement entry) => new(
        entry.GetProperty("method").GetString()!,
        entry.GetProperty("path").GetString()!,
        entry.GetProperty("credentialIn").GetArrayLength() > 0)
    {
        IdempotencyKeyHash = entry.GetProperty("headerSha256").TryGetProperty("idempotency-key", out var hash)
            ? hash.GetString()
            : null
    };
}

internal sealed record ProxyLogEntry(
    long Sequence,
    double At,
    string Event,
    string Method,
    string Path,
    string? Outcome)
{
    public static ProxyLogEntry From(JsonElement entry) => new(
        entry.TryGetProperty("sequence", out var sequence) ? sequence.GetInt64() : 0,
        entry.TryGetProperty("at", out var at) ? at.GetDouble() : 0,
        entry.GetProperty("event").GetString() ?? string.Empty,
        entry.TryGetProperty("method", out var method) ? method.GetString() ?? string.Empty : string.Empty,
        entry.TryGetProperty("path", out var path) ? path.GetString() ?? string.Empty : string.Empty,
        entry.TryGetProperty("outcome", out var outcome) && outcome.ValueKind == JsonValueKind.String
            ? outcome.GetString()
            : null);
}
