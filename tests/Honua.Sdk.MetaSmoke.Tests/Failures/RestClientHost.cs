// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Reflection;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

internal delegate Task<HttpResponseMessage> ServerReply(HttpRequestMessage request, CancellationToken cancellationToken);

/// <summary>Registers every REST client the packages offer against one scripted server.</summary>
internal sealed class RestClientHost : IDisposable
{
    public static readonly Uri BaseAddress = new("https://gis.example.test");

    private static readonly MethodInfo[] Registrations = FindRegistrations();
    private readonly ServiceProvider _provider;
    private readonly ServiceCollection _services = new();

    public RestClientHost(ServerReply reply, TimeSpan? timeout = null, bool enableRetry = false, TimeSpan? totalTimeout = null, Action<IHonuaClientOptions>? configure = null)
    {
        foreach (var registration in Registrations)
        {
            var optionsType = registration.GetParameters()[1].ParameterType.GenericTypeArguments[0];
            typeof(RestClientHost).GetMethod(nameof(Register), BindingFlags.Instance | BindingFlags.NonPublic)!
                .MakeGenericMethod(optionsType)
                .Invoke(this, [registration, (Action<IHonuaClientOptions>)Configure]);
        }

        _provider = _services.BuildServiceProvider();
        HttpClient = new HttpClient(new MockHttpHandler((request, ct) => reply(request, ct))) { BaseAddress = BaseAddress };

        HttpClient.Timeout = timeout ?? HttpClient.Timeout;

        void Configure(IHonuaClientOptions options)
        {
            options.BaseAddress = BaseAddress;
            options.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler((request, ct) => reply(request, ct));
            options.EnableRetry = enableRetry;
            options.Timeout = timeout ?? options.Timeout;
            options.TotalTimeout = totalTimeout;
            configure?.Invoke(options);
        }
    }

    public HttpClient HttpClient { get; }

    public CancellationToken Caller { get; init; }

    public T Client<T>()
        where T : class
    {
        IEnumerable<Type> registered = [typeof(T), .. typeof(T).GetInterfaces()];
        return registered.Select(_provider.GetService).OfType<T>().FirstOrDefault()
            ?? throw new InvalidOperationException($"No package registers {typeof(T).Name}.");
    }

    public void Dispose()
    {
        HttpClient.Dispose();
        _provider.Dispose();
    }

    private void Register<TOptions>(MethodInfo registration, Action<IHonuaClientOptions> configure)
        where TOptions : class, IHonuaClientOptions
        => registration.Invoke(null, [_services, (Action<TOptions>)(options => configure(options))]);

    private static MethodInfo[] FindRegistrations() =>
        Directory.GetFiles(AppContext.BaseDirectory, "Honua.Sdk*.dll")
            .Where(path => !path.EndsWith("Tests.dll", StringComparison.Ordinal))
            .Select(Assembly.LoadFrom)
            .SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => type is { IsAbstract: true, IsSealed: true })
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(IsClientRegistration)
            .ToArray();

    private static bool IsClientRegistration(MethodInfo method) =>
        method.Name.StartsWith("AddHonua", StringComparison.Ordinal)
        && method.GetParameters() is [{ ParameterType: var target }, { ParameterType: var configure }]
        && target == typeof(IServiceCollection)
        && configure.IsGenericType
        && configure.GetGenericTypeDefinition() == typeof(Action<>)
        && typeof(IHonuaClientOptions).IsAssignableFrom(configure.GenericTypeArguments[0]);
}
