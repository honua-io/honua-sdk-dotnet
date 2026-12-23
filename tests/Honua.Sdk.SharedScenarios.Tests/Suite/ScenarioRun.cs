using Honua.Sdk.SharedScenarios.Tests.Reading;

namespace Honua.Sdk.SharedScenarios.Tests.Suite;

/// <summary>The SDK has no public call for what a scenario asks.</summary>
internal sealed class MissingSdkCapabilityException : Exception
{
    public MissingSdkCapabilityException()
    {
    }

    public MissingSdkCapabilityException(string message) : base(message)
    {
    }

    public MissingSdkCapabilityException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

/// <summary>One case while it runs: its clients, what it observed and what went wrong.</summary>
internal sealed class ScenarioRun(ScenarioCase scenarioCase, ConformanceEnvironment environment) : IAsyncDisposable
{
    private readonly List<string> _problems = [];
    private readonly List<ClientSet> _clientSets = [];
    private ClientSet? _defaultClients;

    public ScenarioCase Case { get; } = scenarioCase;

    public ConformanceEnvironment Environment { get; } = environment;

    public TrafficRecorder Traffic => Environment.Traffic;

    public Dictionary<string, object?> Observations { get; } = [];

    public IReadOnlyList<string> Problems => _problems;

    /// <summary>Clients with the credential of the environment and default options.</summary>
    public ClientSet Clients => _defaultClients ??= Connect(new ClientSettings { ApiKey = Environment.ApiKey });

    public LayerReader Reader => Clients.ReaderFor(Case.Transport);

    public ClientSet Connect(ClientSettings settings)
    {
        var clients = new ClientSet(Environment, settings with { GrpcThroughProxy = Case.NeedsProxy });
        _clientSets.Add(clients);
        return clients;
    }

    /// <summary>Runs one step. A failure is recorded and the steps after it still run.</summary>
    public async Task StepAsync(string name, Func<Task> step)
    {
        try
        {
            await step().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _problems.Add($"{name}: {exception.GetType().Name}: {FirstLine(exception.Message)}");
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var clients in _clientSets)
        {
            await clients.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static string FirstLine(string message)
    {
        const int longestMessage = 400;
        var line = message.Split('\n')[0].Trim();
        return line.Length <= longestMessage ? line : line[..longestMessage];
    }
}
