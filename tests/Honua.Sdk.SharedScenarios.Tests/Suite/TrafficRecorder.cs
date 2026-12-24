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
    {
        var faults = await Http
            .GetFromJsonAsync<JsonElement>(new Uri(proxyControl, "/faults"), cancellationToken)
            .ConfigureAwait(false);
        return faults.EnumerateArray()
            .Where(fault => fault.GetProperty("kind").GetString() == kind)
            .Sum(fault => fault.GetProperty("fired").GetInt32());
    }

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

    private static async Task DeleteAsync(Uri address, CancellationToken cancellationToken)
    {
        using var response = await Http.DeleteAsync(address, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    private static async Task<IReadOnlyList<RecordedRequest>> ReadAsync(Uri control, CancellationToken cancellationToken)
    {
        var log = await Http
            .GetFromJsonAsync<JsonElement>(new Uri(control, "/log"), cancellationToken)
            .ConfigureAwait(false);
        return log.EnumerateArray()
            .Where(entry => entry.GetProperty("event").GetString() == "request")
            .Select(RecordedRequest.From)
            .ToArray();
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
