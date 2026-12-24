// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Reflection;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

internal delegate Task<HttpResponseMessage> ServerReply(HttpRequestMessage request, CancellationToken cancellationToken);

internal sealed record RestClientSettings
{
    public Uri Address { get; init; } = RestClientHost.BaseAddress;

    public TimeSpan? Timeout { get; init; }

    public TimeSpan? TotalTimeout { get; init; }

    public TimeProvider? Clock { get; init; }

    public bool EnableRetry { get; init; }

    public bool ApplicationHttpClient { get; init; }

    public int RegistrationCount { get; init; } = 1;

    public Func<CancellationToken, Task<string?>>? BearerTokenProvider { get; init; }

    public Action<IHonuaClientOptions>? Configure { get; init; }
}

/// <summary>Registers every client the packages offer against one scripted server.</summary>
internal sealed class RestClientHost : IDisposable
{
    public static readonly Uri BaseAddress = new("https://gis.example.test");

    private static readonly MethodInfo[] Registrations = FindRegistrations();
    private readonly ServiceProvider _provider;
    private readonly ServiceCollection _services = new();
    private readonly RestClientSettings _settings;

    public RestClientHost(ServerReply reply, RestClientSettings? settings = null)
    {
        _settings = settings ?? new RestClientSettings();
        foreach (var registration in Enumerable.Repeat(Registrations, _settings.RegistrationCount).SelectMany(all => all))
        {
            var optionsType = registration.GetParameters()[1].ParameterType.GenericTypeArguments[0];
            typeof(RestClientHost).GetMethod(nameof(Register), BindingFlags.Instance | BindingFlags.NonPublic)!
                .MakeGenericMethod(optionsType)
                .Invoke(this, [registration, (Action<IHonuaClientOptions>)Configure]);
        }

        if (_settings.Clock is { } clock)
        {
            _services.AddSingleton(new RequestClock(clock));
        }

        _provider = _services.BuildServiceProvider();
        HttpClient = new HttpClient(new MockHttpHandler((request, ct) => reply(request, ct))) { BaseAddress = _settings.Address };
        HttpClient.Timeout = _settings.Timeout ?? HttpClient.Timeout;

        void Configure(IHonuaClientOptions options)
        {
            options.BaseAddress = _settings.Address;
            options.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler((request, ct) => reply(request, ct));
            options.EnableRetry = _settings.EnableRetry;
            options.Timeout = _settings.Timeout ?? options.Timeout;
            options.TotalTimeout = _settings.TotalTimeout;
            if (_settings.BearerTokenProvider is { } provider)
            {
                options.GetType().GetProperty(nameof(IHonuaAuthenticationOptions.BearerTokenProvider))!.SetValue(options, provider);
            }

            _settings.Configure?.Invoke(options);
        }
    }

    public HttpClient HttpClient { get; }

    public HashSet<Type> UsedClients { get; } = [];

    public IEnumerable<Type> RegisteredClients => _services
        .Select(service => service.ServiceType)
        .Where(type => type.Assembly.GetName().Name!.StartsWith("Honua.Sdk", StringComparison.Ordinal)
            && type.Name.EndsWith("Client", StringComparison.Ordinal))
        .Select(type => _provider.GetRequiredService(type).GetType())
        .Distinct();

    public Uri AddressOf(string path) => new($"{_settings.Address.AbsoluteUri.TrimEnd('/')}/{path}");

    public CancellationToken Caller { get; init; }

    public T Client<T>()
        where T : class
    {
        UsedClients.Add(typeof(T));
        if (_settings.ApplicationHttpClient)
        {
            var takesHttpClient = typeof(T).GetConstructors().Any(
                constructor => constructor.GetParameters().Any(parameter => parameter.ParameterType == typeof(HttpClient)));
            return ActivatorUtilities.CreateInstance<T>(_provider, takesHttpClient ? [HttpClient] : []);
        }

        IEnumerable<Type> registered = [typeof(T), .. typeof(T).GetInterfaces()];
        return registered.Select(_provider.GetService).OfType<T>().FirstOrDefault()
            ?? throw new InvalidOperationException($"No package registers {typeof(T).Name}.");
    }

    public object Client(Type client) => new[] { client }.Concat(client.GetInterfaces())
        .Select(_provider.GetService)
        .FirstOrDefault(service => service?.GetType() == client)
        ?? ActivatorUtilities.CreateInstance(_provider, client, HttpClient);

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
