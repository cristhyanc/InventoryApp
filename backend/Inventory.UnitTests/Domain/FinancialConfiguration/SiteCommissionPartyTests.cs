using Inventory.Domain.FinancialConfiguration;
using Xunit;

namespace InventoryApi.Tests.Domain.FinancialConfiguration;

/// <summary>
/// Issue #1421: the party a site commission agreement is paid to. Blank, whitespace and any spelling
/// of "Site" are one party - the site itself - so the site can never become two parties, and two
/// spellings of a named party are one party too.
/// </summary>
public class SiteCommissionPartyTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Site")]
    [InlineData("site")]
    [InlineData(" SITE ")]
    public void Blank_whitespace_and_every_spelling_of_site_are_the_site_itself(string? paidTo)
    {
        Assert.Equal(string.Empty, SiteCommissionParty.Normalize(paidTo));
        Assert.True(SiteCommissionParty.IsSite(paidTo));
        Assert.Equal("Site", SiteCommissionParty.DisplayName(paidTo));
        Assert.True(SiteCommissionParty.IsSameParty(paidTo, null));
    }

    [Theory]
    [InlineData(" JNV Vending ", "JNV Vending")]
    [InlineData("JNV Vending", "JNV Vending")]
    public void A_named_party_is_stored_trimmed_and_otherwise_exactly_as_entered(string paidTo, string expected)
    {
        Assert.Equal(expected, SiteCommissionParty.Normalize(paidTo));
        Assert.False(SiteCommissionParty.IsSite(paidTo));
        Assert.Equal(expected, SiteCommissionParty.DisplayName(paidTo));
    }

    [Theory]
    [InlineData("JNV Vending", " jnv vending ")]
    [InlineData("JNV VENDING", "JNV Vending")]
    public void Two_spellings_of_one_named_party_are_the_same_party(string first, string second)
    {
        Assert.True(SiteCommissionParty.IsSameParty(first, second));
        Assert.Equal(SiteCommissionParty.Key(first), SiteCommissionParty.Key(second));
    }

    [Fact]
    public void The_site_and_a_named_party_are_different_parties()
    {
        Assert.False(SiteCommissionParty.IsSameParty(null, "JNV Vending"));
        Assert.False(SiteCommissionParty.IsSameParty("Site", "JNV Vending"));
        Assert.False(SiteCommissionParty.IsSameParty("JNV Vending", "Rebel Sport"));
    }

    [Fact]
    public void A_paid_to_of_exactly_one_hundred_characters_is_accepted_and_a_longer_one_is_refused()
    {
        Assert.Null(SiteCommissionParty.Refusal(new string('a', 100)));
        Assert.Null(SiteCommissionParty.Refusal($"  {new string('a', 100)}  "));
        Assert.Equal(
            "Paid to must be 100 characters or fewer.",
            SiteCommissionParty.Refusal(new string('a', 101)));
    }
}
