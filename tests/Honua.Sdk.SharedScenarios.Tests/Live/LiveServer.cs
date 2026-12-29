using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Live;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LiveServerCollection : ICollectionFixture<LiveServer>
{
    public const string Name = "Live server";
}

/// <summary>The SDK's clients on a running conformance environment.</summary>
public sealed class LiveServer : IAsyncLifetime
{
    private static readonly TimeSpan LongestTest = TimeSpan.FromMinutes(5);

    private ConformanceEnvironment? _environment;
    private ClientSet? _clients;

    internal ConformanceEnvironment Environment => _environment
        ?? throw new InvalidOperationException($"{ConformanceEnvironment.PathVariable} names no running conformance environment.");

    internal ClientSet Clients
        => _clients ??= new ClientSet(Environment, new ClientSettings { ApiKey = Environment.ApiKey });

    public static CancellationTokenSource CreateTimeout() => new(LongestTest);

    public Task InitializeAsync()
    {
        var path = System.Environment.GetEnvironmentVariable(ConformanceEnvironment.PathVariable);
        _environment = string.IsNullOrEmpty(path) ? null : ConformanceEnvironment.Load(path);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_clients is not null)
        {
            await _clients.DisposeAsync();
        }

        _environment?.Dispose();
    }
}
