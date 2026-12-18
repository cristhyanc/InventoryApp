using System.Net;
using System.Text;
using System.Text.Json;
using Inventory.Domain.FinancialConfiguration;
using Xunit;

namespace InventoryApi.Tests.Controllers;

/// <summary>
/// <c>POST api/site-commissions/agreements</c> with a Paid to, through the real routing,
/// authentication, capability, validation and persistence pipeline (issue #1421): a site may owe
/// several parties at once, so an overlap is refused only for the same site <em>and the same
/// party</em>. Each test owns its own site, because an add is a write and the host is shared.
/// </summary>
public sealed class SiteCommissionPaidToApiTests
    : IClassFixture<SiteCommissionAgreementEndApiTests.ApiFactory>
{
    private const string Route = "/api/site-commissions/agreements";

    private const string SiteParty = "\"commissionType\":1,\"amountPerTransaction\":0.20";

    private readonly SiteCommissionAgreementEndApiTests.ApiFactory _factory;

    public SiteCommissionPaidToApiTests(SiteCommissionAgreementEndApiTests.ApiFactory factory) =>
        _factory = factory;

    /// <summary>
    /// The owner's own case: the site is paid $0.20 per transaction and JNV Vending $0.10 for the
    /// same dates. Both are stored, and the list returns each one's Paid to.
    /// </summary>
    [Fact]
    public async Task Two_agreements_for_one_site_paid_to_different_parties_are_both_accepted()
    {
        await _factory.SeedAsync();

        var site = await PostAsync(70, "\"paidTo\":null," + SiteParty);
        var jnv = await PostAsync(70, "\"paidTo\":\"JNV Vending\",\"commissionType\":1,\"amountPerTransaction\":0.10");

        Assert.Equal(HttpStatusCode.Created, site.StatusCode);
        Assert.Equal(HttpStatusCode.Created, jnv.StatusCode);
        Assert.Equal(2, await _factory.AgreementCountAsync(70));

        var listed = await _factory.AsOwner().GetAsync($"{Route}?siteId=70");
        using var list = JsonDocument.Parse(await listed.Content.ReadAsStringAsync());
        var parties = list.RootElement.EnumerateArray()
            .Select(agreement => agreement.GetProperty("paidTo").GetString())
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(["", "JNV Vending"], parties);
    }

    [Fact]
    public async Task A_second_agreement_for_the_same_party_still_overlaps_and_names_that_party()
    {
        await _factory.SeedAsync();
        Assert.Equal(
            HttpStatusCode.Created,
            (await PostAsync(71, "\"paidTo\":\"JNV Vending\",\"commissionType\":1,\"amountPerTransaction\":0.10")).StatusCode);

        var second = await PostAsync(71, "\"paidTo\":\" jnv vending \",\"commissionType\":1,\"amountPerTransaction\":0.15");

        // The refusal names the party as this request spelled it, trimmed: the two spellings are one
        // party, and the sentence says nothing about the agreement already stored.
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains(
            "The agreement overlaps an existing agreement for this site paid to jnv vending.",
            await second.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
        Assert.Equal(1, await _factory.AgreementCountAsync(71));
    }

    /// <summary>
    /// Blank, whitespace and every spelling of "Site" are the one site party, so none of them can
    /// become a second agreement for the site over the same dates - and each is stored as blank.
    /// </summary>
    [Theory]
    [InlineData(72, "null")]
    [InlineData(73, "\"   \"")]
    [InlineData(74, "\"Site\"")]
    [InlineData(75, "\" SITE \"")]
    public async Task Every_spelling_of_the_site_party_is_the_same_party(long siteId, string paidTo)
    {
        await _factory.SeedAsync();
        Assert.Equal(
            HttpStatusCode.Created,
            (await PostAsync(siteId, $"\"paidTo\":{paidTo}," + SiteParty)).StatusCode);

        var second = await PostAsync(siteId, "\"paidTo\":\"site\",\"commissionType\":1,\"amountPerTransaction\":0.30");

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(1, await _factory.AgreementCountAsync(siteId));

        var listed = await _factory.AsOwner().GetAsync($"{Route}?siteId={siteId}");
        using var list = JsonDocument.Parse(await listed.Content.ReadAsStringAsync());
        Assert.Equal(string.Empty, Assert.Single(list.RootElement.EnumerateArray()).GetProperty("paidTo").GetString());
    }

    [Fact]
    public async Task A_named_party_is_stored_trimmed_and_otherwise_exactly_as_entered()
    {
        await _factory.SeedAsync();

        var created = await PostAsync(76, "\"paidTo\":\"  JNV Vending  \",\"commissionType\":1,\"amountPerTransaction\":0.10");

        using var body = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        Assert.Equal("JNV Vending", body.RootElement.GetProperty("paidTo").GetString());
        Assert.Equal((int)CommissionType.PerTransaction, body.RootElement.GetProperty("commissionType").GetInt32());
    }

    [Fact]
    public async Task A_paid_to_longer_than_one_hundred_characters_is_refused_and_nothing_is_stored()
    {
        await _factory.SeedAsync();

        var response = await PostAsync(77, $"\"paidTo\":\"{new string('a', 101)}\",\"commissionRate\":0.1");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(
            "Paid to must be 100 characters or fewer.",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
        Assert.Equal(0, await _factory.AgreementCountAsync(77));
    }

    [Fact]
    public async Task A_paid_to_of_exactly_one_hundred_characters_is_accepted()
    {
        await _factory.SeedAsync();

        var response = await PostAsync(78, $"\"paidTo\":\"{new string('a', 100)}\",\"commissionRate\":0.1");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    /// <summary>
    /// Ending one party's agreement leaves the other party's exactly as it was (issue #1421), and the
    /// audit event names the party that stopped.
    /// </summary>
    [Fact]
    public async Task Ending_one_partys_agreement_leaves_the_other_partys_alone()
    {
        await _factory.SeedAsync();
        var jnv = await PostAsync(79, "\"paidTo\":\"JNV Vending\",\"commissionType\":1,\"amountPerTransaction\":0.10");
        var site = await PostAsync(79, SiteParty);
        using var jnvBody = JsonDocument.Parse(await jnv.Content.ReadAsStringAsync());
        using var siteBody = JsonDocument.Parse(await site.Content.ReadAsStringAsync());
        var jnvId = jnvBody.RootElement.GetProperty("id").GetInt32();
        var siteAgreementId = siteBody.RootElement.GetProperty("id").GetInt32();

        var ended = await _factory.AsOwner().PostAsync(
            $"{Route}/{jnvId}/end", Body("""{"endDate":"2027-06-30T00:00:00"}"""));

        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        using var endedBody = JsonDocument.Parse(await ended.Content.ReadAsStringAsync());
        Assert.Equal("JNV Vending", endedBody.RootElement.GetProperty("paidTo").GetString());
        Assert.Equal(new DateTime(2027, 6, 30), await _factory.EndDateOfAsync(jnvId));
        Assert.Null(await _factory.EndDateOfAsync(siteAgreementId));
        Assert.Contains(
            _factory.LogMessages,
            message => message.Contains("Site commission agreement ended", StringComparison.Ordinal) &&
                message.Contains("paid to JNV Vending", StringComparison.Ordinal));
    }

    private Task<HttpResponseMessage> PostAsync(long siteId, string terms) =>
        _factory.AsOwner().PostAsync(Route, Body(
            $$"""{"siteId":{{siteId}},"effectiveFrom":"2027-01-01T00:00:00","frequency":1,{{terms}}}"""));

    private static StringContent Body(string json) => new(json, Encoding.UTF8, "application/json");
}
