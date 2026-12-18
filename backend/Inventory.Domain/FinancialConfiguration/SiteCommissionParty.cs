using Inventory.Domain.FieldLengths;

namespace Inventory.Domain.FinancialConfiguration;

/// <summary>
/// The one rule about the party a site commission agreement is paid to (issue #1421, the repository
/// owner's request of 15 December 2026: a site paid $0.20 per transaction while JNV Vending is paid
/// $0.10 per transaction for the same machines).
///
/// <para><strong>Blank is the site itself.</strong> Nothing at all, whitespace and every spelling of
/// "Site" normalise to the empty string, so a site can never become two parties by being typed as
/// "Site" once and left blank the next time. A named party is stored trimmed and otherwise exactly as
/// it was entered - the capitalisation a person chose is theirs - and two parties are compared on
/// their trimmed text, case-insensitively, so "JNV Vending" and " jnv vending " are one party.</para>
///
/// <para>Deterministic and free of persistence: the add's overlap check, resolution, the report's
/// per-party breakdown and a test all decide identically.</para>
/// </summary>
public static class SiteCommissionParty
{
    /// <summary>The longest Paid to, under the free-text length rules of issue #1286.</summary>
    public const int MaxPaidToLength = 100;

    /// <summary>The field name a length refusal uses.</summary>
    public const string PaidToLabel = "Paid to";

    /// <summary>What the site itself is called wherever a party is shown.</summary>
    public const string SiteDisplayName = "Site";

    /// <summary>
    /// The value to store: the trimmed text, and the empty string for the site itself - nothing at
    /// all, whitespace, or any spelling of <see cref="SiteDisplayName"/>.
    /// </summary>
    public static string Normalize(string? paidTo)
    {
        var trimmed = paidTo?.Trim() ?? string.Empty;
        return string.Equals(trimmed, SiteDisplayName, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : trimmed;
    }

    /// <summary>Whether this party is the site itself.</summary>
    public static bool IsSite(string? paidTo) => Normalize(paidTo).Length == 0;

    /// <summary>The name to show: the stored party, and "Site" for the site itself.</summary>
    public static string DisplayName(string? paidTo)
    {
        var normalized = Normalize(paidTo);
        return normalized.Length == 0 ? SiteDisplayName : normalized;
    }

    /// <summary>
    /// The comparison key two parties are grouped and matched by: the normalised text in upper case,
    /// so one party typed two ways is one party. The empty string is the site itself.
    /// </summary>
    public static string Key(string? paidTo) => Normalize(paidTo).ToUpperInvariant();

    /// <summary>Whether two Paid to values name the same party.</summary>
    public static bool IsSameParty(string? first, string? second) =>
        string.Equals(Key(first), Key(second), StringComparison.Ordinal);

    /// <summary>
    /// The refusal for a submitted Paid to, or <see langword="null"/> when it fits. Measured after
    /// trimming, as every other free-text limit is (issue #1286).
    /// </summary>
    public static string? Refusal(string? paidTo) =>
        FieldLengthLimit.Refusal(PaidToLabel, paidTo, MaxPaidToLength);
}
