using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace InventoryApi.Http;

/// <summary>
/// Which proxies may tell this API the real client address (issue #1425). The anonymous feedback
/// submission route throttles per client address, and on App Service every request reaches the
/// container from the platform's front end, so without trusted forwarded headers every customer
/// would share one address.
///
/// <para><strong>What is trusted.</strong> Only <c>X-Forwarded-For</c> is processed (the scheme and
/// host are left alone), only its <em>rightmost</em> entry (<c>ForwardLimit = 1</c>, the entry the
/// nearest proxy appended), and only when the connection's own peer is loopback or matches
/// <c>ForwardedHeaders:KnownProxies</c> (exact addresses) or <c>ForwardedHeaders:KnownNetworks</c>
/// (CIDR ranges). A header from any other peer is ignored, so a caller who sets
/// <c>X-Forwarded-For</c> itself cannot choose its own throttle key; and a value a caller put
/// <em>before</em> the front end's own entry is never read.</para>
///
/// <para><strong>Shipped state.</strong> Both lists are empty, which trusts loopback only: on App
/// Service the header is then ignored and every public client shares the front end's address, so
/// the per-client limit is stricter than intended rather than spoofable. The owner sets the App
/// Service's front-end address before releasing the public form; see docs/architecture.md § Public
/// customer feedback endpoints for how to find it. <c>ASPNETCORE_FORWARDEDHEADERS_ENABLED</c> must
/// stay unset: it trusts every peer.</para>
///
/// <para>An entry that is not an address or a CIDR range fails startup here rather than being
/// skipped, so a typo cannot quietly leave the header untrusted.</para>
/// </summary>
public static class TrustedForwardedHeaders
{
    public const string KnownProxiesSection = "ForwardedHeaders:KnownProxies";

    public const string KnownNetworksSection = "ForwardedHeaders:KnownNetworks";

    /// <summary>Builds the middleware options from configuration.</summary>
    public static ForwardedHeadersOptions Create(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor,
            ForwardLimit = 1,
        };

        foreach (var value in Values(configuration, KnownProxiesSection))
        {
            if (!IPAddress.TryParse(value, out var address))
            {
                throw Invalid(KnownProxiesSection, value, "an IP address");
            }

            options.KnownProxies.Add(address);

            // Kestrel's dual-mode sockets report an IPv4 peer as IPv4-mapped IPv6; both forms are
            // trusted so the setting means the same thing either way.
            if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            {
                options.KnownProxies.Add(address.MapToIPv6());
            }
        }

        foreach (var value in Values(configuration, KnownNetworksSection))
        {
            if (!System.Net.IPNetwork.TryParse(value, out var network))
            {
                throw Invalid(KnownNetworksSection, value, "a CIDR range such as 10.0.0.0/8");
            }

            options.KnownIPNetworks.Add(network);
        }

        return options;
    }

    private static IEnumerable<string> Values(IConfiguration configuration, string section) =>
        configuration.GetSection(section)
            .GetChildren()
            .Select(child => child.Value?.Trim())
            .Where(value => !string.IsNullOrEmpty(value))
            .Select(value => value!);

    private static InvalidOperationException Invalid(string section, string value, string expected) =>
        new($"{section} contains '{value}', which is not {expected}. See docs/architecture.md "
            + "§ Public customer feedback endpoints.");
}
