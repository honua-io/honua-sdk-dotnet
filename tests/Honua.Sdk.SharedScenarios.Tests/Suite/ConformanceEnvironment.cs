using System.Diagnostics;

namespace Honua.Sdk.SharedScenarios.Tests.Suite;

/// <summary>The addresses, answer key and data command of a running conformance environment.</summary>
internal sealed class ConformanceEnvironment : IDisposable
{
    public const string PathVariable = "SDK_CONFORMANCE_ENVIRONMENT";

    private readonly JsonElement _settings;
    private readonly JsonElement _answerKey;

    private ConformanceEnvironment(JsonElement settings)
    {
        _settings = settings;
        _answerKey = ReadJson(Text("expectedPath"));
        Traffic = new TrafficRecorder(Address("proxyControlUrl"), Address("secondOriginControlUrl"));
        Truth = new ServerTruth(Server, ApiKey);
    }

    public Uri Server => Address("serverUrl");

    public Uri Grpc => Address("grpcUrl");

    public Uri Proxy => Address("proxyUrl");

    public Uri Prefixed => Address("prefixedUrl");

    public Uri SecondOrigin => Address("secondOriginUrl");

    public string ApiKey => Text("apiKey");

    public string Tier => Text("tier");

    public string ScenariosPath => Text("scenariosPath");

    public TrafficRecorder Traffic { get; }

    public ServerTruth Truth { get; }

    public static ConformanceEnvironment Load(string path) => new(ReadJson(path));

    public static JsonElement ReadJson(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    /// <summary>Resolves a dotted key of the answer key.</summary>
    public JsonElement Expected(string dottedKey)
        => dottedKey.Split('.').Aggregate(_answerKey, (value, segment) => value.ValueKind == JsonValueKind.Array
            ? value[int.Parse(segment, CultureInfo.InvariantCulture)]
            : value.GetProperty(segment));

    public Task ResetDataAsync(CancellationToken cancellationToken) => ChangeDataAsync("reset", cancellationToken);

    public Task EditOnServerAsync(CancellationToken cancellationToken) => ChangeDataAsync("server-edit", cancellationToken);

    public void Dispose() => Truth.Dispose();

    private async Task ChangeDataAsync(string change, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(Text("dataCommand"), [change]) { RedirectStandardError = true };
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("The data command did not start.");
        try
        {
            var errors = await process.StandardError.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"The data command '{change}' failed: {errors}");
            }
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            throw;
        }
    }

    private Uri Address(string name) => new(Text(name));

    private string Text(string name)
        => _settings.GetProperty(name).GetString()
            ?? throw new InvalidOperationException($"The environment has no '{name}'.");
}
