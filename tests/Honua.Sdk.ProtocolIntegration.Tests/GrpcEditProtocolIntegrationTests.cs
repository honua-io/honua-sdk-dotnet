using System.Net;
using System.Net.Http.Headers;
using Honua.Sdk.Grpc;
using Honua.Sdk.Grpc.Models;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.ProtocolIntegration.Tests;

[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
[Trait("Mutation", "Destructive")]
public sealed class GrpcEditProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    private readonly ProtocolIntegrationFixture _fixture = fixture;

    [ProtocolIntegrationFact(ProtocolIntegrationRequiredFixture.FeatureServerEditEntitlement)]
    public async Task ApplyEdits_WhoseResponseIsLost_IsNotSentAgain()
    {
        using var timeout = _fixture.CreateTimeoutScope(TimeSpan.FromSeconds(90));
        var name = $"sdk-live-{Guid.NewGuid():N}";
        using var transport = new LostEditResponseHandler();
        using var client = CreateClient(transport);

        try
        {
            await Assert.ThrowsAsync<HonuaGrpcException>(() => client.ApplyEditsAsync(
                new ApplyEditsRequest
                {
                    ServiceId = _fixture.Options.ServiceName,
                    LayerId = _fixture.Options.LayerId,
                    Adds = [new Feature { Attributes = new Dictionary<string, object?> { ["name"] = name } }]
                },
                timeout.Token)).ConfigureAwait(false);

            Assert.Equal(1, transport.EditRequests);
            Assert.Single(await FindObjectIdsAsync(name, timeout.Token).ConfigureAwait(false));
        }
        finally
        {
            await DeleteAsync(name).ConfigureAwait(false);
        }
    }

    private HonuaGrpcClient CreateClient(HttpMessageHandler transport)
        => new(Options.Create(new HonuaGrpcClientOptions
        {
            BaseAddress = _fixture.Options.GrpcBaseUri ?? _fixture.BaseUri,
            ApiKey = _fixture.Options.ApiKey,
            BearerToken = _fixture.Options.BearerToken,
            PrimaryHttpMessageHandlerFactory = () => transport
        }));

    private async Task<long[]> FindObjectIdsAsync(string name, CancellationToken cancellationToken)
    {
        var response = await _fixture.GrpcClient.QueryFeaturesAsync(
            new QueryFeaturesRequest
            {
                ServiceId = _fixture.Options.ServiceName,
                LayerId = _fixture.Options.LayerId,
                Where = $"name = '{name}'",
                IncludeGeometry = false
            },
            cancellationToken).ConfigureAwait(false);
        return response.Features.Select(feature => feature.Id).ToArray();
    }

    private async Task DeleteAsync(string name)
    {
        using var timeout = _fixture.CreateTimeoutScope(TimeSpan.FromSeconds(30));
        await _fixture.GrpcClient.ApplyEditsAsync(
            new ApplyEditsRequest
            {
                ServiceId = _fixture.Options.ServiceName,
                LayerId = _fixture.Options.LayerId,
                Deletes = await FindObjectIdsAsync(name, timeout.Token).ConfigureAwait(false)
            },
            timeout.Token).ConfigureAwait(false);
    }

    /// <summary>Lets the server finish the first edit, then reports it as unavailable.</summary>
    private sealed class LostEditResponseHandler() : DelegatingHandler(new SocketsHttpHandler { AllowAutoRedirect = false })
    {
        private const string Unavailable = "14";
        private int _editRequests;

        public int EditRequests => _editRequests;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var isEdit = request.RequestUri!.AbsolutePath.EndsWith("/ApplyEdits", StringComparison.Ordinal);
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!isEdit || Interlocked.Increment(ref _editRequests) > 1)
            {
                return response;
            }

            using (response)
            {
                await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            }

            var lost = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Version = HttpVersion.Version20,
                RequestMessage = request,
                Content = new ByteArrayContent([])
            };
            lost.Content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");
            lost.Headers.Add("grpc-status", Unavailable);
            return lost;
        }
    }
}
