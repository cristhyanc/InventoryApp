using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Nayax;
using InventoryApi.Auth.E2ETesting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace InventoryApi.Tests.Auth;

/// <summary>
/// The per-process Nayax token key of the dedicated end-to-end testing host
/// (<see cref="E2ETestNayaxTokenProtection"/>): generated only in that host and only when it was
/// given no key, so every other environment keeps exactly the token protection it had.
/// </summary>
public class E2ETestNayaxTokenProtectionTests
{
    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void Outside_the_E2E_host_an_unconfigured_section_stays_unconfigured(string environmentName)
    {
        var configured = new NayaxTokenProtectionOptions();

        var resolved = E2ETestNayaxTokenProtection.Resolve(configured, new StubHostEnvironment(environmentName));

        Assert.Same(configured, resolved);
        Assert.False(resolved.IsConfigured);
    }

    [Fact]
    public void A_configured_key_is_kept_even_in_the_E2E_host()
    {
        var configured = new NayaxTokenProtectionOptions { ActiveKeyId = "configured" };
        configured.Keys["configured"] = Convert.ToBase64String(new byte[NayaxTokenProtectionConfiguration.KeySizeInBytes]);

        var resolved = E2ETestNayaxTokenProtection.Resolve(
            configured, new StubHostEnvironment(E2ETestEnvironment.EnvironmentName));

        Assert.Same(configured, resolved);
    }

    [Fact]
    public void The_E2E_host_with_no_key_gets_one_fresh_working_key_per_resolution()
    {
        var environment = new StubHostEnvironment(E2ETestEnvironment.EnvironmentName);

        var first = E2ETestNayaxTokenProtection.Resolve(new NayaxTokenProtectionOptions(), environment);
        var second = E2ETestNayaxTokenProtection.Resolve(new NayaxTokenProtectionOptions(), environment);

        Assert.Equal(E2ETestNayaxTokenProtection.EphemeralKeyId, first.ActiveKeyId);
        Assert.NotEqual(first.Keys[first.ActiveKeyId], second.Keys[second.ActiveKeyId]);

        // The generated material is a valid key for the real protector, which round-trips a token.
        var protector = new AesGcmNayaxTokenProtector(first);
        var businessId = BusinessId.From(7);
        var protectedToken = protector.Protect("synthetic", businessId);
        Assert.Equal("synthetic", protector.Unprotect(protectedToken, businessId));
    }

    private sealed class StubHostEnvironment : IHostEnvironment
    {
        public StubHostEnvironment(string environmentName) => EnvironmentName = environmentName;

        public string EnvironmentName { get; set; }

        public string ApplicationName { get; set; } = "InventoryApi.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
