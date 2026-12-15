using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Inventory.Application.Access;
using Inventory.Application.SupportSessions;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Models;
using InventoryApi.Auth;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InventoryApi.Tests.Controllers;

/// <summary>
/// The four routes of a machine's customer feedback link (issue #1411), over real HTTP through the
/// whole pipeline: authentication, the <c>access_as_user</c> scope, the <c>Inventory.Operate</c>
/// capability policy, <c>RolePreviewMiddleware</c>, the support-session accessor,
/// <c>BusinessScopeMiddleware</c>, the controller, the use cases, the tenant query filters,
/// <c>BusinessOwnershipEnforcer</c> and relational SQLite with the real migration history.
///
/// <para>Every refusal is asserted twice: by the HTTP answer the caller gets, and by the stored rows
/// being exactly what they were before the request. The revision, rotation and lifecycle rules in
/// depth are <c>EfMachineFeedbackLinkStoreTests</c>; real concurrent writers are
/// <c>MachineFeedbackLinkConcurrencyTests</c>.</para>
/// </summary>
public class MachineFeedbackLinksApiTests
    : IClassFixture<MachineFeedbackLinksApiTests.ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public MachineFeedbackLinksApiTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync() => _factory.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static string LinkRoute(long machineId) => $"/api/local-machines/{machineId}/feedback-link";

    /// <summary>
    /// An Operator of the business - the lowest role holding <c>Inventory.Operate</c> - reads the
    /// machine's link, turns it on, turns it off and replaces its token, each answered with the
    /// published shape and each presenting the revision it last read.
    /// </summary>
    [Fact]
    public async Task An_operator_reads_enables_disables_and_rotates_the_link()
    {
        var machineId = await _factory.SeedMachineAsync(_factory.TradingBusinessId, "Gym foyer");
        var client = _factory.Authenticated(ApiFactory.TradingOperatorObjectId);

        var none = await JsonAsync(await client.GetAsync(LinkRoute(machineId)), HttpStatusCode.OK);
        Assert.Equal("None", none.GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, none.GetProperty("token").ValueKind);
        Assert.Equal(JsonValueKind.Null, none.GetProperty("revision").ValueKind);

        var enabled = await JsonAsync(
            await client.PutAsync(LinkRoute(machineId), Body(new { publicLabel = "  Gym foyer  ", expectedRevision = (int?)null })),
            HttpStatusCode.OK);
        var token = enabled.GetProperty("token").GetString()!;
        Assert.Equal(
            ("Enabled", "Gym foyer", 1, true, $"/feedback/{token}"),
            (enabled.GetProperty("state").GetString(),
             enabled.GetProperty("publicLabel").GetString(),
             enabled.GetProperty("revision").GetInt32(),
             enabled.GetProperty("isUsable").GetBoolean(),
             enabled.GetProperty("feedbackPath").GetString()));

        var disabled = await JsonAsync(
            await client.PostAsync($"{LinkRoute(machineId)}/disable", Body(new { expectedRevision = 1 })),
            HttpStatusCode.OK);
        Assert.Equal(
            ("Disabled", token, 2, false),
            (disabled.GetProperty("state").GetString(),
             disabled.GetProperty("token").GetString(),
             disabled.GetProperty("revision").GetInt32(),
             disabled.GetProperty("isUsable").GetBoolean()));
        Assert.NotEqual(JsonValueKind.Null, disabled.GetProperty("disabledAtUtc").ValueKind);

        var rotated = await JsonAsync(
            await client.PostAsync($"{LinkRoute(machineId)}/rotate", Body(new { expectedRevision = 2 })),
            HttpStatusCode.OK);
        var newToken = rotated.GetProperty("token").GetString()!;
        Assert.NotEqual(token, newToken);
        Assert.Equal(3, rotated.GetProperty("revision").GetInt32());
        Assert.NotEqual(JsonValueKind.Null, rotated.GetProperty("rotatedAtUtc").ValueKind);

        var links = await _factory.LinksAsync();
        Assert.Equal(2, links.Count);
        Assert.All(links, link => Assert.Equal(_factory.TradingBusinessId, link.BusinessId));
        Assert.Null(links[0].Token);
        Assert.NotNull(links[0].RetiredAtUtc);
        Assert.Equal((newToken, 3, (DateTime?)null), (links[1].Token, links[1].Revision, links[1].RetiredAtUtc));
    }

    /// <summary>
    /// Another business's machine id answers <c>404</c> on every route, exactly like the other
    /// local-machine routes, and the other business's link is left exactly as it was.
    /// </summary>
    [Fact]
    public async Task Another_businesss_machine_is_not_found_on_every_route_and_nothing_changes()
    {
        var foreignMachine = await _factory.SeedMachineAsync(_factory.OtherBusinessId, "Their lobby");
        await _factory.SeedLinkAsync(_factory.OtherBusinessId, foreignMachine, "Their lobby");
        var before = await _factory.LinkSnapshotAsync();
        var client = _factory.Authenticated(ApiFactory.TradingOperatorObjectId);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(LinkRoute(foreignMachine))).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.PutAsync(LinkRoute(foreignMachine), Body(new { publicLabel = "Mine now", expectedRevision = 1 }))).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.PostAsync($"{LinkRoute(foreignMachine)}/disable", Body(new { expectedRevision = 1 }))).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.PostAsync($"{LinkRoute(foreignMachine)}/rotate", Body(new { expectedRevision = 1 }))).StatusCode);

        Assert.Equal(before, await _factory.LinkSnapshotAsync());
    }

    /// <summary>
    /// A write presenting a revision another change has since replaced is a <c>409</c> carrying the
    /// current link, and writes nothing: the winner's label, state and revision stay as they were.
    /// </summary>
    [Fact]
    public async Task A_stale_revision_is_a_conflict_with_the_current_link_and_writes_nothing()
    {
        var machineId = await _factory.SeedMachineAsync(_factory.TradingBusinessId, "Gym foyer");
        var operatorClient = _factory.Authenticated(ApiFactory.TradingOperatorObjectId);
        var ownerClient = _factory.Authenticated(SuperAdminBusinessesApiFactory.TradingOwnerObjectId);

        await JsonAsync(
            await operatorClient.PutAsync(LinkRoute(machineId), Body(new { publicLabel = "Gym foyer", expectedRevision = (int?)null })),
            HttpStatusCode.OK);
        // Both read revision 1; the Owner's change lands first.
        await JsonAsync(
            await ownerClient.PutAsync(LinkRoute(machineId), Body(new { publicLabel = "Gym foyer, level 2", expectedRevision = 1 })),
            HttpStatusCode.OK);
        var before = await _factory.LinkSnapshotAsync();

        var staleLabel = await operatorClient.PutAsync(
            LinkRoute(machineId), Body(new { publicLabel = "Overwritten", expectedRevision = 1 }));
        var staleDisable = await operatorClient.PostAsync(
            $"{LinkRoute(machineId)}/disable", Body(new { expectedRevision = 1 }));
        var staleRotate = await operatorClient.PostAsync(
            $"{LinkRoute(machineId)}/rotate", Body(new { expectedRevision = 1 }));
        var staleCreate = await operatorClient.PutAsync(
            LinkRoute(machineId), Body(new { publicLabel = "Second create", expectedRevision = (int?)null }));

        foreach (var response in new[] { staleLabel, staleDisable, staleRotate, staleCreate })
        {
            var problem = await JsonAsync(response, HttpStatusCode.Conflict);
            var current = problem.GetProperty("current");
            Assert.Equal(2, current.GetProperty("revision").GetInt32());
            Assert.Equal("Gym foyer, level 2", current.GetProperty("publicLabel").GetString());
        }

        Assert.Equal(before, await _factory.LinkSnapshotAsync());
    }

    /// <summary>
    /// A Super Admin in a read-only support session for the business may read the machine's link,
    /// and every write is refused by the central method rule with the support session's own code,
    /// before the store is reached.
    /// </summary>
    [Fact]
    public async Task A_support_session_can_read_the_link_and_every_write_is_refused()
    {
        var machineId = await _factory.SeedMachineAsync(_factory.TradingBusinessId, "Gym foyer");
        await _factory.SeedLinkAsync(_factory.TradingBusinessId, machineId, "Gym foyer");
        var before = await _factory.LinkSnapshotAsync();
        var client = await _factory.InSupportSessionAsync();

        var read = await JsonAsync(await client.GetAsync(LinkRoute(machineId)), HttpStatusCode.OK);
        Assert.Equal("Gym foyer", read.GetProperty("publicLabel").GetString());

        foreach (var response in await WritesAsync(client, machineId))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(SupportSessionErrorCodes.ReadOnly, await CodeAsync(response));
        }

        Assert.Equal(before, await _factory.LinkSnapshotAsync());
    }

    /// <summary>
    /// A Super Admin previewing a role of their own business may read the link (both roles hold
    /// <c>Inventory.Operate</c>), and every write is refused as read-only by the preview's central
    /// method rule - including under the Owner preview, which on its own could write.
    /// </summary>
    [Theory]
    [InlineData("Operator")]
    [InlineData("Owner")]
    public async Task A_role_preview_can_read_the_link_and_every_write_is_refused(string role)
    {
        var machineId = await _factory.SeedMachineAsync(_factory.AdminBusinessId, "Admin lobby");
        await _factory.SeedLinkAsync(_factory.AdminBusinessId, machineId, "Admin lobby");
        var before = await _factory.LinkSnapshotAsync();
        var client = _factory.Previewing(role);

        var read = await JsonAsync(await client.GetAsync(LinkRoute(machineId)), HttpStatusCode.OK);
        Assert.Equal("Admin lobby", read.GetProperty("publicLabel").GetString());

        foreach (var response in await WritesAsync(client, machineId))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(RolePreviewErrorCodes.ReadOnly, await CodeAsync(response));
        }

        Assert.Equal(before, await _factory.LinkSnapshotAsync());
    }

    /// <summary>
    /// The control for the preview case: the same administrator without the header is an Owner of
    /// that business and really could have written, so the preview is what refused them.
    /// </summary>
    [Fact]
    public async Task Without_a_preview_the_same_administrator_may_write()
    {
        var machineId = await _factory.SeedMachineAsync(_factory.AdminBusinessId, "Admin lobby");
        await _factory.SeedLinkAsync(_factory.AdminBusinessId, machineId, "Admin lobby");

        var response = await _factory.AsAdministrator()
            .PostAsync($"{LinkRoute(machineId)}/disable", Body(new { expectedRevision = 1 }));

        var body = await JsonAsync(response, HttpStatusCode.OK);
        Assert.Equal("Disabled", body.GetProperty("state").GetString());
    }

    /// <summary>A caller with no membership of any business, and an anonymous caller, reach nothing.</summary>
    [Fact]
    public async Task An_anonymous_caller_and_a_stranger_are_refused()
    {
        var machineId = await _factory.SeedMachineAsync(_factory.TradingBusinessId, "Gym foyer");

        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync(LinkRoute(machineId))).StatusCode);
        var stranger = await _factory.Authenticated(SuperAdminBusinessesApiFactory.StrangerObjectId)
            .PutAsync(LinkRoute(machineId), Body(new { publicLabel = "Mine", expectedRevision = (int?)null }));
        Assert.Equal(HttpStatusCode.Forbidden, stranger.StatusCode);
        Assert.Empty(await _factory.LinksAsync());
    }

    private static async Task<HttpResponseMessage[]> WritesAsync(HttpClient client, long machineId) =>
    [
        await client.PutAsync(LinkRoute(machineId), Body(new { publicLabel = "Changed", expectedRevision = 1 })),
        await client.PostAsync($"{LinkRoute(machineId)}/disable", Body(new { expectedRevision = 1 })),
        await client.PostAsync($"{LinkRoute(machineId)}/rotate", Body(new { expectedRevision = 1 })),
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
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        using var json = JsonDocument.Parse(body);
        return json.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>
    /// The Super Admin host of issue #550 with what these routes need: an Operator of the trading
    /// business, a second business of somebody else's, and the administrator's own business (with
    /// their Owner membership) for the role preview, whose base must be a business they belong to.
    /// </summary>
    public sealed class ApiFactory : SuperAdminBusinessesApiFactory
    {
        public const string TradingOperatorObjectId = "55555555-5555-5555-5555-555555555555";
        public const string SessionId = "the-feedback-link-support-session-id";

        private static readonly DateTime SeededAt = new(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc);

        public int AdminBusinessId { get; private set; }

        public int OtherBusinessId { get; private set; }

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

        public async Task<long> SeedMachineAsync(int businessId, string name)
        {
            await using var db = Database();
            var machine = new LocalMachine { BusinessId = businessId, Name = name, IsActive = true };
            db.Machines.Add(machine);
            await db.SaveChangesAsync();
            return machine.Id;
        }

        /// <summary>One enabled link at revision 1, stored as an enable through the API would store it.</summary>
        public async Task SeedLinkAsync(int businessId, long machineId, string label)
        {
            var token = Inventory.Domain.Machines.MachineFeedbackLinkPolicy.NewToken();
            await using var db = Database();
            db.MachineFeedbackLinks.Add(new MachineFeedbackLink
            {
                BusinessId = businessId,
                MachineId = machineId,
                Token = token,
                TokenHash = Inventory.Domain.Machines.MachineFeedbackLinkPolicy.HashToken(token),
                PublicLabel = label,
                IsEnabled = true,
                Revision = 1,
                CreatedAtUtc = SeededAt,
                ChangedAtUtc = SeededAt,
                ChangedByDirectoryTenantId = DirectoryTenantId,
                ChangedByObjectId = TradingOwnerObjectId,
            });
            await db.SaveChangesAsync();
        }

        public async Task<List<MachineFeedbackLink>> LinksAsync()
        {
            await using var db = Database();
            return await db.MachineFeedbackLinks.AsNoTracking().OrderBy(link => link.Id).ToListAsync();
        }

        /// <summary>Every stored column of every link, as one comparable string.</summary>
        public async Task<string> LinkSnapshotAsync() =>
            string.Join(
                Environment.NewLine,
                (await LinksAsync()).Select(link =>
                    $"{link.Id}|{link.BusinessId}|{link.MachineId}|{link.Token}|{link.TokenHash}|{link.PublicLabel}|" +
                    $"{link.IsEnabled}|{link.Revision}|{link.CreatedAtUtc:O}|{link.RotatedAtUtc:O}|{link.DisabledAtUtc:O}|" +
                    $"{link.ChangedAtUtc:O}|{link.RetiredAtUtc:O}|{link.ChangedByDirectoryTenantId}|{link.ChangedByObjectId}"));

        public new async Task ResetAsync()
        {
            // Before the base reset, which deletes the businesses: links and machines belong to one.
            await using (var db = Database())
            {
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

            ClearLog();
        }
    }
}
