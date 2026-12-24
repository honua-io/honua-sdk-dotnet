// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.GeoServices.GeometryServer;
using Honua.Sdk.Grpc;
using Honua.Sdk.MetaSmoke.Tests.Failures;
using Honua.Sdk.Testing;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests.Routes;

public sealed class ServerRouteParityTests
{
    private const int MostRequests = 20;

    private static readonly TimeSpan LongestCall = TimeSpan.FromSeconds(3);

    private static readonly HashSet<Type> OtherAddresses =
    [
        // Files that a person names, on any host.
        typeof(HonuaCogClient),
        typeof(HonuaPmTilesClient),
        typeof(HonuaZarrClient),

        // The shared protocol definitions fix the gRPC routes.
        typeof(HonuaGrpcClient),
        typeof(HonuaProcessGrpcClient),
        typeof(HonuaSceneGrpcClient),
        typeof(HonuaSceneTileGrpcClient),
    ];

    private static readonly HashSet<string> NotSeenHere =
    [
        // A web socket, not an HTTP request.
        "HonuaFeatureStreamClient.ConnectAsync",
        "HonuaFeatureStreamClient.ReconnectAsync",
        "HonuaFeatureStreamClient.SubscribeAsync",

        // Nothing is sent until an earlier answer has opened the connection or the session.
        "HonuaFeatureStreamClient.HeartbeatAsync",
        "HonuaFeatureStreamClient.UnsubscribeAsync",
        "HonuaMcpClient.TerminateSessionAsync",

        // The address comes from the scene that the server described.
        "HonuaSceneClient.OpenAssetSessionAsync",
    ];

    private static readonly HashSet<string> NotInTheProtocol =
    [
        .. from client in new[] { "HonuaOgcFeaturesClient", "HonuaWfsClient" }
           from operation in new[] { "Add", "Delete", "Download", "List", "Update" }
           select $"{client}.{operation}Attachment{(operation == "List" ? "s" : "")}Async",
        "HonuaOgcCoveragesClient.GetCoverageStatisticsAsync",
        "HonuaWcsClient.GetCoverageStatisticsAsync",
    ];

    private static readonly ServerEndpoints Server = ServerEndpoints.Load();

    [Fact]
    public void RouteList_IsThePinnedServers()
    {
        using var pins = JsonDocument.Parse(File.ReadAllText(
            Path.Join(ServerEndpoints.RepositoryRoot(), "certification", "candidate-pins.json")));

        Assert.Equal(pins.RootElement.GetProperty("serverSourceSha").GetString(), Server.SourceRevision);
    }

    [Fact]
    public async Task EveryClientRequest_IsOneThePinnedServerServes()
    {
        var problems = new ConcurrentBag<string>();
        await Parallel.ForEachAsync(ClientMethods(), async (call, _) =>
        {
            var (sent, failure) = await SendAsync(call.Client, call.Method);
            var name = $"{call.Client.Name}.{call.Method.Name}";
            if (sent.Count == 0 && !(NotInTheProtocol.Contains(name) && failure is NotSupportedException))
            {
                problems.Add($"{name}: sent nothing: {failure?.Message}");
            }

            foreach (var problem in sent.Select(request => Server.ProblemWith(request, SampleArguments.IsValue)).OfType<string>().Distinct())
            {
                problems.Add($"{name}: {problem}");
            }
        });

        Assert.True(problems.IsEmpty, string.Join(Environment.NewLine, problems.Order(StringComparer.Ordinal)));
    }

    private static IEnumerable<(Type Client, MethodInfo Method)> ClientMethods()
    {
        using var host = new RestClientHost((_, _) => throw new InvalidOperationException());
        return [.. host.RegisteredClients
            .Concat(ClientsBuiltOnAnHttpClient())
            .Distinct()
            .Except(OtherAddresses)
            .OrderBy(client => client.Name, StringComparer.Ordinal)
            .SelectMany(client => client.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(method => method.Name.EndsWith("Async", StringComparison.Ordinal)
                    && method.Name != nameof(IAsyncDisposable.DisposeAsync) && !method.ContainsGenericParameters)
                .Where(method => !NotSeenHere.Contains($"{client.Name}.{method.Name}"))
                .Select(method => (client, method)))];
    }

    private static IEnumerable<Type> ClientsBuiltOnAnHttpClient() =>
        Directory.GetFiles(AppContext.BaseDirectory, "Honua.Sdk*.dll")
            .Where(path => !path.EndsWith("Tests.dll", StringComparison.Ordinal))
            .Select(Assembly.LoadFrom)
            .SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => type.Name.EndsWith("Client", StringComparison.Ordinal) && !type.IsAbstract && BuiltOnAnHttpClient(type));

    private static bool BuiltOnAnHttpClient(Type type) => type.GetConstructors()
        .Any(constructor => constructor.GetParameters() is [{ } first, ..] && first.ParameterType == typeof(HttpClient));

    private static async Task<(IReadOnlyCollection<SentRequest> Sent, Exception? Failure)> SendAsync(Type client, MethodInfo method)
    {
        var sent = new ConcurrentQueue<SentRequest>();
        using var host = new RestClientHost(async (request, _) =>
        {
            sent.Enqueue(await SentRequest.ReadAsync(request));
            if (sent.Count > MostRequests)
            {
                throw new InvalidOperationException("The client repeats its request.");
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent("""{"success":true,"data":{}}""", Encoding.UTF8, "application/json"),
            };
        });
        Exception? failure = null;
        foreach (var setOptionalValues in new[] { false, true })
        {
            using var deadline = new CancellationTokenSource(LongestCall);
            var arguments = new SampleArguments(ServiceOf(client), setOptionalValues, deadline.Token);
            var exception = await Record.ExceptionAsync(async () =>
                await FinishAsync(method.Invoke(host.Client(client), arguments.For(method))).WaitAsync(LongestCall));
            failure = exception?.GetBaseException() ?? failure;
        }

        return (sent, failure);
    }

    // The server has one geometry service; the other services are the publisher's.
    private static string ServiceOf(Type client) =>
        client == typeof(HonuaGeometryServerClient) ? "Utilities/Geometry" : "sample";

    private static async Task FinishAsync(object? call)
    {
        if (call is Task task)
        {
            await task;
            return;
        }

        var sequence = call?.GetType().GetInterfaces()
            .FirstOrDefault(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IAsyncEnumerable<>));
        if (sequence is not null)
        {
            await (Task)typeof(ServerRouteParityTests).GetMethod(nameof(ReadFirstAsync), BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(sequence.GenericTypeArguments).Invoke(null, [call])!;
        }
    }

    private static async Task ReadFirstAsync<T>(IAsyncEnumerable<T> items)
    {
        await foreach (var _ in items)
        {
            return;
        }
    }
}
