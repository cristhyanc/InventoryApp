# InventoryApp

InventoryApp is a full-stack operations and bookkeeping system for a vending-machine business. It manages the path from purchasing and stock through machine replenishment and Nayax sales, then turns those records into auditable cost, reconciliation, GST, and profitability reports.

## Capabilities

- Product, category, supplier, and low-stock management, including a per-product supplier price history/comparison (lowest vs. latest actual purchase cost, by supplier and date). A supplier can record an optional **website**, which the Suppliers list opens in a new tab and the application never visits itself (see [A supplier's website](#a-suppliers-website)). A supplier that came from the platform's supplier list keeps that list's name and website, cannot be deleted, and can be marked **Not used** to keep it out of the pickers; a business receives the ones that serve the state it trades in, picks up more when it changes state, and can add any other that serves it in one click from **Available to add** (see [Suppliers from the platform list](#suppliers-from-the-platform-list)). A product itself carries **no supplier**: a supplier is recorded on the purchase you bought in and on the supplier order you placed, and the price comparison shows every supplier a product was actually bought from out of that purchase history (see [A product carries no supplier](#a-product-carries-no-supplier)). It carries **no selling price** either: what it sells for is the machine's own live price (see [A product carries no selling price](#a-product-carries-no-selling-price)). Products and categories can be created, edited and deleted by the business itself, with or without a sales provider, and a product with history is retired rather than deleted — kept out of the product lists, the pickers and the reorder alerts while every record of it stays (see [Products and categories](#products-and-categories)). Reorder alerts and the dashboard's ordering figures work with or without a connected Nayax account (see [Reorder alerts without Nayax](#reorder-alerts-without-nayax)).
- Nayax is an optional add-on: inventory, purchasing, expenses and the Bookkeeping and GST reports work without it, while the features that depend on it — the live Nayax pages, and the five sales reports that need a Nayax connection to exist at all — are shown locked until a provider is connected, with no stored sales removed (see [The menu without a usable provider](#the-menu-without-a-usable-provider)).
- Purchases, their supporting documents, supplier orders, and stock movements. A purchase's receipt is
  **optional**, and one can be added to a purchase that has none later, so running out of somewhere to put a
  receipt never stops you recording what you bought (see [A purchase without a
  receipt](#a-purchase-without-a-receipt)). Recording the final delivery
  against a supplier order that arrived short offers, before anything is saved, a choice between keeping the
  order open and completing it with the remainder undelivered (see [Receiving a supplier order: keep it open,
  or complete it](#receiving-a-supplier-order-keep-it-open-or-complete-it)).
- Sites, vending machines, product assignments, and machine refills.
- A **home dashboard reminder when machine restock sync is behind** (see [Machine restock sync reminder](#machine-restock-sync-reminder)): Sync Restock is something an operator asks for, so the dashboard says which Nayax-linked machines have not had a successful restock sync in the last three business days, or still have restock events waiting to be reviewed.
- A **home dashboard alert when Nayax sales need the owner's review**, and a **Nayax sales to review** page (see [Nayax sales to review](#nayax-sales-to-review)): a sale delivered by Nayax's queue that the business's own Nayax sales list contradicts stops counting until the owner decides, and one that is only missing from it keeps counting while it waits.
- Nayax product and transaction imports with explicit payment/status handling.
- Owner-driven Nayax connection setup: test a token, see which permissions it carries, save it and re-test it later (see [Connecting Nayax (Admin page)](#connecting-nayax-admin-page)).
- Historical weighted-average inventory costing and persisted COGS provenance.
- Effective-dated Nayax processing fees and site commission agreements. An agreement is either a percentage of sales (on gross sales, card sales or sales excluding GST) or a fixed amount per transaction, such as $0.20 once for each completed sale worth more than $0.00, card and cash alike (a completed sale of $0.00 or less, a refund and a cancelled sale are not charged). **A site can have several agreements at the same time, as long as each is paid to a different party**: each agreement carries an optional **Paid to** (up to 100 characters), so one site can carry $0.10 per transaction for JNV Vending and $0.20 per transaction for the site itself, and every report subtracts both — the commission report shows what each party is owed and the site's total is the sum of them. **When one party's amount per transaction or rate changes during a period, the report splits that party's commission by the terms it was charged on** (issue #1443): each amount, every stretch of the period it covered and the commission owed under it, in the report, its CSV/XLSX export and the printable details, with the party's own total still the sum of them. A party that goes back to an amount it was paid earlier — $0.10 on 1–10 December, $0.20 on 11–20 and $0.10 again on 21–31 — is still one line for each amount, and that line names **both** of the stretches its amount covered ($2.10 for the two $0.10 stretches and $2.00 for the $0.20 one, $4.10 in all) instead of one span from the 1st to the 31st that would read as if $0.10 had been charged on the $0.20 days too. Agreements with the same terms that meet — one ended on 15 December and the same amount restarted on the 16th — are shown as the one unbroken stretch they are. If one party's agreements leave some of the period's sales uncovered, or two of them cover the same sale, that party's own amount is marked as partial and explained — in the report and in its CSV/XLSX export — while the other party's amount still reads as complete, and a party that was owed nothing because of such a gap is named in the site's warning so you can still see whose configuration needs attention. Leaving Paid to blank means the site itself and is shown as "Site"; blank, spaces and any spelling of "Site" are the one party, so the site can never become two. An Owner or a Manager adds an agreement and can **end** an existing one on a date, which is how a site's rate changes: the application refuses overlapping agreements **for the same party**, so that party's open-ended agreement has to stop before its new rate starts, while another party's agreement over the same dates is accepted. Ending an agreement ends only that one and leaves every other party's untouched. Ending only ever shortens an agreement — the end date must be on or after its start date and can never be pushed out — commission due for dates up to that end date is unchanged, the screen warns before you confirm an end date that has already passed, and every ending is recorded in the audit log. Correcting an agreement's rate, start date or Paid to, and deleting one, are deliberately not offered: either would rewrite commission already reported.
  - **Adding a per-transaction agreement or a second party on screen** (issue #1422). On **Admin → Site Commission Agreements**, choose the site, pick **Commission type** "Fixed amount per transaction" (instead of the default "Percentage of sales"), which hides the rate and basis, and enter **Amount per transaction ($)** — more than $0.00, at most $10.00, two decimals. To pay a second party at the same site, save another agreement with that party's name in **Paid to**; leave Paid to blank for the site itself. The form checks the same rules as the API before saving and still shows the API's own sentence when it refuses (for example a same-party overlap). Before you save, it lists the site's agreements that already cover the start date — party and rate or amount — so the combined commission is clear, and marks one for the same party, which would be refused until it is ended. The agreements list shows each agreement's Paid to ("Site" when blank), its type and "10%" or "$0.20 per transaction", and **End agreement** works the same for both types.
  - **What the Site Commissions report shows per party** (issue #1422). A site paid one percentage agreement reads as before, with a **Paid to** column. A site paid several parties shows its total ("Several agreements") with one line per party under it — Paid to, its rate or amount per transaction, its eligible sales or charged transactions, and what it is owed — and **Details** and **Print details** repeat that breakdown with the site total. A party whose own rate or amount changed during the period shows "Changed during the period" with **each of its amounts, the dates that amount covered and the commission owed under it** (issue #1443) — for example "$0.10 per transaction from 01/12/2026 to 15/12/2026 · $1.00" and "$0.20 per transaction from 16/12/2026 to 31/12/2026 · $1.00", which add up to the party's own total — in the table, in **Details** and in **Print details**; its charged transactions and eligible sales stay labelled beside them. An amount that covered more than one stretch of the period names every one of them ("$0.10 per transaction from 01/12/2026 to 10/12/2026 and from 21/12/2026 to 31/12/2026 · $2.10"), including for a party charged one amount either side of dates its agreements do not cover, where the reason its total is partial stays beside it. Those amounts come from the report itself rather than from the stored agreements, so the page shows no figure it calculated. The CSV/XLSX export carries the same split as a `Segment` line per site, party and amount, beside the existing `Site total` and `Party` lines: its `Coverage` column states every stretch that amount covered (`2026-12-01..2026-12-10; 2026-12-21..2026-12-31`), and its `PeriodStart`/`PeriodEnd` repeat that stretch when there is one and are left blank when there are several, because two dates cannot name two stretches without claiming the days between them. On the **Transactions** report a row charged by one per-transaction agreement shows "$0.20 per transaction" beside its commission, and a row charged by several agreements shows their total and "Several agreements".
- Operating expenses, reimbursement imports, and settlement reconciliation.
- Dashboard, bookkeeping, daily-sales, transaction, GST, commission, machine, and product reports; **Bookkeeping is the one consolidated financial summary report** (issue #806 retired the separate Reporting Dashboard page once Bookkeeping covered its distinct figures; the old address now redirects to Bookkeeping, filters and all). Monthly Bookkeeping reports its own sales volume too — the number of completed transactions in the selected dates and machine scope, and the average sale over them; both figures follow the same date and machine filters as the rest of the report, appear in its CSV/XLSX export, and show their availability state rather than a zero when provider data does not cover the period. Monthly Bookkeeping also reconciles the reimbursement it expects — the period's card sales less the Nayax fees including GST — against the reimbursement an imported Nayax settlement actually recorded for that period, showing the signed difference and a Reconciled, Mismatch, Period only or Pending status (pending until a settlement import covers the period) from the same comparison rule the Daily and Reconciliation reports use (issue #1262), with the same tolerance, filters, CSV/XLSX columns and availability labelling as the rest of the report; the calculated expectation stays separate from the imported actual and from the existing net reimbursement figure.
- CSV/XLSX exports that use the same backend calculations as the UI.
- Microsoft Entra sign-in and delegated-scope API authorization (see [Authentication configuration](#authentication-configuration)).
- Owner-only business settings — name, contact email, ABN, GST registration, time zone and the Australian state or territory the business trades in, with a confirmation before a time zone change (see [Business settings (Admin page)](#business-settings-admin-page)).
- A **Plan page** every member can reach: the business's current plan, its attachment storage and connected-machine standing, and the Free/Starter/Pro comparison from the server's own catalogue (see [The Plan page](#the-plan-page-issue-970)).

## Technology

| Area | Stack |
| --- | --- |
| API | ASP.NET Core Web API, .NET 10 |
| Persistence | EF Core 10, SQLite, code-first migrations |
| Frontend | Angular 19 standalone components, TypeScript, RxJS, Tailwind CSS |
| Authentication | Microsoft Entra ID, `Microsoft.Identity.Web` (API), MSAL (`@azure/msal-angular`/`@azure/msal-browser`, SPA) |
| Tests | xUnit, Moq, EF Core InMemory and SQLite; Jest and node:test on the frontend/automation side; Playwright for the browser-level end-to-end suite (opt-in) |
| Integrations | Nayax Lynx API and imported reimbursement/workbook data |
| Observability | Azure Monitor OpenTelemetry (`Azure.Monitor.OpenTelemetry.AspNetCore`) to Application Insights, enabled by configuration |
| Hosting | Azure App Service and Azure Static Web Apps |
| Automation | GitHub Actions |

## Architecture

The application is a modular monolith with separate API and browser deployments. The backend's incremental move to pragmatic Clean Architecture with vertical feature slices is complete: `InventoryApi` is the HTTP boundary and composition root, `Inventory.Application` holds the use cases and ports, `Inventory.Domain` the deterministic rules and `Inventory.Infrastructure` the adapters, and architecture tests fail if business logic or persistence returns to the API project. The Angular frontend remains standalone and is moving toward feature-local pages, components, data access, and contracts.

```mermaid
flowchart LR
    UI["Angular UI"] --> Client["Typed API services"]
    Client --> API["ASP.NET API"]
    API --> Data["EF Core / SQLite"]
    API --> External["Nayax and documents"]
```

Business calculations stay authoritative on the backend. The UI owns navigation, interaction state, accessibility, and presentation without recreating inventory or accounting formulas.

See [docs/architecture.md](docs/architecture.md) for the current system, target boundaries, frontend structure, financial rules, and incremental migration tracks, and [docs/automation.md](docs/automation.md) for the controlled automated-development lifecycle.

## Repository map

```text
Inventory App/
├── backend/InventoryApi/          ASP.NET Core API, HTTP boundary and composition root
├── backend/Inventory.Domain/      Deterministic domain rules
├── backend/Inventory.Application/ Use cases and ports
├── backend/Inventory.Infrastructure/ Adapters and EF Core migrations (backend/Inventory.Infrastructure/Migrations)
├── backend/Inventory.UnitTests/   Pure Domain/Application backend tests
├── backend/Inventory.IntegrationTests/ Database, API, adapter and architecture backend tests
├── frontend/inventory-app/        Angular application
├── docs/architecture.md           Current and target architecture
├── docs/automation.md             Automated development lifecycle and authority model
├── evals/agent/                   Agent Evals corpus, schema and baseline report
├── .github/ISSUE_TEMPLATE/        Agent task issue form
├── .github/pull_request_template.md
├── scripts/validate.ps1           Windows/PowerShell validation
├── scripts/validate.sh            Bash validation
├── scripts/run-agent-evals.mjs    Agent Evals runner
├── scripts/validate-runner-placement.mjs  Every workflow job on the runner the INVENTORY_AGENT_SELF_HOSTED_ALL switch selects
├── AGENTS.md                      Engineering and agent safeguards
└── CLAUDE.md                      Claude Code entry point (points to AGENTS.md and docs)
```

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download) **10.0.100 or newer**. `global.json` at the repository root sets that as the **minimum** .NET 10 SDK feature band with `rollForward: latestFeature`, so any newer 10.0 feature band or patch you have installed is used, while an SDK older than 10.0.100 — or a newer major SDK such as 11.0 — is not. Install a 10.0 SDK if `dotnet --version` run in the repository directory reports an error instead of a 10.0 version.
- [Node.js 20.11+ or 22](https://nodejs.org/) and npm

A global Angular CLI installation is not required; the npm scripts use the repository's locked CLI version.

## Run locally

### 1. Start the API

From the repository root:

```bash
dotnet restore backend/InventoryApi/InventoryApi.slnx
dotnet run --project backend/InventoryApi/InventoryApi.csproj
```

The development API listens at <http://localhost:5000>. Swagger UI is available at <http://localhost:5000/swagger> while the API is running in the Development environment.

EF Core migrations are applied automatically at startup in **Development**, **Testing**, and **Production** (issue #201). Development and `Testing` do this because their database is disposable; Production does it as part of a normal deployment restart, and fails closed — logging the failure and refusing to finish starting — rather than serving requests against a schema its code does not match. The default SQLite database is `inventory.db`, resolved from the API process's working directory; local database files must not be committed. Schema migrations never assign tenant ownership or perform the business backfill, so starting the API never triggers one. Some schema migrations do rebuild tables and copy persisted rows.

Any other non-Production environment (an ephemeral integration-test or Staging database, for example) still applies nothing by default and refuses to start while any migration is pending, unless `Database:AllowAutomaticMigrationUnsafeOutsideDevelopment` is set to `true` for that disposable database; the setting has no effect in Production, which always migrates automatically regardless. The explicit `migrate-database` command remains available for diagnostics and manual use — inspecting what a pending deployment will apply, or applying a high-risk migration ahead of a deployment window under review — from a source tree with the SDK:

```bash
dotnet run --project backend/InventoryApi -- migrate-database --dry-run
dotnet run --project backend/InventoryApi -- migrate-database --apply
```

or, from the deployed application (`dotnet publish` output, which has no SDK or sources, so `dotnet run --project` is unavailable):

```bash
dotnet InventoryApi.dll migrate-database --dry-run
dotnet InventoryApi.dll migrate-database --apply
```

#### Business/tenant bootstrap

Business data is owned by a `Business` record. Applying the schema creates no application `Business` — but it does not follow that there are no tenant-owned rows: seeded or pre-existing legacy rows carry `BusinessId = 0`, which matches no business, so they are invisible to every caller until the ownership bootstrap assigns them. Either way a signed-in caller sees an empty dataset until the bootstrap runs. This is the intended fail-closed state — the data is unowned, not lost — and the API logs an error at startup while it persists.

The mapping from Microsoft Entra identities to that business is human-supplied and is never committed. `appsettings.json` ships the `BusinessBootstrap` section empty; supply real values through user secrets locally:

```bash
cd backend/InventoryApi
dotnet user-secrets set "BusinessBootstrap:BusinessName" "<business name>"
dotnet user-secrets set "BusinessBootstrap:Members:0:DirectoryTenantId" "<your Entra tid claim>"
dotnet user-secrets set "BusinessBootstrap:Members:0:ObjectId" "<your Entra oid claim>"
```

Then assign ownership. The dry run measures and rolls back; `--apply` must be typed explicitly:

```bash
dotnet run --project backend/InventoryApi -- bootstrap-business --dry-run
dotnet run --project backend/InventoryApi -- bootstrap-business --apply
```

On a deployed application use `dotnet InventoryApi.dll bootstrap-business --dry-run` / `--apply` instead.

The command is restart-safe and idempotent: it only ever touches rows that are still unassigned. See [docs/tenant-rollout.md](docs/tenant-rollout.md) for the reviewed production sequence.

#### Migrating documents to Azure Blob storage

Uploaded purchase and operating-expense documents can be stored on the filesystem (the default)
or in a private Azure Blob container, selected by `DocumentStorage:Provider`. Moving the
documents already on disk into the container is a separate human-invoked command. It requires
`DocumentStorage:Provider=AzureBlob` with `BlobServiceUri` and `ContainerName`, authenticates
with `DefaultAzureCredential` — no account key, SAS token or connection string — and refuses to
run against the filesystem default:

```bash
DocumentStorage__Provider=AzureBlob dotnet run --project backend/InventoryApi -- migrate-documents --dry-run
DocumentStorage__Provider=AzureBlob dotnet run --project backend/InventoryApi -- migrate-documents --apply
```

On a deployed application use `dotnet InventoryApi.dll migrate-documents --dry-run` / `--apply`
instead. Exactly one of the two flags must be given.

The provider is supplied as a process-local override, not by changing the deployed application's
own setting: the running API reads the same `DocumentStorage:Provider`, so switching it
persistently would move live document reads to the container before anything had been copied or
verified.

### Reconciling attachment storage against the records (issue #968)

A document's bytes live outside the database, so storage and records can disagree in three ways
that nothing inside the application can see. `reconcile-attachment-storage` is the operator's read
of that, per business, against whichever storage the deployment is configured with:

```bash
dotnet run --project backend/InventoryApi -- reconcile-attachment-storage --dry-run
dotnet run --project backend/InventoryApi -- reconcile-attachment-storage --apply
```

On a deployed application use `dotnet InventoryApi.dll reconcile-attachment-storage --dry-run` /
`--apply` instead. Exactly one of the two flags must be given; a dry run writes nothing.

It reports, for each business, the records whose file is **missing**, the records whose attachment
size was **never recorded**, and the stored files **no record refers to**. An `--apply` writes one
thing and one thing only: a size filled in from the stored file itself. **It never deletes
anything** — an orphan file is reported for a human to decide about, because deleting a business's
receipt cannot be undone — and it never guesses: a size that cannot be read from storage stays
unknown and is reported as a missing file. It exits `0` when nothing needs attention and `1` when
something does, so an apply can be gated on a clean dry run. Running it again is safe and changes
nothing new.

The dry run writes nothing and reports what an apply would do. An apply copies each document to
`tenants/{businessId}/purchases|expenses/{storedFileName}`, where the business is read from the
record that owns the document, and verifies the copy by size and SHA-256 before counting it as
migrated. Reruns are safe and source documents are never deleted.

**Do not run this against production from this description.**
[docs/document-storage-rollout.md](docs/document-storage-rollout.md) is the canonical procedure:
prerequisites, how to read the report, what must be reviewed before an apply, how to verify, and
why the runtime provider is switched only afterwards.

#### Migrating the Nayax connection into the business

Every Nayax call uses the calling business's own encrypted connection record (issues #518 and #520),
and the credential this application has used so far is in global configuration (`NayaxLynx__*`).
Moving that configured operator id and access token into the existing business's record is a separate
human-invoked command, and until it has run that business has no Nayax connection:

```bash
dotnet run --project backend/InventoryApi -- migrate-nayax-connection --dry-run
dotnet run --project backend/InventoryApi -- migrate-nayax-connection --apply
```

On a deployed application use `dotnet InventoryApi.dll migrate-nayax-connection --dry-run` /
`--apply` instead. `--apply` must be typed explicitly; neither flag is a dry run, and both together
are refused.

The dry run writes nothing at all and reports the business it resolved, the configured operator id,
what is stored today and the change an apply would make. The access token is never printed, logged
or included in a message. An apply stores the credential encrypted and marks the connection
`Ready`, because that token is the one already in production use — the command never calls Nayax.
It is one transaction, committed only once both land, and every run reports a `Database` line
stating whether anything changed, so a failed apply leaves nothing behind and says so.
Re-running changes nothing — including the connection's status, which a re-run leaves exactly as it
is even when it is not `Ready`. It refuses, writing nothing, unless the ownership bootstrap is complete
for exactly one business, that business is the one `bootstrap-business` adopted, no *different*
credential is already stored, and a `NayaxTokenProtection` key is provisioned.

A new business does not need this command: an Owner connects their own Nayax account from the
application, through the wizard on Admin → Integrations (see
[Connecting Nayax (Admin page)](#connecting-nayax-admin-page)). The command exists for the business
whose credential was already in global configuration before that wizard did.

**Do not run this against production from this description.**
[docs/tenant-rollout.md § Migrating the Nayax connection into the business](docs/tenant-rollout.md#migrating-the-nayax-connection-into-the-business-issue-519)
is the canonical procedure, including the cutover window around issue #520, how to verify Nayax
afterwards and when the global settings may be removed.

#### Deciding which product an unresolved sale belongs to

Since issue #758 every stored sale records the local product it belongs to in its own column, and
the release's migration fills that column from the identifiers each sale already carries. It
deliberately refuses to guess in two cases: a sale whose stored number names one product directly
and a *different* one through a recorded provider id, and a sale no unambiguous product name covers.
A human names the product instead:

```bash
dotnet run --project backend/InventoryApi -- resolve-nayax-sale-products --dry-run
dotnet run --project backend/InventoryApi -- resolve-nayax-sale-products \
    --decide 4821=5001 --decided-by "A. Operator" --apply
```

On a deployed application use `dotnet InventoryApi.dll resolve-nayax-sale-products --dry-run` /
`--apply` instead. `--apply` must be typed explicitly; neither flag is a dry run, both together are
refused, and `--decided-by` is required with a decision because who decided is part of the audit
row.

The dry run writes nothing and lists, per business, every unresolved sale with its own key, its
transaction, its machine, its reported product name, both recorded candidate products where there
are any, whether it carries a historical cost today, and whether exactly one product's name
attributes it today. Those last two counts matter: **the application refuses to start while any sale
that is costed today has no product**, because such a sale would otherwise be dropped from every
future cost replay while still carrying COGS, and **while any sale a product's name attributes today
has no product**, costed or not, because every reader gave it that product until this release. The
command applies no migration, so it is runnable exactly when startup is refusing for either reason.

A decision names the sale by the key the dry run prints — there is no business flag, and the
business is the one the stored sale belongs to. Each applied decision fills only a product that is
still absent and appends an audit row with the candidates, the chosen product, who decided and when,
so re-running one writes nothing and can never move a sale off a product it already carries.

**Do not run this against production from this description.** See
[docs/architecture.md § The sale's own product](docs/architecture.md#the-sales-own-product-issue-758)
for the model, the migration steps and what the failure gate guarantees.

#### Grandfathering existing businesses onto Pro

[Business plans](#business-plans-free-starter-and-pro) are enforced only once a human has run this
command and it has recorded its completion marker (issue #966). It gives every business that was
already trading a **Pro grant with no end date**, so switching enforcement on cannot downgrade a
business that is using the application today:

```bash
dotnet run --project backend/InventoryApi -- grandfather-business-plans --dry-run
dotnet run --project backend/InventoryApi -- grandfather-business-plans --apply
```

On a deployed application use `dotnet InventoryApi.dll grandfather-business-plans --dry-run` /
`--apply` instead. `--apply` must be typed explicitly; neither flag is a dry run, both together are
refused, and there is **no flag for a cutoff, a plan or a business** — a command line that could
name a business would be a way to grant Pro to one that was not entitled to it.

- **The cutoff is recorded once and never moves.** The first apply fixes it from the clock before
  any grant is written; every later run reads it back and grants by it. A dry run records nothing
  and reports the instant an apply would fix.
- **Eligible:** a business created before the cutoff whose status at the cutoff was Active or
  Deactivated — trading, or offboarded after having traded. **Not eligible:** a pending or rejected
  application, anything created at or after the cutoff, and an application that was *decided* at or
  after the cutoff, which is how a pending application approved later still starts on Free even when
  the command is run again afterwards.
- **Safe to rerun.** Each business's grant is one transaction that inserts only if that business
  holds no grandfathered grant, with a unique index underneath it, and the completion marker is
  written last. An interrupted run therefore leaves some businesses granted, the cutoff fixed and
  **nothing enforced** — rerunning finishes the rest by the same cutoff. A run after completion
  changes nothing and says so. A grant's end date, if an owner sets one later, survives a rerun
  untouched.
- The dry run lists every business with the rule's decision about it and writes nothing at all; the
  apply lists what it granted, what already held a grant, and whether the completion marker was
  written. Neither prints a business name, a member or a credential.

It is independent of `Subscriptions__EnforcementEnabled` — this is the step run *before* enforcement
is switched on — and it writes nothing but those grants and its own record: no business's status, no
billing subscription and nothing else a business owns.

**Do not run this against production from this description.** See
[docs/architecture.md § Business subscriptions and plan entitlements](docs/architecture.md#business-subscriptions-and-plan-entitlements-issue-966)
for the state model, the entitlement rule and the rollout order.

Granting a plan to **one** business - a trial, a pilot site or a complimentary plan, without billing
it - is the Super Admin's separate action on the Businesses page, described under
[Super Admin businesses API](#super-admin-businesses-api).

#### Recording each business's connected-machine count

The daily job of issue #978. It records today's connected-machine count for every business whose plan
has its machines counted and that has not been counted yet today — the dated evidence the extra-machine
billing of issue #969 is charged from (see
[Connected machines and the Pro allowance](#connected-machines-and-the-pro-allowance-issue-978)):

```bash
dotnet run --project backend/InventoryApi -- snapshot-connected-machines
```

On a deployed application use `dotnet InventoryApi.dll snapshot-connected-machines` instead.

- **It takes no arguments at all** — no business, date, account series, count or limit. Which
  businesses are counted is the plan records' answer, the day comes from the clock, and the account
  series comes from each business's own stored connection.
- **It is bounded and makes at most one Nayax call per business**: at most 100 fleet reads per run,
  and reaching that bound is reported and logged. A business whose plan is not counted, whose Nayax
  connection cannot be used, or that has already been counted today costs no call at all.
- **Safe to run twice.** A second run on the same day records nothing. A business whose read failed is
  logged, nothing is stored for it, and the next run is the retry; its last complete count remains and
  is reported as stale with its age.
- **It applies no migration** and refuses to run against a schema with pending ones. Exit code `0`
  when the run completed, `1` when it was refused or any business's attempt failed.
- **Most counts come from ordinary use of the application**: a complete fleet read any page already
  makes records that day's count, so this job only tops up the businesses nothing read the fleet for.
  **Putting it on a schedule is a deliberate operator step** — the same App Service WebJob mechanism as
  the [database backup](#database-backup-and-restore) — and is not configured by this release.

### 2. How the frontend finds the API

Nothing to configure locally. `ConfigService` resolves the API base URL to `/api` whenever the application is served from `localhost` or `127.0.0.1`, and the development proxy forwards `/api` to <http://localhost:5000>. Any other origin is a deployed one and uses `apiBaseUrl` from `frontend/inventory-app/src/assets/config.json`, which holds the deployed Azure API URL. Do not edit that tracked file to switch between local development and deployment, and do not commit a personal endpoint.

### 3. Start the frontend

In a second terminal, from the repository root:

```bash
npm --prefix frontend/inventory-app ci
npm --prefix frontend/inventory-app start
```

Open <http://localhost:4200>. The `start` script builds the Tailwind stylesheet and starts the Angular development server.

### 4. Sign in

Opening the application signed out shows the public Restockroo landing page at `/` (see [The public landing page](#the-public-landing-page) below); everything else requires a Microsoft Entra sign-in. Click **Sign in** on the landing page or in the header; it redirects to Microsoft, and after sign-in redirects back to `/auth` (`AuthCallbackComponent`) before continuing to the requested page. `/auth` itself is intentionally public (not behind `MsalGuard`) so the redirect can complete; every other route except the landing page requires an authenticated session with the delegated `access_as_user` scope, enforced again by the API (`401` with no token, `403` without the scope).

A deployment that has a customer identity tenant configured offers a choice first, on the public `/sign-in` page: **Continue with Google or email** or **Sign in with a Microsoft account** — see [Signing in with Google](#signing-in-with-google-issue-711) and [Signing in with an email address and password](#signing-in-with-an-email-address-and-password-issue-712) below. With no such tenant configured, which is the state in source control, nothing changes: **Sign in** redirects straight to the workforce authority with no extra page and no extra click.

The sign-in page itself is unchanged by issue #1259: the Microsoft-hosted flow stays exactly as it is, and the agreement to the published Terms of Use and Privacy Policy is collected at the two moments the Terms themselves name — applying for a business and accepting an invite (see [Starting a business: self-service onboarding](#starting-a-business-self-service-onboarding) and [Accepting an invite](#accepting-an-invite)). Once signed in, both documents are linked from the account menu in the header, each opening in a new tab; signed out, they are in the landing page footer.

Since issue #957 `/sign-in` is drawn like the landing page, in the public layout with no application sidebar or header: a Restockroo header linked to `/home`, a **Back to home** link, and one card headed **Sign in to Restockroo**. Google and email stay one action because they are one Microsoft-hosted flow, where creating an account and resetting a password also happen. The card keeps the warning visible that each sign-in method is a separate account, which does not share business access with the others, so an existing user should sign in the way they did before. The longer verification-code and password-reset help is in a **Help with verification codes and passwords** section that opens on demand. Only the presentation changed: the authorities offered, the redirect each action starts, the return destination and the error handling are the same.

## Authentication configuration

Authentication uses Microsoft Entra ID (Azure AD): ASP.NET Core / `Microsoft.Identity.Web` validates bearer tokens on the API, and the Angular SPA signs users in with MSAL (`@azure/msal-angular`, `@azure/msal-browser`). See [docs/architecture.md](docs/architecture.md#authentication-and-authorization) for the full boundary description.

Non-secret configuration already committed to the repository:

- **API** (`backend/InventoryApi/appsettings.json`, `AzureAd` section): `Instance`, `TenantId` (`common`, multi-tenant), `ClientId` (the API app registration's public application ID), and `Scopes` (`access_as_user`). These identify the API for token validation; no client secret is used or required.
- **SPA** (`frontend/inventory-app/src/app/auth-config.ts`): the SPA app registration's client ID, the API's `api://<api-client-id>/access_as_user` scope, and the redirect URI (`<origin>/auth`). The same file holds `externalIdSettings`, the second authority's four identifiers, **empty** in source control — see [Signing in with Google](#signing-in-with-google-issue-711).

Human-controlled Entra portal setup this configuration depends on (not part of this repository, and not something an agent may change):

- App registrations for the API and the SPA, with the API exposing the `access_as_user` scope and the SPA's platform configured for the redirect URIs it actually uses (`http://localhost:4200/auth` for local development, and the deployed Static Web App origin's `/auth` for production).
- The SPA registration's API permissions granting delegated `access_as_user` access to the API app registration.

### Customer identity: a second trusted issuer (issue #710)

The API can also validate bearer tokens from **one** Microsoft Entra External ID tenant beside the workforce sign-in above, which is the token-validation half of the approved design in [docs/identity-provider-decision.md](docs/identity-provider-decision.md) (issue #709, under #708). Everything is in `backend/InventoryApi/Auth/ExternalIdentity/`, and [docs/architecture.md § Trusted issuers and the two bearer schemes](docs/architecture.md#trusted-issuers-and-the-two-bearer-schemes-issue-710) describes the boundary in full.

**What has shipped, and what has not.** The API accepts tokens from a configured External ID tenant and resolves the same validated `(tid, oid)` actor it always has; a customer identity that holds no membership gets `403` and no business data. Since issue #711 the Angular application offers the Google journey against that tenant too, and since issue #712 the local email-and-password journey through the same hosted flow — see [Signing in with Google](#signing-in-with-google-issue-711) and [Signing in with an email address and password](#signing-in-with-an-email-address-and-password-issue-712) below. Identity linking is **deferred** (#713), so the same person signing in a different way is a different actor with no membership and no inherited access. Issue #714 has completed the automated half of the consolidated validation — the provider × account-state × role matrix, identity separation, the threat-model rows and the rollback rehearsal — and recorded every hosted-provider check as **not verified**: see [Rollout verification, staging smoke tests and rollback](#rollout-verification-staging-smoke-tests-and-rollback-issue-714) below. **Enabling the new sign-in in production is still gated on those human staging checks and a recorded go/no-go decision.**

**Configuration, all of it non-secret, none of it committed.** The `ExternalId` section in `appsettings.json` ships with three **empty** identifiers, which is both the fail-closed state and the rollback lever: with them empty the second bearer scheme is not registered at all, every External ID token is rejected, and workforce sign-in is untouched. A half-filled or malformed section means the same thing and is logged as a startup error. Supply the values per environment with `dotnet user-secrets` locally or application settings in Azure:

- `ExternalId__Instance` — the tenant's authority host, `https://<tenant-subdomain>.ciamlogin.com/`
- `ExternalId__TenantId` — the External ID tenant's GUID
- `ExternalId__ClientId` — the GUID application ID of the API app registration **in that tenant**, which is a different registration from `AzureAd:ClientId` because an app registration belongs to one tenant and each scheme validates only its own audience

None of these is a credential: the API validates tokens with the authority's published signing keys and the SPA is a public client using authorization code with PKCE, so neither holds a client secret and no Key Vault reference is needed — the same classification the `PlatformAdmin` pair already has. Reverting to workforce-only sign-in is clearing these settings: no deployment, schema change or data step is involved, and memberships created through the new issuer are retained and work again if the settings are restored.

Human-controlled portal setup this depends on (no agent may perform any of it, and the API deliberately does not check that it was done):

- Create the External ID tenant, register the API application in it with an `access_as_user` delegated scope, and register the SPA as a PKCE public client with exactly the redirect and post-logout URIs in use.
- Configure the Google identity provider in the tenant — its OAuth client secret lives in the provider, never in this repository — and the local email/password sign-up with its verification and password reset.
- Create the sign-up/sign-in **user flow**, enable the intended providers inside it, and associate the SPA application with it. None of those three steps is implied by the registrations above, and the journeys simply do not appear without them.
- Decide each registration's accepted access-token version; the API pins both audience spellings (`<client-id>` and `api://<client-id>`), so either one validates.
- Keep the administration of that tenant separate from the `PlatformAdmin` pair, which stays a workforce identity: the same object ID presented from the customer identity tenant is a different actor and reaches no platform-admin endpoint.

### Signing in with Google (issue #711)

Google sign-in is the **hosted** customer identity journey: the SPA redirects to the configured External ID tenant's own sign-up/sign-in user flow, where a human has enabled Google as a built-in identity provider, and the API receives a token that *tenant* issued. The application never talks to Google, never exchanges a Google ID token, sends no provider hint or query parameter of its own, and reads nothing from the upstream Google subject — the actor is the validated `(tid, oid)` pair exactly as for every other sign-in. Design: [docs/identity-provider-decision.md](docs/identity-provider-decision.md) § 4 journey C and § 9; boundary: [docs/architecture.md § The sign-in choice and the Google journey](docs/architecture.md#the-sign-in-choice-and-the-google-journey-issue-711).

**What a person sees.** With a customer identity tenant configured, a signed-out visitor reaches the public `/sign-in` page instead of being redirected automatically — the authority has to be chosen explicitly, once, before any redirect — and it offers the customer identity action, **Continue with Google or email** (named for both journeys since issue #712 added the local journey to the same hosted flow, and shortened by issue #957), beside **Sign in with a Microsoft account** (a work, school or personal Microsoft account: the `common` authority's app registrations accept all three). The choice is remembered in `localStorage`, so a reload, a new tab and a token refresh go back to the authority that issued the session; signing out forgets it, so the next person chooses again. Each tab pins its own snapshot of that choice for as long as it is open, so a second tab changing it cannot alter the authority this tab is already signing in against. A cancelled or failed hosted sign-in returns to `/sign-in` with the reason and the same two choices and starts no further redirect by itself. The page the visitor originally asked for is carried across in the tab's `sessionStorage` and handed to MSAL as the redirect start page; it comes from the router state, never from a URL parameter, and an absolute, protocol-relative, `/auth` or `/sign-in` destination is refused. **It survives a cancelled or failed attempt**, so pressing an action again returns the person to the page they were going to — an invite acceptance page included — rather than to the dashboard; it is released when a sign-in completes, and trying again never extends its 15-minute window.

**Google sign-in grants nothing by itself.** A Google identity that nobody invited lands on the existing welcome page with `NoMembership`, and that page now says plainly that each way of signing in is a separate account: a member who normally uses their work account and then signs in with Google gets a *new* actor with no membership, no role and no inherited access. Nothing is linked by a matching email address — an address is display-only data here and decides nothing — and Google sign-in on its own never redeems an invite. Joining a business is still the existing invite or onboarding journey.

**Configuration, non-secret, and empty in source control.** The four SPA identifiers live in `externalIdSettings` in `frontend/inventory-app/src/app/auth-config.ts`, empty for the same reason the API's `ExternalId` section is: empty is the fail-closed shipped state and the rollback lever. While any of them is empty or the instance is not an `https` authority, the second authority does not exist — no Google action is rendered, no second MSAL instance can be built, and the application signs in exactly as it did before. Fill them in per deployment (they are build-time values, so changing them is a build):

- `instance` — the tenant's authority host, `https://<tenant-subdomain>.ciamlogin.com/`
- `tenantId` — the External ID tenant's GUID
- `clientId` — the **SPA** app registration in that tenant, which is a different registration from the workforce SPA client id above
- `apiClientId` — the **API** app registration in that tenant, whose `access_as_user` scope the SPA asks for

MSAL partitions its token cache by client id and authority, so those distinct client ids are what keep the two authorities' caches apart; the token request names `openid` and `profile` explicitly, because External ID issues `oid` and `tid` only when `profile` is asked for and they are the whole identity the API reads. None of these values is a credential: the SPA is a PKCE public client and holds no client secret, and the Google OAuth client secret exists only inside the External ID tenant's provider configuration — never in this repository, a pipeline or an application setting.

Human-controlled setup this depends on, in addition to the External ID portal work listed above (no agent may perform any of it):

- Create the Google OAuth client in Google Cloud and register its client id and secret **in the External ID tenant**.
- Enable Google inside the tenant's sign-up/sign-in **user flow** — enabling a provider at tenant level is not the same as offering it in a flow — and associate the SPA application with that flow.
- Register `http://localhost:4200/auth` and the deployed Static Web App origin's `/auth` as redirect URIs, and the origins as post-logout URIs, on that tenant's SPA registration.

**Staging verification before production activation (human, not automated).** Configuring a provider is not the same as a person being able to use it, so a human confirms in staging, with a test identity they created, that: `/sign-in` offers the customer identity action; the hosted page actually offers Google and a new Google user can complete the journey end to end; the SPA returns to `/auth` and acquires an API access token for `access_as_user`; the decoded token carries a GUID `oid` and the External ID `tid`; the API accepts it and the identity resolves **no** membership, so every business endpoint answers `403` and the application shows the welcome page; cancelling on the hosted page returns to `/sign-in` with the cancellation explained and no loop; an invite link opened before signing in still lands on `/invite` afterwards and is redeemable within its window, **including when the first attempt was cancelled and the second one completed**; and existing workforce sign-in is unchanged on the same build. A journey that is configured but not offered, or offered but not completable, is a failed phase. Record the result with the design's § 13 checklist; the consolidated run across both issuers is [docs/identity-rollout-verification.md § 3](docs/identity-rollout-verification.md#3-the-staging-smoke-tests-a-human-runs), which is the checklist to work from.

MSAL's protected-resource map (`buildProtectedResourceMap` in `auth-config.ts`) is built from `ConfigService.apiBaseUrl`, the same value every HTTP call uses (see [above](#2-how-the-frontend-finds-the-api)), so the bearer token attaches correctly to `/api/*` locally and to the deployed absolute API URL in production, without any code or configuration change between environments. The one exception is `{apiBaseUrl}/public/*`, the anonymous customer feedback calls (issue #1412), which the map lists first with no scope so MSAL never attaches a token to them, even for someone who is signed in. `ConfigService` loads `assets/config.json` on the raw `HttpBackend` rather than the intercepted `HttpClient`, so the MSAL interceptor cannot be constructed — and cannot capture a stale API base URL — before that load has finished.

Protected business documents (purchase documents and operating-expense supporting documents) are stored outside the API's web root and are served only by the authenticated `/api/purchases/{id}/file` and `/api/operating-expenses/{id}/attachment` endpoints. The API registers no static-file middleware, so these documents have no anonymous URL; the frontend fetches them through `HttpClient` and renders them from a temporary object URL. Since issue #1167 an operating expense and its supporting document are added and edited on their own pages, `/expenses/new` and `/expenses/:id/edit`, rather than in a card on the `/expenses` register, under exactly the same attachment rules: the same upload, the same replacement of a stored document by a newly chosen one, no remove action, and the server still the sole authority on size, type and the business's storage quota.

Azure Static Web Apps direct navigation (including the `/auth` redirect landing) is handled by `frontend/inventory-app/src/staticwebapp.config.json`, which rewrites unmatched paths to `/index.html` so the Angular router — not a platform 404 — handles them.

### Signing in with an email address and password (issue #712)

A customer can register and sign in with **any deliverable email address**, a custom company domain included, without holding a Microsoft or Google account. It is the *same* hosted journey as Google sign-in above — the same External ID tenant, the same user flow, the same SPA and API registrations — so there is no extra identifier, flag or setting to fill in, and the one customer identity action on `/sign-in` names both: **Continue with Google or an email address**. Design: [docs/identity-provider-decision.md](docs/identity-provider-decision.md) § 4 journey D and § 16; boundary: [docs/architecture.md § The local email and password journey](docs/architecture.md#the-local-email-and-password-journey-issue-712).

**No credential ever reaches this application.** There is no password field, registration form, verification page or recovery link anywhere in it, and no password, password hash, verification code, reset code or recovery token is received, stored, logged or put in a URL. Creating the account, verifying the mailbox with the one-time code Microsoft emails, signing in, and resetting a forgotten password all happen on the provider's hosted pages; the sign-in page says so, says Inventory Manager never sees a password and cannot reset one, and tells a person whose verification or reset code has expired to start again from `/sign-in`, where the hosted page issues a new one. A refused sign-in shows one generic application-authored sentence and never the provider's own error text, so it does not disclose whether an address has an account here.

**Signing in grants nothing by itself.** A newly verified customer who nobody invited lands on the existing welcome page with `NoMembership` and `403` from every business endpoint, exactly like a Google or workforce stranger; joining a business is still the invite or onboarding journey. Nothing is linked by a matching mailbox: registering an address an existing member already uses creates a separate actor with no membership, no role and no inherited access, a duplicate registration of one address is a second actor again, and an email change or password reset at the provider changes no `(tid, oid)` and therefore cannot move or widen a membership.

#### Provider controls, and what a human must configure

Recorded from the design's § 13 verification (checked against Microsoft's published External ID documentation on 18 October 2026, not against a provisioned tenant). These are the controls to set while configuring the user flow, and the gaps to accept or cover deliberately:

| Control | What the provider offers | Human action |
| --- | --- | --- |
| Mailbox verification | A one-time email code during sign-up, **before the account exists**, so an unfinished registration produces no account and no token. "Email with password" is the default local option | Enable email with password in the user flow and confirm the verification step is on |
| Password handling | Stored and checked entirely by the provider; this application never receives one. **Password policy configurability is unconfirmed** | Check the policy the tenant actually applies and record it |
| Account recovery | Self-service password reset sends a code to the mailbox; SMS reset is available as a paid add-on | Enable self-service password reset in the flow and verify the entry point on the hosted page |
| MFA | Email one-time code (no extra charge), SMS (paid add-on, billed per message by country), and passkeys for local accounts | Decide which methods are enabled, and record the decision with the staging result |
| Lockout / throttling | Smart lockout and basic HTTP protections are on by default. **There is no built-in per-IP throttling setting** | Accept the defaults, or put a WAF in front; raise per-IP limiting as its own issue if the data warrants it |
| Bot / sign-up fraud | **Not built in.** It needs a third party (Arkose Labs, HUMAN Security) or a WAF (Cloudflare, Akamai, Azure WAF) | Decide explicitly before enabling self-service onboarding, which stays `false` (`SelfServiceOnboarding:Enabled`) until then |
| Cost | Free for the first 50,000 monthly active users; add-ons (SMS included) have no free tier | None at the current single-business scale |

**Residual limitations, stated rather than worked around.** Bot and sign-up fraud protection and per-IP throttling are not provided and are not implemented here, so a free identity remains cheap to create — which is why `SelfServiceOnboarding:Enabled` stays off and the per-identity application rate limit is not relied on as an anti-abuse control (design § 11, T6). The password policy in force is whatever the tenant is set to and has not been confirmed. Nothing above is verified against a real tenant by this change: it is the documented capability set a human configures and then confirms in staging.

**Staging verification before production activation (human, not automated).** With a test identity they created, a human confirms in staging that: the hosted page offers the email-with-password option; a new customer can register, receive the verification code and complete sign-up end to end; the SPA returns to `/auth`, acquires an API access token for `access_as_user`, and the decoded token carries a GUID `oid` and the External ID `tid`; the API accepts it and resolves **no** membership, so every business endpoint answers `403` and the application shows the welcome page; signing in again with the same address and password works, and a wrong password shows the provider's own message on its own page and never reveals anything here; **forgot password** reaches the hosted reset journey, a reset code arrives, and an **expired or already-used** code is refused on that page — after which starting again from `/sign-in` issues a new one; cancelling the hosted journey returns to `/sign-in` with the cancellation explained and no loop; an invite link opened before signing up still lands on `/invite` afterwards and is redeemable inside its 15-minute window, which the longer registration round trip makes the case worth timing (extending that window would be its own reviewed decision); the same mailbox used through Google or a workforce Microsoft account produces a *separate* account with no membership and no inherited role; and existing workforce sign-in is unchanged on the same build. A journey that is configured but not offered, or offered but not completable, is a failed phase. Record the result with the design's § 13 checklist; the consolidated run across both issuers is [docs/identity-rollout-verification.md § 3](docs/identity-rollout-verification.md#3-the-staging-smoke-tests-a-human-runs), which is the checklist to work from.

**Authentication identifies a person; business ownership decides what they may see.** Accepting sign-ins from multiple Microsoft Entra tenants (`TenantId: "common"`) only authenticates a user. Data isolation is a separate boundary, established by issue #64: the validated `(tid, oid)` claim pair is mapped to an application-owned **Business** through explicit `BusinessMembership` rows, and every tenant-owned read and write is scoped to that business centrally in `AppDbContext`. A signed-in account with no usable membership receives `403` and no business data — it fails closed rather than falling back to "see everything". The business ID is never accepted from route, query, form, or JSON input. There are exactly three endpoints such an account may still reach, all on a reviewed allowlist the build enforces, and none names an existing business or reads business data. `GET /api/me/account-state` (issue #523) answers only with the state that account is in — `Member`, `NoMembership`, `ApplicationPending`, `ApplicationRejected`, `MembershipRevoked`, `BusinessDeactivated` or `MembershipAmbiguous` — so the application can show the right screen instead of a bare error. `POST /api/invites/redeem` (issue #532) takes an invite token an Owner created and nothing else, and creates that account's **own** membership in the business the invite belongs to, with the role the invite grants; it returns only that role, and an unusable token and an account that already belongs somewhere are both refused with one fixed sentence. `POST /api/onboarding/business-applications` (issue #541) is the self-service application described [below](#starting-a-business-self-service-onboarding), behind a flag that is off by default. The `403` every other endpoint returns is unchanged, for all three of those callers.

**The Angular application reads that state before any business call and shows the screen it calls for** (issue #529). `Member` reaches the page asked for. `NoMembership` goes to a welcome page offering **I have an invite link** — paste the link or the code from it, or open the link directly — and, when `onboardingEnabled` is true, **Start a new business**, which opens the business application form at `/apply` (issue #543): business name, contact email (starting as the signed-in account's own address), optional ABN, a stated yes or no for GST registration, a time zone chosen from the browser's IANA list, and the Australian state or territory the business trades in — one of NSW, VIC, QLD, SA, WA, TAS, ACT or NT, chosen rather than defaulted, because a time zone cannot tell NSW from the ACT (issue #933). The form checks each field with the API's own rules and sentences before sending anything, shows any refusal the API returns (an account that already belongs to a business, a different application already waiting, the rate limit, or onboarding switched off), and after a recorded application re-reads the account state and lands on the pending-approval page. `ApplicationPending` goes to a pending-approval page with a **Check again** button that re-reads the account state; once approved, it refreshes the capability cache too and loads the app as Owner. `ApplicationRejected` goes to a rejected page that shows the Super Admin's own recorded reason when there is one, and offers the same invite-link option plus **Apply again**, which opens the same form, when `onboardingEnabled` is true. `BusinessDeactivated`, `MembershipAmbiguous` and `MembershipRevoked` go to one "access unavailable" page that names no business — it says to contact the business Owner for the first and third, and support for the second. Because a revoked or released person is the one case `GET /api/me/account-state`'s `onboardingEnabled` flag can make eligible, that page also offers **I have an invite link** always and **Start a new business** only when `onboardingEnabled` is true, matching the API's own eligibility rule. A `403` from any other member endpoint shows "you don't have access to this" through the application's toast, except on one of those destination routes or `/invite/:token`, which already explain the situation themselves. None of this is a boundary: `BusinessScopeMiddleware` refuses every business call the same way regardless of what the router shows.

### Rollout verification, staging smoke tests and rollback (issue #714)

Everything above describes what the application does with a customer identity tenant. **Whether this deployment may switch one on in production is a separate question, and it is answered in [docs/identity-rollout-verification.md](docs/identity-rollout-verification.md)** — the consolidated verification matrix, the staging smoke tests a human runs, the phased enablement, the observability signals, the incident and rollback procedure, and the production go/no-go checklist.

**Three kinds of evidence, never pooled.** Synthetic API/JWT tests say what the API accepts, refuses and resolves. Synthetic browser journeys say what the SPA decides, stores and asks MSAL for. Only a human running a hosted journey in staging can say that a tenant exists, that Google or an email address is actually offered in its user flow, and that a real token carries the claims the design assumes. Each row of that matrix declares its kind and is `passed`, `failed` or **`not verified`**, and no agent may record a human row.

**Where it stands (18 October 2026).** Every synthetic row is `passed` and runs inside `scripts/validate.sh`: the provider × account-state × role matrix across both issuers (invitation redemption, applicant pending and rejected, member access, business deactivation, membership revocation, role capabilities and the Super Admin boundary), identity separation in place of the deferred linking feature (identical mailboxes across providers, one object id in two tenants, the upstream Google subject, duplicate registration, the already-a-member conflict), the threat-model rows T1, T2, T3, T6, T8, T9 and T10, the browser journeys (provider switching and cache separation, external return URLs, an interrupted invite journey, a cancellation, a disabled or misconfigured route), and the design's § 15 rollback rehearsal — which retains memberships and live invites, restores access unchanged, keeps the legacy Super Admin recovery route working while the new sign-in is off, and leaves no bearer token, invitation token or mailbox in the logs. Every hosted-provider row is **`not verified`**, because no External ID tenant is provisioned for these deployments and no agent may create one.

**Rollback, in one sentence.** Clear `ExternalId__Instance`, `ExternalId__TenantId` and `ExternalId__ClientId` and restart — a settings edit on the build already deployed, no deployment of its own — and the second bearer scheme is not registered, every External ID token is refused, workforce sign-in is untouched, and the memberships, roles and outstanding invites created through the new issuer are retained and work again the moment the settings are restored. Removing the customer identity action from the browser is the SPA's four identifiers, which are build-time values and therefore a build and a deployment **of the current commit**; it is cosmetic by comparison, because the API half is what stops access. If the code itself must change, that is a focused forward fix against the current base, not a redeployment of an earlier build: this design's lack of a migration says nothing about whether an earlier whole-application build matches today's database, and [docs/identity-rollout-verification.md § 6.2](docs/identity-rollout-verification.md) states what a human must check first. Rollback cannot recover a customer identity user's access — there is no linking, so the answer for somebody who must keep working is an invitation redeemed by a workforce identity they control.

### Starting a business: self-service onboarding

A business is created in one of two ways. The legacy way is the human-invoked `bootstrap-business` command, which adopts the one existing Australian vending operation and creates it already `Active`; see [docs/tenant-rollout.md](docs/tenant-rollout.md). The other, since issue #541, is a **self-service application** behind the `SelfServiceOnboarding:Enabled` flag:

1. Somebody signs in for the first time. `GET /api/me/account-state` reports `NoMembership`, and its `onboardingEnabled` field reports whether this deployment allows an application at all.
2. They tick **"I agree to the Terms of Use and the Privacy Policy"** (issue #1259), which the form shows unticked with both documents linked, opening in a new tab; the submit button is disabled until it is ticked.
3. They `POST /api/onboarding/business-applications` with the business's name, contact email address, optional ABN, GST registration, IANA time zone and state or territory (issue #933 — one of NSW, VIC, QLD, SA, WA, TAS, ACT or NT), **and the version of those documents the page showed** (the effective date string, for example `2026-11-13`, which the page read from `GET /api/me/account-state`). All of those except the ABN are required, the GST registration must be *stated* — a missing field is a `400`, never a recorded `false` — and a state outside those eight is a `400` too, because a business's state is recorded rather than inferred from its time zone or address. A request carrying **no** accepted version, or one that is no longer current, is refused with `400` and "Our Terms of Use have been updated. Please refresh the page and try again."; nothing at all is written. That is the answer an open browser tab serving the previous frontend gets during the few minutes between the API deploy and the frontend one.
4. The server creates a **`Pending`** business with those details, makes the applicant its active **Owner**, and records **one acceptance** of the published documents, in one transaction. It decides everything the request did not: the business's identifier, its status, the applicant's role, who the applicant is (the validated `(tid, oid)` claim pair of their own token), and which version of the documents is current. The response carries only the application's name, status and submission instant — no business identifier.
5. The business is **not usable yet.** Only an `Active` business resolves, so the applicant's very next request is answered with the same `403` as before, and `GET /api/me/account-state` now reports `ApplicationPending` so the application can show them a waiting screen. The new business starts completely empty, with no Nayax connection (`NotConfigured`).
6. Approving or rejecting an application is a Super Admin decision, made through the [Super Admin businesses API](#super-admin-businesses-api) below (issue #544). Approving sets the business `Active`, so its Owner's next request is served; rejecting records a reason, which `GET /api/me/account-state` reports back to that applicant alone as `ApplicationRejected`, and releases the applicant's membership. The rejected application is kept, and the person may apply again, which creates a new business.

Who may apply: an account with **no active membership anywhere** — never a member, released, or previously rejected. An account that already holds an active membership in any business, including a `Pending` or `Deactivated` one, gets `409`. Submitting the identical application again while it is pending returns the application already waiting (`200`, same submission instant) so a lost response cannot create a second business; submitting *different* details is `409`, because changing details an operator is reviewing is a different request. Applications are rate-limited per applicant, and each one emits a structured audit event carrying the actor and the new business id and **no name, email address or ABN**. A resubmission records **no second acceptance**: it writes no application either, and the agreement the applicant gave the first time is already recorded.

**The flag is `false` in source control and must stay off in production until a human has verified the release gate** — see [docs/tenant-rollout.md § Enabling self-service onboarding](docs/tenant-rollout.md#enabling-self-service-onboarding-issue-541). With it off, the endpoint answers `404` and `onboardingEnabled` is `false`.

The journey a second live business needs is now complete end to end. The application form exists (issue #543, `/apply`, above), and the approval **user interface** of issue #510 does too: the Super Admin's own Businesses page (issue #547, see [Super Admin businesses API](#super-admin-businesses-api) above) approves, rejects, deactivates and reactivates a business and releases a member of a deactivated one. The Nayax credential is no longer a blocker either: since issue #520 every Nayax call uses the current business's own encrypted operator id and token, with no global fallback (see [docs/architecture.md § Per-business Nayax credentials](docs/architecture.md#per-business-nayax-credentials-issue-520)). An Owner can test a pasted operator id and token, save the tested pair and re-test the stored one (`/api/settings/nayax-connection/test`, `.../save`, `.../retest`; see [docs/architecture.md § Saving a tested connection and re-testing it](docs/architecture.md#saving-a-tested-connection-and-re-testing-it-issue-537)), and drives it from the connection wizard on Admin → Integrations (see [Connecting Nayax (Admin page)](#connecting-nayax-admin-page)); the connection banners of issue #539 are on the screens that depend on Nayax — the machine list and machine detail, Sync Restock, the site list and a site's products, and the pick list — so a member who cannot reach that wizard still sees why those screens have no Nayax data. The business that is live today had its credential moved in by the human-run [`migrate-nayax-connection`](#migrating-the-nayax-connection-into-the-business) command. See [docs/tenant-rollout.md](docs/tenant-rollout.md) for the bootstrap procedure and [docs/architecture.md](docs/architecture.md#tenant-ownership-issue-64) for the design.

## The public landing page

A visitor who is not signed in sees the **Restockroo landing page** at `/` (issue #954, refreshed for
the public beta by issue #1191, with its example dashboard replaced by issue #1192's refill and
supplier comparison examples): what the application does, two static examples, the optional Nayax
integration, a three-step workflow and FAQs. It makes no request to the API at all, so opening or
refreshing it never asks for a sign-in or reads any business, account or Nayax data.

- The **refill example** shows a fictional site and machine - "Banksia House" and "Banksia House VM" -
  with a short Pick List of products carrying a "To pack" and a "Loaded" quantity. "Loaded" is how
  many of each "To pack" quantity have been packed so far in that one Pick List run; the application
  does not record it as a second, separate quantity.
- The **supplier comparison example**, headed "Compare prices across supported suppliers", shows one
  fictional product's offers from the supported suppliers, with a "Lowest unit price" badge on every
  row that ties for it. It carries "Example comparison — prices and availability change." and a
  notice to confirm the product, pack size and final price with the supplier before buying. From the
  `md` breakpoint up the full comparison is shown inline; below it, a short preview stands in for it
  with a **View full comparison** button that opens the same comparison in a dialog - a native modal
  `<dialog>`, closed by Escape, the backdrop or a Close button, which returns focus to the button
  that opened it and causes no page-level horizontal scrolling. No supplier name in the example is a
  link to a real site.

- The hero reads "Know what to buy. Pack what you need.", with the lead "Manage vending stock,
  compare supplier prices and plan your next refill in one place." Directly under it sits the public
  beta notice - "Pro access is free during our public beta. No credit card required." - and, directly
  under that, the export notice: "CSV and Excel exports are included during the free beta. They will need a paid plan once paid plans launch." No price, plan card or beta end date
  appears anywhere on the page (see [Pricing on the landing page](#pricing-on-the-landing-page-issue-971)
  below).
- **Sign in** uses the existing sign-in: the `/sign-in` chooser when a customer identity authority
  is configured, otherwise a redirect straight to Microsoft that returns to `/`.
- **Start free** opens the business application at `/apply` (see
  [Starting a business](#starting-a-business-self-service-onboarding)), taking the visitor through
  sign-in first - the same `/apply` journey the button used under its earlier "Get started" label.
  While `SelfServiceOnboarding:Enabled` is off, a new account lands on the welcome page instead,
  exactly as before.
- **Signed in**, `/` is still the dashboard. The landing page stays reachable at `/home`, where the
  **Open app** button returns to `/`.

Core inventory - products, stock, purchases, suppliers and machine records - works without Nayax; the
Nayax section states "Use core inventory on its own. Connect Nayax for sales integration.", with no
reference to a paid plan. The three workflow steps are "Set up your business", "Add products and
machines" and "Plan and record refills". The footer carries a contact line - the
`admin@restockroo.com.au` mailto link and "Eunhye Chung · ABN 69 235 469 430" - and a **Legal**
list linking to the **Privacy Policy** (`/privacy-policy`) and the **Terms of Use** (`/terms-of-use`)
(issue #1214). Both pages are public in every build,
open to a signed-out visitor with no sign-in redirect, and carry the owner-approved copy
(`frontend/inventory-app/src/app/public/legal/`). The approved designs and every wording
change are recorded in [docs/design/restockroo-landing-page.md](docs/design/restockroo-landing-page.md)
and [docs/design/restockroo-legal-pages.md](docs/design/restockroo-legal-pages.md).

The page never scrolls sideways on a phone: it was measured in Chromium at every width from 320px to
390px, and the viewport meta tag still allows pinch zoom. Signed-out screenshots:
[1440px](docs/screenshots/issue-1191/homepage-signed-out-1440px.png) and
[390px](docs/screenshots/issue-1191/homepage-signed-out-390px.png), captured by
`frontend/inventory-app/e2e/visual/landing-page-public-beta.visual.ts` (see
[docs/screenshots/issue-1191/README.md](docs/screenshots/issue-1191/README.md) for how to regenerate
them).

The two examples have their own browser evidence, captured by
`frontend/inventory-app/e2e/visual/landing-refill-supplier-examples.visual.ts` into
[docs/screenshots/issue-1192/](docs/screenshots/issue-1192/README.md):
[the page at 1440px](docs/screenshots/issue-1192/homepage-examples-signed-out-1440px.png) with the
comparison inline, [at 390px](docs/screenshots/issue-1192/homepage-examples-signed-out-390px.png)
with its preview, and [the comparison dialog open at 390px](docs/screenshots/issue-1192/supplier-comparison-dialog-390px.png).
That run also measures what a screenshot cannot: the page has no page-level horizontal scrolling at
390px with the dialog **open** as well as closed, pinch zoom stays enabled either way, and the
dialog opens from the keyboard and returns focus to **View full comparison** whether Escape or its
Close button dismissed it.

### Pricing on the landing page (issue #971)

Issue #971 gave the landing page a **Pricing** section with Free/Starter/Pro plan cards, matching the
catalogue [issue #965](https://github.com/cristhyanc/InventoryApp/issues/965) agreed. Issue #1191
removed it for the public beta: the page shows no Pricing section, no plan card and no price, because
every business gets full access at no cost while the beta runs (see [The public landing
page](#the-public-landing-page) above for the beta and export notices that replace it). The plan
catalogue itself, `Business plans (Free, Starter and Pro)` below, is unaffected - only its landing-page
presentation is off while plan enforcement and billing stay off. Reintroducing pricing on the page is
tracked separately, for whenever paid plans actually launch.

## Installing Restockroo on a phone or computer

Restockroo is installable (issue #1386): it has a web app manifest, app icons and the metadata
needed to add it to a home screen or desktop and open it in its own window, with the same sign-in,
data and behaviour as the ordinary website. There is no offline support yet.

**Install Restockroo** (issue #1387) is the in-app way to install it. It is in the landing page
header (in the header bar on a wide screen, and at the bottom of the header menu on a phone) and in
the signed-in user menu, top right. Choosing it shows the browser's own install prompt where the
browser offers one (Chrome and Edge on Android and desktop); on iPhone or iPad Safari it shows the
steps below; in any other browser it shows short help. The app never prompts by itself, and the entry
disappears once Restockroo is running as the installed app or has just been installed. Without the
entry, the browser's own install feature works as before:

- **iPhone or iPad (Safari)**: open the site in Safari, tap **Share**, then **Add to Home Screen**
  (keep **Open as Web App** turned on when it is offered), then open Restockroo from the home screen.
- **Android (Chrome)**: open the site in Chrome, tap the menu (⋮), then **Install app** (or **Add to
  Home screen**).
- **Desktop (Chrome or Edge)**: open the site, then use the install icon in the address bar (or the
  browser menu's **Install Restockroo…** / **Apps → Install this site as an app**).

**App updates (issue #1388).** When a new version has been deployed, Restockroo shows "A new
version of Restockroo is ready." with a **Reload** button; it never reloads by itself. While a change
is being saved the banner says "Saving… the update will be ready when this finishes." and Reload
waits, and after a save that may not have reached the server the first tap asks you to check that
your last change was saved. Reloading never discards unsaved work on New/Edit Product, Add/Edit
Expense, Pick List's Record refill, New/Edit purchase, Machine refill or Sync Restock review
(issue #1392): each of those screens asks first, the same way it does for an accidental reload or a
closed tab.

**Offline indicator (issue #1391).** When the phone or computer reports that it has lost its
connection, a strip at the top of every signed-in page says "You're offline. Reconnect to continue
using Restockroo.", in the installed app and in an ordinary browser tab alike. Restockroo is still
online-only: nothing is saved, queued or retried while offline, and a save that fails shows the same
error it always did. When the connection comes back the strip disappears and nothing else happens:
the page is not reloaded or changed, anything you had typed is still there, and nothing is
resubmitted for you, so check whether a save you made while offline actually went through before
trying again. The strip is only the device's own report; it cannot tell whether Restockroo's server
is reachable.

**Before a release (issue #1390).** The [PWA device test and release checklist](docs/pwa-release-checklist.md)
is the blank form a person fills in on the testing site, on iPhone, Android, desktop Chrome or Edge
and an ordinary browser, before a `develop` → `main` release that includes the installable app is
merged: install, sign-in, the main screens, offline, the "new version" update, Cache Storage and
the deployed worker switch-off and recovery. A
required step that fails or is not tested blocks the release sign-off.

## The dashboard and the menu

Signed in, `/` is the **Dashboard** in the Restockroo design (issue #972). It changes how the page
and the menu look, not what any figure means: no calculation, endpoint, permission or lock rule
changed, and every "Unavailable" still means unavailable, never zero.

- **Four summary cards**: Sales this week, Machines needing refill, Products needing ordering and
  Business-owned inventory at cost. The inventory card says separately that its storage-unit count
  excludes stock in machines.
- **Needs attention** collects what is waiting for you: empty selections, machines needing refill,
  products needing ordering, the [restock sync reminder](#machine-restock-sync-reminder)
  ("Recorded refills haven't been synced yet.") and **"3 Nayax products are selling but aren't in
  your products"** - machines are selling Nayax products you have never imported, so those sales take
  no stock and carry no cost until you bring the products in. That alert names the most recently sold
  few of them, links straight to **Import products**, and disappears once they are linked or created
  there. An **Owner** and a **Manager** see it; it counts only products sold in the last 30 days, so
  an old one-off sale of something you do not stock does not nag for ever, and it is not shown at all
  if Nayax is not connected or during a support session. A newly connected business also sees
  **"Import your Nayax sales history"** (issue #1354): syncing only brings in recent sales, so it asks
  you to import your sales file from Nayax Core, with **Import sales** (opens Admin → Imports) and
  **Don't remind me**. It goes away for good once a sales file import (the normal upload or a
  background history import) fully succeeds, or once an **Owner** or **Manager** presses **Don't
  remind me**, which dismisses it for the whole business; other devices stop showing it the next time
  the Dashboard loads. A background history import counts once its costs have been worked out, which
  happens on the next sync or hourly check after it finishes. It is not shown if Nayax is not
  connected, if your plan does not include the sales file import, if the Imports menu entry is
  switched off for you, or during a support session. Its count
  is the number of alerts actually shown, and the panel is hidden when there is none. It is two columns on a wide screen and one on a
  phone, and it offers only the two existing actions, **Open pick list** and **View needs ordering**.
  The reminder keeps its 14-day window and its link that opens Sync Restock from the oldest pending
  date.
- **Site and machine performance** is one card (issue #987): each site is a summary row - its name,
  how many machines it has, its stock level in words as well as in colour, its low and empty
  selections and its sales - and an expand button under the site's name reveals that site's machines,
  each indented well clear of the site's own name and set off with a left rule, so the relationship
  is never carried by the site's tint alone (issue #1014). Sites start expanded, collapsing one leaves the others alone, and a
  refresh keeps whichever groups you closed. Machines with no site, or at a site that was not
  returned, come last under **Other machines**, which gets the same indent and rule under its own
  heading. When no site is available at all - an empty or failed sites read - the whole fleet is one
  unheaded group with no heading to nest under, so it is deliberately left un-indented and
  connector-free rather than looking like it belongs to a site, an error or an empty message. A
  site the fleet read returned no machine for stays visible saying so, presented as that site's own
  child. Every machine appears exactly once.
  - **What the figures mean is behind one help button** beside the words "Site and machine
    performance", on a wide screen and on a phone (issue #1015), instead of a full-width row of
    explanation above the table. Pressing, tapping or tabbing to it - or just hovering over it -
    opens a short panel beside it with the card's one explanation: that every machine row carries
    its own stock level and its own low and empty counts, that machines under **Other machines**
    show theirs as unavailable, and that a site's counts need not add up from its machines'. The
    panel sits beside the button rather than pushing the table down, Escape or a press outside
    closes it, and Escape hands focus back to the button. It appears only when the card has rows:
    while it is loading, after a failed read with nothing to show, or when the business has no
    sites or machines, there is no help button, exactly as there was no explanation row before.
  - **One period at a time, shared by both layouts, and each one is a comparison** (issue #1178).
    The Today / This week / This month buttons above the table choose the period for every row, and
    the sales column names it; This week is what the card opens on. **Today is compared against the
    whole of yesterday** (issue #1215): today's sales so far against yesterday's full-day total,
    headed "vs yesterday", including sales made later yesterday than the time it is now. Yesterday
    is the previous business day from its midnight up to, but not including, today's midnight in
    the business's own time zone, so on a daylight-saving change it is 23 or 25 hours long. This week and This month are
    compared against **the same elapsed window in the previous period**, not a whole previous week
    or month: "vs same time last week" and "vs same time last month". Every site row, every
    expanded machine row and the fleet total show the percentage change *and*, beneath it, the
    amount it was worked out from - "Yesterday", "Last week to this time" or "Last month to this
    time" - so a comparison is never a percentage with nothing behind it. Early in the day Today
    will usually show a fall against a whole day; that is the comparison the owner chose. For example, $150 this week against
    $100 last week to this time reads `↑ 50.0%` with `$100.00` under it. Sites and machines publish
    every one of the three periods, so a site row shows its own sales figure for whichever one you
    choose, on a wide screen and on a phone; a period with no completed sale shows `$0.00`, and a
    figure your role may not see shows as Unavailable. A site's figure is the sum of the machines
    standing at it, worked out on the server for exactly the period and business days the column
    names. Last week is not one of this card's periods any more: it is a whole week, which no
    same-elapsed-time baseline exists for. Other screens still show it.
  - **A baseline of nothing and a baseline nobody published are different answers.** A known zero
    baseline shows `$0.00` with **No prior sales** instead of a percentage - there were no sales in
    that window to compare against - while a figure the response withheld or did not know shows as
    **Unavailable**, never as `$0.00`. The fleet total sums every machine's current figure and every
    machine's baseline and compares the two sums; if any machine is missing either figure, the
    fleet's percentage and its baseline amount both show Unavailable rather than a total that quietly
    counts a missing machine as zero or falls back to a whole previous week. A role without
    permission to see financial figures is shown no period buttons, no sales, no comparison and no
    baseline amounts, exactly as before.
  - **Every machine row shows its own stock level** (issue #1013). `GET api/sites` already fetched
    every site machine's selections to work out the site percentage; it now publishes that split as
    well, so a machine row carries its own percentage, bar and status in words - worked out on the
    server by the same rule as the site figure, over that machine's selections alone. A site's
    percentage is never repeated down its machines and nothing is worked out in the browser, the
    percentage is always written out so colour never carries the level alone, and switching the
    period changes no stock figure and makes no new request. Two cases say so instead of showing a
    number: a machine whose selections report no capacity at all shows **No capacity set** - not 0%
    and not 100% - and a machine under **Other machines** shows **Unavailable**, because the sites
    read does not cover it. If the sites read fails, every machine's stock shows as unavailable
    rather than as 0% or a stale figure.
  - **Every machine row shows its own low and empty counts too** (issue #1019). The same sites read
    already fetched those selections, so it now publishes each machine's own counts beside its
    percentage, in the same `3 low · 1 empty` wording the site row uses and on both layouts. They
    are worked out on the server by the site's own rule over that machine's selections alone: only
    selections linked to an active catalogue product count, several slots of one product on that
    machine are added together first, and nothing is counted in the browser. **A site's counts are
    not the sum of its machines'**, and the card's help button says so: a site counts each product once over the
    combined stock of its machines, so a product that is low on two machines is two machine alerts
    and one site alert, and a product the site reports as stocked can still be low on one machine.
    A machine whose selections hold nothing to alert on shows an honest **0 low · 0 empty**; a
    machine under **Other machines** shows **Unavailable** because the sites read does not cover it,
    and if that read fails no machine shows a count at all rather than a fabricated zero.
  - **Actions are the existing ones**: **Products** opens that site's products, **Details** opens
    that machine, and a machine this business has no local record of gets no Details link at all
    rather than an invented one.
  - **One totals row for the fleet**, over every machine the read returned, so collapsing a group
    never changes it and no site figure is ever added into it. A period total is shown only when
    every machine's figure for that period is known, and is "Unavailable" otherwise.
  - The sites and the machines are still read separately: if one read fails the card keeps the
    other's results and says which one is unavailable, and a failed read is never shown as an empty
    business. On a phone the same hierarchy is expandable site cards holding machine cards.
- **Reorder priorities** shows every product on the reorder list, in the list's own order, paged
  by an **Items per page** choice of 5, 10, 20, 50 or 100 (issue #1017, extended by issue #1080),
  defaulting to 5 on every visit: below the rows it says which of them you are looking at ("Showing
  6-7 of 7 products") and offers **Previous** and **Next**, with **Previous** unavailable on the
  first page and **Next** on the last. The selector stays visible even when the whole list fits on
  one page, so a smaller size can be chosen again; **Previous** and **Next** are hidden on a single
  page since there is nowhere to go. Changing the size returns to page 1. Turning a page or
  changing the size only changes which of the products already read are shown; neither sends a
  request, and the phone card list turns with the table. The link naming how many there
  really are ("View all 7 products needing ordering") still goes to Products →
  Needs Ordering. Its columns are product, storage stock, machine need, **storage after refill**
  (issue #1020) - storage stock minus machine need, which can be negative - need to order, the last
  and cheapest purchase, and **Cheapest supplier** (issue #981). Storage after refill is hidden
  whenever machine need was not read, exactly like the machine need column it is derived from. Last and cheapest purchase are
  **historical costs from your own purchases**; Cheapest supplier is the lowest price your own
  suppliers **currently list** per unit - observed prices for purchasing guidance, not costs you have
  paid. That last explanation is behind a small help button beside the **Cheapest supplier** heading,
  and beside the same label on each narrow-screen card (issue #1016): press, tap or focus it to read
  the sentence beside the column, and press Escape or click away to close it again. The supplier
  column is the same cell and popup as
  [on Needs Ordering](#the-cheapest-supplier-on-needs-ordering): read once for every product on the
  list, however many pages it fills, so each page is priced from that one read,
  shown to everyone who sees the dashboard, unavailable in a read-only support view, and a failed
  read says so with a **Retry** without affecting the rest of the dashboard.

**The menu** is grouped under four headings: **Operations** (Dashboard, Pick List, Sites,
Machines), **Inventory & purchasing** (Inventory, Purchases), **Finance & reports** (Expenses,
Reports) and **Settings** (Admin). A heading appears only when you have something under it. A
platform administrator also sees a separate **Super admin** heading over Platform Diagnostics,
Businesses and Supplier Presets; nobody else does. Locked entries are shown exactly as before (see
[The menu without a usable provider](#the-menu-without-a-usable-provider)).

**On a phone** a bottom bar offers Dashboard, Pick List, Sites and Inventory — only those your role
already has in its menu — and **More**, which opens the whole menu as a sheet from the bottom (the
top bar's menu button opens the same sheet). While it is open the page behind it cannot be clicked,
focused or reached by a screen reader. The sheet scrolls to its last entry, keeps a **Close** button
at the top, keeps clear of the phone's home indicator, keeps keyboard focus inside itself, closes
with Escape, Close or a tap on the dimmed page, and returns focus to the button that opened it.

## Roles and capabilities

Ownership decides *whose* data a member sees; their **role** decides what they may do with it. Every `BusinessMembership` carries one of three roles (issue #521):

| Role | What it may do |
| --- | --- |
| **Owner** | Everything, including the Nayax integration, data repairs, members, roles and the business record itself |
| **Manager** | Everything operational, plus the financial figures: dashboard financials, reports, operating expenses, imports, site commissions and supplier GST defaults |
| **Operator** | Day-to-day work only: the dashboard without financial figures, the pick list, inventory (products, take inventory, categories, stock history, machines including Sync Restock, sites) and purchasing (purchases, supplier orders, suppliers) |

- A signed-in member reads their own role and the capability names it grants from `GET /api/me/access`, which also returns their business's name and time zone. It describes the caller alone — never another member or another business — and a role change applies on their next request. A platform administrator inside a [support session](#super-admin-support-sessions) is the one caller it answers with no role at all: they hold none, and the capabilities it reports for them are that session's own read-only set.
- A role is first set when the membership is created, by `bootstrap-business` (its `Role` option is optional and defaults to `Owner`; see [docs/tenant-rollout.md](docs/tenant-rollout.md#the-members-role-issue-521)). Existing memberships were backfilled to `Owner`, so no one's access changed when roles arrived. Changing a role afterwards is the Owner-only member management below. The only other place a role arrives from client input is an Owner creating an invite link, which records the role the redemption will grant and changes nobody's access by itself; both check the role's published **name** against the same vocabulary, and no endpoint anywhere accepts a stored role value.
- A stored role the application does not recognise **denies access** rather than falling back to the least privileged role.
- **Every endpoint is enforced by capability** (issues #525 and #526). The capability a role must grant is checked before the request reaches the endpoint, and a refusal is a plain `403` that describes neither the capability nor the role. What each role can reach:
  - **Operator** — the Dashboard (including its sales refresh) and the Pick List; inventory: products, take inventory, categories, stock and stock history, machines including Sync Restock, and sites; purchasing: purchases, supplier orders and suppliers. They may record a purchase but not change a supplier's GST defaults (`Suppliers.ManageGstDefaults`), and they reach no report, expense, import, site commission, setting or maintenance tool at all.
  - **Manager** — everything an Operator reaches, plus a supplier's GST defaults, operating expenses and their attachments, every report and its CSV/XLSX export, Admin → Imports and Admin → Reimbursement Report, and the site commission report and agreements. Not the Nayax settings and not any data repair, so a Manager may read a report whose underlying processing-fee rate only an Owner may change.
  - **Owner** — everything a Manager reaches, plus Admin → Integrations (the Nayax connection wizard and the processing fee rates; see [Connecting Nayax (Admin page)](#connecting-nayax-admin-page)), the Nayax catalogue reconciliation, all five maintenance repairs (Costing Repair, Inventory AVCO Transition Baseline, Historical GST Classification, Nayax Sale Timestamp Repair and Nayax Historical Cost Recovery), Admin → Users (below), Admin → Roles and Admin → Business Settings (see [Business settings (Admin page)](#business-settings-admin-page)). Each repair's preview and dry run is as restricted as its apply.
  - **Holding the capability is not the same as the page being usable.** Two Admin pages need the live Nayax fleet read and show the connection-required page without it (issue #869): **Site Commission Agreements**, whose site picker is that read and which a Manager reaches as well as an Owner, and the Owner-only **Inventory AVCO Transition Baseline**, whose preview reads the machines and their products. **Nayax Historical Cost Recovery is deliberately not locked** — it reads the Nayax cost already stored on imported sales and makes no Nayax call — and neither are Costing Repair and Historical GST Classification, which work on the business's own data. See [The menu without a usable provider](#the-menu-without-a-usable-provider).
  - **The reports and the Admin maintenance destinations can also be switched off by a Super Admin**, which is a different thing again: each of the seven Admin tools — Site Commission Agreements, Imports, Historical Cost Recovery, AVCO Transition, Costing Repair, Historical GST Classification and Nayax Sale Timestamp Repair — and each of the eight reports — Bookkeeping, Daily, Transactions, Reconciliation, Machines, Products, Site Commissions and GST — can be hidden from everybody but a Super Admin, who keeps it with an **Off** pill beside its name. The **Imports** switch covers two entries, because Reimbursement Report is the other way into the same imports (issue #1152): switching it off hides both. That hides the sidebar entry, the mobile menu entry and the Admin card, and changes no permission at all — an Owner still holds `Data.Repair`, a Manager still holds `Reports.View`, and each page and its API still work exactly as before. Integrations, Users, Roles and Business Settings are never switchable. See [Hiding a maintenance tool from other users](#hiding-a-maintenance-tool-from-other-users-super-admin).
  - **Admin → Roles** (issue #530) is a read-only page, on `Roles.View`, which only an Owner holds: it explains what Owner, Manager and Operator can each access, from the same table above. It edits nothing — no role, no permission and no member — and is rendered from one frontend definition kept from drifting away from the published capability vocabulary by its own test (see [docs/architecture.md § The Roles page](docs/architecture.md#the-roles-page-issue-530)).
  - **The dashboard's financial figures are sent only to a role that may see them** (issue #527). Every role reaches `GET /api/dashboard/summary` — it is the landing page — but a role without `Dashboard.ViewFinancials`, today an Operator, receives the response with no `salesThisWeek` object and no `inventory.inventoryValueAtCost`: both are **absent from the JSON**, not `null` and not `0`, and the week's sales are never calculated for that caller. Everything else in the response is unchanged. The Angular dashboard hides those two cards when the figures are absent and shows the two non-financial cards alone (issue #528), so the fix was never to make the API send `null`.
  - **`Dashboard.ViewFinancials` covers every sales, revenue, profit, margin, profitability-status and trend/comparison figure, and inventory value, on the Dashboard, Sites and Machines pages** (issue #699) — not only the two headline cards above. The Sites list and the home Dashboard's Sites/Machines tables hide their revenue, direct-profit, margin and trend columns without it; Site Products hides Estimated Card Profit (and drops it from the CSV export); the Machines list hides sales, direct profit and the profitability-status badge; and Machine Detail hides its revenue/direct-profit summary cards and the Estimated Card Profit/50% Card Margin Price product columns. Unit cost, site/machine selling price, stock, restock and navigation stay visible to every role. That page-level hide is read from `GET /api/me/access` rather than from each endpoint's response, so on its own it hides a figure rather than protecting it; the API withholds the figures too, for the site endpoints since #697, for the machine and product endpoints since #698, and for the stock-movement and purchasing endpoints since #700 (the next three bullets).
  - **The site endpoints withhold revenue and estimated profit from a role that may not see them** (issue #697). Every role reaches `GET /api/sites` and `GET /api/sites/{id}/products` — stocking and pricing a site is day-to-day inventory work, on `Inventory.Operate` — but a role without `Dashboard.ViewFinancials`, today an Operator, is sent `null` for `todayRevenue`, `currentWeekRevenue`, `previousComparableWeekRevenue`, `lastWeekRevenue`, `monthToDateRevenue`, `previousComparableDayRevenue`, `previousComparableMonthRevenue` and (since issue #1215) `previousDayRevenue` on every site row and for `estimatedCardProfit` on every site product row. Never `0`: a period with no completed sale still reports an honest `0` to a caller who may see it, so `null` means "not yours to see". The revenue and the estimate are never calculated for that caller at all — the completed-sales read behind the revenue and the commission and processing-fee reads behind the estimate are not made. **Unit cost (`averageUnitCost`) and site price (`sitePrice`) stay visible to every role**, together with stock — the site's `totalStockPercentage` and, since issue #1013, each machine's own percentage in `machineStocks` — MDB codes, machine counts and the alert counts, which since issue #1019 each `machineStocks` entry carries for its own machine as well, and a Manager's and an Owner's response is unchanged. A platform administrator in a [support session](#super-admin-support-sessions) sees the figures, because that session's fixed capability set grants `Dashboard.ViewFinancials`. The machine and product endpoints are covered separately by #698 (next bullet).
  - **The machine and product endpoints withhold their financial figures too** (issue #698). `GET /api/machines`, `GET /api/machines/{id}`, `GET /api/machines/{id}/products`, `GET /api/products`, `GET /api/products/{id}` and the low-stock list all stay available to an Operator — restocking machines is what they are for — but for a caller without `Dashboard.ViewFinancials` every machine revenue, direct-profit and `profitabilityStatus` field and every product's `inventoryValue` is **`null`, never `0`**: a withheld revenue arriving as zero would be a false statement about the business, and summing `inventoryValue` would have recovered the valuation the dashboard withholds. Machine identity, stock, restock and Sync Restock are untouched, and **unit cost (`averageUnitCost`) and selling price (`machinePrice` and the slot's suggested price fields) stay visible to every role** by the recorded decision — an Operator needs them to restock and price a slot. The catalogue `unitPrice` that decision also named is no longer a question: the field was removed, so no response carries it (see [A product carries no selling price](#a-product-carries-no-selling-price)). A Manager's and an Owner's responses are unchanged. The one gap #698 left open — a product's `stockAdjustments` still carrying each movement's inventory value — is closed by #700 in the next bullet. See [docs/architecture.md § Machine and product financial redaction](docs/architecture.md#machine-and-product-financial-redaction-issue-698).
  - **Every remaining Operator-readable endpoint has been audited, and the last two leaks are closed** (issue #700). Issue #700 walked every endpoint a role without `Dashboard.ViewFinancials` can reach — taken from the capability policies themselves — and classified each restricted figure on each one; the endpoint-by-endpoint table is in [docs/architecture.md § Operator-readable financial disclosure](docs/architecture.md#operator-readable-financial-disclosure-issue-700). Two figures were still being sent. A **stock movement's `inventoryValueAfter`** — the business's inventory value at cost after that movement, so the latest one reports the current valuation — is now `null` for a caller without the capability on `GET`/`POST api/products/{id}/stock`, on `GET api/stock-history`, and nested in a product's `stockAdjustments`. The **catalogue product nested in a purchase line or a supplier-order line** now withholds its `inventoryValue` on the `api/purchases` and `api/supplierorders` responses, the same way `api/products` has since #698 — otherwise listing purchases was a way around that. Never `0`: both fields already mean "no cost" or "no valuation yet" when they are `null`, and a withheld amount arriving as zero would be a false statement about the business. **Nothing else is withheld.** A movement's own `unitCost`, `totalCost` and `averageUnitCostAfter`, a purchase's `totalAmount`, delivery and package charges, each line's `unitCost` and `lineTotal` and its input-GST block, and a supplier order's quantities, `unitPrice` and `outstandingQuantity` all stay visible to every role, because they are purchasing and unit-cost data an Operator enters and has to be able to read back. Every other Operator-readable endpoint — the pick list, categories, take inventory, the price history and restock-cost suggestion, Sync Restock, the machine stock ledger, suppliers and the stored purchase document — carries no restricted figure at all. A Manager's and an Owner's responses are unchanged, and a new revenue, profit, margin, sales or inventory-value property on any of these responses now fails the build until somebody decides what happens to it.
  - **The Nayax sales review hides its amounts too** (issue #1306). The "Nayax sales to review" list and its Dashboard summary stay open to every role that may see the Dashboard — knowing which sales need attention is day-to-day work — but for a caller without `Dashboard.ViewFinancials` the three amounts they carry are **`null`, never `0`**: each sale's `settlementValue`, the `providerSettlementValue` Nayax's own record carried, and the `reconciledPeriodDifference` an owner's decision moved a reimbursement period by. Everything else is unchanged for every caller: the same sales in the same order, the same filters, paging and totals, each sale's machine, time, product and state, whether it is counted, which of Nayax's fields disagreed ("Amount: differs"), the decision history and the decisions the owner is offered. The summary itself is two counts of sales and carries no amount. The page leaves the amount lines out rather than showing them empty or as `0.00`, and who may open it or decide about a sale does not change. It was found by an audit of the responses that arrived after issue #700's sweep, and the build guard now treats a `settlement` or `difference` property as a money figure as well.
  - **The Angular application renders what the role allows** (issue #528). It reads the caller's capabilities once from `GET /api/me/access` and builds the sidebar from them, so an Operator is offered no Expenses, Reports or Admin entries and a Manager no Integrations or data-repair entries; a route the role does not allow shows an "access not allowed" page, and an action the role cannot use — the supplier GST defaults editor — is not offered. **None of that is the boundary**: the API checks the same capability on every request and refuses it there, so a hidden entry hides a page rather than protecting one, and a capability list that cannot be read hides nothing at all. Since every current member is an Owner, nothing changed for anybody using the application today.
  - The capability vocabulary and the one role → capability table are described in [docs/architecture.md](docs/architecture.md#membership-roles-and-capabilities-issue-521), how they are enforced in [docs/architecture.md § Capability authorization](docs/architecture.md#capability-authorization-issue-525), and the full matrix by page and endpoint in [docs/architecture.md § Capability authorization on the Manager and Owner endpoints](docs/architecture.md#capability-authorization-on-the-manager-and-owner-endpoints-issue-526).

### Managing members: changing a role and revoking access

An Owner manages their own business's members through four endpoints (issue #533). They require `Members.Manage`, which only an Owner holds, so a Manager and an Operator get a plain `403` — the list included, because it is the roster the changes are made from and it shows every member's name and email address. The Admin → Users page (issue #534) calls them: it lists every member with their name, email, role and status, and changes a role, revokes or reinstates a member, each behind a confirmation dialog and showing the API's own refusal sentence unchanged — including the last-Owner and already-a-member-elsewhere refusals below.

```text
GET  /api/members                              display name, email, role, active, joined
PUT  /api/members/{membershipId}/role          { "role": "Owner" | "Manager" | "Operator" }
POST /api/members/{membershipId}/revoke
POST /api/members/{membershipId}/reinstate
```

- **Everything is scoped to the caller's own business.** No endpoint takes a business id, and a membership id belonging to another business is simply **not found** — an Owner holds every capability there is and still reaches nothing of another business's.
- **Changes apply on that member's next request.** A demoted member's next call is answered with their new role, a revoked member's next call is refused, and a reinstated member's next call works again. There is nothing to wait for and no sign-out to force.
- **Revoking keeps the row**, marked inactive, so the revoked approval stays visible on the list, can be reinstated, and no longer occupies that person's one active membership — which is what lets them join another business.
- **The business always keeps at least one active Owner.** Revoking or demoting the last active one is refused with `409` and "A business must keep at least one active Owner. Give another member the Owner role first." — including when the Owner is acting on themselves. An Owner *may* step down or revoke themselves while another active Owner remains. The rule exists because only an Owner may manage members, roles, the integration and the business record, so a business that lost its last Owner could not be repaired from inside the application at all.
- **Reinstating is refused with `409` if that person has since joined another business** ("This person is already a member of a business."), because a second active membership would deny them both. The message names no business, member or role.
- **A revoked membership's role is not edited.** Reinstating restores the role the row still holds, so an Owner reinstates first and then changes the role; both steps are audited.
- **Every change is audited.** One structured log event records who made it, the business, the membership, which change it was, and the old → new role and active flag. It contains **no name and no email address**, and it is written only after the change is committed — a refused change, or a request asking for the state a member already has, writes nothing and is audited as nothing.
- An unsupported role name (including a bare number such as `40`) is rejected with `400` and stores nothing. A declared name is accepted case-insensitively.
- See [docs/architecture.md § Member management](docs/architecture.md#member-management-list-role-revoke-and-reinstate-issue-533) for the design, the write transaction and the concurrency guarantees.

### Adding a member: single-use invite links

Until issue #531 the only way to give somebody access was `bootstrap-business`, run by a human with the new member's Entra ids typed in by hand. An Owner now creates an invite link instead — three endpoints, on the same `Members.Manage` capability as the member management above, so a Manager and an Operator get a plain `403`. The Admin → Users page (issue #534) calls them, composing the invite link from the token the creation response carries and showing it once with a Copy button and its expiry; **redeeming** an invite is a separate page (issue #532/#535), so an invite created here cannot be accepted anywhere but `/invite/:token`.

```text
POST /api/members/invites                 { "role": "Owner" | "Manager" | "Operator", "note": "optional" }
GET  /api/members/invites                 every invite, in every state
POST /api/members/invites/{inviteId}/cancel
```

- **The token comes back exactly once**, in the creation response, and never again: the database stores only its SHA-256 hash, no log or audit event carries it, and no later read can produce it. An Owner either copies the link out of that response or creates another invite. The response carries the token rather than a full URL — the API does not know the web application's address, so the Owner-facing page (issue #534, one slice of #505) composes the link.
- **The token is 256 bits of cryptographic randomness**, URL-safe, and unguessable by design; that is what makes a plain hash the right way to store it rather than a password-style one.
- **An invite lasts seven days**, fixed in code. Nothing in the request chooses the business, the creator, the expiry or the token.
- **Expiry needs no cleanup job.** A pending invite past its expiry is reported as `Expired` with no row having changed, so there is no sweep to run and nothing that could leave an expired link looking usable. The four states are `Pending`, `Used`, `Expired` and `Cancelled`, and the list shows all of them — a used or cancelled invite is part of the record of who was offered access.
- **Everything is scoped to the caller's own business.** No endpoint takes a business id, and an invite id belonging to another business is simply **not found**.
- **Cancelling withdraws an invite that has not been used.** A replay is accepted and changes nothing; a **used** invite is refused with `409` ("This invite has already been used, so it cannot be cancelled.") because the membership it created exists, and an **expired** one is refused too, because a cancellation records a deliberate decision and an invite that ran out was nobody's. The check and the write are one statement, so an invite redeemed a moment earlier is never recorded as cancelled.
- **Every creation and cancellation is audited.** One structured log event records who did it, the business, the invite and the role — and never the token, in any form, nor the Owner's note.
- An unsupported role name (including a bare number such as `40`) or a note longer than 200 characters is rejected with `400` and stores nothing.
- See [docs/architecture.md § Invite links](docs/architecture.md#invite-links-create-list-and-cancel-issue-531) for the design, the derived expiry and the cancellation's concurrency guarantee.

### Accepting an invite

Opening an invite link (`/invite/:token`) goes straight to an Accept button at `/invite`. The token is taken out of the address bar before anything else runs, including sign-in: it waits in that browser tab's session storage, never in the address bar, history or Microsoft's sign-in redirect, and the Accept page removes it the moment it reads it (an unused one expires after 15 minutes). A signed-out visitor is sent through sign-in first and lands back on `/invite` with the invite still waiting. Reloading the page afterwards asks you to open the invite link again rather than dropping you on another page.

- **Who sees the Accept button.** Someone with no membership anywhere, someone a business revoked, and a rejected applicant — the three account states the redemption endpoint admits — see it. A member, a pending applicant, and anyone whose own membership is deactivated or ambiguous are sent to the page their own account state already calls for instead, because the API would only refuse them.
- **You agree to the Terms of Use and the Privacy Policy as you join** (issue #1259). The page shows an unticked **"I agree to the Terms of Use and the Privacy Policy"** checkbox with both documents linked, opening in a new tab, and the Accept button is disabled until it is ticked. The redemption request carries the version of those documents the page showed, and a request with **no** version, or one that is no longer current, is refused with `400` and "Our Terms of Use have been updated. Please refresh the page and try again." — nothing is written and the invite stays live, so the link still works once the page has been reloaded. That is the answer an open browser tab serving the previous frontend gets during the few minutes between the API deploy and the frontend one.
- **Every refusal is shown exactly as the API phrases it**: an expired, used, cancelled or invalid link, already belonging to a business, needing release by the platform administrator first, or a stale Terms version each show their own clear sentence, and the attempt can be retried.
- **Accepting joins the business immediately**, and records **one acceptance** of the published documents for that business in the same transaction as the membership and the closed invite. The application re-checks the signed-in person's access and lands on the dashboard with the role the invite granted — there is nothing further to do and no sign-out to force.
- See [docs/architecture.md § Invite acceptance page](docs/architecture.md#invite-acceptance-page-issue-535) for the design, the token's one accepted residual, and what each account state is shown.

## Business plans (Free, Starter and Pro)

Every business has one **plan**, and a plan says what the business has *bought* — which is a different question from what a member may do (their [role](#roles-and-capabilities)) and from whether Nayax is [connected](#connecting-nayax-admin-page). All three have to be satisfied for a connected feature to work, and no one of them implies another.

**Nothing is enforced until a deployment switches it on.** Issue #966 defines the plan state, the catalogue and the one entitlement rule and publishes the answer; issue #967 is what makes the server withhold a feature (see [How a plan is enforced](#how-a-plan-is-enforced) below), and the attachment storage allowance (issue #968, [below](#attachment-storage)) is the one storage limit, which also applies only once a plan is being enforced. Issue #977 is the same enforcement over the supplier price comparisons and the daily collection behind them; see [The menu without an included plan](#the-menu-without-an-included-plan) for the frontend's own locks (#979). With the rollout setting off — which is the shipped state, see [`Subscriptions__EnforcementEnabled`](#configuration-and-secrets) — **every business is unrestricted and behaves exactly as it does today**: nothing is withheld, no endpoint refuses anything, attachments upload as before and no extra query is made.

### The plans

Prices are AUD per business per month, as agreed on issue #965. Whether the advertised price includes GST is an open launch decision; the catalogue records the advertised amount and claims nothing about its tax treatment.

| | **Free** | **Starter** | **Pro** |
| --- | --- | --- | --- |
| Price per month | A$0 | A$7 | A$15 |
| Local features (below) | Yes | Yes | Yes |
| Purchase/expense attachments | 1 GB | 20 GB | 20 GB |
| Daily cheapest-supplier comparisons | — | Yes | Yes |
| Bookkeeping and GST reports, with exports | — | Yes | Yes |
| Nayax connection and everything that needs it (below) | — | — | Yes |
| [Scanning a receipt into a purchase draft](#scanning-a-receipt-into-a-purchase-draft-issue-1163) | — | — | Up to 100 scans a month |
| Connected machines included | — | — | 5, then A$2/month each |

A **connected machine** is a machine on the business's Nayax account, whether or not it is linked in this application; a manual machine is not one. Being above the included allowance is **billed, never blocked**. How that count is taken, how old it may be, and what happens when the Nayax account changes are in [Connected machines and the Pro allowance](#connected-machines-and-the-pro-allowance-issue-978).

Storage limits cover purchase and expense attachments combined — not transaction records — 1 GB means 1,000,000,000 bytes, and attachments are **never deleted automatically** on a downgrade. See [Attachment storage](#attachment-storage) for exactly what happens as a business fills it up.

### What is local and what needs a connected plan

The split is the same one the application already makes for a business with no usable provider, and [The menu without a usable provider](#the-menu-without-a-usable-provider) is the list of what Nayax is behind. Said in plan terms:

- **Local, and on every plan:** the dashboard, Machines (the business's own records), Inventory — products, categories, Take Inventory, stock history — Purchases, Supplier orders, Suppliers, Expenses, **manual pick-list entry** (recording a pick, including [one run across several machines](#entering-one-pick-run-across-several-machines-issue-904)), and the **Track supplier prices** switch itself (see below).
- **Starter adds** the daily cheapest-supplier comparisons ([The cheapest supplier, on Needs Ordering](#the-cheapest-supplier-on-needs-ordering) and [Track supplier prices on a product](#track-supplier-prices-on-a-product)) and the two reports that need no provider: **Bookkeeping** and **GST**, with their CSV/XLSX exports.
- **Pro adds** everything that needs the Nayax connection: Sites, Site Commissions, the **Daily**, **Transactions**, **Reconciliation**, **Machines** and **Products** reports, machine latest sales, Sync Restock, the dashboard's sales refresh, the Nayax sales file import and the [sales history import](#the-sales-history-import-issue-1304) under Admin → Imports, and the **calculated pick-list matrix** (the existing automated connected pick list). It also adds [scanning a receipt into a purchase draft](#scanning-a-receipt-into-a-purchase-draft-issue-1163) (issue #1163), **up to 100 scans per month** (issue #1164), which needs no Nayax connection but does cost money per use — and is the one feature that stays refused while enforcement is off, for that reason. Recording a purchase and attaching its receipt stay on every plan, with no limit.

A paid plan and a usable Nayax connection are separate conditions: a Pro business whose credentials are missing or have stopped working sees exactly today's connection-required pages, and a connected Free or Starter business sees the same "no usable provider" behaviour it would without credentials.

### How a plan is enforced

Once the rollout setting is on, the plan is checked on the server in two places and nowhere else.

**Everything that needs the Nayax connection is refused in one place.** Every ordinary Nayax call in the application resolves the business's credentials through one component, and that component now checks the plan **before it reads the stored connection at all**. So a business whose plan does not include the connection makes **no Nayax request**, however valid the credentials it has saved, and every mixed page behaves exactly as it already does for a business with no usable connection:

| Page or feature | What a Free or Starter business sees |
| --- | --- |
| Dashboard | The whole local summary, with the machine refill card marked unavailable |
| Needs Ordering / low-stock alerts | A real count, labelled **storage stock only** |
| Machines | The business's own machine records; the live fleet view is unavailable |
| Pick List | Manual entry, as it does with no connection |
| Sites, Site Commissions | Unavailable, with the stored agreements untouched |
| Sync Restock, and its Dashboard reminder | Unavailable; the reminder is not shown |
| Catalogue review, inventory-cost transition previews | Unavailable, as they are with no connection |
| Purchases, Suppliers, Inventory, Expenses, manual pick-list entry, Take Inventory | **Completely unchanged** |

Each of those answers carries a **distinct reason** — `PlanRequired`, not "Nayax is not connected" — so a screen can eventually say "needs Pro" rather than sending somebody to reconnect credentials that are working. A Pro business whose connection really is unusable keeps today's connection reason.

**What a plan refuses outright answers `403` with the code `plan_required`** and names the plan the business would need. That applies to:

- **Starter and Pro:** Bookkeeping and GST, and their CSV/XLSX exports; and the **supplier price comparisons** — the one read behind the **Cheapest supplier** column on Needs Ordering, All Products and the Dashboard.
- **Pro:** the Daily, Transactions, Reconciliation, Machines, Products and reporting-dashboard reports and their exports; Site Commissions (report and agreements); the Nayax sales file import and the sales history import under Admin → Imports; and the Owner's **Test**, **Save** and **Re-test** connection actions on the Integrations page.

A report and its own download always need the same plan. A refused save or import changes nothing at all — the plan is checked before the request body is read, so no credential is written and no row is imported.

**Supplier price comparisons, in plan terms.** On Free, the **Cheapest supplier** column reads as unavailable and the rest of those pages — the row, the purchase-cost columns beside it and every action — is untouched. The daily collection follows the same line: a product is looked up at the suppliers while **at least one** business on Starter or Pro is tracking it, so a product you and a Starter business both track is still priced and nothing you have tracked is ever deleted. And the **Track supplier prices** switch stays available on every plan: you can turn it on and off on Free, the setting is kept through a downgrade, and the prices appear as soon as the plan includes them. See [Track supplier prices on a product](#track-supplier-prices-on-a-product) and [The cheapest supplier, on Needs Ordering](#the-cheapest-supplier-on-needs-ordering).

**Reading the connection status stays available on every plan**, to every role that can see it today, and makes no Nayax call. That is deliberate: a business that moves to a plan without the connection keeps its saved credentials and their status, and the Integrations page still shows them. Nothing is deleted or changed by a plan change — sales, costs, product links, history, agreements and attachments are all exactly as they were, and they become readable again the moment the plan includes them.

**A plan is not a permission.** The role check happens first and is unchanged: a member whose role does not grant a feature is refused exactly as before, with no mention of plans, and a plan never gives a role access it does not have. See [Roles and capabilities](#roles-and-capabilities).

### How a business's plan is decided

Two records per business, and **neither ever changes the other**:

- a **billing subscription**, written only by verified billing events (issue #969), and
- **manual grants**, written only by a Super Admin (issue #982), by the grandfathering step below, or — while the public beta setting is on — by the approval of a business application (issue #1258, below).

From those, one rule decides what the business may use:

- **The rollout setting off → unrestricted.** Today's behaviour, whatever either record says.
- **On, but the grandfathering step has not completed → still unrestricted**, and the API logs a startup error naming the missing command. Enforcement cannot start before the businesses that were already trading hold their grant.
- Otherwise the effective plan is **the higher of** the active manual grant and the active paid plan.
- **Expired, cancelled, missing or unreadable records → Free** for paid features. Free's own local features are never locked.
- Grants and paid periods are **UTC instants**: a period applies from its start instant inclusive and stops at its end instant exclusive.

`GET /api/me/access` publishes the answer beside the capability set — `entitlement.enforced`, the plan, where it came from (`ManualGrant`, `BillingSubscription`, `NoActiveRecord`, or the two unrestricted states), when that record ends, and `entitlement.connectedMachines` with the machine allowance, the last recorded count and how old it is (`null` while nothing is enforced; see [Connected machines and the Pro allowance](#connected-machines-and-the-pro-allowance-issue-978)). It is computed per request with no server cache, there is no separate endpoint and no request names a business. Inside a [support session](#super-admin-support-sessions) it reports the **viewed** business's own plan, and a [role preview](#previewing-the-app-as-a-role-issues-720-and-721) narrows role capabilities only and never changes the plan.

Beside it, `entitlement.attachmentStorage` carries the business's attachment storage: how much it is using, its plan's allowance, and whether that is `Normal`, `Warning` (80% and over) or `Full`. It is `null` while nothing is enforced, because then there is no allowance and nothing is counted.

#### Pro is free during the public beta (issue #1258)

The landing page and Terms of Use §3 promise that **Pro access is free during our public beta**, and that promise is recorded per business rather than remembered by a person. While `Subscriptions__BetaProGrantOnApproval` is on, [approving a business application](#super-admin-businesses-api) also writes that business one **manual Pro grant**, in the same transaction as the approval: it starts at the approval instant, has **no end date**, records the source `Beta` and the reason "Public beta introductory Pro access", and appears on the Super Admin's Plan dialog like any other grant. Either the approval and the grant both commit or neither does, so an approved business is never left without the Pro it was promised.

- **It is off in source control**, and nothing changes in a deployment until a human sets that App Service setting (see [Configuration and secrets](#configuration-and-secrets)). While it is off, approval behaves exactly as it did before.
- **Only an approval grants it.** A rejection, a deactivation and a reactivation write no grant, and a business that already holds a manual grant is left exactly as it is — no second grant, and the one it holds unchanged.
- **Switching the setting off stops new grants only.** Every grant already written stays until a Super Admin ends it through the Plan dialog, which is also how a single business is taken off beta Pro.
- **It entitles exactly what a complimentary Pro grant entitles**, the CSV and Excel exports of the reports Pro includes among them, and its members simply read `Pro` from `GET /api/me/access` once enforcement is on. Ending the beta for everybody, notifying businesses and billing are separate work (issue #969).

### Attachment storage

Each plan includes an amount of purchase and expense attachment storage, and that allowance is enforced once plans are being enforced (issue #968). It is about **documents only**: nothing here ever stops a purchase, an expense or any other record being saved.

- **What counts.** The sizes of the attachments the business's purchases and expenses actually refer to, plus any upload it has in progress. A file left in storage that no record refers to is **not** charged to the business, and neither is an attachment whose size was never recorded — both are reported by [`reconcile-attachment-storage`](#reconciling-attachment-storage-against-the-records-issue-968) instead. A phone photo is shrunk in the browser before it is sent, so what counts is that smaller file (see [Photos are shrunk before they are uploaded](#photos-are-shrunk-before-they-are-uploaded)).
- **Deleting frees it immediately.** Deleting a purchase, an expense or an attachment releases its bytes as soon as that change is saved, whether or not the stored file is removed successfully.
- **At 80% the business is warned**, and the warning state travels with the plan in the access read above, so the app can say so before anything is refused.
- **At 100% only new uploads pause.** Viewing, downloading and deleting attachments keep working, and so does recording purchases and expenses — a purchase can be saved [without a receipt](#a-purchase-without-a-receipt) and the document added later. An upload that does not fit is refused with a sentence that says the record can still be saved without it, and nothing is written to storage.
- **Replacing a file when storage is full works, as long as it does not grow.** Replacing an expense's attachment is charged only the **difference**: a smaller or same-size file succeeds even at or over the allowance, and a larger one needs room for the difference alone. The old file's bytes stop counting the moment the record points at the new file.
- **If two people replace the same attachment at once, exactly one wins.** The other is refused with "This attachment was replaced by someone else while the upload was in progress. Reload the record and try again." — its file is removed, nothing about the record changed, and retrying from the reloaded record is safe.
- **An abandoned or crashed upload stops holding storage on its own**, within 30 minutes, without anybody having to clean anything up.
- **After a downgrade a business can be above its new allowance, and nothing is deleted.** Every existing attachment stays viewable, downloadable and deletable; only new uploads that would add bytes are refused, until enough has been freed or the plan is upgraded again.

### The Plan page (issue #970)

Every member reaches **Plan**, a top-level entry under the sidebar's **Settings** heading beside Admin (route `/plan`) — it needs no stronger capability than `Dashboard.View`, which every role and a [support session](#super-admin-support-sessions) hold, because the figures it shows are visible to everybody.

- **The current plan, in plain language.** It shows the effective plan and where it came from, using only the five `entitlement.source` values the server actually publishes today: a paid subscription, a manual grant (labelled "Manual grant" — the page never guesses whether a grant is complimentary or grandfathered, because the server does not say), no active subscription (never labelled cancelled or expired), or, while enforcement is off or grandfathering has not completed, a plain statement that **no plan limits currently apply**. A source value a build does not recognise is shown by its raw name rather than an invented friendly one. Pending, past-due, cancelled, grace and a separate complimentary/grandfathered display are deferred until issue #969 or a reviewed contract extension publishes them.
- **What that plan costs, from the same catalogue the comparison table uses.** The current plan's monthly price is the matching row of the server catalogue, never a figure kept in the app. If the catalogue cannot be read, or has no row for the plan the server named, the card says the price is unavailable rather than showing one it guessed.
- **Storage and connected machines beside it**, read from the same `GET /api/me/access` answer: an accessible progress bar for attachment storage with the 80% warning and 100% full message (see [Attachment storage](#attachment-storage) above), and the connected-machine count against the Pro allowance with its "as of" time, a **stale** badge with its age, or a plain-language reason when the count is unavailable (see [Connected machines and the Pro allowance](#connected-machines-and-the-pro-allowance-issue-978)). Machines over the allowance are noted as billed, never blocked.
- **The Free/Starter/Pro comparison table comes from the server's own catalogue** (`GET /api/me/plan-catalogue`, read from `Inventory.Domain.Subscriptions.PlanCatalogue`) rather than any price hard-coded in Angular. Every plan's price and storage allowance are visible to every member; the per-extra-machine rate on Pro additionally needs `Dashboard.ViewFinancials`, the same capability that gates every other billing figure.
- **An Owner sees an upgrade/manage-billing action, and everyone else is told to ask their Owner** — both are withheld entirely inside a support session or a [role preview](#previewing-the-app-as-a-role-issues-720-and-721), because neither is a context a write or a billing action belongs in. Until billing (issue #969) exists the Owner's action is text only — "coming soon" — with no checkout or success state.
- **It re-reads itself for free.** The page subscribes to the same cached `GET /api/me/access` answer every other capability-aware page does, so a support session starting or ending and a role preview changing both reach it through the existing re-reads those features already trigger, with no extra call of its own. There is no business switching on it — a member sees only their own current business.

### Grandfathering, in one sentence

When plan enforcement is being switched on, a human runs [`grandfather-business-plans`](#grandfathering-existing-businesses-onto-pro) once: every business that was already trading (or had traded and been offboarded) before the recorded cutoff is given a **Pro grant with no end date**, every other business starts on **Free**, and the command records the completion marker enforcement waits for. A pending application approved after the cutoff starts on Free, and the command is safe to run again — it changes nothing once it has completed.

## Privacy: the personal data this application stores

The application stores almost no personal data. It holds a vending business's own trading records — products, purchases, sales, expenses and reports — and the only people it records are the business's own members.

- **Who may sign in is recorded as an Entra identity, not as a person.** A `BusinessMembership` row maps the validated `(tid, oid)` claim pair to one business, with a role and a current state. That pair is the identity, and it is the only thing access is ever decided from.
- **A member's display name and email address are stored for display** (issue #524). Both are nullable columns on that membership row, refreshed from the `name` and `preferred_username`/`email` claims of the member's own validated sign-in token, at most once an hour and never more than the latest values. They exist so an Owner can see who their members are instead of a list of object ids.
- **They decide nothing.** No authorization, membership, role, capability or invitation decision reads either value; a name and an email address are mutable, reassignable and not unique across Entra directories. Changing them in Entra changes what is displayed and nothing else — and not on the member's next request: the refresh is claimed at most once an hour per member (issue #524), so the new name or address appears the first time that member signs in or calls the API more than an hour after the last refresh, not immediately. **Role changes are the contrast and are immediate**: a demotion, revocation or reinstatement applies on that member's very next request ([above](#roles-and-capabilities)), because a role is read from the membership row on every request rather than refreshed on a timer.
- **They are never logged.** Neither value appears in a log message, a log property or an error, and neither is reachable through the [platform diagnostics API](#platform-diagnostics-api), whose allowlist excludes the membership table entirely. A request made in a support session (`X-Support-Session`) refreshes nothing, so a supporter's own details can never be written into a member's row.
- **A member who has never signed in has neither value stored**, and no migration, deployment or startup step ever fills them in: the only thing that writes them is that member's own token. Exactly one surface reads them: the Owner-only members list above (issue #533), which shows them to that business's own Owner and reports an explicit `null` for a member who has never signed in. No other API response carries either value, and the audit event for a member change deliberately carries neither.
- **An acceptance of the Terms of Use and Privacy Policy is recorded as that same Entra pair and nothing else** (issue #1259). When somebody applies for a business or accepts an invite, one row records the agreeing person's `(tid, oid)` pair, the business the agreement was given for, the version of the documents they agreed to, the UTC instant and which of the two acts it was. It carries **no display name and no email address** — not the person's, not the business's — because an identifier is what an agreement has to be attributable to and a name is not. It is written in the same transaction as the application or the redemption, so an agreement never outlives an operation that was rolled back and a recorded operation is never missing its agreement; nothing updates or deletes a row, nothing in the application reads one back, and no log line carries one. A Super Admin view of these records is deliberately a later task.
- **An invite's note is free text an Owner typed** (issue #531), so it may well name the person being invited. It is stored on the invite row, shown back to that business's own Owners on the invite list, and nothing else: it decides nothing, nothing looks an invite up by it, and it is deliberately absent from the invite audit event. An invite stores no name and no email address of the person it is for — only the role it grants and the Entra pair of the Owner who created it.
- **Uploaded business documents** (purchase and expense attachments) may contain whatever the supplier's paperwork contains. They are stored outside the API web root, are readable only through authenticated endpoints, and are never committed to this repository.
- **A scanned receipt is sent to Anthropic to be read, and the scan request itself stores only the business's monthly scan count** (issue #1163, [Scanning a receipt into a purchase draft](#scanning-a-receipt-into-a-purchase-draft-issue-1163)). When a Pro business scans a receipt, what leaves this application is the receipt image or PDF itself and the **names and ids of that business's own products and suppliers** — nothing else about either: no cost, no stock level, no price, no GST rule, no contact detail, and nothing about any other business. A receipt is a supplier's paperwork and may name the business, its site and what it bought. **The scan request itself stores nothing of the receipt**: not the reader's answer, not the draft, and no purchase — the suggestion is returned to the member who asked for it. If the member goes on to save the purchase, the **Add Purchase page attaches that same file to the create request, and it is stored as the purchase's document — exactly as any uploaded receipt would be — unless the member removes it first**; cancelling or never saving leaves nothing stored. The scan is recorded only as a count: the business id, the outcome, how long it took, how many pages and how many tokens, with **no receipt text, file name or product name in any log**. A scan that ended as unavailable also records why (issue #1236): the status the reading service answered, its own error type and message — its message capped at 200 characters on one line, and withheld entirely when it can be seen to quote what the request carried (a product or supplier name of the business, of any length, a piece of the file, part of the key, or a distinctive piece of the instructions sent with it) — and the request id. That message is the one piece of free text any scan log holds; it is the service's own words rather than the receipt's, and what the check cannot recognise — an excerpt too short to tell apart from the service's own wording — is recorded in [docs/architecture.md § Receipt scanning](docs/architecture.md#receipt-scanning-issue-975) rather than claimed away. The error body itself is never logged, because an error body can quote the request back. Since issue #1164 the business's own [monthly scan count](#100-scans-a-month-issue-1164) is stored too, and it is a count in the same sense — a business, a month and a number, with no column that could hold a file name, a supplier, a product, an amount or any part of a draft. Scanning is off entirely unless a key is configured ([`ReceiptScanning__ApiKey`](#configuration-and-secrets)). **Receipt scanning is not the only feature that sends anything to Anthropic**: the [scheduled price collector](#the-scheduled-price-collector-issue-924) also sends shared-catalogue product names and search text to Anthropic as part of its nightly supplier-price search. The published **Privacy Policy** §5, "AI and supplier-price collection" (`/privacy-policy`), is the authority for what each feature sends and stores.
- **A platform administrator may be granted a time-limited, audited, read-only look at a business's data** (issues #550 and #551). A [support session](#super-admin-support-sessions) records which business, which administrator, why they needed to look, and when the session ran and ended; it lasts 60 minutes, only one may be open at a time, and the record cannot be edited or deleted by the surface that creates it. A request made inside one reads that business and can change nothing — not a row, not a document — and never uses the business's Nayax credentials; it cannot see the members page at all, so members' names and email addresses stay private. Every such request is audited with the endpoint it reached, never with what it read. **Businesses must be told this is possible**, which v1 does in the terms and privacy text; notifying a business's Owners in the app is a documented follow-up. The reason the administrator typed is stored and logged on purpose: it is what makes such access reviewable afterwards.

See [docs/architecture.md § Member display name and email](docs/architecture.md#member-display-name-and-email-issue-524) for the design and the exact write path.

## Configuration and secrets

Backend configuration follows normal ASP.NET Core precedence. Override local or deployed values with user-secrets, environment variables, or the hosting platform's configuration instead of committing credentials.

Common environment-variable names include:

```text
ConnectionStrings__DefaultConnection
NayaxLynx__BaseUrl
NayaxTokenProtection__ActiveKeyId
NayaxTokenProtection__Keys__<key-id>
NayaxSqs__QueueUrl
NayaxSqs__DeadLetterQueueUrl
NayaxSqs__Region
NayaxSqs__AccessKeyId
NayaxSqs__SecretAccessKey
NayaxSqs__VisibilityTimeoutSeconds
ReceiptScanning__ApiKey
ReceiptScanning__BaseUrl
ReceiptScanning__Model
ReceiptScanning__TimeoutSeconds
ReceiptScanning__MaxImageBytes
ReceiptScanning__MaxPdfBytes
ReceiptScanning__MaxPdfPages
PlatformAdmin__DirectoryTenantId
PlatformAdmin__ObjectId
ExternalId__Instance
ExternalId__TenantId
ExternalId__ClientId
PriceCollector__TenantId
PriceCollector__ClientId
PriceCollector__RunExpiryHours
SelfServiceOnboarding__Enabled
Subscriptions__EnforcementEnabled
Subscriptions__BetaProGrantOnApproval
Cors__AdditionalAllowedOrigins__0
APPLICATIONINSIGHTS_CONNECTION_STRING
```

`Cors__AdditionalAllowedOrigins__0` (then `__1`, ...) adds a browser origin to the API's CORS policy beside the two fixed ones, the local dev server and the production frontend. It is absent in source control, so production allows only those two. The hosted testing environment sets it to its own frontend origin. Each value must be a bare `https://<host>` origin, and an invalid value fails startup; see [Hosted testing environment](docs/testing-environment.md).

`NayaxLynx__BaseUrl` is the only Nayax **connection** setting left: it is non-secret, global, and validated at startup — the API refuses to start with a missing or invalid value rather than failing on the first Nayax call. **The operator id and the access token are not configuration any more** (issue #520): each business's own pair is held encrypted in its connection record and is read per call from the trusted current business, with no fallback to a global value or to another business's. Startup therefore requires neither, and an API with no Nayax credential configured at all starts and serves every non-Nayax feature normally; a business whose record is empty gets a stable "Nayax is not connected" error on its Nayax features and nothing else. See [docs/architecture.md § Per-business Nayax credentials](docs/architecture.md#per-business-nayax-credentials-issue-520).

A still-configured `NayaxLynx__OperatorId`, `NayaxLynx__AccessToken` or legacy `Nayax__Token` is read by exactly one thing: the human-run [`migrate-nayax-connection`](#migrating-the-nayax-connection-into-the-business) command, which moves that pair into the existing business's encrypted record (`NayaxLynx__AccessToken` is preferred over `Nayax__Token` when both are set). Leave them in place until that command has been applied and Nayax has been verified, then remove them as a deliberate human step — [docs/tenant-rollout.md § When to remove the global settings](docs/tenant-rollout.md#when-to-remove-the-global-settings) is the procedure. They are still secrets while they exist: never commit them, and the token is never logged.

`NayaxTokenProtection__ActiveKeyId` and `NayaxTokenProtection__Keys__<key-id>` are the encryption keys a business's **own** stored Nayax access token is protected with (issue #518). Each key is a base64-encoded 256-bit (32-byte) AES key and is a secret: set it with `dotnet user-secrets` locally or Key Vault/App Service configuration in Azure, and never commit it. `ActiveKeyId` names the key new ciphertext is produced with, and the key id is stored beside each ciphertext, so a rotation adds a second `Keys__<key-id>` entry and repoints `ActiveKeyId` while the previous key stays configured until nothing names it any more; removing a key is what retires it, and it makes anything still encrypted with it undecryptable on purpose. A half-configured section — an active key id with no matching key, a value that is not base64, a key of the wrong length — fails at startup with the setting named. **The section is empty in `appsettings.json`, and that is the shipped state**: with no key configured the API starts and runs completely normally, and only storing or reading a *per-business* Nayax token fails closed. Since issue #520 that is what every Nayax call does, so **an environment that uses Nayax must have a key provisioned** — it is a human step, and it must happen before the existing business's credential is moved into the table by [`migrate-nayax-connection`](#migrating-the-nayax-connection-into-the-business) (issue #519), which refuses with the setting named until it is. Keep the key configured afterwards: removing the key that encrypted a stored token is what makes that token undecryptable. An environment with no Nayax integration at all needs no key and is unaffected. See [docs/architecture.md § Per-business Nayax connection](docs/architecture.md#per-business-nayax-connection-issue-518) and [§ Per-business Nayax credentials](docs/architecture.md#per-business-nayax-credentials-issue-520).

`NayaxSqs__*` are the six settings of the [Nayax SQS sales reader](#the-nayax-sqs-sales-reader-issue-1103) below. `NayaxSqs__SecretAccessKey` is a **secret**: set it with `dotnet user-secrets` locally or a Key Vault reference in Azure, never commit it, and never put it in a log, an issue or a pull request. The other five are not secrets but are still **absent from `appsettings.json`, which is the shipped state**: with no `NayaxSqs__QueueUrl` the reader is not started at all, the API starts and runs exactly as it did before, and one information line says the reader is off. A queue URL **with** a missing region, key id or secret fails at startup with the setting named, because a deployment that asked for the reader and silently imported nothing would be worse than one that refused to start. `NayaxSqs__VisibilityTimeoutSeconds` must match the queue's own visibility timeout (120 seconds); blank or out of range falls back to that default. All six are read once at startup, so filling them in takes effect on the next restart.

`ReceiptScanning__*` are the settings of [receipt scanning](#scanning-a-receipt-into-a-purchase-draft-issue-1163) (issue #1163). `ReceiptScanning__ApiKey` is a **secret**: set it with `dotnet user-secrets` locally or a Key Vault reference in Azure, never commit it, and never put it in a log, an issue or a pull request. It is **absent from `appsettings.json`, which is the shipped state**: with no key, `POST /api/purchases/scan` answers `503 "Receipt scanning is not available"`, nothing leaves the process, and the rest of the API is untouched — so **deploying without the key is safe**. A key configured beside a broken setting beside it — a blank model, a timeout of zero, a limit of zero, a non-https base URL — fails at startup with the setting named. The other six are not secrets: `ReceiptScanning__BaseUrl` defaults to the reader's documented base address (`https://api.anthropic.com/`) and is overridable only so a test host can point the typed client at itself, `ReceiptScanning__Model` defaults to the model decided on issue #1163 on 10 November 2026 after a test on 8 real receipts, `ReceiptScanning__TimeoutSeconds` to 60 (there is **no automatic retry** — a retried scan is a second payment), and `MaxImageBytes`, `MaxPdfBytes` and `MaxPdfPages` default to the reader's documented image, PDF and page limits — 5 MB, 32 MB and 100 pages respectively; they are settings rather than constants because a vendor's limits change, and the endpoint's own 8,000,000-byte upload cap applies first in any case (raising that one is a code change, not a setting). All are read once at startup, so filling them in takes effect on the next restart. **The production key is set only after issue #1164's 100-scan monthly cap is deployed and plan enforcement is on** (the launch gate recorded on #1163, which [100 scans a month](#100-scans-a-month-issue-1164) satisfies); until plan enforcement is on, scanning is refused for every business whatever the key says, because it is the one plan feature that [fails closed](#how-a-plan-is-enforced). **The cap itself is not a setting**: it is compiled in, for the reason the storage allowances are, so no configuration change can raise or remove it.

`APPLICATIONINSIGHTS_CONNECTION_STRING` is the Application Insights connection string, a secret that is never committed — see [Observability and error diagnostics](#observability-and-error-diagnostics). Unlike the Nayax base URL it is optional: with the variable absent or blank no telemetry is registered at all and the API starts and runs normally, which is what local development and the automated tests do.

`PlatformAdmin__DirectoryTenantId` and `PlatformAdmin__ObjectId` name the platform super-administrator for the two platform-admin APIs below — [diagnostics](#platform-diagnostics-api) and [businesses](#super-admin-businesses-api). Neither is a secret — an Entra object id is an identifier that grants nothing without a validated token carrying it — so they are ordinary application settings and need no Key Vault reference, but they are a real person's identifiers and are therefore **empty in `appsettings.json` and must never be committed**. Set them with `dotnet user-secrets` locally or application settings in Azure.

`ExternalId__Instance`, `ExternalId__TenantId` and `ExternalId__ClientId` name the one Microsoft Entra External ID tenant whose tokens the API also trusts (issue #710) — see [Customer identity: a second trusted issuer](#customer-identity-a-second-trusted-issuer-issue-710). None of the three is a secret, for the same reason the `PlatformAdmin` pair is not, so they are ordinary application settings with no Key Vault reference; they are nevertheless **empty in `appsettings.json` and must never be committed**. All three empty is the shipped, fail-closed state: the second bearer scheme is not registered, every token from that authority is rejected, and workforce sign-in is unaffected. A section that is half-filled or holds a value that is not what the setting means behaves identically and logs a startup error naming the setting. The values are read once at startup, so filling them in takes effect on the next restart. `ExternalId__Scopes` sits beside them, defaulted to `access_as_user`; it is recorded for discoverability only, because the scope every controller actually requires is enforced by `[RequiredScope("access_as_user")]`, not read from this setting.

`PriceCollector__TenantId` and `PriceCollector__ClientId` name the one scheduled price collector whose app-only token the API trusts (issue #924) — see [The scheduled price collector](#the-scheduled-price-collector-issue-924) below. Neither is a secret, for the same reason the `PlatformAdmin` pair is not, so they are ordinary application settings with no Key Vault reference; they are nevertheless **empty in `appsettings.json` and must never be committed**. Both empty is the shipped, fail-closed state: the collector bearer scheme accepts nothing, the collector policy denies everybody, and `GET /api/price-collector/work` answers `401` to every request while every other endpoint is unaffected. A section that is half-filled or holds a value that is not what the setting means behaves identically and logs a startup error naming the setting. `PriceCollector__RunExpiryHours` is how long an issued run stays open unless the collector reports back; blank, unparseable or outside 1–168 means the owner's default of **6 hours**, logged when it falls back, and it is never read as "no expiry". All three are read once at startup, so filling them in takes effect on the next restart.

`SelfServiceOnboarding__Enabled` switches [self-service business onboarding](#starting-a-business-self-service-onboarding) on (issue #541). It is not a secret, and it is **`false` in `appsettings.json`, which is the shipped state and the only one source control carries**: with it off `POST /api/onboarding/business-applications` answers `404` and `GET /api/me/account-state` reports `onboardingEnabled: false`, so nobody can create a business in a deployment that has not deliberately opened the door. An absent, blank or unparseable value is read as off, and the value is read once at startup, so changing it takes effect on the next restart. Switching it on in production is a human decision with a verified release gate in front of it — [docs/tenant-rollout.md § Enabling self-service onboarding](docs/tenant-rollout.md#enabling-self-service-onboarding-issue-541).

`Subscriptions__EnforcementEnabled` switches [business plan enforcement](#business-plans-free-starter-and-pro) on (issue #966). It is not a secret, and it is **`false` in `appsettings.json`, which is the shipped state and the only one source control carries**: with it off every business is unrestricted and behaves exactly as it did before plans existed, and `GET /api/me/access` reports `entitlement.enforced: false` with no plan at all. An absent, blank or unparseable value is read as off, and the value is read once at startup, so changing it takes effect on the next restart. Switching it on is a human decision with two gates in front of it: the [`grandfather-business-plans`](#grandfathering-existing-businesses-onto-pro) command must have completed first — otherwise the API logs a startup error and keeps treating every business as unrestricted — and the paid plans themselves are switched on only when the whole rollout is released together (issue #965's launch gate).

`Subscriptions__BetaProGrantOnApproval` makes [approving a business application](#super-admin-businesses-api) also grant that business open-ended Pro for the public beta (issue #1258) — see [Pro is free during the public beta](#pro-is-free-during-the-public-beta-issue-1258). It is not a secret, and it is **`false` in `appsettings.json`, which is the shipped state and the only one source control carries**: with it off an approval writes no grant at all and behaves exactly as it did before. An absent, blank or unparseable value is read as off, and the value is read once at startup, so changing it takes effect on the next restart. It is a **separate** setting from `Subscriptions__EnforcementEnabled` and is deliberately switched on **first**: the beta businesses have to hold their grant before anything is enforced, or enforcement would put every one of them on Free. Switching it off again stops new grants only — every grant already written stays until a Super Admin ends it on that business's Plan dialog.

Uploaded purchase and expense documents are stored outside the API web root, under the content root's `protected-files/` folder, with their metadata in SQLite; they are readable only through the authenticated API endpoints. Do not commit uploaded business documents, local databases, or credentials.

## The scheduled price collector (issue #924)

The shared supplier price catalogue is collected by a scheduled GitHub Actions workflow, and it signs in to this API **without a person and without a stored password**. This section is the human setup that makes that possible; the boundary itself is [docs/architecture.md § The price collector's app-only path](docs/architecture.md#the-price-collectors-app-only-path-issue-924), [§ Collector work list](docs/architecture.md#collector-work-list-issue-924), [§ Collector results](docs/architecture.md#collector-results-issue-937) and [§ Collector product matching](docs/architecture.md#collector-product-matching-issue-941).

```text
GET  /api/price-collector/work                          issues one run and answers the work it is to do
POST /api/price-collector/results                       one batch of what it read off a shelf
POST /api/price-collector/matches                       what it thinks each waiting product is
POST /api/price-collector/work-items/{id}/outcome       finishes one search
POST /api/price-collector/runs/{id}/complete            closes the run
```

**What has shipped.** The authentication path, the work list, the results endpoints (#937), the matches endpoint (#941), the JB Metro lookup script (#927), and the collector prompt, the Apify limits and the helper scripts (#926, see [Running the collector scripts locally](#running-the-collector-scripts-locally) below). The scheduled workflow itself, its Claude CLI flags, its permission settings and its secrets (#929) are a separate task, so nothing runs this on a schedule yet.

**The shipped state trusts no collector.** `PriceCollector__TenantId` and `PriceCollector__ClientId` are **empty** in `appsettings.json`, which is both the fail-closed state and the rollback lever: with them empty the collector endpoint answers `401` to every request, issues nothing, and no other endpoint is affected in any way. A half-filled or malformed section means the same thing and is logged as a startup error. Neither identifier is a credential — the API validates with Entra's published signing keys and the collector holds no secret either — so they are ordinary application settings with no Key Vault reference, and no real identifier may be committed. Supply them with `dotnet user-secrets` locally or application settings in Azure; see [Configuration and secrets](#configuration-and-secrets).

Human-controlled portal setup this depends on (no agent may perform any of it, and the API deliberately does not check that it was done):

- **Add the app role to the API app registration.** Value exactly `PriceCollector.Run`, with **Applications** as the allowed member type — an application role, not a delegated scope. The API compares the value ordinally, so the spelling has to match.
- **Register the collector application** in the owner's tenant, as its own app registration. It needs **no** client secret, **no** certificate and **no** redirect URI.
- **Add a federated credential** on that registration for GitHub OIDC workload identity federation, scoped to this repository and to the workflow's own environment or branch — that scoping is what stops another repository obtaining the same token. Nothing about it is stored here.
- **Assign the role**: grant the collector application the `PriceCollector.Run` **application** permission on the API registration, and grant admin consent for it. An unassigned application authenticates nowhere: a token without the role is `401`.
- **Set the two App Service settings** to that tenant's GUID and that registration's application id, and restart. Optionally set `PriceCollector__RunExpiryHours`.
- Decide the API registration's accepted access-token version if you have not already; the API pins both audience spellings (`<client-id>` and `api://<client-id>`), so either validates, and reads the calling application from `azp` or `appid` accordingly.

**Why both identifiers are pinned, and not just the role.** The workforce scheme is multi-tenant (`TenantId: common`), so another Entra tenant can consent to this API and assign `PriceCollector.Run` to an application of its own — and Microsoft signs that tenant's tokens with the same key set, so the signature is genuine. Pinning `tid` is what makes that somebody else's token, and pinning `azp`/`appid` is what stops the owner's *other* workloads. The token must also carry **no delegated scope at all**, because Entra puts an assigned application role in a signed-in person's token too: that rule is what stops a person impersonating the collector.

**Which suppliers a run searches.** Every supplier master record whose **Search prices** switch is on and that has a collection route, on every run (issue #1077, and the owner's decision of 1 November 2026 that there is no per-supplier cadence). Whether the platform still *suggests* that supplier to businesses is a separate switch and is no part of this: see [Super Admin supplier presets](#super-admin-supplier-presets) and [Pausing one supplier's searches](docs/price-collector-testing.md#pausing-one-suppliers-searches).

**How much one run is handed.** A run is issued at most 2,000 work items — one product and one supplier each — and each published product carries at most 50 listings and 100 refused master products with it, so a large catalogue cannot produce an unbounded payload. When a run hits the work-item bound it says so (`workItemLimitReached`) and the **next** run is issued the products this one omitted: the products form one rotation and each run starts after the product the last one stopped at, so every tracked product is searched over successive runs rather than only the first stretch of the catalogue. A product whose listings or refusals were omitted says so too, and a waiting product whose refusals were omitted is marked `matchingSuppressed`, which means no master product may be matched to it on that run — a key in that state, or a product with more than 50 listings, is a catalogue entry worth a Super Admin's look. See [docs/architecture.md § Collector work list](docs/architecture.md#collector-work-list-issue-924).

### Verified Apify retailer configuration

The owner-confirmed actor identities are `abotapi/kmart-au-scraper`,
`axlymxp/bigw-product-scraper` and `dromb/big-w-au-product-scraper` (schemas inspected
31 October 2026). Their exact search/fallback inputs are in `scripts/price-collector/prompt.md`.
The guard forces reviews and unnecessary enrichment off and bounds internal search pages.
The three actors remain `actorIdConfirmed: false`: metadata verification is not the paid dry run
required by #926. Regular activation waits for output and cost evidence; the manual test workflow
can explicitly permit these already verified actors in one private, bounded sample to obtain it,
without changing the repository flags.
The repository sets no dollar cap (owner decision, 31 October 2026): spending is capped by the
Apify account usage limit, which must keep overage disabled so it suspends runs instead of billing
more; the guard's per-run call cap is what stops a run that loops.

### Running the collector scripts locally

The collector side lives in `scripts/price-collector/` and is plain Node with no dependencies: the run's instructions (`prompt.md`), the Apify MCP configuration and per-actor rules (`apify-mcp.json`, `apify-limits.json`), the `PreToolUse` guard that enforces them (`apify-guard.mjs`), and the two scripts that talk to this API. The complete design is [docs/architecture.md § The collector prompt, the Apify limits and the helper scripts](docs/architecture.md#the-collector-prompt-the-apify-limits-and-the-helper-scripts-issue-926).

Both scripts read the API base URL and the collector's bearer token from the environment, and never from an argument or a default — a token on a command line is a token in a process list:

```bash
export PRICE_COLLECTOR_API_BASE_URL="https://localhost:7001"   # your test API, no trailing slash needed
export PRICE_COLLECTOR_API_TOKEN="<an app-only token for the configured collector application>"

# 1. The work list. Run it once: reading it issues a run, and a second call expires the first.
node scripts/price-collector/get-work.mjs            # the collector's view: one entry per search
node scripts/price-collector/get-work.mjs --raw      # the API's answer verbatim

# 2. What a run would write, by hand, for one of the work items the step above printed:
mkdir -p price-collector-out
# price-collector-out/<work-item-id>.json   — see scripts/price-collector/output.schema.json
# price-collector-out/match-<key>.json      — one match proposal, when something is awaiting one

# 3. The submission the scheduled workflow runs after the collector finishes or stops.
node scripts/price-collector/submit-results.mjs --dir price-collector-out --run-id 41
```

`get-work.mjs` exits `1` on a non-2xx answer, an unreachable API or an answer that is not a work list, and `2` when a setting is missing — printing nothing on stdout in each case, because half a work list read as the night's work is a night of listings silently not checked. `submit-results.mjs` validates every file on its own, skips and reports one it cannot use, posts the match files before the result files, sends a work item's outcome only after all of its batches succeeded, and always completes the run at the end so unanswered searches are recorded as "not searched". Both print counts and reasons only: no price, product name, supplier product id, base URL or token. `price-collector-out/` is git-ignored; never commit a collector output file, and never put a token in one.

To see what the run itself would do without spending anything, read `scripts/price-collector/prompt.md`: it is the reviewed instruction set, and the guard beside it is what makes the actor rules, the per-run call cap and the write-once output folder true whatever the model does. The tests (`bash scripts/validate.sh`) make no live call at all.

**What the guard refuses, and why it refuses more than you might expect.** `apify-guard.mjs` is the `PreToolUse` hook that decides every Apify call in its own process, and it allows no call it cannot count. It calls only an actor `apify-limits.json` lists **and** marks `actorIdConfirmed: true` — the three actors whose ids and input field names the owner has still to confirm in the bounded dry run are refused outright, so today Varnmill is the only Apify actor a run may call (the JB Metro route is not an Apify actor) and confirming another is a one-line change in that file. Each allowed call is **reserved** before it is allowed: the run's call count is read, compared against the per-run call cap and written inside a cross-process lock, and flushed to the disk before the answer comes back, so two calls at once cannot take the same remaining allowance. Only a state file that does not exist yet is read as a run with no calls; an accounting that cannot be read, is corrupt, cannot be locked or cannot be written refuses the paid call instead of starting the count again. The guard sets and counts no dollar amount: the Apify account usage limit is the spending cap. A refused call leaves the accounting untouched, and a `Write` is guarded without consulting it at all — a broken state file can stop a run from spending and can never make the output folder permissive.

**What the collector can and cannot reach.** One controller, and nothing else in the API. Its request carries no business at all, so every tenant query filter and the central write enforcement stay fully in force, and the only tenant-owned data it may read is the deduplicated product **search text** of the shared catalogue — a product name, a unit label and a folded key, none of which says whose product it is. No response carries a business id, business name, business product id or price. The tables it writes belong to no business, with one reviewed exception: an automatic match (#941) sets the status, master product and match source of the price-tracking mappings that carry the key it matched, and may write nothing else about them — see [docs/architecture.md § Collector product matching](docs/architecture.md#collector-product-matching-issue-941). **Nothing it reports becomes a price by itself**: a reading of a listing nobody has confirmed is held where a person can see it, and the [Super Admin supplier price review](#super-admin-supplier-price-review) is what confirms, corrects or refuses it. Reverting is clearing the two settings: no deployment, schema change or data step is involved, and the runs and work items already stored are retained.

### Manual collector integration test (#929)

The actor choices have already been tested; the next check is the complete collector flow against
a disposable **test API**. The `Price collector` workflow issues a small sample,
runs Claude without the Restockroo bearer token, then submits finished results and completes the
run even if the model step fails. Its default `test` target never reaches the
production API; a separate `production` target runs only from `main`, in its own reviewer-protected
`price-collector-production` environment. See
[Manual collector test](docs/price-collector-testing.md) for Entra/OIDC and GitHub environment setup,
the production checklist,
the normal and interrupted runs, sample limits, and actual provider cost evidence. Human review,
release to `main`, environment setup and dispatch are separate from implementing the workflow.

## The Nayax SQS sales reader (issue #1103)

Nayax Core can deliver every transaction to an Amazon SQS queue within seconds of the vend. One shared
Restockroo queue carries **every** business's transactions, one send-only AWS IAM user sends each
business's, and a message is attributed to a business by the SQS `SenderId` system attribute — which a
Super Admin records on the business's [Nayax SQS sender](#super-admin-businesses-api) card. This
section is the human setup and the operations runbook; the design is
[docs/architecture.md § Nayax SQS sales reader](docs/architecture.md#nayax-sqs-sales-reader-issue-1103).

With no `NayaxSqs__QueueUrl` configured the reader is not started at all, which is the shipped state:
sales are imported only by the Dashboard's own refresh, exactly as before.

### What a human sets up, once

**In AWS** (none of this is done by the application, and the application can create none of it):

- **The main queue**: visibility timeout **120 seconds**, message retention at least **4 days**.
- **A dead-letter queue** on it: `maxReceiveCount` **5**, retention **14 days** — longer than the main
  queue on purpose, because AWS keeps a redriven message's original enqueue time.
- **A CloudWatch alarm** on the dead-letter queue's visible messages above 0.
- **The reader IAM user**: `ReceiveMessage`, `DeleteMessage`, `ChangeMessageVisibility` and
  `GetQueueAttributes` on the main queue, and **only** `GetQueueAttributes` on the dead-letter queue.
  Nothing in this application sends, purges, or receives from the dead-letter queue, and the port it
  calls SQS through offers no way to.
- **A send-only IAM user per business**, whose user id (`aws iam get-user --user-name <user> --query
  User.UserId`) is what a Super Admin records against that business.

**In the App Service**: the six `NayaxSqs__*` settings above, with the secret as a Key Vault reference,
and **Always On switched on**. Always On is a real prerequisite rather than a nicety: without it the
platform may idle the process out, and an idle process polls nothing — sales would then arrive only when
somebody next loaded the Dashboard, which is the behaviour this feature exists to replace.

Do not switch production consumption on until the verification and conflict work of issues #1104 and
#1105 is deployed — that is parent #1100's rollout rule. The [hosted testing
environment](docs/testing-environment.md) is deliberately given no `NayaxSqs__*` settings at all: a
second reader on the production queue would *take* messages the production API then never sees.

### Reading the reader's own state

The reader logs one line per message with the queue message id, the business id, what it did with the
message and a fixed reason code, one warning per failed poll with the exception type and the backoff it
chose, and one warning whenever the dead-letter queue is not empty. **No log line ever carries a message
body, a receipt handle, a card or customer value, an AWS key, a queue URL or a sender id** — a queue
message is somebody's card transaction, and a receipt handle is a capability to change or delete a queue
message. If you need to see a message, look at the queue in the console, not at the logs.

```kql
// Did the reader say anything in the last hour, and what?
traces
| where timestamp > ago(1h)
| where message has "Nayax SQS"
| project timestamp, message, severityLevel
| order by timestamp desc
```

### Runbook: the dead-letter queue is not empty

A message reaches the dead-letter queue after five receives that did not finish it. That is not a bug
report on its own — it is the queue doing what it was configured to do — but it always means at least
one transaction was **not** imported, so it is worth looking at every time.

**How long that takes depends on why the message failed.** A message refused for good — an unknown
sender, a business that is not trading, a message that is not a transaction this application consumes —
is released immediately and is in the dead-letter queue within minutes. A message that failed because
something was *unavailable* (the database, the business's Nayax connection, or Nayax itself) now waits
out a growing schedule instead: **45 s, then 30 min, then 3 h, then 9 h, then 11 h** between receives
(issue #1305). Its fifth and last attempt is therefore about **12½ hours** after the first one, and it
appears in the dead-letter queue roughly **23½ hours** after that first receive. So an outage that is
fixed overnight — an expired Nayax token, say — is retried by the queue itself and needs no redrive, and
a sale that *has* reached the dead-letter queue has already been retried across more than a day. The
hourly `lastSales` reconciliation still covers those sales in the meantime, so a dead-letter message is
not automatically a missing sale; check the sale before concluding it was lost.

1. **Find out why.** The reader's own log lines name the queue message id and a fixed reason code for
   every message it refused. The codes worth acting on are: `SenderUnknown` or `SenderDisabled` (no
   business has that AWS IAM user recorded, or the mapping is switched off — fix it on the Super Admin
   card), `BusinessNotActive` (the business is not approved and trading), `MachineNotInFleet` (the
   machine the message names is not one of that business's machines in Nayax), `MessageRefused` (the
   message is not a transaction this application consumes — a free vend, a void, a pending or
   unrecognised status — see [docs/architecture.md § Nayax SQS transaction
   messages](docs/architecture.md#nayax-sqs-transaction-messages-issue-1102)),
   `RefundUnmatched`, `RefundContradicted` or `RefundNotApplicable` (a refund this application could
   not place against one of your stored sales — see [Refunded sales](#refunded-sales-issue-1107)), and
   `ConnectionUnavailable` or `RebuildPending` (the business's Nayax connection or plan, or a product's
   cost history, needs attention first).
2. **Look at a sample if you must.** Use the AWS console's **Poll for messages** on the *dead-letter*
   queue. Treat what you see as a consumer's card transaction: do not paste it into an issue, a pull
   request, a chat message or a log.
3. **Fix the cause.** Record or re-enable the sender, approve the business, add the machine in Nayax,
   reconnect Nayax, repair the product's cost history — whatever the reason code points at. Nothing is
   fixed by replaying first.
4. **Replay, deliberately.** Once the cause is fixed, use the AWS console's **Start DLQ redrive** on
   the dead-letter queue to move the messages back to the main queue. **Only the repository owner does
   this, and only after step 3.** It is a human console procedure for the same reason a database
   restore is: it replays real financial transactions, and replaying them while the cause is still
   present simply fills the dead-letter queue again. No code path, workflow, alert action or agent may
   redrive it, and this application has no permission to.
5. **Check it emptied.** The depth is read every five minutes and warned about while it is above zero,
   so the warning stopping is the confirmation.

Messages that are genuinely not sales this application consumes — a free vend, say — stay in the
dead-letter queue as the sample that decides what to do about them. Deleting them is a decision, not
housekeeping.

## Refunded sales (issue #1107)

When Nayax refunds a sale, **the money comes off your reports and the item stays gone.**

- **The money is reversed.** The sale stops counting as a completed sale: it leaves gross sales, the
  card and cash totals, reconciliation and every completed-sale total — on its own original sale date,
  not the refund's — and the daily report shows it in its refunded note and count, exactly as a
  refunded transaction has always been shown. Nothing is hidden: the sale is still there in the
  transaction report as refunded.
- **The stock stays used.** The machine dispensed the item and you no longer have it, so the sale keeps
  using up its unit at the cost it was sold at. Your costing quantity and inventory value do not go
  back up, and nothing is added back to your storeroom count. If you did get the item back, that is a
  separate stock movement you record yourself.
- **It is not treated as demand.** Reorder suggestions and par/needs figures still use completed sales
  only, so a refund does not ask you to buy another one.
- **It happens once.** The queue can deliver the same message more than once; the second delivery
  changes nothing. A later copy of the original sale cannot undo the refund either.
- **A refund it cannot place is kept, not guessed at.** If a refund names a transaction you have no
  sale for, or disagrees with the stored sale's machine, amount or product, nothing is changed and the
  message is kept in the dead-letter queue as a sample (reason codes `RefundUnmatched`,
  `RefundContradicted`, `RefundNotApplicable`). That holds even when the sale is already refunded: a
  second refund message that disagrees about what was sold is kept for you to look at rather than
  treated as a repeat of the first. That is deliberate: partial refunds are not supported, and a
  refund the application cannot match is for a person to look at.
- **Refunds already in your history count the same way.** Older refunded sales start using up their
  unit the next time that product's cost history is replayed, which happens on its own as that product
  sells. You may see a product's costing quantity and inventory value drop by one unit per past refund
  at that point. Your storeroom count and your reported sales figures do not change.

The design, including what is deliberately not supported, is [docs/architecture.md § Applying a Nayax
SQS refund](docs/architecture.md#applying-a-nayax-sqs-refund-issue-1107).

## The hourly Nayax sales reconciliation (issue #1104)

Every hour, for each business whose SQS sender is recorded and switched on and whose own account is
approved and active, the application reads that business's Nayax `lastSales` with that business's own
credentials and compares it with the sales the queue delivered. A sale the two agree about is marked
verified; a contradiction and a sale `lastSales` did not return are recorded with the evidence behind
them. The design is [docs/architecture.md § Hourly Nayax sales
reconciliation](docs/architecture.md#hourly-nayax-sales-reconciliation-issue-1104).

**There is nothing to configure.** It has no settings of its own: a business is reconciled because a
Super Admin recorded and enabled its [Nayax SQS sender](#super-admin-businesses-api), so a deployment
with no senders recorded sweeps nobody and makes no Nayax call. It runs about five minutes after a
restart and then every 60 minutes, one business at a time. **Always On** is the same prerequisite the
queue reader has, and for the same reason: an idled process runs nothing.

**It changes no figure.** A verified, conflicting or flagged sale still counts exactly as it did
before — stock, costs and reports follow the sale's own status, not its verification state, except
that a contradicted or owner-excluded sale is kept out of both (issues #1105 and #1107). Acting on a
conflict is issue #1105's work.

**Nothing is proved by a sale being missing.** Nayax documents `lastSales` as "the most recent sales"
for a machine, with no stated count and no promised window, so a transaction the response did not
include is flagged for a person at most, together with a record of what the response *did* include.
It is never treated as evidence that the sale did not happen.

### What you will see

One log line per business per hour, with that business's key, the run's outcome and counts only —
read, added, verified, conflict, needs investigation, absence rows, skipped, and whether the run
counted as succeeded. **No line carries a transaction id, an amount, a currency, a machine or a
product**: those belong in the business's own records, not in an operator's log.

```kql
// What did the last sweep do, per business?
traces
| where timestamp > ago(2h)
| where message has "Reconciled Nayax sales for business"
| project timestamp, message
| order by timestamp desc
```

A run is counted as *succeeded* only when it did everything: every machine read without error,
persistence committed, every observation recorded and no cost rebuild left behind. A run that was
skipped or that failed anywhere simply leaves the business's last success instant where it was, and
the next hour tries again — there is no state to repair by hand.

### What a person pressing Refresh sees

The hourly run and the Dashboard's own sync share one lock per business, so they never run at once. A
Dashboard load or Refresh that arrives while a run is in progress waits up to a minute and then gets
**`409 Conflict`** from `POST /api/nayax-sales-sync` — "A sync for this business is already running.
Try again shortly." The Angular app treats that as a skip rather than an error: no message is shown
and nothing is retried, because the run in progress is already producing exactly the data the page
wanted. The attempt costs the business **none** of its refresh allowance, so a person who presses
Refresh again a moment later is not told they have refreshed too often.

That `409` is distinct from the endpoint's other answers and each keeps its own meaning: `204` the
sync ran, `200` it was skipped — because the sales were synchronized in the last three minutes, or
because this business is **live via SQS** (below) — `429` the business has refreshed too many times
too recently (with `Retry-After`), and `409` a sync for this business is already running (with no
`Retry-After` — the wait is however long that run still needs).

### The Dashboard stops syncing on load while a business is live (issue #1106)

For a business on the queue, opening the Dashboard no longer calls Nayax for every machine — **but
only while the queue is demonstrably working**. All three of these must hold:

- a Super Admin has recorded an **enabled** Nayax SQS sender for the business;
- the reader is healthy: its last successful poll is **less than 2 minutes** old and no receives have
  failed since (an *empty* poll counts as successful — a quiet fleet is not a failure);
- the business's hourly reconciliation **fully succeeded less than 150 minutes** ago.

150 minutes is deliberate: with hourly runs, a success at minute 0 and missed runs at 60 and 120 keeps
the business live until minute 150, so it is a **30-minute grace after the second missed run** rather
than a limit that expires the moment one is missed.

When all three hold, the Dashboard's freshness line reads **"Live from Nayax · last sale received
\<Sydney time\>"**, or **"Live from Nayax · no sales received yet"** when the queue has delivered
nothing yet, and the page makes no Nayax call at all. Otherwise it reads "Sales synced N min ago"
exactly as before. **Refresh always forces a full read** of `lastSales`, live or not, and is still
rationed by the refresh allowance. The time since the last message is never a condition: a quiet queue
with a healthy reader stays live. After an API restart the business is not live until the reader's
first successful poll, and the Dashboard syncs on load in the meantime. The `200` body carries
`liveViaSqs`, `lastSqsMessageReceivedAtUtc` and `sqsNotLiveReason` (`NoSender`, `SenderDisabled`,
`ReaderNotPolling`, `ReaderFailing` or `ReconciliationStale`) — and never the AWS sender id, which no
business-facing surface may read. See [docs/architecture.md § Dashboard sales live from the Nayax SQS
queue](docs/architecture.md#dashboard-sales-live-from-the-nayax-sqs-queue-issue-1106).

## The Nayax sales file import, and how big a file may be (issue #1300)

**Admin → Imports** takes a Nayax transaction export (`.xlsx`, `.xls` or `.csv`) and stores each row
as a sale: a transaction the business already holds is updated, a new one is imported, and a row
without a usable transaction, machine or time is reported as skipped rather than guessed at. If the
file lists the same transaction on more than one row, those rows are applied in file order onto the
one sale — the file's last word about it is what you end up holding — so a repeated transaction is
never stored twice and a later row with empty cells keeps what the earlier one stated.

**One file may carry up to 5,000 sales.** A file with more rows is refused with
*"This file has more than 5,000 sales. For a longer history, export one file per quarter, or use the
sales history import."* and **nothing from it is stored** — not even the rows inside the limit, because
half an import is worse than none. An `.xlsx` whose sheet data would expand past **50 MB** is refused
the same way, from the file's own compressed entry sizes, before the spreadsheet is opened at all.

Both limits are there because a single upload used to decide how much memory the whole server had: a
9.9 MB CSV of 114,250 rows cost about a gigabyte just to be read, and saving it held the database for
minutes. **To import more than 5,000 sales, use the [sales history
import](#the-sales-history-import-issue-1304) on the same page** — it takes a CSV of up to 250,000
rows and imports it in the background — or export a shorter period and upload the files one at a
time.

5,000 is the number the measured database lock below allows, rather than a guess: a file of 20,000
rows held that lock for about fourteen seconds on a slower server, which is longer than any other
work should ever be made to wait.

**While the file is being saved, it holds the database's single write lock** — the same lock the Nayax
SQS queue reader, the dashboard's sales refresh, a purchase and a stock adjustment take. That is
deliberate: it is what makes a sale the queue delivered while your file was uploading an *update*
instead of a failed import. The row limit is sized so a full file holds that lock for about three and
a half seconds and never more than ten, so other work waits briefly rather than failing. Replaying
the affected products' costs happens afterwards, outside the lock. See
[docs/architecture.md § Limits on one uploaded sales file and the write lock it
takes](docs/architecture.md#limits-on-one-uploaded-sales-file-and-the-write-lock-it-takes-issue-1300).

The import needs `Imports.Run` (a Manager or an Owner) and the **Pro** plan, like the rest of the
Nayax features.

## The sales history import (issue #1304)

A new business usually has one to three years of Nayax sales to bring in, and the upload above takes
5,000 rows at a time. **Admin → Imports** therefore has a second card, **Import a sales history**,
that takes the whole thing: a **CSV of up to 250,000 rows**, up to **50 MB**. The upload is checked
and accepted in seconds — it answers with a job, not with counts — and the importing happens in the
background.

**It applies exactly the same row rules as the upload above.** The same transaction identity, the
same instant precedence, the same "a blank cell changes nothing" rule, the same product matching and
the same historical costing: the two imports share that code rather than describing it twice, so a
row cannot mean one thing in a quarterly file and another in a history. What differs is only how the
file is read and saved.

**CSV only.** A spreadsheet cannot be read a row at a time without expanding the whole thing in
memory, which is the cost this import exists to avoid, so an `.xlsx` is refused with *"A sales history
must be a .csv file. Export the history from Nayax Core as CSV."* Export the history from Nayax Core
as CSV and upload that.

**What a refusal looks like.** A file is refused — with nothing at all stored — when it is empty,
larger than 50 MB, not a CSV, not a readable Nayax sales export (no column headings, or no
`TransactionID` column), carries no rows under its headings, or carries more than 250,000 of them.
Each refusal is one readable sentence shown beside the file you chose.

**One history imports at a time per business.** A second upload while one is still running is refused
with *"A sales history import is already running for this business. Wait for it to finish, then upload
the next file."* Two of them would contend for the same database write lock and the same sales rows
for no gain.

**How it runs, and why other work keeps working.** The job reads the file one row at a time — it never
holds the file's rows in memory — and commits them in **batches of 500**, each batch in its own short
database transaction. Between batches the database's single write lock is released, so a purchase, a
stock adjustment or the Nayax SQS queue reader's own save goes through while a year of history is
importing instead of waiting behind it. A batch holds that lock for under a second early in a
history and longer as the history grows, because each row's cost is worked out from its own
product's history up to that sale. Measured on a full 250,000-row history over a 200-product
catalogue, every one of the 500 batches stayed inside the ten-second goal (the longest 2.3 s) and the
whole import took about 9 minutes. **A history that concentrates a quarter of a million rows on a
handful of products is the case that can leave it**: on four products (62,500 sales each), the last
batches reached 9 to 11 seconds and 4 of 500 passed ten. Nothing is lost when that happens — the batch
still commits and the next writer still waits rather than failing — but another save can wait a
little longer than the ten seconds this application aims for. A long history is in any case a job of
many minutes rather than one request nothing else can write around.

**You can follow it, leave the page, and come back.** The card lists this business's recent history
uploads, newest first, with the state (**Queued**, **Importing**, **Completed** or **Failed**), how
far it has got (*"1,500 of 6,000 rows"*) and what the rows turned into (imported, updated, skipped,
could not be read, kept stored values). While something is running the list refreshes itself every
five seconds and stops once nothing is.

**Stopping it is safe, and so is uploading the same file again.** Every count is written in the same
transaction as the sales it describes, so *"1,500 of 6,000 rows"* means exactly 1,500 rows are
imported. A job interrupted by a restart or a database failure resumes from the row after the last
committed batch, and a job that stops for good keeps what it imported and says why. Because a sale is
matched by its transaction id, re-uploading the same file — or a file that overlaps one you already
imported — updates those sales instead of storing them twice.

**Rebuilding the products' costs happens afterwards, not per batch.** Each batch records which
products need their inventory cost replayed, once per product and from that product's earliest
affected sale; the replay itself runs in the application's existing cost-rebuild pass rather than
inside the import, because replaying a product's whole history once per batch is exactly what the
batching is for.

**There is nothing to configure**, and **Always On** is the one prerequisite, for the same reason the
[Reimbursement Report import](#the-reimbursement-report-import-issue-1149) has it: without it an
idled process imports nothing and a queued upload waits for somebody's next request.

It needs `Imports.Run` (a Manager or an Owner) and the **Pro** plan — the same access as the sales
file upload above, because it is the same import.

## The Reimbursement Report import (issue #1149)

Nayax emails the reimbursement report as a ZIP attachment. You can upload it **exactly as it
arrived** — no unzipping, no copying files onto the server. The upload is accepted in seconds and the
importing happens in the background, so a year of reports does not hold a browser open; the design is
[docs/architecture.md § Reimbursement Report ZIP upload and background
import](docs/architecture.md#reimbursement-report-zip-upload-and-background-import-issue-1149).

**There is nothing to configure.** It has no settings of its own and needs no credential of any kind:
it reads the file you uploaded and writes your own records. **Always On** is the one prerequisite, and
it is the same one the [Nayax SQS sales reader](#the-nayax-sqs-sales-reader-issue-1103) has: without
it the platform may idle the process out, and an idled process imports nothing — a queued upload would
then wait until somebody's next request woke the application.

It is open to exactly the members who may run an import (Manager and Owner — see [Roles and
capabilities](#roles-and-capabilities)).

### Where the page is, and what is on it

**Admin → Reimbursement Report** (`/admin/imports/reimbursement-report`, issue #1152). It is in the
sidebar's **Admin** group directly after **Imports** (the Imports page itself no longer links to it);
the breadcrumb reads Admin › Imports › Reimbursement
Report. The entry needs the same access as Imports (`Imports.Run`), is left out of the menu while the
Nayax connection is not usable for the same reason Imports is, and is covered by the **same**
Super Admin menu switch as Imports — switching `admin.imports` off hides both ways in (see
[Super Admin menu visibility](#super-admin-menu-visibility)). Its address still opens if you go to it
directly, and every endpoint behind it checks the same access itself.

The page has two things on it:

- **Upload the reimbursement report.** Choose the ZIP and press **Upload**. Upload it **exactly as
  Nayax emails it** — do not unzip it, rename it or take files out of it. An accepted upload says so
  and is queued; a refused one shows the server's own sentence saying why, beside the file you chose,
  and stores nothing at all.
- **Recent uploads.** Each upload, newest first, with when it was uploaded in your business's own time
  (Sydney for an Australian business), the file name, its state, and how many files it imported,
  skipped and failed. An upload with failures offers **Show the files that failed**, which names each
  failed file and the short reason recorded for it. While an upload is `Queued` or `Processing` the
  list refreshes itself; once nothing is running it stops, and leaving the page and coming back shows
  the current state. Nothing financial is on the page: no figure, no payment detail and no XML.

Uploading is the only way a reimbursement report enters the app (issue #1237). The older **Import XML
files** button, which imported reimbursement XML files somebody had put on the server, is gone; if a
report has not been imported yet, upload it here.

Uploading is unavailable during a read-only support session, which the page says; the recent uploads
are still shown, because reading them changes nothing.

### What you upload, and what is refused

`POST api/imports/reimbursement-report` takes one file as `multipart/form-data`. It answers **`202`
with the job id** when the archive is accepted, and **`400` with a sentence saying why** when it is
not. A refused upload stores **nothing at all** — not the file, not a job, not one reimbursement row —
because a half-accepted settlement archive would leave you unable to say which half of your money
landed.

What is read, inside the ZIP:

- the archives **inside** it are opened, one level deep — which is the shape Nayax sends,
  `Reports_DD-MM-YY.zip` holding `MM-YYYY/Reimbursments.zip`;
- folders inside either are descended into;
- every `.xml` file in either is imported;
- the PDF and the XLSX beside each report, and anything else, are **ignored and counted**;
- an archive inside an inner archive is **ignored**, not opened;
- an archive whose XML files sit directly in it works too, if you unzipped a level by hand.

The limits, all checked by the server before the upload is accepted:

| Limit | Value |
|---|---|
| Whole upload | 10 MB (the real file is about 1.3 MB) |
| Archives inside the archive | 20 |
| Entries in total | 2,000 |
| Any one file, expanded | 5 MB |
| Everything expanded | 100 MB |
| How far one file may expand | 200× its compressed size |

Breaking any one of them rejects the whole upload. So does a file that is not a readable ZIP, and an
archive with no reimbursement XML in it at all — there would be nothing to import.

### Following a job

`GET api/imports/reimbursement-report/jobs` lists your business's **latest 20** uploads, newest
first, and `GET api/imports/reimbursement-report/jobs/{jobId}` adds what each XML inside one turned
into. A job of another business is a `404`. Each job reports:

| State | On the page | What it means |
|---|---|---|
| `Queued` | Queued | Accepted and waiting. Nothing imported yet. |
| `Processing` | Processing | Being worked through now. |
| `Completed` | Completed | Every file in it was imported, or was already imported. |
| `CompletedWithFailures` | Completed with failures | It finished, and at least one file in it could not be imported. The rest were. |
| `Failed` | Failed | The job itself stopped. Whatever it had already imported stays imported. |

and, per file, `Imported`, `Skipped` (your business had already imported a file with those exact
bytes) or `Failed` with a short, safe reason. The counts are always counted from those per-file
records, so what a job says is what actually landed. **No log line and no status field carries XML
content, a figure or a payment detail** — a file name may appear, so you can find the file a job is
talking about.

### Recovering a file that did not import

- **One file failed (`CompletedWithFailures`).** The others imported. Look at that file's reason, fix
  or re-export it, and upload the archive again: the files already imported come out `Skipped`, so a
  re-upload imports exactly what is missing and never anything twice. Duplicate detection is the
  file's own bytes, per business.
- **The job failed (`Failed`).** Either the database could not be written five times over — the job
  says "Stopped after repeated database errors. Upload the ZIP again." — or its stored copy of the
  archive could no longer be read. Everything it had imported keeps its record; upload the same ZIP
  again and it imports the remainder.
- **The application restarted mid-job.** Nothing to do: the job is picked up again and continues from
  the first file with no recorded outcome. A file it had imported still reports `Imported`, and
  nothing is imported twice — each file's rows and the record of them are written together or not at
  all.
- **A job seems stuck in `Queued`.** It is waiting for the worker. Check that **Always On** is on;
  until a request wakes an idled process, nothing is imported. A job whose attempt failed is also
  deliberately held back for 1, then 5, then 15 minutes and then an hour before the next attempt —
  and a job waiting like that never holds up anybody else's.

Re-uploading the same ZIP is always safe. It creates a new job, and every file in it that you already
have comes out `Skipped`.

## Platform diagnostics API

The tenant boundary fails closed, which is what makes a problem *in* it hard to see: a row assigned to the wrong business, or a child row whose parent belongs to another business, is invisible to the only person who would notice. The platform diagnostics API is one narrowly bounded, read-only, audited path for that investigation and nothing else. See [docs/architecture.md](docs/architecture.md#platform-diagnostics-issue-336) for the complete design.

```text
GET  /api/admin/diagnostics/access   capability signal only; exposes no business data
POST /api/admin/diagnostics/query    { "sql": "..." } -> a bounded, truncation-flagged result
```

- **Who.** Only the Entra `(tid, oid)` pair in `PlatformAdmin__DirectoryTenantId` / `PlatformAdmin__ObjectId`, checked on every request by the named `PlatformDiagnostics` authorization policy. Not a business role, not a `BusinessMembership` row, not an email address, and nothing a request supplies. **With the pair unset — the shipped state — nobody is a platform administrator and both endpoints refuse every caller, including business members.**
- **Where.** The Angular app offers it through the sidebar's top-level **Super Admin** group at `/super-admin/diagnostics` (`/admin/diagnostics` redirects there), shown only while `GET /api/admin/diagnostics/access` confirms the signed-in actor. Entering either URL directly works identically, because the policy above decides access on every request, not the link or the frontend guard in front of the route.
- **Nothing else changes.** The membership requirement is bypassed for the platform-admin endpoints only — these two, and the business ones below — and only after that policy succeeds. The platform administrator still receives `403` from `/api/products` and every other business route, and ordinary members' access is untouched.
- **Read-only and bounded.** One statement, 5 seconds, 500 rows, 1 MiB of serialized response, 16 KiB of submitted SQL. A truncated result says so; it is never presented as complete. No caller can raise a limit.
- **The permitted surface is an allowlist of table *and column* pairs** — identity and foreign-key columns on `Businesses`, `Categories`, `Suppliers`, `Products`, `Receipts`, `ReceiptItems` and `StockAdjustments` — enforced inside SQLite by a read-only connection, `PRAGMA query_only`, a zero attached-database limit and an authorizer callback, so a join, alias, subquery or expression cannot reach outside it. No name, note, amount, quantity or free-text column is on it; `BusinessMemberships` and the `Nayax*`/`Imported*` tables are not on it at all. A new table or column is denied automatically until a reviewed change adds it — including a column named `rowid`, `oid` or `_rowid_`, which SQLite resolves to a declared column of that name when one exists.
- **Audit.** Every query — including a refused one, and one that fails unexpectedly — emits one structured `ILogger` event with the actor `(tid, oid)`, the timestamp, the correlation id, a SHA-256 fingerprint of the normalized query *shape*, the duration, the row count and the outcome. It never contains the statement, a result row or a credential, and there is deliberately no audit table. **The log destination and retention period are platform configuration — Application Insights when `APPLICATIONINSIGHTS_CONNECTION_STRING` is set, the App Service log stream otherwise — set on that resource and not in this repository. A human must verify the destination and its retention period before relying on this audit trail.**
- **It cannot repair anything, by design.** Any future data repair must be a separately reviewed, named maintenance operation with a preview/dry-run step and explicit verification, like `bootstrap-business`, `migrate-documents` and [Costing repair](#costing-repair-admin-page). A repair must never be reachable by submitting SQL.

## Super Admin businesses API

The Super Admin's other responsibility is the one the diagnostics API above deliberately cannot do: **deciding business applications, and switching a business off and on again.** [Self-service onboarding](#starting-a-business-self-service-onboarding) creates a `Pending` business and leaves it waiting, and this is what approves or refuses it — the first platform-admin path that writes anything (issue #544) — plus the lifecycle of a business that has already traded (issue #545). See [docs/architecture.md](docs/architecture.md#super-admin-businesses-api-issue-544) for the complete design.

```text
GET  /api/super-admin/businesses                        every business, pending applications first
GET  /api/super-admin/businesses/pending-count          { "pendingCount": 1 }
POST /api/super-admin/businesses/{businessId}/approve   Pending -> Active, + the enabled supplier
                                                        presets copied into the business, + the beta
                                                        Pro grant while that setting is on
POST /api/super-admin/businesses/{businessId}/reject    { "reason": "..." } (optional) -> Rejected
POST /api/super-admin/businesses/{businessId}/deactivate   Active -> Deactivated, + invites cancelled
POST /api/super-admin/businesses/{businessId}/reactivate    Deactivated -> Active, needs an active Owner
GET  /api/super-admin/businesses/{businessId}/members       while Deactivated only
POST /api/super-admin/businesses/{businessId}/members/{membershipId}/release   while Deactivated only
GET  /api/super-admin/businesses/{businessId}/plan-grant      the manual grant, and its revision
PUT  /api/super-admin/businesses/{businessId}/plan-grant      { plan, endsOnUtc?, reason, revision }
POST /api/super-admin/businesses/{businessId}/plan-grant/end  { reason, revision }
GET  /api/super-admin/businesses/{businessId}/nayax-sqs-sender  the recorded sender, or 404
PUT  /api/super-admin/businesses/{businessId}/nayax-sqs-sender  { awsSenderId, isEnabled, expectedRevision }
GET  /api/super-admin/businesses/{businessId}/purchase-scan-usage  scans used this month (read-only)
```

- **Who.** The same Entra `(tid, oid)` pair and the same `PlatformDiagnostics` policy as the diagnostics API, checked on every request, plus the ordinary authentication and `access_as_user` scope requirements. **With the pair unset — the shipped state — nobody reaches it at all.** An Owner holds the strongest business role there is and is refused here like anybody else: a business role is not platform authority.
- **What the Super Admin does with it.** See every business — name, status, created/applied/decided dates, contact email, ABN, the state or territory it recorded, how many of its members are active, whether Nayax credentials are stored and how usable they were at that business's last connection test — approve an application so the business starts trading, or refuse it with an optional reason the applicant reads back on their own account-state screen. Refusing also releases the applicant's membership, which is what frees them to apply again.
- **Switching a business off, and on again.** **Deactivate** takes a trading business to `Deactivated` in one transaction, cancels every invite link of it that is still live, so no outstanding link survives, and ends every active [support session](#super-admin-support-sessions) for it; the response says how many invites were cancelled. **Nothing is deleted and no membership is changed** — the business simply stops resolving, so its members get the ordinary `403` on their next request. **Reactivate** brings it back, but only while it still has an active Owner membership: without one the business would trade with nobody able to administer it, so that is a `409` and nothing changes. A reactivation restores only the business — a released or revoked membership stays inactive, and a cancelled invite stays cancelled.
- **Freeing somebody from a business that is off.** A person belongs to one business at a time, so a membership in a deactivated business would otherwise stop them joining anywhere else — and that business has no reachable Owner to release them. While a business is `Deactivated` (and only then) the Super Admin can **list its members** — membership id, display name, role and whether it is active, and nothing else — and **release** one, which marks that membership inactive and frees the person to accept an invite or apply for a business of their own. The usual "a business must keep an active Owner" rule deliberately does not apply here; the reactivation refusal above is what it is replaced by. Both endpoints answer `409` for a business in any other status: a trading business's members are its own Owner's to manage.
- **Recording which AWS user sends a business's Nayax sales (issue #1101).** The last two routes above are the Super Admin's **Nayax SQS sender identity**. Nayax can deliver every transaction to one shared Amazon SQS queue, and a business's messages are told apart by the AWS IAM user that sent them — so before that queue can be read safely the application needs a trusted mapping from an IAM user id (what SQS reports as `SenderId`, for example `AIDAEXAMPLEUSERID123`) to exactly one business. **Only a Super Admin may set it**: a business that could choose its own sender id could claim another business's sales, so this record is on no business-facing screen at all, to read or to write. One business holds at most one sender, and **one sender id belongs to at most one business in the whole application** — enforced by the database, so a duplicate is `409` with a message that names no other business. The id must be 16 to 128 letters and digits; `isEnabled` can only be on while an id is recorded; only an `Active` business may be changed. Every write carries the row's current `expectedRevision`, which the `GET` reports and which is `null` for the first one; anything else is `409` with "reload it and try again", so two Super Admin tabs cannot overwrite each other. **Remove deletes nothing**: it clears the id, turns the mapping off and records the change, so the history survives and the id becomes free for another business — and every create, change, switch and removal appends an audit row in the same transaction. The sender id is an **identifier, not a secret**: an AWS access key or secret is never entered, stored or logged anywhere in this application. Nothing reads the queue yet (issue #1103). See [docs/architecture.md § Nayax SQS sender identity](docs/architecture.md#nayax-sqs-sender-identity-issue-1101).
- **Seeing how many receipt scans a business has used this month (issue #1164).** The last route above reports that business's count for **its own** calendar month, how many are left and the cap — nothing else, and nothing about any receipt. It exists so the platform owner can see whether a business is near the [100-scan monthly cap](#100-scans-a-month-issue-1164) and can recognise a support request about "it says I have used all my scans" for what it is. **It is read-only, and there is no route that is not**: a counter cannot be reset and extra scans cannot be granted, by anybody, which is the "buying extra scans is out of scope" decision made structurally rather than by policy. The month is resolved in the time zone stored on that business, so the figure is the month the business is actually in rather than the month the administrator is in. A business that has never scanned reads `0` rather than `404`; an unknown business id is `404`. See [docs/architecture.md § The monthly scan cap](docs/architecture.md#the-monthly-scan-cap-issue-1164).
- **Approving also puts the business on Pro during the public beta (issue #1258).** While `Subscriptions__BetaProGrantOnApproval` is on, the approve route above writes one open-ended **Pro** grant for the business it approves, with the source `Beta` and a fixed reason, in the **same transaction** as the status change and the supplier copies: if either write fails, neither is committed. It is the one case in which this surface writes a business's plan at all, and nothing else about a plan is reachable from it — no plan or end date a request chooses, no other business, no billing record, and no grant on a rejection, a deactivation or a reactivation. A business that already holds a manual grant is left exactly as it is. The grant then belongs to the `plan-grant` routes below: that is where it is read, with its source, and where a Super Admin ends it. See [Pro is free during the public beta](#pro-is-free-during-the-public-beta-issue-1258).
- **Giving a business a plan without billing it (issue #982).** The three `plan-grant` routes above are the Super Admin's **manual plan grant**: grandfathering, a trial, a pilot site, a complimentary plan — or the beta grant an approval wrote, which these routes administer in exactly the same way and report with its `source`. A grant sets the plan (`Starter` or `Pro` — `Free` is not a grant, because a business with no grant is already on Free), an optional last day in UTC, and a **required reason**, and that is all it can set: there is no payment, price, billing status or subscription field here, the business's paid subscription is neither read to validate a grant nor changed, and the effective plan stays "the higher of the active grant and the active paid plan". Every write carries the grant's current `revision`, which the `GET` reports; a stale one is `409` with "reload it and decide again", so two Super Admin tabs cannot overwrite each other. **End** stops the grant at that moment and deletes nothing — the row keeps its plan, its start and the reason it was granted for — and the business falls back to its paid plan, or Free, on its members' next read of `GET /api/me/access`. Who may use it is the same answer as every route above: the configured Entra pair alone. An Owner, Manager or Operator is refused, a role preview cannot change a grant, and a member who presents a support-session id is still an ordinary member. See [docs/architecture.md § Super Admin sets a business's plan](docs/architecture.md#super-admin-sets-a-businesss-plan-issue-982).
- **It can change a business's status and one membership's activation, give a business being approved its own copies of the enabled supplier presets and — while the beta setting is on — its beta Pro grant, decide that business's manual plan grant, and nothing else.** The whole surface is one narrow store: a fixed set of business columns, a membership count, the Nayax yes/no and the connection status stored beside it, one named business's memberships, and the status and activation writes — plus, on an approval alone, the supplier copies described under [New businesses start with the enabled presets](#new-businesses-start-with-the-enabled-presets), written through a separate one-purpose path that can only create that one business's suppliers. No sale, stock, cost, purchase, product, machine, site, document, report or credential value is readable or writable through it, the list takes no filter, sort or search, and no response ever carries a member's email address or Entra id. The plan grant is its **own** narrow store beside that one, over the business's grant row and the append-only record of each decision about it — and nothing else. The Nayax SQS sender identity (issue #1101) is a third such store, over that business's sender row and the append-only record of each decision about it, with no way to look a sender id *up* across businesses — that lookup is the queue reader's and arrives with it. The receipt-scan count (issue #1164) is a fourth, and the narrowest: one method that returns one business's count for one month, and **no write at all**.
- **Only a pending application may be decided.** An already-trading, already-refused or deactivated business is `409`; an unknown id is `404`. Approving also requires that the applicant's membership in the application is still active and that they hold no active membership in any other business — a person belongs to one business at a time — so an approval after they joined somewhere else is `409` and changes nothing. Two decisions arriving at once resolve to one recorded decision and one `409`: the business is re-read inside the write transaction that decides it.
- **Audit.** Every committed decision emits one structured `ILogger` event with the actor `(tid, oid)`, the business id, the old → new status, whether a reason was recorded, the instant and the correlation id; every committed deactivation, reactivation and member release emits one of its own, with the action, the membership id where one applies and how many invites were cancelled. Neither ever contains a name of any kind — not the business's, not the applicant's or released member's — nor a contact address, an Entra identity or the reason's text, and neither has an audit table. A **plan grant is the one platform action that does** (issue #982): each committed grant, change or end writes an append-only row — the actor, the business, the transition, the end instant, the revision, the recorded reason and the instant — in the **same transaction as the grant**, so a granted plan and the record of who gave it commit together or not at all, and nothing can later rewrite that row. The beta grant an approval writes (issue #1258) is recorded in that same trail, with the approving administrator as the actor. The log event emitted beside it carries no reason text and no name at all. A refused action, and one that changed nothing, are audited as nothing. **The log destination and retention period are platform configuration, exactly as for the diagnostics audit above, and a human must verify them before relying on these trails.**
- **The page.** The Angular app offers the Businesses page (issue #547) at `/super-admin/businesses`, shown as **Businesses** in the sidebar's **Super Admin** group (next to **Platform Diagnostics**) only while `GET /api/admin/diagnostics/access` confirms the signed-in actor, exactly like that link; entering the URL directly works identically, because the policy above decides access on every request. The table shows nine of the directory's twelve fields - name, status, applied date, contact email, the recorded state or territory (issue #933, an em dash for a business that has none), ABN, how many members are active, whether Nayax is configured, and the stored Nayax connection status as a coloured dot beside the name (issue #983, see [Each business's Nayax connection status](#each-businesss-nayax-connection-status) below) - never the created/decided instants or the business id itself, which the page keeps only to name the subject of an action - filterable by status with pending applications first, the order the API already returns them in. **Approve** and **Reject** (with an optional reason) are offered for a pending application; **Deactivate** for a trading one; **Reactivate** and **Members** - which lists a deactivated business's memberships and **Release**s one - for a deactivated one; each action is behind a confirmation and shows the API's own result or refusal sentence verbatim, including reactivate's "no active Owner" one. The sidebar's pending-count badge, on both the group and the Businesses link, re-reads `GET .../pending-count` after every action on the page, so it is never more than one action's delay out of date. An action refused with `409` or `404` - the business was decided, changed or removed elsewhere, for example in another tab - also reloads the table and re-reads the badge, alongside the refusal, so the stale row does not keep offering the action that was just refused. **Plan** (issue #982), offered for an `Active` business, opens its own dialog, which reads that business's manual grant through the route above, offers the plan, the optional last day and the required reason, and shows the API's own refusal verbatim - including the stale-revision one; the table itself shows no plan, because the grant is read per business rather than listed. **Nayax SQS sender** (issue #1101), offered for an `Active` business, opens its own card, which reads that business's recorded sender through the route above and shows the sender ID (or "None"), On/Off and the last message received in Sydney time (or "Never") - and, since issue #1106, that business's last successful reconciliation plus the queue reader's own last successful poll, consecutive failures and dead-letter queue depth, so a recorded sender that is delivering nothing can be explained from the same card (an unread depth reads "Unknown", never `0`) - with **Set**/**Change**, **Turn off** and **Remove** — each sending the revision the card was loaded with, Remove behind a confirmation that says plainly the ID becomes free for another business - the confirmation every path that would remove the ID reaches, including submitting a cleared field over a recorded sender - and a `409` reloading the card and saying it changed elsewhere. The card also says how to find the ID: in AWS CloudShell, `aws iam get-user --user-name <user> --query User.UserId`. The table itself shows no sender, for the reason it shows no plan. **Receipt scans** (issue #1164), offered for an `Active` business, opens its own card too, which reads that business's count for its own current month through the route above and shows the month, "N of 100" used and how many are left - with a note that the month is the business's own and not the administrator's, and, once the allowance is gone, what scanning now answers that business. It has **one** button, **Close**: there is no action on it at all, because a counter cannot be reset and extra scans cannot be granted. The table itself shows no count, for the reason it shows no plan and no sender. **View as this business**, offered for an `Active` business, is the one action that leaves this page rather than reloading it — see [Super Admin support sessions](#super-admin-support-sessions) for what it starts. Hiding write controls and support-view messages once inside the session is issue #554's separate follow-up.

### Each business's Nayax connection status

The Businesses list used to say only **yes or no** about a business's Nayax credentials, which could not
tell a verified connection from a token that was saved and never tried, or from one whose last test
failed. Since issue #983 the list reports the status each business already **stores**, and the page shows
it as a coloured dot next to the business's name:

| Dot | Status | What it says, in words |
| --- | --- | --- |
| 🟢 Green | `Ready` | Nayax verified at last test |
| 🟠 Orange | `PendingPermissions` | Nayax token saved, not tested yet |
| 🟠 Orange | `NeedsAttention` | Nayax last test failed |
| 🔴 Red | `NotConfigured` | Nayax not set up |

- **The words are always there, not only the colour.** Each sentence above is the dot's tooltip *and* a
  screen-reader label in the same cell, so the two orange states never look like one thing and nobody has
  to tell three hues apart to read the table. A status name the app does not recognise shows a neutral dot
  and "Nayax status unknown" rather than being presented as one of the four.
- **It is the stored result of that business's own last test, never a live check.** Loading the list makes
  no Nayax call, resolves no credentials and decrypts no token, so the page is as fast and as safe as it
  was, and a business whose connection is temporarily unreachable does not change colour because somebody
  opened this page. A business with no connection stored at all reads **Nayax not set up**, which is
  exactly what having nothing stored means.
- **It is the status and nothing else.** No operator ID, no part of a token, no encryption key, no Nayax
  error text, and not even when the test ran. The Super Admin can see which businesses are connected; they
  cannot read or diagnose anybody's credentials from here.
- **Testing a connection is still the business's own job.** This surface has no Test or Re-test action, and
  nothing here changes a status: an Owner tests and re-tests their own connection on their own
  [Connecting Nayax](#connecting-nayax-admin-page) page, exactly as before. Business Owners, Managers and
  Operators see nothing new — the whole Super Admin surface still refuses them.

## Super Admin supplier presets

The Super Admin also keeps **one platform-wide list of suggested suppliers**, which is two things at once: the list **a business approved from now on starts with its own copy of** instead of an empty supplier list (issue #849, child C of #835), and the **supplier master a price check reads** (issue #931, the first task of #817). Keeping the list is issue #848, child B. The shipped list is nine records: Coles, Woolworths, ALDI, Big W, Kmart, Costco and three JB Metro sites. See [New businesses start with the enabled presets](#new-businesses-start-with-the-enabled-presets) below for exactly who gets them, and [docs/architecture.md § Tenant ownership](docs/architecture.md#tenant-ownership-issue-64) for why this is one of the few tables in the schema that belong to no business.

```text
GET  /api/super-admin/supplier-presets          every preset, enabled and disabled, ordered by name
POST /api/super-admin/supplier-presets          { "name", "url", "servesNationwide", "servedStates",
                                                  "pricesIncludeGst", "priceConnector",
                                                  "priceConnectorKey",
                                                  "searchPrices"?: true|false } -> 201
PUT  /api/super-admin/supplier-presets/{id}     the same, plus "isEnabled": true|false and
                                                "searchPrices": true|false (both required)
```

- **It never writes to a business.** This list is a source to copy *from*. Nothing on this surface reads or writes any business's own suppliers: a preset is never a supplier in a business's own list, editing or disabling one changes nothing a business already has, and a business's supplier of the same name is an entirely separate row that business owns outright. A preset added or re-enabled today is **not pushed** into any existing business (issue #935): it is *offered* to the ones it serves, under **Available to add** on their own Suppliers page, and becomes a supplier only when somebody there adds it — see [Suppliers from the platform list](#suppliers-from-the-platform-list).
- **Who.** The same Entra `(tid, oid)` pair and the same `PlatformDiagnostics` policy as the three surfaces above, checked on every request, plus authentication and the `access_as_user` scope. **With the pair unset — the shipped state — nobody can reach it at all.** A business Owner, Admin or member is refused with `403` like anybody else, and an anonymous request is `401`. A [role preview](#previewing-the-app-as-a-role-issues-720-and-721) is refused on both writes as read-only, exactly as on the Businesses surface, while a previewed **read** is unaffected: this controller declares no capability for a preview to narrow. The `X-Support-Session` header is **not acted on here at all** — as on every endpoint of this class — so an ordinary member who sets it is still an ordinary member refused `403`, and an administrator who happens to hold a live [support session](#super-admin-support-sessions) reaches this surface as themselves, writes included, exactly as they still reach the Businesses surface.
- **What a preset is.** A name (required, trimmed, at most 200 characters), an optional website, whether it is still suggested, whether its prices are searched for, the three supplier-master facts below, and the instants it was created and last changed. The website must be a complete `http://` or `https://` address of at most 2048 characters; a blank one is stored as "no website" rather than as an empty string, and nothing fetches, resolves or checks the address. That is not a rule of this feature's own: it is [the one a business supplier's own website uses](#a-suppliers-website) (issue #847), reused here so a preset and a supplier cannot disagree about what a valid address is — which matters because the copy below turns the one into the other.
- **What it serves, what its prices mean, and who collects them (issue #931).** Each record says **which states it serves** — Australia nationwide, *or* one or more of NSW, VIC, QLD, SA, WA, TAS, ACT and NT, never both and never neither — whether **its published prices include GST** (yes for the supermarkets, Kmart and BIG W; no for JB Metro, whose prices are ex-GST), and **how those prices are collected**: nothing at all, Varnmill with a key naming the retailer (`coles`, `woolworths`, `aldi`), Kmart, BIG W, or JB Metro. The key is required for Varnmill and refused for every other route and for no route, and an invalid combination is `400` with a sentence saying which rule it broke. Whether prices include GST is a **recorded fact and never inferred** from a name, a connector or an amount, and it is required on every write so an omitted value cannot silently record a price list as ex-GST. A JB Metro record's **website is the site its connector reads**, which is why a new JB Metro site is a new record and not new code. No price is collected, stored or compared by this feature: it records what a later price check needs to know. Each record also carries **a description of how often it is checked** (issue #925): 30 hours for a supplier checked daily, and 102 for Big W, which is checked on Thursday and Sunday — each one the longest expected gap between two checks plus a six-hour margin. Since issue #1108 that figure is derived from the record's own search schedule, and since issue #1200 it decides nothing: whether one of that supplier's prices is still compared follows the schedule directly — current until the next scheduled search has had its chance, which is the end of that search's own day plus six hours. Both are stored on the record rather than decided in code, so a supplier whose schedule changes is an edit to data; it is **not on this page or in this API yet**, and the shipped records were given their two values by the migration that added the column.
- **Names are unique, ignoring case.** "Coles" and "COLES" are the same suggestion, so the second one is refused with `409` and "A supplier preset with this name already exists." The rule is a unique database index over a stored normalised name, not a check made before the insert, so two requests arriving at once leave one preset and one refusal — never two rows and never a server error.
- **Suggesting a supplier and searching its prices are two switches (issue #1077, the owner's decision of 3 November 2026).** **Suggested** decides whether a record is copied into a newly approved business and offered under "Available to add". **Search prices** decides whether the scheduled price collector searches that supplier at all, and it is the only thing the collector reads: a supplier is searched when that switch is on **and** it has a collection route, so a record you have stopped suggesting is still priced while the switch is on, and pausing the paid Kmart and BIG W searches no longer hides either supplier from businesses. The page shows both as their own column with their own button, and a record nothing collects reads **No price route** rather than Off, because the switch would decide nothing for it. Switching searching off stops *new* readings and takes that supplier out of the price comparison: its collected prices stay and are still listed, and work a run already holds can still be submitted, but since issue #1200 each of its offers reads "Price search stopped for this supplier, so this price is not compared" and is never the cheapest — nothing will refresh a price nobody is searching for. Switching it back on compares that supplier again at once. Every existing record was given its enabled state as its searching state when the column was added, so the collector's behaviour did not change on deployment. See [Pausing one supplier's searches](docs/price-collector-testing.md#pausing-one-suppliers-searches).
- **There is no delete.** A preset that should stop being suggested is **disabled**, which is reversible and leaves whatever a business already copied from it untouched. Disabled presets stay in the list, because one nobody can see is one nobody can re-enable.
- **The shipped records are inserted once, by migrations.** The original four came with the migration that created the table; ALDI, Kmart and the three JB Metro records came with the one that added the supplier-master columns, which also set those columns on the four that already existed, matching them **by name**. Neither is seeded at startup and neither is declared as EF `HasData`, both of which re-apply themselves: production applies migrations on startup, so either would quietly undo an edit, or switch a deliberately disabled preset back on, at the next deployment. Rename one, give it a website, change what it serves, disable it or delete it directly in the database, and it stays that way — and a record that was **renamed before** the supplier-master migration ran is left entirely alone by it, which shows on the page as a market that is **not set** until somebody fills it in. A record you had **already created yourself** under one of those five names is left alone in the same way: the migration inserts a record only when that name is free, so your record keeps its name, website, enabled state and instants, its new fields start **not set**, and the upgrade cannot fail on the duplicate name. Reversing that migration removes only the records it created itself, never one that was already there.
- **Audit.** Every committed create and edit emits one structured `ILogger` event with the actor `(tid, oid)`, the preset's key, which change it was, whether the preset is suggested afterwards, what it serves, whether its prices include GST, its connector and that connector's key, the instant and the correlation id. It deliberately carries **neither the name nor the website** — the same restraint the two audits above show about a business's name and contact address — and there is no audit table. A refused create or edit is audited as nothing. **The log destination and retention period are platform configuration, exactly as for the audit trails above, and a human must verify them before relying on this trail.**
- **The page.** The Angular app offers Supplier presets at `/super-admin/supplier-presets`, shown as **Supplier Presets** in the sidebar's **Super Admin** group only while `GET /api/admin/diagnostics/access` confirms the signed-in actor, exactly like the two links beside it; entering the URL directly works identically, because the policy above decides access on every request. The table lists every preset — name, website as a link that opens in a new tab, what it serves, whether its prices include GST, which connector collects them, whether it is suggested, whether its prices are searched for, and when it last changed — with **Add preset**, **Edit** on each row, **Disable**/**Enable** behind a confirmation that says plainly that businesses which already have the supplier keep it, and **Stop searching**/**Start searching** behind its own confirmation that says plainly that nothing already collected is removed and that businesses are still offered the supplier. A record nothing collects shows **No price route** there and offers no searching button. The form offers one switch for nationwide and the eight state checkboxes while it is off, the "prices include GST" switch, the "search prices for this supplier" switch (on both Add and Edit, unlike the suggested one), and the connector with its key shown only for the route that needs one; it checks every rule with the API's own sentences before sending anything, and shows any refusal the API returns — the duplicate-name `409` included — verbatim.

### New businesses start with the enabled presets

When a Super Admin **approves** a business application, that business is created with **one supplier
of its own per enabled preset that serves the state it trades in**, name and website copied, so it
starts trading with a usable supplier list instead of an empty one (issues #849 and #935). It happens
as part of the approval: either the business becomes active with its copies, or the approval fails and
it is still waiting for a decision — never one without the other.

- **Only the records that serve its state** (issue #935). A record marked *Australia nationwide* goes
  to every business; a record that serves particular states and territories goes only to a business
  trading in one of them — so a Canberra business gets JB Metro South Coast & ACT and a Perth one does
  not. A business with **no state recorded** — every business that existed before that field did —
  gets the nationwide records only: its state is never guessed from its time zone, its address or its
  ABN. A record whose market nobody has set yet goes to nobody. What happens **after** the approval —
  when the business changes state, and when the platform adds a supplier — is in
  [Suppliers from the platform list](#suppliers-from-the-platform-list).
- **Who gets them.** Only a business whose `Pending` application is approved, and only the first time
  it is approved. A business that **already exists** gets nothing and is never backfilled: it already
  has the suppliers it uses, and adding the whole suggested list to it would be a change to its own
  data. An application still waiting when this shipped gets its copies when it is approved, because
  it is a new business.
- **Only the name and the website are copied.** What a preset says about the states it serves, whether
  its prices include GST and how they are collected (issue #931) is platform configuration for price
  checks and is **not** copied: a business's own supplier row has no such fields, and giving it one
  would be a separate decision.
- **Who never gets them.** A rejected application, a deactivation, a reactivation, a repeated
  approval attempt, a business created by `bootstrap-business`, and the disposable end-to-end test
  fixture.
- **Disabled presets are not copied**, and a list with nothing enabled — or nothing that serves the
  business's state — approves the business normally, with no suppliers.
- **A copy is the business's own supplier from that moment on, and it stays linked to the list it
  came from** (issue #934). It is listed on the ordinary Suppliers page under the ordinary supplier
  permission, with no contact details and no GST defaults set — a supplier's GST default is always
  something a business configures deliberately, never something copied or inferred. Editing,
  renaming or disabling a preset afterwards changes nothing any business already has, and a business
  editing its copy changes neither the preset nor another business's copy. What the business may
  change about a linked copy is in [Suppliers from the platform list](#suppliers-from-the-platform-list)
  below.

## Super Admin supplier price review

The shared supplier price catalogue is collected automatically — a daily run searches, at each
supplier whose **Search prices** switch is on, for the products businesses asked to have priced — and
**nothing it finds takes part in a price
comparison until a person has confirmed it**. That person is the Super Admin, and this is the page
they do it on (issue #928, the seventh task of #817). The data is shared by every business, so one
wrong pack quantity would be one wrong "cheapest supplier" for everybody tracking the product: Claude
may propose, and a Business Owner may not confirm anything here at all.

```text
GET  /api/super-admin/price-catalogue-review                  the whole review queue
POST /api/super-admin/price-catalogue-review/listings/{id}/decision
                                                              confirm (as reviewed) or refuse one listing
POST /api/super-admin/price-catalogue-review/matches          { waitingKey, decision, … }
POST /api/super-admin/price-catalogue-review/automatic-matches/{id}/confirm
POST /api/super-admin/price-catalogue-review/automatic-matches/{id}/undo
POST /api/super-admin/price-catalogue-review/business-selections/undo
                                                              { waitingKey, masterProductId }
```

- **Who may use it.** Exactly the same answer as every Super Admin route above: the configured Entra
  `(tid, oid)` pair alone. An Owner, a Manager and an Operator are refused, a role preview cannot
  write, and a member who presents a support-session id is still an ordinary member. The request
  resolves no business at all.
- **Products awaiting a match** are listed by their **search name and unit label** with a **count of
  the businesses waiting** — never which business asked, which is not in the API at all — together
  with what the collector suggested, how sure it was, why, which run said so, and the supplier
  listings its searches have found. The Super Admin can accept the suggestion, pick another master
  product, create one (prefilled from the suggestion), refuse the suggestion, or record that nothing
  in the catalogue is this product. A match settles every business waiting under that search at once
  and moves the listings it had collected to the product — still as proposals, because a match says
  which product a search was for and never that somebody confirmed a listing.
- **Automatic matches** are listed separately and flagged **Auto-matched**, with the run, the
  confidence and the reason. **Confirm** settles them. **Undo** returns the businesses waiting under
  the search to awaiting a match, moves the *proposed* listings back to it, leaves **confirmed**
  listings exactly as they are, and records the pair so it is never matched automatically again.
- **Matches a business made itself** are listed separately too (issue #1051): the searches a business
  settled by creating a product from this catalogue's own description of it — a search name, a unit
  label and the product it was matched to, with no count of businesses at all. They are the one kind
  of settled match nobody with platform authority has checked, so **Undo** is offered for each:
  it returns every business waiting under that search and matched to that product to awaiting a
  match, and touches nothing else — no listing, no suggestion, no price, and nothing any business
  owns. There is no **Confirm** beside it, because the match is already settled: leaving it alone is
  the confirmation. (The API is live; the Super Admin page itself shows the section once issue #1052
  lands.)
- **Confirming a listing is the only thing that confirms a pack size.** The pack quantity, the barcode
  and its scope, the variant and the individual size are confirmed as reviewed — correcting any of
  them and confirming is one action, which is how a BIG W row whose pack count was read out of its
  name ("Coca Cola 375Ml Coke 36Pk 36 Pack") gets the count a comparison then divides by.
- **Confirming also accepts the price the listing was holding, but only when it stands up.** The
  reading must still be current under that supplier's own search schedule — the same rule the
  Cheapest supplier column uses, so the two agree — must describe the pack that was
  confirmed, and must be inside the band around the listing's last accepted price (no more than 50%
  below, no more than 100% above). Otherwise the listing is **confirmed with no current price** and is
  priced on the next run — the page says which of the two happened and why.
- **Correcting the pack also withdraws the price the listing was already showing.** A comparison
  divides a listing's pack price by the listing's own pack count, so a $40 30-pack confirmed as a
  36-pack would otherwise have been shown as $40 for 36 — a price no supplier ever charged. Changing
  the pack quantity, the variant, the individual size or the barcode therefore leaves the listing with
  **no current price** until the next run reads the pack that was confirmed; a confirmation that
  corrects nothing keeps the price it had. Nothing is deleted: every price ever observed stays in the
  history, and the business is shown "not checked yet" rather than a wrong number.
- **A price exception is explicit.** A price past the band is accepted only when the Super Admin ticks
  **Approve this price exception**, which is offered only when the band is what would otherwise refuse
  the reading; the accepted price then becomes the reference the next run's band is measured against.
  The exception overrides the band and nothing else — it cannot make a stale reading fresh — and it is
  **audited separately** from the listing decision, because it overrides a financial safeguard.
- **Barcode matches are shown first.** A listing whose barcode is a **confirmed** listing's barcode in
  the same scope is flagged as a barcode match and shows which listing it matches, because that is the
  one fact two suppliers can publish about the same physical pack. It still needs confirming.
- **Decisions are kept.** A refused listing is not shown again unless its identity changes, a confirmed
  one comes back only when a later run flags it, and the same shelf found every day proposes nothing
  twice. Supplier wording is shown as plain text, and the listing's own page is the only link.
- **Audit.** Every committed decision emits one structured `ILogger` event with the actor
  `(tid, oid)`, which decision it was, the listing, master product and suggestion keys, the search key,
  whether a price was accepted and the pack quantity confirmed — and a second event when a price
  exception was used. It carries **no business, no supplier name, no listing title and no price**, and
  there is no audit table. **The log destination and retention period are platform configuration, as
  for the trails above, and a human must verify them before relying on this trail.**
- **The page.** The Angular app offers it at `/super-admin/price-catalogue-review`, shown as
  **Supplier Price Review** in the sidebar's **Super Admin** group only while
  `GET /api/admin/diagnostics/access` confirms the signed-in actor, exactly like the three links beside
  it; entering the URL directly works identically, because the policy decides access on every request.
  It shows the three sections above, re-reads the queue after every decision so what is on screen is
  what is stored, and shows the API's own refusal sentence verbatim — including the `409` that says
  somebody else decided the same row first. See
  [docs/architecture.md § Super Admin review of the supplier price catalogue](docs/architecture.md#super-admin-review-of-the-supplier-price-catalogue-issue-928).
- **Confirming several listings at once (issue #1055).** Each listing in "Supplier listings awaiting
  a decision" has its own checkbox, and the section header has a **Select all** checkbox - showing
  the indeterminate state while only some listings are ticked - and a **Confirm selected (N)**
  button. Confirming is still the Super Admin confirming each listing exactly as its own card shows
  it: the button opens the same confirmation dialog a destructive action uses, and once confirmed
  the page submits one `POST .../decision` per selected listing, one at a time, with that card's
  current form values - any correction made on it included - and `approvePriceException: false`
  for every one of them. Approving a price exception is only ever done on a single listing's own
  button; it is never part of a bulk confirmation. One listing's refusal does not stop the rest: when
  the run ends the page shows one summary (how many were confirmed and how many were not), the queue
  is re-read exactly once rather than after each listing, and any listing that could not be confirmed
  stays on screen, stays selected, and shows the server's own refusal reason exactly as a single
  confirmation would. While a run is in progress every card's own buttons, every checkbox,
  Select all and **Refresh** are disabled, and the button reports its own progress: a run confirms
  each listing with what its own card shows, so nothing re-reads the queue underneath it — a
  refresh or a decision made elsewhere on the page while the run is in flight is answered by the
  run's own single re-read when it ends, and no card or correction is replaced in the meantime. A
  selected listing that is no longer on screen when the run reaches it is reported as not confirmed,
  with that reason, rather than confirmed with values nobody reviewed. There is no bulk **Refuse**, no
  bulk action on the other two sections, and no new endpoint: this is a frontend loop over the
  existing per-listing decision endpoint above.

## Super Admin master products

The review above is a **queue**: products awaiting a match, automatic matches to check, listings
awaiting a decision. This page is the catalogue **itself** — every master product in the shared
supplier price catalogue, searchable, with the supplier listings that hang from each one (issue #1023,
the eighth task of #817) — and, since issue #1024, where that catalogue is **managed**: a master
product can be added before any business asks for it, and a wrong brand, name or size corrected. It
exists because a product nothing was waiting on could not be found, searched for or inspected at all.

**Deleting a master product is not here.** That is a separate task, and the API has no such route.
This page and the Supplier Price Review are the only two places a master product is created or
corrected; no automatic match and no business ever creates one.

```text
GET    /api/super-admin/master-products?search=&page=&pageSize=   one bounded page of the catalogue
GET    /api/super-admin/master-products/{id}                      one product and its supplier listings
POST   /api/super-admin/master-products                           add one   (brand, name, sizeValue, sizeUnit)
PUT    /api/super-admin/master-products/{id}                      correct one (the same, plus lastChangedAtUtc)
```

- **Who may use it.** Exactly the same answer as every Super Admin route above: the configured Entra
  `(tid, oid)` pair alone. An Owner, a Manager and an Operator are refused, and a member who presents
  a support-session id is still an ordinary member. The request resolves no business at all.
- **Nothing about any business is in any request or response** — no business id, no business name, no
  business's product id, and **no count of who is tracking a product**. That count is the review's, and
  it is deliberately not here: this page is master-catalogue management only.
- **Searching and paging happen on the server.** `search` matches the brand or the name, ignoring case
  and treating a typed `%` literally; `page` and `pageSize` are bounded (50 by default, 200 at most)
  and the response reports the page and size it actually served, with the total number of products the
  search matched.
- **Each product carries its supplier-listing counts** by what the catalogue thinks of each listing —
  proposed, confirmed, needs review and refused, with the total. Refused listings are counted, because
  a refusal is kept rather than deleted.
- **Each listing shows what a supplier publishes**: the supplier's name, its own product id, its
  wording, the individual size, the pack quantity, the match status, when it was last checked, the
  listing's own page, and the pack price of the reading it currently points at — with that reading's
  currency, whether it includes GST, and when it was observed. A listing nobody has priced says
  **Never checked** rather than showing a zero, and an unpublished pack quantity stays **Unknown**.
  Nothing here is a per-unit price: that comparison is the Cheapest supplier column's.
- **Adding one** takes the brand, the name or variant, and the individual size with its unit from the
  closed list `ml`, `l`, `g`, `kg`, `each`. It is held to exactly the rules the Supplier Price Review's
  own create is: the values are trimmed and required, the size must be above zero at no more than three
  decimal places, and the same description is the same product however it is capitalised or spaced — so
  a second attempt at one is refused with **"Another master product already describes this brand, name
  and size. Match this product to that one instead of creating a second."** rather than quietly making
  a duplicate.
- **Correcting one keeps the same product.** The brand, the name and the size are corrected on the row
  every business tracking that product already points at, so every supplier listing, match and
  suggestion stays linked and nothing a business owns changes at all — not its own product name, size,
  stock, cost or purchases. A brand or name edit changes the shared catalogue's **label**, not anybody's
  product record, and correcting a master product never creates, confirms or refuses a supplier listing
  and never matches or unmatches a business's tracked product.
- **The size cannot be changed while a supplier listing of the product is confirmed.** Those listings'
  pack sizes were confirmed against the current size, and every tracking business's per-unit price would
  change without anybody confirming anything — so the page says so, and the server refuses it with that
  reason. Decide those listings in Supplier Price Review first. The brand and the name can always be
  corrected.
- **Two tabs cannot overwrite each other.** A correction carries the "last changed" instant the page
  read, and one that has been superseded is refused with **"This master product has been changed since
  this page was read. Re-read the catalogue and make the correction again."** The catalogue is re-read
  after every accepted change, so what is on screen is what is stored.
- **Every change is recorded** — who made it, which master product, and when — on the same audit trail
  the Supplier Price Review's decisions are written to. A refused change is not recorded, because
  nothing happened.
- **The page.** The Angular app offers it at `/super-admin/master-products`, shown as **Master
  Products** in the sidebar's **Super Admin** group beside Supplier Price Review and only while
  `GET /api/admin/diagnostics/access` confirms the signed-in actor; entering the URL directly works
  identically, because the policy decides access on every request. It has a **New master product**
  button and an **Edit** action on each row, shows the server's own refusal wording verbatim, and has
  no Delete control. Adding or correcting another product while a change is still being saved is
  allowed: the slower answer never closes the form you have moved on to or discards what you have
  typed into it, and a change the server accepted is still announced and the list still refreshed. See
  [docs/architecture.md § Super Admin master products](docs/architecture.md#super-admin-master-products-issues-1023-and-1024).

## Super Admin menu visibility

The Super Admin also decides which of the **reports** and the **Admin maintenance destinations** are
offered to anybody else — the readings a business may not want everybody in it to open, and the
occasional tools it needs for a while and then never again. There are fifteen, each a key in a
closed, server-owned catalogue (issue #1148, generalising issue #873's single switch, with the
Reports group added by issue #1153), in two groups.

**Reports:** `reports.bookkeeping`, `reports.daily`, `reports.transactions`,
`reports.reconciliation`, `reports.machines`, `reports.products`, `reports.site-commissions` and
`reports.gst`. **Admin:** `admin.site-commission-agreements`, `admin.imports`,
`admin.historical-cost-recovery`, `admin.avco-transition`, `admin.costing-repair`,
`admin.historical-gst-classification` and `admin.nayax-sale-timestamp-repair`.

**Integrations, Users, Roles and Business Settings are never switchable** — an Owner needs them to
connect Nayax and run their business — and nor is anything outside those two groups.

```text
GET /api/super-admin/menu-visibility                 → every key, its group, its label and its state
PUT /api/super-admin/menu-visibility/{key}           { "visible": true|false }
PUT /api/super-admin/option-visibility               { "historicalGstClassificationVisible": true|false }
```

The third is the previous endpoint, kept for the rollout; it writes the
`admin.historical-gst-classification` key like the second one does, and the Angular application no
longer calls it — the page below drives all fifteen through the second one.

- **Who.** The same Entra `(tid, oid)` pair and the same `PlatformDiagnostics` policy as the surfaces
  above, checked on every request, plus authentication and the `access_as_user` scope. **With the pair
  unset — the shipped state — nobody can read or change them.** An Owner is refused like anybody else, a
  member who presents a support-session id is still an ordinary member, and a refused request changes
  nothing. A role preview is refused, as every write is.
- **A key cannot be invented.** The catalogue is compiled, so a key it does not declare is answered
  `404` and nothing is stored; a body that leaves `visible` out is answered `400` rather than quietly
  switching a destination off. One write changes one key's own stored row and no other.
- **Everyone reads it, nobody else writes it.** `GET /api/me/access` reports
  `menuVisibility.switchedOffKeys` beside the capability set, which is how the menu and the Admin page
  know what to offer, and keeps reporting the derived `historicalGstClassificationVisible` for now.
  That is the one thing a member reads from a platform-wide setting, and it is only the keys that are
  switched off: it names no business and nobody's data.
- **It is visibility, not permission.** Every one of those destinations' endpoints keeps its existing
  checks in both states — `POST /api/admin/historical-gst-classification/preview` and `.../apply` still
  require `Data.Repair`, and every `GET /api/reports/...` still requires `Reports.View` with the same
  plan and Nayax rules — and the capability set a member is reported is identical whatever the switches
  say. Switching a destination off hides the entry and the card; switching it on restores them only to
  members whose role already allowed them. A switched-off report's own address still opens, `/reports`
  still goes to Bookkeeping, and a link into a report from somewhere else — the Dashboard's link to
  Bookkeeping, for instance — is unchanged.
- **The default is On**, and it is the absence of a stored row, so every existing installation keeps
  exactly the visibility it has today until a Super Admin switches something. A row of
  `PlatformMenuVisibility` is created the first time its destination is switched, and an installation
  that had already switched Historical GST Classification off keeps it off: the upgrade carries that
  one answer over.
- **Audit.** Every committed change emits one structured `ILogger` event with the actor `(tid, oid)`,
  the key, the resulting state, the instant and the correlation id — and nothing about a business or a
  member, because the setting is about neither. A refused change, and a key the catalogue does not
  declare, are not audited, because nothing happened.
- **The page.** Every switch is on **Super Admin → Menu Visibility** (`/super-admin/menu-visibility`,
  issue #1151), behind the same platform-admin check as the Super Admin pages above and never affected
  by the switches it manages. It lists every destination the catalogue declares, in menu order, under
  one section per group — **Reports** above **Admin** — with one On/Off control each whose accessible
  name says which destination it is about; a row whose switch covers two menu entries says so. Every
  destination is listed whatever the viewing business's plan, provider or capabilities are, because the
  setting is the platform's. One save changes one destination: a refused save leaves that row
  reading exactly as it is stored, says the change was not saved, and leaves every other row alone,
  while a save the server accepted re-reads the menus so they follow immediately. See
  [Hiding a maintenance tool from other users](#hiding-a-maintenance-tool-from-other-users-super-admin).

## Super Admin support sessions

When a business reports a problem nobody can reproduce from the outside, the Super Admin can open a **support session** on it: a time-limited, audited record that one platform administrator may *read* that business's data. The control endpoints below start, report and end one (issue #550); what a request made *inside* one may do is issue #551, below. See [docs/architecture.md](docs/architecture.md#support-sessions-the-store-and-the-control-endpoints-issue-550) and [its request-pipeline half](docs/architecture.md#support-sessions-in-the-request-pipeline-issue-551) for the complete design.

```text
POST /api/super-admin/support-sessions/{businessId}   { "reason": "..." } (required)
                                                      -> { sessionId, businessId, businessName, startedAtUtc, expiresAtUtc }
GET  /api/super-admin/support-sessions/active         the caller's own session, or 204 when they have none
POST /api/super-admin/support-sessions/active/end     ends it, or 204 when there is none to end
```

- **Holding a session grants nothing; presenting it does** (issue #551). A request joins the session by sending its id in the `X-Support-Session` header. Without that header the administrator still receives `403` from `/api/products` and every other business endpoint, exactly as before, and an ordinary member who sets the header is still an ordinary member.
- **What a request in a session may do: read the business, and nothing else.** It resolves that business and sees exactly its data — the same tenant filters every member's request runs under. Every method other than `GET` and `HEAD` is `403` with code `read_only_support_session`, whatever the endpoint; the database refuses every write on top of that, and so does document storage, so a read with a side effect still changes nothing. **Nayax is refused outright**: the business's own operator id and token are never resolved in a support session, so every Nayax-backed screen fails with `403` and code `unavailable_in_support_view` before anything leaves the API. **The home dashboard degrades instead of failing** (issue #552): `GET /api/dashboard/summary` still returns the business's local figures — the week's sales, the catalogue counts and the inventory valuation — with its two fleet-fed cards replaced by `{ "available": false, "reason": "SupportView" }`, and it makes no Nayax call at all. The wording a client shows for that is issue #513's work.
- **What a session may look at.** Dashboard (including its financial figures), pick list, inventory, purchasing, expenses, reports, imports, site commissions, the Nayax integration settings, the data-repair screens, roles and the business's own settings — read-only. It deliberately excludes the **members** page, because members' names and email addresses stay private in v1, and the supplier GST-defaults editor, which only guards an edit. `GET /api/me/access` inside a session reports exactly that list, no role, and a `supportSession` block with the business's name, the expiry and `readOnly: true`, so a client can show unmistakably whose data is on screen.
- **A session that is over is over.** An expired or ended id, an id belonging to another administrator, and a business that has since been deactivated are all `403` with code `support_session_ended` — checked on every request, before any business data is read, and never falling back to the administrator's own membership. **Every request made in a session is audited** with the route template, the method, the status, the business and the session's key; never a path, a query value or anything that was read.
- **Who.** The same Entra `(tid, oid)` pair and the same `PlatformDiagnostics` policy as the two surfaces above, checked on every request, plus authentication and the `access_as_user` scope. **With the pair unset — the shipped state — nobody can start a session at all.** An Owner is refused here like anybody else.
- **How a session is started.** Only for a business whose status is `Active` (anything else is `409`; an unknown business is `404`), and only with a **reason**, which is required, trimmed and at most 500 characters. The start returns an opaque session id, the business's name and the expiry. **One active session per administrator**: starting a second while one is still running is `409` — end the first one instead.
- **Sixty minutes, decided by the server.** That is both the default and the maximum, and the request carries no duration at all, so nobody can ask for a longer look. A session ends when it expires, when the administrator ends it, or when the person holding it stops being the configured platform administrator — a session is only ever visible, usable and endable by the one actor it was granted to, so changing the configured pair makes every session it granted unreachable.
- **The session id is shown once.** It is returned by the start call and never again — the active-session read deliberately does not repeat it — and the database stores only its SHA-256 hash, so a backup or a database copy yields nothing usable. If it is lost, start a new session; that is audited like the first.
- **Switching a business off ends its sessions.** Deactivating a business ends every active support session for it in the same transaction, so no outstanding session survives the door being closed. Reactivating the business does **not** bring one back: a business returning is not a reason to restore somebody else's access to it.
- **Audit, and the privacy disclosure.** Every session start and every session end emits one structured `ILogger` event with the administrator's `(tid, oid)`, the business id, the session's key, **the reason they gave**, the times involved and why it ended. The reason is recorded precisely so that reading another business's data is reviewable after the fact; it is the administrator's own text, and the trail carries no session id, no business name and nobody else's identity. **Businesses must be told this is possible**: v1 discloses support access in the terms and privacy text rather than notifying a business's Owners in the app, which is a documented follow-up on issue #512. **The log destination and retention period are platform configuration, exactly as for the audit trails above, and a human must verify them before relying on this trail.**
- **Starting and ending a support view (issue #553).** On the [Businesses page](#super-admin-businesses-api), **View as this business** — offered only for an `Active` business — opens a dialog with a required reason; submitting it starts the session, forgets the shell's cached business data, re-reads the signed-in capabilities (now the session's read-only set) and lands on the dashboard. From there, and on every other page, a banner reads "Viewing as *business* — read-only — ends at *time*" with its own **End session**, which does the same three things in reverse: the session ends, the cache is forgotten, the capabilities are re-read, and the dashboard is where it lands. The same three things happen for an expiry too — including one the server reports on any call at all (`support_session_ended`), not only the banner's own end action — and for an end made in another open tab. The banner is red (issue #681), and an end the administrator did not make themselves — the expiry, or a call the server refused as `support_session_ended` — also shows a short "your support session has ended" notice, so the return to their own dashboard is never silent. **Signing out ends the session first**, so it is not left running on the server, and presented by other open tabs, for the rest of its hour; and if a different Microsoft account becomes the signed-in one in that tab, the tab forgets the session, because it belongs to the administrator it was granted to and only they can end it.
- **The session id lives in the browser's memory only, for exactly as long as the tab does.** It is never written to `localStorage`, `sessionStorage` or the URL, so there is nothing to find in a saved page, a shared link or a browser history entry. Every open tab of the same browser shares it over a `BroadcastChannel`, which is how starting a session in one tab also puts the banner on every other tab already open, and how ending it — from any tab — clears it everywhere at once. A tab that was not told the id this way — a reload, or one opened after the session already started — still shows the banner and can still end the session, by asking the control API's own `GET .../active` directly, but it cannot itself present the header until another tab's broadcast reaches it; this is `/api/super-admin/support-sessions`'s own deliberate design (the id is returned by the start call and nowhere else, above), not a frontend gap.
- **A response is only trusted for the session it was asked under.** If the session ends, or a different one starts, while a request made under the previous id is still in flight, that response is discarded — not shown, not acted on — whether it would have been a value or a refusal, because by the time it arrives it no longer describes the business now on screen.

### Previewing the app as a role (issues #720 and #721)

A support session answers "what does this business's data look like?". A **role preview** answers the other question a Super Admin gets asked: "what does an Operator actually see?" The Super Admin adds one header to a request — `X-Role-Preview: Owner`, `Manager` or `Operator` — and the API answers it exactly as that role would be answered: the same pages refused with the same bare `403`, and the same financial figures withheld, because withholding them is the API's job and not the screen's. It works in their own business and inside a support session, where the answer is the session's own read-only set narrowed to that role. The app sends that header for them: see **View as** below. See [docs/architecture.md § Super Admin role preview](docs/architecture.md#super-admin-role-preview-issue-720) for the API and [§ Super Admin role preview in the Angular app](docs/architecture.md#super-admin-role-preview-in-the-angular-app-issue-721) for the screen.

- **It can only ever take access away, and it changes nothing.** The preview is the request's own capabilities *intersected* with the previewed role's, so it never grants anything the request did not already hold — previewing an Owner while you are a Manager still answers a Manager. And a previewed request is **read-only**: every method other than `GET` and `HEAD` is refused with `403` and code `read_only_role_preview`, on every endpoint, including the Super Admin's own. Nothing is written, no audit record is created, and the preview is forgotten the moment the request ends — there is nothing to switch off afterwards.
- **It is the Super Admin's alone, and it must name a role exactly.** Anybody else sending the header is refused with `403` and `role_preview_not_permitted` — never quietly served their own access instead — and a value that is not exactly `Owner`, `Manager` or `Operator` (a different case, a number, a role that does not exist, a blank value, or the header sent twice) is refused with `400` and `invalid_role_preview`. A preview also never resolves a business: a Super Admin with no membership and no support session is refused exactly as they are without the header. `GET /api/me/access` reports the previewed capabilities and still reports the Super Admin's own stored role, because the preview changes what they may do rather than who they are.
- **Behind a proxy or gateway.** The API's own CORS policy allows any request header, so nothing in this repository needed changing. If the API is fronted by a proxy or gateway that enumerates allowed request headers, `X-Role-Preview` must be allowed there the same way `X-Support-Session` is — deployed configuration a human verifies.
- **Starting and ending one in the app** (issue #721). The Super Admin's own menu, top right, offers **View as** with the roles other than the one they already hold — all three of them inside a support session, where they hold none. Choosing one reloads the page as that role: the menu, the pages that open and the figures shown are all the API's answers under the header, so the preview shows what the role really sees rather than a mock-up of it, and the **Super Admin** menu group disappears because no business role has it. A banner on every page reads "Viewing as *role* (preview, read-only)" with **Exit preview** beside it; it is a different colour from the red support-session banner, and both are shown when both apply.
- **It is read-only, and the buttons stay where they are.** Write controls the previewed role is offered are deliberately left visible — that is part of what that role sees — so pressing one reaches the API, which refuses it, and the app answers "Previewing as *role* is read-only. Exit the preview to make changes." Nothing is written.
- **It lasts for this tab, until you leave it.** The preview is held in the browser's memory only: reloading the page or opening a new tab starts with no preview, and nothing is stored or shared between tabs. Pressing **Exit preview**, starting or ending a support session, signing out and switching Microsoft account all end it, as does the API refusing the preview itself — which also says "The role preview has ended."

## Database backup and restore

The production database is a single SQLite file, opened through
`ConnectionStrings:DefaultConnection` (default `Data Source=inventory.db`, a path relative to the
API process's working directory). On Azure App Service the only durable, restart-surviving
location is the `/home` mount; a normal deployment extracts the published app under
`/home/site/wwwroot`, so the default relative path resolves there today, but that default is
fragile — an App Service configured with `WEBSITE_RUN_FROM_PACKAGE=1` mounts `wwwroot`
**read-only**, and placing the database inside the deployment target directory is an avoidable
risk either way. See [docs/architecture.md § SQLite operating assumptions and scale
strategy](docs/architecture.md#sqlite-operating-assumptions-and-scale-strategy-issue-53) for the
full persistence assumptions, concurrency/locking limits, monitoring signals, and the measurable,
evidence-based triggers for moving to a server database (Azure SQL or PostgreSQL) — none of which
are met today.

**Backup and restore** uses SQLite's Online Backup API (the same mechanism behind the `sqlite3`
CLI's `.backup` command and `Microsoft.Data.Sqlite`'s `SqliteConnection.BackupDatabase`), which
produces a consistent snapshot without requiring the API process to stop.

The supported way to take a retained snapshot is the API executable's `backup-database` command
(issue #331) — an early CLI mode, like `bootstrap-business` and `migrate-database`, that never
runs during normal startup. It opens the same configured database the API would, requires an
explicit `--output <path>` outside the API's web root/published content, refuses a destination
that already exists or matches the source, runs `PRAGMA integrity_check` on the result itself, and
reports the snapshot's SHA-256 and duration (never the connection string), exiting non-zero on any
failure:

```bash
dotnet InventoryApi.dll backup-database --output /home/data/backups/inventory-<timestamp>.db
```

This is the same command the scheduled backup WebJob calls; routine backups are scheduled, not run
by hand.

The same command's `--upload` mode (issue #332) creates, verifies and uploads a snapshot as one
workflow, so the verified copy ends up off the instance instead of next to the database it
protects:

```bash
dotnet InventoryApi.dll backup-database --upload
```

It stages the snapshot outside `wwwroot`, writes it to a private Azure Blob container under a
`daily/` prefix (and under `monthly/<YYYY-MM>/` on the first successful upload of each UTC calendar
month, never overwriting an existing recovery point), verifies the upload, and removes the local
staged copy either way. Authentication is the App Service's managed identity through
`DefaultAzureCredential`; the only settings are the non-secret `BackupStorage__BlobServiceUri` and
`BackupStorage__ContainerName`, and there is no account key or SAS token to configure. `--output`
and `--upload` are mutually exclusive. The required container, least-privilege
`Storage Blob Data Contributor` assignment and encryption expectations are in
[docs/architecture.md](docs/architecture.md#sqlite-operating-assumptions-and-scale-strategy-issue-53);
no production Azure resource or role assignment is created by this repository.

**The schedule (issue #333)** is a triggered Linux App Service WebJob that ships inside the API's
own `dotnet publish` output, as
`backend/InventoryApi/App_Data/jobs/triggered/database-backup/` (`run.sh` plus a `settings.job`
holding the six-field CRON `0 0 15 * * *`, daily at 15:00 UTC). Because **Deploy Production**
deploys the complete publish directory, the job reaches production with the API and no GitHub
Actions workflow changed. The script holds no backup logic, no database path and no setting: it
locates the published application, runs `dotnet InventoryApi.dll backup-database --upload` from
that directory so the configured connection string resolves exactly as it does for the API, logs
start, completion or failure with the elapsed duration, and exits with the command's own exit code
so a failed backup is a failed WebJob run. Activating it is human work — the App Service plan,
**Always On**, the configured database path and confirming the first run — and the prerequisites
with their verification steps are in [docs/architecture.md § Scheduling the backup with an App
Service
WebJob](docs/architecture.md#scheduling-the-backup-with-an-app-service-webjob-issue-333).

The equivalent manual `sqlite3` CLI sequence remains available where the published `dotnet`
application is not on hand:

```bash
sqlite3 /home/data/inventory.db ".backup '/home/data/backups/inventory-<timestamp>.db'"
sqlite3 /home/data/backups/inventory-<timestamp>.db "PRAGMA integrity_check;"
```

Store the verified backup somewhere other than the App Service's own `/home` mount — which is what
`--upload` does for you.

The database created by this application runs in **WAL mode** (EF Core's SQLite database creator
sets it when it builds a new file; see
[docs/architecture.md § SQLite operating assumptions](docs/architecture.md#sqlite-operating-assumptions-and-scale-strategy-issue-53)
for why, and what production's mode depends on). That keeps these two procedures separate and
non-interchangeable:

- **Backup, while the app runs** — only with `backup-database` or `sqlite3 ".backup"`, both shown
  above. **Never copy `inventory.db` on its own while `inventory.db-wal` exists**: a plain
  filesystem copy can capture the file mid-write, and in WAL mode it can also simply miss committed
  data still sitting in `inventory.db-wal` rather than in `inventory.db` itself.
- **Restore, with the app stopped** — replace the live database file with the verified backup
  (`sqlite3 <backup> ".backup '/home/data/inventory.db'"`), then remove any leftover
  `inventory.db-wal` and `inventory.db-shm` left behind by the database being replaced (the
  restored backup is its own complete snapshot and has no use for them), before starting the API
  again. This must be run deliberately, by a human — never automatically.

Retention/alerting and automated restore remain out of scope for
`backup-database`. The full
step-by-step procedure, including why a plain filesystem copy is unsafe on a live database, is in
[docs/architecture.md](docs/architecture.md#sqlite-operating-assumptions-and-scale-strategy-issue-53).

**Non-destructive local validation.**
`backend/Inventory.IntegrationTests/Operations/SqliteBackupRestoreTests.cs` proves the backup mechanism
itself and, built on top of it, the `backup-database` command's path validation, verification,
hashing, and failure reporting (`DatabaseBackupRunnerTests`) and its argument parsing
(`BackupDatabaseArgumentsTests`). The upload workflow is covered the same way:
`DatabaseBackupUploadRunnerTests` drives create-verify-upload-cleanup end to end and
`AzureBlobBackupUploaderTests` covers the object naming, the monthly recovery point and the
refusals — both against an in-memory stand-in for the container, so no Azure account, credential
or network is involved. `BackupWebJobPackagingTests` covers the schedule: that both WebJob files are
published, that the schedule is the daily 15:00 UTC expression, and — by running the real `run.sh`
against a fake `dotnet` — that it invokes `backup-database --upload` from the application's
directory, names no database path, and propagates the exit code. All of it runs as part of the
normal test suite and only ever touches throwaway files under the OS temp directory, never a
developer's or production `inventory.db`:

```bash
dotnet test backend/InventoryApi/InventoryApi.slnx --filter "FullyQualifiedName~SqliteBackupRestoreTests|FullyQualifiedName~DatabaseBackupRunnerTests|FullyQualifiedName~BackupDatabaseArgumentsTests|FullyQualifiedName~DatabaseBackupUploadRunnerTests|FullyQualifiedName~AzureBlobBackupUploaderTests|FullyQualifiedName~BackupWebJobPackagingTests"
```

To rehearse the `sqlite3` CLI sequence above before relying on it in production, run it against a
disposable local copy, never the live file:

```bash
cp inventory.db /tmp/inventory-check.db
sqlite3 /tmp/inventory-check.db ".backup '/tmp/inventory-check-backup.db'"
sqlite3 /tmp/inventory-check-backup.db "PRAGMA integrity_check;"
rm /tmp/inventory-check.db /tmp/inventory-check-backup.db
```

## Health checks

The API exposes two unauthenticated ASP.NET Core health-check endpoints (issue #164) so Azure App
Service and operators can tell an API process that is merely running apart from one that can
actually serve Inventory App requests:

- **`GET /health/live`** — liveness. Returns `200` whenever the process can answer HTTP requests.
  It runs no dependency checks at all, so it stays healthy through a database, Nayax, Entra ID, or
  Key Vault outage. Use it only to detect a hung or crashed process.
- **`GET /health/ready`** — readiness. Returns `200` only when the API can serve normal requests;
  today that means the database (`AppDbContext`) is reachable, via a health check that calls
  `Database.CanConnectAsync()`. Returns `503` when the database is unreachable. It deliberately
  excludes Nayax and Microsoft Entra ID — an outage in either external system must not make the
  whole Inventory API report unhealthy. Add a dependency to readiness only when it represents
  something that truly prevents the API from serving requests.

Both endpoints allow anonymous access (`AllowAnonymous()` in `Program.cs`) and are unaffected by
`BusinessScopeMiddleware`, which already leaves unauthenticated requests alone.

Both endpoints also carry an **`X-Build-Sha`** response header (issue #1308, audit OPS-04,
#1228/#1231): the full 40-character commit SHA the running build was made from, or `unknown` for a
build with no git revision to stamp (for example a local build outside a git checkout). This lets
an operator confirm after a deploy that the API now answering is the new release rather than the
old process still finishing its restart, instead of trusting the first `200`/`503` reply. The value
is read once at startup from the assembly's informational version (`BuildMetadata` in
`InventoryApi/Http/HealthChecks`), which `InventoryApi.csproj` stamps with the git commit via the
SDK's `SourceRevisionId` property — no SourceLink package and no change to the `dotnet publish`
command. The deploy workflow does not wait for this header to match the release commit yet; that is
a separate, human-reviewed change. See `docs/architecture.md` § Current repository structure (the
`InventoryApi/Http/` entry) for where `BuildMetadata` and the middleware that sets the header live.

**Azure App Service configuration.** Set the App Service **Health check** path (Portal: App
Service → Monitoring → Health check; or the `healthCheckPath` site configuration property) to
`/health/ready`, so App Service routes traffic only to instances that can reach the database and
restarts instances that cannot. Do not point Health check at `/health/live` — that would keep an
instance in rotation even while its database connection is down.

## Observability and error diagnostics

The API reports failures to **Azure Application Insights** through the Microsoft-supported Azure
Monitor OpenTelemetry distribution (`Azure.Monitor.OpenTelemetry.AspNetCore`, issue #165), so an
operator can search retained logs, exceptions, requests and dependencies after the fact and
correlate them by trace/operation ID. It is the only instrumentation pipeline in the process: the
classic Application Insights SDK is deliberately not referenced, because two pipelines double the
cost and emit duplicate telemetry that no longer correlates.

Registration lives in one place,
`backend/InventoryApi/Observability/ObservabilityServiceCollectionExtensions.cs`, called from
`Program.cs` before `builder.Build()`. It collects, automatically and with no per-feature code:

- incoming ASP.NET Core requests;
- outgoing `HttpClient` dependencies, which is how every Nayax Lynx call is recorded;
- the SQL dependencies the distribution's `SqlClient` instrumentation supports;
- runtime, HTTP and ASP.NET Core metrics;
- every `Microsoft.Extensions.Logging` log and the exception attached to it.

Application code logs through `ILogger` only. Nothing calls a telemetry client directly, so
telemetry can be switched off — or replaced — in that one file.

**App Service configuration.** Set one application setting (Portal: App Service →
Settings → Environment variables; or `az webapp config appsettings set`):

```text
APPLICATIONINSIGHTS_CONNECTION_STRING=<connection string of the Application Insights resource>
```

Its value is a secret and is never committed to this repository, written into a pull request, an
issue, or a log. The Application Insights resource itself is created and connected by a human in
Azure; no Azure resource is provisioned from repository automation.

**Telemetry is optional, by design.** With the variable absent or blank, nothing OpenTelemetry-related
is registered and the API starts and serves requests exactly as before. Telemetry is diagnostics,
not a dependency the API needs in order to work, so a missing setting must never be a startup
failure. Local development and the whole test suite run that way.

### Error handling and what reaches a log

The four centrally registered exception handlers decide both the caller's response and the log
entry (see
[docs/architecture.md § Domain and application error mapping](docs/architecture.md#domain-and-application-error-mapping)):

| Failure | Response | Logged as |
| --- | --- | --- |
| Expected validation failure (`DomainValidationException`, `InsufficientStockException`) | `400` with the caller-safe message | not logged — it is a normal outcome, not an error |
| Expected business conflict (`DomainConflictException`) | `409` with the caller-safe message | one `Warning` with the trace ID and the caller-safe detail |
| This business's Nayax connection is unusable (`NayaxNotConnectedException`) | `409` with the stable "Nayax is not connected" message, the `nayax_not_connected` code and the connection status | one `Warning` with the error code, the connection status, the request method and path, and the trace ID |
| Nayax refused one feature for lack of permission (`NayaxPermissionNotGrantedException`) | `409` with the stable "Nayax hasn't granted permission for this" message and the `nayax_permission_not_granted` code | one `Warning` with the error code, the refused client operation, the request method and path, and the trace ID |
| Nayax upstream failure (`NayaxUpstreamException`) | `502`, fixed generic detail | one `Error` with the operation, upstream method, relative endpoint and numeric upstream status, plus the request method, path and trace ID |
| Anything else | `500`, fixed generic detail | one `Error` with the exception, the request method and path, and the trace ID |
| Caller cancellation | ASP.NET Core's normal handling | not logged — the caller went away, the server did not fail |

Every response carries a `traceId` and no stack trace, exception type or unexpected exception
message, so the caller can quote an identifier that finds the server-side detail without being
told any of it.

**Safe logging rules.** Telemetry is retained and searchable, so these are hard rules, not
preferences:

- Never log a Nayax token, an `Authorization` header, a cookie, a connection string or any other
  credential. The request's query string and headers are never logged for this reason: the handlers
  add only the request **method** and **path**.
- Never log document contents, customer information or sensitive business data.
- The Nayax upstream handler logs only fields this application composed and deliberately does not
  attach the exception, because its inner transport exception's message is outside this
  application's control and can repeat a request header or an upstream response body.
- The per-query EF Core SQL command log is suppressed in deployed environments; it is the most
  expensive category and the one most likely to carry business data.

### Logging levels

The deployed levels are in `backend/InventoryApi/appsettings.json` (there is no committed
`appsettings.Production.json`), and every log that passes them is exported and retained. The policy
is "every application warning and error, and nothing a framework emits per request":

| Category | Level | Why |
| --- | --- | --- |
| `Default` | `Information` | application code (`InventoryApi.*`, `Inventory.Application.*`, …) |
| `Microsoft`, `Microsoft.AspNetCore` | `Warning` | per-request framework noise |
| `Microsoft.Hosting.Lifetime` | `Information` | the record that a deployment came up |
| `Microsoft.EntityFrameworkCore`, `…Database.Command` | `Warning` | suppresses the per-query SQL log |
| `Microsoft.EntityFrameworkCore.Migrations` | `Information` | Production startup applies pending migrations (issue #201), so "Applying migration …" is an audit record |
| `Microsoft.Identity.Web` | `Warning` | per-request token validation detail |
| `System.Net.Http`, `Azure` | `Warning` | SDK/HttpClient chatter, and it keeps the exporter's own logs out of the exporter |

No category may be set below `Warning`: that would hide a real failure from the only place an
operator can look afterwards. `appsettings.Development.json` raises the framework, EF command and
Identity.Web categories back to `Information` for local debugging, where nothing is exported.
`backend/Inventory.IntegrationTests/Observability/LoggingLevelPolicyTests.cs` enforces all of this.

### KQL troubleshooting queries

Run these in the Application Insights resource (Portal: Application Insights → Monitoring → Logs).

Recent exceptions:

```kusto
exceptions
| where timestamp > ago(24h)
| project timestamp, operation_Id, type, outerMessage, problemId, operation_Name
| order by timestamp desc
```

Error-level traces, with the structured properties the handlers attach:

```kusto
traces
| where timestamp > ago(24h) and severityLevel >= 3     // 3 = Error, 4 = Critical
| project timestamp, operation_Id, message,
          method = tostring(customDimensions.Method),
          path = tostring(customDimensions.Path),
          traceId = tostring(customDimensions.TraceId)
| order by timestamp desc
```

A business's Nayax connection refusing calls (issue #520) — these are `Warning`, not `Error`, so
the query above does not show them. `NayaxErrorCode` is `nayax_not_connected` or
`nayax_permission_not_granted`, and `NayaxConnectionDetail` is the connection status or the refused
client operation:

```kusto
traces
| where timestamp > ago(24h) and message startswith "Nayax connection unavailable"
| project timestamp, operation_Id,
          code = tostring(customDimensions.NayaxErrorCode),
          detail = tostring(customDimensions.NayaxConnectionDetail),
          path = tostring(customDimensions.Path),
          traceId = tostring(customDimensions.TraceId)
| order by timestamp desc
```

Everything recorded for one request, from the `traceId` the caller was given. That value is a W3C
`traceparent` (`00-<trace-id>-<span-id>-<flags>`), and Application Insights indexes its middle
segment as `operation_Id`:

```kusto
let responseTraceId = "<traceId from the ProblemDetails response>";
let operationId = tostring(split(responseTraceId, "-")[1]);
union isfuzzy=true requests, dependencies, traces, exceptions
| where operation_Id == operationId
| project timestamp, itemType, name, message, resultCode, success, duration
| order by timestamp asc
```

### Verifying a change

Automated, as part of `bash scripts/validate.sh`:

```bash
dotnet test backend/InventoryApi/InventoryApi.slnx --filter "FullyQualifiedName~InventoryApi.Tests.Observability|FullyQualifiedName~ExceptionHandlerTests"
```

That covers telemetry registration with a synthetic, non-secret connection string, startup with
the setting absent, the deployed logging levels, the structured `Method`/`Path`/`TraceId`
properties on an unexpected-exception log, the log levels for expected domain failures, and the
rule that no header, query string, token or upstream body reaches a log entry.

By hand, against a running API:

1. Start the API with no `APPLICATIONINSIGHTS_CONNECTION_STRING` and confirm it starts and
   `GET /health/ready` answers `200`.
2. Call an endpoint that fails unexpectedly and confirm the response is a generic `500`
   `ProblemDetails` with a `traceId` and no exception detail, and that the console shows exactly
   one `Error` entry with that trace ID.
3. Call an endpoint that fails validation and confirm nothing is logged at `Error`.

Confirming that telemetry actually arrives in Azure requires the production connection string and
is a human step performed outside this repository: set the App Service setting, restart the app,
and run the KQL queries above.

## Validate a change

Run the repository-level validation from the root:

```bash
# macOS, Linux, or Git Bash
bash scripts/validate.sh

# PowerShell 7
pwsh -File scripts/validate.ps1

# Windows PowerShell
powershell -ExecutionPolicy Bypass -File scripts/validate.ps1
```

`scripts/validate.sh` and `scripts/validate.ps1` are the single local entry point and run the same pipeline:

| # | Step | What it checks | Blocking |
| - | ---- | -------------- | -------- |
| 1 | Test agent eval runner | `node --test scripts/run-agent-evals.test.mjs` | yes |
| 2 | Run agent eval corpus | `node scripts/run-agent-evals.mjs` against `evals/agent/cases/` (see `evals/agent/README.md`) | yes |
| 3 | Check documentation links and anchors | `node scripts/check-doc-links.mjs` resolves every relative link and heading anchor in README, AGENTS, CLAUDE, CONTRIBUTING, SECURITY and `docs/**/*.md` | yes |
| 4 | Validate agent workflow, runner-placement and deployment workflow contracts | `validate-agent-workflows.mjs`, `validate-runner-placement.mjs` and `validate-deployment-workflows.mjs` (each checks the repository's own `.github/workflows/*.yml`) plus their `--test` suites and the related `validate-documentation-impact.test.mjs`, `sonar-new-issues.test.mjs` and `deployment-migration-preflight.test.mjs` unit tests, all offline; the same checks `.github/workflows/validate.yml` runs, so a broken contract fails here instead of only in CI | yes |
| 5 | Restore backend | NuGet restore for `backend/InventoryApi/InventoryApi.slnx` | yes |
| 6 | Verify C# formatting | `dotnet format --verify-no-changes` against the root `.editorconfig` | yes |
| 7 | Build backend | Release build with .NET analyzers, code-style enforcement and warnings-as-errors | yes |
| 8 | Test backend with coverage | xUnit suite plus Coverlet line/branch coverage | yes |
| 9 | Check vulnerable NuGet packages | `dotnet package list --vulnerable --include-transitive` | yes, when a vulnerable package is reported |
| 10 | Install frontend dependencies | `npm ci` against the committed lock file | yes |
| 11 | Lint frontend | `npm run lint` (`ng lint`, ESLint + angular-eslint over TypeScript and templates) | yes, on lint **errors** |
| 12 | Test frontend | `npm run test` (Jest, via `jest-preset-angular`) | yes |
| 13 | Build frontend | Angular production build | yes |
| 14 | Audit frontend dependencies | `npm audit` | no, report only |

### Backend code quality

Quality settings are centralised so every backend project gets them:

- **`Directory.Build.props`** (repository root) enables nullable reference types, .NET analyzers at the latest analysis level, `EnforceCodeStyleInBuild`, and `TreatWarningsAsErrors`. A new warning in application code fails the build.
- **`.editorconfig`** (repository root) holds formatting, naming and diagnostic severities for the whole repository, and is what `dotnet format` enforces. Rules set to `suggestion` are IDE guidance only; only `warning`/`error` rules can fail validation.
- EF Core generated migrations are the one scoped exception. Their all-lowercase generated class names raise `CS8981`, which `.editorconfig` switches off under `[**/Migrations/*.cs]` only — never globally and never through `<NoWarn>` — because an applied migration must not be renamed. `dotnet format` skips the `Migrations` folder for the same reason.
- Coverage is collected on every run (`--collect:"XPlat Code Coverage"`) and written per test project to `backend/Inventory.UnitTests/TestResults/<run-id>/coverage.cobertura.xml` and `backend/Inventory.IntegrationTests/TestResults/<run-id>/coverage.cobertura.xml`, which are git-ignored. There is deliberately **no** minimum-coverage threshold yet; this establishes the baseline.
- A backend test that runs past 90 seconds is treated as hung: `dotnet test --blame-hang` stops the run and writes a full memory dump of the test host and a `Sequence_*.xml` naming the tests in flight next to the coverage output. In CI, a failed validation run uploads them as the `hung-test-diagnostics-<run-id>-<attempt>` artifact (kept 7 days); open the dump with `dotnet-dump analyze` and run `clrstack -all`.
- Architecture tests in `backend/Inventory.IntegrationTests/Architecture/` enforce the Clean Architecture dependency direction (Domain ← Application ← Infrastructure ← InventoryApi) and keep ASP.NET/EF Core/HTTP types out of Domain and Application. `ProjectDependencyDirectionTests` reads the project files; `CleanArchitectureDependencyTests` (NetArchTest) checks the compiled assemblies; `ApiLayerOwnershipTests` keeps `InventoryApi` to the HTTP boundary and composition root, so no business service, financial rule or persistence implementation can return to it.

### End-to-end workflow tests

The browser-level end-to-end suite (issue #46) is **not** part of `scripts/validate.sh`: it drives a real Chromium against a real API, so it is an opt-in command with its own npm project (`frontend/inventory-app/e2e`) and its own dependencies. Keeping Playwright out of `frontend/inventory-app`'s dependency graph is deliberate — `npm ci` runs during repository validation and during the production deployment, and neither may start downloading a browser.

```bash
# once per machine (installs the suite's dependencies and the Chromium build it pins)
npm --prefix frontend/inventory-app run e2e:install

# run the suite headlessly
npm --prefix frontend/inventory-app run e2e

# watch it in a visible browser
npm --prefix frontend/inventory-app run e2e:headed
```

Prerequisites: the .NET SDK and Node/npm you already need to build the repository, plus the shared libraries Chromium needs. On a bare Linux machine install those once with `npm --prefix frontend/inventory-app/e2e run browsers:with-deps` (it uses `sudo apt-get`), or install the distribution's Chromium dependencies by hand. No secret, token, Entra account or Nayax credential is involved, and nothing has to be running before you start: Playwright starts the API and the Angular dev server itself and stops both afterwards.

What a run does, and why it is safe to repeat:

- It starts the API as the dedicated **E2ETest** host on `http://127.0.0.1:5199` against a throwaway SQLite database under `frontend/inventory-app/e2e/.artifacts/` (git-ignored, deleted at the start of every run), and the Angular application on `http://127.0.0.1:4300`. Your own `inventory.db` is never opened.
- That host, and only that host, authenticates the suite's synthetic test actors instead of real Microsoft Entra sign-in, and seeds two synthetic businesses with a small catalogue. See [docs/architecture.md § End-to-end testing authentication](docs/architecture.md#end-to-end-testing-authentication-issue-46) for the scheme and its fail-closed safeguards; the backend suite in `backend/Inventory.IntegrationTests/Auth/` proves it cannot be reached in any other environment, and those tests *are* part of `scripts/validate.sh`.
- It registers no Nayax HTTP client at all, so no run can reach the live Nayax operator account.
- Tests run serially against that one host, each on its own seeded product, and the covered workflows are the reorder → supplier order → receive-as-purchase chain, the positive-magnitude stock correction, purchase create/edit/delete inventory effects, the COGS/profit-unavailable report state, two-business isolation, and the pages a business with no Nayax connection sees (Business B; Business A has a synthetic connection so provider pages open for it, and can never reach Nayax because the E2E host has no Nayax HTTP client) — Dashboard with its provider panels locked, Machines with no provider machine review panel, and a provider report showing the connection-required state (issue #1276). Those three wait for the authoritative `NotConfigured` connection-status answer before judging a locked state, and assert over every request the browser *attempted* — not only the ones that were answered — that none answered 5xx and none went to a Nayax host; a fourth test in the same file proves that recorder detects an attempt that fails before any response, against a reserved address that resolves nowhere.
- A few files answer a rendered-layout question instead of a workflow, because jsdom computes no layout: the New Product form's geometry at 1440px and 375px (issue #892), and the New Product **Name** catalogue suggestions at 1440px and 390px — the labelled size rows, arrow-key and tapped selection on a real touchscreen, the Name/Unit Label prefill, the tracking opt-out, free text and no sideways scrolling (issue #1052). The suggestion lookup alone is answered in the browser there, because the E2E fixture seeds no master products; everything else on those pages is the real API.

Failure output (screenshots and traces) is written under `frontend/inventory-app/e2e/.artifacts/test-results/`; open a trace with `npm --prefix frontend/inventory-app/e2e exec -- playwright show-trace <path>`.

### Frontend code quality

- `npm run lint` runs `ng lint`, configured through `frontend/inventory-app/eslint.config.js` (ESLint 9 flat config with `angular-eslint` and `typescript-eslint`).
- Rules are chosen to catch defects rather than style: unused variables and imports, `==` vs `===`, unreachable and constant-condition code, Angular template errors, and Angular lifecycle/interface mistakes are **errors**. Accessibility findings, `trackBy`, `any` and stray `console.log` are **warnings** so they are visible without blocking a build.
- `npm run test` runs the Jest suite (`jest-preset-angular`, configured through `frontend/inventory-app/jest.config.js`/`tsconfig.spec.json`/`setup-jest.ts`) once and exits; it is not a watch-mode command. `*.spec.ts` files sit next to the code they test.
- Jest always runs with `TZ=UTC`, set by `jest.config.js`'s `globalSetup` (`jest.global-setup.js`) before any worker starts and regardless of the invoking shell's own zone (issue #1292), so a spec that reads the device clock gets the same result everywhere and is always tested against a zone other than the business's own (Australia/Sydney).
- `npm audit` is reported but not enforced. The outstanding high/critical advisories are all in the Angular 19 build toolchain (`@angular-devkit/build-angular` → `vite`, `webpack-dev-server`, `tar`, …) and every published fix requires a major Angular upgrade, which is a separate, deliberate piece of work. Review the printed report; do not run `npm audit fix --force`.

### GitHub Actions runners

The repository variable `INVENTORY_AGENT_SELF_HOSTED_ALL` (Repository Settings → Secrets and variables → Actions → Variables) chooses where every GitHub Actions job runs, Deploy Production included. Exactly `true` runs every job on the self-hosted Linux x64 runners labelled `[self-hosted, linux, x64, inventory-agent]`; `false` or unset runs every job on GitHub-hosted `ubuntu-latest`; any other value (including `TRUE`) makes every job fail in its first step, **Report and validate runner mode**, which also logs the mode and the runner each job got. This is an explicit choice, not a fallback: if the selected runners are offline, jobs wait. Changing the variable affects newly scheduled jobs only; running jobs stay put and queued jobs are not moved, so cancel and re-run them (re-apply the readiness label for an implementation run). GitHub-hosted mode uses GitHub-hosted runner minutes under the account's existing plan and spending limit. `scripts/validate-runner-placement.mjs` fails validation if a workflow selects its runner any other way.

In self-hosted mode, while no runner is online, jobs wait in the queue. To start them, bring the runner VM and its runner service back up and confirm the runner shows **Idle** under Repository Settings → Actions → Runners. The runner host must provide `git`, `curl`, `jq`, `tar`, `gzip`, `unzip`, `/usr/bin/gh`, the Azure CLI and a Docker daemon (GitHub's `ubuntu-latest` image already has them). Jobs install .NET and Node.js themselves. Run **Actions → Inventory agent runner diagnostic** in self-hosted mode to check a runner; in GitHub-hosted mode it checks the hosted runner and says it did not verify your VM.

Choosing the mode is separate from verifying the VM. In self-hosted mode, jobs that hold a credential stay disabled until a human provisions reset or ephemeral runners and sets the repository variable `INVENTORY_RUNNER_ISOLATION_VERIFIED` to `true`. That covers the Claude agents, the SonarCloud and Project sync reads, both production deploy jobs, and every job with a write-capable `GITHUB_TOKEN`: dispatchers, review publication, branch cleanup, the release record and the validation status jobs. Until then those runs fail with an error naming the variable, and pull requests do not receive the required `merge-validation` status, so they cannot merge without an administrator bypass, although the validation job itself still runs. Deploy Production in self-hosted mode also needs `INVENTORY_RUNNER_BASELINE_VERIFIED` set to `true` once the diagnostic has passed on every self-hosted runner. In GitHub-hosted mode neither verification variable is required, because each job gets a fresh GitHub-hosted VM; Deploy Production instead checks its tools on the hosted runner before it changes anything, and keeps its manual start, `main`-only exact commit, environment approval, API-before-frontend order and health checks. See [docs/automation.md § Runner placement](docs/automation.md#runner-placement-issues-645-and-807) for the isolation limits of a persistent runner, recovery and the cost boundaries.

## Important domain rules

- Gross vending sales are not the same as a Nayax payout. Card and cash revenue remain distinct.
- A machine refill is an internal stock transfer, not COGS or an expense.
- Historical sale cost is persisted from internal AVCO when reliable, with transaction-level Nayax product cost as a fallback.
- Missing COGS or profit remains unknown; it is never silently converted to zero.
- Australian financial years run from 1 July to 30 June. Business days, and therefore every report date boundary, follow the business's own configured IANA timezone (`Business.TimeZoneId`, issue #499); the existing business is `Australia/Sydney`. A business whose zone cannot be resolved gets no business dates at all rather than another zone's.
- Purchase amounts are GST-inclusive, and purchase input GST comes from an explicit per-line and per-charge classification, never from an amount. Anything unclassified stays visibly unresolved rather than being treated as GST-free.
- UI reports and CSV/XLSX exports must use the same backend calculations and quality states.

The complete invariants and change rules are in [AGENTS.md](AGENTS.md).

## Purchase entry and GST classification

Purchase amounts are entered **GST-inclusive**. GST is recorded per component, so the **Add Purchase** page
and the **Edit Purchase** page each offer a GST picker with three states — **Taxable**,
**GST-free** and **Not classified** — for every purchased item line and, separately, for the delivery charge
and the package charge. A charge never inherits a line's classification, and there is no single
classification for a whole purchase.

**One layout for Add and Edit** (issue #1029). Add Purchase and Edit Purchase share one compact page:
**Purchase details** (Supplier, Purchase date and an editable Purchase title, with an optional **Attach
receipt** button beneath), **Purchased items**, the optional **Additional costs** and **Notes**, a **Purchase
summary**, and a bar along the bottom with **Cancel** on the left and **Save purchase** on the right that stays
in view while you scroll. The longer explanations of prices and GST sit behind small **i** help buttons beside
the column headings; tap, click or press Enter on one to read it, and Escape or a tap elsewhere closes it.
Screenshots: [Add, filled, 1440px](docs/screenshots/issue-1029/add-filled-1440px.png),
[Add, 390px](docs/screenshots/issue-1029/add-filled-390px.png) and
[Edit, expanded, 1440px](docs/screenshots/issue-1029/edit-expanded-1440px.png).

- **Title.** A new purchase opens on today's date with a suggested title made from the supplier and the date
  (for example "Sample Wholesale — 24 Oct 2026"), which follows the supplier and date until you type a title of
  your own. Nothing ever replaces a title you typed, or the title of a purchase you are editing.
- **Title and notes length** (issue #1286). A title may be up to 200 characters and the notes 2,000
  (measured without the spaces around them); the fields stop there, and a longer value is refused with a
  message naming the field and the limit, with nothing saved. A purchase saved before these limits with
  longer text keeps it and can still be edited; only new over-long text is refused.
- **Invoice number (optional).** The supplier's own receipt or invoice number, beside the supplier, date and
  title in **Purchase details**. Leave it empty if you have none — nothing about the purchase changes either
  way. What you type is stored without the spaces around it (" INV-123 " is saved as "INV-123"), up to 100
  characters; a longer one is refused with a message and nothing is saved, rather than being shortened into a
  different number. Editing a purchase shows the number it holds, and clearing the field removes it. The
  Purchases list has an **Invoice number** column that shows it, with a dash for a purchase that records none
  — including every purchase recorded before this field existed. Purchases are not searched or filtered by it,
  and two purchases may carry the same number: nothing warns about a duplicate.
- **Products.** Each line's product is a search box over your own products: type part of the name and pick it
  from the list, which shows the product's size or unit where it has one. A new line starts with no product
  chosen, and a line cannot be saved until it has one. **Quantity** is always individual units, never cartons.
- **Validation.** A line you have not touched yet shows no errors; a missing product, quantity or price is
  pointed out once you have worked on that line or pressed Save purchase. If the server refuses a save,
  everything you entered stays on the page.
- **Additional costs and Notes** start collapsed while they are empty. Expanding Additional costs shows
  separate **Delivery** and **Packaging** amounts, each with its own GST picker once it has a value; Edit opens
  either section automatically when it holds something. Collapsing a section only hides it: its values are
  kept and saved.
- **Receipt.** Attach receipt takes a PDF or an image. Before you save, the attached file can be previewed,
  replaced or removed, and nothing is uploaded until the purchase is saved. On Edit, a purchase that already
  has a receipt shows it with **Preview** only: a saved receipt cannot be replaced or removed from this page,
  and opening or cancelling Edit never deletes it. A receipt attached while editing a purchase that has none is
  added after your changes are saved; if the receipt is refused, your changes stay saved and you are told, and
  the Purchases list still offers **Add document**.
- **Purchase summary.** Items subtotal, Delivery and Packaging (when there are any), **Included GST** and the
  **Purchase total**. On Add, Included GST says it is calculated when saved, because GST is worked out by the
  server; on Edit it shows the GST as last saved, with any part still not classified. The **Receipt total
  (optional)** is the purchase's existing total amount, stored exactly as before; when you enter one, the
  summary says **Matches receipt** or **Difference: $X**, compared the same way the Purchases list's mismatch
  warning compares it. It is information only: a difference never blocks a save and never changes what is
  saved, and a blank receipt total means none was entered, not $0.

**Edit** on a purchase row opens the Edit Purchase page at `/purchases/<id>/edit`; nothing expands inside the
Purchases table. That address is bookmarkable and survives a page refresh, **Save** stores the changes and
returns to the Purchases list, and **Cancel** returns without saving. Leaving the page by Cancel, by the
browser's Back button or by any other link discards unsaved edits without asking first, which is how every
other form page in the application behaves.

The Purchases list shows **10 purchases per page** by default, newest first, with a per-page choice of 5, 10,
20, 50 or 100 and **Previous** / **Next** below the table (issue #1209). Every visit starts on page 1. After a
Delete or an Add document the list stays on the page you were on, or moves to the last page if that page no
longer exists. The list itself never downloads a receipt (issue #1234): a row with a document shows a
lightweight attachment icon built from the list's own metadata, whatever the page size or page shown, and the
file is fetched only when you open it, exactly as it always has been.

**Entering a line's price.** Stock often arrives in boxes priced per box, so each purchased item line shows
both of its prices side by side — **Unit price ($)** and **Line total ($)** (called Total price before issue
#1029) — and you can type into either one. The other is calculated from that line's purchased unit quantity, so you can check both before saving:
type $32.50 into Line total for 20 units and the Unit price fills in as $1.6250; type $1.50 into Unit price
for 28 units and the Line total fills in as $42.00. The figure you typed **last** is the one the other
follows, so if you change the quantity afterwards, a total you typed is spread over the new quantity while a
unit price you typed is multiplied by it. A line is still saved as its quantity and unit cost, and a total
that does not divide evenly — $100.00 over 300 units, for example — is saved so the line still comes to
exactly the $100.00 you entered, even though the Unit price field shows the rounded $0.3333. Add Purchase
starts each line on the total paid; a line already on a purchase you are editing starts on its recorded unit
price, so correcting only its quantity keeps the cost it was recorded at, and neither receiving a supplier
order nor opening the edit page changes a line's unit cost until you type a price yourself. The purchase's own
**Receipt total**, **Delivery** and **Packaging** amounts are unaffected and are still entered as plain
amounts.

- Everything starts as **Not classified**, including lines prefilled while receiving a supplier order.
  Nothing is guessed from the product, the supplier or the amount, so a line is classified only when a
  person chooses. **Not classified** contributes no GST and keeps the purchase visibly unresolved for
  bookkeeping review; it does not mean GST-free.
- A charge's picker appears only once that charge has a value. A delivery or package charge left empty (or
  zero) has no classification at all and is never reported as unresolved.
- Editing a purchase shows the stored classifications and sends only the ones you change, so a
  classification that came from a configured product or supplier rule keeps that origin when you edit a
  quantity, a cost, a date or another line. Choosing **Not classified** again is a deliberate change and is
  saved as one.
- A line already on the purchase keeps its product: the edit page shows the product name rather than a
  picker, because a stored line's GST classification, its origin and its restock movement belong to that
  product. To record a different product, **Remove** that line and add the new product as its own line; the
  new line starts **Not classified** and carries none of the removed line's classification or history. You can
  still change a stored line's quantity, unit cost and classification.
- If a save is refused — an unsupported classification, for example — the edit page stays open with everything
  you entered and shows the reason, so a rejected classification never looks like a saved one.
- Each purchase row then shows the API's **Purchase GST (input tax credit)** figure, each component's
  classification, and a warning naming how many components and how much money are still unclassified. Those
  figures are calculated by the API from the saved purchase — the frontend never calculates GST — so they
  update on the Purchases list once your edit is saved.

GST classification is accounting data only. It never changes a purchase's unit cost, the weighted-average
cost, costing quantity or inventory value.

## A purchase without a receipt

A purchase is the record of what you bought; the receipt is paperwork about it. So the **Attach receipt**
button on Add Purchase is optional: leave it unused and the purchase is saved exactly as it would be with a
receipt attached - the same stock, the same cost, the same GST, the same supplier-order handling. A purchase
still needs a **Purchase title**; Add Purchase suggests one from the supplier and the date.

The Purchases list says **No document** for a purchase that has none, and offers **Add document** on that row.
Pick the receipt when it turns up and it is added to the purchase that was already recorded; it then opens and
downloads from the list like any other.

- Adding a document **adds** one; it never replaces one. A purchase that already has a document is left alone,
  and if somebody else attaches one between your choosing a file and pressing the button, you are told the
  purchase already has a document rather than having theirs quietly thrown away.
- The receipt itself follows the same rules it always has: an image or a PDF, up to 10 MB. A file that is
  refused leaves the purchase exactly as it was, with no document recorded. A photo is shrunk before it is
  sent (see [Photos are shrunk before they are uploaded](#photos-are-shrunk-before-they-are-uploaded)).
- **Add document** is not offered while a Super Admin is looking at your business in a support session, for
  the same reason Delete is not: a support session can read, never write.

## Scanning a receipt into a purchase draft (issue #1163)

A **Pro** business can have a receipt read for it instead of typing it in, **up to 100 receipts a month**.
`POST /api/purchases/scan` takes one
receipt — a JPEG, PNG or WebP photo, or a PDF, up to 8,000,000 bytes (a tighter cap than the 10 MB a receipt
*attachment* may be, because a scanned receipt is read and dropped rather than stored, and the reader's own
photo limit is 5 MB anyway) — and answers a
**suggested purchase draft**: the supplier, the purchase date, the invoice number, the receipt total, the
delivery and packaging charges, and one entry per line with its packs, units per pack, units, amount and unit
cost. Every value says whether it was **read** off the receipt or **suggested** here, and each line lists what
is still **missing** so the form can ask for exactly those figures.

**Nothing is saved.** No file is stored, no draft is kept and no purchase is created: you edit the suggestion
and record it through Add Purchase as usual, which is still where a purchase is created and validated.

- **It needs the Pro plan and the same permission as recording a purchase.** A Free or Starter business is
  refused with the usual "needs Pro" answer, and nothing is sent anywhere. It is also the one feature that is
  refused while [plan enforcement](#how-a-plan-is-enforced) is switched off, because every scan costs real
  money at an outside service — there is no state in which giving it to every business is the cautious answer.
- **A HEIC photo is refused with "Convert the photo to JPEG and try again."** iPhones often save photos in a
  format the reader cannot read, even though you can perfectly well attach one to a purchase.
- **A PDF is only read if it is within the page limit** (100 pages by default), and the pages are counted from
  the document's current version itself rather than from the count it declares, so a long document cannot slip
  past by claiming to be one page, and an edited PDF is judged by its pages after the edit. A PDF whose pages
  cannot be counted — an encrypted one, or one saved in the newer compressed PDF layout (a cross-reference
  stream), which this application deliberately does not read — is refused with "This PDF could not be read.
  Try a photo of the receipt instead." rather than being sent off anyway.
- **Quantities are what was delivered, not what was ordered**, and a line delivered as nothing is left out.
- **A pack size that is not printed on the receipt is suggested from your last purchase** — and never
  guessed. Some suppliers never print how many units are in a carton. When one does not, the scan looks up
  what you last paid that same supplier for that product: if the line works out to a whole number of units a
  pack at essentially that price, it offers that pack size, marks it as coming from that purchase and shows
  the purchase's date, and fills in the units and unit cost. If the price has moved, the packs delivered are
  unclear, or you have never bought it from that supplier, the pack size stays unknown — never 1 — and the
  line asks you for it, rather than quietly recording a carton's price as the price of one bottle. A pack
  size the receipt *does* print is always used as printed.
- **A container deposit levy goes to the drinks it was charged for**, when the receipt's own totals say it is
  not already inside the drink prices. When they say it is — the usual case for an online order that prints it
  twice — nothing is added. When the totals say neither, no line's cost is changed and the levy comes back as
  its own line flagged for review.
- **Delivery, freight and shipping become the delivery cost, and bags become the packaging cost.** A line that
  is not stock for resale — an office item, a service fee — comes back as its own "other" line with no product
  suggested.
- **Prices are converted to the GST-inclusive figures this application records.** A line printed without GST
  that the receipt marks as taxable has 10% added; one whose GST the receipt does not state comes back with no
  unit cost rather than a figure that could be 10% out. The exception is a receipt whose own total says it
  includes GST, such as a supermarket tax invoice: when its lines, bags and delivery add up to that total to
  the cent, the line prices are GST-inclusive and are filled in.
- **A product or supplier is only ever suggested from your own list**, and a suggestion you do not want is
  just an edit away. The line always keeps the text the receipt printed.
- **If the receipt cannot be read** you are told so and nothing else happens: enter the purchase manually.
  There is no automatic retry, because a retry is a second charge.
- **When a scan answers "Receipt scanning is temporarily unavailable", the reason is in the App Service
  log** (issue #1236). Open the log stream for the API and search **`Receipt scan for business`**: the scan's
  own line says it ended as `Unavailable`, and the warning beside it says why — the HTTP status the reading
  service answered, the error type and message it gave (its message cut to the first 200 characters, on one
  line), and the `request id`, which is what identifies the failed call to the service. If the service's
  message quotes anything that was sent — one of your product or supplier names, even a two-letter one, whatever
  case it is quoted in; a piece of the file; part of the key; or one of the app's own field names, such as
  `unitsPerPack` — the message is left
  out and the warning says `message withheld: True`; the status, error type and request id are still there, so
  the service can still be asked about the call. That choice errs towards leaving the message out: a service
  message that happens to name a field the app's own instructions use is left out as well, while a plain
  sentence that shares only ordinary words with them ("Schema is too complex") is kept.
  When nothing was
  answered at all the warning names that instead — a network failure, an answer that was not readable, or an
  answer with nothing in it — and records no status, because none was given. You still see only
  "Receipt scanning is temporarily unavailable": the service's own wording is for the log. **Nothing of the
  receipt is in either line** — no file, no file name, no product or supplier name and no line of the receipt;
  the only words from outside are the reading service's own error message, and that message is left out
  whenever it can be seen to quote what was sent. What cannot be told apart from the service's own wording —
  a quote too short to recognise — is written down in
  [docs/architecture.md § Receipt scanning](docs/architecture.md#receipt-scanning-issue-975) rather than
  promised away.

Receipt scanning is off until a key is configured — see
[`ReceiptScanning__ApiKey`](#configuration-and-secrets).

### Scanning a receipt on Add Purchase (issue #1166)

**Add Purchase** has a **Scan receipt** button above the form. Pick a photo or a PDF of the receipt and the
form is filled in for you to check; **nothing is saved until you press Save purchase**, exactly as if you had
typed it all in. The same file is attached as the purchase's receipt, so saving uploads it once.

What the scan fills in:

- The **supplier** (when one of yours was matched), the **purchase date**, the **invoice number**, the
  **receipt total**, and the **delivery** and **packaging** costs. Anything the receipt did not say is left
  exactly as it was — a receipt with no date leaves the date on today.
- One **item** per stock line, with the suggested product, the number of **units** (packs × pack size) and the
  **unit price**. Each line shows the text the receipt printed and the pack maths — `2 x 24-pack = 48` — so
  you can check it at a glance. A pack size that came from your own purchase history rather than from the
  docket is marked **from your last purchase**.
- Nothing is classified for **GST**: each line starts as *Not classified*, as a line you typed does. The
  receipt's GST markers are the receipt's claim, not a classification.

What it asks you about:

- **A line with no product, or no pack size, is highlighted in red and Save is blocked until you fill it in.**
  The line says why — "The pack size is not printed on the receipt. Enter the units." — and the printed amount
  is already in **Line total**, so typing the units is all it takes.
- **A line that is not stock for resale** — office paper, a service fee — arrives with **Not stock, skip**
  ticked. It is shown, it is not saved as a purchase line, and choosing a product for it puts it into the
  purchase.
- **A container deposit levy the receipt's own totals could not place** gets a row of its own, outside the
  items, saying *Container levy not added to any product: check the receipt*. It has no product picker and is
  never saved as a purchase line.
- The **Receipt total** check counts the skipped items and the unresolved levy, because the receipt printed
  them, so the total adds up instead of showing a difference you cannot act on. Neither is part of what the
  purchase costs.

The receipt itself sits **beside the items on a wide screen and above them on a phone**, with **Open full
size** for a closer look.

- **It needs the Pro plan.** On Free or Starter the button is replaced by "Scanning a receipt needs the Pro
  plan." with a link to the Plan page, like every other Pro-only entry.
- **Scanning again asks first** when you have already typed or scanned items: *Replace items* goes ahead,
  *Keep what I typed* sends nothing at all — so a scan you did not want costs you nothing.
- **A progress bar shows while the receipt is being read**, and **Cancel stops waiting**. Reading usually
  takes 20 to 30 seconds. The bar is an estimate, because the reader answers only once at the end: it rises
  quickly, slows near the end and never shows finished before the draft arrives. After 35 seconds it says
  a long receipt can take up to a minute.
- **If the scan fails you are told why and the form is untouched** — "Receipt scanning is not available."
  when it is switched off, "Could not read this receipt." when nothing usable came back, a message when it
  timed out, and the monthly cap's own sentence when you are over it. Anything you had already typed is still
  there, and you carry on by hand.
- **If the receipt will not fit your storage allowance**, the purchase is *not* saved and nothing is lost:
  the filled form stays on screen with the reason, and a **Save the purchase without the receipt** button
  records the purchase with no document (see [A purchase without a receipt](#a-purchase-without-a-receipt)).
  Nothing is saved until you choose it.

### 100 scans a month (issue #1164)

Each business may scan **100 receipts per calendar month**, and the month is **your own**: it starts and ends
at midnight in your business's time zone, not in the browser's and not in UTC. At the start of your next
month the count is back to zero on its own — there is nothing to reset and nothing to ask for.

The cap exists because every scan costs real money at an outside service, so it keeps that cost predictable.
It is a **safety limit, not a ration**: a hundred receipts is far more than a month of restocking produces,
and nothing else about the plan is priced on it.

- **The scan that reaches the cap still runs.** With 99 scans used this month, the hundredth is read as
  usual; it is the hundred-and-first that is refused.
- **Over the cap, scanning answers "You have used all 100 receipt scans for this month."** Nothing is sent
  anywhere and nothing is charged. Everything else carries on exactly as before: you can still record the
  purchase by hand, attach the same receipt to it, and use every other part of the application.
- **A scan counts when the receipt is actually read.** A request that is refused first — your plan, a file
  type or size the reader will not take, a PDF with too many pages, or a deployment with scanning switched
  off — does not count, because nothing was spent on it. A scan that *was* read and then failed (it timed
  out, or came back unreadable) **does** count, because the money went.
- **Two scans at once cannot both take the last one.** With one scan left and two started together, exactly
  one is read and the other is refused.
- **The count is yours alone.** Another business's scanning never counts against yours.
- **`GET /api/purchases/scan/usage`** answers the month, how many you have used, how many are left and the
  cap, and every successful scan carries the same figures back with the draft. Asking costs nothing and
  counts nothing, so it works on any plan.

A Super Admin can see one business's count for the current month on the Super Admin **Businesses** page,
under **Receipt scans**. It is a read: there is no way to reset a counter or to buy extra scans, for
anybody.

## Photos are shrunk before they are uploaded

A photo taken on a phone is routinely 3-8 MB, and on an iPhone it is usually HEIC - a format most browsers
cannot even display. So when you attach a **photo** to a purchase (on Add Purchase, on Edit purchase, or with
**Add document** on the Purchases list) or to an **operating expense**, your browser prepares it before it
leaves your device:

- A photo longer than 2000 px on its longest side is scaled down to 2000 px and saved as a JPEG. A receipt
  stays easy to read, and a 4 MB photo typically becomes about half a megabyte.
- A photo taken sideways is uploaded the right way up: the camera's own orientation flag is applied.
- An **iPhone HEIC** photo is converted to JPEG where your browser can read HEIC (Safari can; Chrome and
  Firefox cannot). Where it cannot, the original HEIC is uploaded exactly as it is - it is still an accepted
  file, and nothing stops you attaching it.
- **PDFs are never touched**, and neither is an image that is already small (under 1 MB and within 2000 px).
  Nothing is uploaded that is *larger* than what you chose: if shrinking would not help, your own file is sent.
- The size shown beside the file name, what is stored, and what counts against your plan's
  [attachment storage](#attachment-storage) are all the file that was actually uploaded.
- Preparing a photo takes a moment, during which the form says **Preparing photo…** and Save waits for it, so
  a purchase or an expense is never saved without the receipt you attached.

Nothing about the server's rules changed: an attachment is still an image or a PDF of up to 10 MB, and the
server decides, exactly as before.

## Receiving a supplier order: keep it open, or complete it

**Receive / Create Purchase** on the Supplier Orders page opens Add Purchase with the order's outstanding
lines prefilled, exactly as before. Suppliers do not always send everything they were ordered, though, and an
order you record a short final delivery against used to stay **Partially received** until you cancelled it
separately — which said the wrong thing, because the goods that *did* arrive were delivered and recorded.

So when you press **Add Purchase** on a purchase that came from a supplier order, and the order would still
be short of something afterwards, the application asks what should happen to the remainder before it saves
anything:

- **Keep order open** — the safe default, and the behaviour saving the purchase has always had. The order
  stays **Partially received**, and the quantities that have not arrived stay on order: they still count
  towards the restock target, so the products do not ask to be ordered again.
- **Complete order** — nothing more is expected. The purchase is saved and the order is closed in the same
  step, with the status **Completed — partially delivered**.
- **Back to purchase** — closes the question and saves nothing. Everything you entered — the document, the
  title, every line, the charges and the classifications — is still on the form.

The dialog lists the affected products with what was ordered, what had already been received, what this
purchase delivers and what would be left outstanding, each in the unit the product is ordered in. Those
figures come from the server, which projects your entered lines against the order's own stored receipts using
the same allocation it will use when it saves — the page does not work them out itself.

**What completing an order does, and what it deliberately does not.**

- It records **only what actually arrived**. The quantities that never came create no stock, no cost, no
  weighted-average change, no GST and no purchase amount of any kind. Nothing on the order is rewritten to
  make it add up, and a line this purchase left out entirely is closed at the zero that really arrived.
- The order keeps its **ordered quantities, its real receipts and its purchase links** as history, with the
  undelivered balance readable beside them, and records who completed it and when. It is **not** relabelled
  **Cancelled** (goods really were delivered) and **not** relabelled **Received** (part of it never came).
- The closed balance stops being **on order**. It no longer counts towards a restock target, so the products
  on it start asking to be ordered again — which is the point: nobody is sending them.
- A completed order accepts **no further receipts**, is no longer listed among the open orders, and cannot be
  cancelled. Reopening one is not supported.
- Because the order was closed on that purchase's receipts, **that purchase can no longer be edited or
  deleted**. Both are refused with a message naming the order, rather than silently reopening it or leaving
  it recording a delivery no purchase holds.

**A fully received order is unchanged.** If your purchase receives everything still outstanding, nothing is
asked and the order becomes **Received** as it always did. A purchase that is not linked to an order is
unchanged too.

**If the order changed while you were deciding** — somebody else recorded another receipt, or cancelled or
completed it — the save is refused, **nothing at all is stored** (not the purchase, not its stock, not the
order's status), and the page asks you to reload the order and review the outstanding quantities with your
entered purchase still on screen. The same applies if the save fails for any other reason: nothing ever
reports an order as completed unless the server stored it.

## Products and categories

The catalogue is the business's own. A business with no sales provider connected creates and
maintains every product and category itself, and a business with one keeps the fields its provider
does not manage.

- **Create a product** with `POST /api/products`, and a **category** with `POST /api/categories`.
  Both answer the created record with its new id. A product needs a name and a **unit label**; a
  category needs a name,
  unique within the business (compared without case, so
  "Drinks" and "drinks" are the same category). Creating a product with an opening quantity records
  the initial restock movement it always did, at the optional initial unit **cost**.
- **Length limits** (issue #1286). A product's name may be up to 200 characters, its SKU and unit
  label 100 and its description 2,000; a category's name 200 and its description 2,000 (measured
  without the spaces around them). The form's fields stop at those lengths, and the API refuses a
  longer value with `400` and a message naming the field and the limit, saving nothing. A product or
  category saved before these limits with a longer value keeps it, and can still be edited and saved
  with other fields changed; only a new over-long value is refused.
- **Create a product from a catalogue suggestion, and have its supplier prices tracked from the
  start** (issue #1051). `POST /api/products` takes two optional extras: `selectedMasterProductId` —
  one of the shared catalogue products the lookup `GET /api/products/master-product-suggestions`
  answered (issue #1049) — and `trackSupplierPrices`, which is `true` unless you say otherwise. With
  a selection the server creates the product **and** records that it is that catalogue product, so
  its supplier prices are tracked straight away without waiting for the matcher or a Super Admin:
  the product's **Track supplier prices** panel shows it as **Matched**, naming the catalogue
  product. `trackSupplierPrices: false` is the opt-out — the selection is ignored and you get the
  ordinary unlinked, untracked product, because the link *is* the tracking request.
  **The Name and the unit label have to be the ones the suggestion filled in.** The server recomputes
  them from the catalogue product as it stands at that moment and links only when what you submitted
  still matches, apart from spacing and capitals. If it does not, nothing is created at all and the
  create is refused with `409` and a code to act on: `master_product_unavailable` (the catalogue
  product is gone), `master_product_changed` (you edited the Name or unit label, or the catalogue was
  corrected since you looked it up) or `master_product_refused` (a Super Admin has ruled that pairing
  out). Choose the product again to fill both values in afresh, or create the product with no
  selection. A request that sends neither extra behaves exactly as it always did. **A Super Admin can
  see that match and undo it** — it is listed on their review page as a match the business made
  itself, and undoing it returns the product to awaiting a match and changes nothing else about it
  (see [Super Admin supplier price review](#super-admin-supplier-price-review)). The **New Product**
  form that offers the picker is the next bullet; this is the API behind it.
- **Pick the product from the shared catalogue as you type its Name** (issue #1052). On
  **Products → New Product** the **Name** field suggests products from the shared supplier
  catalogue. Type at least two characters and the matches appear a moment later, each shown as its
  brand, name and size — "CC's Tasty Cheese Corn Chips · 45 g" beside
  "CC's Tasty Cheese Corn Chips · 175 g", so two sizes of one product are never confused. Arrow keys
  move through the list, **Enter** takes the highlighted one, **Escape** closes it, and on a phone
  you tap the row. While a search is in flight the list says so, and it says when nothing in the
  catalogue matches what you typed or when there is more to find than it is showing. **The list
  always belongs to the text in the box now**: change the Name and the matches for what you had
  typed before are gone at once, so you can never pick a product that matched something you have
  already changed, and clearing the field closes the list for good rather than letting a slow search
  reopen it.
  **The Name is still your own text.** Nothing is filled in by typing or by leaving the field: a
  product the catalogue does not have is typed exactly as it always was, and if the catalogue cannot
  be searched at all the field says so and nothing is blocked — you still type the name and create
  the product.
  Taking a suggestion fills in **Name** and **Unit Label** from the catalogue and shows a note that
  this product's supplier prices will be tracked from the moment it is created, with a ticked
  **Track supplier prices for this product** box beside it. Untick that box and the product is
  created as an ordinary unlinked, untracked product — see
  [Track supplier prices on a product](#track-supplier-prices-on-a-product) for switching it on
  later.
  **Edit either value away from what the suggestion filled in and the link is dropped** — spacing
  and capitals aside, so `45G` is still `45g` but `45 g` is a different size. The product is then
  created with the name you typed and no link at all, because the link rests on the product being the
  one the catalogue described; typing the catalogue's wording back by hand does not bring the link
  back. Pick a suggestion again to start over, which refills both values. Every other field — SKU,
  category, opening stock, the reorder settings and the GST rule — leaves the selection alone.
  If the server refuses the link when you press **Create Product** — the catalogue product was
  corrected or removed since you looked it up, or a Super Admin has ruled that pairing out —
  **nothing at all is created**. The refusal is shown in the server's own words with two buttons:
  **Choose again**, which clears the selection so you can pick the product afresh, and **Create
  without link**, which creates the product exactly as you typed it with no catalogue link.
  **Editing** a product keeps its plain Name box: linking an existing product is not done here.
  Screenshots at both widths:
  [the list, 1440px](docs/screenshots/issue-1052/suggestions-open-1440px.png),
  [the list, 390px](docs/screenshots/issue-1052/suggestions-open-390px.png),
  [a taken suggestion, 1440px](docs/screenshots/issue-1052/selection-tracking-1440px.png) and
  [a taken suggestion, 390px](docs/screenshots/issue-1052/selection-tracking-390px.png).
- **Unit Label is required** (issue #895). It is what a quantity of this product is counted in — a
  bag, a can, a bottle — and every product you create or edit by hand has one. **Products → New
  Product** and **Products → Edit Product** mark the field with `*`, refuse to save while it is
  empty or only spaces, and say "Unit label is required." beside it; what is saved is the label
  trimmed. New Product starts with the field **empty** (it used to say `unit`), so you type the
  label the product is counted in; saving without one is refused. **A product from before this rule, with no label stored, opens Edit
  Product with the field empty** rather than with `unit` filled in for you: you choose the label it
  should have, and nothing was changed or filled in behind you. `POST /api/products` refuses a
  missing label with `400` and that same sentence, and saves nothing. `PUT /api/products/{id}`
  refuses one **only when the product's stored label is not blank** — no request can erase a label —
  while a product whose stored label is already blank is still accepted with none, so the Products
  list's **Deactivate** and **Reactivate** (which send the whole product back) keep working for
  those older products. Imported products are unaffected: the catalogue import gives a product it
  creates the `unit` default and leaves a linked product's own label alone, and no label is
  backfilled anywhere. **One feature does require a real label**: supplier price tracking cannot be
  switched on for a product whose label is blank or is still that `unit` default, because the label
  is half of what is searched for at a supplier — see
  [Track supplier prices on a product](#track-supplier-prices-on-a-product).
- **New Product is read down in titled sections** (issue #892). **Products → New Product** groups
  its fields under **Product details** — Name beside SKU, Category beside Unit Label, Description
  across the row below them, and then the compact **Active product** checkbox — **Opening
  inventory** (Opening Stock beside Initial Unit Cost) and **Reordering** (Low Stock Threshold
  beside Restock To, with the same hints and the same "Restock To must be greater than or equal to
  the Low Stock Threshold" message). Each section is one column on a narrow screen and two columns
  from a medium one, and the controls in a row start at the same height, so a field's help text no
  longer pushes the control beside it to the bottom of the row. **GST rule** is the last choice the
  page asks for and the single **Create Product** / **Cancel** row is below it, by reading and by
  Tab alike — so the rule is chosen before the product is created. Nothing else changed: the same
  fields, values, defaults, labels and validation, the same category picker, the same
  support-session restriction, and the same two writes described next. **Editing** a product keeps
  its existing layout, because a provider-managed name and category are locked there.
- **A new product with opening stock needs its Initial Unit Cost** (issue #1238). In **Opening
  inventory**, as soon as **Opening Stock** is above zero, **Initial Unit Cost** is required: the
  field is marked with a `*`, **Create product** stays unavailable until it is filled, and the server
  refuses the create with the same sentence. Enter **0** if the stock cost nothing — zero is an
  answer, and it is accepted. Leave **Opening Stock** at zero and the cost stays optional, exactly as
  before. The reason is that opening stock is recorded as a costed stock movement: a movement with no
  cost cannot be replayed, so a product created that way could not afterwards be refilled, adjusted,
  counted or purchased at all. Nothing about **Editing** a product changes — the Opening inventory
  section only appears while creating one.
- **Choose the new product's GST rule while creating it** (issue #829). **Products → New Product**
  offers the same **GST rule** picker the edit page does — **Taxable**, **GST-free** or **No rule**,
  with the same meanings and the same help. The rule is its own resource, so creating a product with
  one is two writes: `POST /api/products`, then `PUT /api/products/{id}/gst-rule` on the id the
  create answered. **No rule** needs no second write, because a new product already carries no rule.
  If the rule write fails the page says exactly that — "The product was created, but its GST rule
  was not saved." — keeps the product that now exists along with the rule you chose, and offers
  **Save GST rule** beside the picker, which retries the rule alone with the choice on screen now.
  **Create Product** is gone from the row below at that point, so there is no way to create a
  second product; a create
  whose rule was not stored is never reported as finished, and you can also leave the page and set
  the rule later by editing the product.
  Choosing the rule here classifies no purchase and is not retroactive — see
  [Product and supplier GST rules](#product-and-supplier-gst-rules).
- **Find a category, or create a missing one, without leaving New Product** (issue #830). The
  **Category** field on **Products → New Product** is a search box over this business's existing
  categories instead of a dropdown: type and the list narrows, ignoring case ("dri" and "DRI" both
  find "Drinks"), and **No category** is still there, because a product's category is optional. What
  is saved is always the category you picked, never the text you typed — dismiss the list with
  Escape and the box goes back to the current selection. Arrow keys move through the list, Enter
  takes the highlighted entry.
  If the name you typed is not one of your categories, the list offers one extra entry,
  **Create category “…”**, labelled with that exact name. Nothing is created by typing it or by
  leaving the field: you have to choose that entry. It creates the category through the same
  `POST /api/categories` the **Categories** page uses, with the same name rules and the same
  permission, and then selects it and adds it to the list — you stay on the form with every other
  field, and the GST rule you chose, exactly as you left them. Pressing it twice while it is working
  creates one category, not two. If it is refused — most often because the name already exists, which
  is what happens when somebody created it in the meantime — the message from the server is shown as
  it worded it, your typed name stays, the list is re-read so you can simply pick the category that
  now exists, and nothing else on the form is changed. If your categories could not be read at all,
  the field says so and offers **Retry**: until that succeeds there is nothing to search and no
  **Create category** entry, because a list nobody could read cannot say whether the name you typed
  is already one of your categories — you can still save the product without a category and set it
  later. **Editing** a product keeps its existing category dropdown, because a category the provider
  manages is locked there.
- **Edit a product** with `PUT /api/products/{id}`, which now accepts its **name and
  category** as well as the SKU, description, unit, low-stock threshold, restock target
  and active flag. The unit label may not be blanked — see **Unit Label is required** above for the
  one case a blank one is still accepted. There is no supplier among them — see
  [A product carries no supplier](#a-product-carries-no-supplier) — and no selling price either —
  see [A product carries no selling price](#a-product-carries-no-selling-price). **Edit a category**
  with `PUT /api/categories/{id}`.
- **Which fields a provider manages.** For a product the provider's catalogue names, its **name and
  category** come from the provider and are refused with a message naming the provider if you try to
  change them — the next catalogue import would overwrite the local value. **Every other local
  field stays editable.** For a category the provider named, its **name** is managed the
  same way and its description stays editable. Every product and category response says which of
  its fields are managed, in `providerManagedFields`, so a screen can lock exactly those inputs.
- **The Products and Categories screens use all of this** (issue #737, with the Products list
  actions as issue #825 left them, laid out since issue #1093 as described in
  [The All Products page](#the-all-products-page)). **Products → New product** sits in the All Products
  search/filter toolbar, to the right of search, Category, Status and More actions, and **Categories → New
  Category** creates a record this business maintains itself. (New Product is on All Products only —
  it is not in the shared Products header, so Needs Ordering, which orders products that already
  exist, no longer offers it.) **Needs Ordering → Mark as ordered** sits the same way, in that
  page's own search/filter toolbar to the right of search, Category and Reset (issue #832) — it used
  to sit in its own row below the toolbar. **Set GST rule in bulk** is in that same All Products
  toolbar's **More actions** menu (issue #1076; moved into the menu by issue #1093), and is left out while a support session is active, the
  way New Product is; see
  [Product and supplier GST rules](#product-and-supplier-gst-rules). **Import products** is the other item in **More actions**
  (issue #875) for a member who holds `Imports.Run` while Nayax is usable and no support
  session is active — it opens the catalogue import's own page, **Products → Import products**
  (`/products/import`, issue #888), rather than being a second entry point with its own behaviour.
  **A catalogue read Nayax has refused hides it even while the connection is usable.** A
  `PendingPermissions` connection is usable precisely because the Nayax account may have granted some
  reads and refused others, so the button asks about the catalogue read itself as well: once that
  read is known to be refused there is no import to offer, and the button is left out rather than
  shown disabled. A permission nothing has stated yet — the ordinary state of a fresh session —
  still shows it, because an unread permission is not a refusal; that is the same fail-open
  convention the rest of the shared provider-availability signal uses.
  Editing a product the provider manages shows its name and category read-only with a note naming
  the provider ("Name and category are managed by Nayax and cannot be edited here."); its price and
  every other local field stay editable in the same form. A provider-managed category's name is
  locked the same way in **Categories**, which also gained its own inline create/rename form — the
  "Categories are managed from the product import and are read-only here" notice is gone along with
  the blanket lock the product form used to put on price. **Delete** is offered only where the API
  says it is allowed: the catalogue listing answers `canDelete` for every product, with the
  `deletionRefusal` the delete itself would give when it is `false`, so **Products** renders
  **Delete** only for a product the server would actually delete. For every other product the row
  simply offers no Delete, and **why** is shown once, on that product's **Edit Product** page: a
  light-red notice directly under the page header carrying the server's refusal word for word — the
  provider's ("This product is managed by Nayax and cannot be deleted…") or the history's ("…its
  history refers to it (2 stock movements, 1 sale)…"), or "This product cannot be deleted." when the
  response carries no wording. The notice is informational; it changes nothing on the form and is
  shown for an active and a deactivated product alike. Every **active** product's row menu (the ⋮
  button beside **Adjust stock**, issue #1093) offers
  **Deactivate** instead — above Delete where a delete is possible, and alone where it is not —
  which asks you to confirm ("Deactivate 'Fanta 375ml'? It will be hidden from the working catalogue
  and the reorder alerts, keeps its history, stock and costs, and can be reactivated at any time.") and
  then writes the ordinary product update with `isActive: false`. The **Status** badge deactivates
  through that same confirmation; reactivating a deactivated product stays one click, and a
  deactivated product's row menu offers **Reactivate** in that same place instead of Deactivate (issue
  #900), reusing the Status badge's own one-click activation write rather than a new endpoint. A
  failed reactivation leaves the product deactivated and shows the server's own refusal, the same
  way a failed deactivation does - the two controls share the one write and its error reporting.
  That `canDelete` answer is **advisory**: it is as
  fresh as the last fetch, the delete counts again inside its own transaction, and a refusal for a
  product the screen had offered is still shown as the server worded it. A **category** has no such
  answer published and no retirement flag at all, so **Categories** attempts every delete and shows
  the server's refusal, which names how many products use the category. **Products** also has a
  **Status** filter — **Only active** (the default, the working catalogue) or **All**
  (`includeRetired=true`) — so a product just deactivated stays reachable to **Reactivate** instead of
  disappearing from the only list that can flip it back (issue #791) — the Admin costing-repair and
  AVCO-transition tools and the stock-history product filter still call the endpoint without it and
  are unaffected by this change. The **Status** column itself is shown only under **All**: under
  **Only active**, every row would say "Active" anyway, so the column (and a sort on it) is hidden
  instead, and switching back to **Only active** clears a Status sort rather than leaving it pointed
  at a hidden column (issue #828). Which products have supplier prices tracked, and where each one
  has got to, is shown in the **Cheapest supplier** column rather than a separate one (issue #1022);
  the full set of statuses, including **Matched automatically** and **Paused**, stays on the
  product's own Edit page — see
  [Track supplier prices on a product](#track-supplier-prices-on-a-product).
- **Deleting keeps history.** A product is deleted only while nothing refers to it. If it has stock
  movements, purchase lines, supplier order lines, sales, machine stock counts or costing records,
  the delete is refused with what is in the way and nothing is written — deleting it would erase
  inventory and financial history. **Deactivate it instead**: a deactivated product keeps all of its
  history and can be reactivated at any time. A product the provider manages is not deleted either,
  because the next import would create it again. **The catalogue read says so in advance**:
  `GET /api/products` and `GET /api/products/{id}` answer `canDelete` for each product, and the
  refusal in `deletionRefusal` when it is `false`, so a client offers a delete only where one is
  possible. It is advisory — the delete decides again inside its own transaction, and a client still
  has to show a `409` it did not expect. The reorder listing (`lowStockOnly=true`) and the product
  snapshots nested in other resources answer neither key, and an absent `canDelete` is not
  permission.
- **A deactivated product is out of the product lists.** `GET /api/products` answers the catalogue
  you work from, so a deactivated product is not in it, is not offered in a product picker, and
  stays out of the reorder alerts and the Pick List — it must not be purchased from, counted,
  picked or refilled. Nothing about it is lost: it is still answered by
  `GET /api/products/{id}`, every stock movement, purchase, sale and count that names it is
  untouched, `GET /api/products?includeRetired=true` lists it with the rest of the catalogue, and
  putting `isActive: true` back reactivates it.
- **The Products page passes `includeRetired=true` through its Show retired filter** (issue #737),
  so a deactivated product can be found again and reactivated from the screen. The Admin
  costing-repair and AVCO-transition tools and the stock-history product filter still call the
  endpoint without it and show active products only — picking up `includeRetired` there is unrelated
  follow-up work, not part of this change.
- **Searching All Products or Needs Ordering by name or SKU ignores letter case** (issue #827), so
  "cola", "COLA" and "Cola" all find a product named "Coca Cola".
- **A category products use is not deleted.** The refusal says how many products use it; move them
  to another category first, otherwise they would be left with no category at all.
- **A category that comes from Nayax cannot be deleted either** (issue #1026), the same way its name
  cannot be edited: the local catalogue would otherwise drift from the provider's. The Categories
  page shows no **Delete** button for such a category, and the API refuses the delete outright if
  it is attempted anyway — before the "used by products" check, so this refusal wins when both
  apply.
- **Importing the Nayax catalogue is a review you decide, entry by entry** (issue #739), **and it
  has its own page: Products → Import products** (`/products/import`, issue #888). The sidebar's
  **Inventory → Import products** entry goes there, for every business that may run imports with a
  usable Nayax connection, and so does **Products (All Products) →
  Import products** (issue #875) when the signed-in member may run imports, Nayax is usable, no
  support session is active, and Nayax has not refused this application permission to read the
  catalogue — a refused catalogue read hides that button even though the connection itself is usable
  (`PendingPermissions` is a usable status), while a permission nothing has stated yet still offers
  it. Admin → Imports no longer links to it (removed at the owner's request, 17 November 2026); the
  review itself used to be a panel at the bottom of Admin → Imports, and
  closing it now returns you to Products. It is no longer refused for a business
  that keeps its own products (it was, until this change, because the old import recognised a product
  only by Nayax's own id and would have created a duplicate of each of yours), and there is no
  longer a direct import that writes Nayax's catalogue straight through: nothing is written until you
  press Apply, and every row the import writes is a row you decided about. See
  [Connecting Nayax when you already have products](#connecting-nayax-when-you-already-have-products)
  below for the walk-through.
- **Which fields Nayax manages once a row is linked.** A product: its **name** and its **category**.
  A category: its **name**. Those become read-only on the Products and Categories screens and are
  updated automatically by every later review, which lists each such change rather than asking about
  it. Everything else stays yours — the **price** (you decide per product whether to keep yours or
  take Nayax's), the SKU, the **unit/volume**, the low-stock threshold, the restock
  target, the active flag and all of your stock, costing and history. Nayax publishes no unit or
  volume label at all, so the review never proposes one.

## Track supplier prices on a product

You choose which of your products should have their prices checked at the suppliers in the shared
price catalogue, and you can see whether each one has been matched yet. Nothing is checked for a
product you have not switched on.

- **Products → edit a product → Track supplier prices.** One switch. Turning it on asks for this
  product's prices; turning it off withdraws the request. It saves on its own, separately from the
  rest of the product form, because it is not a catalogue field — the same way the **GST rule**
  panel beside it saves.
- **A product is searched for by its own name and unit label** — "Coca-Cola Classic" and "375mL".
  Those two values are copied when you switch tracking on, so what is searched for is what you were
  shown rather than something that changes under you later.
- **A real unit label is required** (see **Unit Label is required** under
  [Products and categories](#products-and-categories)). A product whose label is blank, or is still
  the generic `unit` every imported product starts with, cannot be switched on: the switch is
  unavailable and says so — *"Supplier prices are searched for by the product's name and unit label,
  so this product needs a real unit label such as "375mL" before tracking can be turned on."*
  Give the product its real label on the same form, save, and the switch becomes available. This
  changes nothing about what a product may be saved with; it is only a condition for tracking it.
- **What the status means.** Under the switch, a tracked product shows one of five states, and each
  is an answer rather than a stage:
  - **Awaiting match** — the request is recorded and nothing has matched it yet.
  - **Matched automatically, awaiting check** — the matcher chose a catalogue product and nobody has
    reviewed that choice. The product it chose is named beside it, with its size.
  - **Matched** — the match is settled. The catalogue product's name and size are named beside it.
  - **Not found** — it was looked for and nothing in the catalogue describes it. A real answer, which
    is why it is not searched for again every run.
  - **Paused - this product cannot be searched for** — the product's own name or unit label can no
    longer be searched for, usually because the unit label was replaced by the generic `unit`.
    Nothing is searched for it, it is matched to nothing, and the same sentence about a real unit
    label is shown under it saying how to resume. Give the product a real unit label again and it
    goes back to **awaiting match**.
  Only the catalogue product's **name and size** are ever shown — nothing about which suppliers
  stock it, what it costs, or any other business.
- **Renaming or relabelling the product.** While a product is still **awaiting a match**, editing its
  name or unit label updates what is searched for. For a product that is already **matched**,
  changing its **unit label** puts it back to **awaiting a match** with the new text — a 375 ml can
  that became a 1.25 l bottle is not the same product — while a **name-only** change keeps the match.
  A **not found** product is left as it is.
- **Taking a product's unit label away pauses its tracking; it never prices the old size.** If you
  replace a tracked product's unit label with the generic `unit`, the edit is still saved — tracking
  never stops you editing a product — but its tracking goes to **Paused**: any match it had is
  dropped, so no supplier's price for the old size is shown as this product's, and nothing is
  searched for it in the meantime. Giving it a real unit label again starts it off from the product's
  current name and label; it waits for a match afresh rather than returning to the match it had,
  because that match was made on the size you changed.
- **Turning it off removes only your request.** The shared catalogue of products, supplier listings
  and prices is untouched, and so is every other business's. You can switch it back on at any time.
- **Nobody sees anybody else's choices.** A business cannot see which products another business
  tracks, and the shared catalogue records no business at all — a product is looked up once for
  everybody, which is the whole point of sharing it.
- **Products → All Products** shows which of your products are tracked and where each one has got to
  through its **Cheapest supplier** column (issue #1022); the finer distinctions it does not carry —
  **Matched automatically** versus **Matched**, and **Awaiting match** versus **Paused** — stay on
  each product's own **Edit** page. There is no way to switch many products on at once.
- **What the prices look like once a product is matched** is on **Products → Needs Ordering**,
  **Products → All Products** and the Dashboard's **Reorder priorities**, in the **Cheapest
  supplier** column — see
  [The cheapest supplier, on Needs Ordering](#the-cheapest-supplier-on-needs-ordering).
- **New Product** has no switch — there is no product yet to track. The form says so, and the switch
  is on that product's **Edit** page once it exists. **A product created from a catalogue suggestion
  is the one exception, and it is not the switch** (issue #1051): the create itself can record which
  catalogue product the new product is, so it arrives **Matched** instead of awaiting a match, and
  its prices are tracked from the start. That happens only while the Name and unit label are still
  the ones the suggestion filled in, only on the create, and never for a product that already exists
  — see **Create a product from a catalogue suggestion** and **Pick the product from the shared
  catalogue as you type its Name** under [Products and categories](#products-and-categories). The
  New Product form says that beside the suggestion you took, with a ticked box you can untick to
  create the product unlinked and untracked instead (issue #1052); it is not this switch, and the
  switch is still only on an existing product's **Edit** page. Turning the product's switch off afterwards
  withdraws the request like any other, and a Super Admin sees that match in their own review list
  and can undo it — which returns the product to awaiting a match, with its stock, cost and
  everything else about it untouched; see
  [Super Admin supplier price review](#super-admin-supplier-price-review).
- **Who may use it.** The same permission that edits a product (`Inventory.Operate`); no new
  permission is involved. It is unavailable while you are looking at a business in read-only support
  view, and while a Super Admin is previewing a role, like every other write in those states.
- **It works on every plan, and the prices it leads to are a Starter feature.** The switch and its
  status are available whatever the business's
  [plan](#business-plans-free-starter-and-pro) says: you can turn tracking on and off on Free, and
  the setting is kept if the plan changes — nothing clears it on a downgrade. What a plan decides is
  whether the **prices** are shown (the column below) and whether the daily collection is run for
  your product: a product only Free businesses track is not looked up at the suppliers, while a
  product you and a Starter or Pro business both track still is. Turn the plan back on and the
  prices come back with it, from the request you had already made.

## The cheapest supplier, on Needs Ordering

Once a product's prices are being tracked and the catalogue has matched it, **Products → Needs
Ordering** shows what your own suppliers charge for it. The column is called **Cheapest supplier**,
it sits after the purchase-cost columns, and a row reads like `JB Metro $0.95/unit inc GST
(special)`. These are prices observed on suppliers' own pages as purchasing guidance — they are
**not** costs you have paid, they never change a purchase, a cost, an inventory value or any report,
and what you actually paid stays in the **Last purchase** and **Cheapest purchase** columns beside
them. **Products → All Products** (issue #940) and the Dashboard's **Reorder priorities** carry the
same column, cell and popup — everything below applies to all three.

- **Clicking the cell opens a popup listing every one of your suppliers**, cheapest first — for
  example `JB Metro $0.95/unit (24 pack $22.70, special) · Coles $1.27/unit · Woolworths: no match`.
  Each row shows the pack size and pack price, the unit price **on both GST bases**, whether it is a
  special, what the supplier said about stock, when it was last checked, and a link that opens that
  supplier's own page for the product in a new tab. **Last checked** is shown on your business's own
  clock, in the time zone set in Admin → Business settings, not in whatever zone the computer you
  are using happens to be in; a listing nobody has checked yet says **Never**.
- **The popup is a real dialog, so the page behind it waits.** While it is open, the rest of the page
  cannot be clicked or tabbed into: **Tab** and **Shift+Tab** cycle through the popup's own links and
  buttons and stay there. **Escape**, clicking outside the panel and **Close** all close it, and the
  keyboard goes back to the cell you opened it from.
- **The comparison states its own scope and limits, visibly, above the table** (issue #1183), so
  "Lowest unit price" — the badge wording that replaced "Cheapest" — is never read as a guarantee
  across the whole market: "Check before buying: Prices and availability may change and can vary by
  location, membership or promotion. Comparisons use recorded unit prices from supported suppliers
  and exclude delivery and additional fees. Confirm the product, pack size and final total on the
  supplier's website before purchasing." The badge itself is explained once, beside the table's
  existing observed-prices note, rather than repeated on every row that carries it: "Lowest recorded
  unit price among the eligible offers shown, excluding delivery and additional fees. Check the
  supplier's final price before buying." The wording changes nothing about which supplier wins: the
  same offers are ranked in the same order, a tie still badges every tied offer, and an offer the
  comparison ruled out is still shown with its reason and still takes no badge — even when its unit
  price is lower. Desktop and mobile evidence:
  [`docs/screenshots/issue-1183/`](docs/screenshots/issue-1183/).
- **The price you are compared on follows your GST registration.** A GST-registered business is
  shown and compared on **ex-GST** prices, because that is what it really pays for a can; a business
  that is not registered is shown the price it hands over, **inc-GST**. Both figures are in the
  popup either way, and the cheapest supplier is always the smallest number you are shown.
- **Which suppliers take part.** Your own suppliers that came from the platform's supplier list and
  that you have not marked **Not used** (see [Suppliers from the platform
  list](#suppliers-from-the-platform-list)). A supplier you typed in yourself has no catalogue
  listings to compare, and a **Not used** supplier is one you have said you do not buy from.
- **A supplier that is listed with no price is still listed, and says why.** "No match" is a
  supplier that does not list the product at all, "Not checked yet" is a listing nobody has read a
  price from, and an offer that cannot be compared says the one reason — out of stock, the special
  has ended, the pack size is not published, the match is not confirmed, the GST rate is unknown, the
  price search has been stopped for that supplier, or the last check is too old. A price that is not
  known is never shown as `$0.00`.
- **How long a price counts as current is that supplier's own search schedule.** A price stays
  comparable until the supplier's next scheduled search has had its chance, and reads as too old only
  when that search did not refresh it: a supplier searched on Wednesdays and Sundays keeps a Wednesday
  price until Monday morning, and one searched every second Saturday keeps its price for the
  fortnight.
- **The cell itself is an answer, not a blank.** It says **Not tracked** for a product you have not
  switched on, **Awaiting match** while nothing has matched it, **No match found** when it was
  looked for and nothing described it, **No eligible price** when no offer could be compared,
  **Loading** while the prices are being read, and **Unavailable** if that read fails — the rest of
  the page still works, and a Retry sits above the table. When the match was made automatically and
  nobody has checked it, the popup says **Matched automatically**.
- **Who may see it.** The same permission that opens the dashboard (`Dashboard.View`), which every
  role holds — these are suppliers' published prices rather than your own financial figures. The
  column reads as **Unavailable** while a Super Admin is looking at your business in read-only
  support view, which is read-only and asks for nothing.
- **And which plan.** Supplier price comparisons are a **Starter** feature (see
  [Business plans](#business-plans-free-starter-and-pro)). While plans are being enforced, a Free
  business is refused this one read and the column reads as unavailable; everything else on the
  page, including **Last purchase** and **Cheapest purchase**, which are your own purchase history,
  is unaffected. Nothing you have tracked is lost, and the column fills in again as soon as the plan
  includes it.
- **Same column, same answer, everywhere it appears.** One endpoint and one component serve it, so
  the Dashboard's Reorder priorities and **Products → All Products** (issue #940) cannot ever
  disagree with Needs Ordering about which supplier is cheapest. On All Products it sits after the
  Last/Cheapest purchase fields, with one request for every listed product (not per page) — the
  same batching, failure message and Retry described above, and no sort of its own. All Products
  lays the same answer out as a unit price with its GST basis, the supplier (or tied suppliers)
  beneath and a **Special** badge, with a direct **View ↗** link beside each cheapest supplier that
  has a recorded product page - opening that supplier's own page in a new tab, named with the
  supplier when offers are tied, and simply absent where a supplier has none (issue #1098) - and
  **Compare (N)** still opening the same supplier comparison every page shares (issue #1093).

## The All Products page

**Products → All products** (issue #1093) is one card: a toolbar, the product table (compact
cards on a phone) and a pager. Everything on it uses data and permissions the page already had.

- **Table columns** are Product (name, linking to Edit Product, with the SKU beneath), Category,
  **Storage stock** (storage only, no unit; low and zero stock keep their colours), Average cost,
  **Last purchase** and **Cheapest purchase** (issue #1098: each your own recorded price, its
  supplier and the purchase date), Cheapest supplier and Actions. Last and Cheapest purchase are
  always shown to a role that may see purchase costs - there is no Columns control left to turn
  them on or off, and no hidden preference can suppress either - and a product with no history
  shows `—`, never `$0.00`.
- **Cheapest supplier** shows the comparable unit price with the GST basis the server put it on,
  the supplier beneath (tied suppliers together, with a **Tied** badge) and **Special** when the
  supplier says so, each with its own direct **View ↗** link where the server recorded that
  offer's product page (issue #1098) - opening it in a new tab rather than the comparison, named
  with the supplier when offers are tied, and simply absent where a supplier has no recorded page.
  *Not tracked*, *No match found*, *Awaiting match*, *No current offers*, a **Stale price** with
  when it was last checked, *Loading* and *Unavailable* (with the existing Retry above the table)
  stay separate answers and carry no View link. What these prices are, and that a supplier's stock
  may differ, is said once in the column heading's help button rather than on every row.
  **Compare (N)** opens the supplier comparison: Supplier, Pack size, Pack price, Unit price,
  Status & freshness and Link, with anything a supplier did not publish shown as `—`.
- **Actions**: **Adjust stock** is on every row; the row's ⋮ menu holds Deactivate or Reactivate,
  and Delete where the server allows it, with the same confirmations as before.
- **Toolbar**: search by name or SKU (with a clear button), Category, Status, **Clear filters** (shown
  only while a filter differs from its default), **More actions** (Import products and Set
  GST rule in bulk, on their existing permissions) and **New product**.
- **Selecting products and Bulk edit reorder settings** (issue #1407). A checkbox on every row (or
  card, on a phone), plus a **select all** checkbox that selects or clears every active product
  matching your current search, category and status filter - only an active product can be
  selected. The selection shows its own count and a **Clear selection** button once anything is
  checked, and it survives paging, sorting and a filter change until you clear it or finish a bulk
  edit. **Bulk edit reorder settings** is enabled once at least one product is selected (and offered
  up to 500 at a time - select fewer to continue past that); it opens a dialog listing every
  selected product with its name, current Low Stock Threshold and current Restock To beside
  editable proposed values. A common Low Stock Threshold and a common Restock To, each with
  **Apply to selected rows**, fill every row still checked inside the dialog at once - leaving a
  blank common field untouched on each row. Every row is validated as you type with the same rule
  as Edit Product (no negatives, Restock To at least the threshold; a blank cell is always an error,
  never zero), a row can be unchecked to leave it out, and "N products will change" always matches
  what **Apply changes** would actually send. Nothing is written until you confirm; on success a
  toast reports how many products changed and the list shows the new values; if a product's
  settings changed since you read them, the draft is kept and that row is marked with its new
  current values to review before trying again; any other failure also keeps the draft and shows
  the server's own message. **Copy for AI chat** and **Paste recommendations** (issue #1408) let
  you hand the dialog's reorder settings to any chat or spreadsheet and bring a reply back, with no
  AI service called by Restockroo itself. Copy for AI chat puts a short instruction line and a
  tab-separated table - the header `Product ID`, `Product name`, `Low Stock Threshold`,
  `Restock To`, then one row per selected product with its *current* settings (a tab or line break
  inside a name becomes a space) - on the clipboard, or, if the clipboard refuses the write, in a
  read-only text box with its own **Select all** button. Paste recommendations reads the clipboard,
  or accepts the same text pasted into a text box when the clipboard refuses the read; it accepts
  the four columns with or without the header, in any order, and for any subset of the selected
  products. Every row is matched to a product by its Product ID alone, never by name, and a
  malformed row, a non-numeric or negative value, a Restock To below its threshold, a blank value
  (never read as a zero), a duplicate Product ID or a Product ID that is not one of the selected
  products is reported on that row without changing it; a pasted name that differs from the
  product's own is a warning you tick to accept before that row's values are filled in. A row with
  no problem fills the dialog's proposed values immediately - the same preview **Apply changes**
  already uses - and a row left out of the paste is never touched. A pasted value is checked with
  exactly the rule, and the same message, a value typed into the row gets. A clipboard answer that
  arrives only after you pressed **Apply changes**, while the change is saving, or after the dialog
  was closed is ignored, and a second Paste recommendations replaces the first, so the rows you
  confirm are always the rows you reviewed.
- **Pager**: 5, 10, 20, 50 or 100 per page, 10 by default; changing the size, a filter or the sort
  returns to page 1, and a refresh that shortens the list stays on the last page that still exists.
  Paging is over the list already loaded, so turning a page loads nothing.
- **On a phone** each product is a card with its name, category, storage stock, average cost, the
  purchase history fields where your role may see them, the cheapest supplier (with its own View
  link), Adjust stock and the same ⋮ menu.

Every menu and dialog starts closed, opens one at a time, works from the keyboard and closes on
Escape with focus returned to the button that opened it. Screenshots of the reviewed states are in
`docs/screenshots/issue-1093/`.

## The Suppliers list

**Suppliers** (issue #1175) is redesigned to match **Products → All products** (issue #1093): one
card holding a toolbar, the table (compact cards on a phone) and the suppliers it lists, with
**Available to add** kept as its own section below, unchanged. The header names the page and shows
how many suppliers are loaded, beside **Add supplier**.

- **Toolbar**: search suppliers by name (case-insensitive, with a clear button) and an **All / In
  use / Not used** filter, combined together and applied client-side over the one register already
  loaded — there is no pagination to turn a page on. Usage is the existing "Not used" state (issue
  #934), never purchase history, and a supplier you added yourself is always **In use**, because
  that state is only ever offered to one from the platform's list. **Clear filters** is shown only
  once a search or the filter differs from its default.
- **States**: loading, a load failure (with guidance to reload), no suppliers at all yet, and **"No
  suppliers match your search or filter."** with a button that clears both.
- **Table columns** are Supplier (name, with the **Platform list** badge where `isLinked`), Contact
  (the available name, email as a `mailto:` link and phone as a `tel:` link — a detail you have not
  recorded is simply left out), Website (the stored address's short domain, linking to it only where
  [the website rule](#a-suppliers-website) allows — anything else, including a value that reached
  the database without passing that rule, stays plain text), Usage (**In use**/**Not used**) and
  Actions.
- **Actions**: **Edit** is on every row; the row's ⋮ menu holds **GST defaults**, **Mark as not
  used**/**Mark as in use** (linked suppliers only) and **Delete** (only where the server still
  allows it) — the same controls, confirmations, refusal sentences and support-session/role-preview
  rules as before issue #1175, just moved off the row and into the menu.
- **On a phone** each supplier is a card with its name and badge, usage, the same available contact
  and website details, Edit and the same ⋮ menu; the toolbar and Add supplier stay reachable with no
  horizontal scrolling, every control is at least 44px tall, and pinching to zoom is never blocked.
- **Opening and closing the Add/Edit dialog never resets the search, the filter or your scroll
  position.** A save that succeeds while the current search or usage filter would hide the result
  says so — *"Supplier created."*/*"Supplier saved."* followed by *"It is hidden by your current
  search or usage filter."* — rather than the filter springing open to show it.

## Adding and editing a supplier

The Suppliers page is a list, and everything you do to one supplier happens in a dialog over it, so
you never lose your place in the list (issue #1174). There is no New/Edit form above the table any
more.

- **Add supplier** is in the page header and opens the dialog empty; each row's **Edit** opens the
  same dialog filled in with that supplier. One form serves both: Name, Contact name, Phone, Email,
  Website and Address, with **Create supplier** or **Save changes** as the primary action beside
  **Cancel**.
- **Length limits** (issue #1286). Name and Contact name may be up to 200 characters, Phone 50, Email
  254 and Address 500 (the website keeps its own 2048). The fields stop there; a longer value is refused
  against that field with nothing saved, and a supplier saved before these limits with a longer value
  can still be edited with other fields changed.
- **On a desktop** it is a centred panel about 600px wide that never grows past the window — the
  fields scroll inside it and the action row stays visible. **On a phone** it is a full-screen form
  with the fields stacked, clear of the notch and the home indicator, and you can still pinch to
  zoom.
- **Saving says so.** The primary action shows its progress and cannot be pressed twice. A refused
  save keeps every value you typed and shows the server's own sentence above the fields — including
  the refusals a supplier from the platform's list produces. The list is re-read and a success
  message appears only after the save has actually gone through.
- **Closing an unchanged form just closes it.** Cancel, the ✕, Escape and a click outside a form you
  *have* changed ask first: **Discard changes** or **Keep editing**, and keeping takes you back to
  the form exactly as you left it.
- **GST defaults** is in each row's ⋮ menu (issue #1175, off the row since that redesign) and opens
  that supplier's [GST defaults](#product-and-supplier-gst-rules) in their own dialog. They are the
  same three settings, with the same permission: a role that may read but not change them sees the
  choices without a Save.
- **Delete** asks in a dialog that names the supplier instead of the browser's own confirmation box.
  A supplier the server refuses to delete has no Delete action in the menu at all, and a refused
  delete leaves the list exactly as it was and shows the server's reason.
- **In a read-only support session** neither **Add supplier** nor **Delete** is offered, for the
  same reason **Mark as not used**/**Mark as in use** is not: a Super Admin looking at your business
  can read it, never write. Each row's **Edit** still opens the dialog, so a supplier's stored
  details can be read there, with **Save changes** disabled.
- **Keyboard and screen readers.** Each dialog is labelled, takes focus when it opens, keeps Tab
  inside itself, closes on Escape and returns focus to the control that opened it; the page behind
  it cannot be clicked or tabbed into while it is open.

The **Platform list** label, the website link rule and the **Available to add** section are
unchanged, and no API, model or stored field changed with either this or
[the Suppliers list redesign](#the-suppliers-list) above.

Screenshots of the reviewed states, with sample suppliers, are in `docs/screenshots/issue-1174/`:
[Add, 1440px](docs/screenshots/issue-1174/add-supplier-dialog-1440px.png),
[Edit a supplier from the platform list, 1440px](docs/screenshots/issue-1174/edit-linked-supplier-dialog-1440px.png),
[Add, 390px](docs/screenshots/issue-1174/add-supplier-dialog-390px.png),
[Add, 360px](docs/screenshots/issue-1174/add-supplier-dialog-360px.png) and
[Discard changes, 1440px](docs/screenshots/issue-1174/discard-changes-dialog-1440px.png).

## A supplier's website

A supplier can record an optional **Website** beside its name, contact and address, so you can open
the supplier's own ordering page from the Suppliers list. It is optional everywhere: a supplier with
no website is normal, and editing one you recorded earlier works without touching the field.

- **What is accepted.** A complete web address starting with `http://` or `https://`, up to 2048
  characters. Leading and trailing spaces are trimmed, and leaving the field empty records no
  website at all rather than a blank one. A scheme-less address such as `coles.com.au`, a relative
  path, and anything with another scheme — `javascript:`, `data:`, `file:`, `ftp:`, `mailto:` — are
  refused, with the message shown on the field. The form checks this before saving and the server
  checks it again on every create and update; a refused value changes nothing.
- **It is a link, and only a link.** On the Suppliers list a recorded website is shown as its short
  domain (issue #1175) and opens the full stored address in a new tab, with
  `rel="noopener noreferrer"`. **The application never visits it.** Nothing fetches, follows,
  previews, scrapes or checks that the address works, and nothing reads a GST status, an ABN or
  anything else out of it. A stored value that is not an `http(s)` address is shown as plain text
  and is never clickable.
- **Where it appears.** `GET /api/suppliers` and `GET /api/suppliers/{id}` return `url`, `null` when
  none is recorded, and `POST`/`PUT /api/suppliers` accept it. It is also part of the nested
  `supplier` object on a purchase, a supplier order and an operating expense, as an additive
  nullable field; nothing else about those payloads changed.
- **One supplier's website cannot be changed**: a supplier that came from the platform's supplier
  list keeps that list's website, as it keeps that list's name. See
  [Suppliers from the platform list](#suppliers-from-the-platform-list).

## Suppliers from the platform list

A business approved from now on starts with one supplier of its own per enabled platform preset that
serves the state it trades in (see
[New businesses start with the enabled presets](#new-businesses-start-with-the-enabled-presets)), and
each of those copies **stays linked** to the list it came from. The Suppliers page marks a linked
supplier with a **Platform list** label.

- **Change your state and the suppliers that serve it are added** (issue #935). When an Owner changes
  the state or territory in Business settings, every supplier on the platform's list that now serves
  you and that you do not already have is added as part of that save. **Nothing is ever removed**: a
  supplier you no longer "match" stays exactly as it is, with its purchase history, because you did
  buy from it — mark it **Not used** if you have stopped. Saving anything else on that page changes
  no supplier at all.
- **A supplier the platform adds later appears under "Available to add"** (issue #935). It is never
  pushed into your business. The Suppliers page shows an **Available to add** section listing the
  platform suppliers that serve your state and that you have not added yet, with their name and
  website; **Add** creates your own copy of one, with that list's name and website, in one click. The
  section is not shown at all when there is nothing left to add. Adding needs the same permission as
  the rest of the Suppliers page, and the action is hidden — and refused — in a read-only support
  session and while previewing another role. Adding the same one twice (two tabs, say) tells you it
  has already been added and leaves one supplier; a supplier that serves another state is not offered
  and cannot be added.

- **Its name and website are the platform's.** Open a linked supplier in the Edit dialog (see
  [Adding and editing a supplier](#adding-and-editing-a-supplier)) and the Name and Website fields
  are read-only, with a note saying why. The API refuses a change to either with `400` and a message
  you can read, whatever a client sends.
- **It cannot be deleted.** There is no Delete button on a linked row, and the endpoint refuses the
  delete.
- **Its contact details and GST defaults are yours.** Contact name, phone, email and address save
  normally, and so do the supplier's three
  [GST defaults](#product-and-supplier-gst-rules) — those are your own accounting settings about a
  supplier you buy from, and the link only fixes who the supplier *is*.
- **Mark one you do not use as "Not used".** Each linked row's actions menu has a **Mark as not
  used**/**Mark as in use** action (issue #1175 moved it off the row and into that menu; the Usage
  column still shows **In use**/**Not used** at a glance). Chosen, the supplier stops being offered
  when you record a purchase, place a supplier order or order from the Needs Ordering page. Nothing
  is removed: the row stays on the Suppliers page so you can mark it in use again, and every
  purchase, supplier order and expense that already names it still shows it. The action needs the
  same permission as the rest of the Suppliers page, and it is hidden — and refused — in a
  read-only support session.
- **A supplier you added yourself is unchanged.** Rename it, re-point its website, delete it, exactly
  as before. "Not used" is deliberately not offered for one: you can simply delete it.
- **For the API.** `GET /api/suppliers` and `GET /api/suppliers/{id}` publish `isLinked`, `isHidden`,
  `canRename` and `canDelete` beside the fields they already carried, so a client shows the right
  controls; the server enforces the rules either way. `GET /api/suppliers` leaves the suppliers
  marked "Not used" **out** unless you ask for them with `?includeHidden=true`, so every picker gets
  the right list by default. `PUT /api/suppliers/{id}/not-used` takes `{ "isHidden": true|false }`.
  `GET /api/suppliers/available-presets` lists what you may add — each with `id`, `name` and `url`
  and nothing else — and `POST /api/suppliers/available-presets/{presetId}` adds one, with **no
  body**: its name and website come from the platform's list, and the business is your own. That add
  answers `201` with the new supplier, `409` if you already have it, and `404` for a supplier that
  does not exist, is no longer suggested, or does not serve your state — including when it stopped
  being one of those while your Suppliers page was open, because the add checks all three for itself
  at the moment it writes rather than trusting the list you are looking at. The nested `supplier`
  object on a purchase, supplier order or expense is unchanged.
- **Businesses approved before this** had their existing suppliers linked once, by name: a supplier
  whose name matches a list entry exactly (ignoring case and surrounding spaces) was linked, and
  nothing else about it was touched. Where one business held **two** suppliers matching the same
  entry, **neither** was linked, because there is no way to tell which one you actually buy from —
  those rows stay yours to rename and delete as before. No supplier was created, renamed, hidden or
  deleted by that upgrade.

## A product carries no supplier

A product used to hold one supplier, as a default for ordering. Nothing ever ordered from it: the
supplier of an order is a decision about that order, and a product you buy from whoever is cheapest
this month has no single supplier to record. That field and its stored values are gone.

**What changed.**

- The **product form** has no Supplier dropdown. The **All Products** and **Needs Ordering** pages
  have no "All Suppliers" filter and no Supplier column or sort. The home dashboard's **Reorder
  Alerts** table has no Supplier column.
- **Creating a supplier order** still begins with choosing the supplier, and that choice is still
  required. It now starts **empty** instead of being pre-filled from the selected products, so the
  supplier on the order is always one somebody picked.
- `GET /api/products` and `GET /api/products/{id}` no longer return `supplierId` or `supplier`, and
  neither does the product snapshot nested in a purchase line, a supplier-order line or a machine
  slot. `POST`/`PUT /api/products` no longer accept `supplierId`; sending one is ignored rather than
  refused.

**What did not change.** Suppliers themselves, and everything that records one: the supplier on a
**purchase** and on a **supplier order**, supplier contact details, supplier GST defaults, and
creating, editing and deleting a supplier. Every purchase and order keeps its supplier, its item
unit costs, quantities, totals, GST and receipt attachments exactly as recorded, and no cost,
average cost, inventory value, COGS or reorder figure is recalculated. The per-product **supplier
price comparison** on the product page is unaffected and in fact says more than the old field did:
it is derived from the purchases a product was really bought in, so it shows every supplier it came
from, with the lowest and the most recent unit cost.

**If you relied on the stored product supplier**, it is not recoverable — reverting the release
restores the column empty, not the values. Use the product's supplier price comparison, which reads
the purchase history, to see who a product has actually been bought from.

## A product carries no selling price

A product used to hold a catalogue "Unit Price" — a default list price. Nothing ever calculated
with it: no report, profit, margin, COGS or inventory valuation read it. What it did do was sit
beside the real price the machine charges, with nothing keeping the two in step, so a catalogue
nobody reviewed went quietly stale while the machine kept selling at its own price. That field and
its stored values are gone.

**What changed.**

- The **product form** has no Unit Price input. The **All Products** and **Needs Ordering** pages
  have no Price column or price sort, the home dashboard's **Reorder Alerts** table has no Unit
  Price column, and the **Stock History** page's product summary shows no price (since issue #1156 it is one compact summary of current stock, low stock threshold and unit label).
- **Import products** (Products → Import products) no longer asks you to keep or take a Nayax price. Linking a
  product still replaces its **name and category** with the provider's, and those changes are still
  listed as applied automatically; there is simply no price to decide about any more.
- **A catalogue review you had already started before this release cannot be applied.** It was read
  against a field that no longer exists, so applying it would carry out only part of what you were
  answering. It is refused with "This catalogue review was started before product prices were
  removed, so it cannot be applied. Nothing was changed. Start the review again." — nothing is
  linked, renamed or created — and starting a fresh review works normally.
- `GET /api/products` and `GET /api/products/{id}` no longer return `unitPrice`, and neither does
  the product snapshot nested in a purchase line, a supplier-order line or a machine slot.
  `POST`/`PUT /api/products` no longer accept `unitPrice`; sending one is ignored rather than
  refused.

**What did not change.** Every price and cost that a real event recorded. The **machine's own live
price** (`machinePrice`, from Nayax) and the machine pages' suggested prices, a **purchase item's
unit cost**, a **supplier order line's agreed price**, the amount on a **recorded sale**, and a
product's `averageUnitCost`, costing quantity and inventory value are all exactly as they were.
Purchases, supplier orders, their suppliers, quantities, totals, GST and receipt attachments are
untouched, the initial unit **cost** you give a new product still records its opening stock
movement, and no cost, average cost, inventory value, COGS, recorded sale or reorder figure is
recalculated or backfilled.

**If you relied on the stored product price**, it is not recoverable — reverting the release
restores the column empty, not the values. The price a product actually sells at is on the machine
it is in, on the Machines pages.

## What you paid, on the dashboard's Reorder Alerts

Since issue #972 this table is the dashboard's **Reorder priorities**, and since issue #1017 it pages
the whole reorder list, by a size you choose from issue #1080's **Items per page** selector (the link
to Needs Ordering is still there). Its two
cost columns are unchanged, and they are read once for every product on the list, so they are filled
in on every page without a page turn asking for anything. A long list is read in requests of at most
100 products each, so the request never grows too long for the server; if any of them fails, both
columns say "Unavailable" with a Retry rather than showing only some of the costs.

Where the Reorder Alerts table used to carry a selling price, it now carries what you actually paid:
a **Last purchase** column and a **Cheapest purchase** column, each showing the supplier and the unit
cost — for example `Acme · $1.25`. Both come from your recorded purchase history, so you can see
while ordering whether the last price was the best one you have had. The old **Stock after machine
need** column is gone; it was only the stock figure minus the machine-need figure already beside it.

- **A product nothing has ever been bought for shows `—`**, which only ever means "no purchase
  recorded". A purchase with no supplier on it shows **None** as the supplier, and a genuinely free
  or zero-cost delivery shows **$0.00** with its supplier — a real recorded cost, not a blank.
- **While the costs are being read the two columns say "Loading".** If that read fails they say
  **"Unavailable"** and offer **Retry**; the rest of the table and the dashboard still work, because
  every other figure on them is your own data and was not part of that request. Reordering or
  reloading the page never shows one product set's costs against another's.
- **The two columns need the same permission as the dashboard's money figures.** An Operator does not
  see them at all, and nothing is requested on their behalf; a Manager or an Owner sees both.

## Machine restock sync reminder

**Sync Restock never runs by itself.** You open a machine and ask for it, which means forgetting it
is silent: the storage figures drift, and what you see looks like missing product rather than
missing bookkeeping. The home dashboard therefore shows a reminder when that work is waiting.

- **A machine is listed for either of two reasons.** Its last fully successful restock sync is three
  or more business days old — counted as calendar days in your own business time zone, so a
  daylight-saving change never moves the line — or it still has imported restock events from the
  last 14 business days nobody has resolved. Either one alone is enough, and both are shown: a
  recent sync clears only the first.
- **"No recorded sync" means exactly that, not "never synced".** A successful sync has been recorded
  since this feature was added; machines you were already syncing before then start with nothing
  recorded, and nothing guesses a date for them from an event, a sales sync or a stock count. The
  first time you run Sync Restock for a machine, it fills in.
- **A fetch only counts when the whole thing worked.** A sync that failed, or that imported only part
  of what it read, records nothing at all — and one that succeeded and found no new alert counts as
  a success, because an empty answer is an answer. A successful sync is never a promise that all of
  your history has been fetched: Nayax's last-alerts list is a rolling window of recent events.
- **Pending counts are what has been imported in the last 14 days.** They include events needing
  review, events you have not got enough storage stock for, and possible duplicates you have not
  resolved; they exclude ones you have applied or marked as already recorded manually, and events
  reporting a zero or negative quantity — those are machine discrepancies, never restocks, and Sync
  Restock never applies them. Events older than 14 days are not counted, but nothing is deleted:
  clear or move back the From date in Sync Restock and they are still there to resolve. A count of
  zero means nothing imported in that window is outstanding — it cannot promise that Nayax is holding
  no alert nobody has fetched yet, which is why the overdue-sync warning is reported separately.
- **The link opens Sync Restock far enough back.** The Sync Restock dialog opens on the last three
  days by default. A machine's link on the reminder carries the date of its oldest counted pending
  event (`?restockFrom=yyyy-MM-dd`), and when that date is earlier, the dialog opens from it instead,
  so every event the reminder counted is on screen. You can still change or clear the date.
- **It reminds, and does nothing else.** Each row links to the machine and names the **Sync Restock**
  action there. Opening the dashboard, following a link or opening a preview applies nothing,
  resolves no duplicate, changes no inventory and does not mark anything as seen — after you apply or
  reconcile, reloading the dashboard shows what is left. The dashboard read is entirely local: it
  makes no Nayax request, so it costs nothing and cannot fail because Nayax is slow.
- **When it is not shown.** A business with no usable Nayax connection, and machines you created
  yourself rather than ones Nayax names, have no provider restock sync to be behind on. It is hidden
  inside a [support session](#super-admin-support-sessions) too, which is read-only and cannot sync.
  If the reminder itself cannot be loaded it says so — unknown, rather than up to date — and the rest
  of the dashboard keeps working.
- **Who sees it.** The same permission as Sync Restock itself, which every role holds (Operator,
  Manager and Owner). If your Nayax connection has not been confirmed for machine alerts, the
  reminder says the sync may be unavailable instead of sending you to an action that will refuse you.

## Reviewing a product replacement in Sync Restock

Most Sync Restock rows are a refill Nayax counted, and **Apply** is all they need. A row badged
**Product replacement** is different: Nayax told you a slot's product changed and reported two
product *names* and no quantity, so nothing can be applied until you say what actually happened.
The row opens its own short form under itself for exactly that.

- **Confirm or correct both products.** The row shows the outgoing and incoming names exactly as
  Nayax reported them, and beside each one a product search box over your own active products. Each
  box is already filled in with the product the sync suggested, and you can change it; when there
  was no suggestion the box is empty and says why. The incoming product is always required — it is
  what the slot now holds — even when you load nothing.
- **Quantity restocked** is how many units you put in, and it comes prefilled with what Nayax
  currently shows in the slot. **Treat that number as a floor, not the truth**: the machine may have
  sold some since the replacement, so the form says it may be low, and you should correct it to what
  you actually loaded. When there was no suggestion the field is blank with its reason. Underneath it
  the form shows how many of the chosen product your storage holds, and warns you — *"Insufficient
  storage: needs 7, has 4 (short 3)"* — before you try to load more than that.
- **Quantity removed** and **What happened** cover the units you took out. **None** is the default
  and records nothing for them, and the quantity stays disabled while it is selected. **Returned to
  storage** puts them back in storage; **Damaged** and **Expired** write them off. Choose one of
  those three and the quantity becomes editable and has to be at least one.
- **A possible double count is flagged on the row**, as before, when a refill you had already
  recorded by hand looks like the same event.
- **Apply replacement asks you to confirm first.** The button stays disabled until the form could
  actually be sent, then shows a one- or two-sentence summary of exactly what will be written — for
  example *"Record 7 unit(s) of Red Bull Red Edition 250mL loaded into the machine. 4 unit(s) of V
  Energy 250ML will be returned to storage."* — and writes nothing until you confirm it. The dialog
  re-syncs afterwards, so an applied replacement drops off the list. If the server refuses it (not
  enough storage, for instance) the reason appears on the row in the server's own words and the
  dialog stays open, so you can fix the numbers and try again.
- **Already recorded manually is still there**, beside the new action: if you already entered these
  movements by hand, that is still the right answer and nothing is written.

See [docs/architecture.md § Reviewing and applying a product
replacement](docs/architecture.md#reviewing-and-applying-a-product-replacement-in-the-dialog-issue-1327)
for the full walkthrough, the validation rules and the movements each choice writes.

## Nayax sales to review

Issue #1105. Sales that arrive from Nayax's queue are checked every hour against the business's own
Nayax sales list (issue #1104). When the two disagree about the machine, amount or product, the sale
is **contradicted by Nayax** and is not counted in sales, costing, machine stock or any report until
the owner decides. When the sale simply is not in the list Nayax returned for its machine, it **needs
review** but keeps counting, because a sale missing from that list is never proof that it was fake.

While anything waits, the Dashboard's **Needs attention** panel says so - for example "3 Nayax sales
need your review · 1 is not being counted" - and links to **Nayax sales to review**
(`/nayax-sales-review`). Everyone who can see the Dashboard can open the page; only the business
**Owner** can decide. Each sale shows the stored values beside Nayax's own record (or, for a missing
sale, how many sales Nayax returned for the machine and between which times), and its decision history.
The page has two lists, **Needs review** (shown first) and **Decided**, each paged, so every sale
waiting for the owner can be reached however many decided sales there are.

The owner's decisions:

- **Use Nayax's values** (contradicted sales): the stored machine, amount, time and product are
  replaced from Nayax's record. The product is matched through the business's own product links, so
  if Nayax's product is not linked to one of yours the page asks you to link it first.
- **Keep the SQS values** (contradicted sales, reason required): the stored values stand and the sale
  counts again.
- **Don't count this sale** (either kind, reason required): the sale stays visible but is not counted.
- **This sale is genuine** (sales needing review, reason required): the sale keeps counting.

A decided sale shows as **Confirmed by owner**, never as verified by Nayax. Every decision is
recorded with who made it, when, why, the evidence it relied on and the values before and after, and
it rebuilds the inventory cost of the products it touched. If Nayax later reports something different
that contradicts the decision, the sale returns to review and the alert shows again. Nayax repeating
the record the owner already decided about never does, even after a matching record in between.

## Product and supplier GST rules

Purchase amounts are GST-inclusive, and GST is recorded per purchase line and per delivery/package
charge rather than for a whole purchase. Two pages hold the rules that describe what *should* be
classified:

- **Products → edit a product → GST rule.** Choose **Taxable**, **GST-free**, or **No rule**, then
  **Save GST rule**. It saves separately from the rest of the product form, because it is
  bookkeeping configuration rather than a catalogue field.
- **Products → New Product → GST rule** (issue #829). The same picker, for a product that does not
  exist yet: there is no stored rule to read, so it is ready to use immediately and has no Save of
  its own — **Create Product**, in the action row below it (issue #892), saves it with the product,
  as described under
  [Products and categories](#products-and-categories). A **Save GST rule** button appears there only
  if the product was created and its rule was not, to retry that one write.
- **Products → Set GST rule in bulk.** The button beside **New Product** on the Products list sets
  one rule — **Taxable** or **GST-free** — on **every product in this business that is currently
  "No rule"**, including inactive products, on every page of the list and whatever the search or
  category filter is showing. You choose the rule (nothing is preselected), then confirm it against
  the number of products it will change; **Cancel** writes nothing, and when every product already
  has a rule the dialog says so and offers nothing to apply. A product with an explicit Taxable or
  GST-free rule is **never** changed, and neither is anything else: no purchase that is already
  recorded, no GST already classified on one, and no cost, stock quantity or inventory value. When
  it succeeds you are told how many products actually changed and the list refreshes. If somebody
  else changes, adds or removes a product while you are confirming, the change is refused rather
  than applied to a different set of products — the dialog says so, shows the new number and asks
  you to confirm again.
- **Suppliers → the supplier's row → GST defaults.** Choose a default for the supplier's **product
  lines** and separate defaults for its **delivery charge** and **package charge**, then **Save GST
  defaults**. The three are independent: a charge never inherits the product-line default. Since
  issue #1174 this opens in its own dialog from the row, rather than appearing under the page while
  a supplier is being edited (see
  [Adding and editing a supplier](#adding-and-editing-a-supplier)).

The two single-record panels — a product's own GST rule and a supplier's GST defaults — read the
stored setting first, and the save button stays disabled until it is on screen,
so you are always editing what is actually configured. If that read fails the panel says so and
saving stays disabled: the pickers open on "No rule"/"No default", which are real values that would
replace whatever is stored, so reload the page instead of saving. Opening one product or supplier
and then another also discards the first one's answer, so a slow response can never put one
record's settings on another record's form.

A supplier default applies only where the purchased product has no GST rule of its own, and a
product rule applies only where nobody has classified the purchase line by hand. "No rule" and "No
default" leave a component unclassified, which is not the same as GST-free: an unclassified
component contributes no input GST and stays visibly unresolved in the GST reporting aid.

These settings are explicit configuration, not inference. A supplier being registered for GST does
not classify its products, because a supplier may sell both taxable and GST-free goods. Saving a
rule or a default never changes a purchase that is already recorded; applying rules to purchases
already recorded is the separate, explicit
[Historical GST classification](#historical-gst-classification-admin-page) maintenance action below.

**A rule has no effective date of its own, and it is never retroactive.** It is simply the current
configuration: the rule a product carries is the one the Historical GST classification action can
apply, it reads the rules as they are configured at the moment you press **Apply**, and it only ever
classifies components nobody has classified yet. Recording a purchase does not read a rule at all —
you classify each line and charge on the purchase itself — so a rule chosen while creating a product,
changed afterwards, or set in bulk, classifies nothing by itself and restates nothing that is
already recorded.

## Historical GST classification (Admin page)

Purchases recorded before GST classification existed are **Not classified**, and so is anything
nobody has classified since. **Admin → Historical GST Classification** (also in the sidebar's Admin
group) is the only way to classify them from the product and supplier rules above. It is a two-step
action, and nothing is written until the second step.

1. **Preview classification.** This reads only; it writes nothing at all, not even a draft. It
   reports how many purchases and components it examined, how many would become **Taxable**, how
   many **GST-free** and how many stay **Not classified**, the same counts separately for purchased
   items, delivery charges and package charges, the unresolved amount left behind, and the input GST
   the change would make available. Review those numbers: they are the whole point of the step.
2. **Apply classification.** After a confirmation, this writes exactly what the preview showed, as
   one all-or-nothing change.

What it will and will not do:

- It examines only components that are still **Not classified**. A classification you chose by hand
  is never changed, and neither is one an earlier run applied — so running Preview and Apply again
  after an Apply changes nothing.
- A component carries the product's own GST rule when it has one, otherwise the supplier's
  product-line default. A delivery or package charge takes the supplier's matching **delivery** or
  **package** default only; it never inherits a product rule or the product-line default. A
  component no rule covers stays **Not classified**, contributes no input GST, and keeps its purchase
  visibly unresolved in the GST reporting aid — the preview says how many and how much, so you can
  configure the missing rule instead.
- A delivery or package charge that is empty or zero has no classification and is left alone.
- If any relevant purchase or rule changed between your preview and your apply — a purchase added,
  edited or deleted, a component classified, a product rule or supplier default saved — the apply is
  refused, **nothing** is written, and it asks you to preview again. That is deliberate: the figures
  you approved would no longer describe what would be written. Preview again and review the new
  numbers.
- It changes accounting data only. Purchase amounts, unit costs, the weighted-average cost, costing
  quantity, inventory value, physical stock and stock movements are untouched.
- It only ever runs because you pressed Apply. It never runs on startup, on a deployment, during a
  database migration, when a purchase is read, or when you save a rule.

It applies to your own business's purchases only, and only to the purchases of the business you are
signed in to.

### Hiding a maintenance tool from other users (Super Admin)

Once historical data has been classified, this is a tool nobody needs again, so a **Super Admin**
can stop offering it — and the same is true of the other occasional Admin tools beside it. Every one
of those switches is on one page, **Super Admin → Menu Visibility** (issue #1151, which replaced the
single switch that used to sit on the Admin page beside this tool's own card): each destination is
listed with an On/Off control, and **Historical GST Classification** is one of them, with whatever
state it was already in. Since issue #1153 the same page also lists the **reports** — Bookkeeping,
Daily, Transactions, Reconciliation, Machines, Products, Site Commissions and GST — in their own
**Reports** section above the Admin one, each switched the same way and with the same effect: the way
in is hidden, and nothing about the report itself changes. It is one shared, application-wide setting per destination, saved on the
server — it is not a per-browser preference, so it survives a reload, a new tab and a different
computer, and it stays as it was until a Super Admin switches it again. Every installation starts
with every tool **shown**.

- **While it is hidden**, the sidebar's Admin group, the mobile menu and the Admin page all leave it
  out for everybody else. A Super Admin still sees it, in all of them, with an **Off** pill beside its
  name — the mark that says what you can see is hidden from everybody else.
- **A change that was not saved changes nothing.** If a switch cannot be saved, that row keeps the
  state the server is actually holding and says the change was not saved; the other rows are
  untouched.
- **A Super Admin never loses the tool**, and switching it back on restores it only to the people
  whose role already allowed it: it is a visibility switch, not a permission. Historical GST
  Classification still needs the same access it always did (an Owner's, see
  [Who can see and do what](#roles-and-capabilities)), the page still works exactly as described
  above, and its address still opens if you go to it directly. Hiding the option hides the way in; it
  does not restrict, change or disable the classification itself.
- **Only a Super Admin can change it.** The server enforces that, so an ordinary member cannot switch
  it even by calling the API directly, and nothing is changed by the attempt. While previewing a
  business role, a Super Admin is shown what that role would see and is not offered the switch.
- **If a save fails**, nothing changes: the switch says the change was not saved, and the setting,
  the pill and the menus stay exactly as the server still has them. Try again.
- **What the switch shows is always an answer the server gave.** A successful save is shown
  immediately — the pill, the card and the switch's own label change to what was stored — and the
  application then re-reads the setting so the sidebar and every other screen follow. If that
  re-read does not get through, what you saved still reads correctly here and you are told that the
  menus may still show the previous state, with **Read this setting again** to try the read once
  more. While the setting is still being read, or when it could not be read at all, the switch says
  so and offers no On/Off action: it never shows an unread setting as shown or hidden.

## Costing repair (Admin page)

The Admin page's **Costing Repair** section is how an operator restores a product's cost history
when it has a fatal missing-opening or unknown-cost costing issue: select the product, enter the
quantity, unit cost, reason and effective date/time (entered and shown in the business's own
timezone, converted to UTC for the API), and **Preview repair** to see the cost position before and after, the
resulting average unit cost, the first previously uncostable sale, the projected position once the
rest of the history replays, and any fatal issues still remaining. **Apply repair** only becomes
available once that preview is shown, and reapplies exactly the previewed proposal; if the
product's cost history changed in the meantime, the apply is refused and asks for a fresh preview.
Changing the selected product discards any preview or history still loading for the previous
product, and a preview can only be applied to the product it was taken for. An effective time that
does not exist in the business's timezone (the hour its clocks skip when daylight saving starts) or
that happens twice (the hour they repeat when it ends) is rejected before preview; enter a time
outside that hour. The product's repair history is shown underneath, newest first.

A costing repair is a human-entered historical correction: it changes the product's historical
cost of goods sold from the effective time onward, and it is never proof that the recorded history
is correct, only an auditable explanation for a specific situation. It never changes physical
stock, machine quantities, or stock adjustments. Use a real purchase or a stock correction instead
when what is actually wrong is physical stock, not costing history - a repair exists only to record
costing value that was never recorded in the first place.

## Connecting Nayax (Admin page)

**Admin → Integrations** (called Nayax Settings until issue #729) is where an Owner connects this
business's own Nayax account. Only an Owner can reach it. The **Nayax connection** card at the top
of the page shows the stored connection and its status, **Re-test this connection**, and one button
that starts setup: **Connect Nayax** when nothing is stored, **Replace connection** when something
is. Setup opens as a **Connect Nayax** dialog over the page (issue #1311): centred on a desktop and a
full-height panel on a phone, closed with Escape or its Close control, which returns focus to the
button that opened it. The estimated processing fee rate is configured further down the same page
and is unrelated to the connection.

The dialog has three steps. The two input steps put **In Nayax Core** (Nayax's own instructions, a
link to the official Nayax guide that shows each screen, and an **Open Nayax Core** link — all
opening in a new tab) beside **In Restockroo** (the
field); on a phone the guidance is stacked above the field, and Back and the current action stay in
a fixed row at the bottom.

1. **Operator ID.** In Nayax Core: go to **Operator** in the left sidebar, select your operator and
   click **Search**; the numeric id is listed under **Company Info** as **Operator Id**. It is not a
   secret and is stored with the connection.
2. **Lynx token.** In Nayax Core, click your username in the top right corner, then **Account
   Settings** › **Security and Login** (next to Account) › **User Tokens** (below Your Trusted
   Devices). If a Lynx token is listed, use **Show Token** next to it and copy it; if not, choose
   **Add Token** and select **Lynx Token**. Paste it and press **Test connection**. The token field
   is write-only: it is sent once with the test and cleared as soon as the test comes back, and also
   when you go Back or close the dialog; it is never kept in the browser — no local storage, no
   session storage, no URL. Testing stores nothing, changes no Nayax data, and leaves any connection
   you already have exactly as it is. Two outcomes keep you on this step with an empty field to paste
   again: **Nayax refused this token** (it is invalid or has expired, so copy or add a token again)
   and **Nayax did not answer in time** (nothing was learned, so try again in a few minutes).
3. **Review & save.** The server calls each Nayax endpoint this application reads — seven of them,
   starting with the machine list — and reports every one on its own line: a tick for granted, a
   cross with the cause for refused, and **Not checked** for the machine-scoped lines when the
   account has no machines yet (or when the machine list itself could not be read — the two are shown
   differently, because they need different actions). An untested permission is never shown as a
   granted one. Nothing asks for access to Nayax's **device hardware inventory**: the machine list is
   what decides whether the token can be used. The restock write call is deliberately not tested: a
   connection test must not change your Nayax data, so it is checked the first time a refill is
   actually pushed. Above the checklist the review says one of:
   - **Connection test passed.** Save it.
   - **Connection test passed. No machines found yet.** Save it, and re-test once your machines are
     set up in Nayax.
   - **Connection test passed, with some permissions refused.** You can still save; the connection
     is recorded as **Permissions pending** and the features that need those areas keep saying so
     until Nayax grants them and a re-test confirms it. Below the checklist is a ready-to-copy
     request naming the operator id you tested and only the areas refused for lack of a permission
     (never the token). Raise it in the Nayax support portal, <https://nayax.service-now.com/csm>;
     if that gets no answer, <integration-support@nayax.com> is the secondary contact. A line
     refused for another reason gets its own advice instead: an operator id Nayax does not match
     needs checking, and an unavailable Nayax needs another try.
   - **This token cannot be saved.** Its machine list could not be read; the checklist says why.
     Nothing is stored or changed — the connection you already have keeps its status.
   - **This test result has expired.** A tested token is kept for fifteen minutes; **Test again**
     takes you back to paste it again.

   **Save connection** stores the operator id and the token the server just tested — the page sends
   back only the server's reference to that test, never the token again. **Nayax connected** is shown
   only once the save succeeded. Closing the dialog before saving stores nothing and keeps nothing of
   the attempt; a test still running when you close is abandoned and its answer ignored.

The steps are Nayax's own, from its developer portal guides — [How to find your Operator ID in
Nayax Core](https://devzone.nayax.com/docs/manage-data-operations/lynx-api/request-access#how-to-find-your-operator-id-in-nayax-core),
[Create an operator: verify creation](https://devzone.nayax.com/docs/manage-data-operations/lynx-api/operator/create-operator#verify-creation)
and [Lynx API security: access token](https://devzone.nayax.com/docs/manage-data-operations/lynx-api/security#access-token)
— and each guide is linked beside its step as the place to see the screens. The dialog embeds **no
Nayax screenshot**: every screenshot Nayax publishes for these screens is from its demo account and
shows an account identifier (a user's name, an operator name or an operator id, and on the Show
Token pop-up a token and its QR code), Nayax's portal states no terms that would allow a redacted
copy, and so the written steps carry the instructions on their own.

**Re-testing.** The stored connection is shown on the card with its status — Ready, Permissions
pending, Needs attention, or Not connected — and a **Re-test this connection** button that runs the
same read-only checks against the token already stored. Re-test works in every status, including
Needs attention, which is the state it exists to recover from. When the connection was saved before
any machine existed in the Nayax account, the page asks you to **re-test once your machines are set
up**, because those permissions were never verified. A re-test moves the stored status only when it
learns something about the token: the machine list answering normally, or Nayax rejecting the token
itself. If Nayax cannot be reached, if it answers something unrecognised, or if it refuses the
machine list for lack of a permission, the stored status and its last-tested time are left exactly as
they were and the page says so. A refused machine list gets its own guidance — Nayax answered, so it
asks you to request read access to the machine list from Nayax and re-test — while the other two
ask you to try again in a few minutes. If the token was
replaced while a re-test was running, the result is discarded and the page asks you to run the test
again, so the status always describes the token actually stored.

Tests and re-tests share one allowance for the whole business (five runs per ten minutes); past it
the page asks you to wait a few minutes, and no call reaches Nayax.

### Connecting Nayax when you already have products

Once the connection is saved, **Products → Import products** brings Nayax's catalogue in.
It opens a **review**: nothing is written until you press Apply, and every row it writes is a row
you decided about. That is how a business that has been keeping its own products connects Nayax
without ending up with two of everything — matching names are never linked for you, because two
products that happen to share a name are two products.

**Step 1 — categories.** Each Nayax product group is listed. For one nothing of yours is linked to,
you can:

- **Skip for now** — nothing happens to it, and the next review asks again.
- **Link it to one of my categories** — search your categories and choose one. The screen states that
  its name will be replaced by Nayax's name and become read-only here.
- **Create a new category** — a new category with Nayax's name.

Only categories you maintain yourself are offered: one already linked to a Nayax group cannot be
linked to a second one. A group already linked is shown as linked, with any Nayax rename listed as
**applied automatically**.

**Step 2 — products.** Each Nayax product is listed, with the category it will end up in after your
step-1 decisions — or **none**, when its Nayax group is linked to no category of yours, in which case
the product is imported with no category rather than being put in one that merely shares a number.
The same three choices apply, and linking states plainly that **the product's name and category will
be replaced by Nayax's and become read-only here**; only its price is yours to decide:

- **Linking** offers **take the Nayax price** or **keep my own price**, with both prices shown: once
  you choose which of your products to link, the comparison shows that product's own price, because
  that is the price taking Nayax's would replace.
- A **product already linked** whose Nayax price has since moved offers **accept the Nayax price** or
  **skip it and keep my price**, with both prices shown. Its name and category changes are listed as
  applied automatically — Nayax owns those.
- Either price answer is remembered, so that Nayax price is not proposed again until Nayax changes
  it. Leaving both unanswered leaves your price exactly as it is and asks again next review.
- Nothing about a **unit or volume** is ever offered: Nayax publishes no unit/volume label, so yours
  stays yours.
- A linked product can be one you have retired; retired products are offered and marked, because
  linking one is better than creating a duplicate of it.

**Then Apply.** It is one transaction: if any one decision is refused — the row you named was linked
to a different Nayax product in the meantime, say — nothing at all is written and the message says
which entry and why. Applying the same review twice changes nothing. **No sale is touched**: linking
a product does not re-attribute the sales that already carry that Nayax product id, and the screen
reports how many such sales a link would explain. Attributing them is a separate, confirmed Owner-only
step, because it replays that product's cost history.

**The endpoints behind it** (issue #738) are `POST /api/catalogue-review`, which reads Nayax's
catalogue and reports it against your rows without writing a product, category, price or sale, and
`POST /api/catalogue-review/apply`, which carries out your decisions as that one transaction; both
need `Imports.Run`, the capability running an import has always needed. The separate sale attribution
is `POST /api/catalogue-review/unresolved-sales/apply` (Owner only). `POST /api/imports/products`,
the direct catalogue import, no longer exists.

### Reorder alerts without Nayax

Nayax is an optional add-on. A business with no connected Nayax account — or one whose connection
needs attention, or whose Nayax account has not granted the machine permissions — still gets its
reorder alerts and its ordering figures, calculated from the data this application owns (issue
#726):

- **Needs ordering and the reorder-alert list** are answered in **storage-only** mode: storage
  stock, each product's low-stock threshold and restock target, and the quantity already on an
  outstanding supplier order, with the machines' current need counted as **zero**. The formula is
  unchanged — it is the same calculation with one input missing. Both the dashboard's Needs ordering
  card and the reorder-alert list state the mode they were produced in (`StorageOnly` or
  `MachineAware`), and in storage-only mode the reason the machines are missing, so a figure that did
  not account for the machines is never read as one that did.
- **Needs refill** is reported as unavailable with the reason (`NayaxNotConnected` when the
  connection is unusable, `PermissionNotGranted` when Nayax has not granted the machine reads),
  because every figure on that card is a figure about machines. It is never shown as "no machine
  needs refilling", which would be a false statement about a fleet nobody read.
- **Everything else on the dashboard is unaffected**: the week's sales, the inventory valuation and
  the product and storage counts are the business's own data and are reported as usual.
- **A real Nayax outage is still an error.** Only "no usable connection" and "this permission was
  not granted" produce storage-only figures; a Nayax request that fails in transport, or a fleet
  only half read, surfaces as an error rather than as a business whose machines need nothing.

#### The dashboard without a usable provider

The dashboard presents those states (issue #727). Without a usable Nayax connection it is a
storage-management dashboard, and it says what the business has rather than what it is missing:

- **"Sales this week" and "Needs refill" are not shown, and neither is the Site and machine
  performance card.** Every figure on them comes from Nayax, so they are hidden rather than shown
  empty or "Unavailable" — an empty site list would say the business has no sites, which is a
  different claim. **"Needs ordering" and "Inventory" are shown as usual**, and the reorder alerts
  are then the page's main section.
- **The storage-only figures say so.** The "Needs ordering" card and the reorder-alert list each
  carry a label — "Storage stock only: these figures do not include the machines' current
  replenishment need, because Nayax is not connected" — and the list drops its "Machine need"
  column, whose values would otherwise be a column of zeroes stating that the machines need nothing,
  and the "Storage after refill" column derived from it (issue #1020).
  The label is shown for an **empty** list too, because "nothing needs ordering" means something
  different when the machines were never read.
- **No sales synchronization is attempted, and no sync warning is shown.** `POST
  /api/nayax-sales-sync` is a Nayax call that could only be refused, so the page does not make it;
  a call that was never attempted neither failed nor succeeded, so there is nothing to warn about.
  The dashboard reads its summary first and asks it whether the business has a usable provider,
  which is what makes that possible.
- **A permission Nayax has not granted is reported per feature.** With a usable connection whose
  Nayax account has not granted a particular read (`PendingPermissions`), everything else keeps
  working and only the affected card or section says so — "Machine refill status is unavailable
  because Nayax has not granted this application permission to read it" — instead of a message
  about the connection as a whole.
- **A failed request is an error, never an empty result.** A Sites, Machines or reorder-alert
  request that fails says so ("The Sites section could not be loaded. Reload the page to try
  again."). It is never shown as "No sites available yet" or "No reorder alerts. Everything looks
  good!", which are statements about data the page was never given. A genuinely empty answer still
  shows those messages. The sites and the machines are read separately, so the Site and machine
  performance card keeps whichever of the two succeeded and reports only the one that did not.

**Products → Needs Ordering** works the same way in storage-only mode: the full page, with its
filters, sorting and "Mark as ordered", over the storage-only alerts, labelled with the mode and
with the "Machine need" column hidden.

**A connected business sees no change, and neither does a support session.** With a usable
connection and the fleet reads granted, every card, section and column is exactly as before. In a
read-only support session the dashboard keeps its existing behaviour (issues #552 and #661): all
four cards and all three sections, with "Nayax is not available in support view" on the two withheld
cards and in place of the sync notice.

#### Machine and site filters without a usable provider

Issue #728 does the same for every other screen that lists machines or sites, from **one** answer the
whole application shares: the Nayax connection status is read once per sign-in, refreshed when an
Owner saves or re-tests the connection, and used by the "Nayax isn't fully connected" banners and by
the filters and fields below.

- **A filter over a list that cannot exist is not shown.** Without a usable connection, the machine
  filter disappears from the report pages and the Site filter disappears from Site Commissions. No
  request is sent that could only be refused. The Pick List is the one exception
  (see [Recording a pick without a provider](#recording-a-pick-without-a-provider) below): instead of
  disappearing, it opens straight into its manual entry screen and says why the calculated matrix is
  unavailable, because a business can still record what it took out of storage with no provider at
  all. Stock History, the stock adjustment form and the Expenses screen are no longer on this list at
  all: since issue #746 their machine fields and filters are the business's **own** machine records
  and need no provider (see [Choosing a machine on the stock and expense
  screens](#choosing-a-machine-on-the-stock-and-expense-screens) below).
- **A request that *failed* says so where its filter was.** "The machine list could not be loaded, so
  this report cannot be narrowed to one machine", for example. It is never shown as "All machines"
  narrowing nothing, and a business that genuinely has no machines is never reported as an error.
- **Expenses stops mentioning Nayax it does not have.** Without a connection, "Nayax monthly fee" is
  not offered for a **new** expense and the page subtitle drops its Nayax sentence. An expense already
  recorded under that category keeps it — in the table, in the Category filter and on its own edit
  form — because a recorded expense is a fact about the past. Its machine field and its Machine filter
  are not affected: those are the business's own machines.
- **Stock History keeps the two questions apart.** The "Nayax Sync Restock" source filter is about
  movements that are already recorded locally, so it is offered whenever Nayax is part of the business
  at all — including while a stored connection needs attention — and the table keeps labelling such a
  movement either way. Its machine filter is about the business's own machines and does not depend on
  the connection at all.
- **A connection that needs attention is still a connection.** A business whose stored token stopped
  working keeps its Nayax expense category and its Nayax source filter; what it loses is the live
  fleet reads, with the banner asking an Owner to reconnect.
- **One permission Nayax has not granted does not take the rest of the application with it.** When
  Nayax refuses one read for lack of permission, that one feature says so where its control was and
  is not asked for again until the connection is saved or re-tested; everything else the Nayax account
  does allow keeps working. A business whose connection is usable is never assumed to have been
  granted every permission, so nothing is hidden on a guess either: a feature nobody has been refused
  is offered, and its own request reports its own outcome.

**A connected business sees no change here either.** Every filter, field and category is exactly as
before.

#### Choosing a machine on the stock and expense screens

Issue #746 takes the three screens that attribute the business's **own** records to a machine — the
stock adjustment form, Stock History and Operating Expenses — off the live Nayax fleet and onto the
machines the business keeps itself (see [Machines](#machines) below). They worked only with a
connected provider before, even for a business that had recorded its machines, because the only
machine list there was came from the fleet read.

- **The machine field and the machine filter are your own machines, with or without a provider.**
  They list the machines from Machines → *Your machines*, by the name you gave each one, and a
  business with no provider at all gets exactly the same field and filter as one with a usable
  connection. No Nayax request is made for them. What is stored is unchanged — these screens already
  recorded your own machine, not the provider's number — so no movement, expense, report or export
  changes meaning.
- **No provider name or number is shown.** A machine's name is yours and is the only label; the
  machine records publish no provider identifier at all (see [Machines](#machines)).
- **A new record offers the machines that are in service.** A stock adjustment and a **new** expense
  offer only **active** machines, because a retired machine is not somewhere stock is being put or a
  cost is being incurred now.
- **History stays readable, deactivated machines included.** The Stock History filter and the
  Expenses list's own Machine filter list the deactivated machines too, and Stock History's Machine
  column names them, so a movement or a cost recorded against a machine you have since retired is
  still findable and still reads as that machine rather than as a number. An **expense being edited**
  keeps its own machine as the selected value even once that machine has been deactivated, so saving
  the form again cannot quietly detach the cost from the machine that incurred it.
- **The Expenses list narrows to one machine.** Its Machine filter sits beside the date, Category and
  Supplier filters and applies with the same **Apply filters** button, so the table and its totals
  show what one machine cost you. "All machines" asks for no machine at all, which is what you see
  until you choose one.
- **No machines yet is not a machine list that failed.** While the machine read is outstanding the
  field or filter says it is loading; a read that **failed** says so in its place ("The machine list
  could not be loaded…"), and it is never shown as "All machines" narrowing nothing or as a business
  with no machines. A business that has recorded no active machine simply has no machine field, with
  no error.
- **Read-only support sessions are unchanged.** Every write control on these screens is still hidden
  or disabled in a support session, exactly as before.
- **Only a Machine refill names a machine (issue #1156), and it must name one (issue #1331).** On
  Stock History's **Adjust stock** panel the Machine field is enabled only when the reason is
  **Machine refill**. Choosing another reason clears a machine you had picked, so a Restock, Sale,
  Damaged, Expired or Correction movement is recorded without one. Movements already recorded against
  a machine keep it. For a **Machine refill** the machine is now **required**: the field is labelled
  `Machine *`, and applying without one is refused ("Choose the machine this refill moves stock to or
  from.") and records nothing - a refill with no machine changed storage stock but never reached any
  machine's stock. A Machine refill also asks for a **Direction** instead of a signed quantity:
  **Into the machine (from storage)**, which is chosen for you, or **Back to storage (from the
  machine)**. You type the number of units as a positive number for either one, and the hint says
  what happens ("Storage goes down by 5 and the machine goes up by 5."), so "Machine refill 5" is a
  refill and no longer a return. Choosing another reason clears the direction.

#### Stock History layout (issue #1156)

Stock History opens on the movements themselves. A compact summary of the selected product shows its
current stock and low stock threshold in units and its unit label (pack size); current stock is the
product's storage stock now, whatever dates are filtered. The toolbar holds **Product** and the
**date range**, with **Reason**, **Machine** and **Source** under **More filters**; each filter applies
as soon as you change it, applied More filters are listed as chips you can remove, and **Reset
filters** clears them all. **Rows per page** is with the pager under the results. On a wide screen the
movements are a table (the Product column is left out when one product is selected); on a phone they
are cards, change and reason first. **Details** on a movement shows its unit cost, eat-before date and
notes. **Adjust stock** opens a panel on the right (full screen on a phone) over the same list, and
after you apply an adjustment the stock and the list are refreshed with your filters kept.

#### Recording a pick without a provider

Issue #744 gives the Pick List a second, machine-free way to record what a worker took out of
storage, so a business with no usable Nayax connection — or whose account has not granted the
calculated list's permission — still has a way to record a refill instead of just a read-only page
that cannot be used.

- **The calculated matrix is offered only when it can actually work.** With a usable connection and
  Nayax granted both the machine fleet read and each machine's own product read, the page opens on
  calculated matrix, **Plan picks**, with a toggle to **Record refill** (the manual entry screen;
  until issue #996 these were called "Calculated" and "Enter quantities taken") alongside it. Without
  either, the page opens straight into Record refill instead, with
  one sentence saying why the calculated list is unavailable, and the toggle to switch back is not
  offered — there is nothing to switch to.
- **Manual entry needs no machine, no fleet read and no product read.** It lists the business's
  active products with a search box, a category filter and a "Quantity taken" box per row, from the
  same catalogue the calculated view's Products filter already reads. With no machine selected,
  saving sends every entered quantity as one request to the batch refill endpoint
  (`POST /api/pick-list/refills`), recording one
  `MachineRefill` stock movement per product in a single all-or-nothing operation — a guarantee the
  machine-detail page's old per-product Restock action, since removed in favour of this screen (see
  [Record refill from a machine's page](#record-refill-from-a-machines-page) below), never had. A
  malformed "Quantity taken" entry (anything that is not a whole number greater than zero) is reported on its
  own row before anything is sent, and any refusal the server returns is put back on the row it was
  about.
- **The page says which of the two it is.** The line under the title describes the view you are
  actually in: Plan picks is planning only and changes no stock — the quantities you adjust there
  stay in your browser — while Record refill says that nothing is recorded until you click **Record
  refill** and that recording then reduces each product's storage quantity by the quantity taken.
- **A retry never double-deducts.** Each save keeps an exact record of what it last sent. Clicking
  Record refill again with nothing changed resends the identical request under the identical idempotency key,
  which the server answers with the result it already recorded rather than taking the stock twice;
  changing any quantity before retrying sends a new key, because it is a different pick. **While a
  save's outcome could not be confirmed at all** — a dropped connection, a server error — nothing you
  do on screen can send a *different* request: the screen keeps the exact pick it sent and offers
  **Retry save**, which resends precisely that one, so an edited quantity, a removed machine column
  or a reordered selection cannot turn one physical pick into a second deduction. Only once that
  attempt is answered does Record refill start a new pick again. Since issue #996 the quantity boxes,
  the machine selection and Clear are locked while that retry is outstanding, and Retry save is the
  only action offered.
- **An unconfirmed save is not lost by switching views.** A save whose outcome could not be confirmed
  stays reported on the screen until a later attempt settles it, and switching to Plan picks and
  back keeps every quantity you typed — so the retry is still the same request under the same key, not
  a second pick. While a save is actually being sent, the Plan picks button is disabled until it
  finishes, so an outstanding write always lands where you can see what it did.
- **Read-only during a support session.** While a support session is active, manual entry still
  lists the products and their storage quantities, but the quantity boxes and the record button are hidden and the
  screen says why, so nothing can be recorded on the business's behalf. A refusal the server returns
  is reported as a refusal, not as a save that might need retrying.
- **A product list that could not be read is never shown as empty.** While the product list is still
  loading the screen says so, a failed read says the list could not be loaded and offers **Retry**,
  and "No active products match your filters." appears only after a successful read. If refreshing
  storage quantities after a save fails, the screen keeps the last list, says the quantities may be
  out of date and offers **Refresh**.
- **A machine selection** (issues #794 and #904) lets an operator attribute a manual pick to the
  business's own machines, the same local records the stock and expense screens use (see
  [Choosing a machine on the stock and expense screens](#choosing-a-machine-on-the-stock-and-expense-screens)
  above) — with or without a provider. The **Machines** dropdown offers only **active** machines, by
  the name you gave each one, and is shown at all only once the business has at least one active
  machine; a business with none, or whose machine list **failed** to load (which says so in the
  dropdown's place), sees exactly what it always has: the single "No machine" column, saved with no
  machine recorded. The machines you select never reach the calculated matrix's own machine
  selection, which keeps using Nayax's fleet untouched by this one.

#### Entering one pick run across several machines (issue #904)

An operator preparing one run usually visits several machines. Select them all in the Manual Pick
List's **Machines** dropdown (Record refill, since issue #996) and each one gets its own quantity
column, so the whole run is typed once and recorded once.

- **The row reads Product (with its category under it), Storage available, one column per machine,
  then Total quantity taken** (column order since issue #996). The total is that product's own sum
  across the selected machines — what the pick takes off one shelf — and the summary beside the table
  gives the **whole submission**'s total, counting the rows your search or category filter is
  currently hiding, and saying how many units and products those are. A filter hides rows; it never
  changes what is sent.
- **One click of Record refill sends the whole run as a single request** (`POST /api/pick-list/multi-machine-refills`,
  see [Recording one pick across several machines (the API)](#recording-one-pick-across-several-machines-the-api-issue-897)
  below) — never one request per machine. That is the point of it: only one request can weigh each
  product's **total** across the machines you allocated it to against the storage it comes off, so
  six to one machine and six to another is refused as twelve against a shelf of ten rather than
  half-saved. A refusal keeps everything you typed editable and puts the server's own message on each
  cell it was about. Success reports the whole run — how many entries across how many machines — and
  refreshes the storage quantities once.
- **With no machine selected, nothing changes.** The screen is exactly the single "Quantity taken" column
  described above, saved through the existing endpoint as a refill attributed to no machine.
- **Quantities are never silently moved, copied or dropped.** A quantity typed against "No machine"
  is never copied into every machine column — that would invent a pick several times the size of the
  one you typed — so selecting machines asks you to confirm discarding it first, and **Cancel keeps
  everything**, including the selection you had. The same applies in reverse (clearing the machine
  selection) and to **removing one machine column** that holds quantities: you are asked, by name,
  and Cancel changes nothing at all.
- **Nothing moves while a save is being sent.** The machine selection, the column removals and every
  quantity box are locked until the request lands, so what is being answered is what was sent.
- **A wide run stays inside the table.** The matrix scrolls inside its own bounded area, with the
  machine headers staying readable, so many machine columns never widen the page — including on a
  phone. Every quantity box is labelled with both its product and its machine for screen readers.
- **Opening the screen from a machine's page** (the **Record refill** link) preselects exactly that
  machine as the only column, and you can add more beside it.
- **Read-only during a support session**, exactly as before: the quantity boxes and the record
  button are hidden and the screen says why.

#### Plan picks and Record refill (issue #996)

Issue #996 refreshes both Pick List views and renames them after what each is for: **Plan picks**
(the calculated list, which needs a usable Nayax connection) works out what to take, and **Record
refill** (the manual entry screen above) records what was actually taken. No API, stored data or
Nayax call changed; everything below happens in the browser.

**Plan picks**

- **One row per product, one column per machine.** On a desktop the product column and the header
  rows stay in place while the table scrolls, the machine columns are grouped under their site's name
  when your machines have sites (two sites with the same name still get a header each), and a "Scroll sideways" hint appears once the run has more than two
  machines. The MDB code is a sortable column of its own instead of being repeated in every cell.
- **Each suggested pick is adjusted where it sits (issue #1008).** Every cell you can change shows
  **− | quantity box | +** with the tick box still on its right, the same on a desktop and on a
  phone. The box starts on the suggested quantity (or on your own adjustment if you already made
  one); − and + move it by one and stop at 0 and at the largest quantity the list supports. You can
  also type straight into it — phones offer the number keypad. There is no pencil, no Confirm and no
  Cancel: as soon as the box reads a whole number of 0 or more, the totals, shortages and progress
  follow it. An adjusted cell shows "Suggested: N" with **Use suggested** to go back, and the label
  disappears once it matches the suggestion again. **0 means skip that machine** for this product; a
  skipped cell has no tick box but keeps its box, so you can change your mind. The adjustment lives
  only in this browser tab: it is never sent to Nayax and never changes stock.
- **Your plan is waiting when you come back (issue #1021).** Everything you have adjusted, ticked or
  half-typed is kept in this browser tab, together with the snapshot you planned against and the
  time it was read, so going to another page and back — or reloading — brings the whole plan back
  exactly as you left it, without reading a new pick list from Nayax. It is kept per tab: closing
  the tab clears it, another tab or another device never sees it, it is never sent to the server,
  and it is never kept or restored for a different sign-in, a different business, a support session
  or a role preview. Your search, category, filters, sorting and the machine a phone is focused on
  are not restored — only the plan is. If a machine has gone from your fleet since, it is quietly
  dropped from the restored plan with whatever you had entered for it. A plan is only ever brought
  back for the machines it was planned for: if those machines now belong to a different business —
  even one with the same name — the plan is thrown away rather than shown. And if the sign-in, the
  business or a support session changes while the page is open, the plan on screen is cleared along
  with the stored copy, because it is not this account's or business's to look at any more. Where
  none of the machines in a run is one your business has a machine record for, the plan cannot be
  kept at all, and leaving asks before discarding it exactly as it used to.
- **A quantity the list cannot use is never guessed at.** A negative, fractional, non-numeric or
  too-large entry is refused whole — never cut down to the part that happens to be a number — and an
  empty box means "not filled in yet", not 0. The cell keeps exactly what you typed, says what is
  wrong and which quantity the run is still counting ("Using 4 until this is fixed."), and until you
  fix it its − and + and its tick box are switched off, so a cell you are still correcting can never
  look done. Fixing the box takes effect at once.
- **Tick each pick as you take it.** Every cell with something to pick has its own tick box, separate
  from the quantity controls, and changing the quantity clears that cell's tick because it is a
  different pick now (a tick survives re-entering the same number). The summary says "12 of 20 picks
  completed", the units still to pick, and how many products the planned run needs more of than
  storage holds ("Storage short by N" on the row).
- **Filters keep your work.** Search (by name or MDB), Category, **Only remaining** and **Only
  shortages**, sorting, switching to Record refill and back, and focusing on one machine never discard
  an adjustment, a tick or a half-typed quantity. Products and
  Machines are applied with **Apply**; each selected machine is a chip you can remove.
- **Discarding is always asked first.** **Refresh** (or **Retry** after a failed read) re-reads
  exactly the same selection from Nayax and **Reset** clears it; if you have adjusted or ticked
  anything, or left a box holding something that is not yet a usable quantity, both ask before throwing it away, and so does removing a machine whose cells you changed.
  Cancel changes nothing, including the copy kept in this tab; a discard you confirm throws that copy
  away too, so it cannot come back later. The time of the snapshot you are looking at is shown beside Refresh, and an
  answer to an earlier, superseded request is ignored rather than replacing a newer one.
- **On a phone** the matrix becomes one card per product with the machine picks inside it, a
  machine strip to focus on one stop, the same − | box | + controls and tick box, Current/Target
  under them, and the progress summary kept above the bottom bar.

**Record refill**

- **The same workflow, clearer totals.** Storage available, a quantity box per selected machine (or
  the single "Quantity taken" box with no machine), each row's total and the whole submission's total
  across all machines. Rows are marked **Entered**, **Ready to record** or "Storage short by N".
- **A shortage blocks recording.** If any product's total across every machine — rows your filters
  hide included — is more than its storage, the button reads **Resolve shortage to record** and
  nothing is sent until you fix it. Entering less than a Plan picks suggestion is only noted, never
  blocked. (Suggestions appear as "/ N suggested" when the same machine is selected in both views.)
- **Hidden entries are never forgotten.** When a filter hides rows that have quantities, a banner
  says how many, with **Show entered products** and **Show all**. **Clear** asks before emptying
  every box. There is no draft: what you type stays only until you leave the page.
- **An unconfirmed save stays put.** If the outcome of a submission is unknown, a persistent **Retry
  save** resends exactly the same refill under the same idempotency key and the entries stay locked
  until it is answered (see above).
- **Leaving is guarded, for what would actually be lost.** Navigating away from the Pick List, or
  closing or reloading the tab, while Record refill has entered quantities, or a save is outstanding
  or unconfirmed, asks you to confirm first. Plan picks no longer asks, because its plan is kept in
  this tab (above) — unless this browser refuses to keep it, for instance in private mode or when
  site data is blocked, in which case the old warning appears exactly as before, because the work
  really would be lost.
- **On a phone** Record refill also uses cards, with a machine strip, steppers and the totals and
  record button kept above the bottom bar.

#### Recording one pick across several machines (the API, issue #897)

A pick run usually visits several machines, and until now each machine had to be saved as its own
request. Issue #897 adds one endpoint that records the whole run at once; the Manual Pick List's
machine matrix (above) is what calls it, and `POST /api/pick-list/refills` is unchanged and still
records a refill for no machine at all.

```text
POST /api/pick-list/multi-machine-refills
{
  "idempotencyKey": "<your own string for this submission>",
  "notes": "optional",
  "allocations": [
    { "machineId": 11, "productId": 300, "quantityTaken": 6 },
    { "machineId": 12, "productId": 300, "quantityTaken": 4 }
  ]
}
-> 200 the recorded run: the key, the note, the server's instant, and per allocation the machine,
      the product, the quantity and the id of the stock movement that recorded it, plus
      "replayed": true when this key had already recorded it and nothing new was written
-> 400 a problem document addressed per line (keys "allocations[i]", "idempotencyKey", "notes")
-> 409 the key already recorded a different refill
```

- **All or nothing.** Every allocation is recorded as one `MachineRefill` stock movement attributed
  to its own machine, in one transaction. Any refusal — one bad line, an inactive machine, a product
  that is not yours, not enough stock, a failure part-way — records nothing at all, so a run is never
  partly saved.
- **Storage is checked against each product's total across the run.** Six to one machine and six to
  another is twelve off one shelf: with ten in storage that is refused, and both lines say so, even
  though each would fit on its own. This is the thing several separate requests could not get right.
  The total is added up at full width, so quantities that are each a valid whole number but together
  come to more than two billion are refused by this same rule and the refusal states the real total.
- **Every allocation names a machine**, one of your own active machines (the same local machine
  records the stock and expense screens use). A refill for **no** machine is still
  `POST /api/pick-list/refills`, which is why that endpoint stays.
- **Nothing is deducted twice.** The `idempotencyKey` is your own string for one submission: resend
  the same run under the same key — in any order of allocations — and the server answers with what it
  already recorded. Change anything about the run and it is a different submission, so send a new
  key; reusing a spent key is refused. A key already used by `POST /api/pick-list/refills` is refused
  here too, and vice versa: a recorded refill is never re-read as the other kind.
- **It is an internal transfer, like every refill.** Storage quantity falls by what was taken;
  historical cost, inventory value and profit are untouched, and no cost of goods sold is created.
- **It needs the same permission as any stock write** (`Inventory.Operate`, with Pick List access),
  and it is refused in a read-only support session like every other write.

#### The menu without a usable provider

Issue #729 puts the same answer in the navigation, so the menu says which features need a provider
before a page has to, and issue #868 reshaped what that looks like: no "Needs Nayax" section, Sites
above Machines, Site Commissions back under Reports, and five of the reports showing the same
connection-required page. Issue #869 added two Admin pages to it, and deliberately left a third
out.

- **There is no "Needs Nayax" section.** Issue #868 removed it: the menu is Dashboard, Pick List,
  **Sites**, **Machines** (since issue #740 — see [Machines](#machines) below), **Inventory** (the
  group that used to be called Products — the Products page inside it, its URL and its breadcrumb
  are unchanged), Purchases, Expenses, Reports and Admin, and what an entry needs from Nayax is
  shown on the entry itself rather than by where it sits. Issue #972 put that same order under the
  headings Operations, Inventory & purchasing, Finance & reports and Settings (see [The dashboard
  and the menu](#the-dashboard-and-the-menu)); none of them is about Nayax. **Site Commissions is back under
  Reports**, after Products and before GST.
- **A locked entry is still visible, still clickable.** Without the Nayax connection it needs, an
  entry is shown **locked**, and opening it — or typing its URL — reaches a "needs a provider" page
  with a **Connect** button for a member who may manage integrations. A member whose role may not
  see an entry does not see it locked either: the role rules apply first, so a locked entry is never
  an advertisement for a page that role never had, and a member without the Reports permission still
  reaches the ordinary "access not allowed" page.
- **Sites and Site Commissions need a working connection.** Each exists only for what the live Nayax
  fleet read returns, so either credentials that are missing *or* credentials that have stopped
  working lock them.
- **Five reports need a Nayax connection to exist at all** (issue #868): **Daily**, **Transactions**,
  **Reconciliation**, **Machines** and **Products** are locked while the business has no Nayax
  connection, and show the same connection-required page Site Commissions already showed. Because
  they read **stored** sales and make no live Nayax read, that is the *only* state that locks them:
  a connection whose read Nayax has refused, credentials that have stopped working, and a connection
  status that could not be read all leave these reports open. **Nothing stored is removed** — the
  sales already imported stay in the database and the reports over them open again, unchanged, as
  soon as Nayax is connected.
- **Bookkeeping and GST stay open.** They are never locked, so a business without Nayax still has
  them, and every report that is open shows its own availability states — complete, stale,
  unverified or missing (see
  [docs/architecture.md § Report availability model](docs/architecture.md#report-availability-model-issue-730)).
- **Two Admin pages need a working connection too** (issue #869): **Admin → Site Commission
  Agreements**, whose site picker *is* the live Nayax fleet read, and **Admin → AVCO Transition**
  (the Inventory AVCO Transition Baseline), whose preview reads your machines and then their
  products. Both show the same connection-required page and the same **Connect** action Site
  Commissions does, and — because what is behind them is read from Nayax as the page opens — either
  credentials that are missing *or* credentials that have stopped working lock them. Nothing of the
  page is loaded while it is locked, so no site list, preview, apply or baseline request is sent, and
  everything each page does once it opens is exactly as it was. A
  [support session](#super-admin-support-sessions) follows the **supported** business's own
  connection status and neither adds a lock nor bypasses one: a connected business opens the page in
  the read-only view it already had, and a business with no usable connection reaches the same
  connection-required page a member would.
- **Admin → Nayax Historical Cost Recovery stays available with no Nayax connection.** It makes no
  Nayax call at all: it reads the Nayax cost already **stored** on the sales you imported, so a
  business that has imported history and has since lost (or never had) a connection can still
  recover those costs. Admin → Costing Repair and Admin → Historical GST Classification are the
  business's own data and stay available too.
- **Waiting for one Nayax permission reads differently from having no connection.** With a usable
  connection whose Nayax account has not granted one read (`PendingPermissions`), the entries that
  need that read are locked as *waiting for a Nayax permission* and their page names the Nayax read
  and the endpoint behind it — "Machine list (GET machines)" — which is what a support request to
  Nayax has to ask for. No **Connect** button is offered there: the credentials are working, so
  re-entering them would fix nothing. Entries whose own reads are granted keep working beside them.
  The Nayax permission *key* behind a read is not named, because no published contract states it (see
  [docs/architecture.md § Provider-locked navigation](docs/architecture.md#provider-locked-navigation-issue-729)).
- **The provider's repair and admin tools are hidden, not locked**: Admin → Imports (the Nayax sales
  import), Admin → Reimbursement Report (the reimbursement report's own page, issue #1152),
  Inventory → Import products (the catalogue review's own page, issue #888)
  and Admin → Nayax Sale Timestamp Repair are left out of the menu until the
  connection is usable, because without a provider there is nothing of the provider's to import or
  repair. The costing and GST repairs are the business's own data and stay. **Admin → Nayax Settings
  is now Admin → Integrations** and is always reachable — it is where a connection is made — with the
  page's own heading, the Admin hub card and its breadcrumb renamed with it; its URL is unchanged.
- **An unread connection status locks nothing.** If the status cannot be read, the menu offers every
  entry unlocked and each page's own request reports its own outcome, for the same reason a failed
  probe hides no filter above.
- **The menu updates as soon as the connection does; no page reload is needed.** Save or re-test a
  token on Admin → Integrations and the locked entries unlock and the provider's tools reappear
  there and then; lose the connection, or have Nayax refuse one read, and they lock again with the
  message that fits. The menu, the page and the URL always agree about the same destination.

**A connected business sees no change at all** beyond the renames and the order: every report,
filter, export and navigation path is exactly as it was.

The **Machines** entry itself is never locked — a business keeps its own machine records now (see
the next section), which is a different destination from the machine profitability **report** under
Reports.

#### The menu without an included plan

Issue #979 adds a second lock beside the provider one above, over what the business's **plan**
includes rather than over its Nayax connection (issue #966's entitlement, enforced by issue #967).
Until enforcement is switched on, nothing here changes anything: every feature below is offered to
every business exactly as it is today.

- **The order of checks is role, then plan, then Nayax connection.** A member whose role does not
  hold an entry never sees it at all, locked or not. Only then is the plan checked, and only once the
  plan includes the feature is the Nayax connection consulted — so a Free or Starter business is
  **never** told to connect Nayax for a page the plan itself withholds; it is told to upgrade, because
  that is the one thing that would actually open it. A Pro business with no connection sees today's
  provider lock unchanged.
- **Route-level plan locks**, where the whole page is one higher-plan feature: every entry under
  **Reports** (Bookkeeping and GST need the Starter plan; Daily, Transactions, Reconciliation,
  Machines, Products and Site Commissions need Pro), **Sites**, and the machine detail page (stock,
  revenue, latest sales and Sync Restock — all of it is Nayax). Opening one, or typing its URL, shows
  a "needs Starter/Pro" page linking to the [Plan page](#the-plan-page-issue-970) instead of the
  report, the site list or the machine; **no request is sent that can only be refused.** Unlike the
  provider lock's page, it never offers a Connect action — buying a plan is not something this
  application does for you — and it never claims anything stored has been lost: the page it stands in
  for opens again, unchanged, the moment the business is on a plan that includes it.
- **Inline plan locks**, where only one optional part of an otherwise usable page needs the higher
  plan: the **Cheapest supplier** column on the Dashboard, Needs Ordering and All Products shows a
  small "needs the Starter plan" state in place of itself, with a link to the Plan page and no Retry
  — a `403 plan_required` is this business's own answer, not a failure that retrying could change.
  The Dashboard's machine-fleet sections and the Pick List's calculated matrix say the same thing in
  their own wording when the business's plan does not include the sales provider, naming the Pro
  plan rather than claiming Nayax is not connected — which would be untrue of a business whose
  credentials are stored and working. **Importing a Nayax sales file** is the same kind of lock on
  **Admin → Imports**: that one card says it needs the Pro plan and withholds the file
  controls, so nothing is uploaded that could only be refused, while the CSV template download on
  the same page keeps working exactly as it does now. A refusal that arrives anyway — the plan changed between reads, or
  it could not be read at all — is shown in that card too, naming the plan the refusal itself named,
  rather than as a failed-import message with a retry that would be refused again.
- **An unread entitlement locks nothing.** Exactly as an unread capability or provider answer does
  not, a plan that has not been read yet, or could not be read, leaves every entry open and every
  inline part showing its ordinary loading or unavailable state; the page's own request, once it is
  made, is what actually answers for the business's plan.
- **A downgrade takes effect on the next navigation or refresh, never mid-page.** Already-rendered
  paid data is not torn out from under you while you are looking at it; open the page again, or
  reload the part that shows it, and the lock applies from the entitlement as it now stands. Nothing
  about a plan is cached across sessions.

See
[docs/architecture.md § Plan-locked navigation](docs/architecture.md#plan-locked-navigation-issue-979)
for how this is implemented.

## Machines

The machines a business operates are its own records, and they work with or without a sales provider
connected (issue #740). Before it, a machine was never stored at all — every machine list was a read
of the live Nayax fleet — so a business with no provider had no machines.

- **The Machines page is two lists.** *Your machines* is always there: it lists every machine this
  business has recorded, active and inactive, and holds the Add, Rename, Deactivate, Reactivate and
  Delete actions. *Live from Nayax* — the revenue and profit figures, and the links into each machine's
  stock and Sync Restock workflow — appears below it only while the Nayax connection can serve the
  fleet read. With no usable provider the live section is not shown at all, and the page is the local
  machine list alone; if the fleet read fails for some other reason (an outage, a transport failure),
  the page says so in place of that section instead of looking like a business with no machines.
- **A machine name may be up to 200 characters** (issue #1286), measured without the spaces around
  it. Add and Rename stop there, and the API refuses a longer name with `400` and a message naming the
  limit. A machine saved before this limit with a longer name keeps it.
- **Create a machine** with `POST /api/local-machines`, which answers the created machine with its
  new id. A machine needs a name and nothing else. Names are deliberately **not** unique within a
  business: two machines in one corridor may legitimately both be called "Level 3", and nothing
  resolves a machine by its name.
- **Rename one** with `PUT /api/local-machines/{id}`.
- **Deactivate and reactivate**, with `POST /api/local-machines/{id}/deactivate` and
  `.../reactivate`. **This is what a machine with history gets instead of a delete.** Recorded
  transactions, refills, machine counts and expenses refer to a machine, so a machine that stops
  trading keeps all of its history and stays in the list, marked *Inactive*, ready to be put back in
  service.
- **Delete a machine you added by mistake**, with `DELETE /api/local-machines/{id}` — and only one
  that nothing refers to yet. **Delete** appears on a row only where the server says the machine may
  be deleted, asks you to confirm and names the machine, and nothing is sent if you cancel. Every
  other machine says, in the server's own words, what refers to it — "This machine cannot be deleted
  because its history refers to it (2 machine stock counts, 1 operating expense)" — and is
  deactivated instead. What counts as history is a machine stock count, a stock movement (a refill
  included), a pick-list refill, an operating expense or customer feedback sent through its link
  (issue #1425); **none of that history is ever deleted
  along with the machine**, which is exactly why a machine with any of them is refused. The one thing
  that does go with it is the machine's customer feedback link (below), so its sticker stops working.
  A machine from Nayax is never offered Delete.
- **Customer feedback links** (issue #1411, the first part of customer feedback by QR code, #1424).
  Each machine can have its own private link that customers reach by scanning a sticker on that
  machine, so two machines at the same site get two different stickers. Every machine starts with
  no link. The API is `/api/local-machines/{id}/feedback-link` (the same Operator-and-up access as the
  rest of the machine list, on every plan): `GET` shows the link, `PUT` turns it on and sets the
  **label customers will see** (required, up to 80 characters; the machine's own name is never shown
  to customers), `POST .../disable` turns it off and `POST .../rotate` replaces it. Turning a link off
  keeps it, so turning it on again makes the printed sticker work again. **Replacing a link makes
  every printed sticker of that machine stop working**, so only do it when a sticker must be
  withdrawn, then print a new one. Renaming a machine does not change its link; a link cannot be
  turned on for an inactive machine, and an inactive machine's link does not accept feedback. Every
  change sends the version of the link you were looking at, so if somebody else changed it first you
  are told to reload rather than overwriting their change. The customer page, the sticker printing
  and the feedback inbox are later parts (#1412, #1415, #1413).
- **Customer feedback API** (issue #1425). The only endpoints anyone can call without signing in:
  `POST /api/public/feedback/lookup` (send the link's token, get back only the label customers see)
  and `POST /api/public/feedback/submissions` (category, message, and optionally a star rating, the
  selection code, a reply email address and, for a product suggestion, the product's name). A link
  that is off, replaced, on an inactive machine or in a business that is not active simply answers
  "This feedback link is not available." Sending is limited to 10 an hour per link, 30 an hour per
  customer and 500 an hour overall; sending the same message again (a retry) is accepted without
  counting against those limits (one exception right after a restart is described in
  docs/architecture.md). **No email is sent** to anybody; a reply email address is only
  stored so the operator can reply by hand, and it is **erased automatically 90 days after the
  feedback is marked Resolved** (issue #1434), which is what the Privacy Policy promises — the rest of
  the feedback is kept as your own record. Nobody has to do anything for that to happen and there is
  nothing to configure; **Always On** is the one prerequisite, the same as for the background workers
  above, because an idled process erases nothing until somebody's next request wakes it. Reopening an
  item before those 90 days keeps the address; reopening it afterwards does not bring it back. Before
  the public form goes live, set the App Service's
  trusted proxy address (`ForwardedHeaders__KnownProxies__0`) as described in docs/architecture.md
  § Public customer feedback endpoints, so the per-customer limit counts each customer separately.
- **Customer feedback from a machine sticker** (issue #1412). Scanning a machine's sticker opens
  `/feedback/…` on the web app: a public page that needs no account and works the same whether or not
  you are signed in. The customer sees only the label you gave the link, picks what the feedback is
  about (suggest a product, restock, machine fault, payment issue or general feedback), writes a
  message of up to 1,000 characters and can add a 1-5 star rating, an email for a reply, the product
  they would like (suggestions only, required there) or the selection number (faults, payments and
  restocks). The page warns them never to enter card details. **What is sent** is exactly those
  fields, the link's token and a request id, to the two customer feedback API calls above and nowhere
  else: no sign-in token or other header of yours goes with them, nothing is saved on the phone, and
  the page asks the browser not to pass its address on to other sites. If the connection drops or the
  limits are reached, the message stays on the screen and sending it again cannot store it twice; if
  the page cannot tell whether it was saved, it is locked and can only be sent again exactly as it was,
  so nobody is told "sent" for words that were not saved. A
  link that is off or replaced shows "This feedback link is not available."
- **A machine from Nayax is renamed, deactivated and deleted in Nayax, not here.** The list offers no
  Rename, Deactivate or Delete on a row marked "From Nayax", and the API refuses all three with `400`
  and the sentence "This machine comes from Nayax and cannot be renamed here. Nothing was saved." (or
  "deactivated here", or "This machine comes from Nayax and cannot be deleted here. Nothing was
  deleted."). **Reactivate** is still offered, so a Nayax machine deactivated before this rule can be
  put back in service. The machine keeps the name it was given when it was recorded or linked:
  nothing copies a later Nayax rename across.
- **A machine the provider named is marked "From Nayax".** Every machine this database already
  referred to — through a sale, a refill, a machine count, an expense, a stock event, a sale
  timestamp repair or an inventory-cost transition — was given a local record when this change was
  released, carrying the provider's own machine id and the most recent name that had been stored for
  it (or "Machine" and the number, where nothing had named it). That provider id is never something a
  request chooses and is never published: the machine list says only *whether* the provider names a
  machine. Attaching one afterwards is the provider machine review below (issue #742), and nothing
  else in the application does it.
- **Your machines and the Nayax ones are one list.** A Nayax machine that has been linked *is* one of
  your machines, so it is in *Your machines* beside the ones you added, marked "From Nayax". The
  *Live from Nayax* section below is the provider's own view of the fleet — revenue, profit and the
  stock workflows — and shows every Nayax machine whether it is linked or not.
- **Nothing else moved onto these records yet.** Sales, refills, counts and reports still refer to a
  machine by the provider's own number, so no figure, report or export changes in this step; issue
  #741 is where those references are repointed at the local machine.
- **Sites still need Nayax.** A site is known only from the live fleet read, so the Sites page has
  nothing local to fall back on and is locked without a usable connection (it sits immediately
  above Machines in the menu since issue #868). Manual sites are a separate change.
- **In a read-only support view** the machine list is readable and every one of its write controls is
  hidden, like every other write surface in that view.

### Connected machines and the Pro allowance (issue #978)

Pro includes **five connected machines** and bills **A$2 per month** for each one beyond that (see
[Business plans](#business-plans-free-starter-and-pro)). This section is what that count is, where it
comes from, and what it does when it cannot be taken. The [Plan page](#the-plan-page-issue-970) is
what now displays it; nothing here is billed yet, because that is issue #969's own work. While plan
enforcement is switched off — the shipped state — nothing is displayed and nothing is charged.

- **A connected machine is a machine on your Nayax account**, whether or not it is linked in this
  application. That is deliberate: Nayax imports sales for every machine on the account either way, so
  the count follows the data you actually receive. A **manual** machine — one you added here, with no
  Nayax id — is never counted.
- **The count comes from the same fleet read the Machines page already makes**, authenticated with your
  own stored Nayax credentials. Every machine the read returns is counted once. Nayax's fleet response
  does carry a `MachineStatusBit`, but the Nayax documentation gives that field a meaning only for
  *creating* a machine, and says nothing about what a read returns for a machine that was removed — so
  this application deliberately does not read it, and counts every machine Nayax returns. Excluding
  inactive machines later is a change in its own right, with the then-confirmed Nayax contract behind
  it.
- **One count per day, as dated evidence.** The first complete fleet read of each UTC day records that
  day's count — the number, the machine ids behind it and when it was taken. The recorded counts are
  **append-only**: a later day is a later record, and nothing edits or deletes one, because the extra
  machines are billed from them. Concurrent page loads and the daily job can never produce two counts
  for one day: they all record through the same insert-if-absent claim, so the first to commit wins and
  the others simply discard what they read.
- **No extra Nayax calls on a page load.** The count is taken from a fleet read that was happening
  anyway. A background job tops it up once a day for businesses nothing read the fleet for — one read
  per business per day, only for businesses on a plan whose machines are counted and with a usable
  connection, and bounded per run. It is a command of the deployed application,
  `snapshot-connected-machines`, scheduled the same way the daily database backup is (see
  [Database backup and restore](#database-backup-and-restore)); **putting it on a schedule is a
  deliberate operator step**, and until it is scheduled the counts come from ordinary use of the
  application.
- **Above the allowance you are billed, never blocked.** Being over five machines never stops you
  linking a machine, importing sales, running a report or using the pick list, and nothing removes a
  link or any history. The entitlement the application reads reports the allowance, the current count,
  the day it was taken and how many machines are over the allowance — as an amount to charge for,
  never as a limit.
- **A count that could not be refreshed stays the count, and says how old it is.** A failed or partial
  fleet read records nothing at all: the last complete count remains, reported as *stale* with its age
  in days. It is never replaced by a zero — a fleet nobody could read is not a fleet with no machines
  in it.
- **No usable connection means "count unavailable".** If Nayax is not connected, or the stored
  credentials need attention, no call is made and no count is reported at all. Reconnecting and the
  next complete fleet read restore it.
- **Changing your Nayax account starts a new count series.** Saving credentials for a **different**
  Nayax operator id begins a new series, and the time of the change is recorded. The previous
  account's counts are kept exactly as they are and are never reported as the new account's, so a day
  you switched on can hold one count per account — the later one being that day's count. Re-saving or
  re-testing credentials for the **same** account changes nothing: it is the same account and the same
  fleet. Until the new account has been counted once, the count reads as unavailable rather than
  showing the account you left.
- **A read that was already under way when you switched accounts is recorded against the account it
  was made with.** Each count is attributed using the credentials that actually fetched the fleet, so
  a fleet read that started on the old account and finished after you connected the new one is kept as
  the old account's count — never relabelled as the new account's, and never taking up the new
  account's count for that day. Your first complete read on the new account still records its own
  count the same day.

### Connecting Nayax when you already have machines (issue #742)

A Nayax machine becomes one of your machines through the **Machines from Nayax** panel on the Machines
page, which reads the Nayax fleet as soon as the page can serve that read. What it does next depends
on one thing only: whether you have a machine of your own that Nayax does not already name.

- **If you have none, the new Nayax machines are simply added**, each as a new machine carrying the
  name Nayax calls it and that machine's Nayax id. The panel lists what it added. This is the ordinary
  case for a business that connected Nayax first: there is no machine of yours any of them could
  already be, so there is nothing to ask.
- **If you have any, nothing is linked and the panel asks you about each one.** For every Nayax
  machine that no machine of yours carries the id of, you choose: *Skip for now*, *It is one of my
  machines* (and pick it, which records the Nayax id on that machine), or *Add it as a new machine*.
  Every row starts on Skip, so a half-answered panel links only what you answered.
- **Nothing is matched by name, ever.** A machine of yours called exactly what Nayax calls one of its
  machines is a different machine until you say otherwise, and a machine whose own id happens to equal
  a Nayax machine number is a coincidence. This is the whole reason the panel asks: name matching is
  how a fleet quietly ends up attached to the wrong machines.
- **Linking records the Nayax id and changes nothing else.** The machine keeps *your* name for it —
  nothing synchronises a machine name — along with all of its history, stock, counts and costs. Only
  machines Nayax does not already name are offered, because a machine cannot be linked to two Nayax
  machines; a deactivated machine *is* offered and marked, since linking a retired machine beats
  duplicating it.
- **One Nayax machine, one of your machines.** Linking two of your machines to the same Nayax machine
  is refused, and so is linking a Nayax machine that one of your machines already carries. One refused
  answer refuses the whole panel: nothing is linked and nothing is added, because a half-applied
  result is the one you cannot reason about afterwards.
- **Until a machine is linked, nothing changes for it.** Its Nayax sales, stock events and reports
  stay under its Nayax machine number exactly as before, and it keeps appearing in *Live from Nayax*
  and the other Nayax pages. Linking is about which machine of yours that number means from now on.
- **With no usable Nayax connection the panel is not shown at all**, and if the fleet read fails it
  says so and claims nothing about your machines. **In a read-only support view it is hidden
  entirely**, like every other write surface there.

## Machine details: Sales and Products

Opening a machine (**Machines → a machine**) shows its most recent Nayax sales first, with the
machine's product table in a second tab (issue #768).

- **Two tabs, Sales then Products, and Sales is selected on arrival at every machine.** They are a
  proper tab list: the arrow keys move between them, `Home` and `End` jump to the ends, and each tab
  names its own panel for a screen reader. Switching tabs makes no new Nayax call — the panel you
  came from keeps what it already read.
- **Sales is Nayax's rolling latest-sales window, not this machine's sales history.** It is whatever
  Nayax currently reports as the machine's most recent transactions, newest first: the endpoint
  behind it guarantees no date range, no row count and no paging, so the page promises none of
  those. For a complete period use the reports, which are built from the sales this application has
  imported.
- **Each sale shows its date and time, the product name Nayax reported, the payment method and the
  amount**, labelled with the currency code Nayax reported — `9.50 AUD`, or `9.50 EUR` for a euro
  sale. **No currency symbol is invented**: the documented Nayax read declares the currency as
  optional and carries no symbol, so a sale Nayax reported without one reads `9.50 (currency not
  reported)` rather than being shown as dollars. Times are shown in your business's own time zone. A
  value Nayax did not report reads **Not reported** rather than being filled in with a zero or a
  guessed date, and **no transaction status is shown**: the documented Nayax endpoint for this read
  declares none, so the page does not invent one. No cost or profit is derived here.
- **Refresh re-reads Nayax, and changes nothing.** It is disabled while a request is in flight. A
  refresh imports no sale, moves no stock, recosts no inventory and applies no stock event — reading
  this tab a hundred times leaves every report, cost and quantity exactly as it was. Importing sales
  is still the separate sales sync.
- **Five different answers, never one that reads as "no sales".** A window Nayax reported as empty
  says so; a business with **no sales provider connected** is told exactly that, as information
  rather than a fault, because inventory and purchasing work fully without one; a connection that
  **needs reconnecting** and a **permission Nayax has not granted** each say what to do about it; and
  a request that **failed** offers Refresh and says plainly that it does not mean the machine has no
  sales.
- **The amount is a financial figure.** A role without `Dashboard.ViewFinancials` — today an
  Operator — still sees every sale's date and time, reported product name and payment method, and
  reads **Not available for your role** where the amount would be. The API withholds the amount and
  its currency, as `null` and never `0`, so this is not a client-side hide; Products stays fully
  usable. A platform administrator in a [support session](#super-admin-support-sessions) sees no
  Nayax data at all here, because a session resolves no Nayax credentials.
- **Products is the same product table as before**, with the same fields and the same financial
  redaction; its per-product Restock inputs are gone — see [Record refill from a machine's
  page](#record-refill-from-a-machines-page) below for what replaced them. The table itself is still
  read the first time you open that tab for a machine — once, not once per thing on screen that reads
  it — so opening a machine does not fetch it and switching back to Products does not fetch it again,
  and **Sync Restock stays its own section above the tabs**. While that read is outstanding the tab
  says it is loading, and a read that **failed** says so and offers a page reload: only a tab that has
  actually been answered reports a product count or tells you the machine has no products.

See [docs/architecture.md § Machine latest sales](docs/architecture.md#machine-latest-sales-issue-768)
for the read boundary, the verified Nayax contract and the authorization rule.

#### Record refill from a machine's page

Issue #744's final phase replaces the Products tab's per-product quantity inputs and Restock buttons
with one **Record refill** link, now that the pick list's manual entry (above) and its optional
machine selector both exist.

- **One link, not a control per product.** The link sits beside the product count in the Products
  tab and opens `/pick-list` in manual entry — [Recording a pick without a
  provider](#recording-a-pick-without-a-provider) above — with this machine already selected as its
  one quantity column, so you can search for whatever you took and save every quantity in the one
  atomic, idempotent request that screen already makes, and add the rest of the run's machines beside
  it if the run continued. It is never shown while a [support
  session](#super-admin-support-sessions) is active, exactly as the Restock inputs it replaced never
  were, because the pick list itself refuses to save during one too.
- **The machine chosen is always this business's own machine record**, never the sales provider's
  own machine number — the same local record the Machines page, Sync Restock and the machine's stock
  and expense figures already use. If that machine is no longer one of your active machines by the
  time the pick list opens — deactivated, for instance, in the moment between opening the two pages —
  the pick list says so plainly next to its machine selection rather than quietly recording the
  refill against no machine at all; you can still choose a machine yourself from the list, or save
  without one. While the pick list is still confirming which machine the link named, it says so and
  Save waits — you can type your quantities straight away, they move into that machine's column the
  moment it is confirmed, and saving becomes available then, so a refill opened from a machine's page
  is never recorded against no machine by accident. Entering a pick from the menu, with no machine
  linked, never waits for this.
- **Sync Restock is unaffected.** It still imports Nayax's own stock-adjustment alerts and still
  recognises a refill you recorded manually — through this link or otherwise — as already accounted
  for, so applying the matching Nayax event afterward still cannot deduct the same storage twice.
- **Stock display is unaffected.** The Stock column, its badge and every other figure on the Products
  tab are exactly as they were; only the write control changed.

## Business settings (Admin page)

**Admin → Business Settings** is where an Owner reads and changes their own business's name,
contact email, ABN, GST registration, time zone and the state or territory it trades in, through
`GET`/`PUT /api/business/settings` (issue #548, and issue #933 for the state). Only an Owner can
reach it — the route, the sidebar entry and the endpoint itself all require `Business.Manage` — and
the six fields are validated with the exact same rules as the business application form (issue
#543): a required name, a single well-formed contact address, an optional but checksum-validated
ABN, a GST registration that must be *stated*, never defaulted to "not registered", and a state or
territory that must be one of **NSW, VIC, QLD, SA, WA, TAS, ACT or NT**.

- **Changing the time zone needs an explicit confirmation.** Saving with a different time zone than
  the one the page was last read with shows a dialog explaining that business days and report date
  boundaries for **all of the business's data — past and future — will be recalculated in the new
  zone**, including that zone's own daylight-saving transitions; nothing stored changes, but a
  figure already shown for one business day may move to an adjacent one. Saving with the time zone
  unchanged needs no confirmation. See [docs/architecture.md § Business settings API](docs/architecture.md#business-settings-api-issue-548)
  for why the re-derivation happens on the next request rather than retroactively rewriting
  anything.
- **A successful save refreshes the shell before showing success.** The page re-fetches
  `GET /api/business/current` and calls the access service's `refresh()` — the same re-read a role
  change already triggers — before reporting the save as done, so the sidebar's business name, the
  active time zone and every date/time already on screen follow the new settings without a reload.
  If the save succeeds but that refresh cannot be read, the page says the settings were saved but
  the page could not refresh, and asks for a reload — it does not report the save as failed, and a
  time zone just saved is not confirmed a second time.
- **The state or territory decides which supplier records a business can be offered** (issue #933,
  under #817), which is why it is recorded rather than worked out: the time zone cannot tell NSW
  from the ACT, and nothing infers a state from a time zone or an address. **Changing it adds the
  platform suppliers the new state serves** and nothing else (issue #935): no supplier is removed,
  hidden or relinked — a supplier you have bought from stays — and no stock, cost or report figure
  moves. See [Suppliers from the platform list](#suppliers-from-the-platform-list).
- **The migrated business is missing its contact email, GST registration and state**, because it
  predates the application form (issue #540, and the state column itself — no existing business has
  one and nothing backfills them). While any of them is unrecorded, a dismissible prompt on the
  Dashboard and on this page asks the Owner to complete them; completing all three is what actually
  clears it, and the prompt on this page disappears as soon as the save that completes them
  succeeds; dismissing it only hides it for the page currently on screen, not everywhere, and it
  returns on the next visit or reload while the business is still incomplete. Nothing else is
  blocked while the state is unset — the business works exactly as before until the Owner records
  one.

## Delivery workflow

Changes are made on feature branches created from `develop` and validated through pull requests that target `develop`. Every pull request to `develop` or `main` runs the validation workflow. A push to `develop` builds and tests the backend, and **Deploy Testing** deploys that exact commit's API and frontend to the separate hosted testing environment (its own Azure resources, database, document storage and OIDC identity; never production). That environment exists only after the one-time human setup in [docs/testing-environment.md](docs/testing-environment.md), and until the repository variable `TESTING_DEPLOYMENT_ENABLED` is `true` each run deploys nothing. Production releases are separate pull requests from `develop` to `main`; a merge to `main` makes the code releasable but deploys nothing. A human deploys production by starting the **Deploy Production** workflow from the Actions tab on `main`; it has no inputs and deploys exactly the `main` commit it was dispatched from, with the migration baseline read from the recorded releases. A separate **Deploy Production (advanced recovery)** workflow, which takes a full commit SHA, exists only to deploy an exact earlier `main` commit or to bootstrap the first baseline when no release is recorded. Either one validates that commit, reports the database migrations production startup is expected to apply, deploys the API, checks `/health/ready`, and then deploys the frontend from the same commit (see `docs/automation.md` § Deploy Production). After opening a pull request, an automated engineering agent may update only its feature branch, for at most two permitted repair attempts in response to CI or review failures, and then returns control to a human. It never merges or deploys. An agent may prepare a release pull request only when a human explicitly requests it; a human reviews and merges that pull request, and a human starts Deploy Production.

Tasks intended for an implementation agent use the **Agent task** issue form, and every pull request uses the repository pull request template. Claude is the only agent provider: applying `agent-ready-claude` (the default) to a reviewed issue has Claude Code implement it, a separate read-only Claude invocation check its architecture, Claude fix the findings, and another separate read-only Claude invocation do the final review after exact-SHA validation. Both are recorded as same-provider reviews rather than independent ones. Copilot no longer implements, checks or reviews. The legacy label `agent-ready-full-claude` is still accepted and routes the same way. Model triage always uses Claude Haiku, on every route. All final reviews are comment-only and publish an explicit verdict. The repository owner may request at most two repairs, with `@claude repair` on the agent pull request. Human approval and branch protection remain the merge gate. The full lifecycle, authority model, task labels, risk classification, and retry policy are in [docs/automation.md](docs/automation.md).

Implementation model tiers: append `-low` for a cheap model or `-high` for a stronger model to either readiness label. The existing labels use a brief cheap triage to select low, standard or high automatically, and stop only when the requirements need clarification. Apply exactly one readiness label per issue. Architecture/review/repair models remain unchanged; see [Implementation model tiers](docs/automation.md#implementation-model-tiers) for models, costs, limits and rollout.

Agent branch/PR mutations use a dedicated GitHub App installation token rather than the repository `GITHUB_TOKEN`, so normal `pull_request` validation starts automatically for agent-created and agent-updated PRs instead of waiting for **Approve workflows to run**. Claude never receives the App credential: implementation, architecture and repair agents commit locally, then deterministic workflow steps mint a fresh short-lived token immediately before push/PR creation. One-time repository setup: install a dedicated GitHub App only on this repository with **Contents**, **Pull requests** and **Workflows** set to read/write (Metadata read is implicit; Workflows is needed because GitHub checks a new branch's workflow files against `main`, so agent branches based on a `develop` with unreleased workflow changes are otherwise refused, see docs/automation.md); set repository variables `AGENT_AUTOMATION_APP_CLIENT_ID` and `AGENT_AUTOMATION_APP_BOT_LOGIN`; store the App private key as repository secret `AGENT_AUTOMATION_APP_PRIVATE_KEY`. Do not grant the App Issues, Actions, Administration, Secrets, Deployments, or Environments permissions.

See [CONTRIBUTING.md](CONTRIBUTING.md) for how to propose a change, and [SECURITY.md](SECURITY.md) for how to report a vulnerability privately.

## License

InventoryApp is **source-available and proprietary, not open source**. This public repository permits viewing and evaluating the source code, but it does not grant permission to copy, modify, redistribute, sublicense, sell, host, deploy, or use InventoryApp (or a substantial portion of it) for commercial or production purposes. Any use beyond viewing and evaluation requires prior written permission from the copyright holder. See [LICENSE](LICENSE) for the controlling terms.
