using Inventory.Application.Access;
using Inventory.Application.Attachments;
using Inventory.Application.Businesses;
using Inventory.Application.CatalogReconciliation;
using Inventory.Application.CatalogueReview;
using Inventory.Application.Categories;
using Inventory.Application.Commissions;
using Inventory.Application.ConnectedMachines;
using Inventory.Application.Costing;
using Inventory.Application.Dashboard;
using Inventory.Application.Expenses;
using Inventory.Application.Gst;
using Inventory.Application.Imports;
using Inventory.Application.InventoryCounting;
using Inventory.Application.MachineStock;
using Inventory.Application.MachineStockSync;
using Inventory.Application.Machines;
using Inventory.Application.Feedback.Inbox;
using Inventory.Application.Feedback.Public;
using Inventory.Application.Feedback.Retention;
using Inventory.Application.Machines.FeedbackLinks;
using Inventory.Application.Members;
using Inventory.Application.Nayax;
using Inventory.Application.NayaxFeeSettings;
using Inventory.Application.NayaxProcessingFees;
using Inventory.Application.NayaxReconciliation;
using Inventory.Application.NayaxSaleReview;
using Inventory.Application.NayaxSqs;
using Inventory.Application.Onboarding;
using Inventory.Application.PickList;
using Inventory.Application.PlatformAdmin;
using Inventory.Application.PlatformDiagnostics;
using Inventory.Application.PlatformNayaxSqs;
using Inventory.Application.PlatformOptions;
using Inventory.Application.PlatformPlans;
using Inventory.Application.PlatformReceiptScans;
using Inventory.Application.PriceCatalogue;
using Inventory.Application.Products;
using Inventory.Application.Purchases;
using Inventory.Application.ReceiptScanning;
using Inventory.Application.Reorder;
using Inventory.Application.Reporting.Bookkeeping;
using Inventory.Application.Reporting.Daily;
using Inventory.Application.Reporting.Dashboard;
using Inventory.Application.Reporting.Export;
using Inventory.Application.Reporting.Gst;
using Inventory.Application.Reporting.MachineProfitability;
using Inventory.Application.Reporting.ProductProfitability;
using Inventory.Application.Reporting.Reconciliation;
using Inventory.Application.Reporting.Transactions;
using Inventory.Application.SaleTimestampRepair;
using Inventory.Application.SalesSync;
using Inventory.Application.Sites;
using Inventory.Application.Stock;
using Inventory.Application.Subscriptions;
using Inventory.Application.SupplierOrders;
using Inventory.Application.Suppliers;
using Inventory.Application.SupportSessions;
using Inventory.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.Application;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        // Current-business resolution is per request: it must never be cached across callers.
        services.AddScoped<ICurrentBusinessProvider, CurrentBusinessProvider>();

        // The current business's own name and time zone (issue #499). Per request like everything
        // tenancy-scoped: the answer belongs to one caller's membership.
        services.AddScoped<GetCurrentBusiness>();

        // The Owner's own business settings (issue #548). Scoped for the same reason: both read and
        // write act on the business one caller's membership resolved, and a saved time zone has to
        // take effect on the next request rather than being held in a cache.
        services.AddScoped<GetBusinessSettings>();
        services.AddScoped<UpdateBusinessSettings>();

        // What the current request may do (issue #551). Scoped because both of its sources are
        // per-request facts: the caller's membership role, and the support session they presented.
        // Registered before its consumers below for no reason other than reading order.
        services.AddScoped<CurrentCapabilities>();

        // The signed-in member's role and capabilities (issue #521). Per request for the same
        // reason, and so a role change applies on the next request rather than being cached.
        services.AddScoped<GetCurrentAccess>();

        // The signed-in person's own account state (issue #523). Scoped like the rest of tenancy:
        // the answer belongs to one caller's identity, and a revoked or granted membership must
        // show up on their next request rather than be cached.
        services.AddScoped<GetAccountState>();

        // The shared write path every membership change runs through (issue #522). Scoped, because
        // the transaction it opens is the request's own AppDbContext transaction, which the
        // operation's write has to save inside.
        services.AddScoped<MembershipWriteGuard>();

        // The Owner's member management (issue #533). Scoped like the rest of tenancy: each answer
        // belongs to one caller's resolved business, and the writer shares the request's own
        // AppDbContext with the write guard whose transaction its writes have to run inside.
        services.AddScoped<MemberChangeWriter>();
        services.AddScoped<ListMembers>();
        services.AddScoped<ChangeMemberRole>();
        services.AddScoped<RevokeMember>();
        services.AddScoped<ReinstateMember>();

        // The Owner's invite links (issue #531). Scoped for the same reason: each answer belongs to
        // one caller's resolved business, and the cancellation's conditional write runs on that
        // request's own AppDbContext - which is also what lets #509's deactivation call the store's
        // cancel-all inside its own transaction.
        services.AddScoped<CreateMemberInvite>();
        services.AddScoped<ListMemberInvites>();
        services.AddScoped<CancelMemberInvite>();

        // Redeeming an invite (issue #532). Scoped like every other use case, and it has to be: the
        // membership it creates and the invite it closes are written through the request's own
        // AppDbContext, inside the write transaction MembershipWriteGuard opens on that same
        // context. It is the one use case here reached by a caller with no resolved business, so it
        // takes no ICurrentBusinessProvider at all.
        services.AddScoped<RedeemMemberInvite>();

        // The self-service business application (issue #541). Scoped for the same reasons the
        // redemption is: the business and the membership it creates are written through the
        // request's own AppDbContext, inside MembershipWriteGuard's transaction on that same
        // context, and it is the second use case here reached by a caller with no resolved business
        // - so it takes no ICurrentBusinessProvider either. The rate limiter is a singleton because
        // the window it remembers is state about the process rather than about one request: "this
        // identity has applied five times in the last ten minutes" must be the same answer for
        // every request, exactly as the Nayax test limiter's window is.
        services.AddSingleton<BusinessApplicationRateLimiter>();
        services.AddScoped<ApplyForBusiness>();

        // The Super Admin's business directory and the two decisions on an application (issue
        // #544). Scoped for the reason the two paths above are: the decision's authoritative read
        // and its write run on the request's own AppDbContext, inside MembershipWriteGuard's
        // transaction on that same context. They take no ICurrentBusinessProvider at all - a
        // platform administrator has no membership, so there is no business to resolve - and the
        // business they act on is named by the route, which is a decision's subject rather than a
        // tenancy scope (docs/architecture.md § Super Admin businesses API).
        services.AddScoped<ListPlatformBusinesses>();
        services.AddScoped<CountPendingBusinessApplications>();
        // And the beta Pro grant an approval writes while the public beta setting is on (issue
        // #1258). Scoped for exactly the reasons the decision writer is: it writes through the
        // plan-grant store on the request's own AppDbContext, inside the same transaction the
        // approval opened on that context, for the business that transaction read.
        services.AddScoped<BetaProGrantOnApproval>();
        services.AddScoped<BusinessApplicationDecisionWriter>();
        services.AddScoped<ApproveBusinessApplication>();
        services.AddScoped<RejectBusinessApplication>();

        // Switching a business off and on again, and releasing its members while it is off (issue
        // #545). Scoped for the same reasons: the authoritative read, the status write, the invite
        // cancellation and the membership release all run on the request's own AppDbContext, inside
        // MembershipWriteGuard's transaction on that same context, and the business they act on is
        // named by the route - a decision's subject rather than a tenancy scope.
        services.AddScoped<BusinessLifecycleWriter>();
        services.AddScoped<DeactivateBusiness>();
        services.AddScoped<ReactivateBusiness>();
        services.AddScoped<ListDeactivatedBusinessMembers>();
        services.AddScoped<ReleaseBusinessMember>();

        // The Super Admin's read-only support sessions (issue #550). Scoped for the same reasons
        // again: the business read, the session write and the rule re-checks run on the request's own
        // AppDbContext, inside MembershipWriteGuard's transaction on that same context, and the
        // business a session is started for is named by the route - the subject of the session rather
        // than a tenancy scope. The deactivation hook that ends a business's sessions is registered by
        // the composition root, where issue #545's single hook registration lives.
        services.AddScoped<StartSupportSession>();
        services.AddScoped<GetActiveSupportSession>();
        services.AddScoped<EndSupportSession>();

        // The Super Admin's platform supplier presets (issue #848). Scoped like the two surfaces
        // above because they read and write through the request's own AppDbContext - which here
        // carries a denied business scope, since a preset belongs to no business at all.
        services.AddScoped<ListSupplierPresets>();
        services.AddScoped<CreateSupplierPreset>();
        services.AddScoped<UpdateSupplierPreset>();

        // The shared switchable menu visibility (issue #1148, replacing issue #873's single named
        // option). The write is the Super Admin's and runs under a denied business scope like the
        // presets above; the read is every member's, through GetCurrentAccess, and runs under their
        // ordinary resolved scope. Both are scoped because both go through the request's own
        // AppDbContext, and the setting is about no business, so neither one's scope selects
        // anything.
        services.AddScoped<GetMenuVisibility>();
        services.AddScoped<SetMenuVisibility>();

        // What the business this request acts in has bought (issue #966). Scoped for the reason the
        // capability set is: the answer belongs to one request's resolved business - the viewed one
        // inside a support session - and is computed per request with no server cache, so a grant
        // that ends or a subscription that is cancelled applies on the next request rather than when
        // something expires a cache.
        services.AddScoped<GetEffectiveEntitlement>();

        // And what each plan costs and includes (issue #970), which the plan page's comparison
        // table reads. Deliberately a singleton rather than scoped, unlike the entitlement above:
        // it holds no state, reads no request value and touches no AppDbContext - the catalogue is
        // a compiled table that is identical for every caller and every request - so a per-request
        // instance would claim a scope it has no use for.
        services.AddSingleton<GetPlanCatalogue>();

        // And how many connected machines it has (issue #978): the one writer of a connected-machine
        // snapshot, reached from the fleet-read decorator on a page load and from the daily job.
        // Scoped like every use case here, so it records through the request's or the job's own
        // AppDbContext and under the business that scope resolved - a snapshot can never belong to a
        // business a caller named.
        services.AddScoped<IConnectedMachineSnapshotRecorder, RecordConnectedMachineSnapshot>();

        // And the Super Admin's manual grant on one business (issue #982). Scoped like the
        // platform-admin surfaces above and for the same reasons: the business read, the revision
        // comparison and the grant and audit write all run on the request's own AppDbContext, inside
        // one BEGIN IMMEDIATE transaction on that same context, and the business it decides about is
        // named by the route - the subject of the decision rather than a tenancy scope.
        services.AddScoped<ManageBusinessPlanGrant>();

        // And the Super Admin's Nayax SQS sender identity on one business (issue #1101). Scoped for
        // exactly the reasons the grant above is: the business read, the lifecycle gate, the revision
        // comparison and the sender and audit write all run on the request's own AppDbContext, inside
        // one BEGIN IMMEDIATE transaction on that same context, and the business it records is named
        // by the route - the subject of the decision rather than a tenancy scope.
        services.AddScoped<ManageBusinessNayaxSqsSender>();

        // And the Super Admin's view of one business's monthly receipt-scan usage (issue #1164).
        // Scoped like the surfaces above, and the narrowest of them: it reads one counter of the
        // business the route names and writes nothing at all, so it takes no transaction and no
        // lease. Looking at what a business has used cannot change it.
        services.AddScoped<GetBusinessReceiptScanUsage>();

        // The attachment storage quota of issue #968, which reads the entitlement above for its
        // allowance. Scoped for the same reason: both the guard every upload path reserves through
        // and the figures the access read reports belong to one request's resolved business.
        services.AddScoped<AttachmentQuotaGuard>();
        services.AddScoped<GetAttachmentStorageStatus>();

        // The one place every enforcement point asks whether the request's business includes a
        // feature (issue #967). Scoped and memoising that one entitlement read, so a bounded Nayax
        // fan-out that resolves credentials once per machine still reads the plan once per request.
        services.AddScoped<CurrentPlan>();

        // Issuing the price collector's work list (issue #924, parent #817). Scoped like the
        // platform-admin surfaces above, and for the same reason: it reads and writes through the
        // request's own AppDbContext, which for a collector request carries a denied business scope
        // because the collector is not an actor and has no business at all.
        services.AddScoped<IssuePriceCollectorWorkList>();

        // And accepting what that run collected (issue #937), on exactly the same terms: three use
        // cases over one narrow transactional port, reading and writing the shared catalogue under
        // the collector request's denied business scope and nothing a business owns.
        services.AddScoped<RecordPriceCollectorResults>();
        services.AddScoped<AnswerPriceCollectorSearch>();
        services.AddScoped<CompletePriceCollectorRun>();

        // And what that run thinks the products it searched for are (issue #941), on the same terms
        // again: one use case over one narrow transactional port, which decides the obvious matches
        // itself and leaves everything else to the Super Admin.
        services.AddScoped<RecordCollectorProductMatches>();

        // And the Super Admin's review of what all of that proposed (issue #928): the queue and the
        // five decisions - a listing, a waiting product's match, confirming or undoing an automatic
        // one, and undoing a match a business made itself (issue #1051). Scoped like the
        // platform-admin surfaces above and for the same reason: each decision reads and writes
        // through the request's own AppDbContext, which carries a denied business scope because the
        // reviewer is a member of no business, and inside one BEGIN IMMEDIATE transaction on that
        // same context.
        services.AddScoped<GetPriceCatalogueReviewQueue>();
        services.AddScoped<DecideSupplierListingReview>();
        services.AddScoped<DecideProductMatchReview>();
        services.AddScoped<DecideAutomaticProductMatchReview>();
        services.AddScoped<UndoBusinessSelectionMatch>();

        // And the Super Admin's view of the master products themselves (issue #1023): one bounded,
        // searchable page of the shared catalogue and one product with its supplier listings. Scoped
        // like the surfaces above and for the same reason.
        services.AddScoped<ListMasterProducts>();
        services.AddScoped<GetMasterProduct>();

        // And managing that catalogue (issue #1024): adding a master product before any business
        // asks for one, and correcting a wrong brand, name or size on one that exists. Scoped for
        // the reason the review's decisions are: each write runs inside one BEGIN IMMEDIATE
        // transaction on the request's own AppDbContext, which carries a denied business scope. They
        // are the review's companion rather than a second authority - the same MasterProductPolicy,
        // the same duplicate rule and the same audit sink - and deleting a master product is a
        // separate issue that follows this one.
        services.AddScoped<CreateMasterProduct>();
        services.AddScoped<UpdateMasterProduct>();

        // And the business lookup of the same catalogue (issue #1049): the bounded, searchable read a
        // member who may create products makes to find the product they are adding, with the Name and
        // unit label to fill the form in with. Scoped like every use case here. It is a different
        // surface from the two above and not a widening of them - it publishes the reviewed
        // member-facing field set and reads one platform table, so no business's data is reachable
        // through it in either direction.
        services.AddScoped<SuggestMasterProducts>();

        // The member's display-only name and email address, refreshed from their sign-in token
        // (issue #524). The hourly throttle and the hand-off queue are singletons because both are
        // state about the process rather than about one request: "this membership was refreshed
        // within the hour" and "these refreshes are waiting" must be the same answer for every
        // request. The scheduler the middleware calls is a singleton over them for the same reason,
        // and holds nothing per request itself.
        services.AddSingleton<MemberProfileRefreshThrottle>();
        services.AddSingleton<MemberProfileRefreshQueue>();
        services.AddSingleton<ScheduleMemberProfileRefresh>();

        // Scoped, because it wraps the request-scoped IActorProfileAccessor: this is the one
        // dependency the business-scope middleware injects for the whole feature.
        services.AddScoped<MemberProfileRefreshRequestScheduler>();

        // The write itself is Scoped like every other use case, and is resolved from the drain's own
        // new scope - never the request's - so it runs with a denied business scope and its own
        // AppDbContext (docs/architecture.md § Member display name and email).
        services.AddScoped<RefreshMemberProfile>();

        // The Nayax credentials every ordinary Nayax call is made with (issue #520), resolved per
        // call from the trusted current business over #518's store. Scoped for the same reason the
        // current business is: a credential belongs to one caller's business and must never be
        // cached across callers. The gate-free re-test read (#506) is a separate registration of a
        // separate port, so nothing that injects the ordinary provider can reach it.
        services.AddScoped<INayaxRequestCredentialProvider, NayaxRequestCredentialProvider>();
        services.AddScoped<INayaxConnectionRetestCredentialProvider, NayaxConnectionRetestCredentialProvider>();

        // The Owner-only connection test (issue #536). The rate limiter is a singleton because the
        // window it remembers is state about the process rather than about one request: "this
        // business has run five tests in the last ten minutes" must be the same answer for every
        // request, exactly as MemberProfileRefreshThrottle's hour is.
        services.AddSingleton<NayaxConnectionTestRateLimiter>();
        services.AddScoped<TestNayaxConnection>();

        // Saving a tested draft, re-testing the stored token and reporting the connection's state
        // (issue #537). The re-test shares the singleton limiter above on purpose: a re-test is the
        // same seven calls against the same upstream, so test and re-test runs count together.
        services.AddScoped<SaveNayaxConnection>();
        services.AddScoped<RetestNayaxConnection>();
        services.AddScoped<GetNayaxConnectionStatus>();

        services.AddScoped<ListNayaxFeeRates>();
        services.AddScoped<SaveNayaxFeeRate>();
        services.AddScoped<GetNayaxProcessingFees>();
        services.AddScoped<IGetNayaxProcessingFees>(sp => sp.GetRequiredService<GetNayaxProcessingFees>());
        services.AddScoped<GetSiteCommissionReport>();
        services.AddScoped<IGetSiteCommissionReport>(sp => sp.GetRequiredService<GetSiteCommissionReport>());
        services.AddScoped<GetSiteCommissionAgreements>();
        services.AddScoped<SaveSiteCommissionAgreement>();
        // The Commission report's own CSV/XLSX rows (issue #1421), built from the report use case
        // above so the file and the response carry the same figures.
        services.AddScoped<GetSiteCommissionExportRows>();
        // Ending an agreement on a date (issue #1254). Its audit port is satisfied at the
        // InventoryApi boundary, which is the only layer that knows the request's correlation id -
        // the same terms the member, invite and business-settings audits are satisfied on.
        services.AddScoped<EndSiteCommissionAgreement>();
        services.AddScoped<ListCategories>();
        services.AddScoped<GetCategory>();
        services.AddScoped<CreateCategory>();
        services.AddScoped<UpdateCategory>();
        services.AddScoped<DeleteCategory>();
        services.AddScoped<ListSuppliers>();
        services.AddScoped<GetSupplier>();
        services.AddScoped<CreateSupplier>();
        services.AddScoped<UpdateSupplier>();
        services.AddScoped<DeleteSupplier>();
        services.AddScoped<SetSupplierNotUsed>();

        // The "Available to add" suppliers of issue #935: the platform records that serve this
        // business's state and that it holds no copy of, and the one-click add that copies one.
        services.AddScoped<ListAvailableSupplierPresets>();
        services.AddScoped<AddSupplierFromPreset>();

        // The same records as the top-up a business state change makes, which UpdateBusinessSettings
        // runs inside its own write transaction.
        services.AddScoped<AddMatchingSupplierPresets>();
        services.AddScoped<GetSupplierGstDefaults>();
        services.AddScoped<SetSupplierGstDefaults>();
        services.AddScoped<ListOperatingExpenses>();
        services.AddScoped<GetOperatingExpense>();
        services.AddScoped<GetOperatingExpenseAttachment>();
        services.AddScoped<CreateOperatingExpense>();
        services.AddScoped<UpdateOperatingExpense>();
        services.AddScoped<DeleteOperatingExpense>();
        services.AddScoped<GetNayaxCatalogReconciliation>();
        services.AddScoped<GetSiteSummaries>();
        services.AddScoped<GetSiteProducts>();
        // The light site list the site pickers fill from (issue #841): one machine-list read, no
        // per-machine read at all.
        services.AddScoped<ListSites>();
        // The business's own machine records (issue #740), which work with no provider at all. They
        // are deliberately separate from the live-fleet use cases below.
        services.AddScoped<ListLocalMachines>();
        services.AddScoped<GetLocalMachine>();
        services.AddScoped<CreateLocalMachine>();
        services.AddScoped<RenameLocalMachine>();
        services.AddScoped<SetLocalMachineActivation>();
        // Deleting one the business added by mistake (issue #896): only while nothing refers to it
        // and no provider names it, decided and carried out as one operation in the store.
        services.AddScoped<DeleteLocalMachine>();

        // Customer feedback links of a machine (issue #1411).
        services.AddScoped<GetMachineFeedbackLink>();
        services.AddScoped<ChangeMachineFeedbackLink>();
        // The anonymous customer feedback lookup and submission (issue #1425).
        services.AddScoped<PublicFeedback>();
        // The operator's feedback inbox beside it (issue #1413): the signed-in side of the same
        // table, in the caller's own resolved business scope.
        services.AddScoped<FeedbackInbox>();
        // Decision D6's reply-email erasure (issue #1434). Scoped because the host opens one service
        // scope per business and resolves it in there, which is what makes its write an ordinary
        // tenant-owned one; the loop that drives it is registered in the composition root beside the
        // other hosted workers.
        services.AddScoped<EraseResolvedFeedbackReplyEmails>();
        // Provider machine linking (issue #742): the one place a provider machine becomes - or waits
        // to become - one of those records. It reads the live fleet, so unlike the five above it
        // needs a working provider connection.
        services.AddScoped<ReviewProviderMachines>();
        services.AddScoped<ApplyProviderMachineLinks>();
        // The route id of every api/machines/{id} endpoint is a local machine (issue #741); this is
        // the one place it becomes the pair of ids the features behind those routes need.
        services.AddScoped<ResolveMachineIdentity>();
        services.AddScoped<ListMachineDashboard>();
        services.AddScoped<GetMachineDashboard>();
        services.AddScoped<ListMachineProducts>();
        services.AddScoped<GetMachineLatestSales>();
        services.AddScoped<RematchMachineStockEvents>();
        services.AddScoped<SyncMachineStockFromNayax>();
        services.AddScoped<ApplyMachineStockSync>();
        // Applying a confirmed product replacement (issue #1326): the other resolution of a 510
        // event beside "already recorded manually". Scoped like every other use case, and
        // deliberately holding no Nayax client: applying a replacement makes no Nayax call.
        services.AddScoped<ApplyMachineStockProductReplacement>();
        services.AddScoped<ResolveMachineStockDuplicate>();
        services.AddScoped<ResolveMachineStockEventsAsAlreadyRecorded>();

        // The Dashboard's restock-sync reminder (issue #891). Scoped like every other use case: it
        // reads the caller's resolved business's own connection record and machines through the
        // request's AppDbContext, and makes no Nayax call at all.
        services.AddScoped<GetMachineRestockSyncReminder>();
        // Issue #1122: the Dashboard's hourly restock fetch, through the Sync Restock import itself.
        services.AddScoped<IMachineRestockEventFetch>(provider => provider.GetRequiredService<SyncMachineStockFromNayax>());
        services.AddScoped<RefreshMachineRestockEvents>();
        services.AddSingleton<MachineRestockFetchThrottle>();

        // The machine-stock ledger (issue #56). Scoped like every other use case: the reconciliation
        // reads one caller's resolved business through the request's own AppDbContext, and a recorded
        // count is written through that same context.
        services.AddScoped<GetMachineStockReconciliation>();
        services.AddScoped<RecordMachineStockCount>();
        // The latest-sales synchronization (issue #187) and its per-business run limit (issue #681).
        // The limiter is a singleton for the reason the connection test's is: the window it
        // remembers is state about the process rather than about one request, so "this business has
        // synchronized ten times in the last two minutes" must be the same answer for every request.
        services.AddSingleton<NayaxSalesSyncRateLimiter>();
        // The recent-sync skip of issue #843, a singleton for the same reason: "this business's
        // sales finished synchronizing a minute ago, under the credentials it holds now" is a fact
        // about the process, and a per-request memory would remember nothing at all.
        services.AddSingleton<NayaxSalesSyncFreshness>();
        // The per-business synchronization lock of issue #1104, shared by the Dashboard's sync and
        // the hourly reconciliation. A singleton for the strongest version of the same reason: a
        // mutual-exclusion primitive that was not shared would not exclude anything.
        services.AddSingleton<NayaxSalesSyncLock>();
        services.AddScoped<SyncLatestNayaxSales>();
        // One business's hourly reconciliation of what SQS delivered against its own lastSales
        // (issue #1104). Scoped and resolved from the per-business service scope the runner opens, so
        // the gates, the reads, the evidence writes and the success record all belong to the one
        // business that scope resolved - exactly as they would to a member of it. The runner's own
        // loop is a singleton registered in Inventory.Infrastructure with its schedule and log sink,
        // because it is about the process rather than about one business.
        services.AddScoped<ReconcileNayaxSalesWithProvider>();
        services.AddScoped<ReviewNayaxSales>();
        // The Dashboard's "costs need attention" read: products whose inventory-cost replay failed
        // and is still pending, now that such a product no longer fails the sales sync.
        services.AddScoped<GetProductsNeedingCostAttention>();
        // The slot-to-product lookup a queued Nayax SQS message needs (issue #1102), which an SQS
        // message cannot answer itself: it reports the machine's MDB slot and no product id.
        // Scoped like every other Nayax consumer, because the credentials, status gate and
        // support-session refusal behind INayaxLynxClient belong to one caller's business. Its own
        // message parser is a pure function and is registered nowhere.
        services.AddScoped<INayaxSqsSlotProductResolver, NayaxSqsSlotProductResolver>();
        // Everything one queued Nayax SQS message causes inside one business (issue #1103). Scoped,
        // and resolved from the per-message service scope the reader opens: the gates, the save and
        // the rebuild drain all belong to the one business that scope resolved, exactly as they would
        // to a member of it. The reader's own loop is a singleton registered with the queue client in
        // Inventory.Infrastructure, because it is about the process rather than about one message.
        services.AddScoped<ProcessNayaxSqsSale>();
        services.AddScoped<ComputePurchaseTotalValidation>();
        services.AddScoped<ComputePurchaseGstSummary>();
        services.AddScoped<ListPurchases>();
        services.AddScoped<GetPurchase>();
        services.AddScoped<GetPurchaseFile>();
        services.AddScoped<UploadPurchase>();
        // The "this looks like a purchase you already recorded" warning the Add Purchase form shows
        // before it saves (issue #1247). Scoped like every other use case, and it writes nothing.
        services.AddScoped<FindPossibleDuplicatePurchase>();
        services.AddScoped<AttachPurchaseDocument>();
        services.AddScoped<UpdatePurchase>();
        services.AddScoped<DeletePurchase>();
        // Reading a receipt into a suggested purchase draft (issue #1163). Scoped like every other
        // use case. It stores no receipt, no draft and no purchase and never reaches document
        // storage; the one thing it writes is issue #1164's monthly scan counter, which holds a
        // number and nothing about what was scanned.
        services.AddScoped<ScanReceipt>();
        // And how much of the month's allowance is left (issue #1164). Asking is not scanning: it
        // reads one counter of the caller's own business and makes no outbound call.
        services.AddScoped<GetReceiptScanUsage>();
        services.AddScoped<ListActiveSupplierOrders>();
        services.AddScoped<GetSupplierOrder>();
        services.AddScoped<CreateSupplierOrder>();
        services.AddScoped<CancelSupplierOrder>();
        services.AddScoped<PreviewSupplierOrderCompletion>();
        services.AddScoped<CalculateReorderNeeds>();
        services.AddScoped<ListProducts>();
        services.AddScoped<GetProduct>();
        services.AddScoped<ListLowStockProducts>();
        services.AddScoped<CreateProduct>();
        services.AddScoped<UpdateProduct>();
        services.AddScoped<DeleteProduct>();
        services.AddScoped<GetProductGstRule>();
        services.AddScoped<SetProductGstRule>();
        // "Set GST rule in bulk" (issue #1076): the preview that counts the products carrying no
        // rule, and the apply that configures exactly those. Scoped like every other tenant-scoped
        // use case: both answers belong to one caller's resolved business.
        services.AddScoped<PreviewBulkProductGstRule>();
        services.AddScoped<SetBulkProductGstRule>();
        // The batch reorder-settings change (issue #1406): the Low Stock Threshold and Restock To of
        // a list of products, all or nothing. Scoped like every other tenant-scoped use case: the
        // products it may reach are one caller's resolved business's.
        services.AddScoped<SetBulkProductReorderSettings>();
        // The "Track supplier prices" switch (issue #938, fourth task of #817). Scoped like every
        // other tenant-scoped use case: each answer belongs to one caller's resolved business.
        services.AddScoped<GetProductPriceTracking>();
        services.AddScoped<SetProductPriceTracking>();
        services.AddScoped<ListTrackedProducts>();
        // The cheapest-supplier summary the three product screens share (issue #930, fifth task of
        // #817). One use case, called with a page's product ids, so the Dashboard's Reorder Alerts,
        // Needs Ordering and Products cannot answer "which supplier is cheapest" differently.
        services.AddScoped<GetCheapestSupplierSummary>();
        services.AddScoped<ResolveMachineProductPricing>();
        services.AddScoped<GetPickList>();
        // The pick list's batch refill (issue #743): one request, one write-locked transaction, all
        // rows or none.
        services.AddScoped<RecordPickListRefill>();
        // The multi-machine batch beside it (issue #897): one request, one write-locked transaction,
        // every machine's allocations or none.
        services.AddScoped<RecordMultiMachinePickListRefill>();
        services.AddScoped<RecordInventoryMovement>();
        services.AddScoped<IRecordInventoryMovement>(sp => sp.GetRequiredService<RecordInventoryMovement>());
        services.AddScoped<RebuildProductCost>();
        services.AddScoped<IRebuildProductCost>(sp => sp.GetRequiredService<RebuildProductCost>());
        services.AddScoped<CostSale>();
        services.AddScoped<ICostSale>(sp => sp.GetRequiredService<CostSale>());
        services.AddScoped<CostPendingSales>();
        services.AddScoped<BackfillSaleCosts>();
        services.AddScoped<BackfillNayaxHistoricalSaleCosts>();
        services.AddScoped<PreviewInventoryCostTransition>();
        services.AddScoped<ApplyInventoryCostTransition>();
        services.AddScoped<PreviewAllInventoryCostTransitions>();
        services.AddScoped<ApplyAllInventoryCostTransitions>();
        services.AddScoped<PreviewInventoryCostRepair>();
        services.AddScoped<ApplyInventoryCostRepair>();
        services.AddScoped<GetInventoryCostRepairHistory>();
        services.AddScoped<PreviewNayaxSaleTimestampRepair>();
        services.AddScoped<ApplyNayaxSaleTimestampRepair>();
        services.AddScoped<PreviewHistoricalGstClassification>();
        services.AddScoped<ApplyHistoricalGstClassification>();
        services.AddScoped<ApplyInventoryCount>();
        // The provider catalogue review (issue #738), which since issue #739 is the product
        // catalogue import: the direct write-through import it replaced is gone, for every business.
        services.AddScoped<StartCatalogueReview>();
        services.AddScoped<ApplyCatalogueReview>();
        services.AddScoped<ResolveLinkedProviderSales>();
        // The Dashboard's read of the provider products that are selling and have never been
        // imported (issue #1352). It makes no Nayax call: the evidence is the business's own stored
        // sales, so it is scoped like every other read here.
        services.AddScoped<GetUnimportedProviderProductAttention>();
        services.AddScoped<ImportNayaxSales>();
        services.AddScoped<IFirstSalesImportRecorder, FirstSalesImportRecorder>();
        services.AddScoped<GetSalesHistoryReminder>();
        services.AddScoped<DismissSalesHistoryReminder>();
        // The uploaded sales history of issue #1304: the upload, the status read, and the one job the
        // background worker runs in a scope resolved to that job's own business.
        services.AddScoped<UploadNayaxSalesHistory>();
        services.AddScoped<ListNayaxSalesHistoryImportJobs>();
        // Its sale costing reads each product's ledger once per batch rather than once per row
        // (NayaxSalesHistoryBatchCosting): the same CostSale and replay, over a snapshot that holds
        // while a batch's row pass has saved nothing.
        services.AddScoped<INayaxSalesHistoryBatchCosting, NayaxSalesHistoryBatchCosting>();
        services.AddScoped<ProcessNayaxSalesHistoryImportJob>();
        // The per-file steps of the reimbursement report import (issue #1149): hash dedupe, the
        // atomic write, and the settlement coverage a committed file proves.
        services.AddScoped<ImportReimbursementXmlFile>();
        // The uploaded Nayax ZIP of issue #1149: the upload, the two status reads, and the one job
        // the background worker runs in a scope resolved to that job's own business.
        services.AddScoped<UploadReimbursementReportArchive>();
        services.AddScoped<ListReimbursementImportJobs>();
        services.AddScoped<GetReimbursementImportJob>();
        services.AddScoped<ProcessReimbursementImportJob>();
        services.AddScoped<GetStockHistory>();
        services.AddScoped<ListStockHistory>();
        services.AddScoped<GetRestockCostSuggestion>();
        services.AddScoped<IGetRestockCostSuggestion>(sp => sp.GetRequiredService<GetRestockCostSuggestion>());
        services.AddScoped<AdjustStock>();
        services.AddScoped<GetProductPriceComparison>();
        // The same last/cheapest purchase facts for many products at once (issue #788), through the
        // bulk port the product profitability report already reads.
        services.AddScoped<ListProductPurchaseCostSummaries>();
        services.AddScoped<GetBookkeepingReport>();
        services.AddScoped<IGetBookkeepingReport>(sp => sp.GetRequiredService<GetBookkeepingReport>());
        services.AddScoped<GetDailyReport>();
        services.AddScoped<GetReconciliationReport>();
        services.AddScoped<GetMachineProfitabilityReport>();
        services.AddScoped<GetProductProfitabilityReport>();
        services.AddScoped<IGetProductProfitabilityReport>(sp => sp.GetRequiredService<GetProductProfitabilityReport>());
        services.AddScoped<GetGstAccountingAid>();
        services.AddScoped<IGetGstAccountingAid>(sp => sp.GetRequiredService<GetGstAccountingAid>());
        // The Bookkeeping BAS summary (issue #1318), a second projection of the aid's one run.
        services.AddScoped<GetGstBasSummary>();
        services.AddScoped<GetDashboardReport>();
        services.AddScoped<GetInventoryValuationSummary>();
        services.AddScoped<GetDashboardSummary>();
        services.AddScoped<GetTransactionSalesReport>();
        services.AddScoped<GetReportExportRows>();

        // The platform-admin diagnostics read (issue #336). The use case is registered here with
        // every other use case; its IDiagnosticsQueryExecutor port is satisfied by
        // AddPlatformDiagnostics() in Inventory.Infrastructure, and its IPlatformDiagnosticsAudit
        // port by the ILogger adapter in InventoryApi, because the audit event carries the
        // request's correlation id.
        services.AddScoped<RunDiagnosticsQuery>();

        return services;
    }
}
