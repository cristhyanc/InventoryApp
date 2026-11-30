using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Inventory.Domain.Nayax;
using Inventory.Domain.Providers;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace InventoryApi.Tests.Controllers;

/// <summary>
/// The published surface of the Dashboard's sales history reminder (issue #1354), through the real
/// request pipeline: authentication, the required scope, the <c>Imports.Run</c> capability policy,
/// <c>BusinessScopeMiddleware</c>, the controller, the Application use cases and relational SQLite
/// with the real migration history - which is also what proves the new migration applies.
///
/// <para>Each case builds its own host, because "Don't remind me" changes the state every other
/// case reads. The rules behind <c>shown</c>, the set-once writes and the support-session refusal
/// are asserted in <c>InventoryApi.Tests.Application.Imports.SalesHistoryReminderTests</c>.</para>
/// </summary>
public sealed class SalesHistoryReminderApiTests
{
    private const string Uri = "/api/imports/sales-history-reminder";
    private const string DismissUri = "/api/imports/sales-history-reminder/dismiss";

    /// <summary>An Operator may not run the import, so both endpoints refuse them with a 403.</summary>
    [Fact]
    public async Task An_operator_is_refused_both_endpoints()
    {
        await using var factory = new ApiFactory();
        await factory.SeedAsync();
        var client = factory.Authenticated(ApiFactory.OperatorObjectId);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Uri)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(DismissUri, null)).StatusCode);
        Assert.Null(await factory.DismissedAtAsync());
    }

    /// <summary>
    /// A Manager and an Owner of a connected business with neither fact are told the reminder is
    /// eligible, in exactly the published shape. Another business's recorded facts - seeded on
    /// business 2 - never reach the answer.
    /// </summary>
    [Theory]
    [InlineData(ApiFactory.ManagerObjectId)]
    [InlineData(ApiFactory.OwnerObjectId)]
    public async Task A_manager_and_an_owner_are_told_the_reminder_is_shown(string objectId)
    {
        await using var factory = new ApiFactory();
        await factory.SeedAsync();

        var body = await BodyAsync(factory, objectId);

        Assert.Equal(
            ["dismissedAtUtc", "dismissedBy", "firstSalesImportAtUtc", "firstSalesImportBy", "shown"],
            Properties(body));
        Assert.True(body.GetProperty("shown").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("firstSalesImportAtUtc").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("firstSalesImportBy").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("dismissedAtUtc").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("dismissedBy").ValueKind);
    }

    /// <summary>
    /// "Don't remind me" from a Manager dismisses it for the whole business: the Owner's next read
    /// says it is no longer shown, and a repeat dismissal is still a success.
    /// </summary>
    [Fact]
    public async Task A_dismissal_hides_it_for_every_member_and_a_repeat_succeeds()
    {
        await using var factory = new ApiFactory();
        await factory.SeedAsync();

        var dismissed = await factory.Authenticated(ApiFactory.ManagerObjectId).PostAsync(DismissUri, null);
        Assert.Equal(HttpStatusCode.NoContent, dismissed.StatusCode);
        var recorded = await factory.DismissedAtAsync();
        Assert.NotNull(recorded);

        var body = await BodyAsync(factory, ApiFactory.OwnerObjectId);
        Assert.False(body.GetProperty("shown").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, body.GetProperty("dismissedAtUtc").ValueKind);

        // Who dismissed it is part of the answer: the Manager, as the membership records them.
        var dismissedBy = body.GetProperty("dismissedBy");
        Assert.Equal(["directoryTenantId", "objectId"], Properties(dismissedBy));
        Assert.Equal(
            ApiFactory.DirectoryTenantId,
            dismissedBy.GetProperty("directoryTenantId").GetString(),
            StringComparer.OrdinalIgnoreCase);
        Assert.Equal(
            ApiFactory.ManagerObjectId,
            dismissedBy.GetProperty("objectId").GetString(),
            StringComparer.OrdinalIgnoreCase);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("firstSalesImportBy").ValueKind);

        var again = await factory.Authenticated(ApiFactory.OwnerObjectId).PostAsync(DismissUri, null);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(recorded, await factory.DismissedAtAsync());
        Assert.Equal(ApiFactory.ManagerObjectId.ToUpperInvariant(), await factory.DismissedByAsync());
    }

    /// <summary>An anonymous request never reaches either use case.</summary>
    [Fact]
    public async Task An_anonymous_request_is_unauthorized()
    {
        await using var factory = new ApiFactory();
        await factory.SeedAsync();
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Uri)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync(DismissUri, null)).StatusCode);
    }

    private static async Task<JsonElement> BodyAsync(ApiFactory factory, string objectId)
    {
        var response = await factory.Authenticated(objectId).GetAsync(Uri);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }

    private static string[] Properties(JsonElement element) =>
        [.. element.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)];

    private sealed class ApiFactory : WebApplicationFactory<Program>
    {
        public const string DirectoryTenantId = "77777777-7777-7777-7777-777777777777";
        public const string OwnerObjectId = "11111111-1111-1111-1111-111111111111";
        public const string ManagerObjectId = "22222222-2222-2222-2222-222222222222";
        public const string OperatorObjectId = "33333333-3333-3333-3333-333333333333";

        private const int BusinessId = 1;

        private const int OtherBusinessId = 2;

        private static readonly DateTime CreatedAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private readonly SqliteConnection _connection = new("Data Source=:memory:");

        public ApiFactory() => _connection.Open();

        private AppDbContext Database()
        {
            _ = Services;
            return TestAppDbContext.Unrestricted(
                new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        }

        public HttpClient Authenticated(string objectId)
        {
            var client = CreateClient();
            client.DefaultRequestHeaders.Add(TestActorAuthenticationHandler.DirectoryTenantIdHeader, DirectoryTenantId);
            client.DefaultRequestHeaders.Add(TestActorAuthenticationHandler.ObjectIdHeader, objectId);
            client.DefaultRequestHeaders.Add(TestActorAuthenticationHandler.ScopeHeader, "access_as_user");
            return client;
        }

        /// <summary>One connected business and the three roles.</summary>
        public async Task SeedAsync()
        {
            await using var db = Database();

            db.Businesses.Add(new Business
            {
                Id = BusinessId,
                Name = "Vending Co",
                TimeZoneId = "Australia/Sydney",
                Status = BusinessStatus.Active,
                SalesProvider = ExternalProvider.Nayax,
                CreatedAtUtc = CreatedAt,
            });

            // Another business with both facts recorded: nothing of it may reach business 1's answer.
            db.Businesses.Add(new Business
            {
                Id = OtherBusinessId,
                Name = "Other Vending Co",
                TimeZoneId = "Australia/Sydney",
                Status = BusinessStatus.Active,
                CreatedAtUtc = CreatedAt,
                FirstSalesImportAtUtc = CreatedAt,
                FirstSalesImportByDirectoryTenantId = "99999999-9999-9999-9999-999999999999",
                FirstSalesImportByObjectId = "99999999-0000-0000-0000-000000000001",
                SalesImportReminderDismissedAtUtc = CreatedAt,
                SalesImportReminderDismissedByDirectoryTenantId = "99999999-9999-9999-9999-999999999999",
                SalesImportReminderDismissedByObjectId = "99999999-0000-0000-0000-000000000002",
            });

            db.BusinessMemberships.AddRange(
                Membership(OwnerObjectId, BusinessRole.Owner),
                Membership(ManagerObjectId, BusinessRole.Manager),
                Membership(OperatorObjectId, BusinessRole.Operator));

            // FindAsync reads the connection without its token, so the ciphertext is never opened.
            db.BusinessNayaxConnections.Add(new BusinessNayaxConnection
            {
                BusinessId = BusinessId,
                OperatorId = "fictional-operator",
                AccessTokenCiphertext = "not-a-real-ciphertext",
                EncryptionKeyId = "fictional-key",
                Status = NayaxConnectionStatus.Ready,
                CredentialRevision = 1,
                UpdatedAtUtc = CreatedAt,
            });

            await db.SaveChangesAsync();
        }

        public async Task<DateTime?> DismissedAtAsync()
        {
            await using var db = Database();
            return await db.Businesses.AsNoTracking()
                .Where(business => business.Id == BusinessId)
                .Select(business => business.SalesImportReminderDismissedAtUtc)
                .SingleAsync();
        }

        public async Task<string?> DismissedByAsync()
        {
            await using var db = Database();
            return await db.Businesses.AsNoTracking()
                .Where(business => business.Id == BusinessId)
                .Select(business => business.SalesImportReminderDismissedByObjectId)
                .SingleAsync();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // Testing applies pending migrations at startup, so the schema under these tests is the
            // migration history rather than a model snapshot.
            builder.UseEnvironment("Testing");

            builder.ConfigureServices(services =>
            {
                var dbContextOptions = services.SingleOrDefault(
                    d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
                if (dbContextOptions is not null)
                {
                    services.Remove(dbContextOptions);
                }

                services.AddDbContext<AppDbContext>(options => options.UseSqlite(_connection));
            });

            builder.ConfigureTestServices(services =>
                services.AddAuthentication(TestActorAuthenticationHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestActorAuthenticationHandler>(
                        TestActorAuthenticationHandler.SchemeName, _ => { }));
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _connection.Dispose();
            }
        }

        private static BusinessMembership Membership(string objectId, BusinessRole role) =>
            new()
            {
                BusinessId = BusinessId,
                DirectoryTenantId = DirectoryTenantId,
                ObjectId = objectId,
                Role = role,
                IsActive = true,
                CreatedAtUtc = CreatedAt,
                StatusChangedAtUtc = CreatedAt,
            };

        /// <summary>
        /// Stands in for Entra: the caller's <c>(tid, oid)</c> pair and delegated scope come from
        /// request headers, so membership resolution, the scope requirement and the capability policy
        /// are exercised exactly as they are in production without a real token.
        /// </summary>
        private sealed class TestActorAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
        {
            public const string SchemeName = "TestActor";
            public const string DirectoryTenantIdHeader = "X-Test-Directory-Tenant-Id";
            public const string ObjectIdHeader = "X-Test-Object-Id";
            public const string ScopeHeader = "X-Test-Scope";

            public TestActorAuthenticationHandler(
                IOptionsMonitor<AuthenticationSchemeOptions> options,
                ILoggerFactory logger,
                UrlEncoder encoder)
                : base(options, logger, encoder)
            {
            }

            protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            {
                var tenantId = Request.Headers[DirectoryTenantIdHeader].ToString();
                var objectId = Request.Headers[ObjectIdHeader].ToString();
                if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(objectId))
                {
                    return Task.FromResult(AuthenticateResult.NoResult());
                }

                var claims = new List<Claim>
                {
                    new("tid", tenantId),
                    new("oid", objectId),
                };

                var scope = Request.Headers[ScopeHeader].ToString();
                if (!string.IsNullOrWhiteSpace(scope))
                {
                    claims.Add(new Claim("scp", scope));
                }

                var identity = new ClaimsIdentity(claims, SchemeName);
                return Task.FromResult(AuthenticateResult.Success(
                    new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
            }
        }
    }
}
