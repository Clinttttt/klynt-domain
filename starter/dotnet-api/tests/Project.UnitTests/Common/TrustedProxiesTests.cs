using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Project.Common.Auth;
using Project.Common.Web;

namespace Project.UnitTests.Common;

public sealed class TrustedProxiesTests
{
    private const string ProxyNetwork = "172.18.0.0/16, 10.0.0.7";

    [Theory]
    [InlineData("one proxy", "172.18.0.1", "203.0.113.9", "203.0.113.9")]
    [InlineData("an IPv4 proxy on an IPv6 socket", "::ffff:172.18.0.1", "203.0.113.9", "203.0.113.9")]
    [InlineData("a client that sends a false address", "172.18.0.1", "1.2.3.4, 203.0.113.9", "203.0.113.9")]
    [InlineData("two proxies", "172.18.0.1", "203.0.113.9, 10.0.0.7", "203.0.113.9")]
    [InlineData("a false address from a private network", "172.18.0.1", "1.2.3.4, 192.168.1.50", "192.168.1.50")]
    [InlineData("no proxy, and a false address", "198.51.100.1", "1.2.3.4", "198.51.100.1")]
    public async Task The_api_sees_the_clients_own_address(string situation, string caller, string header, string seen)
    {
        await using WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>();
        await using WebApplicationFactory<Program> api = factory.WithWebHostBuilder(web => web
            .UseSetting("Jwt:SecretKey", new string('k', JwtOptions.SecretKeyMinLength))
            .UseSetting(TrustedProxies.ConfigurationKey, ProxyNetwork));

        HttpContext answered = await api.Server.SendAsync(http =>
        {
            http.Connection.RemoteIpAddress = IPAddress.Parse(caller);
            http.Request.Path = "/health/live";
            http.Request.Headers["X-Forwarded-For"] = header;
            http.Request.Headers["X-Forwarded-Proto"] = "https";
        });

        Assert.Equal((situation, seen), (situation, answered.Connection.RemoteIpAddress?.ToString()));
        Assert.Equal(caller != seen, answered.Request.IsHttps);
    }
}
