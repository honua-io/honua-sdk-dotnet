using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.AI.Mcp;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaMcpAnswerTests
{
    [Fact]
    public async Task StreamWithOnlyPingsAndOtherAnswers_StopsAtTotalTimeout()
    {
        using var stream = new EndlessPingsAndOtherAnswerStream();
        var client = Client(
            _ => EventStream(new StreamContent(stream)),
            new HonuaMcpClientOptions { TotalTimeout = TimeSpan.FromMilliseconds(150) });

        var failure = await Assert.ThrowsAnyAsync<HonuaHttpException>(
            () => client.ListToolsAsync().WaitAsync(TimeSpan.FromSeconds(5)));

        Assert.Equal(HonuaFailureKind.Timeout, failure.FailureKind);
    }

    [Fact]
    public async Task AnswerOnAStreamThatStaysOpen_IsReturnedAtOnce()
    {
        using var stream = new OpenEndedStream("event: message\r\ndata: {\"jsonrpc\":\"2.0\",\"id\":1,\r\ndata: \"result\":{\"tools\":[{\"name\":\"maps\"}]}}\r\n\r\n");
        var client = Client(_ => EventStream(new StreamContent(stream)));

        var tools = await client.ListToolsAsync().WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Equal("maps", Assert.Single(tools.Tools).Name);
    }

    [Theory]
    [InlineData("""{"jsonrpc":"2.0","id":7,"result":{"tools":[]}}""")]
    [InlineData("""{"jsonrpc":"2.0","result":{"tools":[]}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":7,"error":{"code":-1,"message":"other"}}""")]
    public async Task AnswerToAnotherRequest_IsRefused(string answer)
    {
        var json = Client(_ => Json(answer));
        var stream = Client(_ => EventStream(new StringContent($"data: {answer}\n\n")));

        foreach (var client in new[] { json, stream })
        {
            var failure = await Assert.ThrowsAsync<HonuaMcpException>(() => client.ListToolsAsync());
            Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
        }
    }

    [Fact]
    public async Task ErrorWithoutAnId_IsTheAnswer()
    {
        var client = Client(_ => Json("""{"jsonrpc":"2.0","id":null,"error":{"code":-32700,"message":"Parse error"}}"""));

        Assert.Equal(-32700, (await Assert.ThrowsAsync<HonuaMcpException>(() => client.ListToolsAsync())).JsonRpcErrorCode);
    }

    [Fact]
    public async Task StreamLargerThanTheLimit_IsRefused()
    {
        var client = Client(_ => EventStream(new StringContent($"data: {new string('x', 512)}\n\n")), new HonuaMcpClientOptions { MaxResponseBytes = 128 });

        var failure = await Assert.ThrowsAsync<HonuaMcpException>(() => client.CallToolAsync("write"));

        Assert.True(failure.FailureReceipt.WriteMayHaveCommitted);
    }

    [Fact]
    public async Task Initialize_ReplacesAnExpiredSession()
    {
        var live = "first";
        var client = Client(request =>
        {
            var sent = request.Headers.TryGetValues("Mcp-Session-Id", out var values) ? values.Single() : null;
            var body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            using var call = JsonDocument.Parse(body);
            var isInitialize = call.RootElement.GetProperty("method").GetString() == "initialize";
            if (sent is null ? !isInitialize : sent != live)
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            var id = call.RootElement.TryGetProperty("id", out var number) ? number.GetInt64() : 0;
            var response = Json($$$"""{"jsonrpc":"2.0","id":{{{id}}},"result":{"tools":[]}}""");
            response.Headers.Add("Mcp-Session-Id", live);
            return response;
        });
        await client.InitializeAsync();

        live = "second";
        await Assert.ThrowsAsync<HonuaMcpException>(() => client.ListToolsAsync());
        var session = await client.InitializeAsync();
        await client.ListToolsAsync();

        Assert.Equal("second", session.SessionId);
    }

    [Fact]
    public async Task ResourceLink_KeepsItsAddress()
    {
        const string link = """{"type":"resource_link","uri":"honua://exports/1","name":"parcels.gpkg","title":"Parcels","description":"Export","mimeType":"application/geopackage","size":12}""";
        var client = Client(_ => Json($$$"""{"jsonrpc":"2.0","id":1,"result":{"content":[{{{link}}}]}}"""));

        var block = Assert.Single((await client.CallToolAsync("export")).Content);

        Assert.Equal(("honua://exports/1", "parcels.gpkg", "Parcels", "Export", 12L), (block.Uri, block.Name, block.Title, block.Description, block.Size));
    }

    private static HonuaMcpClient Client(Func<HttpRequestMessage, HttpResponseMessage> respond, HonuaMcpClientOptions? options = null)
        => new(new HttpClient(new McpTestHttpHandler(request => Task.FromResult(respond(request)))) { BaseAddress = new Uri("https://honua.test") }, options);

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage EventStream(HttpContent content)
    {
        content.Headers.ContentType = new("text/event-stream");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private sealed class OpenEndedStream(string text) : MemoryStream(Encoding.UTF8.GetBytes(text))
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await base.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return read;
        }

        public override bool CanSeek => false;
    }

    private sealed class EndlessPingsAndOtherAnswerStream : Stream
    {
        private static readonly byte[] OtherAnswer = Encoding.UTF8.GetBytes("data: {\"jsonrpc\":\"2.0\",\"id\":7,\"result\":{\"tools\":[]}}\n\n");
        private static readonly byte[] Ping = Encoding.UTF8.GetBytes(": ping\n\n");
        private bool _sentOther;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var chunk = _sentOther ? Ping : OtherAnswer;
            if (!_sentOther)
            {
                _sentOther = true;
            }
            else
            {
                await Task.Delay(20, cancellationToken);
            }

            chunk.CopyTo(buffer);
            return chunk.Length;
        }
    }
}
