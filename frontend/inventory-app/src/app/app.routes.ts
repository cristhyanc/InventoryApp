import { inject } from '@angular/core';
import { Router, Routes } from '@angular/router';
import { MsalGuard } from '@azure/msal-angular';
import { ACCESS_NOT_ALLOWED_PATH, requireCapability } from './access/capability.guard';
import { BUSINESS_APPLICATION_ROUTE, accountStateGuard } from './access/account-state.guard';
import { platformAdminGuard } from './access/platform-admin.guard';
import { AccessUnavailableComponent } from './access/access-unavailable.component';
import { WelcomeComponent } from './access/welcome.component';
import { ApplicationPendingComponent } from './access/application-pending.component';
import { ApplicationRejectedComponent } from './access/application-rejected.component';
import { BusinessApplicationComponent } from './access/business-application.component';
import {
  INVITE_ADDRESS_BAR_ROUTE,
  inviteTokenAddressBarGuard,
  pendingInviteTokenGuard
} from './access/invite-address-bar.guard';
import { InviteLinkReopenComponent } from './access/invite-link-reopen.component';
import { AuthCallbackComponent } from './auth/auth-callback.component';
import { SIGN_IN_ROUTE } from './auth/intended-destination';
import { signInPageGuard } from './auth/sign-in-page.guard';
import { SignInComponent } from './auth/sign-in.component';
import { designSystemRoutes } from './design-system/design-system.routes';
import { legalRoutes } from './public/legal/legal-routes';
import { feedbackRoutes } from './public/feedback/feedback-routes';
import { PLAN_LOCKED_PATH } from './access/plan-lock';
import { requirePlan } from './access/plan-lock.guard';
import { PROVIDER_LOCKED_PATH } from './provider/provider-lock';
import { requireProvider } from './provider/provider-lock.guard';
import { PUBLIC_HOME_ROUTE } from './public/landing/landing-routes';
import { PUBLIC_LAYOUT_DATA } from './public/public-layout';
import { signedOutVisitorGuard } from './public/signed-out-visitor.guard';
import { confirmPickListLeave } from './components/pick-list/pick-list-leave.guard';
import { confirmProductFormLeave } from './components/products/product-form-leave.guard';
import { confirmExpenseFormLeave } from './components/expenses/expense-form-leave.guard';
import { confirmPurchaseUploadLeave } from './components/purchases/purchase-upload-leave.guard';
import { confirmPurchaseEditLeave } from './components/purchases/purchase-edit/purchase-edit-leave.guard';
import { confirmStockHistoryLeave } from './components/stock/stock-history-leave.guard';
import { confirmMachineDetailLeave } from './components/machines/machine-detail-leave.guard';

/**
 * Every authenticated route carries `MsalGuard`, then, since issue #529, `accountStateGuard`, then
 * the capability its page needs since issue #528 - the same capability the endpoints behind that
 * page already require (see docs/architecture.md § Capability authorization on the Manager and
 * Owner endpoints for the matrix these mirror).
 *
 * Neither guard is a boundary: `requireCapability` replaces a page full of refusals with the
 * "access not allowed" page, and `accountStateGuard` sends a person whose account state is not
 * `Member` to the route that state calls for before the page's own business calls ever run, and
 * protects nothing either way. The routes that deliberately carry no `accountStateGuard` are the
 * ones it would otherwise send somebody *to* - `/welcome`, `/application-pending`,
 * `/application-rejected`, `/access-unavailable`, `/apply` and the `/invite` acceptance page - because a person already
 * sent to one of them must not be sent away from it; `/access-not-allowed` carries no capability
 * for the reason already documented beside it, and `/super-admin/diagnostics`,
 * `/super-admin/businesses`, `/super-admin/supplier-presets` and `/super-admin/menu-visibility`
 * (issues #546, #547, #848, #1151) carry
 * neither guard: their authority is the
 * platform-admin check, not a business role or membership, so each carries `platformAdminGuard`
 * instead and sends a refusal to the dashboard rather than to any membership-handling destination
 * (see `access/platform-admin.guard.ts`).
 */
export const routes: Routes = [
  // Public: the Entra redirect callback must be reachable without authentication.
  { path: 'auth', title: 'Signing you in · Restockroo', component: AuthCallbackComponent },
  {
    // Public: the sign-in page where a signed-out visitor chooses which trusted authority to sign
    // in against (issue #711). It is what `SignInAuthorityGuard` sends them to instead of starting
    // a redirect, so it cannot itself be behind an authentication guard, and it starts no redirect
    // of its own. `signInPageGuard` only sends a person who is already signed in on to the home
    // page, rather than showing them the chooser again after a successful sign-in.
    // Since issue #957 it is drawn in the public layout, like the homepage it is reached from.
    path: SIGN_IN_ROUTE,
    title: 'Sign in · Restockroo',
    canActivate: [signInPageGuard],
    data: PUBLIC_LAYOUT_DATA,
    component: SignInComponent
  },
  {
    // Reached by a guard above, so it declares no capability of its own: a member sent here
    // because their role does not allow a page must not be sent away from the explanation too.
    path: ACCESS_NOT_ALLOWED_PATH,
    title: "You don't have access to this · Restockroo",
    canActivate: [MsalGuard],
    loadComponent: () => import('./access/access-not-allowed.component').then((m) => m.AccessNotAllowedComponent)
  },
  {
    // The "needs a provider" page (issue #729). Like `/access-not-allowed` above it is where a
    // guard *sends* an operator, so it carries no capability of its own: the destinations that
    // redirect here need different ones (`Inventory.Operate`, `Reports.View`,
    // `SiteCommissions.Manage` and, since issue #869, `Data.Repair`), each
    // already checked by the capability guard that ran before `requireProvider`, and sending
    // somebody away from their own explanation is the one thing this page must not do.
    path: PROVIDER_LOCKED_PATH,
    // The page's heading is destination-specific once resolved (`ProviderLockedComponent.title`),
    // so this is the generic heading it shows first, before that resolves.
    title: 'This page needs Nayax · Restockroo',
    canActivate: [MsalGuard],
    loadComponent: () => import('./provider/provider-locked.component').then((m) => m.ProviderLockedComponent)
  },
  {
    // The "needs a plan" page (issue #979), in the same shape as `PROVIDER_LOCKED_PATH` above: a
    // guard *sends* a member here, so it carries no capability of its own - the destinations that
    // redirect here each already passed their own capability guard before `requirePlan` ran.
    path: PLAN_LOCKED_PATH,
    // As above, the generic heading shown before the destination-specific one resolves
    // (`PlanLockedComponent.title`).
    title: 'This page needs a different plan · Restockroo',
    canActivate: [MsalGuard],
    loadComponent: () => import('./access/plan-locked.component').then((m) => m.PlanLockedComponent)
  },
  {
    // Account-state routing destinations (issue #529) and the invite route it bypasses for
    // (issue #505). None of them carries `accountStateGuard` or a capability - see the comment
    // above - and all of them are also what `memberForbiddenNoticeInterceptor` bypasses
    // (`access/account-state.guard.ts`'s `ACCOUNT_STATE_BYPASS_PATHS`). `welcome`,
    // `application-pending` and `application-rejected` carried `OnboardingPlaceholderComponent`
    // until issue #542 built each one's own page.
    path: 'welcome',
    title: 'Welcome · Restockroo',
    canActivate: [MsalGuard],
    component: WelcomeComponent
  },
  {
    path: 'application-pending',
    title: 'Your application is pending · Restockroo',
    canActivate: [MsalGuard],
    component: ApplicationPendingComponent
  },
  {
    path: 'application-rejected',
    title: 'Your application was not approved · Restockroo',
    canActivate: [MsalGuard],
    component: ApplicationRejectedComponent
  },
  {
    path: 'access-unavailable',
    title: 'Your access is unavailable · Restockroo',
    canActivate: [MsalGuard],
    component: AccessUnavailableComponent
  },
  {
    // The business application form (issue #543), linked from the welcome, rejected and
    // access-unavailable pages. It carries no `accountStateGuard` for the same reason they do not:
    // it is where those pages send a person whose state is not `Member`, and the form itself sends
    // anyone it is not for to the page their state calls for.
    path: BUSINESS_APPLICATION_ROUTE,
    title: 'Start a new business · Restockroo',
    canActivate: [MsalGuard],
    component: BusinessApplicationComponent
  },
  {
    // An invite link (issue #535). It never activates: `inviteTokenAddressBarGuard` is a `canMatch`
    // guard, so it runs before any `canActivate` guard, hands the token to this tab's pending
    // invite (`access/pending-invite-token.ts`), strips it from the address bar and redirects to
    // `/invite` (issue #681). `MsalGuard` therefore never sees the token, so a signed-out visitor's
    // sign-in redirect does not carry it. The component is only there because a route needs one.
    path: 'invite/:token',
    title: 'Open your invite link again · Restockroo',
    canMatch: [inviteTokenAddressBarGuard],
    component: InviteLinkReopenComponent
  },
  {
    // The invite acceptance page (issue #535), matched only while this tab holds a pending invite
    // token (issue #681): lets a NoMembership/MembershipRevoked/ApplicationRejected caller redeem
    // it. Carries only `MsalGuard`, for the reason the comment above gives.
    path: INVITE_ADDRESS_BAR_ROUTE,
    title: "You've been invited · Restockroo",
    canMatch: [pendingInviteTokenGuard],
    canActivate: [MsalGuard],
    loadComponent: () => import('./access/invite-acceptance.component').then((m) => m.InviteAcceptanceComponent)
  },
  {
    // `/invite` with no pending invite (issue #681): a reload or a Back into it after the page read
    // the token explains that the invite link must be opened again, instead of the wildcard
    // silently landing on the dashboard. Public, like `auth`: it makes no request at all.
    path: INVITE_ADDRESS_BAR_ROUTE,
    title: 'Open your invite link again · Restockroo',
    component: InviteLinkReopenComponent
  },
  {
    // Public: the Restockroo landing page (issue #954) for a signed-out visitor at `/`. It is
    // matched only while nobody is signed in (`signedOutVisitorGuard`); otherwise the router falls
    // through to the dashboard route below, unchanged, so sign-in, the sign-in page guard and the
    // wildcard still land a signed-in person on their dashboard. It makes no request and renders in
    // the public layout, without the authenticated shell.
    path: '',
    pathMatch: 'full',
    canMatch: [signedOutVisitorGuard],
    data: PUBLIC_LAYOUT_DATA,
    loadComponent: () => import('./public/landing/landing-page.component').then((m) => m.LandingPageComponent)
  },
  {
    // Public: the same landing page for everyone, signed in or not (issue #954), so a signed-in
    // person can still reach it; its "Open app" action returns them to `/`.
    path: PUBLIC_HOME_ROUTE,
    data: PUBLIC_LAYOUT_DATA,
    loadComponent: () => import('./public/landing/landing-page.component').then((m) => m.LandingPageComponent)
  },
  {
    path: '',
    title: 'Dashboard · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Dashboard.View')],
    loadComponent: () => import('./components/dashboard/dashboard.component').then((m) => m.DashboardComponent)
  },
  {
    // The "New product" action (issue #737): the same routed edit page with no `:id`, so a
    // business with no sales provider can start a catalogue instead of only ever importing one.
    path: 'products/new',
    title: 'New product · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Inventory.Operate')],
    // Unsaved product changes ask before they are lost (issue #1111).
    canDeactivate: [confirmProductFormLeave],
    loadComponent: () => import('./components/products/product-form.component').then((m) => m.ProductFormComponent)
  },
  {
    path: 'products/:id/edit',
    // The page's own heading shows the product's stored name once it loads
    // (`product-form.component.html`); this is its "Edit product" fallback heading.
    title: 'Edit product · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Inventory.Operate')],
    // Unsaved product changes ask before they are lost (issue #1111).
    canDeactivate: [confirmProductFormLeave],
    loadComponent: () => import('./components/products/product-form.component').then((m) => m.ProductFormComponent)
  },
  {
    // The dedicated Import products page (issue #888): the catalogue review used to be a panel
    // Admin -> Imports opened, and is now a page of its own. It is declared as a top-level route
    // above the `products` shell deliberately - inside it the review would inherit the shell's
    // `Inventory.Operate` requirement on top of the `Imports.Run` the import itself needs, and
    // Angular's exact matching of a two-segment path keeps it clear of the `products/:id/...`
    // routes, which are all three segments.
    path: 'products/import',
    title: 'Import products · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Imports.Run')],
    loadComponent: () =>
      import('./components/products/product-import-page.component').then((m) => m.ProductImportPageComponent)
  },
  {
    path: 'stock-history',
    title: 'Stock history · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Inventory.Operate')],
    // Unsaved Machine refill work asks before it is lost (issue #1392).
    canDeactivate: [confirmStockHistoryLeave],
    loadComponent: () => import('./components/stock/stock-history-page.component').then((m) => m.StockHistoryPageComponent)
  },
  {
    // The product entry point every existing "Stock" link uses (issue #384). It opens the global
    // Stock History page with that product preselected - the same experience as
    // /stock-history?productId=123 - so the links, bookmarks and deep links that already exist keep
    // working instead of being redirected to a page that has lost the product.
    path: 'products/:id/stock',
    title: 'Stock history · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Inventory.Operate')],
    // Unsaved Machine refill work asks before it is lost (issue #1392).
    canDeactivate: [confirmStockHistoryLeave],
    loadComponent: () => import('./components/stock/stock-history-page.component').then((m) => m.StockHistoryPageComponent)
  },
  {
    path: 'products',
    // The Products shell's own shared header (`products-shell.component.html`) carries the one
    // heading - "Products" - across both child views below, neither of which has a heading of its
    // own, so both share this same title rather than each declaring one that does not exist on the
    // page.
    title: 'Products · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Inventory.Operate')],
    loadComponent: () => import('./components/products/products-shell.component').then((m) => m.ProductsShellComponent),
    children: [
      {
        path: '',
        title: 'Products · Restockroo',
        pathMatch: 'full',
        loadComponent: () => import('./components/products/product-list.component').then((m) => m.ProductListComponent)
      },
      {
        path: 'needs-ordering',
        title: 'Products · Restockroo',
        loadComponent: () => import('./components/products/product-needs-ordering.component').then((m) => m.ProductNeedsOrderingComponent)
      },
      {
        // The dedicated Supplier Orders page (/purchases/orders, issue #387) replaced this
        // Products-area listing; this redirect preserves the old bookmark/link instead of
        // keeping a second, diverging supplier-order listing implementation here.
        path: 'on-order',
        pathMatch: 'full',
        redirectTo: '/purchases/orders'
      }
    ]
  },
  {
    path: 'categories',
    title: 'Categories · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Inventory.Operate')],
    loadComponent: () => import('./components/categories/category-list.component').then((m) => m.CategoryListComponent)
  },
  {
    // Suppliers are purchasing work, so an Operator recording a purchase reaches this page; the
    // GST defaults editor on it is the one action it hides (issue #528).
    path: 'suppliers',
    title: 'Suppliers · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Purchasing.Operate')],
    loadComponent: () => import('./components/suppliers/supplier-list.component').then((m) => m.SupplierListComponent)
  },
  {
    // The machine list carries no `requireProvider` since issue #740 (child G1): a business keeps
    // its own machine records, which it creates, renames and deactivates with no provider at all,
    // so the page always has something to show. It hides its live stock, revenue and sync parts
    // itself while the shared availability answer refuses the fleet read.
    path: 'machines',
    title: 'Machines · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Inventory.Operate')],
    loadComponent: () => import('./components/machines/machine-list.component').then((m) => m.MachineListComponent)
  },
  {
    // The machine details page is still a live provider destination of issue #729: every panel on
    // it - stock, revenue, latest sales, Sync Restock - is a Nayax read, so `requireProvider` shows
    // the "needs a provider" page instead of a screen of refusals. It is declared last, after the
    // capability guard, so a role that does not include the page is sent to its own explanation
    // first. Giving it a local half belongs to the provider machine review (issue #742).
    // Plan-locked since issue #979: every panel here is a Nayax read, which needs the `Pro` plan
    // (`PlanFeature.SalesProviderIntegration`), checked before `requireProvider` so a business that
    // has not bought the connection is told to upgrade rather than to connect one upgrading would
    // make usable anyway.
    path: 'machines/:id',
    title: 'Machine Details · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('Inventory.Operate'),
      requirePlan('SalesProviderIntegration'),
      requireProvider('machineFleet')
    ],
    // Unsaved Sync Restock decisions ask before they are lost (issue #1392).
    canDeactivate: [confirmMachineDetailLeave],
    loadComponent: () => import('./components/machines/machine-detail.component').then((m) => m.MachineDetailComponent)
  },
  {
    // A site is known only from the fleet read's `CustomerID` (AGENTS.md § Site commissions), so the
    // site pages depend on the same read the machine pages do, and, since issue #979, on the same
    // `Pro` plan feature that read needs.
    path: 'sites',
    title: 'Sites · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('Inventory.Operate'),
      requirePlan('SalesProviderIntegration'),
      requireProvider('machineFleet')
    ],
    loadComponent: () => import('./components/sites/site-list.component').then((m) => m.SiteListComponent)
  },
  {
    path: 'sites/:id/products',
    title: 'Site Products · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('Inventory.Operate'),
      requirePlan('SalesProviderIntegration'),
      requireProvider('machineFleet')
    ],
    loadComponent: () => import('./components/sites/site-products.component').then((m) => m.SiteProductsComponent)
  },
  {
    path: 'purchases',
    title: 'Purchases · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Purchasing.Operate')],
    loadComponent: () => import('./components/purchases/purchase-list.component').then((m) => m.PurchaseListComponent)
  },
  {
    path: 'purchases/new',
    title: 'Add Purchase · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Purchasing.Operate')],
    // Unsaved purchase changes ask before they are lost (issue #1392).
    canDeactivate: [confirmPurchaseUploadLeave],
    loadComponent: () => import('./components/purchases/purchase-upload.component').then((m) => m.PurchaseUploadComponent)
  },
  {
    path: 'purchases/orders',
    title: 'Supplier Orders · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Purchasing.Operate')],
    loadComponent: () => import('./components/purchases/supplier-orders.component').then((m) => m.SupplierOrdersComponent)
  },
  {
    // The dedicated Edit purchase page (issue #475), which replaced the purchases table's inline
    // editor. It loads the purchase from this id, so the URL is bookmarkable and survives a refresh.
    // Declared after `purchases/new` and `purchases/orders`, which are two-segment paths this
    // three-segment pattern cannot shadow either way.
    path: 'purchases/:id/edit',
    title: 'Edit Purchase · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Purchasing.Operate')],
    // Unsaved purchase changes ask before they are lost (issue #1392).
    canDeactivate: [confirmPurchaseEditLeave],
    loadComponent: () =>
      import('./components/purchases/purchase-edit/purchase-edit-page.component').then((m) => m.PurchaseEditPageComponent)
  },
  {
    // The retired Reporting Dashboard page (issue #806, parent #803): its distinct capabilities -
    // transaction count, average sale and the expected-versus-actual reimbursement comparison, with
    // exports - now live on Bookkeeping, so the old address redirects there instead of serving its
    // own page. A string `redirectTo` only copies a query parameter it names itself (Angular's
    // `:name` placeholder convention), so a plain string here would silently drop every filter -
    // this returns a `UrlTree` built from the original request's own `queryParams` instead, which
    // carries whatever the old bookmark held (date, period, machine) forward untouched.
    // `/reports/bookkeeping`'s own guards below decide access, exactly as `/reports`'s guards once
    // did.
    path: 'reports',
    pathMatch: 'full',
    redirectTo: ({ queryParams }) => inject(Router).createUrlTree(['/reports/bookkeeping'], { queryParams })
  },
  {
    // Plan-locked since issue #979 on `PlanFeature.BookkeepingAndGstReports`, the `Starter` plan
    // feature `ReportsController`'s own `[RequirePlan]` declares for this action.
    path: 'reports/bookkeeping',
    title: 'Monthly Bookkeeping · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('Reports.View'),
      requirePlan('BookkeepingAndGstReports')
    ],
    loadComponent: () => import('./components/reports/bookkeeping-report.component').then((m) => m.BookkeepingReportComponent)
  },
  {
    // Daily, Transactions, Reconciliation, Machines and Products carry `requireProvider` since
    // issue #868, which supersedes decision P5 for exactly these five at the user's request: a
    // business with no Nayax connection at all sees the connection-required page here, as it
    // already did on Site Commissions. The feature is `providerRecords`, the narrowest dependency
    // there is - these reports read **stored** sales, so a connection whose read Nayax refused, and
    // credentials that stopped working, leave them open, and the history they report on is never
    // deleted. Bookkeeping and GST carry no provider guard at all. Like every provider guard it is
    // declared **after** `requireCapability`, so a role without `Reports.View` reaches its own
    // explanation rather than an invitation to connect a provider it still could not use.
    //
    // Since issue #979 each also carries `requirePlan('ProviderSalesReports')` - the `Pro` plan
    // feature `ReportsController`'s own `[RequirePlan]` declares for these actions - declared
    // **before** `requireProvider`, so a business that has not bought the plan is told to upgrade
    // rather than to connect a Nayax account upgrading would make usable anyway.
    path: 'reports/daily',
    title: 'Daily Sales / Reimbursement · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('Reports.View'),
      requirePlan('ProviderSalesReports'),
      requireProvider('providerRecords')
    ],
    loadComponent: () => import('./components/reports/daily-report.component').then((m) => m.DailyReportComponent)
  },
  {
    path: 'reports/transactions',
    title: 'Transaction Sales · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('Reports.View'),
      requirePlan('ProviderSalesReports'),
      requireProvider('providerRecords')
    ],
    loadComponent: () =>
      import('./components/reports/transaction-sales-report.component').then((m) => m.TransactionSalesReportComponent)
  },
  {
    path: 'reports/reconciliation',
    title: 'Nayax Reconciliation · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('Reports.View'),
      requirePlan('ProviderSalesReports'),
      requireProvider('providerRecords')
    ],
    loadComponent: () =>
      import('./components/reports/reconciliation-report.component').then((m) => m.ReconciliationReportComponent)
  },
  {
    path: 'reports/machines',
    title: 'Machine Profitability · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('Reports.View'),
      requirePlan('ProviderSalesReports'),
      requireProvider('providerRecords')
    ],
    loadComponent: () => import('./components/reports/machine-report.component').then((m) => m.MachineReportComponent)
  },
  {
    path: 'reports/products',
    title: 'Product Profitability · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('Reports.View'),
      requirePlan('ProviderSalesReports'),
      requireProvider('providerRecords')
    ],
    loadComponent: () => import('./components/reports/product-report.component').then((m) => m.ProductReportComponent)
  },
  {
    // Plan-locked since issue #979, on the same `Starter` feature as Bookkeeping above.
    path: 'reports/gst',
    title: 'GST / BAS Accounting Aid · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('Reports.View'),
      requirePlan('BookkeepingAndGstReports')
    ],
    loadComponent: () => import('./components/reports/gst-report.component').then((m) => m.GstReportComponent)
  },
  {
    // The site commission report is on `SiteCommissions.Manage`, not `Reports.View`: it is the
    // surface the agreements are maintained from, and the API draws the same line (issue #526).
    //
    // It is also the one report that is not a read of stored data: a site is known only from the
    // live fleet read, so with no usable provider it has no sites to report on and the API answers
    // `isAvailable: false` (issue #731). Issue #729 therefore locked it on the live fleet read,
    // which issue #868 left exactly as it is - it is the five reports over stored records that
    // joined it, on the narrower `providerRecords`. Since issue #979 it also carries
    // `requirePlan('SiteCommissions')` - the `Pro` plan feature `SiteCommissionsController` declares
    // for its whole controller - declared before the provider guard, for the same ordering reason.
    path: 'reports/site-commissions',
    title: 'Site Commissions · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('SiteCommissions.Manage'),
      requirePlan('SiteCommissions'),
      requireProvider('machineFleet')
    ],
    loadComponent: () =>
      import('./components/reports/site-commissions-report.component').then((m) => m.SiteCommissionsReportComponent)
  },
  {
    path: 'pick-list',
    title: 'Pick List · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('PickList.View')],
    // Typed refill quantities, planning work and an unconfirmed save all ask before a departure (issue #996).
    canDeactivate: [confirmPickListLeave],
    loadComponent: () => import('./components/pick-list/pick-list.component').then((m) => m.PickListComponent)
  },
  {
    path: 'take-inventory',
    title: 'Take Inventory · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Inventory.Operate')],
    loadComponent: () => import('./components/take-inventory/take-inventory.component').then((m) => m.TakeInventoryComponent)
  },
  {
    // The Admin link hub owns no workflow of its own, so it is offered to a member who holds any
    // of the capabilities its pages need rather than to one particular role.
    path: 'admin',
    title: 'Admin · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('Imports.Run', 'SiteCommissions.Manage', 'Integration.Manage', 'Data.Repair')
    ],
    loadComponent: () => import('./components/admin/admin.component').then((m) => m.AdminComponent)
  },
  {
    path: 'admin/imports',
    title: 'Imports · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Imports.Run')],
    loadComponent: () => import('./components/admin/imports/admin-imports.component').then((m) => m.AdminImportsComponent)
  },
  {
    // The dedicated Reimbursement Report page (issue #1152), reached from the Imports page's own
    // card and from its own sidebar entry. It carries exactly the three guards `/admin/imports`
    // carries - it is the same capability over the same imports - and deliberately no provider
    // guard: the page makes no Nayax call at all, reading and writing only this business's own
    // records, so it is reachable by URL for a business whose connection has stopped working. The
    // menu hides the entry instead, exactly as it hides Imports.
    path: 'admin/imports/reimbursement-report',
    title: 'Reimbursement Report · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Imports.Run')],
    loadComponent: () =>
      import('./components/admin/imports/reimbursement-report/reimbursement-report-page.component').then(
        (m) => m.ReimbursementReportPageComponent
      )
  },
  {
    // Deliberately **not** provider-locked (issue #869, the user's decision of 24 October 2026):
    // this page makes no Nayax call at all - `BackfillNayaxHistoricalSaleCosts` reads the Nayax cost
    // already stored on imported sales - so a disconnected business with imported history can still
    // recover those costs. It is the one Admin maintenance page over provider data that keeps no
    // provider guard, and that is a decision rather than an omission.
    path: 'admin/historical-cost-recovery',
    title: 'Nayax Historical Cost Recovery · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Data.Repair')],
    loadComponent: () =>
      import('./components/admin/historical-cost-recovery/historical-cost-recovery.component').then(
        (m) => m.HistoricalCostRecoveryComponent
      )
  },
  {
    // Provider-locked since issue #869: the transition preview reads the machines and then their
    // products from Nayax (`InventoryCostTransitionPreviewBuilder`), so with no usable connection
    // the page has no baseline to offer and shows the connection-required page instead. The feature
    // is the live fleet read, which is why credentials that stopped working lock it too - unlike the
    // five stored-record reports of issue #868. Declared **after** `requireCapability`, as every
    // provider guard is.
    path: 'admin/avco-transition',
    title: 'Inventory AVCO Transition Baseline · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('Data.Repair'),
      requireProvider('machineFleet')
    ],
    loadComponent: () =>
      import('./components/admin/avco-transition/avco-transition.component').then((m) => m.AvcoTransitionComponent)
  },
  {
    // The Nayax sales review (issue #1105): every member who can see the Dashboard can read it; the
    // page offers decisions only to an Owner, and the API enforces Data.Repair on each one.
    path: 'nayax-sales-review',
    title: 'Nayax sales to review · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Dashboard.View')],
    loadComponent: () =>
      import('./components/nayax-sale-review/nayax-sale-review-page.component').then((m) => m.NayaxSaleReviewPageComponent)
  },
  {
    path: 'admin/costing-repair',
    title: 'Costing Repair · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Data.Repair')],
    loadComponent: () =>
      import('./components/admin/costing-repair/costing-repair-page.component').then((m) => m.CostingRepairPageComponent)
  },
  {
    path: 'admin/historical-gst-classification',
    title: 'Historical GST Classification · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Data.Repair')],
    loadComponent: () =>
      import('./components/admin/historical-gst-classification/historical-gst-classification.component').then(
        (m) => m.HistoricalGstClassificationComponent
      )
  },
  {
    path: 'admin/nayax-sale-timestamp-repair',
    title: 'Nayax Sale Timestamp Repair · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Data.Repair')],
    loadComponent: () =>
      import('./components/admin/nayax-sale-timestamp-repair/nayax-sale-timestamp-repair.component').then(
        (m) => m.NayaxSaleTimestampRepairComponent
      )
  },
  {
    // The super-admin diagnostics page (issue #335), moved under /super-admin in issue #546.
    // `platformAdminGuard` asks the same platform-admin check the page itself asks on arrival and
    // redirects a refusal to the dashboard; entering this URL directly is still safe either way,
    // because the diagnostics API decides authority per request regardless of what the guard did.
    path: 'super-admin/diagnostics',
    title: 'Platform Diagnostics · Restockroo',
    canActivate: [MsalGuard, platformAdminGuard],
    loadComponent: () =>
      import('./components/admin/diagnostics/platform-diagnostics.component').then((m) => m.PlatformDiagnosticsComponent)
  },
  {
    // The old address (issue #335) redirects to its new home (issue #546) so existing bookmarks
    // and links keep working.
    path: 'admin/diagnostics',
    pathMatch: 'full',
    redirectTo: '/super-admin/diagnostics'
  },
  {
    // The Super Admin Businesses page (issue #546's placeholder, built in issue #547): approve,
    // reject, deactivate and reactivate a business, and release a member of a deactivated one.
    // Platform-admin authority, not a business role, decides it - the same `platformAdminGuard`
    // as the diagnostics route above, and for the same reason.
    path: 'super-admin/businesses',
    title: 'Businesses · Restockroo',
    canActivate: [MsalGuard, platformAdminGuard],
    loadComponent: () =>
      import('./components/super-admin/businesses/super-admin-businesses.component').then(
        (m) => m.SuperAdminBusinessesComponent
      )
  },
  {
    // The Super Admin Supplier presets page (issue #848): the one platform-wide list of suggested
    // suppliers, which #835 child C copies into each newly approved business. Platform-admin
    // authority, not a business role, decides it - the same `platformAdminGuard` as the two
    // super-admin routes above, and for the same reason.
    path: 'super-admin/supplier-presets',
    title: 'Supplier presets · Restockroo',
    canActivate: [MsalGuard, platformAdminGuard],
    loadComponent: () =>
      import('./components/super-admin/supplier-presets/super-admin-supplier-presets.component').then(
        (m) => m.SuperAdminSupplierPresetsComponent
      )
  },
  {
    // The Super Admin Supplier price review page (issue #928): the one place a person decides
    // anything about the shared supplier price catalogue - which master product a search was for,
    // whether a collector run's automatic match was right, and whether a supplier's listing is the
    // pack it claims to be. Platform-admin authority, not a business role, decides it - the same
    // `platformAdminGuard` as the three super-admin routes above, and for the same reason.
    path: 'super-admin/price-catalogue-review',
    title: 'Supplier price review · Restockroo',
    canActivate: [MsalGuard, platformAdminGuard],
    loadComponent: () =>
      import('./components/super-admin/price-catalogue-review/super-admin-price-catalogue-review.component').then(
        (m) => m.SuperAdminPriceCatalogueReviewComponent
      )
  },
  {
    // The Super Admin Master products page (issue #1023): the shared supplier price catalogue itself,
    // searchable and paged, with one product's supplier listings - read only, beside the review above
    // that is the one place anything about it is decided. Platform-admin authority, not a business
    // role, decides it - the same `platformAdminGuard` as the four super-admin routes above, and for
    // the same reason.
    path: 'super-admin/master-products',
    title: 'Master Products · Restockroo',
    canActivate: [MsalGuard, platformAdminGuard],
    loadComponent: () =>
      import('./components/super-admin/master-products/super-admin-master-products.component').then(
        (m) => m.SuperAdminMasterProductsComponent
      )
  },
  {
    // The Super Admin Menu Visibility page (issue #1151): which Admin maintenance destinations are
    // offered to anybody but a Super Admin. Platform-admin authority, not a business role, decides
    // it - the same `platformAdminGuard` as the five super-admin routes above, and for the same
    // reason - and it is deliberately never affected by the switches it manages, because an
    // administrator must always be able to switch one back on.
    path: 'super-admin/menu-visibility',
    title: 'Menu Visibility · Restockroo',
    canActivate: [MsalGuard, platformAdminGuard],
    loadComponent: () =>
      import('./components/super-admin/menu-visibility/super-admin-menu-visibility.component').then(
        (m) => m.SuperAdminMenuVisibilityComponent
      )
  },
  {
    path: 'admin/nayax-settings',
    title: 'Integrations · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Integration.Manage')],
    loadComponent: () =>
      import('./components/admin/nayax-settings/nayax-settings.component').then((m) => m.NayaxSettingsComponent)
  },
  {
    // Provider-locked since issue #869, on the same live fleet read as the site commission report:
    // this page's site picker is that read (`GET /api/sites`), and a site is known only from it, so
    // with no usable connection there is no site to write an agreement against. Declared **after**
    // `requireCapability`, so a role without `SiteCommissions.Manage` still reaches its own
    // explanation rather than an invitation to connect a provider it could not use.
    path: 'admin/site-commission-agreements',
    title: 'Site Commission Agreements · Restockroo',
    canActivate: [
      MsalGuard,
      accountStateGuard,
      requireCapability('SiteCommissions.Manage'),
      requireProvider('machineFleet')
    ],
    loadComponent: () =>
      import('./components/admin/site-commission-agreements/site-commission-agreements.component').then(
        (m) => m.SiteCommissionAgreementsComponent
      )
  },
  {
    // The Admin → Users page (issue #534): members and invite links, Owner-only.
    path: 'admin/users',
    title: 'Users · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Members.Manage')],
    loadComponent: () => import('./components/admin/users/admin-users.component').then((m) => m.AdminUsersComponent)
  },
  {
    // The Admin → Roles page (issue #530): a read-only explanation of what each role can access,
    // Owner-only.
    path: 'admin/roles',
    title: 'Roles · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Roles.View')],
    loadComponent: () => import('./components/admin/roles/roles.component').then((m) => m.RolesComponent)
  },
  {
    // The Admin → Business Settings page (issue #549): the business's own name, contact email,
    // ABN, GST registration and time zone, Owner-only.
    path: 'admin/business-settings',
    title: 'Business Settings · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Business.Manage')],
    loadComponent: () =>
      import('./components/admin/business-settings/business-settings.component').then(
        (m) => m.BusinessSettingsComponent
      )
  },
  {
    // Add expense (issue #1167): the card the register used to open above itself is now a page of
    // its own. It is a two-segment path, so Angular's exact matching keeps it clear of the
    // three-segment `expenses/:id/edit` whatever the declaration order.
    path: 'expenses/new',
    title: 'Add expense · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Expenses.Manage')],
    // Unsaved expense changes ask before they are lost (issue #1167).
    canDeactivate: [confirmExpenseFormLeave],
    loadComponent: () =>
      import('./components/expenses/expense-form-page.component').then((m) => m.ExpenseFormPageComponent)
  },
  {
    path: 'expenses/:id/edit',
    title: 'Edit expense · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Expenses.Manage')],
    // Unsaved expense changes ask before they are lost (issue #1167).
    canDeactivate: [confirmExpenseFormLeave],
    loadComponent: () =>
      import('./components/expenses/expense-form-page.component').then((m) => m.ExpenseFormPageComponent)
  },
  {
    path: 'expenses',
    title: 'Operating expenses · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Expenses.Manage')],
    loadComponent: () => import('./components/expenses/operating-expense.component').then((m) => m.OperatingExpenseComponent)
  },
  {
    // The Plan page (issue #970): the business's plan, storage and connected machines. It
    // declares Dashboard.View - every role and a support session hold it - because the catalogue,
    // the prices and the storage figures it shows are visible to every member, not gated by what a
    // role may do.
    path: 'plan',
    title: 'Plan · Restockroo',
    canActivate: [MsalGuard, accountStateGuard, requireCapability('Dashboard.View')],
    loadComponent: () => import('./components/plan/plan.component').then((m) => m.PlanComponent)
  },
  // Empty in every optimized build; the unoptimized dev/e2e servers add the #411 screenshot
  // fixture. Must stay above the wildcard, which would otherwise swallow it.
  ...designSystemRoutes,
  // The public Privacy Policy and Terms of Use pages (issues #1190 and #1214), in every build and
  // linked from the homepage footer. Must stay above the wildcard, which would otherwise swallow them.
  ...legalRoutes,
  // The public customer feedback page a machine sticker opens (issue #1412): no guard at all.
  ...feedbackRoutes,
  { path: '**', redirectTo: '' }
];
