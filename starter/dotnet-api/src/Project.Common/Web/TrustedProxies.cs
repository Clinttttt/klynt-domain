using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using IPNetwork = System.Net.IPNetwork;

namespace Project.Common.Web;

public static class TrustedProxies
{
    public const string ConfigurationKey = "ForwardedHeaders:TrustedProxies";

    private const string Loopback = "127.0.0.0/8,::1/128";

    public static IServiceCollection AddTrustedProxyForwarding(
        this IServiceCollection services, IConfiguration configuration)
    {
        IPNetwork[] trusted = Parse($"{Loopback},{configuration[ConfigurationKey]}");
        return services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = null;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (IPNetwork network in trusted)
            {
                options.KnownIPNetworks.Add(network);
            }
        });
    }

    public static IApplicationBuilder UseTrustedProxyForwarding(this IApplicationBuilder app) =>
        app.UseForwardedHeaders();

    private static IPNetwork[] Parse(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ParseEntry).ToArray();

    private static IPNetwork ParseEntry(string entry)
    {
        if (entry.Contains('/'))
        {
            return IPNetwork.Parse(entry);
        }

        IPAddress address = IPAddress.Parse(entry);
        return new IPNetwork(address, address.GetAddressBytes().Length * 8);
    }
}
