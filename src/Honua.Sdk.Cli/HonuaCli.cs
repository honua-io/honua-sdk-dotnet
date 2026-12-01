using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Honua.Sdk.Cli;

internal sealed class CliArgumentException : Exception
{
    public CliArgumentException()
    {
    }

    public CliArgumentException(string message)
        : base(message)
    {
    }

    public CliArgumentException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

internal static class HonuaCli
{
    internal static async Task<int> RunAsync(string[] args)
    {
        using SocketsHttpHandler handler = new()
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = System.Net.DecompressionMethods.None
        };
        using HttpClient client = new(handler) { Timeout = Timeout.InfiniteTimeSpan };
        return await RunAsync(args, Console.Out, Console.Error, client, CancellationToken.None).ConfigureAwait(false);
    }

    internal static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        HttpClient client,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await DispatchAsync(args, new CliStreams(output, error), client, cancellationToken).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // CLI safety boundary: never leak an unexpected exception to process streams.
        catch (Exception)
        {
            await error.WriteLineAsync("honua failed safely.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 1;
        }
#pragma warning restore CA1031
    }

    private static async Task<int> DispatchAsync(
        string[] args,
        CliStreams streams,
        HttpClient client,
        CancellationToken cancellationToken)
    {
        (TextWriter output, TextWriter error) = streams;
        if (args.Length == 0 || args[0] is "--help" or "-h")
        {
            await output.WriteLineAsync(Usage().AsMemory(), cancellationToken).ConfigureAwait(false);
            return args.Length == 0 ? 2 : 0;
        }

        // Each command owns its failure boundary, so a forms failure is never
        // reported with doctor-specific text (and vice versa).
        return args[0] switch
        {
            FormsCommand.Name => await FormsCommand.RunAsync(
                args[1..], new FormsCommandContext(streams, client), cancellationToken).ConfigureAwait(false),
            "doctor" => await RunDoctorSafelyAsync(
                args[1..], new DoctorCommandContext(output, error, client), cancellationToken).ConfigureAwait(false),
            _ => await WriteUnknownCommandAsync(error).ConfigureAwait(false),
        };
    }

    private static async Task<int> WriteUnknownCommandAsync(TextWriter error)
    {
        await error.WriteLineAsync("Unknown command. Use 'honua doctor' or 'honua forms'.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
        return 2;
    }

    private static async Task<int> RunDoctorSafelyAsync(
        string[] args,
        DoctorCommandContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            return await RunDoctorAsync(args, context, cancellationToken).ConfigureAwait(false);
        }
        catch (CliArgumentException exception)
        {
            await context.Error.WriteLineAsync(exception.Message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 2;
        }
#pragma warning disable CA1031 // CLI safety boundary: never leak an unexpected exception or raw input to process streams.
        catch (Exception)
        {
            await context.Error.WriteLineAsync(DoctorFailedSafely.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 1;
        }
#pragma warning restore CA1031
    }

    private const string DoctorFailedSafely = "honua doctor failed safely; no diagnostic artifact was written.";

    private readonly record struct DoctorCommandContext(TextWriter Output, TextWriter Error, HttpClient Client);

    private static async Task<int> RunDoctorAsync(
        string[] args,
        DoctorCommandContext context,
        CancellationToken cancellationToken)
    {
        Dictionary<string, string> options = ParseOptions(args);
        if (options.ContainsKey("help"))
        {
            await context.Output.WriteLineAsync(Usage().AsMemory(), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        string destination = CliOptions.Require(options, "output", "honua doctor requires --output <bundle.json>.");
        DoctorRun doctor = new(options, context.Client, ReadDoctorLimits(options));
        (DiagnosticBundle bundle, string outcome, bool capabilityProbe) =
            await BuildDoctorBundleAsync(doctor, cancellationToken).ConfigureAwait(false);
        WriteValidatedBundle(destination, bundle);
        Task report = options.ContainsKey("json")
            ? WriteJsonSummaryAsync(context.Output, new DoctorRunSummary(outcome, bundle.Envelopes.Count, capabilityProbe))
            : WriteTextSummaryAsync(context.Output, outcome);
        await report.ConfigureAwait(false);
        return 0;
    }

    internal static void WriteValidatedBundle(string path, DiagnosticBundle bundle)
    {
        byte[] serialized = JsonSerializer.SerializeToUtf8Bytes(bundle, DiagnosticJsonContext.Default.DiagnosticBundle);
        using (JsonDocument document = JsonDocument.Parse(serialized))
            DiagnosticSchema.Instance.AssertValid(document.RootElement);

        byte[] payload = new byte[serialized.Length + 1];
        serialized.CopyTo(payload, 0);
        payload[^1] = (byte)'\n';
        CliFiles.WriteAtomically(path, payload, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

#if NET11_0_OR_GREATER
    private const string TargetFrameworkMoniker = "net11.0";
#else
    private const string TargetFrameworkMoniker = "net10.0";
#endif

    private readonly record struct DoctorRunSummary(string Outcome, int EnvelopeCount, bool CapabilityProbe);

    private readonly record struct DoctorLimits(TimeSpan Timeout, int PreviewBytes);

    private readonly record struct DoctorRun(Dictionary<string, string> Options, HttpClient Client, DoctorLimits Limits);

    private static DoctorLimits ReadDoctorLimits(Dictionary<string, string> options)
    {
        IntegerBounds timeout = new() { Name = "timeout-ms", DefaultValue = 10_000, Minimum = 1, Maximum = 30_000 };
        IntegerBounds preview = new()
        {
            Name = "preview-bytes",
            DefaultValue = DiagnosticSanitizer.DefaultPreviewBytes,
            Minimum = 1,
            Maximum = DiagnosticSanitizer.MaxPreviewBytes
        };
        int timeoutMilliseconds = CliOptions.ReadInteger(CliOptions.Get(options, "timeout-ms"), timeout);
        int previewBytes = CliOptions.ReadInteger(CliOptions.Get(options, "preview-bytes"), preview);
        return new DoctorLimits(TimeSpan.FromMilliseconds(timeoutMilliseconds), previewBytes);
    }

    private static async Task<(DiagnosticBundle Bundle, string Outcome, bool CapabilityProbe)> BuildDoctorBundleAsync(
        DoctorRun doctor,
        CancellationToken cancellationToken)
    {
        string? replayPath = CliOptions.Get(doctor.Options, "replay");
        if (replayPath is not null)
        {
            RejectPresent(doctor.Options, "exchange", "classification", "redaction-acknowledged", "share-with-support", "granted-by", "bundle-id");
            string baseValue = CliOptions.RequireBaseUrl(
                CliOptions.Get(doctor.Options, "base-url"),
                "Replay requires --base-url or HONUA_BASE_URL.");
            Uri baseUri = DiagnosticReplay.ValidateBaseUri(baseValue);
            DiagnosticBundle source = DiagnosticReplay.ReadAndValidateBundle(replayPath);
            DiagnosticBundle bundle = await DiagnosticReplay.ReplayAsync(
                source,
                baseUri,
                doctor.Client,
                doctor.Limits.Timeout,
                cancellationToken).ConfigureAwait(false);
            return (bundle, "replayed", false);
        }

        return await CaptureDoctorBundleAsync(doctor, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<(DiagnosticBundle Bundle, string Outcome, bool CapabilityProbe)> CaptureDoctorBundleAsync(
        DoctorRun doctor,
        CancellationToken cancellationToken)
    {
        string classification = CliOptions.Require(
            doctor.Options,
            "classification",
            "honua doctor requires --classification <value>.");
        DiagnosticConsent consent = new(
            ReadExplicitBoolean(doctor.Options, "redaction-acknowledged"),
            ReadExplicitBoolean(doctor.Options, "share-with-support"),
            CliOptions.Get(doctor.Options, "granted-by"));
        List<DiagnosticExchangeInput> exchanges = [];
        string? baseValue = CliOptions.Get(doctor.Options, "base-url") ?? Environment.GetEnvironmentVariable("HONUA_BASE_URL");
        if (baseValue is not null)
        {
            Uri baseUri = DiagnosticReplay.ValidateBaseUri(baseValue);
            exchanges.Add(await DiagnosticDoctor.ProbeCapabilitiesAsync(
                baseUri,
                doctor.Client,
                doctor.Limits.Timeout,
                cancellationToken).ConfigureAwait(false));
        }

        string? exchangePath = CliOptions.Get(doctor.Options, "exchange");
        if (exchangePath is not null)
            exchanges.Add(DiagnosticDoctor.ReadCapturedExchange(exchangePath));
        if (exchanges.Count == 0)
            throw new CliArgumentException("honua doctor requires --base-url/HONUA_BASE_URL or --exchange <captured.json>.");

        DiagnosticBundle captured = DiagnosticSanitizer.CreateBundle(
            classification,
            consent,
            exchanges,
            CliOptions.Get(doctor.Options, "bundle-id"),
            doctor.Limits.PreviewBytes);
        return (captured, "emitted", baseValue is not null);
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        Dictionary<string, string> options = new(StringComparer.Ordinal);
        for (int index = 0; index < args.Length; index++)
        {
            string argument = args[index];
            if (!argument.StartsWith("--", StringComparison.Ordinal))
                throw new CliArgumentException("honua doctor does not accept positional arguments.");
            index = CliOptions.Read(new OptionRead(new OptionCursor(args, index, argument[2..]), options, Grammar));
        }
        return options;
    }

    private static readonly HashSet<string> Flags = new(StringComparer.Ordinal) { "help", "json" };

    private static readonly HashSet<string> KnownOptions = new(StringComparer.Ordinal)
    {
        "base-url", "bundle-id", "classification", "exchange", "granted-by", "help", "json", "output",
        "preview-bytes", "redaction-acknowledged", "replay", "share-with-support", "timeout-ms"
    };

    private static readonly OptionGrammar Grammar = new(
        Flags,
        static name => KnownOptions.Contains(name),
        static _ => "honua doctor received an unknown option.");

    private static bool ReadExplicitBoolean(Dictionary<string, string> options, string name)
    {
        string value = CliOptions.Require(options, name, $"--{name} must be explicitly true or false.");
        return value switch
        {
            "true" => true,
            "false" => false,
            _ => throw new CliArgumentException($"--{name} must be explicitly true or false.")
        };
    }

    private static void RejectPresent(Dictionary<string, string> options, params string[] names)
    {
        if (names.Any(options.ContainsKey))
            throw new CliArgumentException("Replay options cannot be combined with capture options.");
    }

    private static async Task WriteTextSummaryAsync(TextWriter output, string outcome)
    {
        await output.WriteLineAsync($"doctorOutcome={outcome}").ConfigureAwait(false);
        await output.WriteLineAsync("output=written").ConfigureAwait(false);
        await output.WriteLineAsync($"schema={DiagnosticSchema.CanonicalUrl}").ConfigureAwait(false);
        await output.WriteLineAsync($"schemaSha256={DiagnosticSchema.Sha256}").ConfigureAwait(false);
    }

    private static async Task WriteJsonSummaryAsync(TextWriter output, DoctorRunSummary run)
    {
        string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown";
        DoctorSummary summary = new()
        {
            Format = "honua.doctor-result.v1",
            Outcome = run.Outcome,
            OutputWritten = true,
            EnvelopeCount = run.EnvelopeCount,
            CapabilityProbe = run.CapabilityProbe ? "attempted" : "not-configured",
            Runtime = new DoctorRuntimeInfo(RuntimeInformation.FrameworkDescription, TargetFrameworkMoniker, RuntimeInformation.OSDescription),
            Sdk = new DoctorSdkInfo("Honua.Sdk.Cli", version),
            Schema = DiagnosticSchema.CanonicalUrl,
            SchemaSha256 = DiagnosticSchema.Sha256,
            Uploaded = false
        };
        await output.WriteLineAsync(JsonSerializer.Serialize(summary, DiagnosticJsonContext.Default.DoctorSummary)).ConfigureAwait(false);
    }

    private static string Usage() => """
        Usage:
          honua doctor --exchange <capture.json> --classification <value>
            --redaction-acknowledged=<true|false> --share-with-support=<true|false>
            --output <bundle.json> [--base-url <url>] [--json]

          honua doctor --replay <bundle.json> --base-url <url>
            --output <replay.json> [--json]

        The command validates against the pinned support v1 schema and never uploads automatically.

          honua forms import|export ...   XLSForm workbooks; run 'honua forms --help'.
        """;
}
