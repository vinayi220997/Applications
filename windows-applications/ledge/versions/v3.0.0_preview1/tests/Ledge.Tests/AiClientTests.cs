using System.Net;
using System.Text.Json;
using Ledge.Core;

namespace Ledge.Tests;

public class AiClientTests
{
    const string Reply = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"  Fixed text.  \\n\"}}]}";

    [Fact]
    public void BuildBody_HasModelAndMessages()
    {
        using var d = JsonDocument.Parse(AiClient.BuildBody("gpt-x", "be brief", "hello \"world\""));
        var root = d.RootElement;
        Assert.Equal("gpt-x", root.GetProperty("model").GetString());
        Assert.Equal(0.3, root.GetProperty("temperature").GetDouble(), 6);
        var msgs = root.GetProperty("messages");
        Assert.Equal(2, msgs.GetArrayLength());
        Assert.Equal("system", msgs[0].GetProperty("role").GetString());
        Assert.Equal("be brief", msgs[0].GetProperty("content").GetString());
        Assert.Equal("user", msgs[1].GetProperty("role").GetString());
        Assert.Equal("hello \"world\"", msgs[1].GetProperty("content").GetString());
    }

    [Fact]
    public void ParseReply_TrimsContent() => Assert.Equal("Fixed text.", AiClient.ParseReply(Reply));

    [Fact]
    public void ParseReply_NullContent_IsEmpty() =>
        Assert.Equal("", AiClient.ParseReply("{\"choices\":[{\"message\":{\"content\":null}}]}"));

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"choices\":[]}")]
    [InlineData("not json")]
    public void ParseReply_Malformed_Throws(string body) => Assert.ThrowsAny<Exception>(() => AiClient.ParseReply(body));

    [Fact]
    public void Prompts_CoverTheUiActions()
    {
        Assert.Equal(6, AiClient.Prompts.Count);
        Assert.All(AiClient.Prompts.Values, v => Assert.False(string.IsNullOrWhiteSpace(v)));
    }

    [Fact]
    public async Task RunAsync_Success_SendsBearerKeyAndBody()
    {
        var h = new FakeHandler(_ => FakeHandler.Text(Reply));
        var r = await new AiClient(new HttpClient(h)).RunAsync("https://ai.test/v1/chat", "sk-123", "m", "fix it", "teh text");
        Assert.Equal("Fixed text.", r);
        var req = h.Requests.Single();
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("https://ai.test/v1/chat", req.RequestUri!.ToString());
        Assert.Equal("Bearer", req.Headers.Authorization!.Scheme);
        Assert.Equal("sk-123", req.Headers.Authorization.Parameter);
        Assert.Equal(AiClient.BuildBody("m", "fix it", "teh text"), h.Bodies.Single());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RunAsync_MissingKey_Throws_WithoutRequest(string key)
    {
        var h = new FakeHandler(_ => FakeHandler.Text(Reply));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new AiClient(new HttpClient(h)).RunAsync("https://ai.test", key, "m", "i", "t"));
        Assert.Contains("API key", ex.Message);
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task RunAsync_ErrorStatus_ThrowsWithStatusAndBody()
    {
        var h = new FakeHandler(_ => FakeHandler.Text("{\"error\":\"bad key\"}", HttpStatusCode.Unauthorized));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new AiClient(new HttpClient(h)).RunAsync("https://ai.test", "k", "m", "i", "t"));
        Assert.Contains("401", ex.Message);
        Assert.Contains("bad key", ex.Message);
    }

    [Fact]
    public async Task RunAsync_LongErrorBody_Truncated()
    {
        var h = new FakeHandler(_ => FakeHandler.Text(new string('z', 2000), HttpStatusCode.InternalServerError));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new AiClient(new HttpClient(h)).RunAsync("https://ai.test", "k", "m", "i", "t"));
        Assert.True(ex.Message.Length < 400);
    }
}
