using System.Security.Cryptography;
using Inventory.Infrastructure.Nayax;

namespace InventoryApi.Auth.E2ETesting;

/// <summary>
/// The Nayax token encryption key the dedicated end-to-end testing host uses when none is
/// configured: one random 256-bit key, generated in memory when the host starts and never written
/// anywhere.
///
/// The E2E fixture stores a synthetic Nayax connection for Business A, so that the browser suite
/// has one business in the connected state beside Business B, which has none. Storing that
/// connection - and reading it back on every fleet read, through the production
/// <c>NayaxRequestCredentialProvider</c> - needs a working <see cref="INayaxTokenProtector"/>, and
/// with no key configured the host would get the fail-closed protector instead. A key generated
/// per process is enough: the E2E database is deleted before every run, so no ciphertext ever
/// outlives the key that wrote it, and no key material is configured, committed or logged.
///
/// It is used only behind <see cref="E2ETestEnvironment"/>, and only when the host was given no key
/// of its own; every other environment keeps the configured key or the fail-closed protector,
/// exactly as before.
/// </summary>
public static class E2ETestNayaxTokenProtection
{
    /// <summary>The key id recorded beside the synthetic connection's ciphertext.</summary>
    public const string EphemeralKeyId = "e2e-ephemeral";

    /// <summary>
    /// The options to register: <paramref name="configured"/> unchanged when it holds key material
    /// or when this is not the E2E host, otherwise a single freshly generated key.
    /// </summary>
    public static NayaxTokenProtectionOptions Resolve(
        NayaxTokenProtectionOptions configured,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configured);
        ArgumentNullException.ThrowIfNull(environment);

        if (configured.IsConfigured || !E2ETestEnvironment.IsEnabled(environment))
        {
            return configured;
        }

        var ephemeral = new NayaxTokenProtectionOptions { ActiveKeyId = EphemeralKeyId };
        ephemeral.Keys[EphemeralKeyId] = Convert.ToBase64String(
            RandomNumberGenerator.GetBytes(NayaxTokenProtectionConfiguration.KeySizeInBytes));

        return ephemeral;
    }
}
