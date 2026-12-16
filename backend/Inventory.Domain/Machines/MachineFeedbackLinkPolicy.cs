using System.Security.Cryptography;
using System.Text;

namespace Inventory.Domain.Machines;

/// <summary>
/// The rules of a machine's customer feedback link (issue #1411, first child of #1424): the token,
/// the public label a customer will be shown, and the refusals a link change can meet.
///
/// <para><strong>The token is random and stored twice.</strong> It is 32 bytes from the
/// cryptographic generator, base64url-encoded, so it is unguessable and can sit in a URL without
/// re-encoding. Unlike an invite token it is kept as well as hashed (the repository owner's decision
/// D7 of 14 December 2026): an operator must be able to show the link again to reprint a sticker,
/// and what the token grants - the right to send feedback about one machine - is printed in public
/// on that sticker anyway. Its SHA-256 digest is what anything looks a token <em>up</em> by.</para>
///
/// <para><strong>The public label is the only thing a customer will see.</strong> A machine's own
/// name is what the operator calls it and can be internal ("Level 3 - Bob's corridor"), so it is
/// never shown to a customer. The operator types a label for customers instead, required while
/// the link is on.</para>
/// </summary>
public static class MachineFeedbackLinkPolicy
{
    /// <summary>Bytes of cryptographic randomness in one token (256 bits).</summary>
    public const int TokenEntropyBytes = 32;

    /// <summary>Length of a token's lower-case hex SHA-256 digest.</summary>
    public const int TokenHashLength = 64;

    /// <summary>Length of a base64url token of <see cref="TokenEntropyBytes"/> bytes (no padding).</summary>
    public const int TokenLength = 43;

    /// <summary>The longest public label, after trimming.</summary>
    public const int MaxPublicLabelLength = 80;

    public const string PublicLabelRequiredMessage =
        "Enter the label customers will see for this machine.";

    public static readonly string PublicLabelTooLongMessage =
        $"The label customers will see must be {MaxPublicLabelLength} characters or fewer.";

    public const string InactiveMachineRefusal =
        "This machine is inactive, so its feedback link cannot be turned on. Reactivate the machine first.";

    public const string NoLinkToDisableRefusal =
        "This machine has no feedback link to turn off.";

    public const string NoLinkToRotateRefusal =
        "This machine has no feedback link to replace. Turn one on first.";

    public const string StaleRevisionRefusal =
        "This machine's feedback link was changed by someone else. Reload it and try again.";

    /// <summary>The digest a token is stored and looked up by.</summary>
    public static string HashToken(string token)
    {
        // A blank token is a programming error: only the generator produces one.
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    /// <summary>A new token, from the cryptographic generator.</summary>
    public static string NewToken() =>
        System.Buffers.Text.Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenEntropyBytes));

    /// <summary>The label as stored: trimmed.</summary>
    public static string NormalizePublicLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return label.Trim();
    }

    /// <summary>Why a submitted label cannot be stored, or <c>null</c> when it can.</summary>
    public static string? ValidatePublicLabel(string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return PublicLabelRequiredMessage;
        return label.Trim().Length > MaxPublicLabelLength ? PublicLabelTooLongMessage : null;
    }

    /// <summary>
    /// Whether a link would accept feedback: it is the machine's current link, it is on, and the
    /// machine is in service.
    /// </summary>
    public static bool IsUsable(bool isEnabled, bool isRetired, bool machineIsActive) =>
        isEnabled && !isRetired && machineIsActive;
}
