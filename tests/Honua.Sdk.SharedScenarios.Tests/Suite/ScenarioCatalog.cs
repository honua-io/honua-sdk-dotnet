namespace Honua.Sdk.SharedScenarios.Tests.Suite;

/// <summary>One scenario on one transport with one value for each of its parameters.</summary>
internal sealed record ScenarioCase(string Scenario, string Transport, IReadOnlyDictionary<string, JsonElement> Parameters)
{
    public bool NeedsProxy { get; init; }

    /// <summary>Whether the scenario uses a layer that accepts edits, so that it starts from the seeded rows.</summary>
    public bool MayChangeData { get; init; }

    public string Text(string parameter) => Parameters[parameter].ToString();

    public override string ToString()
        => $"{Scenario} on {Transport}" + string.Concat(Parameters.Select(parameter => $", {parameter.Key}={parameter.Value}"));
}

/// <summary>Lists the cases that the suite asks of this SDK at a tier.</summary>
internal sealed class ScenarioCatalog(JsonElement scenarioList, JsonElement sdkList)
{
    private const string Sdk = "dotnet";
    private static readonly string[] Tiers = ["pr", "nightly", "candidate"];
    private static readonly string[] ReadPathParameters = ["readPath", "path", "source"];
    private static readonly string[] ProxyRequirements = ["fault-proxy", "request-recorder", "second-origin", "path-prefix"];

    private static readonly string[] EditableLayers = ["editable", "replica"];

    public string Version => scenarioList.GetProperty("version").GetString()!;

    public static ScenarioCatalog Load(string scenariosPath)
        => new(
            ConformanceEnvironment.ReadJson(scenariosPath),
            ConformanceEnvironment.ReadJson(Path.Combine(Path.GetDirectoryName(scenariosPath)!, "sdks.v1.json")));

    public IReadOnlyList<ScenarioCase> CasesFor(string tier)
        => scenarioList.GetProperty("scenarios").EnumerateArray()
            .Where(scenario => Strings(scenario.GetProperty("appliesTo").GetProperty("sdks")).Contains(Sdk))
            .SelectMany(scenario => Expand(scenario, tier))
            .ToArray();

    private IEnumerable<ScenarioCase> Expand(JsonElement scenario, string tier)
    {
        var readPaths = sdkList.GetProperty("sdks").GetProperty(Sdk).GetProperty("readPaths");
        foreach (var transport in Strings(scenario.GetProperty("appliesTo").GetProperty("transports")))
        {
            if (!readPaths.TryGetProperty(transport, out var supported))
            {
                continue;
            }

            var supportedPaths = Strings(supported).ToHashSet(StringComparer.Ordinal);
            foreach (var parameters in Combinations(scenario))
            {
                if (IsSupported(parameters, supportedPaths) && IsDue(scenario, parameters, (transport, tier)))
                {
                    yield return new ScenarioCase(scenario.GetProperty("id").GetString()!, transport, parameters)
                    {
                        NeedsProxy = Strings(scenario, "requires").Intersect(ProxyRequirements).Any(),
                        MayChangeData = Strings(scenario, "layers").Intersect(EditableLayers).Any()
                    };
                }
            }
        }
    }

    private static bool IsSupported(IReadOnlyDictionary<string, JsonElement> parameters, HashSet<string> supportedPaths)
        => ReadPathParameters.All(name =>
            !parameters.TryGetValue(name, out var value) || supportedPaths.Contains(value.ToString()));

    private static bool IsDue(
        JsonElement scenario,
        IReadOnlyDictionary<string, JsonElement> parameters,
        (string Transport, string Tier) run)
    {
        var caseTier = scenario.GetProperty("tier").GetString();
        if (scenario.TryGetProperty("tierOverrides", out var overrides))
        {
            var match = overrides.EnumerateArray().FirstOrDefault(entry => entry.GetProperty("when").EnumerateObject()
                .All(condition => condition.Value.ToString() == (condition.Name == "transport"
                    ? run.Transport
                    : parameters[condition.Name].ToString())));
            caseTier = match.ValueKind == JsonValueKind.Object ? match.GetProperty("tier").GetString() : caseTier;
        }

        return Array.IndexOf(Tiers, caseTier) <= Array.IndexOf(Tiers, run.Tier);
    }

    private static List<Dictionary<string, JsonElement>> Combinations(JsonElement scenario)
    {
        List<Dictionary<string, JsonElement>> combinations = [[]];
        if (!scenario.TryGetProperty("parameters", out var parameters))
        {
            return combinations;
        }

        foreach (var parameter in parameters.EnumerateObject())
        {
            combinations = combinations
                .SelectMany(partial => parameter.Value.EnumerateArray().Select(value =>
                    new Dictionary<string, JsonElement>(partial) { [parameter.Name] = value }))
                .ToList();
        }

        return combinations;
    }

    private static IEnumerable<string> Strings(JsonElement scenario, string property)
        => scenario.TryGetProperty(property, out var values) ? Strings(values) : [];

    private static IEnumerable<string> Strings(JsonElement values)
        => values.EnumerateArray().Select(value => value.GetString()!);
}
