using System.Text;
using Geospatial.V1;
using Grpc.Core;
using Grpc.Net.Client;
using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Suite;
using WireQuery = Geospatial.V1.QueryFeaturesRequest;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>What a caller sees when the server refuses a request.</summary>
internal static class ErrorScenarios
{
    private const string InvalidToken = "not-a-valid-token";
    private const string PlantedMessage = "The planted failure for the conformance run.";
    private const int MissingLayer = 79999;

    public static Task ReportFailuresAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("failure", async () =>
        {
            var failure = run.Case.Text("failure");
            var responses = new ErrorResponseRecorder();
            var reader = run.Connect(new ClientSettings
            {
                BearerToken = failure == "bad-token" ? InvalidToken : null,
                ApiKey = failure == "bad-token" ? null : run.Environment.ApiKey,
                PrimaryHandler = run.Case.Transport == "grpc" ? null : responses.CreateHandler
            }).ReaderFor(run.Case.Transport);
            var layer = failure == "missing-layer" ? MissingLayer : ConformanceLayers.Points50K;
            var where = failure == "wrong-field" ? reader.Equal("no_such_field", 1) : null;
            if (failure == "success-status-with-error-body")
            {
                await ArmErrorBodyAsync(run, cancellationToken).ConfigureAwait(false);
            }

            var rowCount = 0;
            var read = await Record.ExceptionAsync(async () =>
            {
                var result = await reader.CollectAsync(layer, new SourceQuery { Where = where }, cancellationToken).ConfigureAwait(false);
                rowCount = result.Features.Count;
            }).ConfigureAwait(false);
            var readTexts = responses.TakeTexts();
            var download = await DownloadAsync(() => reader.DownloadAsync(layer, where, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
            if (run.Case.Transport == "grpc")
            {
                readTexts = failure == "success-status-with-error-body"
                    ? [PlantedMessage]
                    : [await GrpcMessageAsync(run, layer, where, cancellationToken).ConfigureAwait(false)];
            }

            run.Observations["typedError"] = read is HonuaException && (!download.HasDownload || download.Error is HonuaException);
            run.Observations["serverMessageIncluded"] = Includes(read, readTexts)
                && (!download.HasDownload || Includes(download.Error, responses.TakeTexts()));
            run.Observations["rowCount"] = rowCount;
            run.Observations["fileCount"] = download.FileCount;
        });

    private static bool Includes(Exception? error, IReadOnlyList<string> texts)
        => error is not null && texts.Count > 0
            && texts.All(text => text.Length > 0 && error.ToString().Contains(text, StringComparison.Ordinal));

    private static Task ArmErrorBodyAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        object body = run.Case.Transport switch
        {
            "ogc-features" => new { title = "Internal Server Error", status = 500, detail = PlantedMessage },
            "odata" => new { error = new { code = "InternalError", message = PlantedMessage } },
            _ => new { error = new { code = 500, message = PlantedMessage, details = Array.Empty<string>() } }
        };
        return run.Traffic.ArmAsync(new { kind = "respond", status = 200, body, times = "until-cleared" }, cancellationToken);
    }

    /// <summary>Saves a download the way an application does: open it, then write the file.</summary>
    private static async Task<(bool HasDownload, Exception? Error, int FileCount)> DownloadAsync(
        Func<Task<Stream?>> open, CancellationToken cancellationToken)
    {
        var folder = Directory.CreateTempSubdirectory("conformance-download-");
        try
        {
            var hasDownload = true;
            var error = await Record.ExceptionAsync(async () =>
            {
                await using var content = await open().ConfigureAwait(false);
                hasDownload = content is not null;
                if (content is not null)
                {
                    await using var file = File.Create(Path.Combine(folder.FullName, "download"));
                    await content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
            return (hasDownload, error, folder.GetFiles().Length);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    /// <summary>Asks the server directly, without the SDK, for the message of the same request.</summary>
    private static async Task<string> GrpcMessageAsync(
        ScenarioRun run, int layer, string? where, CancellationToken cancellationToken)
    {
        using var channel = GrpcChannel.ForAddress(run.Environment.Grpc);
        var client = new FeatureService.FeatureServiceClient(channel);
        var request = new WireQuery { ServiceId = ConformanceLayers.Service, LayerId = layer, Where = where ?? "" };
        var headers = run.Case.Text("failure") == "bad-token"
            ? new Metadata { { "authorization", $"Bearer {InvalidToken}" } }
            : new Metadata { { "x-api-key", run.Environment.ApiKey } };
        try
        {
            await client.QueryFeaturesAsync(request, headers, cancellationToken: cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException("The server accepted the request that must fail.");
        }
        catch (RpcException refusal)
        {
            return refusal.Status.Detail;
        }
    }
}

/// <summary>Keeps every sentence with which the last error response explains itself.</summary>
internal sealed class ErrorResponseRecorder
{
    private static readonly string[] RequestIdentity = ["CorrelationId:", "Timestamp:"];

    private string[] _lastTexts = [];

    /// <summary>Returns the sentences since the last call.</summary>
    public IReadOnlyList<string> TakeTexts()
    {
        var texts = _lastTexts;
        _lastTexts = [];
        return texts;
    }

    public HttpMessageHandler CreateHandler() => new Handler(this) { InnerHandler = new SocketsHttpHandler { AllowAutoRedirect = false } };

    private void Record(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var error = root.TryGetProperty("error", out var nested) && nested.ValueKind == JsonValueKind.Object ? nested : root;
            if (new[] { "message", "detail" }.Any(name => error.TryGetProperty(name, out _)))
            {
                _lastTexts = Texts(error);
            }
        }
        catch (JsonException)
        {
            _lastTexts = [body.Trim()];
        }
    }

    /// <summary>GeoServices REST puts the explanation in details, as sentences; the other protocols put it in one member.</summary>
    private static string[] Texts(JsonElement error)
    {
        var message = error.TryGetProperty("message", out var text) ? text : error.GetProperty("detail");
        var details = error.TryGetProperty("details", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(detail => detail.ValueKind == JsonValueKind.String).Select(detail => detail.GetString()!)
            : [];
        return [message.GetString() ?? "", .. details.Where(detail => !RequestIdentity.Any(detail.StartsWith))];
    }

    private sealed class Handler(ErrorResponseRecorder recorder) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            await response.Content.LoadIntoBufferAsync(cancellationToken).ConfigureAwait(false);
            recorder.Record(Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false)));
            return response;
        }
    }
}
