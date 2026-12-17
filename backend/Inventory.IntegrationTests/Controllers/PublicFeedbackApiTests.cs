using System.Net;
using System.Text;
using System.Text.Json;
using Inventory.Application.Feedback.Public;
using Inventory.Application.Time;
using Inventory.Domain.Feedback;
using Inventory.Domain.Machines;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Feedback;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace InventoryApi.Tests.Controllers;

/// <summary>
/// The two anonymous customer feedback routes of issue #1425, over real HTTP through the whole
/// pipeline: the forwarded-headers middleware, CORS, authentication (none presented),
/// <c>BusinessScopeMiddleware</c> leaving the scope denied, the controller, the use case, the
/// in-memory throttle, the store's one reviewed read and write lease, <c>BusinessOwnershipEnforcer</c>
/// and relational SQLite with the real migration history.
///
/// <para>Every refusal is asserted twice where it could write: by the HTTP answer and by the stored
/// feedback rows. The peer address each request arrives from is set by a test-only startup filter
/// placed in front of the application's own pipeline, which is how the forwarded-header rules are
/// exercised with a trusted proxy (<see cref="ApiFactory.TrustedProxy"/>) and an untrusted one.</para>
/// </summary>
public class PublicFeedbackApiTests : IClassFixture<PublicFeedbackApiTests.ApiFactory>, IAsyncLifetime
{
    private const string LookupRoute = "/api/public/feedback/lookup";
    private const string SubmitRoute = "/api/public/feedback/submissions";

    private readonly ApiFactory _factory;

    public PublicFeedbackApiTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync() => _factory.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    #region Lookup

    [Fact]
    public async Task A_lookup_of_a_usable_link_answers_its_public_label_and_nothing_else()
    {
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Gym foyer machine");

        var response = await _factory.Anonymous().PostAsync(LookupRoute, Body(new { token }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        var property = Assert.Single(document.RootElement.EnumerateObject());
        Assert.Equal(("publicLabel", "Gym foyer machine"), (property.Name, property.Value.GetString()));
        Assert.DoesNotContain(SuperAdminBusinessesApiFactory.TradingBusinessName, json, StringComparison.Ordinal);
    }

    /// <summary>
    /// Unknown, disabled, retired, inactive-machine and not-Active-business tokens, a blank one and a
    /// missing one: every unavailable case is the same <c>404</c> with byte-identical bodies, on both
    /// routes, and no submission writes a row.
    /// </summary>
    [Fact]
    public async Task Every_unavailable_link_answers_the_same_404_on_both_routes_and_stores_nothing()
    {
        var (_, disabled) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Off", isEnabled: false);
        var (_, retired) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Rotated", retired: true);
        var (_, inactiveMachine) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Inactive", machineActive: false);
        var deactivatedBusiness = await _factory.SeedBusinessAsync("Closed Vending", BusinessStatus.Deactivated);
        var (_, deactivated) = await _factory.SeedLinkAsync(deactivatedBusiness, "Closed");
        var (_, pending) = await _factory.SeedLinkAsync(_factory.PendingBusinessId, "Pending");
        string?[] tokens = [MachineFeedbackLinkPolicy.NewToken(), disabled, retired, inactiveMachine, deactivated, pending, "", null, new string('a', 500)];
        var client = _factory.Anonymous();

        var bodies = new List<string>();
        foreach (var token in tokens)
        {
            var lookup = await client.PostAsync(LookupRoute, Body(new { token }));
            Assert.Equal(HttpStatusCode.NotFound, lookup.StatusCode);
            bodies.Add(await lookup.Content.ReadAsStringAsync());

            var submit = await client.PostAsync(SubmitRoute, Body(Submission(token)));
            Assert.Equal(HttpStatusCode.NotFound, submit.StatusCode);
            bodies.Add(await submit.Content.ReadAsStringAsync());
        }

        Assert.Single(bodies.Distinct(StringComparer.Ordinal));
        Assert.Contains("not available", bodies[0], StringComparison.Ordinal);
        Assert.Empty(await _factory.FeedbackAsync());
    }

    [Fact]
    public async Task The_token_is_never_accepted_in_the_query_or_the_path()
    {
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        var client = _factory.Anonymous();

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"{LookupRoute}?token={token}", Body(new { }))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{LookupRoute}/{token}")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.GetAsync(LookupRoute)).StatusCode);
    }

    #endregion

    #region Submission

    [Fact]
    public async Task A_submission_stores_one_new_row_owned_by_the_links_business_and_machine()
    {
        var (link, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        var requestId = Guid.NewGuid();

        var response = await _factory.Anonymous().PostAsync(SubmitRoute, Body(new
        {
            token,
            clientRequestId = requestId,
            category = "ProductSuggestion",
            message = "  Please stock <b>salted</b> peanuts  ",
            rating = 4,
            selectionCode = " B12 ",
            replyEmail = " someone@example.com ",
            productName = " Salted peanuts ",
        }));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("{\"status\":\"received\"}", await response.Content.ReadAsStringAsync());
        var row = Assert.Single(await _factory.FeedbackAsync());
        Assert.Equal(
            (_factory.TradingBusinessId, link.MachineId, link.Id, requestId, CustomerFeedbackCategory.ProductSuggestion,
                "Please stock <b>salted</b> peanuts", (int?)4, "B12", "someone@example.com", "Salted peanuts",
                CustomerFeedbackStatus.New, (DateTime?)null),
            (row.BusinessId, row.MachineId, row.LinkId, row.ClientRequestId, row.Category,
                row.Message, row.Rating, row.SelectionCode, row.ReplyEmail, row.ProductName,
                row.Status, row.ResolvedAtUtc));
        Assert.Equal(DateTimeKind.Utc, row.ReceivedAtUtc.Kind);
    }

    /// <summary>
    /// A token of business A writes only into A, and a token of B only into B, whatever else the
    /// request says: a body naming a business or a machine is refused outright, because unknown
    /// fields are refused, and the stored ids come from the link row.
    /// </summary>
    [Fact]
    public async Task A_token_writes_only_into_its_own_business_and_the_request_cannot_name_another()
    {
        var (linkA, tokenA) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "A lobby");
        var (linkB, tokenB) = await _factory.SeedLinkAsync(_factory.OtherBusinessId, "B lobby");
        var client = _factory.Anonymous();

        var smuggled = await client.PostAsync(SubmitRoute, Body(new
        {
            token = tokenA,
            clientRequestId = Guid.NewGuid(),
            category = "General",
            message = "Hello",
            businessId = _factory.OtherBusinessId,
            machineId = linkB.MachineId,
        }));
        Assert.Equal(HttpStatusCode.BadRequest, smuggled.StatusCode);
        Assert.Empty(await _factory.FeedbackAsync());

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync(SubmitRoute, Body(Submission(tokenA)))).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync(SubmitRoute, Body(Submission(tokenB)))).StatusCode);

        var rows = await _factory.FeedbackAsync();
        Assert.Equal(
            [(_factory.TradingBusinessId, linkA.MachineId, linkA.Id), (_factory.OtherBusinessId, linkB.MachineId, linkB.Id)],
            rows.Select(row => (row.BusinessId, row.MachineId, row.LinkId)));
    }

    public static TheoryData<string, string> InvalidSubmissions => new()
    {
        { "unknown category", """{"category":"Complaint","message":"Hi"}""" },
        { "numeric category", """{"category":"5","message":"Hi"}""" },
        { "lower-case category", """{"category":"general","message":"Hi"}""" },
        { "missing category", """{"message":"Hi"}""" },
        { "missing message", """{"category":"General"}""" },
        { "blank message", """{"category":"General","message":"   "}""" },
        { "message too long", $$"""{"category":"General","message":"{{new string('x', 1001)}}"}""" },
        { "rating zero", """{"category":"General","message":"Hi","rating":0}""" },
        { "rating six", """{"category":"General","message":"Hi","rating":6}""" },
        { "rating not whole", """{"category":"General","message":"Hi","rating":4.5}""" },
        { "selection code too long", $$"""{"category":"General","message":"Hi","selectionCode":"{{new string('9', 21)}}"}""" },
        { "invalid email", """{"category":"General","message":"Hi","replyEmail":"not an email"}""" },
        { "email with a display name", """{"category":"General","message":"Hi","replyEmail":"Sam <sam@example.com>"}""" },
        { "email too long", $$"""{"category":"General","message":"Hi","replyEmail":"{{new string('a', 245)}}@example.com"}""" },
        { "suggestion without product", """{"category":"ProductSuggestion","message":"Hi"}""" },
        { "suggestion product too long", $$"""{"category":"ProductSuggestion","message":"Hi","productName":"{{new string('p', 121)}}"}""" },
        { "product on another category", """{"category":"Restock","message":"Hi","productName":"Chips"}""" },
        { "card number field", """{"category":"PaymentIssue","message":"Hi","cardNumber":"4111111111111111"}""" },
        { "unknown field", """{"category":"General","message":"Hi","extra":true}""" },
    };

    [Theory]
    [MemberData(nameof(InvalidSubmissions))]
    public async Task An_invalid_submission_is_400_and_stores_nothing(string reason, string fields)
    {
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        var json = fields.Insert(1, $"\"token\":\"{token}\",\"clientRequestId\":\"{Guid.NewGuid()}\",");

        var response = await _factory.Anonymous().PostAsync(SubmitRoute, new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.True(HttpStatusCode.BadRequest == response.StatusCode, reason);
        Assert.Empty(await _factory.FeedbackAsync());
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"00000000-0000-0000-0000-000000000000\"")]
    public async Task A_submission_without_a_request_id_is_400(string requestId)
    {
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        var json = $$"""{"token":"{{token}}","clientRequestId":{{requestId}},"category":"General","message":"Hi"}""";

        var response = await _factory.Anonymous().PostAsync(SubmitRoute, new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await _factory.FeedbackAsync());
    }

    [Fact]
    public async Task The_optional_fields_may_be_left_out_or_blank()
    {
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");

        var response = await _factory.Anonymous().PostAsync(SubmitRoute, Body(new
        {
            token,
            clientRequestId = Guid.NewGuid(),
            category = "MachineFault",
            message = "Coil 3 is stuck",
            selectionCode = "  ",
            replyEmail = "",
            productName = "",
        }));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var row = Assert.Single(await _factory.FeedbackAsync());
        Assert.Equal(((int?)null, (string?)null, (string?)null, (string?)null), (row.Rating, row.SelectionCode, row.ReplyEmail, row.ProductName));
    }

    [Fact]
    public async Task A_retried_request_id_answers_the_original_202_without_a_second_row()
    {
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        var (_, otherToken) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Hall");
        var requestId = Guid.NewGuid();
        var client = _factory.Anonymous();

        var first = await client.PostAsync(SubmitRoute, Body(Submission(token, requestId)));
        var retry = await client.PostAsync(SubmitRoute, Body(Submission(token, requestId)));

        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.Accepted), (first.StatusCode, retry.StatusCode));
        Assert.Equal(await first.Content.ReadAsStringAsync(), await retry.Content.ReadAsStringAsync());
        Assert.Single(await _factory.FeedbackAsync());

        // The same id on another link is another submission.
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync(SubmitRoute, Body(Submission(otherToken, requestId)))).StatusCode);
        Assert.Equal(2, (await _factory.FeedbackAsync()).Count);
    }

    [Fact]
    public async Task A_filled_honeypot_gets_the_normal_202_and_stores_nothing()
    {
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        var client = _factory.Anonymous();
        var normal = await client.PostAsync(SubmitRoute, Body(Submission(token)));
        await _factory.DeleteFeedbackAsync();

        var trapped = await client.PostAsync(SubmitRoute, Body(new
        {
            token,
            clientRequestId = Guid.NewGuid(),
            category = "General",
            message = "Buy cheap watches",
            website = "https://spam.example.com",
        }));

        Assert.Equal(HttpStatusCode.Accepted, trapped.StatusCode);
        Assert.Equal(await normal.Content.ReadAsStringAsync(), await trapped.Content.ReadAsStringAsync());
        Assert.Empty(await _factory.FeedbackAsync());
    }

    /// <summary>
    /// A signed-in member who opens a sticker's link is a member of the public there too: the route
    /// resolves no business for them, so the write lease is still taken on a denied scope and the row
    /// still belongs to the link's business, not the member's.
    /// </summary>
    [Fact]
    public async Task A_signed_in_member_of_another_business_submits_into_the_links_business()
    {
        var (link, token) = await _factory.SeedLinkAsync(_factory.OtherBusinessId, "B lobby");
        var member = _factory.Authenticated(SuperAdminBusinessesApiFactory.TradingOwnerObjectId);

        Assert.Equal(HttpStatusCode.OK, (await member.PostAsync(LookupRoute, Body(new { token }))).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await member.PostAsync(SubmitRoute, Body(Submission(token)))).StatusCode);

        var row = Assert.Single(await _factory.FeedbackAsync());
        Assert.Equal((_factory.OtherBusinessId, link.Id), (row.BusinessId, row.LinkId));
    }

    #endregion

    #region Throttling and the client address

    [Fact]
    public async Task The_eleventh_submission_on_one_link_within_an_hour_is_429_with_retry_after()
    {
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");

        for (var i = 0; i < CustomerFeedbackPolicy.SubmissionsPerTokenPerHour; i++)
        {
            // A different client each time, so only the per-link limit can be reached.
            var accepted = await _factory.Anonymous($"203.0.113.{i + 1}").PostAsync(SubmitRoute, Body(Submission(token)));
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        var refused = await _factory.Anonymous("203.0.113.200").PostAsync(SubmitRoute, Body(Submission(token)));

        AssertThrottled(refused);
        Assert.Equal(CustomerFeedbackPolicy.SubmissionsPerTokenPerHour, (await _factory.FeedbackAsync()).Count);
    }

    [Fact]
    public async Task The_thirty_first_submission_from_one_client_within_an_hour_is_429()
    {
        var tokens = new List<string>();
        for (var i = 0; i < 4; i++)
            tokens.Add((await _factory.SeedLinkAsync(_factory.TradingBusinessId, $"Machine {i}")).Token);
        var client = _factory.Anonymous("198.51.100.7");

        for (var i = 0; i < CustomerFeedbackPolicy.SubmissionsPerClientPerHour; i++)
            Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync(SubmitRoute, Body(Submission(tokens[i % 4])))).StatusCode);

        AssertThrottled(await client.PostAsync(SubmitRoute, Body(Submission(tokens[3]))));

        // Another client is not held back by the first one's limit.
        Assert.Equal(
            HttpStatusCode.Accepted,
            (await _factory.Anonymous("198.51.100.8").PostAsync(SubmitRoute, Body(Submission(tokens[3])))).StatusCode);
    }

    /// <summary>
    /// The limits count new rows, not requests: the same request id sent well past the per-link limit
    /// is the original 202 every time, writes one row, spends one slot and reaches the store once, so
    /// the link still has room for exactly the rest of its new submissions.
    /// </summary>
    [Fact]
    public async Task Repeating_one_request_id_past_the_per_link_limit_is_202_one_row_and_one_slot()
    {
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        var client = _factory.Anonymous();
        var body = Submission(token, Guid.NewGuid());

        for (var i = 0; i < CustomerFeedbackPolicy.SubmissionsPerTokenPerHour + 2; i++)
            await AssertReceivedAsync(await client.PostAsync(SubmitRoute, Body(body)));

        Assert.Single(await _factory.FeedbackAsync());
        Assert.Equal(1, _factory.StoreCalls);

        for (var i = 1; i < CustomerFeedbackPolicy.SubmissionsPerTokenPerHour; i++)
            await AssertReceivedAsync(await client.PostAsync(SubmitRoute, Body(Submission(token))));

        AssertThrottled(await client.PostAsync(SubmitRoute, Body(Submission(token))));
        Assert.Equal(CustomerFeedbackPolicy.SubmissionsPerTokenPerHour, (await _factory.FeedbackAsync()).Count);
    }

    /// <summary>
    /// Once a link's limit is spent, a flood of valid bodies with fresh request ids - what anyone
    /// holding the printed token can send - is 429 every time and never reaches the store, which is
    /// the only part of the route that takes the database write lock. Database work is bounded by the
    /// limits, not by how many requests arrive; a genuine retry is still the original 202.
    /// </summary>
    [Fact]
    public async Task Fresh_request_ids_after_the_limit_is_spent_cause_no_database_work()
    {
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        var original = Submission(token, Guid.NewGuid());
        await AssertReceivedAsync(await _factory.Anonymous("203.0.113.1").PostAsync(SubmitRoute, Body(original)));
        for (var i = 1; i < CustomerFeedbackPolicy.SubmissionsPerTokenPerHour; i++)
            await AssertReceivedAsync(await _factory.Anonymous($"203.0.113.{i + 1}").PostAsync(SubmitRoute, Body(Submission(token))));
        var callsWhenSpent = _factory.StoreCalls;
        Assert.Equal(CustomerFeedbackPolicy.SubmissionsPerTokenPerHour, callsWhenSpent);

        for (var i = 0; i < 60; i++)
            AssertThrottled(await _factory.Anonymous($"198.51.100.{i + 1}").PostAsync(SubmitRoute, Body(Submission(token))));
        await AssertReceivedAsync(await _factory.Anonymous("198.51.100.200").PostAsync(SubmitRoute, Body(original)));

        Assert.Equal(callsWhenSpent, _factory.StoreCalls);
        Assert.Equal(CustomerFeedbackPolicy.SubmissionsPerTokenPerHour, (await _factory.FeedbackAsync()).Count);
    }

    /// <summary>
    /// After a restart the memory of accepted submissions is empty. With a free slot a retry of a
    /// pre-restart submission is still the original 202: it reaches the store once, is recognised by
    /// the unique index, gives its slot back and is answered from memory after that. While the limits
    /// are spent it is 429 - the documented gap of keeping the database out of refused attempts.
    /// </summary>
    [Fact]
    public async Task After_a_restart_a_retry_needs_a_free_slot_once_and_is_remembered_again()
    {
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        var original = Submission(token, Guid.NewGuid());
        await AssertReceivedAsync(await _factory.Anonymous("203.0.113.1").PostAsync(SubmitRoute, Body(original)));

        _factory.ForgetAcceptedSubmissions();
        await AssertReceivedAsync(await _factory.Anonymous("203.0.113.2").PostAsync(SubmitRoute, Body(original)));
        await AssertReceivedAsync(await _factory.Anonymous("203.0.113.3").PostAsync(SubmitRoute, Body(original)));
        Assert.Equal(2, _factory.StoreCalls);
        Assert.Single(await _factory.FeedbackAsync());

        // The recognised retry gave its slot back: the link still takes nine more new submissions.
        for (var i = 1; i < CustomerFeedbackPolicy.SubmissionsPerTokenPerHour; i++)
            await AssertReceivedAsync(await _factory.Anonymous($"203.0.113.{i + 10}").PostAsync(SubmitRoute, Body(Submission(token))));

        _factory.ForgetAcceptedSubmissions();
        var callsWhenSpent = _factory.StoreCalls;
        AssertThrottled(await _factory.Anonymous("203.0.113.100").PostAsync(SubmitRoute, Body(original)));
        Assert.Equal(callsWhenSpent, _factory.StoreCalls);
        Assert.Equal(CustomerFeedbackPolicy.SubmissionsPerTokenPerHour, (await _factory.FeedbackAsync()).Count);
    }

    [Fact]
    public async Task A_retry_after_the_per_link_limit_is_spent_is_still_the_original_202()
    {
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        var original = Submission(token, Guid.NewGuid());
        await AssertReceivedAsync(await _factory.Anonymous("203.0.113.1").PostAsync(SubmitRoute, Body(original)));
        for (var i = 1; i < CustomerFeedbackPolicy.SubmissionsPerTokenPerHour; i++)
            await AssertReceivedAsync(await _factory.Anonymous($"203.0.113.{i + 1}").PostAsync(SubmitRoute, Body(Submission(token))));

        AssertThrottled(await _factory.Anonymous("203.0.113.100").PostAsync(SubmitRoute, Body(Submission(token))));
        await AssertReceivedAsync(await _factory.Anonymous("203.0.113.101").PostAsync(SubmitRoute, Body(original)));
        AssertThrottled(await _factory.Anonymous("203.0.113.102").PostAsync(SubmitRoute, Body(Submission(token))));

        Assert.Equal(CustomerFeedbackPolicy.SubmissionsPerTokenPerHour, (await _factory.FeedbackAsync()).Count);
    }

    /// <summary>
    /// With the per-client limit spent, the client's retry is the original 202, while a new request
    /// id - including the same id sent to a different link, which is not a retry of anything there -
    /// and an unavailable token are still 429, so a throttled caller learns nothing about links.
    /// </summary>
    [Fact]
    public async Task A_retry_after_the_per_client_limit_is_spent_is_202_and_only_a_true_retry_is()
    {
        var tokens = new List<string>();
        for (var i = 0; i < 4; i++)
            tokens.Add((await _factory.SeedLinkAsync(_factory.TradingBusinessId, $"Machine {i}")).Token);
        var (otherLink, otherToken) = await _factory.SeedLinkAsync(_factory.OtherBusinessId, "B lobby");
        var client = _factory.Anonymous("198.51.100.7");
        var requestId = Guid.NewGuid();
        var original = Submission(tokens[0], requestId);

        await AssertReceivedAsync(await client.PostAsync(SubmitRoute, Body(original)));
        for (var i = 1; i < CustomerFeedbackPolicy.SubmissionsPerClientPerHour; i++)
            await AssertReceivedAsync(await client.PostAsync(SubmitRoute, Body(Submission(tokens[i % 4]))));

        AssertThrottled(await client.PostAsync(SubmitRoute, Body(Submission(tokens[1]))));
        await AssertReceivedAsync(await client.PostAsync(SubmitRoute, Body(original)));
        AssertThrottled(await client.PostAsync(SubmitRoute, Body(Submission(tokens[1], requestId))));
        AssertThrottled(await client.PostAsync(SubmitRoute, Body(Submission(otherToken, requestId))));
        AssertThrottled(await client.PostAsync(SubmitRoute, Body(Submission(MachineFeedbackLinkPolicy.NewToken()))));

        var rows = await _factory.FeedbackAsync();
        Assert.Equal(CustomerFeedbackPolicy.SubmissionsPerClientPerHour, rows.Count);
        Assert.Single(rows, row => row.ClientRequestId == requestId);
        Assert.DoesNotContain(rows, row => row.LinkId == otherLink.Id || row.BusinessId == _factory.OtherBusinessId);
    }

    [Fact]
    public async Task A_retry_after_the_instance_ceiling_is_spent_is_still_the_original_202()
    {
        _factory.UseInstanceCeiling(3);
        var (_, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        var (_, otherToken) = await _factory.SeedLinkAsync(_factory.OtherBusinessId, "B lobby");
        var original = Submission(token, Guid.NewGuid());

        await AssertReceivedAsync(await _factory.Anonymous("203.0.113.1").PostAsync(SubmitRoute, Body(original)));
        await AssertReceivedAsync(await _factory.Anonymous("203.0.113.2").PostAsync(SubmitRoute, Body(Submission(token))));
        await AssertReceivedAsync(await _factory.Anonymous("203.0.113.3").PostAsync(SubmitRoute, Body(Submission(otherToken))));

        AssertThrottled(await _factory.Anonymous("203.0.113.4").PostAsync(SubmitRoute, Body(Submission(otherToken))));
        await AssertReceivedAsync(await _factory.Anonymous("203.0.113.5").PostAsync(SubmitRoute, Body(original)));
        AssertThrottled(await _factory.Anonymous("203.0.113.6").PostAsync(SubmitRoute, Body(Submission(token))));

        Assert.Equal(3, (await _factory.FeedbackAsync()).Count);
    }

    /// <summary>
    /// A caller connecting directly (not through the trusted proxy) cannot pick its throttle key by
    /// sending its own <c>X-Forwarded-For</c>: the header is ignored and every attempt counts against
    /// the address the connection really came from.
    /// </summary>
    [Fact]
    public async Task A_spoofed_forwarded_for_from_an_untrusted_peer_does_not_change_the_throttle_key()
    {
        var tokens = new List<string>();
        for (var i = 0; i < 4; i++)
            tokens.Add((await _factory.SeedLinkAsync(_factory.TradingBusinessId, $"Machine {i}")).Token);

        for (var i = 0; i < CustomerFeedbackPolicy.SubmissionsPerClientPerHour; i++)
        {
            var client = _factory.Anonymous("192.0.2.50", forwardedFor: $"203.0.113.{i + 1}");
            Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync(SubmitRoute, Body(Submission(tokens[i % 4])))).StatusCode);
        }

        AssertThrottled(await _factory.Anonymous("192.0.2.50", forwardedFor: "203.0.113.250")
            .PostAsync(SubmitRoute, Body(Submission(tokens[3]))));
    }

    /// <summary>
    /// Through the trusted proxy, the client address is the rightmost <c>X-Forwarded-For</c> entry -
    /// the one the proxy appended - so a value the customer put in front of it is never the key, and
    /// two real customers behind the same proxy are counted separately.
    /// </summary>
    [Fact]
    public async Task Through_the_trusted_proxy_the_key_is_the_entry_the_proxy_appended()
    {
        var tokens = new List<string>();
        for (var i = 0; i < 4; i++)
            tokens.Add((await _factory.SeedLinkAsync(_factory.TradingBusinessId, $"Machine {i}")).Token);

        for (var i = 0; i < CustomerFeedbackPolicy.SubmissionsPerClientPerHour; i++)
        {
            var client = _factory.Anonymous(ApiFactory.TrustedProxy, forwardedFor: $"10.9.9.{i + 1}, 203.0.113.77");
            Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync(SubmitRoute, Body(Submission(tokens[i % 4])))).StatusCode);
        }

        AssertThrottled(await _factory.Anonymous(ApiFactory.TrustedProxy, forwardedFor: "10.9.9.250, 203.0.113.77")
            .PostAsync(SubmitRoute, Body(Submission(tokens[3]))));
        Assert.Equal(
            HttpStatusCode.Accepted,
            (await _factory.Anonymous(ApiFactory.TrustedProxy, forwardedFor: "203.0.113.78")
                .PostAsync(SubmitRoute, Body(Submission(tokens[3])))).StatusCode);
    }

    #endregion

    #region Logging and deletion

    /// <summary>
    /// Everything the host logged across a lookup, a stored submission, a retry, a honeypot hit, an
    /// invalid submission and an unavailable token carries none of the token, the message, the
    /// product name, the selection code or the email - and the stored submission's audit event names
    /// the link, the business, the category and the outcome.
    /// </summary>
    [Fact]
    public async Task Logs_carry_no_token_message_product_selection_code_or_email()
    {
        var (link, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        var client = _factory.Anonymous();
        var requestId = Guid.NewGuid();
        var secretBody = new
        {
            token,
            clientRequestId = requestId,
            category = "ProductSuggestion",
            message = "SECRET-MESSAGE-TEXT",
            rating = 5,
            selectionCode = "SEL-77Q",
            replyEmail = "secret.person@example.com",
            productName = "SECRET-PRODUCT",
        };
        _factory.ClearLog();

        await client.PostAsync(LookupRoute, Body(new { token }));
        await client.PostAsync(SubmitRoute, Body(secretBody));
        await client.PostAsync(SubmitRoute, Body(secretBody));
        await client.PostAsync(SubmitRoute, Body(new { token, clientRequestId = Guid.NewGuid(), category = "General", message = "SECRET-MESSAGE-TEXT", website = "x" }));
        await client.PostAsync(SubmitRoute, Body(new { token, clientRequestId = Guid.NewGuid(), category = "General", message = "SECRET-MESSAGE-TEXT", replyEmail = "secret.person@" }));
        await client.PostAsync(SubmitRoute, Body(Submission(MachineFeedbackLinkPolicy.NewToken())));

        var log = string.Join(Environment.NewLine, _factory.LoggedEntries());
        foreach (var secret in new[] { token, "SECRET-MESSAGE-TEXT", "SECRET-PRODUCT", "SEL-77Q", "secret.person@", ApiFactory.DefaultPeer })
            Assert.DoesNotContain(secret, log, StringComparison.Ordinal);

        Assert.Contains(
            $"Outcome Stored; link {link.Id}; business {_factory.TradingBusinessId}; category ProductSuggestion",
            log,
            StringComparison.Ordinal);
        Assert.Contains("Outcome Replayed;", log, StringComparison.Ordinal);
        Assert.Contains("Outcome Honeypot;", log, StringComparison.Ordinal);
        Assert.Contains("Outcome Invalid;", log, StringComparison.Ordinal);
        Assert.Contains("Outcome Unavailable;", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_machine_that_received_feedback_cannot_be_deleted_and_is_left_as_it_was()
    {
        var (link, token) = await _factory.SeedLinkAsync(_factory.TradingBusinessId, "Lobby");
        Assert.Equal(HttpStatusCode.Accepted, (await _factory.Anonymous().PostAsync(SubmitRoute, Body(Submission(token)))).StatusCode);
        var owner = _factory.Authenticated(SuperAdminBusinessesApiFactory.TradingOwnerObjectId);

        var response = await owner.DeleteAsync($"/api/local-machines/{link.MachineId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("1 customer feedback item", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        await using var db = _factory.Database();
        Assert.True(await db.Machines.AnyAsync(machine => machine.Id == link.MachineId));
        Assert.Single(await db.MachineFeedbackLinks.Where(row => row.MachineId == link.MachineId).ToListAsync());
    }

    #endregion

    private static async Task AssertReceivedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("{\"status\":\"received\"}", await response.Content.ReadAsStringAsync());
    }

    private static void AssertThrottled(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Retry-After", out var values));
        var seconds = int.Parse(Assert.Single(values), System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(seconds, 1, 3600);
    }

    private static object Submission(string? token, Guid? requestId = null) => new
    {
        token,
        clientRequestId = requestId ?? Guid.NewGuid(),
        category = "General",
        message = "Machine looks great",
    };

    private static StringContent Body(object value) =>
        new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

    /// <summary>
    /// The shared host, with one trusted proxy configured, a test-only startup filter that sets the
    /// connection's peer address from a header before the application's pipeline runs, and a fresh
    /// throttle for every test.
    /// </summary>
    public sealed class ApiFactory : SuperAdminBusinessesApiFactory
    {
        public const string TrustedProxy = "10.0.0.1";
        public const string DefaultPeer = "192.0.2.1";
        private const string PeerHeader = "X-Test-Peer-Address";

        private static readonly DateTime SeededAt = new(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc);

        private readonly ResettableThrottle _throttle = new();

        private readonly ResettableReplayMemory _replays = new();
        private int _storeCalls;

        public int OtherBusinessId { get; private set; }

        /// <summary>
        /// How many times this test's requests reached the feedback store - the only part of the
        /// submission route that opens a database transaction and takes the SQLite write lock.
        /// </summary>
        public int StoreCalls => Volatile.Read(ref _storeCalls);

        /// <summary>What an API restart does to the memory of accepted submissions.</summary>
        public void ForgetAcceptedSubmissions() => _replays.Reset();

        /// <summary>Replaces this test's throttle with one whose instance-wide ceiling is <paramref name="perInstance"/>.</summary>
        public void UseInstanceCeiling(int perInstance) => _throttle.Reset(perInstance);

        public HttpClient Anonymous(string peer = DefaultPeer, string? forwardedFor = null)
        {
            var client = CreateClient();
            client.DefaultRequestHeaders.Add(PeerHeader, peer);
            if (forwardedFor is not null)
                client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
            return client;
        }

        public new HttpClient Authenticated(string objectId)
        {
            var client = base.Authenticated(objectId);
            client.DefaultRequestHeaders.Add(PeerHeader, DefaultPeer);
            return client;
        }

        public async Task<(MachineFeedbackLink Link, string Token)> SeedLinkAsync(
            int businessId, string label, bool isEnabled = true, bool retired = false, bool machineActive = true)
        {
            await using var db = Database();
            var machine = new LocalMachine { BusinessId = businessId, Name = label, IsActive = machineActive };
            db.Machines.Add(machine);
            await db.SaveChangesAsync();

            var token = MachineFeedbackLinkPolicy.NewToken();
            var link = new MachineFeedbackLink
            {
                BusinessId = businessId,
                MachineId = machine.Id,
                Token = retired ? null : token,
                TokenHash = MachineFeedbackLinkPolicy.HashToken(token),
                PublicLabel = label,
                IsEnabled = isEnabled,
                Revision = 1,
                CreatedAtUtc = SeededAt,
                ChangedAtUtc = SeededAt,
                RetiredAtUtc = retired ? SeededAt : null,
                ChangedByDirectoryTenantId = DirectoryTenantId,
                ChangedByObjectId = TradingOwnerObjectId,
            };
            db.MachineFeedbackLinks.Add(link);
            await db.SaveChangesAsync();
            return (link, token);
        }

        public async Task<List<CustomerFeedbackItem>> FeedbackAsync()
        {
            await using var db = Database();
            return await db.CustomerFeedback.AsNoTracking().OrderBy(row => row.Id).ToListAsync();
        }

        public async Task DeleteFeedbackAsync()
        {
            await using var db = Database();
            db.CustomerFeedback.RemoveRange(await db.CustomerFeedback.ToListAsync());
            await db.SaveChangesAsync();
        }

        public new async Task ResetAsync()
        {
            await using (var db = Database())
            {
                db.CustomerFeedback.RemoveRange(await db.CustomerFeedback.ToListAsync());
                await db.SaveChangesAsync();
                db.MachineFeedbackLinks.RemoveRange(await db.MachineFeedbackLinks.ToListAsync());
                await db.SaveChangesAsync();
                db.Machines.RemoveRange(await db.Machines.ToListAsync());
                await db.SaveChangesAsync();
            }

            await base.ResetAsync();
            OtherBusinessId = await SeedBusinessAsync("Other Vending", BusinessStatus.Active);
            _throttle.Reset();
            _replays.Reset();
            Interlocked.Exchange(ref _storeCalls, 0);
            ClearLog();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("ForwardedHeaders:KnownProxies:0", TrustedProxy);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IStartupFilter>(new PeerAddressStartupFilter());
                services.RemoveAll<IPublicFeedbackThrottle>();
                services.AddSingleton<IPublicFeedbackThrottle>(_throttle);
                services.RemoveAll<IPublicFeedbackReplayMemory>();
                services.AddSingleton<IPublicFeedbackReplayMemory>(_replays);
                services.RemoveAll<IPublicFeedbackStore>();
                services.AddScoped<IPublicFeedbackStore>(provider => new CountingStore(
                    new EfPublicFeedbackStore(provider.GetRequiredService<AppDbContext>()),
                    () => Interlocked.Increment(ref _storeCalls)));
            });
        }

        /// <summary>A real <see cref="InMemoryPublicFeedbackThrottle"/>, replaced by a new one per test.</summary>
        private sealed class ResettableThrottle : IPublicFeedbackThrottle
        {
            private InMemoryPublicFeedbackThrottle _inner = New();

            public void Reset(int perInstance = CustomerFeedbackPolicy.SubmissionsPerInstancePerHour) => _inner = New(perInstance);

            public PublicFeedbackThrottleDecision TryAcquire(string tokenHash, string clientAddressKey) =>
                _inner.TryAcquire(tokenHash, clientAddressKey);

            public void Release(string tokenHash, string clientAddressKey, PublicFeedbackThrottleDecision decision) =>
                _inner.Release(tokenHash, clientAddressKey, decision);

            private static InMemoryPublicFeedbackThrottle New(int perInstance = CustomerFeedbackPolicy.SubmissionsPerInstancePerHour) =>
                new(
                    new SystemClockForTests(),
                    CustomerFeedbackPolicy.SubmissionsPerTokenPerHour,
                    CustomerFeedbackPolicy.SubmissionsPerClientPerHour,
                    perInstance,
                    CustomerFeedbackPolicy.ThrottleWindow);
        }

        /// <summary>A real <see cref="InMemoryPublicFeedbackReplayMemory"/>, replaced by a new one per test or "restart".</summary>
        private sealed class ResettableReplayMemory : IPublicFeedbackReplayMemory
        {
            private InMemoryPublicFeedbackReplayMemory _inner = New();

            public void Reset() => _inner = New();

            public PublicFeedbackAcceptedSubmission? Find(string tokenHash, Guid clientRequestId) =>
                _inner.Find(tokenHash, clientRequestId);

            public void Remember(string tokenHash, Guid clientRequestId, PublicFeedbackAcceptedSubmission submission) =>
                _inner.Remember(tokenHash, clientRequestId, submission);

            private static InMemoryPublicFeedbackReplayMemory New() => new(new SystemClockForTests());
        }

        /// <summary>The real store, counting each submission that reaches it.</summary>
        private sealed class CountingStore(IPublicFeedbackStore inner, Action counted) : IPublicFeedbackStore
        {
            public Task<string?> FindPublicLabelAsync(string tokenHash, CancellationToken cancellationToken) =>
                inner.FindPublicLabelAsync(tokenHash, cancellationToken);

            public Task<PublicFeedbackStoreResult> SubmitAsync(
                string tokenHash, PublicFeedbackRecord record, CancellationToken cancellationToken)
            {
                counted();
                return inner.SubmitAsync(tokenHash, record, cancellationToken);
            }
        }

        private sealed class SystemClockForTests : IClock
        {
            public DateTime UtcNow => DateTime.UtcNow;
        }

        /// <summary>
        /// Sets the connection's peer address from a test header, in front of everything the
        /// application registers - which is where a real connection's address comes from.
        /// </summary>
        private sealed class PeerAddressStartupFilter : IStartupFilter
        {
            public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
            {
                app.Use(async (context, nextMiddleware) =>
                {
                    if (context.Request.Headers.TryGetValue(PeerHeader, out var peer))
                        context.Connection.RemoteIpAddress = IPAddress.Parse(peer.ToString());
                    await nextMiddleware(context);
                });
                next(app);
            };
        }
    }
}
