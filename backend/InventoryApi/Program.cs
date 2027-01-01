using Microsoft.EntityFrameworkCore;
using Inventory.Application;
using Inventory.Application.Access;
using Inventory.Application.Commissions;
using Inventory.Application.ConnectedMachines;
using Inventory.Application.Imports;
using Inventory.Application.Maintenance;
using Inventory.Application.Feedback.Public;
using Inventory.Application.Feedback.Retention;
using Inventory.Application.Machines.FeedbackLinks;
using Inventory.Application.Members;
using Inventory.Application.Nayax;
using Inventory.Application.NayaxReconciliation;
using Inventory.Application.NayaxSqs;
using Inventory.Application.Onboarding;
using Inventory.Application.Tenancy;
using Inventory.Application.Time;
using Inventory.Infrastructure;
using Inventory.Infrastructure.Documents;
using Inventory.Infrastructure.Feedback;
using Inventory.Infrastructure.Imports;
using Inventory.Infrastructure.Nayax;
using Inventory.Infrastructure.NayaxReconciliation;
using Inventory.Infrastructure.NayaxSqs;
using Inventory.Infrastructure.ReceiptScanning;
using Inventory.Application.Businesses;
using Inventory.Application.Products;
using InventoryApi.Adapters.Businesses;
using InventoryApi.Adapters.Commissions;
using InventoryApi.Adapters.Feedback;
using InventoryApi.Adapters.FeedbackRetention;
using InventoryApi.Adapters.Machines;
using InventoryApi.Adapters.Mapping;
using InventoryApi.Adapters.Members;
using InventoryApi.Adapters.Nayax;
using InventoryApi.Adapters.NayaxReconciliation;
using InventoryApi.Adapters.NayaxSqs;
using InventoryApi.Adapters.Onboarding;
using InventoryApi.Adapters.PlatformAdmin;
using InventoryApi.Adapters.PlatformDiagnostics;
using InventoryApi.Adapters.Products;
using InventoryApi.Adapters.ReimbursementImport;
using InventoryApi.Adapters.SalesHistoryImport;
using InventoryApi.Adapters.Subscriptions;
using Inventory.Application.Subscriptions;
using Inventory.Application.PlatformAdmin;
using Inventory.Application.PlatformNayaxSqs;
using Inventory.Application.PlatformOptions;
using Inventory.Application.PlatformPlans;
using Inventory.Application.SupportSessions;
using InventoryApi.Bootstrap;
using InventoryApi.Auth;
using InventoryApi.Auth.E2ETesting;
using InventoryApi.Auth.ExternalIdentity;
using InventoryApi.Auth.PlatformAdmin;
using InventoryApi.Auth.PriceCollector;
using InventoryApi.Adapters.PriceCatalogue;
using Inventory.Application.PriceCatalogue;
using Inventory.Application.PlatformDiagnostics;
using Inventory.Infrastructure.PlatformDiagnostics;
using Microsoft.AspNetCore.Authorization;
using Inventory.Infrastructure.Data;
using InventoryApi.Http;
using InventoryApi.Http.HealthChecks;
using InventoryApi.Observability;
using InventoryApi.Swagger;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

// The business bootstrap is a separate, human-invoked path (issue #64, checkpoint 3). It is
// checked before the web host is built so that starting the API and backfilling ownership can
// never be the same action: a deployment starts the API and does not reach this branch.
if (BusinessBootstrapCommand.Matches(args))
{
    return await BusinessBootstrapCommand.RunAsync(args, CancellationToken.None);
}

// This explicit command is for diagnostics and manual use ahead of a deployment window. Normal
// startup below still applies pending migrations itself in Development, Testing and Production
// (issue #201), failing closed in Production rather than serving requests against a mismatched schema.
if (DatabaseMigrationCommand.Matches(args))
{
    return await DatabaseMigrationCommand.RunAsync(args, CancellationToken.None);
}

// Copying stored documents to Azure Blob storage is the third human-invoked command (issue #39,
// checkpoint 3). It reads every business's records and writes to a storage account, so it is
// never something the web host does on the way up: reaching this branch means the process was
// started to migrate documents and will exit when it has.
if (DocumentMigrationCommand.Matches(args))
{
    return await DocumentMigrationCommand.RunAsync(args, CancellationToken.None);
}

// Moving the globally configured Nayax operator id and token into the existing business's own
// encrypted record is the fourth human-invoked command (issue #519, a slice of #500). It writes a
// production credential, so it is never something the web host does on the way up: reaching this
// branch means the process was started to migrate that credential and will exit when it has.
if (NayaxConnectionMigrationCommand.Matches(args))
{
    return await NayaxConnectionMigrationCommand.RunAsync(args, CancellationToken.None);
}

// Deciding which local product a stored sale belongs to is the fifth human-invoked command (issue
// #758). It is how an operator settles a sale the release's migration refused to guess at - a
// conflicting one, or one no unambiguous name covered - and it applies no migration, so it can be
// run while startup is refusing to come up over exactly those sales.
if (NayaxSaleProductResolutionCommand.Matches(args))
{
    return await NayaxSaleProductResolutionCommand.RunAsync(args, CancellationToken.None);
}

// Granting every established business its grandfathered plan is the sixth human-invoked command
// (issue #966). It is what a person runs before plan enforcement is switched on: it fixes the
// cutoff, grants the businesses that were already trading, and records the completion marker
// enforcement waits for. It applies no migration and writes no business's data beyond that one
// grant, and reaching this branch means the process was started to grandfather plans and will exit
// when it has.
if (BusinessPlanGrandfatheringCommand.Matches(args))
{
    return await BusinessPlanGrandfatheringCommand.RunAsync(args, CancellationToken.None);
}

// Reconciling stored attachment files against the records that refer to them is the seventh
// human-invoked command (issue #968). A document's bytes live outside the database, so the two can
// drift in three ways the application cannot see from inside; this is the operator's read of that,
// and it never deletes a file - an apply fills in sizes that were never recorded and nothing else.
if (AttachmentStorageReconciliationCommand.Matches(args))
{
    return await AttachmentStorageReconciliationCommand.RunAsync(args, CancellationToken.None);
}

// Counting each counted business's connected machines is the eighth, and the first that a schedule
// rather than a person normally starts (issue #978). It is the daily job of that issue: one bounded
// pass that records today's snapshot for every business whose plan has its machines counted and that
// has not been counted yet today. It applies no migration, writes nothing but append-only evidence,
// and is safe to run twice - the second run records nothing.
if (ConnectedMachineSnapshotCommand.Matches(args))
{
    return await ConnectedMachineSnapshotCommand.RunAsync(args, CancellationToken.None);
}

// Taking a verified snapshot is likewise a deliberate, human- or scheduler-invoked command, not
// something normal startup performs (issue #331). It is callable manually for one-off
// verification and by the scheduled backup job (issue #333) against the same configured database.
if (BackupDatabaseCommand.Matches(args))
{
    return await BackupDatabaseCommand.RunAsync(args, CancellationToken.None);
}

var builder = WebApplication.CreateBuilder(args);

// Error observability (issue #165). Registered before anything else is built so that startup,
// requests, dependencies, metrics and ILogger logs are all instrumented, and only when
// APPLICATIONINSIGHTS_CONNECTION_STRING is configured - with no connection string nothing is
// registered and the API starts exactly as it did before, which is what Development and the test
// suite rely on. See InventoryApi.Observability.ObservabilityServiceCollectionExtensions and
// README.md § Observability and error diagnostics.
builder.Services.AddInventoryApiTelemetry(builder.Configuration);

// Authentication (issue #38, extended by issue #46). Every environment except the dedicated
// end-to-end testing host registers exactly the real Microsoft Entra JwtBearer scheme this line
// always registered; that host, and only that host, registers the synthetic E2E test scheme
// instead. The decision is made from the hosting environment before any request exists and
// cannot be influenced by request input - see InventoryApi.Auth.E2ETesting.
builder.Services.AddInventoryApiAuthentication(builder.Configuration, builder.Environment);

// Authorization (issues #336 and #525). The default policy is unchanged - every business controller
// keeps [Authorize] plus [RequiredScope("access_as_user")] - and two families of named policy are
// added on top of it.
//
// The platform diagnostics policy (issue #336) is satisfied only by the separately configured Entra
// (tid, oid) pair below, never by a business role, a membership row or anything a request supplies.
// With nothing configured, which is the shipped state, the policy denies everyone.
//
// The capability policies (issue #525) are one per declared Capability, named after the published
// capability name and answered by BusinessCapabilityAuthorizationHandler from the single role →
// capability table of issue #521. They are registered for every capability, including the ones no
// endpoint declares yet, so an endpoint can only ever reference a policy that exists. Neither
// family grants anything the other decides: a capability policy holds no platform-admin
// requirement, and PlatformAdminPolicy grants no business capability.
var configuredPlatformAdmin = ConfiguredPlatformAdmin.From(
    builder.Configuration.GetSection(PlatformAdminOptions.SectionName).Get<PlatformAdminOptions>());

builder.Services.AddSingleton(configuredPlatformAdmin);
builder.Services.AddScoped<IAuthorizationHandler, PlatformAdminAuthorizationHandler>();
builder.Services.AddScoped<IAuthorizationHandler, BusinessCapabilityAuthorizationHandler>();

// The price collector policy (issue #924). It is satisfied only by an app-only token carrying the
// PriceCollector.Run application role, no delegated scope at all, the configured collector tenant
// and the configured collector application - never by a business role, a membership row, a support
// session or anything else a request supplies. With the collector unconfigured, which is the shipped
// state, it denies everyone. The decision it reads was made in AddInventoryApiAuthentication above,
// from configuration, before any request existed.
builder.Services.AddScoped<IAuthorizationHandler, PriceCollectorAuthorizationHandler>();

// Gives the two support-session authorization refusals a body carrying their stable code (issue
// #551), and leaves every other authorization failure exactly as the framework answers it - a bare
// 403 that tells a caller nothing about the role matrix. A singleton, because it holds no
// per-request state and delegates to the framework's own stateless default.
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, SupportSessionAuthorizationResultHandler>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(PlatformAdminPolicy.Name, policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.AddRequirements(new PlatformAdminRequirement());
    });

    options.AddPolicy(PriceCollectorPolicy.Name, policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.AddRequirements(new PriceCollectorRequirement());
    });

    foreach (var capability in Capabilities.All)
    {
        options.AddPolicy(CapabilityPolicy.Name(capability), policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.AddRequirements(new BusinessCapabilityRequirement(capability));
        });
    }
});

// Required by EntraActorIdentityAccessor, which reads the current request's ClaimsPrincipal.
builder.Services.AddHttpContextAccessor();

builder.Services.AddControllers();
builder.Services.AddApplicationServices();
builder.Services.AddInfrastructureServices();

// Liveness/readiness health checks (issue #164). Liveness maps no checks at all - it only proves
// the process can answer HTTP requests. Readiness runs only checks tagged "ready": today that is
// database connectivity, the one dependency without which the API cannot serve normal requests.
// Nayax and Entra ID are deliberately excluded from both - an outage in either external system
// must not make the Inventory API report unhealthy.
builder.Services.AddHealthChecks()
    .AddCheck<AppDbContextHealthCheck>("database", tags: new[] { "ready" });

// Issue #1308 (audit OPS-04, #1228/#1231): the build's commit for the health endpoints'
// X-Build-Sha header. Reading BuildMetadata.BuildSha here is the one read of the assembly, and it
// happens during startup rather than on the first probe; BuildShaHeaderMiddleware below takes the
// value from this registration. A build with no git revision to stamp reports "unknown".
builder.Services.AddSingleton(new BuildShaSource(BuildMetadata.BuildSha));

// Uploaded business documents (issue #39). The composition root is the only place that knows
// the host's content and web roots and reads configuration: the Application layer sees the
// IDocumentStorage port and the Infrastructure adapters see plain paths and settings, so
// neither depends on IWebHostEnvironment or IConfiguration.
//
// DocumentStorage:Provider selects the implementation - FileSystem (the default, and what every
// environment ran before this setting existed) or AzureBlob, which keys documents by the trusted
// current business. An invalid or incomplete AzureBlob configuration fails startup here rather
// than falling back to the local disk. The filesystem implementation stays registered as a
// concrete type under either provider, because documents already written to disk must remain
// readable.
builder.Services.AddDocumentStorage(
    builder.Configuration.GetSection(DocumentStorageOptions.SectionName).Get<DocumentStorageOptions>()
        ?? new DocumentStorageOptions(),
    new FileSystemDocumentStorageOptions
    {
        ContentRootPath = builder.Environment.ContentRootPath,
        WebRootPath = builder.Environment.WebRootPath,
    });

// Controlled RFC 7807 responses for Nayax upstream failures, and for the current business's own
// Nayax connection being unusable (issue #520).
builder.Services.AddProblemDetails();
// The two support-session refusals that are raised rather than decided (issue #551): a write that
// reached the persistence boundary or document storage, and a Nayax call whose credentials were
// never resolved. Registered first because it claims only its own two Application-owned types.
builder.Services.AddExceptionHandler<SupportSessionExceptionHandler>();
builder.Services.AddExceptionHandler<NayaxConnectionExceptionHandler>();
builder.Services.AddExceptionHandler<NayaxUpstreamExceptionHandler>();
// A business whose stored time zone cannot be resolved (issue #499): still a 500, but with the
// stable code that tells it apart from an anonymous server fault (issue #681).
builder.Services.AddExceptionHandler<BusinessTimeZoneExceptionHandler>();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddInventoryApiSwagger();

var databaseConnectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=inventory.db";

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseSqlite(databaseConnectionString);
});

// The platform diagnostics read path (issue #336). The composition root hands the adapter the same
// configured data source AppDbContext uses; the adapter forces the connection open read-only and
// installs the SQLite protections, so no setting here can widen what it may read. The limits are
// the hard maxima - PlatformDiagnosticsQueryLimits.Create can only tighten them - and the audit
// port is satisfied by the ILogger adapter, which is in this layer because the audit event carries
// the request's correlation id.
builder.Services.AddPlatformDiagnostics(new SqliteDiagnosticsOptions
{
    ConnectionString = databaseConnectionString,
});

builder.Services.AddScoped<IPlatformDiagnosticsAudit, LoggingPlatformDiagnosticsAudit>();

// The member management audit trail (issue #533), on the same terms as the diagnostics one above:
// a structured log event at the boundary, which is the only layer that knows the request's
// correlation id, and never a row in the database the change was made in.
builder.Services.AddScoped<IMemberManagementAudit, LoggingMemberManagementAudit>();
// The invite audit trail (issue #531), on exactly the same terms. It is a separate port from the
// member one above because an invite change is a different event with different fields - and
// because neither entry type has a field for the invite token, which is what keeps the secret out
// of the audit trail structurally rather than by a sink's discretion.
builder.Services.AddScoped<IMemberInviteAudit, LoggingMemberInviteAudit>();
// The machine feedback link audit trail (issue #1411), on the same terms: the entry type has no
// field for the token or the public label.
builder.Services.AddScoped<IMachineFeedbackLinkAudit, LoggingMachineFeedbackLinkAudit>();
// The anonymous customer feedback trail (issue #1425), on the same terms: the entry type has no
// field for the token, the message, the product name, the selection code, the reply email or the
// client address, so none of them can reach the log by a sink's discretion.
builder.Services.AddScoped<IPublicFeedbackAudit, LoggingPublicFeedbackAudit>();
// The Owner's business-settings audit trail (issue #548). The port is satisfied in this layer for
// the reason the diagnostics audit's is: the event carries the request's correlation id, which is a
// transport fact. The event names the fields that changed and never a value - see
// LoggingBusinessSettingsAudit.
builder.Services.AddScoped<IBusinessSettingsAudit, LoggingBusinessSettingsAudit>();
// The commission-agreement audit trail (issue #1254), on exactly the same terms. It is a separate
// port because ending an agreement is a different event with different fields - and because its
// entry type has no field for a site name, a commission rate or any money figure, which keeps the
// business's financial configuration out of the audit trail structurally rather than by a sink's
// discretion.
builder.Services.AddScoped<ISiteCommissionAgreementAudit, LoggingSiteCommissionAgreementAudit>();
// The bulk product GST rule audit trail (issue #1076), on exactly the terms the settings one above
// is satisfied: a structured event at the boundary that knows the request's correlation id, and no
// audit table, because this issue authorises no schema change. It is a separate port because
// configuring every unconfigured product's GST rule is a different event with different fields -
// and because its entry type has no field for a product of any kind, which keeps the business's
// catalogue out of the audit trail structurally rather than by a sink's discretion.
builder.Services.AddScoped<IBulkProductGstRuleAudit, LoggingBulkProductGstRuleAudit>();
// The self-service business application audit trail (issue #541), on the same terms again. It is a
// separate port from the three above because an application is a different event with different
// fields - and because its entry type has no field for a business name, a contact address or an
// ABN, which is what keeps a stranger's submitted personal and tax detail out of the audit trail
// structurally rather than by a sink's discretion.
builder.Services.AddScoped<IBusinessApplicationAudit, LoggingBusinessApplicationAudit>();
// The platform business-decision audit trail (issue #544), on the same terms again, and the first
// one about a platform-admin *write*. A separate port from the four above because a decision is a
// different event with different fields - and because its entry type has no field for a business
// name, a contact address, an applicant identity or the rejection reason's text, which is what keeps
// all four out of the audit trail structurally rather than by a sink's discretion.
builder.Services.AddScoped<IPlatformBusinessDecisionAudit, LoggingPlatformBusinessDecisionAudit>();
// The platform business-lifecycle audit trail (issue #545): deactivating a business, reactivating
// it, and releasing one of its members. A separate port again because a lifecycle action records a
// membership id and an invite count and no rejection reason, and because its entry type has no
// field for a name of any kind - not the business's, and not the released member's.
builder.Services.AddScoped<IPlatformBusinessLifecycleAudit, LoggingPlatformBusinessLifecycleAudit>();
// The support-session audit trail (issue #550): one event when a session starts and one per session
// ended. A separate port again, on the same terms as the three above, because a session is a
// different event with different fields - and because this is the one platform trail that carries the
// administrator's typed reason, which is the fact that makes read access to somebody else's business
// reviewable. Its entry type still has no field for a session id, a business name or anybody else's
// identity, which is what keeps all three out of the trail structurally rather than by a sink's
// discretion.
builder.Services.AddScoped<ISupportSessionAudit, LoggingSupportSessionAudit>();
// The platform supplier-preset audit trail (issue #848): one event per committed create or edit. A
// separate port on the same terms as the three above, because it is a different event with different
// fields - and its entry type has no field for the preset's name or its URL, so neither can reach
// the trail by a sink's discretion.
builder.Services.AddScoped<ISupplierPresetAudit, LoggingSupplierPresetAudit>();
// The menu-visibility audit trail (issue #1148, replacing issue #873's option-visibility one): one
// event per committed switch, naming the destination it was about. A separate port again, for the
// same reason - a different event with different fields, and an entry type that has no field for a
// business, a member or anything of theirs, because this setting is about none of them.
builder.Services.AddScoped<IMenuVisibilityAudit, LoggingMenuVisibilityAudit>();
// The price-catalogue review trail (issue #928): one event per committed decision, and a second one
// beside it when a price outside the band was accepted on the reviewer's explicit exception. A
// separate port again, for the same reason as the four above - a different event with different
// fields, and an entry type with no field for a business, a count of businesses, a supplier name, a
// listing title or an accepted price, so none of them can reach the trail by a sink's discretion.
builder.Services.AddScoped<IPriceCatalogueReviewAudit, LoggingPriceCatalogueReviewAudit>();
// The manual plan grant trail (issue #982): one event per committed create, change or end. A
// separate port again, on the same terms - a different event with different fields - and its entry
// type has no field for the administrator's reason text or for any name, so the reason stays in the
// database row the decision wrote in its own transaction and never reaches a log.
builder.Services.AddScoped<IPlatformPlanGrantAudit, LoggingPlatformPlanGrantAudit>();
// The Nayax SQS sender trail (issue #1101): one event per committed recording, change, switch or
// removal. A separate port again, on the same terms, and its entry type has no field for the AWS
// sender id on either side or for any name - so both sides stay in the database row the decision
// wrote in its own transaction and no AWS identifier ever reaches a log.
builder.Services.AddScoped<IPlatformNayaxSqsSenderAudit, LoggingPlatformNayaxSqsSenderAudit>();
// What else happens when a business is deactivated (issue #545's hook point): since issue #550, every
// active support session for that business ends. It is the single registration #545 declared this
// hook for, replaced here rather than by editing that transition - the hook runs inside the
// deactivation's own transaction, so a session ended by a deactivation that rolled back never
// happened and a committed deactivation cannot leave one running. A single registration rather than a
// collection, so "what runs here?" has exactly one answer, visible in this file.
builder.Services.AddScoped<IBusinessDeactivationHook, EndSupportSessionsOnBusinessDeactivation>();

// Whether self-service onboarding is switched on at all (issue #541). Read once here, because only
// the composition root reads configuration, and published as the Application layer's narrow flag
// port so the apply endpoint and GET /api/me/account-state cannot disagree about it. Off unless the
// setting says otherwise - an absent, blank or unparseable value leaves it off - and switching it
// on in production is gated on the human-verified release steps in docs/tenant-rollout.md. A
// singleton, because it is one startup decision rather than a per-request one.
builder.Services.AddSingleton<ISelfServiceOnboardingFlag>(
    new ConfiguredSelfServiceOnboardingFlag(builder.Configuration));

// Whether plan entitlement is enforced at all (issue #966). Read once here for the reason the
// onboarding flag above is - only the composition root reads configuration - and published as the
// Application layer's narrow port so the entitlement GET /api/me/access reports, the startup check
// below and every later enforcement decision cannot disagree about it. Off unless the setting says
// otherwise: an absent, blank or unparseable value leaves it off, and while it is off every business
// is unrestricted. A singleton, because it is one startup decision rather than a per-request one.
builder.Services.AddSingleton<ISubscriptionEnforcementFlag>(
    new ConfiguredSubscriptionEnforcementFlag(builder.Configuration));

// And whether approving a business application also grants that business open-ended Pro for the
// public beta (issue #1258). Read once here for the reason the flag above is, and published as its
// own narrow port because the two settings answer different questions and are switched on at
// different times: the beta grants have to exist before enforcement starts. Off unless the setting
// says otherwise - an absent, blank or unparseable value leaves it off, and false is what is in
// source control - and switching it off again stops new grants only. A singleton, because it is one
// startup decision rather than a per-request one.
builder.Services.AddSingleton<IBetaProGrantOnApprovalFlag>(
    new ConfiguredBetaProGrantOnApprovalFlag(builder.Configuration));

// How long an issued price collector run stays open (issue #924). Read once here, because only the
// composition root reads configuration, and published as the Application layer's narrow port so the
// run that is stored and the expiry the work list publishes cannot disagree. A blank, unparseable or
// out-of-range value falls back to the owner's six-hour default and logs that it did - never to "no
// expiry". A singleton, because it is one startup decision rather than a per-request one.
builder.Services.AddSingleton<IPriceCollectorRunSettings>(serviceProvider =>
    new ConfiguredPriceCollectorRunSettings(
        builder.Configuration,
        serviceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger("InventoryApi.Auth.PriceCollector")));

// The local dev server and the production frontend are fixed; a deployment such as the hosted
// testing environment adds its own frontend's origin with Cors:AdditionalAllowedOrigins, and an
// invalid entry fails startup here. See BrowserClientOrigins.
var browserClientOrigins = BrowserClientOrigins.Resolve(builder.Configuration);

// Which proxies may tell the API the real client address (issue #1425): only X-Forwarded-For, only
// its rightmost entry, and only from loopback or the configured ForwardedHeaders:KnownProxies /
// KnownNetworks. An invalid entry fails startup here. See TrustedForwardedHeaders.
var trustedForwardedHeaders = TrustedForwardedHeaders.Create(builder.Configuration);

builder.Services.AddCors(options =>
{
    options.AddPolicy(BrowserClientOrigins.PolicyName, policy =>
    {
        policy.WithOrigins([.. browserClientOrigins])
              .AllowAnyHeader()
              .AllowAnyMethod()
              // A browser client can read only the response headers a CORS policy exposes, so the
              // reorder-alert listing's additive metadata (issue #726) is listed here. These are the
              // same already-allowed origins and the same already-allowed methods: nothing new may
              // call the API, and the only thing exposed is the mode a response was produced in.
              .WithExposedHeaders(ReorderListingMetadataHeaders.All);
    });
});

// Nayax Lynx HTTP client configuration (issue #49): one typed, validated options contract instead
// of the client separately reading IConfiguration. Since issue #520 the only setting it holds is
// BaseUrl - the operator id and the bearer token are each business's own, resolved per call from
// the current business's stored connection - so no credential is read here and there is nothing to
// fall back to. A missing or non-https BaseUrl fails registration here, at startup, rather than the
// first Nayax call; an operator id or token still in configuration is read only by the human-run
// migrate-nayax-connection command. See Inventory.Infrastructure.Nayax.NayaxLynxConfiguration and
// README.md § Configuration and secrets.
//
// The dedicated end-to-end testing host is the one exception (issue #46): it registers no Nayax
// HTTP client at all, so an E2E run has nothing configured that could reach the live operator
// account, and the workflows that legitimately read the fleet see a business with no machines.
if (E2ETestEnvironment.IsEnabled(builder.Environment))
{
    builder.Services.AddScoped<INayaxLynxClient, E2ETestNayaxLynxClient>();

    // The connected-machine fleet read of issue #978 over that same stub, so this host composes
    // completely and an E2E run counts the fleet it has: none. Outside this host the registration
    // comes from AddNayaxLynxClient, which hands the reader the inner typed client rather than the
    // port it decorates.
    builder.Services.AddScoped<IConnectedMachineFleetReader, NayaxConnectedMachineFleetReader>();

    // The connection-test check runner (issue #536) is the other half of what AddNayaxLynxClient
    // would otherwise register, and NayaxConnectionController's constructor needs it to resolve at
    // all - including for its one read-only status action, which touches no Nayax port itself
    // (issue #1276). Registering no real HTTP client for it here is what keeps this host unable to
    // reach a live operator account with a pasted test pair, same as the fleet client above.
    builder.Services.AddScoped<INayaxConnectionCheckRunner, E2ETestNayaxConnectionCheckRunner>();
}
else
{
    var nayaxLynxOptions = builder.Configuration.GetSection(NayaxLynxOptions.SectionName).Get<NayaxLynxOptions>()
        ?? new NayaxLynxOptions();
    builder.Services.AddNayaxLynxClient(nayaxLynxOptions);
}

// Encryption of each business's own stored Nayax access token (issue #518). Registered for every
// environment, including the E2E host: the keys are secret configuration this root reads, and with
// the section absent the registration is the fail-closed protector, so the API starts normally and
// only storing or reading a per-business token fails - which, since issue #520, is what every
// Nayax call needs, so an environment that uses Nayax must have a key provisioned. See
// Inventory.Infrastructure.Nayax.NayaxTokenProtectionOptions and README.md § Configuration and
// secrets.
//
// The dedicated end-to-end testing host is the one exception, and only when it was given no key:
// it generates one random in-memory key per process, so its fixture can store the synthetic Nayax
// connection the browser suite's connected business needs (see E2ETestNayaxTokenProtection).
builder.Services.AddNayaxTokenProtection(
    E2ETestNayaxTokenProtection.Resolve(
        builder.Configuration.GetSection(NayaxTokenProtectionOptions.SectionName).Get<NayaxTokenProtectionOptions>()
            ?? new NayaxTokenProtectionOptions(),
        builder.Environment));

// Receipt scanning (issue #1163, child of #975). Registered for every environment: with no
// ReceiptScanning:ApiKey the feature is simply off - POST /api/purchases/scan answers 503 and
// nothing leaves the process - which is the shipped state, so deploying without the key is safe.
// The production key is set only after issue #1164's monthly cap is deployed and plan enforcement
// is on (the launch gate recorded on #1163). The key is read here, as every secret is, and is never
// reachable from Inventory.Application or Inventory.Domain. See
// Inventory.Infrastructure.ReceiptScanning.ReceiptScanningOptions and README.md § Receipt scanning.
builder.Services.AddReceiptScanning(
    builder.Configuration.GetSection(ReceiptScanningOptions.SectionName).Get<ReceiptScanningOptions>()
        ?? new ReceiptScanningOptions());

// Tenancy (issue #64). Claims parsing stays at this boundary: EntraActorIdentityAccessor is the
// only implementation of the Application's actor port, and the current-business abstraction
// itself (ICurrentBusinessProvider) is registered by AddApplicationServices().
builder.Services.AddScoped<IAuthenticatedActorAccessor, EntraActorIdentityAccessor>();

// The member's display-only name and email address (issue #524). The accessor is the second, and
// deliberately separate, claims adapter at this boundary: it reads the name and email claims only,
// takes the identity half of its answer from the accessor above so there is one implementation of
// "who is calling", and nothing it returns takes part in an access decision.
builder.Services.AddScoped<IActorProfileAccessor, EntraActorProfileAccessor>();

// Whether this request is inside a support session, and which business it reads (issue #551). The
// implementation is in this layer because joining a session is a transport fact - the session id
// arrives in the X-Support-Session header, and whether the caller is the platform administrator is
// this layer's own policy - and it is the only thing in the application that reads that header's
// value. Scoped and memoised, so the authorization handler, the business-scope middleware and the
// use cases all act on one answer.
builder.Services.AddScoped<ISupportSessionAccessor, RequestSupportSessionAccessor>();

// Which role, if any, this request is being answered as (issue #720). The implementation is in this
// layer for the same reason the one above is: the role name arrives in the X-Role-Preview header and
// whether it is honoured is this layer's own platform-admin policy, and it is the only thing in the
// application that reads that header's value. Scoped and memoised, so RolePreviewMiddleware, the
// capability authorization handler, the use cases and the response projections all narrow by one
// answer. It resolves no business: a preview only ever removes capabilities.
builder.Services.AddScoped<IRolePreviewAccessor, RequestRolePreviewAccessor>();

// The host-side half of that refresh: one background drain that runs each queued write in its own
// new service scope, after the request that scheduled it has finished and with no business
// resolved. See docs/architecture.md § Member display name and email for why this work is in-process
// rather than a WebJob or a Function.
builder.Services.AddHostedService<MemberProfileRefreshWorker>();

// The second hosted background service, and the first that is not started by a request (issue
// #1103): the Nayax SQS sales reader. It polls the one shared Restockroo queue, attributes each
// message to a business by the SQS SenderId a Super Admin recorded (issue #1101), and saves the sale
// and the inventory-cost rebuilds it needs in that business's own service scope before the message
// is deleted. Registered unconditionally and started only when NayaxSqs:QueueUrl is configured: with
// no queue it logs one information line and returns, which is the shipped state and the state of
// every test host and the hosted testing environment.
//
// It is in-process rather than a Function or a WebJob because the production store is one SQLite file
// with one writer on the App Service's own mount, and because the API can receive from the queue
// itself - see docs/architecture.md § Azure Functions and background workloads. App Service
// Always On is the human prerequisite that keeps the process alive to poll (README.md § Nayax SQS
// sales reader).
builder.Services.AddNayaxSqsReader(
    builder.Configuration.GetSection(NayaxSqsOptions.SectionName).Get<NayaxSqsOptions>()
        ?? new NayaxSqsOptions());

// The two service scopes that reader needs, opened by the host: a denied one to ask whose sender a
// message's SenderId is, and one resolved to that business for everything the message then causes.
builder.Services.AddSingleton<INayaxSqsReaderScopes, ServiceScopeNayaxSqsReaderScopes>();
builder.Services.AddHostedService<NayaxSqsSalesReaderWorker>();

// The third hosted background service (issue #1104): the hourly reconciliation of what SQS delivered
// against each business's own Nayax lastSales. Its first sweep is about five minutes after startup
// and then every sixty minutes; each eligible business is run one at a time, in its own service scope
// resolved to that business, and one business's failure never stops the others.
//
// It is in-process for the reason the SQS reader is - one writer on one SQLite file, each business's
// own credentials read exactly as a request reads them, no second identity or configuration surface -
// and App Service Always On is the same human prerequisite. Unlike the reader it has no setting to
// switch it on: a business is reconciled because a Super Admin recorded and enabled its SQS sender
// (issue #1101), so an environment with no senders recorded sweeps nobody and makes no Nayax call.
builder.Services.AddSingleton<INayaxSalesReconciliationSchedule, SystemNayaxSalesReconciliationSchedule>();
builder.Services.AddSingleton<INayaxSalesReconciliationLog, LoggingNayaxSalesReconciliationLog>();
builder.Services.AddSingleton<INayaxSalesReconciliationScopes, ServiceScopeNayaxSalesReconciliationScopes>();
builder.Services.AddSingleton<NayaxSalesReconciliationRunner>();
builder.Services.AddHostedService<NayaxSalesReconciliationWorker>();

// The fourth hosted background service (issue #1149): importing the Nayax reimbursement report ZIPs
// operators upload. It first looks for work about thirty seconds after startup and then takes the
// oldest job that is due, one at a time, each in its own service scope resolved to that job's own
// business - so one business's archive never touches another's, and one job's trouble never stops
// another's.
//
// It is in-process for the reasons the two workers above are - one writer on one SQLite file, no
// second identity or configuration surface - and App Service Always On is the same human
// prerequisite: without it a queued job waits until the next request wakes the app. It has no
// setting to switch it on; an environment where nobody has uploaded an archive finds nothing to do
// and writes nothing.
builder.Services.AddSingleton<IReimbursementImportJobSchedule, SystemReimbursementImportJobSchedule>();
builder.Services.AddSingleton<IReimbursementImportJobLog, LoggingReimbursementImportJobLog>();
builder.Services.AddSingleton<IReimbursementImportJobScopes, ServiceScopeReimbursementImportJobScopes>();
builder.Services.AddSingleton<ReimbursementImportJobRunner>();
builder.Services.AddHostedService<ReimbursementImportJobWorker>();

// The fifth hosted background service (issue #1304): importing the long Nayax sales histories
// operators upload. It first looks for work about forty-five seconds after startup - a little after
// the reimbursement worker, so a restart is not two imports competing for the one write lock - and
// then takes the oldest unfinished job, one at a time, each in its own service scope resolved to that
// job's own business. It streams the file and commits NayaxSalesHistoryPolicy.BatchRows rows at a
// time - the one place that number lives - releasing the write lock between batches, so a user save
// or the Nayax queue reader's own save goes through while a year of history is importing.
//
// It is in-process for the reasons the three workers above are - one writer on one SQLite file, no
// second identity or configuration surface - and App Service Always On is the same human
// prerequisite: without it a queued job waits until the next request wakes the app. It has no setting
// to switch it on; an environment where nobody has uploaded a history finds nothing to do and writes
// nothing.
builder.Services.AddSingleton<INayaxSalesHistoryImportJobSchedule, SystemNayaxSalesHistoryImportJobSchedule>();
builder.Services.AddSingleton<INayaxSalesHistoryImportJobLog, LoggingNayaxSalesHistoryImportJobLog>();
builder.Services.AddSingleton<INayaxSalesHistoryImportJobScopes, ServiceScopeNayaxSalesHistoryImportJobScopes>();
builder.Services.AddSingleton<NayaxSalesHistoryImportJobRunner>();
builder.Services.AddHostedService<NayaxSalesHistoryImportJobWorker>();

// The sixth hosted background service (issue #1434): decision D6's reply-email erasure. About three
// minutes after startup - after the four workers above have had their own first look, so a restart is
// not several of them competing for the one write lock - and then every 24 hours, it clears the reply
// address of every feedback item that is Resolved and was resolved 90 days or more ago. Each business
// is swept in its own service scope resolved to that business, so the erasure is an ordinary
// tenant-owned write with no lease and no filter-ignoring read; the businesses themselves are
// enumerated in a scope that resolves none, from the structurally non-tenant-owned Businesses table.
//
// It is in-process for the reasons the workers above are - one writer on one SQLite file, no second
// identity or configuration surface - and App Service Always On is the same human prerequisite:
// without it an idled process erases nothing until somebody's next request wakes it. It has no setting
// to switch it on, because the Privacy Policy's promise is not optional, and an environment where
// nothing has been resolved for 90 days finds nothing due and writes nothing.
builder.Services.AddSingleton<IFeedbackRetentionSchedule, SystemFeedbackRetentionSchedule>();
builder.Services.AddSingleton<IFeedbackRetentionLog, LoggingFeedbackRetentionLog>();
builder.Services.AddSingleton<IFeedbackRetentionScopes, ServiceScopeFeedbackRetentionScopes>();
builder.Services.AddSingleton<FeedbackReplyEmailRetentionRunner>();
builder.Services.AddHostedService<FeedbackReplyEmailRetentionWorker>();

// The per-request current business, published by BusinessScopeMiddleware and read by
// AppDbContext's query filters and SaveChanges enforcement. Registered as the concrete type as
// well, because only the middleware may resolve it; everything else consumes the read-only port.
builder.Services.AddScoped<BusinessScope>();
builder.Services.AddScoped<IBusinessScope>(sp => sp.GetRequiredService<BusinessScope>());

// The per-request business time zone (issue #499), published by the same middleware from the same
// trusted current business and read by the scoped IBusinessCalendar. Registered here, beside the
// business scope, and as the concrete type as well for the same reason: only the middleware may
// publish it, and every consumer reads the read-only port. A request that resolves no business
// resolves no zone either, and the calendar then fails closed instead of guessing one.
builder.Services.AddScoped<BusinessTimeZoneScope>();
builder.Services.AddScoped<IBusinessTimeZoneProvider>(sp => sp.GetRequiredService<BusinessTimeZoneScope>());

// No EF persistence adapter is registered here any more. Issue #307 moved AppDbContext, the EF
// entities and the migrations into Inventory.Infrastructure, issue #308 the ten reporting fact
// providers, and issue #309 the remaining feature stores, so AddInfrastructureServices() above
// registers every Application persistence port - each Scoped, exactly as its registration here
// was - and this file keeps only the provider decision: the AddDbContext/UseSqlite call and the
// connection string a host that calls AddInfrastructureServices() must still make.

var app = builder.Build();

// One line of startup evidence about which issuers this deployment trusts (issue #710). It is
// logged rather than enforced here because the decision itself was made in the composition root,
// from configuration, before any request existed: a complete ExternalId section registers the
// pinned customer identity scheme beside the workforce one, and an empty or unusable section
// registers only the workforce scheme - which is why an unusable one is an error in the log rather
// than a silently missing sign-in path. It carries identifiers only; this configuration holds no
// secret, and no token or claim reaches it.
app.Services.GetRequiredService<ExternalIdAuthenticationDecision>()
    .LogTo(app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("InventoryApi.Auth.ExternalIdentity"));

// And one about whether this deployment trusts a scheduled price collector (issue #924), logged for
// the same reason and on the same terms: the decision was made in the composition root, from
// configuration, before any request existed, and an unusable section is an error in the log rather
// than a silently missing surface. It carries identifiers only; this configuration holds no secret.
app.Services.GetRequiredService<PriceCollectorAuthenticationDecision>()
    .LogTo(app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("InventoryApi.Auth.PriceCollector"));

// Schema handling at startup (issue #64, revised by issue #201). Development, Testing, and
// Production apply pending migrations automatically; any other environment applies nothing and
// fails closed unless explicitly opted in. A migration failure always stops startup rather than
// serving requests against a schema its code does not match, and since issue #1299 so does a
// schema that is *newer* than this build - an applied migration id this build does not contain -
// which is checked before anything is applied. See DatabaseSchemaStartup (including its
// concurrency note) and docs/tenant-rollout.md.
//
// Schema migrations never assign tenant ownership or perform the business backfill - that is
// exclusively the human-invoked `bootstrap-business` command. Some of them do rebuild tables and
// copy persisted rows (the NayaxSales re-key); the explicit `migrate-database` command remains
// available to inspect or apply them by hand for diagnostics.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var loggerFactory = app.Services.GetRequiredService<ILoggerFactory>();

    DatabaseSchemaStartup.EnsureSchema(db, app.Environment, app.Configuration, loggerFactory);

    TenantOwnershipReadiness.Report(db, loggerFactory);

    // Whether plan enforcement can take effect (issue #966), reported after the schema step because
    // it reads the grandfathering row the schema step may just have created. It enforces nothing: a
    // deployment that has switched the setting on without having run the grandfathering command
    // still treats every business as unrestricted, and this is what says so in the log - with the
    // missing step named - instead of letting that go unnoticed.
    await SubscriptionEnforcementStartup.ReportAsync(
        app.Services.GetRequiredService<ISubscriptionEnforcementFlag>(),
        scope.ServiceProvider.GetRequiredService<ISubscriptionGrandfatheringStore>(),
        loggerFactory,
        CancellationToken.None);

    // The sales date-range index's planner statistics (issue #1287), last in this block because it
    // has to run after the schema step that may just have created the index. It collects only when
    // the policy says the recorded statistics are missing or stale, so the usual cost of this line
    // is one COUNT(*) over the sales table and no write lock; it never stops startup, because a
    // slower query plan is not a reason to refuse to serve requests. See
    // SalesDateRangeStatisticsStartup for the trigger, the bounds and what a finished sales history
    // import does instead.
    await SalesDateRangeStatisticsStartup.CollectAsync(
        scope.ServiceProvider.GetRequiredService<ISalesDateRangeStatistics>(),
        loggerFactory,
        CancellationToken.None);
}

// Isolated end-to-end test data (issue #46). This does nothing at all unless the process was
// started as the dedicated E2E host, and it writes only its own two synthetic businesses and
// their catalogue into whatever disposable database that host was pointed at. No other
// environment reaches it, and it never performs a backfill or touches an existing row.
await E2ETestFixture.SeedAsync(
    app.Services,
    app.Environment,
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("InventoryApi.E2ETestFixture"),
    CancellationToken.None);

// The support-session audit trail (issue #551, corrected by issue #672), ahead of everything else
// so that one event records what a request from outside the business asked for and what it was
// actually answered. Both halves of that need this position: a request the authorization middleware
// refuses - a capability the session does not hold, or a write - is refused below here and would
// otherwise never be recorded at all, and a request whose endpoint throws has its status decided by
// the exception handler below here, so anything inside it can only see the 200 the response still
// held. It emits nothing for every other request, and it cannot change a response: see
// SupportSessionAuditMiddleware.
// The real client address (issue #1425), first so everything after it sees the same address. It
// changes HttpContext.Connection.RemoteIpAddress only for a request whose peer is a trusted proxy;
// the anonymous feedback route's per-client throttle is the one reader of that address.
app.UseForwardedHeaders(trustedForwardedHeaders);

app.UseMiddleware<SupportSessionAuditMiddleware>();

// First in the pipeline so exceptions from controllers, services, and the Nayax
// client are all caught.
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "Inventory API v1"));
}

// No static-file middleware: the API serves no public assets (the Angular application is a
// separate Azure Static Web App), and static-file middleware does not run controller
// authorization. Uploaded purchase and operating-expense documents are stored outside the
// web root (see FileSystemDocumentStorage) and are only readable through the [Authorize]d
// endpoints, so no business document has an anonymous URL.
app.UseCors(BrowserClientOrigins.PolicyName);
app.UseAuthentication();

// A Super Admin's role preview (issue #720). After authentication, because whether the
// X-Role-Preview header is honoured at all is the platform-admin policy's answer about this caller;
// and before UseAuthorization() and BusinessScopeMiddleware, so a refused preview is answered before
// the capability policies run, before any business is resolved, before the endpoint runs and before
// issue #524's profile refresh is ever scheduled. Its position is pinned by RolePreviewApiTests. It
// refuses only a previewed request - every other request leaves it on one dictionary lookup - and
// what an honoured preview does is narrow CurrentCapabilities, not refuse anything.
app.UseMiddleware<RolePreviewMiddleware>();

// Endpoint authorization: [Authorize], the platform diagnostics policy and the capability policies
// of issue #525. The order with the business-scope middleware below is deliberate and is pinned by
// CapabilityAuthorizationApiTests: authorization runs first, so a caller the capability policy
// refuses never reaches the membership middleware, the endpoint or a use case, and the 403 they get
// is the policy's bare one rather than the middleware's membership sentence.
//
// Ordering is not what makes the capability decision safe, though. The capability handler resolves
// the caller's membership itself, through the same per-request memoised ICurrentBusinessProvider the
// middleware uses, so no capability policy can pass before the membership is resolved however this
// pipeline is later rearranged - the same reason the diagnostics bypass re-evaluates its own policy
// instead of inferring one from where it sits here.
app.UseAuthorization();

// After authentication, so the caller's claims exist, and before the endpoint, so an
// authenticated caller with no business membership is refused before any action reads data. It
// publishes the resolved business and its time zone, which authorization does not: a capability
// policy answers "may this role do that?" and this middleware answers "whose data is this?".
app.UseMiddleware<BusinessScopeMiddleware>();

// Health checks (issue #164). Anonymous by design so Azure App Service and other operators can
// probe them without a bearer token; BusinessScopeMiddleware leaves unauthenticated requests
// alone, so these never trip the 403 "no business membership" path either. /health/live runs no
// checks (Predicate returns false for every registration), so it reports the process is up
// regardless of the database or any other dependency. /health/ready runs only checks tagged
// "ready" and returns 503 when one of them is unhealthy - see AppDbContextHealthCheck.
//
// Issue #1308 (audit OPS-04, #1228/#1231): both endpoints also carry the build's commit in an
// X-Build-Sha header, read once at startup from BuildMetadata (the BuildShaSource registered with
// the health checks above), so a deploy can eventually tell a reply from the old process apart
// from the new one instead of trusting the first 200/503. The header is set by
// BuildShaHeaderMiddleware, which only adds it and otherwise calls next(), touching neither
// endpoint's status code nor its body.
//
// The header travels with the two registrations below, through the BuildShaHeaderMetadata marker
// each one carries, rather than with a comparison against their path text: routing matches a
// template case-insensitively and ignores a trailing slash, so it sends /HEALTH/READY and
// /health/ready/ to the same endpoint, and a probe spelled either way has to get the same commit.
app.UseMiddleware<BuildShaHeaderMiddleware>();

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
}).AllowAnonymous().WithMetadata(BuildShaHeaderMetadata.Instance);

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
}).AllowAnonymous().WithMetadata(BuildShaHeaderMetadata.Instance);

app.MapControllers();

app.Run();

return 0;

// Exposed so InventoryApi.Tests can host the API with WebApplicationFactory<Program>.
public partial class Program;
