using Inventory.Domain.Machines;
using Xunit;

namespace InventoryApi.Tests.Domain.Machines;

/// <summary>The token and public-label rules of a machine's feedback link (issue #1411).</summary>
public class MachineFeedbackLinkPolicyTests
{
    [Fact]
    public void A_new_token_is_url_safe_256_bits_and_never_repeats()
    {
        var tokens = Enumerable.Range(0, 200).Select(_ => MachineFeedbackLinkPolicy.NewToken()).ToList();

        Assert.All(tokens, token =>
        {
            Assert.Equal(MachineFeedbackLinkPolicy.TokenLength, token.Length);
            Assert.Matches("^[A-Za-z0-9_-]+$", token);
        });
        Assert.Equal(tokens.Count, tokens.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void The_hash_is_the_lower_case_hex_sha256_of_the_token()
    {
        // SHA-256("abc"), the FIPS 180-2 test vector.
        Assert.Equal(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            MachineFeedbackLinkPolicy.HashToken("abc"));
        Assert.Equal(MachineFeedbackLinkPolicy.TokenHashLength, MachineFeedbackLinkPolicy.HashToken("x").Length);
        Assert.Throws<ArgumentException>(() => MachineFeedbackLinkPolicy.HashToken(" "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_public_label_is_refused(string? label) =>
        Assert.Equal(MachineFeedbackLinkPolicy.PublicLabelRequiredMessage, MachineFeedbackLinkPolicy.ValidatePublicLabel(label));

    [Fact]
    public void The_public_label_is_judged_after_trimming_and_capped_at_80_characters()
    {
        Assert.Null(MachineFeedbackLinkPolicy.ValidatePublicLabel("  " + new string('a', 80) + "  "));
        Assert.Equal(
            MachineFeedbackLinkPolicy.PublicLabelTooLongMessage,
            MachineFeedbackLinkPolicy.ValidatePublicLabel(new string('a', 81)));
        Assert.Equal("Gym foyer", MachineFeedbackLinkPolicy.NormalizePublicLabel("  Gym foyer "));
    }

    [Theory]
    [InlineData(true, false, true, true)]
    [InlineData(false, false, true, false)]
    [InlineData(true, true, true, false)]
    [InlineData(true, false, false, false)]
    public void A_link_is_usable_only_when_on_current_and_the_machine_is_active(
        bool isEnabled, bool isRetired, bool machineIsActive, bool expected) =>
        Assert.Equal(expected, MachineFeedbackLinkPolicy.IsUsable(isEnabled, isRetired, machineIsActive));
}
