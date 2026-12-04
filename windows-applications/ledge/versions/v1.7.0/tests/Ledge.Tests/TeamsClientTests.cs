using System.Text.Json;
using Ledge.Core;

namespace Ledge.Tests;

public class TeamsClientTests
{
    readonly List<string> _saved = new();
    TeamsClient New() => new(() => "tok", t => _saved.Add(t));

    [Fact]
    public void MeetingUpdate_ParsedIntoState()
    {
        var c = New();
        var changed = 0;
        c.StateChanged += () => changed++;
        c.HandleMessage("{\"requestId\":1,\"meetingUpdate\":{\"meetingState\":{\"isInMeeting\":true,\"isMuted\":true,\"isVideoOn\":false,\"isHandRaised\":true,\"isRecordingOn\":true,\"isBackgroundBlurred\":true,\"isSharing\":true},\"meetingPermissions\":{\"canToggleMute\":true,\"canToggleVideo\":true,\"canToggleHand\":false,\"canLeave\":true,\"canReact\":true,\"canToggleBlur\":true,\"canPair\":true}}}");
        var s = c.State;
        Assert.True(s.IsInMeeting); Assert.True(s.IsMuted); Assert.False(s.IsVideoOn); Assert.True(s.IsHandRaised);
        Assert.True(s.IsRecordingOn); Assert.True(s.IsBackgroundBlurred); Assert.True(s.IsSharing);
        Assert.True(s.CanToggleMute); Assert.True(s.CanToggleVideo); Assert.False(s.CanToggleHand); Assert.True(s.CanLeave);
        Assert.True(s.CanReact); Assert.True(s.CanToggleBlur); Assert.True(s.CanPair);
        Assert.Equal(1, changed);
    }

    [Fact]
    public void MeetingUpdate_KeysAreCaseInsensitive()
    {
        var c = New();
        c.HandleMessage("{\"MeetingUpdate\":{\"MEETINGSTATE\":{\"IsInMeeting\":true,\"ISMUTED\":true},\"meetingpermissions\":{\"CanLeave\":true}}}");
        Assert.True(c.State.IsInMeeting);
        Assert.True(c.State.IsMuted);
        Assert.True(c.State.CanLeave);
        Assert.False(c.State.IsVideoOn);
    }

    [Fact]
    public void MeetingUpdate_ReplacesPreviousState()
    {
        var c = New();
        c.HandleMessage("{\"meetingUpdate\":{\"meetingState\":{\"isInMeeting\":true,\"isMuted\":true}}}");
        c.HandleMessage("{\"meetingUpdate\":{\"meetingState\":{\"isInMeeting\":false}}}");
        Assert.False(c.State.IsInMeeting);
        Assert.False(c.State.IsMuted);
    }

    [Fact]
    public void MeetingUpdate_WithoutSections_GivesDefaultState()
    {
        var c = New();
        var changed = 0;
        c.StateChanged += () => changed++;
        c.HandleMessage("{\"meetingUpdate\":{}}");
        Assert.False(c.State.IsInMeeting);
        Assert.Equal(1, changed);
    }

    [Fact]
    public void NonBooleanFlags_AreFalse()
    {
        var c = New();
        c.HandleMessage("{\"meetingUpdate\":{\"meetingState\":{\"isInMeeting\":\"true\",\"isMuted\":1}}}");
        Assert.False(c.State.IsInMeeting);
        Assert.False(c.State.IsMuted);
    }

    [Fact]
    public void TokenRefresh_SavesToken()
    {
        var c = New();
        c.HandleMessage("{\"tokenRefresh\":\"new-token\"}");
        Assert.Equal(new[] { "new-token" }, _saved);
    }

    [Fact]
    public void TokenRefresh_CaseInsensitive_AndCombinedWithUpdate()
    {
        var c = New();
        c.HandleMessage("{\"TokenRefresh\":\"abc\",\"meetingUpdate\":{\"meetingState\":{\"isInMeeting\":true}}}");
        Assert.Equal(new[] { "abc" }, _saved);
        Assert.True(c.State.IsInMeeting);
    }

    [Theory]
    [InlineData("{\"tokenRefresh\":\"\"}")]
    [InlineData("{\"tokenRefresh\":null}")]
    [InlineData("{\"tokenRefresh\":5}")]
    public void TokenRefresh_EmptyOrWrongType_NotSaved(string json)
    {
        New().HandleMessage(json);
        Assert.Empty(_saved);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[1,2,3]")]
    [InlineData("42")]
    [InlineData("\"str\"")]
    [InlineData("{\"something\":\"else\"}")]
    public void Junk_IsIgnored(string json)
    {
        var c = New();
        var changed = 0;
        c.StateChanged += () => changed++;
        c.HandleMessage(json);
        Assert.Equal(0, changed);
        Assert.False(c.State.IsInMeeting);
        Assert.Empty(_saved);
    }

    [Fact]
    public void BuildUri_HasPortAndEscapedParams()
    {
        var u = TeamsClient.BuildUri("a b&c", "1.0.0");
        Assert.Equal("ws", u.Scheme);
        Assert.Equal("localhost", u.Host);
        Assert.Equal(8124, u.Port);
        Assert.Contains("token=a%20b%26c", u.Query);
        Assert.Contains("protocol-version=2.0.0", u.Query);
        Assert.Contains("manufacturer=Ledge", u.Query);
        Assert.Contains("app-version=1.0.0", u.Query);
    }

    [Fact]
    public void BuildUri_EmptyToken() => Assert.Contains("token=&", TeamsClient.BuildUri("", "1").Query);

    [Fact]
    public void BuildRequest_DefaultParameters()
    {
        using var d = JsonDocument.Parse(TeamsClient.BuildRequest("toggle-mute", 7));
        Assert.Equal("toggle-mute", d.RootElement.GetProperty("action").GetString());
        Assert.Equal(7, d.RootElement.GetProperty("requestId").GetInt32());
        Assert.Equal(JsonValueKind.Object, d.RootElement.GetProperty("parameters").ValueKind);
        Assert.Empty(d.RootElement.GetProperty("parameters").EnumerateObject());
    }

    [Fact]
    public void BuildRequest_WithParameters()
    {
        using var d = JsonDocument.Parse(TeamsClient.BuildRequest("send-reaction", 2, new { type = "like" }));
        Assert.Equal("like", d.RootElement.GetProperty("parameters").GetProperty("type").GetString());
    }

    [Fact]
    public async Task SendAsync_WhenNotConnected_ReturnsFalse()
    {
        var c = New();
        Assert.False(c.Connected);
        Assert.False(await c.SendAsync("toggle-mute"));
    }
}
