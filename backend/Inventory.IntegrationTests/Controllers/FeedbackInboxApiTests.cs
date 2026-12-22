using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Inventory.Application.Access;
using Inventory.Application.Nayax;
using Inventory.Application.SupportSessions;
using Inventory.Domain.Feedback;
using Inventory.Domain.Machines;
using Inventory.Domain.Nayax;
using Inventory.Domain.Providers;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Nayax;
using InventoryApi.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InventoryApi.Tests.Controllers;

/// <summary>
/// The five routes of the operator's feedback inbox (issue #1413), over real HTTP through the whole
/// pipeline: authentication, the <c>access_as_user</c> scope, the <c>Inventory.Operate</c> capability
/// policy, <c>RolePreviewMiddleware</c>, the support-session accessor,
/// <c>BusinessScopeMiddleware</c>, the controller, the use case, the tenant query filters,
/// <c>BusinessOwnershipEnforcer</c> and relational SQLite with the real migration history - with a
/// counting stand-in for the Nayax fleet read behind the site name.
///
/// <para>Every refusal is asserted twice: by the HTTP answer the caller gets, and by the stored rows
/// being exactly what they were before the request. The filters, ordering and revision rules in depth
/// are <c>EfFeedbackInboxStoreTests</c>, the business-date boundaries in two zones across daylight
/// saving are <c>FeedbackInboxBusinessDateBoundaryTests</c>, and the use case's own decisions are
/// <c>InventoryApi.Tests.Application.Feedback.FeedbackInboxTests</c>.</para>
/// </summary>
public class FeedbackInboxApiTests : IClassFixture<FeedbackInboxApiTests.ApiFactory>, IAsyncLifetime
{
    private const string Inbox = "/api/feedback";

    private readonly ApiFactory _factory;

    public FeedbackInboxApiTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync() => _factory.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>
    /// An Operator - the lowest role holding <c>Inventory.Operate</c> - gets the business's own
    /// feedback newest first, with the machine's name and its current site from <b>one</b> fleet
    /// read for the whole page and no per-item provider call at all. The machine no provider names
    /// carries no site.
    /// </summary>
    [Fact]
    public async Task An_operator_lists_the_feedback_newest_first_with_the_site_from_one_fleet_read()
    {
        await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.MachineFault, Day(18));
        await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.Restock, Day(20));
        await _factory.SeedFeedbackAsync(_factory.UnlinkedMachineId, CustomerFeedbackCategory.General, Day(19));
        _factory.Fleet.Reset();

        var page = await JsonAsync(await Operator().GetAsync(Inbox), HttpStatusCode.OK);

        Assert.Equal(1, _factory.Fleet.MachineListCalls);
        var items = page.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(3, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(
            ["Restock", "General", "MachineFault"],
            items.Select(item => item.GetProperty("category").GetString()));
        Assert.Equal(
            ["Gym", null, "Gym"],
            items.Select(item => item.GetProperty("siteName").GetString()));
        Assert.Equal(
            ["Lobby", "Spare", "Lobby"],
            items.Select(item => item.GetProperty("machineName").GetString()));
        Assert.Equal([false, false, true], items.Select(item => item.GetProperty("isUrgent").GetBoolean()));
        Assert.All(items, item => Assert.Equal("New", item.GetProperty("status").GetString()));
        Assert.All(items, item => Assert.Equal(1, item.GetProperty("revision").GetInt32()));
    }

    /// <summary>
    /// The page size defaults to 25 and is bounded at 100, and the page actually served is reported
    /// back so a client knows what it got rather than what it asked for.
    /// </summary>
    [Fact]
    public async Task A_page_is_bounded_and_reports_what_it_served()
    {
        for (var day = 1; day <= 3; day++)
        {
            await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.General, Day(day));
        }

        var defaults = await JsonAsync(await Operator().GetAsync(Inbox), HttpStatusCode.OK);
        Assert.Equal((1, 25, false), Paging(defaults));

        var bounded = await JsonAsync(
            await Operator().GetAsync($"{Inbox}?page=1&pageSize=500"), HttpStatusCode.OK);
        Assert.Equal((1, 100, false), Paging(bounded));

        var second = await JsonAsync(await Operator().GetAsync($"{Inbox}?page=2&pageSize=2"), HttpStatusCode.OK);
        Assert.Equal((2, 2, false), Paging(second));
        Assert.Equal(3, second.GetProperty("totalCount").GetInt32());
        Assert.Single(second.GetProperty("items").EnumerateArray());

        var first = await JsonAsync(await Operator().GetAsync($"{Inbox}?page=1&pageSize=2"), HttpStatusCode.OK);
        Assert.Equal((1, 2, true), Paging(first));
    }

    /// <summary>
    /// The two boundaries a caller can name in the query string are <em>answered</em>, not failed.
    /// A range whose last business day is the last date there is lists everything from its first day
    /// on - nothing can be received later, so the inclusive answer is every row - and a page far
    /// beyond the end is an empty page that still reports the honest total and the page and size it
    /// was asked for.
    ///
    /// <para>Both were arithmetic accidents before: <c>to=9999-12-31</c> overflowed adding a day to
    /// it, before the calendar was ever asked, and <c>page=42949674&amp;pageSize=100</c> wrapped its
    /// 32-bit offset to 4 and served the first page's own feedback again under a page number nowhere
    /// near it.</para>
    /// </summary>
    [Fact]
    public async Task A_boundary_date_and_a_page_far_beyond_the_end_are_answered_rather_than_failed()
    {
        for (var day = 1; day <= 5; day++)
        {
            await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.General, Day(day));
        }

        var open = await JsonAsync(await Operator().GetAsync($"{Inbox}?to=9999-12-31"), HttpStatusCode.OK);
        Assert.Equal(5, open.GetProperty("totalCount").GetInt32());
        Assert.Equal(5, open.GetProperty("items").EnumerateArray().Count());

        // The lower boundary is still the business day's own, so the open top does not widen it.
        var ranged = await JsonAsync(
            await Operator().GetAsync($"{Inbox}?from=2026-12-03&to=9999-12-31"), HttpStatusCode.OK);
        Assert.Equal(3, ranged.GetProperty("totalCount").GetInt32());

        var beyond = await JsonAsync(
            await Operator().GetAsync($"{Inbox}?page=42949674&pageSize=100"), HttpStatusCode.OK);
        Assert.Empty(beyond.GetProperty("items").EnumerateArray());
        Assert.Equal(5, beyond.GetProperty("totalCount").GetInt32());
        Assert.Equal((42949674, 100, false), Paging(beyond));

        // The five rows are one page away, so the empty answer above is the page number's doing and
        // not an empty inbox - which is exactly what the wrapped offset used to hide.
        var first = await JsonAsync(
            await Operator().GetAsync($"{Inbox}?page=1&pageSize=100"), HttpStatusCode.OK);
        Assert.Equal(5, first.GetProperty("items").EnumerateArray().Count());
    }

    /// <summary>
    /// A filter value the server does not know is a <c>400</c>, not a quietly wider answer: an
    /// undeclared category or status, and a machine that is not one of this business's own - another
    /// business's machine included, which says nothing about whether it exists there.
    /// </summary>
    [Fact]
    public async Task An_unknown_filter_value_is_refused()
    {
        await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.General, Day(18));

        foreach (var query in new[]
        {
            "?category=Urgent",
            "?category=general",
            "?status=Archived",
            "?status=new",
            $"?machineId={_factory.ForeignMachineId}",
            "?machineId=999999",
        })
        {
            var response = await Operator().GetAsync(Inbox + query);
            Assert.True(
                response.StatusCode == HttpStatusCode.BadRequest,
                $"{query} should be refused, got {response.StatusCode}.");
            var problem = await JsonAsync(response, HttpStatusCode.BadRequest);
            Assert.StartsWith("Filter by one of", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        }
    }

    /// <summary>Every declared filter narrows the answer, including the urgent shorthand.</summary>
    [Fact]
    public async Task Every_declared_filter_narrows_the_answer()
    {
        await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.MachineFault, Day(18));
        await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.PaymentIssue, Day(19));
        await _factory.SeedFeedbackAsync(_factory.UnlinkedMachineId, CustomerFeedbackCategory.Restock, Day(20));

        Assert.Equal(2, await TotalAsync($"?machineId={_factory.LinkedMachineId}"));
        Assert.Equal(1, await TotalAsync("?category=Restock"));
        Assert.Equal(2, await TotalAsync("?urgent=true"));
        Assert.Equal(3, await TotalAsync("?status=New"));
        Assert.Equal(0, await TotalAsync("?status=Resolved"));
        // Inclusive business dates in the business's own time zone: the 19th alone.
        Assert.Equal(1, await TotalAsync("?from=2026-12-19&to=2026-12-19"));
        Assert.Equal(2, await TotalAsync("?from=2026-12-19&to=2026-12-20"));
    }

    /// <summary>The Dashboard alert's two figures, with the urgent one a subset of the other.</summary>
    [Fact]
    public async Task The_counts_are_the_new_items_and_their_urgent_subset()
    {
        var fault = await _factory.SeedFeedbackAsync(
            _factory.LinkedMachineId, CustomerFeedbackCategory.MachineFault, Day(18));
        await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.PaymentIssue, Day(19));
        await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.General, Day(20));
        _factory.Fleet.Reset();

        var before = await JsonAsync(await Operator().GetAsync($"{Inbox}/counts"), HttpStatusCode.OK);
        Assert.Equal((3, 2), (before.GetProperty("newCount").GetInt32(), before.GetProperty("newUrgentCount").GetInt32()));
        // The counts are local data only; the Dashboard alert must not cost a provider call.
        Assert.Equal(0, _factory.Fleet.MachineListCalls);

        await JsonAsync(
            await Operator().PostAsync($"{Inbox}/{fault}/status", Body(new { status = "Resolved", expectedRevision = 1 })),
            HttpStatusCode.OK);

        var after = await JsonAsync(await Operator().GetAsync($"{Inbox}/counts"), HttpStatusCode.OK);
        Assert.Equal((2, 1), (after.GetProperty("newCount").GetInt32(), after.GetProperty("newUrgentCount").GetInt32()));
    }

    /// <summary>
    /// The detail is the customer's own words as plain text - nothing is interpreted as markup on the
    /// server - with the machine, the site, the rating, the product name, the selection code and, for
    /// a real member, the address they offered for a reply by hand.
    /// </summary>
    [Fact]
    public async Task A_detail_carries_the_customers_own_words_and_the_reply_address_for_a_member()
    {
        var id = await _factory.SeedFeedbackAsync(
            _factory.LinkedMachineId,
            CustomerFeedbackCategory.ProductSuggestion,
            Day(18),
            message: "<b>Please</b> stock & chill it",
            rating: 4,
            selectionCode: "A1",
            productName: "<i>Löwenbräu</i>",
            replyEmail: "customer@example.com");

        var detail = await JsonAsync(await Operator().GetAsync($"{Inbox}/{id}"), HttpStatusCode.OK);

        Assert.Equal("<b>Please</b> stock & chill it", detail.GetProperty("message").GetString());
        Assert.Equal("<i>Löwenbräu</i>", detail.GetProperty("productName").GetString());
        Assert.Equal("A1", detail.GetProperty("selectionCode").GetString());
        Assert.Equal(4, detail.GetProperty("rating").GetInt32());
        Assert.Equal("customer@example.com", detail.GetProperty("replyEmail").GetString());
        Assert.Equal("Gym", detail.GetProperty("siteName").GetString());
        Assert.Equal("Lobby", detail.GetProperty("machineName").GetString());
        Assert.Equal("ProductSuggestion", detail.GetProperty("category").GetString());
        Assert.Empty(detail.GetProperty("notes").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("resolvedAtUtc").ValueKind);
    }

    /// <summary>
    /// Another business's feedback id is a <c>404</c> on every route, and that business's own rows are
    /// left exactly as they were.
    /// </summary>
    [Fact]
    public async Task Another_businesss_feedback_is_not_found_on_every_route()
    {
        var foreignId = await _factory.SeedForeignFeedbackAsync();
        var before = await _factory.SnapshotAsync();
        var client = Operator();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Inbox}/{foreignId}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.PostAsync($"{Inbox}/{foreignId}/status", Body(new { status = "Resolved", expectedRevision = 1 }))).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.PostAsync($"{Inbox}/{foreignId}/notes", Body(new { note = "Mine now", expectedRevision = 1 }))).StatusCode);

        var page = await JsonAsync(await client.GetAsync(Inbox), HttpStatusCode.OK);
        Assert.Equal(0, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(before, await _factory.SnapshotAsync());
    }

    /// <summary>
    /// <strong>The rule the inbox exists for.</strong> Two colleagues read revision 1. The Owner's
    /// note commits first; the Operator's note, still presenting 1, is a <c>409</c> carrying the item
    /// as it now stands - with the colleague's note in it - and writes nothing. Reapplying it against
    /// the revision the conflict reported stores both, oldest first.
    /// </summary>
    [Fact]
    public async Task A_stale_note_is_a_conflict_carrying_the_colleagues_note_and_reapplying_keeps_both()
    {
        var id = await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.MachineFault, Day(18));

        var first = await JsonAsync(
            await Owner().PostAsync($"{Inbox}/{id}/notes", Body(new { note = "  Called the site  ", expectedRevision = 1 })),
            HttpStatusCode.OK);
        Assert.Equal(2, first.GetProperty("revision").GetInt32());
        Assert.Equal(
            ["Called the site"],
            first.GetProperty("notes").EnumerateArray().Select(note => note.GetProperty("note").GetString()));

        var stale = await JsonAsync(
            await Operator().PostAsync($"{Inbox}/{id}/notes", Body(new { note = "Refunded the customer", expectedRevision = 1 })),
            HttpStatusCode.Conflict);
        var current = stale.GetProperty("current");
        Assert.Equal(2, current.GetProperty("revision").GetInt32());
        Assert.Equal(
            ["Called the site"],
            current.GetProperty("notes").EnumerateArray().Select(note => note.GetProperty("note").GetString()));
        Assert.Single(await _factory.NotesAsync());

        var reapplied = await JsonAsync(
            await Operator().PostAsync($"{Inbox}/{id}/notes", Body(new { note = "Refunded the customer", expectedRevision = 2 })),
            HttpStatusCode.OK);
        Assert.Equal(3, reapplied.GetProperty("revision").GetInt32());
        Assert.Equal(
            ["Called the site", "Refunded the customer"],
            reapplied.GetProperty("notes").EnumerateArray().Select(note => note.GetProperty("note").GetString()));
        Assert.Equal(2, (await _factory.NotesAsync()).Count);
    }

    /// <summary>
    /// A status change records the instant it happened; resolving records the instant the retention
    /// rule counts from and reopening clears it. A stale status change is a <c>409</c> that writes
    /// nothing, and an undeclared status, a blank note and a missing revision are each a <c>400</c>.
    /// </summary>
    [Fact]
    public async Task A_status_change_records_its_instants_and_every_refusal_writes_nothing()
    {
        var id = await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.MachineFault, Day(18));
        var client = Operator();

        var inProgress = await JsonAsync(
            await client.PostAsync($"{Inbox}/{id}/status", Body(new { status = "InProgress", expectedRevision = 1 })),
            HttpStatusCode.OK);
        Assert.Equal("InProgress", inProgress.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, inProgress.GetProperty("statusChangedAtUtc").ValueKind);
        Assert.Equal(JsonValueKind.Null, inProgress.GetProperty("resolvedAtUtc").ValueKind);

        var resolved = await JsonAsync(
            await client.PostAsync($"{Inbox}/{id}/status", Body(new { status = "Resolved", expectedRevision = 2 })),
            HttpStatusCode.OK);
        Assert.NotEqual(JsonValueKind.Null, resolved.GetProperty("resolvedAtUtc").ValueKind);

        var reopened = await JsonAsync(
            await client.PostAsync($"{Inbox}/{id}/status", Body(new { status = "New", expectedRevision = 3 })),
            HttpStatusCode.OK);
        Assert.Equal("New", reopened.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, reopened.GetProperty("resolvedAtUtc").ValueKind);

        var before = await _factory.SnapshotAsync();
        var refusals = new[]
        {
            await client.PostAsync($"{Inbox}/{id}/status", Body(new { status = "Resolved", expectedRevision = 1 })),
            await client.PostAsync($"{Inbox}/{id}/status", Body(new { status = "Archived", expectedRevision = 4 })),
            await client.PostAsync($"{Inbox}/{id}/status", Body(new { status = "Resolved", expectedRevision = (int?)null })),
            await client.PostAsync($"{Inbox}/{id}/notes", Body(new { note = "   ", expectedRevision = 4 })),
            await client.PostAsync($"{Inbox}/{id}/notes", Body(new { note = new string('n', 1001), expectedRevision = 4 })),
        };

        Assert.Equal(
            [
                HttpStatusCode.Conflict,
                HttpStatusCode.BadRequest,
                HttpStatusCode.BadRequest,
                HttpStatusCode.BadRequest,
                HttpStatusCode.BadRequest,
            ],
            refusals.Select(response => response.StatusCode));
        Assert.Equal(before, await _factory.SnapshotAsync());
    }

    /// <summary>
    /// A Super Admin in a read-only support session may read the inbox - that is what a support view
    /// is for - and is shown no customer reply address and no site, because neither is read for them:
    /// a session resolves no Nayax credentials at all (issue #551), so the fleet read is not started.
    /// Every write is refused by the central method rule with the session's own code.
    /// </summary>
    [Fact]
    public async Task A_support_session_reads_the_inbox_without_the_reply_address_or_a_fleet_read()
    {
        var id = await _factory.SeedFeedbackAsync(
            _factory.LinkedMachineId, CustomerFeedbackCategory.MachineFault, Day(18),
            replyEmail: "customer@example.com");
        var before = await _factory.SnapshotAsync();
        var client = await _factory.InSupportSessionAsync();
        _factory.Fleet.Reset();

        var page = await JsonAsync(await client.GetAsync(Inbox), HttpStatusCode.OK);
        var listed = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, listed.GetProperty("siteName").ValueKind);

        var detail = await JsonAsync(await client.GetAsync($"{Inbox}/{id}"), HttpStatusCode.OK);
        Assert.False(detail.TryGetProperty("replyEmail", out _));
        Assert.Equal("It ate my money", detail.GetProperty("message").GetString());
        Assert.Equal(0, _factory.Fleet.MachineListCalls);

        foreach (var response in await WritesAsync(client, id))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(SupportSessionErrorCodes.ReadOnly, await CodeAsync(response));
        }

        Assert.Equal(before, await _factory.SnapshotAsync());
    }

    /// <summary>
    /// A Super Admin previewing a role of their own business may read the inbox (both roles hold
    /// <c>Inventory.Operate</c>) and is shown no reply address either, and every write is refused as
    /// read-only by the preview's central method rule - including under the Owner preview, which on
    /// its own could write.
    /// </summary>
    [Theory]
    [InlineData("Operator")]
    [InlineData("Owner")]
    public async Task A_role_preview_reads_the_inbox_without_the_reply_address(string role)
    {
        var id = await _factory.SeedAdminFeedbackAsync("customer@example.com");
        var before = await _factory.SnapshotAsync();
        var client = _factory.Previewing(role);

        var detail = await JsonAsync(await client.GetAsync($"{Inbox}/{id}"), HttpStatusCode.OK);
        Assert.False(detail.TryGetProperty("replyEmail", out _));

        foreach (var response in await WritesAsync(client, id))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(RolePreviewErrorCodes.ReadOnly, await CodeAsync(response));
        }

        Assert.Equal(before, await _factory.SnapshotAsync());
    }

    /// <summary>
    /// The control for the preview case: the same administrator without the header is an Owner of
    /// that business, sees the reply address and really could have written - so the preview is what
    /// withheld and refused.
    /// </summary>
    [Fact]
    public async Task Without_a_preview_the_same_administrator_sees_the_address_and_may_write()
    {
        var id = await _factory.SeedAdminFeedbackAsync("customer@example.com");

        var detail = await JsonAsync(
            await _factory.AsAdministrator().GetAsync($"{Inbox}/{id}"), HttpStatusCode.OK);
        Assert.Equal("customer@example.com", detail.GetProperty("replyEmail").GetString());

        var written = await JsonAsync(
            await _factory.AsAdministrator().PostAsync(
                $"{Inbox}/{id}/status", Body(new { status = "InProgress", expectedRevision = 1 })),
            HttpStatusCode.OK);
        Assert.Equal("InProgress", written.GetProperty("status").GetString());
    }

    /// <summary>
    /// A Nayax failure leaves the site <c>null</c> and does not fail the inbox: the business's own
    /// feedback is served in full. Both published availability failures and an upstream error are
    /// covered, because every one of them means "no site name" and none of them means "no feedback".
    /// </summary>
    [Theory]
    [InlineData("not-connected")]
    [InlineData("permission")]
    [InlineData("upstream")]
    [InlineData("transport")]
    public async Task A_nayax_failure_leaves_the_site_null_and_does_not_fail_the_inbox(string failure)
    {
        var id = await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.Restock, Day(18));
        _factory.Fleet.Reset();
        _factory.Fleet.MachineListFailure = failure switch
        {
            "not-connected" => new NayaxNotConnectedException(NayaxConnectionStatus.NotConfigured),
            "permission" => new NayaxPermissionNotGrantedException("GetMachinesAsync"),
            "upstream" => new NayaxUpstreamException(
                "GetMachinesAsync", HttpMethod.Get, "/v1/machines", HttpStatusCode.InternalServerError),
            _ => new HttpRequestException("Nayax is unreachable."),
        };

        try
        {
            var page = await JsonAsync(await Operator().GetAsync(Inbox), HttpStatusCode.OK);
            var listed = Assert.Single(page.GetProperty("items").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, listed.GetProperty("siteName").ValueKind);
            Assert.Equal("Lobby", listed.GetProperty("machineName").GetString());

            var detail = await JsonAsync(await Operator().GetAsync($"{Inbox}/{id}"), HttpStatusCode.OK);
            Assert.Equal(JsonValueKind.Null, detail.GetProperty("siteName").ValueKind);

            // A write still works, and answers with the item it changed rather than failing on a site.
            var written = await JsonAsync(
                await Operator().PostAsync($"{Inbox}/{id}/status", Body(new { status = "Resolved", expectedRevision = 1 })),
                HttpStatusCode.OK);
            Assert.Equal("Resolved", written.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, written.GetProperty("siteName").ValueKind);
        }
        finally
        {
            _factory.Fleet.MachineListFailure = null;
        }
    }

    /// <summary>A caller with no membership of any business, and an anonymous caller, reach nothing.</summary>
    [Fact]
    public async Task An_anonymous_caller_and_a_stranger_are_refused()
    {
        await _factory.SeedFeedbackAsync(_factory.LinkedMachineId, CustomerFeedbackCategory.General, Day(18));

        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync(Inbox)).StatusCode);
        var stranger = await _factory.Authenticated(SuperAdminBusinessesApiFactory.StrangerObjectId).GetAsync(Inbox);
        Assert.Equal(HttpStatusCode.Forbidden, stranger.StatusCode);
    }

    private HttpClient Operator() => _factory.Authenticated(ApiFactory.TradingOperatorObjectId);

    private HttpClient Owner() => _factory.Authenticated(SuperAdminBusinessesApiFactory.TradingOwnerObjectId);

    private async Task<int> TotalAsync(string query) =>
        (await JsonAsync(await Operator().GetAsync(Inbox + query), HttpStatusCode.OK))
            .GetProperty("totalCount").GetInt32();

    private static (int Page, int PageSize, bool HasMore) Paging(JsonElement page) =>
        (page.GetProperty("page").GetInt32(),
            page.GetProperty("pageSize").GetInt32(),
            page.GetProperty("hasMore").GetBoolean());

    /// <summary>A business date in December 2026, as a UTC instant comfortably inside that Sydney day.</summary>
    private static DateTime Day(int dayOfDecember) => new(2026, 12, dayOfDecember, 3, 0, 0, DateTimeKind.Utc);

    private static async Task<HttpResponseMessage[]> WritesAsync(HttpClient client, long id) =>
    [
        await client.PostAsync($"{Inbox}/{id}/status", Body(new { status = "Resolved", expectedRevision = 1 })),
        await client.PostAsync($"{Inbox}/{id}/notes", Body(new { note = "Changed", expectedRevision = 1 })),
    ];

    private static StringContent Body(object value)
    {
        var content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Expected {expected}, got {response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(body)) return null;

        using var json = JsonDocument.Parse(body);
        return json.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>
    /// The Super Admin host of issue #550 with what the inbox needs: an Operator of the trading
    /// business, that business selling through Nayax with one provider-named machine and one machine
    /// it created itself, a second business of somebody else's, the administrator's own business for
    /// the role preview, and a counting stand-in for the fleet read behind the site name.
    /// </summary>
    public sealed class ApiFactory : SuperAdminBusinessesApiFactory
    {
        public const string TradingOperatorObjectId = "55555555-5555-5555-5555-555555555555";
        public const string SessionId = "the-feedback-inbox-support-session-id";

        /// <summary>The Nayax machine number recorded on the trading business's linked machine.</summary>
        public const string LinkedExternalMachineId = "7001";

        private static readonly DateTime SeededAt = new(2026, 12, 17, 1, 0, 0, DateTimeKind.Utc);

        /// <summary>The registered Nayax client, so a test can count its calls and refuse a read.</summary>
        public FleetSpy Fleet { get; } = new();

        public int AdminBusinessId { get; private set; }

        public int OtherBusinessId { get; private set; }

        /// <summary>The trading business's machine the provider names, which therefore has a site.</summary>
        public long LinkedMachineId { get; private set; }

        /// <summary>The trading business's own machine, which no provider names and so has no site.</summary>
        public long UnlinkedMachineId { get; private set; }

        /// <summary>A machine of the other business, for the unknown-machine filter refusal.</summary>
        public long ForeignMachineId { get; private set; }

        public HttpClient Previewing(string role)
        {
            var client = AsAdministrator();
            client.DefaultRequestHeaders.TryAddWithoutValidation(RolePreviewHeader.Name, role);
            return client;
        }

        /// <summary>The administrator inside a usable support session for the trading business.</summary>
        public async Task<HttpClient> InSupportSessionAsync()
        {
            await SeedSupportSessionAsync(TradingBusinessId, AdministratorObjectId, SessionId);
            var client = AsAdministrator();
            client.DefaultRequestHeaders.Add(SupportSessionHeader.Name, SessionId);
            return client;
        }

        /// <summary>One submission of the trading business, stored as the anonymous route stores it.</summary>
        public Task<long> SeedFeedbackAsync(
            long machineId,
            CustomerFeedbackCategory category,
            DateTime receivedAtUtc,
            string message = "It ate my money",
            int? rating = null,
            string? selectionCode = null,
            string? productName = null,
            string? replyEmail = null) =>
            SeedFeedbackRowAsync(
                TradingBusinessId, machineId, category, receivedAtUtc, message, rating, selectionCode,
                productName, replyEmail);

        /// <summary>One submission of the other business, for the tenant-isolation cases.</summary>
        public Task<long> SeedForeignFeedbackAsync() =>
            SeedFeedbackRowAsync(
                OtherBusinessId, ForeignMachineId, CustomerFeedbackCategory.General, SeededAt, "Theirs",
                null, null, null, "theirs@example.com");

        /// <summary>
        /// One submission of the administrator's own business, which is the business a role preview
        /// resolves - a preview narrows what a member may do and never changes which business they
        /// are in.
        /// </summary>
        public async Task<long> SeedAdminFeedbackAsync(string? replyEmail)
        {
            long machineId;
            await using (var db = Database())
            {
                var machine = new LocalMachine { BusinessId = AdminBusinessId, Name = "Admin lobby", IsActive = true };
                db.Machines.Add(machine);
                await db.SaveChangesAsync();
                machineId = machine.Id;
            }

            return await SeedFeedbackRowAsync(
                AdminBusinessId, machineId, CustomerFeedbackCategory.General, SeededAt, "Theirs", null, null,
                null, replyEmail);
        }

        public async Task<IReadOnlyList<CustomerFeedbackNote>> NotesAsync()
        {
            await using var db = Database();
            return await db.CustomerFeedbackNotes.AsNoTracking().OrderBy(note => note.Id).ToListAsync();
        }

        /// <summary>Every stored feedback row and note, as one comparable string.</summary>
        public async Task<string> SnapshotAsync()
        {
            await using var db = Database();
            var items = await db.CustomerFeedback.AsNoTracking().OrderBy(row => row.Id).ToListAsync();
            var notes = await db.CustomerFeedbackNotes.AsNoTracking().OrderBy(note => note.Id).ToListAsync();

            var lines = items.Select(row =>
                $"{row.Id}|{row.BusinessId}|{row.MachineId}|{row.Category}|{row.Message}|{row.Rating}|" +
                $"{row.SelectionCode}|{row.ProductName}|{row.ReplyEmail}|{row.ReceivedAtUtc:O}|" +
                $"{row.Status}|{row.ResolvedAtUtc:O}|{row.StatusChangedAtUtc:O}|{row.Revision}");
            var noteLines = notes.Select(note =>
                $"note {note.Id}|{note.BusinessId}|{note.FeedbackId}|{note.Note}|" +
                $"{note.AuthorDirectoryTenantId}|{note.AuthorObjectId}|{note.CreatedAtUtc:O}");

            return string.Join(Environment.NewLine, lines.Concat(noteLines));
        }

        public new async Task ResetAsync()
        {
            // Before the base reset, which deletes the businesses: notes, feedback, links and
            // machines all belong to one, and each is restricted against the one before it.
            await using (var db = Database())
            {
                db.CustomerFeedbackNotes.RemoveRange(await db.CustomerFeedbackNotes.ToListAsync());
                await db.SaveChangesAsync();
                db.CustomerFeedback.RemoveRange(await db.CustomerFeedback.ToListAsync());
                await db.SaveChangesAsync();
                db.MachineFeedbackLinks.RemoveRange(await db.MachineFeedbackLinks.ToListAsync());
                await db.SaveChangesAsync();
                db.Machines.RemoveRange(await db.Machines.ToListAsync());
                await db.SaveChangesAsync();
            }

            await base.ResetAsync();

            AdminBusinessId = await SeedBusinessAsync("Administrator's Own Vending", BusinessStatus.Active);
            await SeedMembershipAsync(AdminBusinessId, AdministratorObjectId, BusinessRole.Owner, isActive: true);
            OtherBusinessId = await SeedBusinessAsync("Other Vending", BusinessStatus.Active);
            await SeedMembershipAsync(TradingBusinessId, TradingOperatorObjectId, BusinessRole.Operator, isActive: true);

            await using (var db = Database())
            {
                // Claiming a business's first sales provider is allowed; changing one is not
                // (BusinessSalesProviderEnforcer). The provider has to be Nayax for a machine's
                // recorded number to resolve at all.
                (await db.Businesses.SingleAsync(business => business.Id == TradingBusinessId)).SalesProvider =
                    ExternalProvider.Nayax;

                var linked = new LocalMachine
                {
                    BusinessId = TradingBusinessId,
                    Name = "Lobby",
                    IsActive = true,
                    ExternalMachineId = LinkedExternalMachineId,
                };
                var unlinked = new LocalMachine { BusinessId = TradingBusinessId, Name = "Spare", IsActive = true };
                var foreign = new LocalMachine { BusinessId = OtherBusinessId, Name = "Their lobby", IsActive = true };
                db.Machines.AddRange(linked, unlinked, foreign);
                await db.SaveChangesAsync();

                LinkedMachineId = linked.Id;
                UnlinkedMachineId = unlinked.Id;
                ForeignMachineId = foreign.Id;
            }

            Fleet.Reset();
            ClearLog();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            // The fleet read behind the site name. Registering the double directly replaces the
            // caching decorator and the credential resolution with it, exactly as SiteListApiTests
            // does: what these tests are about is how many reads the inbox makes and what it does
            // when one fails.
            builder.ConfigureTestServices(services => services.AddSingleton<INayaxLynxClient>(Fleet));
        }

        private async Task<long> SeedFeedbackRowAsync(
            int businessId,
            long machineId,
            CustomerFeedbackCategory category,
            DateTime receivedAtUtc,
            string message,
            int? rating,
            string? selectionCode,
            string? productName,
            string? replyEmail)
        {
            await using var db = Database();

            // A machine has at most one current link (the filtered unique index of issue #1411), so
            // every submission of one machine goes through the link it already has.
            var link = await db.MachineFeedbackLinks.SingleOrDefaultAsync(
                candidate => candidate.MachineId == machineId && candidate.RetiredAtUtc == null);
            if (link is null)
            {
                var token = MachineFeedbackLinkPolicy.NewToken();
                link = new MachineFeedbackLink
                {
                    BusinessId = businessId,
                    MachineId = machineId,
                    Token = token,
                    TokenHash = MachineFeedbackLinkPolicy.HashToken(token),
                    PublicLabel = "Lobby",
                    IsEnabled = true,
                    Revision = 1,
                    CreatedAtUtc = SeededAt,
                    ChangedAtUtc = SeededAt,
                    ChangedByDirectoryTenantId = DirectoryTenantId,
                    ChangedByObjectId = TradingOwnerObjectId,
                };
                db.MachineFeedbackLinks.Add(link);
                await db.SaveChangesAsync();
            }

            var item = new CustomerFeedbackItem
            {
                BusinessId = businessId,
                MachineId = machineId,
                LinkId = link.Id,
                ClientRequestId = Guid.NewGuid(),
                Category = category,
                Message = message,
                Rating = rating,
                SelectionCode = selectionCode,
                ProductName = productName,
                ReplyEmail = replyEmail,
                ReceivedAtUtc = receivedAtUtc,
                Status = CustomerFeedbackStatus.New,
            };
            db.CustomerFeedback.Add(item);
            await db.SaveChangesAsync();
            return item.Id;
        }
    }

    /// <summary>
    /// A fleet of two machines at one site plus one at no site, counting the reads it is asked to
    /// make and able to refuse one the way an unusable connection, an ungranted permission or an
    /// upstream failure does. The site name <c>SiteNameResolver</c> derives from it is "Gym".
    /// </summary>
    public sealed class FleetSpy : INayaxLynxClient
    {
        private static readonly List<NayaxMachine> Machines =
        [
            new() { MachineID = 7001, CustomerID = 500, MachineName = "Gym foyer" },
            new() { MachineID = 7002, CustomerID = 500, MachineName = "Gym side" },
            new() { MachineID = 7003, CustomerID = null, MachineName = "Unassigned spare" },
        ];

        private int _machineListCalls;

        public int MachineListCalls => _machineListCalls;

        /// <summary>Set to refuse the fleet read, as every way Nayax can fail does.</summary>
        public Exception? MachineListFailure { get; set; }

        public void Reset()
        {
            Interlocked.Exchange(ref _machineListCalls, 0);
            MachineListFailure = null;
        }

        public Task<List<NayaxMachine>> GetMachinesAsync(CancellationToken ct = default)
        {
            Interlocked.Increment(ref _machineListCalls);
            return MachineListFailure is null
                ? Task.FromResult(Machines)
                : Task.FromException<List<NayaxMachine>>(MachineListFailure);
        }

        public Task<List<NayaxMachine>> GetMachinesFreshAsync(CancellationToken ct = default) =>
            GetMachinesAsync(ct);

        public Task<List<NayaxMachineProduct>> GetMachineProductsAsync(long machineId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<List<NayaxMachineProduct>> GetMachineProductsFreshAsync(long machineId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<List<NayaxDevice>> GetDevicesAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<List<NayaxMachineProduct>> CreateMachineProductsAsync(
            long machineId, List<NayaxMachineProduct> products, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<List<NayaxProduct>> GetProductsAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<List<NayaxProductGroup>> GetProductGroupssAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<List<NayaxLastSalesReport>> GetMachineLastSalesAsync(long machineId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<NayaxMachine> GetMachineAsync(long machineId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<List<NayaxMachineAlert>> GetMachineLastAlertsAsync(long machineId, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
