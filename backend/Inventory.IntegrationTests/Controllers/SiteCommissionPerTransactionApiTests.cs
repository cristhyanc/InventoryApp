using System.Net;
using System.Text;
using System.Text.Json;
using Inventory.Domain.FinancialConfiguration;
using Xunit;

namespace InventoryApi.Tests.Controllers;

/// <summary>
/// <c>POST api/site-commissions/agreements</c> with a per-transaction agreement, through the real
/// routing, authentication, capability, validation and persistence pipeline (issue #1420). Each test
/// owns its own site, because an add is a write and the host is shared; none of these sites is
/// seeded by the fixture.
/// </summary>
public sealed class SiteCommissionPerTransactionApiTests
    : IClassFixture<SiteCommissionAgreementEndApiTests.ApiFactory>
{
    private const string Route = "/api/site-commissions/agreements";

    private readonly SiteCommissionAgreementEndApiTests.ApiFactory _factory;

    public SiteCommissionPerTransactionApiTests(SiteCommissionAgreementEndApiTests.ApiFactory factory) =>
        _factory = factory;

    [Fact]
    public async Task A_per_transaction_agreement_is_created_and_listed_with_its_amount_and_no_rate_or_basis()
    {
        await _factory.SeedAsync();

        var created = await _factory.AsOwner().PostAsync(Route, Body(
            """{"siteId":40,"effectiveFrom":"2027-01-01T00:00:00","frequency":1,"commissionType":1,"amountPerTransaction":0.20}"""));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using (var body = JsonDocument.Parse(await created.Content.ReadAsStringAsync()))
            AssertPerTransaction(body.RootElement, 0.20m);

        var listed = await _factory.AsOwner().GetAsync($"{Route}?siteId=40");
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        using var list = JsonDocument.Parse(await listed.Content.ReadAsStringAsync());
        AssertPerTransaction(Assert.Single(list.RootElement.EnumerateArray()), 0.20m);
    }

    /// <summary>
    /// The body the existing Angular form sends, which names no type: still a percentage agreement,
    /// stored and returned exactly as before, now carrying its type and no amount.
    /// </summary>
    [Fact]
    public async Task A_request_with_no_commission_type_is_a_percentage_agreement()
    {
        await _factory.SeedAsync();

        var created = await _factory.AsOwner().PostAsync(Route, Body(
            """
            {"siteId":41,"effectiveFrom":"2026-01-01T00:00:00","effectiveTo":null,"commissionRate":0.1,
             "frequency":1,"basis":1,"paymentDueDaysAfterPeriodEnd":14}
            """));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var body = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var agreement = body.RootElement;
        Assert.Equal((int)CommissionType.Percentage, agreement.GetProperty("commissionType").GetInt32());
        Assert.Equal(0.1m, agreement.GetProperty("commissionRate").GetDecimal());
        Assert.Equal((int)CommissionBasis.CardSales, agreement.GetProperty("basis").GetInt32());
        Assert.Equal(JsonValueKind.Null, agreement.GetProperty("amountPerTransaction").ValueKind);
        Assert.Equal(14, agreement.GetProperty("paymentDueDaysAfterPeriodEnd").GetInt32());
    }

    public static TheoryData<long, string, string> Refusals => new()
    {
        { 50, """{"commissionType":1,"amountPerTransaction":0}""", "The amount per transaction must be more than $0.00 and no more than $10.00." },
        { 51, """{"commissionType":1,"amountPerTransaction":-0.20}""", "The amount per transaction must be more than $0.00 and no more than $10.00." },
        { 52, """{"commissionType":1,"amountPerTransaction":10.01}""", "The amount per transaction must be more than $0.00 and no more than $10.00." },
        { 53, """{"commissionType":1,"amountPerTransaction":0.205}""", "The amount per transaction can have at most two decimal places." },
        { 54, """{"commissionType":1}""", "A per-transaction commission agreement needs an amount per transaction." },
        { 55, """{"commissionType":1,"amountPerTransaction":0.20,"commissionRate":0.1}""", "A per-transaction commission agreement cannot have a commission rate." },
        { 56, """{"commissionType":1,"amountPerTransaction":0.20,"basis":0}""", "A per-transaction commission agreement cannot have a commission basis." },
        { 57, """{"commissionType":0,"commissionRate":0.1,"amountPerTransaction":0.20}""", "A percentage commission agreement cannot have an amount per transaction." },
        { 58, """{"commissionRate":0.1,"amountPerTransaction":0.20}""", "A percentage commission agreement cannot have an amount per transaction." },
        { 59, """{"commissionType":0}""", "A percentage commission agreement needs a commission rate." },
        { 60, """{"commissionType":7,"commissionRate":0.1}""", "The commission type must be Percentage or PerTransaction." },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task Terms_that_break_the_rule_are_refused_with_its_sentence_and_nothing_is_stored(
        long siteId, string terms, string sentence)
    {
        await _factory.SeedAsync();
        var json = terms.Replace("{", $$"""{"siteId":{{siteId}},"effectiveFrom":"2027-01-01T00:00:00","frequency":1,""", StringComparison.Ordinal);

        var response = await _factory.AsOwner().PostAsync(Route, Body(json));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(sentence, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(0, await AgreementCountAsync(siteId));
    }

    [Fact]
    public async Task A_per_transaction_agreement_can_be_ended()
    {
        await _factory.SeedAsync();
        var created = await _factory.AsOwner().PostAsync(Route, Body(
            """{"siteId":42,"effectiveFrom":"2027-01-01T00:00:00","frequency":1,"commissionType":1,"amountPerTransaction":0.10}"""));
        using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var id = createdBody.RootElement.GetProperty("id").GetInt32();

        var ended = await _factory.AsOwner().PostAsync(
            $"{Route}/{id}/end", Body("""{"endDate":"2027-06-30T00:00:00"}"""));

        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        using var body = JsonDocument.Parse(await ended.Content.ReadAsStringAsync());
        AssertPerTransaction(body.RootElement, 0.10m);
        Assert.Equal(new DateTime(2027, 6, 30), body.RootElement.GetProperty("effectiveTo").GetDateTime());
    }

    private static void AssertPerTransaction(JsonElement agreement, decimal amount)
    {
        Assert.Equal((int)CommissionType.PerTransaction, agreement.GetProperty("commissionType").GetInt32());
        Assert.Equal(amount, agreement.GetProperty("amountPerTransaction").GetDecimal());
        Assert.Equal(JsonValueKind.Null, agreement.GetProperty("commissionRate").ValueKind);
        Assert.Equal(JsonValueKind.Null, agreement.GetProperty("basis").ValueKind);
    }

    private Task<int> AgreementCountAsync(long siteId) => _factory.AgreementCountAsync(siteId);

    private static StringContent Body(string json) => new(json, Encoding.UTF8, "application/json");
}
