// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Geospatial.V1;
using Grpc.Net.Client;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.GeoServices.GeometryServer;
using Honua.Sdk.Grpc;
using Honua.Sdk.Grpc.Models;
using Honua.Sdk.MetaSmoke.Tests.Failures;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Tests.Streaming;
using Honua.Sdk.Scenes;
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
    ];

    private static readonly Dictionary<Type, Google.Protobuf.Reflection.ServiceDescriptor> GrpcServices = new()
    {
        [typeof(HonuaGrpcClient)] = FeatureService.Descriptor,
        [typeof(HonuaProcessGrpcClient)] = ProcessService.Descriptor,
        [typeof(HonuaSceneGrpcClient)] = SceneService.Descriptor,
        [typeof(HonuaSceneTileGrpcClient)] = TileService.Descriptor,
    };

    private static readonly HashSet<string> TestedSeparately =
    [
        // WebSocket calls tested in EveryWebSocketCall_ConnectsToARouteThePinnedServerServes.
        "HonuaFeatureStreamClient.ConnectAsync",
        "HonuaFeatureStreamClient.ReconnectAsync",
        "HonuaFeatureStreamClient.SubscribeAsync",
        "HonuaFeatureStreamClient.HeartbeatAsync",
        "HonuaFeatureStreamClient.UnsubscribeAsync",

        // Session follow-up calls tested in EverySessionFollowUpCall_IsOneThePinnedServerServes.
        "HonuaMcpClient.TerminateSessionAsync",
        "HonuaSceneClient.OpenAssetSessionAsync",
    ];

    private static readonly HashSet<string> NotInTheProtocol =
    [
        .. from client in new[] { "HonuaOgcFeaturesClient", "HonuaWfsClient" }
           from operation in new[] { "Add", "Delete", "Download", "List", "Update" }
           select $"{client}.{operation}Attachment{(operation == "List" ? "s" : "")}Async",
        "HonuaOgcCoveragesClient.GetCoverageStatisticsAsync",
        "HonuaWcsClient.GetCoverageStatisticsAsync",
        "HonuaGrpcClient.DownloadAttachmentAsync",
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

    [Fact]
    public async Task EveryWebSocketCall_ConnectsToARouteThePinnedServerServes()
    {
        var opened = new ConcurrentQueue<Uri>();
        var frameTypes = new ConcurrentQueue<string>();
        await using var client = new HonuaFeatureStreamClient(
            new HonuaFeatureStreamClientOptions { BaseAddress = RestClientHost.BaseAddress },
            (uri, _, _) => Task.FromResult<System.Net.WebSockets.WebSocket>(CreateFeatureStreamSocket(uri, opened, frameTypes)));

        var subscribe = new FeatureStreamSubscribeRequest
        {
            SubscriptionId = "sub-1",
            Source = new FeatureSource { ServiceId = "sample", LayerId = 1 },
        };

        var connection = await client.ConnectAsync(new FeatureStreamConnectRequest { Subscriptions = [subscribe] });
        _ = await client.HeartbeatAsync(new FeatureStreamHeartbeatRequest { ConnectionId = connection.ConnectionId });
        await client.UnsubscribeAsync(new FeatureStreamUnsubscribeRequest { SubscriptionId = "sub-1" });
        _ = await client.ReconnectAsync(new FeatureStreamReconnectRequest
        {
            ConnectionId = connection.ConnectionId,
            LastSequenceNumber = 1,
            Subscriptions = [subscribe],
        });

        await using (var events = client.SubscribeAsync(subscribe).GetAsyncEnumerator())
        {
            Assert.True(await events.MoveNextAsync());
        }

        Assert.NotEmpty(opened);
        foreach (var uri in opened)
        {
            var httpUri = new UriBuilder(uri)
            {
                Scheme = uri.Scheme == "wss" ? Uri.UriSchemeHttps : Uri.UriSchemeHttp,
            }.Uri;
            Assert.Null(Server.ProblemWith(new SentRequest("GET", httpUri, null, null), SampleArguments.IsValue));
        }

        Assert.Contains("subscribe", frameTypes);
        Assert.Contains("ping", frameTypes);
        Assert.Contains("unsubscribe", frameTypes);
    }

    [Fact]
    public async Task EverySessionFollowUpCall_IsOneThePinnedServerServes()
    {
        var sent = new ConcurrentQueue<SentRequest>();
        using var host = new RestClientHost(async (request, _) =>
        {
            sent.Enqueue(await SentRequest.ReadAsync(request));
            return CreateSessionFollowUpResponse(request);
        });

        var mcp = host.Client<HonuaMcpClient>();
        _ = await mcp.InitializeAsync();
        await mcp.TerminateSessionAsync();

        var scenes = host.Client<HonuaSceneClient>();
        var resolution = await scenes.ResolveSceneCatalogAsync("sample");
        await using (await scenes.OpenAssetSessionAsync(resolution, resolution.Endpoints[0]))
        {
        }

        await using (await scenes.OpenAssetSessionAsync("sample", resolution.Endpoints[0]))
        {
        }

        Assert.Contains(sent, request => request.Method == "DELETE" && request.Address.AbsolutePath == "/mcp");
        Assert.Equal(2, sent.Count(request => request.Method == "POST" && request.Address.AbsolutePath == "/scenes/sample/access-envelope"));

        foreach (var request in sent)
        {
            Assert.Null(Server.ProblemWith(request, SampleArguments.IsValue));
        }
    }

    [Fact]
    public async Task EveryGrpcClientRequest_MatchesItsProtocolDefinition()
    {
        var problems = new ConcurrentBag<string>();
        await Parallel.ForEachAsync(GrpcClientMethods(), async (call, _) =>
        {
            foreach (var problem in await CheckGrpcCallAsync(call.Client, call.Method))
            {
                problems.Add(problem);
            }
        });

        Assert.True(problems.IsEmpty, string.Join(Environment.NewLine, problems.Order(StringComparer.Ordinal)));
    }

    private static FakeFeatureStreamWebSocket CreateFeatureStreamSocket(
        Uri uri,
        ConcurrentQueue<Uri> opened,
        ConcurrentQueue<string> frameTypes)
    {
        var sessionId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var connected = $$"""{"type":"status","status":"connected","message":"connected","sessionId":"{{sessionId}}","timestamp":"2026-05-01T12:00:00Z"}""";

        opened.Enqueue(uri);
        var socket = new FakeFeatureStreamWebSocket((message, self) =>
        {
            using var doc = JsonDocument.Parse(message);
            var type = doc.RootElement.GetProperty("type").GetString()!;
            frameTypes.Enqueue(type);
            EnqueueWebSocketReply(self, type);
            return Task.CompletedTask;
        });
        socket.EnqueueText(connected);
        return socket;
    }

    private static void EnqueueWebSocketReply(FakeFeatureStreamWebSocket socket, string frameType)
    {
        switch (frameType)
        {
            case "ping":
                socket.EnqueueText("""{"type":"heartbeat","timestamp":"2026-05-01T12:00:05Z"}""");
                break;
            case "unsubscribe":
                socket.EnqueueText("""{"type":"status","status":"unsubscribed","subscriptionId":"sub-1","timestamp":"2026-05-01T12:00:05Z"}""");
                break;
            case "subscribe":
                socket.EnqueueText("""{"type":"status","status":"subscribed","subscriptionId":"sub-1","timestamp":"2026-05-01T12:00:05Z"}""");
                break;
        }
    }

    private static HttpResponseMessage CreateSessionFollowUpResponse(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/mcp", StringComparison.OrdinalIgnoreCase))
        {
            var response = JsonResponse(
                request,
                """{"jsonrpc":"2.0","id":1,"result":{"protocolVersion":"2025-03-26","capabilities":{},"serverInfo":{"name":"honua","version":"1.0"}}}""");
            response.Headers.TryAddWithoutValidation("Mcp-Session-Id", "sample-session");
            return response;
        }

        if (path.EndsWith("/resolve", StringComparison.OrdinalIgnoreCase))
        {
            return JsonResponse(
                request,
                """
                {
                  "sceneId": "sample",
                  "endpoints": [
                    {
                      "kind": "primary",
                      "endpointFormat": "3d-tiles",
                      "url": "https://gis.example.test/scenes/sample/tileset.json",
                      "requiresAuthentication": true,
                      "accessSession": {
                        "method": "POST",
                        "href": "/scenes/sample/access-envelope"
                      }
                    }
                  ]
                }
                """);
        }

        if (path.EndsWith("/access-envelope", StringComparison.OrdinalIgnoreCase))
        {
            return JsonResponse(request, CreateAccessEnvelopeJson());
        }

        return JsonResponse(request, """{"success":true,"data":{}}""");
    }

    private static string CreateAccessEnvelopeJson()
    {
        var now = DateTimeOffset.UtcNow;
        return $$"""
        {
          "sceneId": "sample",
          "token": "sample-token",
          "expiresAt": "{{now.AddMinutes(15):O}}",
          "refreshAfter": "{{now.AddMinutes(7):O}}",
          "allowedMethods": ["GET", "HEAD"],
          "contractVersion": "2026-08-v1",
          "transports": [{ "kind": "header", "name": "X-Honua-Token", "valueTemplate": "{token}", "preferred": true }],
          "assetScopes": [{ "scheme": "https", "host": "gis.example.test", "port": 443, "pathPrefix": "/scenes/sample/" }]
        }
        """;
    }

    private static HttpResponseMessage JsonResponse(HttpRequestMessage request, string json) =>
        new(HttpStatusCode.OK)
        {
            RequestMessage = request,
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private static IEnumerable<(Type Client, MethodInfo Method)> GrpcClientMethods() =>
        GrpcServices.Keys
            .OrderBy(client => client.Name, StringComparer.Ordinal)
            .SelectMany(client => client.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(method => method.Name.EndsWith("Async", StringComparison.Ordinal)
                    && method.Name != nameof(IAsyncDisposable.DisposeAsync) && !method.ContainsGenericParameters)
                .Select(method => (Client: client, Method: method)));

    private static async Task<IReadOnlyList<string>> CheckGrpcCallAsync(Type client, MethodInfo method)
    {
        var descriptor = GrpcServices[client];
        var validPaths = descriptor.Methods
            .Select(rpc => $"/{descriptor.FullName}/{rpc.Name}")
            .ToHashSet(StringComparer.Ordinal);

        var sent = new ConcurrentQueue<SentRequest>();
        using var handler = CreateGrpcWebHandler(sent);
        using var channel = GrpcChannel.ForAddress(RestClientHost.BaseAddress, new GrpcChannelOptions
        {
            HttpHandler = handler,
            DisposeHttpClient = false,
        });
        var options = new HonuaGrpcClientOptions
        {
            BaseAddress = RestClientHost.BaseAddress,
            PrimaryHttpMessageHandlerFactory = () => CreateGrpcWebHandler(sent),
        };

        var instance = CreateGrpcClient(client, channel, options);
        Exception? failure;
        try
        {
            failure = await InvokeGrpcMethodAsync(instance, method);
        }
        finally
        {
            if (instance is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        return CollectGrpcProblems($"{client.Name}.{method.Name}", descriptor.FullName, validPaths, sent, failure);
    }

    private static MockHttpHandler CreateGrpcWebHandler(ConcurrentQueue<SentRequest> sent) =>
        new(async (request, _) =>
        {
            sent.Enqueue(await SentRequest.ReadAsync(request));
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new ByteArrayContent([0, 0, 0, 0, 0]),
            };
            response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/grpc-web");
            response.Headers.TryAddWithoutValidation("grpc-status", "0");
            return response;
        });

    private static object CreateGrpcClient(Type client, GrpcChannel channel, HonuaGrpcClientOptions options) =>
        client == typeof(HonuaSceneTileGrpcClient)
            ? new HonuaSceneTileGrpcClient(
                new HonuaSceneGrpcTileDelivery
                {
                    SceneId = "sample",
                    TargetUri = RestClientHost.BaseAddress,
                    Authority = RestClientHost.BaseAddress.Authority,
                    TransportProfile = HonuaGrpcTransport.GrpcWeb,
                    TlsRequired = true,
                    ServiceName = TileService.Descriptor.FullName,
                    GetTile = new HonuaSceneGrpcOperation
                    {
                        FullMethodName = $"{TileService.Descriptor.FullName}/GetTile",
                        CallShape = HonuaSceneGrpcCallShape.Unary,
                    },
                    StreamTiles = new HonuaSceneGrpcOperation
                    {
                        FullMethodName = $"{TileService.Descriptor.FullName}/StreamTiles",
                        CallShape = HonuaSceneGrpcCallShape.ServerStreaming,
                    },
                },
                options)
            : Activator.CreateInstance(client, channel, options)!;

    private static async Task<Exception?> InvokeGrpcMethodAsync(object instance, MethodInfo method)
    {
        Exception? failure = null;
        foreach (var setOptionalValues in new[] { false, true })
        {
            using var deadline = new CancellationTokenSource(LongestCall);
            var arguments = new SampleArguments("sample", setOptionalValues, deadline.Token);
            var invokeArgs = arguments.For(method);
            var parameters = method.GetParameters();
            for (var index = 0; index < parameters.Length; index++)
            {
                if (parameters[index].ParameterType == typeof(FeatureEditRequest))
                {
                    invokeArgs[index] = new FeatureEditRequest
                    {
                        Source = new FeatureSource { ServiceId = "sample", LayerId = 1 },
                        DeleteObjectIds = [1],
                    };
                }
            }

            var exception = await Record.ExceptionAsync(async () =>
                await FinishAsync(method.Invoke(instance, invokeArgs)).WaitAsync(LongestCall));
            failure = exception?.GetBaseException() ?? failure;
        }

        return failure;
    }

    private static IReadOnlyList<string> CollectGrpcProblems(
        string name,
        string serviceName,
        HashSet<string> validPaths,
        ConcurrentQueue<SentRequest> sent,
        Exception? failure)
    {
        if (sent.IsEmpty)
        {
            return !(NotInTheProtocol.Contains(name) && failure is NotSupportedException)
                ? [$"{name}: sent nothing: {failure?.Message}"]
                : [];
        }

        return [.. sent
            .Where(request => request.Method != "POST" || !validPaths.Contains(request.Address.AbsolutePath))
            .Select(request => $"{name}: {request.Method} {request.Address.AbsolutePath} is not in {serviceName}")];
    }

    private static IEnumerable<(Type Client, MethodInfo Method)> ClientMethods()
    {
        using var host = new RestClientHost((_, _) => throw new InvalidOperationException());
        return [.. host.RegisteredClients
            .Concat(ClientsBuiltOnAnHttpClient())
            .Distinct()
            .Except(OtherAddresses)
            .Except(GrpcServices.Keys)
            .OrderBy(client => client.Name, StringComparer.Ordinal)
            .SelectMany(client => client.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(method => method.Name.EndsWith("Async", StringComparison.Ordinal)
                    && method.Name != nameof(IAsyncDisposable.DisposeAsync) && !method.ContainsGenericParameters)
                .Where(method => !TestedSeparately.Contains($"{client.Name}.{method.Name}"))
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
