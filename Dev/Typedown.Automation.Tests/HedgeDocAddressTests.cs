using System;
using Typedown.Core.Services;
using Xunit;

namespace Typedown.Automation.Tests;

/// <summary>
/// The addresses a HedgeDoc server answers with are shown and opened in the browser: only http(s) on the configured
/// host is taken; a password goes over plain http only to the local network (the audit of 2026-12-23, M3).
/// </summary>
public class HedgeDocAddressTests
{
    [Theory]
    [InlineData("https://md.example.com", "https://md.example.com/abc123", "https://md.example.com/abc123")]
    [InlineData("https://md.example.com", "https://MD.example.com/s/xyz/", "https://md.example.com/s/xyz")]
    // A proxy handing out http:// for an https site: the configured scheme kept.
    [InlineData("https://md.example.com", "http://md.example.com/abc", "https://md.example.com/abc")]
    [InlineData("http://192.168.1.5:3000", "http://192.168.1.5:3000/abc", "http://192.168.1.5:3000/abc")]
    public void AnAddressOnTheServerIsTaken(string server, string location, string expected) =>
        Assert.Equal(expected, HedgeDocAddress.NormalizeLocation(server, new Uri(location, UriKind.Absolute)), ignoreCase: true);

    [Fact]
    public void ARelativeAddressIsOnTheServer() =>
        Assert.Equal("https://md.example.com/abc123", HedgeDocAddress.NormalizeLocation("https://md.example.com", new Uri("/abc123", UriKind.Relative)));

    [Theory]
    [InlineData("https://evil.example.net/abc")]
    [InlineData("https://md.example.com.evil.net/abc")]
    [InlineData("file://attacker/share/payload.exe")]
    [InlineData("search-ms:query=x&crumb=location:\\\\attacker\\share")]
    [InlineData("ms-settings:display")]
    [InlineData("ftp://md.example.com/abc")]
    [InlineData("javascript:alert(1)")]
    public void AnythingElseIsRefused(string location) =>
        Assert.Null(HedgeDocAddress.NormalizeLocation("https://md.example.com", new Uri(location, UriKind.Absolute)));

    [Theory]
    [InlineData("https://md.example.com", true)]
    [InlineData("md.example.com", true)]
    [InlineData("http://192.168.1.5:3000", true)]
    [InlineData("http://localhost:3000", true)]
    [InlineData("http://md.example.com", false)]
    [InlineData("http://203.0.113.7", false)]
    [InlineData("", false)]
    public void APasswordGoesOverPlainHttpOnlyToTheLocalNetwork(string server, bool may) =>
        Assert.Equal(may, HedgeDocAddress.MaySendPassword(server));
}
