import { MsalGuard, MsalService } from '@azure/msal-angular';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { CanActivateFn, Route, Router, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AccessService } from './access/access.service';
import { ACCESS_NOT_ALLOWED_PATH } from './access/capability.guard';
import { accountStateGuard } from './access/account-state.guard';
import { platformAdminGuard } from './access/platform-admin.guard';
import { AccessNotAllowedComponent } from './access/access-not-allowed.component';
import { AccessUnavailableComponent } from './access/access-unavailable.component';
import { BusinessApplicationComponent } from './access/business-application.component';
import { InviteAcceptanceComponent } from './access/invite-acceptance.component';
import { inviteTokenAddressBarGuard, pendingInviteTokenGuard } from './access/invite-address-bar.guard';
import { WelcomeComponent } from './access/welcome.component';
import { ApplicationPendingComponent } from './access/application-pending.component';
import { ApplicationRejectedComponent } from './access/application-rejected.component';
import { routes } from './app.routes';
import { FeedbackPageComponent } from './public/feedback/feedback-page.component';
import { PUBLIC_LAYOUT_DATA } from './public/public-layout';
import { ConfigService } from './services/config.service';
import { signInPageGuard } from './auth/sign-in-page.guard';
import { SignInComponent } from './auth/sign-in.component';
import { PLAN_LOCKED_PATH } from './access/plan-lock';
import { PlanLockedComponent } from './access/plan-locked.component';
import { PROVIDER_LOCKED_PATH } from './provider/provider-lock';
import { ProviderLockedComponent } from './provider/provider-locked.component';
import { StockHistoryPageComponent } from './components/stock/stock-history-page.component';
import { ProductFormComponent } from './components/products/product-form.component';
import { ProductImportPageComponent } from './components/products/product-import-page.component';
import { AdminImportsComponent } from './components/admin/imports/admin-imports.component';
import { ReimbursementReportPageComponent } from './components/admin/imports/reimbursement-report/reimbursement-report-page.component';
import { HistoricalCostRecoveryComponent } from './components/admin/historical-cost-recovery/historical-cost-recovery.component';
import { AvcoTransitionComponent } from './components/admin/avco-transition/avco-transition.component';
import { CostingRepairPageComponent } from './components/admin/costing-repair/costing-repair-page.component';
import { HistoricalGstClassificationComponent } from './components/admin/historical-gst-classification/historical-gst-classification.component';
import { NayaxSaleTimestampRepairComponent } from './components/admin/nayax-sale-timestamp-repair/nayax-sale-timestamp-repair.component';
import { PlatformDiagnosticsComponent } from './components/admin/diagnostics/platform-diagnostics.component';
import { SuperAdminBusinessesComponent } from './components/super-admin/businesses/super-admin-businesses.component';
import { SuperAdminSupplierPresetsComponent } from './components/super-admin/supplier-presets/super-admin-supplier-presets.component';
import { SuperAdminPriceCatalogueReviewComponent } from './components/super-admin/price-catalogue-review/super-admin-price-catalogue-review.component';
import { SuperAdminMasterProductsComponent } from './components/super-admin/master-products/super-admin-master-products.component';
import { SuperAdminMenuVisibilityComponent } from './components/super-admin/menu-visibility/super-admin-menu-visibility.component';
import { AdminUsersComponent } from './components/admin/users/admin-users.component';
import { RolesComponent } from './components/admin/roles/roles.component';
import { BusinessSettingsComponent } from './components/admin/business-settings/business-settings.component';
import { PlanComponent } from './components/plan/plan.component';
import { PurchaseEditPageComponent } from './components/purchases/purchase-edit/purchase-edit-page.component';
import { PurchaseListComponent } from './components/purchases/purchase-list.component';
import { PurchaseUploadComponent } from './components/purchases/purchase-upload.component';
import { SupplierOrdersComponent } from './components/purchases/supplier-orders.component';
import { ExpenseFormPageComponent } from './components/expenses/expense-form-page.component';
import { OperatingExpenseComponent } from './components/expenses/operating-expense.component';
import { confirmExpenseFormLeave } from './components/expenses/expense-form-leave.guard';

/** A stand-in for whichever page a guard under test is mounted in front of. */
@Component({ standalone: true, template: 'guarded page' })
class GuardedPageComponent {}

/**
 * Navigates a route guarded by `guard` alone, with a capability set holding exactly `capabilities`,
 * and answers where the router ended up. `AccessService` is doubled at its one guard-facing method
 * (`allowsAny`), whose own behaviour - including the fail-open rule for an unread set - is driven in
 * `access/capability.guard.spec.ts` against the real service.
 */
async function navigateWithCapability(guard: CanActivateFn, capabilities: readonly string[]): Promise<string> {
  // Each navigation gets its own module: two in one test are two separate capability sets.
  TestBed.resetTestingModule();
  await TestBed.configureTestingModule({
    providers: [
      provideRouter([
        { path: 'target', component: GuardedPageComponent, canActivate: [guard] },
        { path: ACCESS_NOT_ALLOWED_PATH, component: AccessNotAllowedComponent }
      ]),
      {
        provide: AccessService,
        useValue: {
          allowsAny: (required: readonly string[]) => of(required.some((name) => capabilities.includes(name)))
        }
      }
    ]
  }).compileComponents();

  const router = TestBed.inject(Router);
  await router.navigateByUrl('/target');
  return router.url;
}

function route(path: string): Route {
  const match = routes.find((candidate) => candidate.path === path);
  expect(match).toBeDefined();
  return match!;
}

async function loadedComponent(path: string): Promise<unknown> {
  const loader = route(path).loadComponent;
  expect(loader).toBeDefined();
  return loader!();
}

describe('Stock History routes', () => {
  it('serves the global Stock History page at /stock-history, behind authentication', async () => {
    expect(route('stock-history').canActivate).toContain(MsalGuard);
    await expect(loadedComponent('stock-history')).resolves.toBe(StockHistoryPageComponent);
  });

  /**
   * The product "Stock" links in the product lists point at /products/:id/stock. That entry point
   * keeps working and reaches the global page, which preselects the product from the route
   * parameter (see stock-history-page.component.spec.ts).
   */
  it('keeps the legacy product entry point and resolves it to the same page', async () => {
    expect(route('products/:id/stock').canActivate).toContain(MsalGuard);
    await expect(loadedComponent('products/:id/stock')).resolves.toBe(StockHistoryPageComponent);
  });
});

describe('Purchase edit route (issue #475)', () => {
  it('serves the dedicated Edit purchase page at /purchases/:id/edit, behind authentication', async () => {
    expect(route('purchases/:id/edit').canActivate).toContain(MsalGuard);
    await expect(loadedComponent('purchases/:id/edit')).resolves.toBe(PurchaseEditPageComponent);
  });

  /**
   * `purchases/new` and `purchases/orders` are two-segment paths, so the three-segment edit pattern
   * cannot shadow them in either declaration order. This pins that none of the purchase routes
   * started resolving to a different page when the edit route arrived.
   */
  it('leaves the existing purchase routes resolving to their own pages', async () => {
    await expect(loadedComponent('purchases')).resolves.toBe(PurchaseListComponent);
    await expect(loadedComponent('purchases/new')).resolves.toBe(PurchaseUploadComponent);
    await expect(loadedComponent('purchases/orders')).resolves.toBe(SupplierOrdersComponent);
  });
});

/**
 * Add expense and Edit expense (issue #1167), which replaced the card the `/expenses` register used
 * to open above itself. Both carry exactly the three guards `/expenses` carries - the same
 * capability over the same expenses - and the leave guard that asks before unsaved changes are lost.
 */
describe('Expense form routes (issue #1167)', () => {
  afterEach(() => TestBed.resetTestingModule());

  it('serves the Add expense page at /expenses/new, behind the three Expenses.Manage guards', async () => {
    const guards = route('expenses/new').canActivate ?? [];

    expect(guards).toHaveLength(3);
    expect(guards[0]).toBe(MsalGuard);
    expect(guards[1]).toBe(accountStateGuard);
    await expect(loadedComponent('expenses/new')).resolves.toBe(ExpenseFormPageComponent);
  });

  it('serves the Edit expense page at /expenses/:id/edit, behind the same three guards', async () => {
    const guards = route('expenses/:id/edit').canActivate ?? [];

    expect(guards).toHaveLength(3);
    expect(guards[0]).toBe(MsalGuard);
    expect(guards[1]).toBe(accountStateGuard);
    await expect(loadedComponent('expenses/:id/edit')).resolves.toBe(ExpenseFormPageComponent);
  });

  it('requires Expenses.Manage, and nothing else, on both pages', async () => {
    for (const path of ['expenses/new', 'expenses/:id/edit']) {
      const capabilityGuard = (route(path).canActivate ?? [])[2] as CanActivateFn;

      expect(await navigateWithCapability(capabilityGuard, ['Expenses.Manage'])).toBe('/target');
      expect(await navigateWithCapability(capabilityGuard, ['Inventory.Operate', 'Reports.View'])).toBe(
        `/${ACCESS_NOT_ALLOWED_PATH}`
      );
    }
  });

  it('asks before unsaved expense changes are lost, on both pages', () => {
    expect(route('expenses/new').canDeactivate).toEqual([confirmExpenseFormLeave]);
    expect(route('expenses/:id/edit').canDeactivate).toEqual([confirmExpenseFormLeave]);
  });

  it('leaves /expenses resolving to the register, which keeps no leave guard of its own', async () => {
    await expect(loadedComponent('expenses')).resolves.toBe(OperatingExpenseComponent);
    expect(route('expenses').canDeactivate).toBeUndefined();
  });
});

describe('Admin Imports route (issue #389)', () => {
  it('serves the dedicated Admin Imports page at /admin/imports, behind authentication', async () => {
    expect(route('admin/imports').canActivate).toContain(MsalGuard);
    await expect(loadedComponent('admin/imports')).resolves.toBe(AdminImportsComponent);
  });
});

/**
 * The dedicated Reimbursement Report page (issue #1152), which hosts #1149's ZIP upload, its job
 * status list and the pending reimbursement XML import that used to run on Admin → Imports. It
 * carries exactly the three guards `/admin/imports` carries - the same capability over the same
 * imports - and no provider guard: the page makes no Nayax call at all, so a business whose
 * connection has stopped working can still reach it by URL. The menu hides the entry instead.
 */
describe('Reimbursement Report route (issue #1152)', () => {
  const PATH = 'admin/imports/reimbursement-report';

  afterEach(() => TestBed.resetTestingModule());

  it('serves the page behind three guards, authentication and account state first', async () => {
    const guards = route(PATH).canActivate ?? [];

    expect(guards).toHaveLength(3);
    expect(guards[0]).toBe(MsalGuard);
    expect(guards[1]).toBe(accountStateGuard);
    await expect(loadedComponent(PATH)).resolves.toBe(ReimbursementReportPageComponent);
  });

  /**
   * And the third guard is the capability itself, driven rather than only counted: a member holding
   * `Imports.Run` reaches the page, and one holding every other capability but that is sent to the
   * access-not-allowed page. The guard is presentation either way - every endpoint behind the page
   * checks the same capability itself (`capability.guard.ts`) - but a page the wrong role is shown
   * is still a defect.
   */
  it('requires Imports.Run, and nothing else, through its capability guard', async () => {
    const capabilityGuard = (route(PATH).canActivate ?? [])[2] as CanActivateFn;

    expect(await navigateWithCapability(capabilityGuard, ['Imports.Run'])).toBe('/target');
    expect(await navigateWithCapability(capabilityGuard, ['Data.Repair', 'Reports.View'])).toBe(
      `/${ACCESS_NOT_ALLOWED_PATH}`
    );
  });

  /**
   * Three segments against `/admin/imports`'s two, so Angular's exact matching keeps them apart
   * whatever the declaration order, and the Imports page still serves its own URL.
   */
  it('leaves /admin/imports resolving to the Imports page', async () => {
    await expect(loadedComponent('admin/imports')).resolves.toBe(AdminImportsComponent);
  });
});

/**
 * The dedicated Import products page (issue #888), which hosts the catalogue review Admin → Imports
 * used to open as a panel. It carries exactly the three guards `/admin/imports` carries, because it
 * is the same import behind the same capability, and no provider guard: a connection that cannot
 * serve the catalogue is answered by the review's own unavailable handling.
 */
describe('Product import route (issue #888)', () => {
  it('serves the dedicated Import products page at /products/import, behind the three Imports.Run guards', async () => {
    const guards = route('products/import').canActivate ?? [];

    expect(guards).toHaveLength(3);
    expect(guards[0]).toBe(MsalGuard);
    expect(guards[1]).toBe(accountStateGuard);
    await expect(loadedComponent('products/import')).resolves.toBe(ProductImportPageComponent);
  });

  /**
   * It is declared above the `products` shell, so it does not inherit the shell's
   * `Inventory.Operate` requirement, and a member who may import but not operate inventory still
   * reaches it. Being a two-segment path, exact matching also keeps it clear of the three-segment
   * `products/:id/...` routes whatever the declaration order.
   */
  it('is declared before the products shell and resolves to its own page, not a product-id route', async () => {
    const paths = routes.map((candidate) => candidate.path);

    expect(paths.indexOf('products/import')).toBeGreaterThanOrEqual(0);
    expect(paths.indexOf('products/import')).toBeLessThan(paths.indexOf('products'));
    expect(route('products/import').canActivate).not.toBe(route('products').canActivate);
    await expect(loadedComponent('products/:id/edit')).resolves.toBe(ProductFormComponent);
  });
});

describe('Admin Users route (issue #534)', () => {
  it('serves the dedicated Admin Users page at /admin/users, behind authentication', async () => {
    expect(route('admin/users').canActivate).toContain(MsalGuard);
    await expect(loadedComponent('admin/users')).resolves.toBe(AdminUsersComponent);
  });
});

describe('Admin Roles route (issue #530)', () => {
  it('serves the dedicated Admin Roles page at /admin/roles, behind authentication and Roles.View', async () => {
    expect(route('admin/roles').canActivate).toContain(MsalGuard);
    await expect(loadedComponent('admin/roles')).resolves.toBe(RolesComponent);
  });
});

describe('Plan route (issue #970)', () => {
  it('serves the Plan page at /plan, behind authentication and Dashboard.View - every role holds it', async () => {
    const guards = route('plan').canActivate ?? [];

    expect(guards).toHaveLength(3);
    expect(guards[0]).toBe(MsalGuard);
    expect(guards[1]).toBe(accountStateGuard);
    await expect(loadedComponent('plan')).resolves.toBe(PlanComponent);
  });
});

describe('Admin Business Settings route (issue #549)', () => {
  it('serves the dedicated Business Settings page at /admin/business-settings, behind authentication and Business.Manage', async () => {
    expect(route('admin/business-settings').canActivate).toContain(MsalGuard);
    await expect(loadedComponent('admin/business-settings')).resolves.toBe(BusinessSettingsComponent);
  });
});

describe('Admin costing and maintenance routes (issue #390)', () => {
  it('serves the dedicated Nayax Historical Cost Recovery page, behind authentication', async () => {
    expect(route('admin/historical-cost-recovery').canActivate).toContain(MsalGuard);
    await expect(loadedComponent('admin/historical-cost-recovery')).resolves.toBe(HistoricalCostRecoveryComponent);
  });

  it('serves the dedicated Inventory AVCO Transition Baseline page, behind authentication', async () => {
    expect(route('admin/avco-transition').canActivate).toContain(MsalGuard);
    await expect(loadedComponent('admin/avco-transition')).resolves.toBe(AvcoTransitionComponent);
  });

  it('serves the dedicated Costing Repair page, behind authentication', async () => {
    expect(route('admin/costing-repair').canActivate).toContain(MsalGuard);
    await expect(loadedComponent('admin/costing-repair')).resolves.toBe(CostingRepairPageComponent);
  });

  it('serves the dedicated Historical GST Classification page, behind authentication (issue #433)', async () => {
    expect(route('admin/historical-gst-classification').canActivate).toContain(MsalGuard);
    await expect(loadedComponent('admin/historical-gst-classification')).resolves.toBe(
      HistoricalGstClassificationComponent
    );
  });

  /**
   * The Nayax Sale Timestamp Repair page (#487, the UI over #472's Preview/Apply API) is routed
   * like every other Admin maintenance page, so the URL is reachable directly by an authenticated
   * operator; the API authorizes and business-scopes both of its requests itself.
   */
  it('serves the dedicated Nayax Sale Timestamp Repair page, behind authentication (issue #487)', async () => {
    expect(route('admin/nayax-sale-timestamp-repair').canActivate).toContain(MsalGuard);
    await expect(loadedComponent('admin/nayax-sale-timestamp-repair')).resolves.toBe(
      NayaxSaleTimestampRepairComponent
    );
  });

  /**
   * The super-admin diagnostics page (#335), moved under `/super-admin` in issue #546.
   * `platformAdminGuard` asks the same platform-admin check the page itself asks on arrival, so
   * entering the URL directly still reaches a page that shows a refusal, not data, whichever of
   * the two answers first.
   */
  it('serves the Platform Diagnostics page behind the platform-admin guard, not a frontend role (issues #335, #546)', async () => {
    expect(route('super-admin/diagnostics').canActivate).toEqual([MsalGuard, platformAdminGuard]);
    await expect(loadedComponent('super-admin/diagnostics')).resolves.toBe(PlatformDiagnosticsComponent);
  });

  /** The old address (#335) redirects to its new home (#546) rather than serving the page. */
  it('redirects the old /admin/diagnostics address to /super-admin/diagnostics', () => {
    const redirect = route('admin/diagnostics');

    expect(redirect.redirectTo).toBe('/super-admin/diagnostics');
    expect(redirect.pathMatch).toBe('full');
    expect(redirect.canActivate).toBeUndefined();
  });

  /**
   * The retired Reporting Dashboard page (issue #806, parent #803): its distinct capabilities now
   * live on Bookkeeping, so its old address redirects there instead of serving its own page. See
   * `reporting-dashboard-redirect.spec.ts` for the query-preservation and access-control behaviour
   * this wiring produces once the router runs it.
   */
  it('redirects the old /reports address to /reports/bookkeeping, with no guard of its own', () => {
    const redirect = route('reports');

    // A redirect function, not a plain string, so the original query string survives - see the
    // comment beside it in `app.routes.ts` and `reporting-dashboard-redirect.spec.ts`.
    expect(typeof redirect.redirectTo).toBe('function');
    expect(redirect.pathMatch).toBe('full');
    expect(redirect.canActivate).toBeUndefined();
    expect(redirect.loadComponent).toBeUndefined();
  });

  /**
   * `/admin` keeps its own address rather than redirecting: the Dashboard and each dedicated
   * page's "Back to Admin" link still point at it, alongside the sidebar's Admin group (#391).
   */
  it('keeps /admin as the Admin landing page rather than redirecting it', async () => {
    const admin = route('admin');
    expect(admin.redirectTo).toBeUndefined();
    expect(admin.canActivate).toContain(MsalGuard);
  });
});

/**
 * Capability route guards (issue #528). They are presentation only - every endpoint behind every
 * page checks the same capability itself - but a page nobody's role allows must not be left
 * rendering a screen full of refusals, so each authenticated route declares one alongside
 * `MsalGuard`.
 */
describe('capability route guards (issue #528)', () => {
  function authenticatedRoutes(): Route[] {
    return routes.filter((candidate) => (candidate.canActivate ?? []).includes(MsalGuard));
  }

  /**
   * `/access-not-allowed` is where a capability guard *sends* a member, so guarding it by one
   * would send them away from their own explanation, and `/needs-provider` (issue #729) and
   * `/needs-plan` (issue #979) are there for exactly the same reason - with the added one that the
   * destinations redirecting to either need different capabilities, each already checked by the
   * capability guard that ran before `requireProvider` or `requirePlan`. The account-state routing
   * destinations and the invite route (issue #529) are the other exceptions, with the business
   * application form (issue #543) that those destinations link to, for the same reason
   * `accountStateGuard` is absent from them - see the `account-state routing and the global 403
   * handler` describe block below. `/super-admin/diagnostics` is decided by the diagnostics API per
   * request rather than by any business role (issue #335) and carries `platformAdminGuard` instead
   * (issue #546, see the describe block below), so it is guarded but not by a capability and does
   * not appear here.
   */
  it('guards every authenticated route with a capability, except the ones that cannot carry one', () => {
    const unguarded = authenticatedRoutes()
      .filter((candidate) => (candidate.canActivate ?? []).length < 2)
      .map((candidate) => candidate.path ?? '');

    expect(unguarded).toEqual([
      ACCESS_NOT_ALLOWED_PATH,
      PROVIDER_LOCKED_PATH,
      PLAN_LOCKED_PATH,
      'welcome',
      'application-pending',
      'application-rejected',
      'access-unavailable',
      'apply',
      'invite'
    ]);
  });

  it('keeps MsalGuard first on every route it guards, so authentication is still decided first', () => {
    for (const candidate of authenticatedRoutes()) {
      expect((candidate.canActivate ?? [])[0]).toBe(MsalGuard);
    }
  });

  it('serves the access-not-allowed page behind authentication alone', async () => {
    expect(route(ACCESS_NOT_ALLOWED_PATH).canActivate).toContain(MsalGuard);
    await expect(loadedComponent(ACCESS_NOT_ALLOWED_PATH)).resolves.toBe(AccessNotAllowedComponent);
  });

  it('keeps the public Entra callback route free of any guard', () => {
    expect(route('auth').canActivate).toBeUndefined();
  });
});

/**
 * Account-state routing (issue #529): `accountStateGuard` runs before the capability guard on
 * every business route, so the account-state read settles before that page's own business calls
 * ever run, and it is absent from the routes it would otherwise send somebody straight back to.
 */
describe('account-state routing (issue #529)', () => {
  function capabilityGuardedRoutes(): Route[] {
    return routes.filter((candidate) => (candidate.canActivate ?? []).length >= 3);
  }

  const bypassPaths = [
    'welcome',
    'application-pending',
    'application-rejected',
    'access-unavailable',
    'apply',
    'invite'
  ];

  it('puts accountStateGuard second, after MsalGuard and before the capability guard, on every business route', () => {
    for (const candidate of capabilityGuardedRoutes()) {
      const guards = candidate.canActivate ?? [];
      expect(guards[0]).toBe(MsalGuard);
      expect(guards[1]).toBe(accountStateGuard);
    }
  });

  it('carries no accountStateGuard on the account-state destinations or the invite route', () => {
    for (const path of bypassPaths) {
      expect(route(path).canActivate ?? []).not.toContain(accountStateGuard);
    }
  });

  it('serves the welcome, application-pending and application-rejected pages, behind authentication alone (issue #542)', () => {
    expect(route('welcome').canActivate).toEqual([MsalGuard]);
    expect(route('welcome').component).toBe(WelcomeComponent);
    expect(route('application-pending').canActivate).toEqual([MsalGuard]);
    expect(route('application-pending').component).toBe(ApplicationPendingComponent);
    expect(route('application-rejected').canActivate).toEqual([MsalGuard]);
    expect(route('application-rejected').component).toBe(ApplicationRejectedComponent);
  });

  it('serves the invite acceptance page behind authentication alone (issue #535)', async () => {
    expect(route('invite').canActivate).toEqual([MsalGuard]);
    await expect(loadedComponent('invite')).resolves.toBe(InviteAcceptanceComponent);
  });

  it('never activates an invite link itself, so MsalGuard never sees its token (issue #681)', () => {
    expect(route('invite/:token').canMatch).toEqual([inviteTokenAddressBarGuard]);
    expect(route('invite/:token').canActivate).toBeUndefined();
    expect(route('invite').canMatch).toEqual([pendingInviteTokenGuard]);
  });

  it('serves the business application form at /apply, behind authentication alone (issue #543)', () => {
    expect(route('apply').canActivate).toEqual([MsalGuard]);
    expect(route('apply').component).toBe(BusinessApplicationComponent);
  });

  it('serves the real access-unavailable page, behind authentication alone', () => {
    expect(route('access-unavailable').canActivate).toEqual([MsalGuard]);
    expect(route('access-unavailable').component).toBe(AccessUnavailableComponent);
  });
});

/**
 * `/super-admin/*` routing (issue #546). `platformAdminGuard` is neither a capability guard nor
 * `accountStateGuard`: platform-admin authority has nothing to do with business membership or
 * role, so a refusal belongs on the dashboard, never on a membership-handling destination.
 */
describe('super-admin routing (issue #546)', () => {
  it('guards /super-admin/diagnostics with MsalGuard then platformAdminGuard, and nothing else', () => {
    expect(route('super-admin/diagnostics').canActivate).toEqual([MsalGuard, platformAdminGuard]);
  });

  it('carries no accountStateGuard, because platform-admin authority is independent of membership', () => {
    expect(route('super-admin/diagnostics').canActivate ?? []).not.toContain(accountStateGuard);
  });

  /** The Businesses page (issue #547) is guarded exactly like diagnostics, for the same reason. */
  it('guards /super-admin/businesses with MsalGuard then platformAdminGuard, and nothing else', () => {
    expect(route('super-admin/businesses').canActivate).toEqual([MsalGuard, platformAdminGuard]);
  });

  it('carries no accountStateGuard on /super-admin/businesses either', () => {
    expect(route('super-admin/businesses').canActivate ?? []).not.toContain(accountStateGuard);
  });

  it('loads the Super Admin Businesses page component', async () => {
    await expect(loadedComponent('super-admin/businesses')).resolves.toBe(SuperAdminBusinessesComponent);
  });

  /**
   * The Supplier presets page (issue #848) is guarded exactly like the two above, for the same
   * reason: its authority is the platform-admin check and no business role or membership.
   */
  it('guards /super-admin/supplier-presets with MsalGuard then platformAdminGuard, and nothing else', () => {
    expect(route('super-admin/supplier-presets').canActivate).toEqual([MsalGuard, platformAdminGuard]);
  });

  it('carries no accountStateGuard on /super-admin/supplier-presets either', () => {
    expect(route('super-admin/supplier-presets').canActivate ?? []).not.toContain(accountStateGuard);
  });

  it('loads the Super Admin Supplier presets page component', async () => {
    await expect(loadedComponent('super-admin/supplier-presets')).resolves.toBe(SuperAdminSupplierPresetsComponent);
  });

  /**
   * The Supplier price review page (issue #928) is guarded exactly like the three above, for the
   * same reason: its authority is the platform-admin check and no business role or membership. It
   * decides the shared catalogue, which belongs to no business at all.
   */
  it('guards /super-admin/price-catalogue-review with MsalGuard then platformAdminGuard, and nothing else', () => {
    expect(route('super-admin/price-catalogue-review').canActivate).toEqual([MsalGuard, platformAdminGuard]);
  });

  it('carries no accountStateGuard on /super-admin/price-catalogue-review either', () => {
    expect(route('super-admin/price-catalogue-review').canActivate ?? []).not.toContain(accountStateGuard);
  });

  it('loads the Super Admin Supplier price review page component', async () => {
    await expect(loadedComponent('super-admin/price-catalogue-review')).resolves.toBe(
      SuperAdminPriceCatalogueReviewComponent
    );
  });

  /**
   * The Master products page (issue #1023) is guarded exactly like the four above, for the same
   * reason: its authority is the platform-admin check and no business role or membership. It reads
   * the shared catalogue, which belongs to no business at all.
   */
  it('guards /super-admin/master-products with MsalGuard then platformAdminGuard, and nothing else', () => {
    expect(route('super-admin/master-products').canActivate).toEqual([MsalGuard, platformAdminGuard]);
  });

  it('carries no accountStateGuard on /super-admin/master-products either', () => {
    expect(route('super-admin/master-products').canActivate ?? []).not.toContain(accountStateGuard);
  });

  it('loads the Super Admin Master products page component', async () => {
    await expect(loadedComponent('super-admin/master-products')).resolves.toBe(SuperAdminMasterProductsComponent);
  });

  /**
   * The Menu Visibility page (issue #1151) is guarded exactly like the five above, for the same
   * reason: its authority is the platform-admin check and no business role or membership. It is also
   * the page the Admin switches are managed from, so it must never be reachable only *because*
   * something was switched on - and the switches never apply to a Super Admin destination.
   */
  it('guards /super-admin/menu-visibility with MsalGuard then platformAdminGuard, and nothing else', () => {
    expect(route('super-admin/menu-visibility').canActivate).toEqual([MsalGuard, platformAdminGuard]);
  });

  it('carries no accountStateGuard on /super-admin/menu-visibility either', () => {
    expect(route('super-admin/menu-visibility').canActivate ?? []).not.toContain(accountStateGuard);
  });

  it('loads the Super Admin Menu visibility page component', async () => {
    await expect(loadedComponent('super-admin/menu-visibility')).resolves.toBe(SuperAdminMenuVisibilityComponent);
  });
});

/**
 * The live provider routes and the "needs a provider" page (issue #729, child E2 of issue #329).
 *
 * `requireProvider` is presentation exactly as the capability guard is: each endpoint behind these
 * pages resolves the business's own Nayax credentials and answers for itself. What the guard adds is
 * that the URL behaves like the locked menu entry - typing `/machines` with no provider reaches one
 * explanation instead of a page of refusals.
 */
describe('provider-locked routes (issues #729, #868)', () => {
  /**
   * The live provider destinations. `machines` left this list in issue #740: the machine list page
   * now has the business's own machine records to show and its own create/rename/deactivate actions,
   * so it carries no provider guard. The machine **details** page still does - every panel on it is
   * a Nayax read - and giving it a local half belongs to the provider machine review (issue #742).
   *
   * The five reports over stored provider records joined it in issue #868, on `providerRecords`
   * rather than on a live read: see `PROVIDER_RECORD_REPORT_PATHS` below.
   */
  const lockedPaths = ['machines/:id', 'sites', 'sites/:id/products', 'reports/site-commissions'];

  /** The five reports issue #868 locks while the business has no Nayax connection at all. */
  const PROVIDER_RECORD_REPORT_PATHS = [
    'reports/daily',
    'reports/transactions',
    'reports/reconciliation',
    'reports/machines',
    'reports/products'
  ];

  /**
   * **Bookkeeping and GST stay unlocked** (issue #868): they are the two reports a business with no
   * Nayax connection keeps, so they carry no provider guard at all and report their own
   * availability states instead (issues #730 and #731).
   *
   * `reports` itself is absent since issue #806: it no longer serves a page of its own, so it
   * carries no guard at all - see the "retired Reporting Dashboard redirect" tests below.
   */
  const unlockedReportPaths = ['reports/bookkeeping', 'reports/gst'];

  it('serves the needs-a-provider page behind authentication alone', async () => {
    expect(route(PROVIDER_LOCKED_PATH).canActivate).toEqual([MsalGuard]);
    await expect(loadedComponent(PROVIDER_LOCKED_PATH)).resolves.toBe(ProviderLockedComponent);
  });

  /**
   * Every one of these routes also carries `requirePlan` since issue #979, declared **after** the
   * capability guard and **before** `requireProvider` - the order of checks is role, then plan,
   * then connection - so the length and the order asserted here grew by one guard without the
   * provider guard's own position (last) changing.
   */
  it('guards every live provider route, after its capability guard rather than before it', () => {
    for (const path of [...lockedPaths, ...PROVIDER_RECORD_REPORT_PATHS]) {
      const guards = route(path).canActivate ?? [];

      expect(guards).toHaveLength(5);
      expect(guards[0]).toBe(MsalGuard);
      expect(guards[1]).toBe(accountStateGuard);
      // The capability guard stays third, and the plan guard fourth, so a role that does not
      // include the page is sent to its own explanation rather than told to upgrade or connect a
      // provider it still could not use.
      expect(guards[2]).not.toBe(guards[3]);
      expect(guards[3]).not.toBe(guards[4]);
      expect(guards[2]).not.toBe(guards[4]);
    }
  });

  /**
   * Issue #868 supersedes decision P5 for exactly these five: each declares `requireProvider`
   * **after** `requireCapability('Reports.View')` and, since issue #979, `requirePlan`, so a member
   * without that capability still reaches the access-not-allowed page rather than an invitation to
   * upgrade or connect Nayax.
   */
  it('guards the five stored-record reports with a provider guard declared last', () => {
    for (const path of PROVIDER_RECORD_REPORT_PATHS) {
      const guards = route(path).canActivate ?? [];

      expect(guards).toHaveLength(5);
      expect(guards[0]).toBe(MsalGuard);
      expect(guards[1]).toBe(accountStateGuard);
      expect(guards[4]).not.toBe(guards[3]);
      expect(guards[4]).not.toBe(guards[2]);
    }
  });

  /**
   * Bookkeeping and GST carry no provider guard, but do carry `requirePlan('BookkeepingAndGstReports')`
   * since issue #979 - the `Starter` plan feature `ReportsController`'s own `[RequirePlan]` declares
   * for these two actions.
   */
  it('leaves Bookkeeping and GST with no provider guard, but a plan guard', () => {
    for (const path of unlockedReportPaths) {
      const guards = route(path).canActivate ?? [];

      expect(guards).toHaveLength(4);
      expect(guards[0]).toBe(MsalGuard);
      expect(guards[1]).toBe(accountStateGuard);
      expect(guards[3]).not.toBe(guards[2]);
    }
  });

  /**
   * The machine list opens with no provider (issue #740): it carries authentication, the account
   * state and the capability, and no provider guard, so a business that never connected Nayax
   * reaches its own machine records rather than the "needs a provider" page.
   */
  it('leaves the machine list with no provider guard, keeping its capability guard', () => {
    const guards = route('machines').canActivate ?? [];

    expect(guards).toHaveLength(3);
    expect(guards[0]).toBe(MsalGuard);
    expect(guards[1]).toBe(accountStateGuard);
  });

  /**
   * The provider repair and admin tools are hidden from the menu (issue #729) and no more than
   * that: their URLs keep working exactly as before, because each one's API authorizes and answers
   * for itself and page behaviour is out of this issue's scope.
   */
  it('leaves the Nayax imports and the sale timestamp repair routes unguarded by the provider', () => {
    expect(route('admin/imports').canActivate).toHaveLength(3);
    // The Reimbursement Report page (issue #1152) is hidden from the menu the same way and keeps
    // its URL working for the same reason.
    expect(route('admin/imports/reimbursement-report').canActivate).toHaveLength(3);
    expect(route('admin/nayax-sale-timestamp-repair').canActivate).toHaveLength(3);
  });

  it('keeps the Integrations page reachable, because it is where a connection is made', () => {
    expect(route('admin/nayax-settings').canActivate).toHaveLength(3);
  });
});

/**
 * The two Admin destinations issue #869 locks: Site Commission Agreements, whose site picker is the
 * live fleet read, and the Inventory AVCO Transition Baseline, whose preview reads the machines and
 * their products. Both declare the live fleet read, so a business with no usable connection sees the
 * same connection-required page Site Commissions already showed.
 *
 * Nayax Historical Cost Recovery deliberately stays unlocked (the user's decision of 24 October
 * 2026): it makes no Nayax call at all - it reads the Nayax cost already stored on imported sales -
 * so a disconnected business with imported history can still recover those costs.
 */
describe('provider-locked Admin routes (issue #869)', () => {
  const LOCKED_ADMIN_PATHS = ['admin/site-commission-agreements', 'admin/avco-transition'];

  it.each(LOCKED_ADMIN_PATHS)('guards /%s with a provider guard declared after its capability guard', (path) => {
    const guards = route(path).canActivate ?? [];

    expect(guards).toHaveLength(4);
    expect(guards[0]).toBe(MsalGuard);
    expect(guards[1]).toBe(accountStateGuard);
    // The capability guard stays third, so a role that does not include the page reaches its own
    // explanation rather than an invitation to connect a provider it still could not use. That
    // order is driven, rather than only counted, in `provider/provider-lock.guard.spec.ts`.
    expect(guards[3]).not.toBe(guards[2]);
  });

  it('leaves Nayax Historical Cost Recovery with no provider guard at all', () => {
    expect(route('admin/historical-cost-recovery').canActivate).toHaveLength(3);
  });

  /**
   * The other Admin pages are out of issue #869's scope and keep exactly the guards they had: the
   * two costing/GST repairs over the business's own data, and the two provider tools the menu hides
   * outright rather than locking (asserted above).
   */
  it.each(['admin/costing-repair', 'admin/historical-gst-classification', 'admin/users', 'admin/roles'])(
    'leaves /%s with no provider guard either',
    (path) => {
      expect(route(path).canActivate).toHaveLength(3);
    }
  );
});

/**
 * The plan-locked routes and the "needs a plan" page (issue #979).
 *
 * `requirePlan` is presentation exactly as `requireCapability` and `requireProvider` are: each
 * endpoint behind these pages enforces the same plan itself. What the guard adds is that the URL
 * behaves like the locked menu entry, and that it runs **after** the capability guard and
 * **before** any `requireProvider` on the same route - role, then plan, then connection.
 */
describe('plan-locked routes (issue #979)', () => {
  const SALES_PROVIDER_PATHS = ['machines/:id', 'sites', 'sites/:id/products'];
  const PRO_REPORT_PATHS = [
    'reports/daily',
    'reports/transactions',
    'reports/reconciliation',
    'reports/machines',
    'reports/products'
  ];
  const STARTER_REPORT_PATHS = ['reports/bookkeeping', 'reports/gst'];

  it('serves the needs-a-plan page behind authentication alone', async () => {
    expect(route(PLAN_LOCKED_PATH).canActivate).toEqual([MsalGuard]);
    await expect(loadedComponent(PLAN_LOCKED_PATH)).resolves.toBe(PlanLockedComponent);
  });

  it.each(SALES_PROVIDER_PATHS)(
    'guards /%s with a plan guard declared after its capability guard and before its provider guard',
    (path) => {
      const guards = route(path).canActivate ?? [];

      expect(guards).toHaveLength(5);
      // The plan guard is fourth, between the capability guard (third) and the provider guard
      // (fifth) - driven, rather than only counted, in `access/plan-lock.guard.spec.ts`.
      expect(guards[3]).not.toBe(guards[2]);
      expect(guards[3]).not.toBe(guards[4]);
    }
  );

  it.each(PRO_REPORT_PATHS)('guards /%s with the same plan-before-provider order', (path) => {
    const guards = route(path).canActivate ?? [];

    expect(guards).toHaveLength(5);
    expect(guards[3]).not.toBe(guards[2]);
    expect(guards[3]).not.toBe(guards[4]);
  });

  it('guards Site Commissions with its own plan feature, before the provider guard', () => {
    const guards = route('reports/site-commissions').canActivate ?? [];

    expect(guards).toHaveLength(5);
    expect(guards[3]).not.toBe(guards[2]);
    expect(guards[3]).not.toBe(guards[4]);
    // Its plan guard is a different feature from the five stored-record reports' own.
    const [, , , siteCommissionsPlanGuard] = guards;
    const [, , , dailyPlanGuard] = route('reports/daily').canActivate ?? [];
    expect(siteCommissionsPlanGuard).not.toBe(dailyPlanGuard);
  });

  it('guards Bookkeeping and GST with a plan guard, with no provider guard after it', () => {
    for (const path of STARTER_REPORT_PATHS) {
      const guards = route(path).canActivate ?? [];

      expect(guards).toHaveLength(4);
      expect(guards[3]).not.toBe(guards[2]);
    }
  });

  it("gives the two Starter reports a different plan guard from the five Pro reports'", () => {
    const [, , , bookkeepingPlanGuard] = route('reports/bookkeeping').canActivate ?? [];
    const [, , , dailyPlanGuard] = route('reports/daily').canActivate ?? [];

    expect(bookkeepingPlanGuard).not.toBe(dailyPlanGuard);
  });

  /**
   * Known limitation, stated rather than silently left: the two Admin destinations of issue #869
   * (Site Commission Agreements, AVCO Transition) are also live Nayax reads that need the `Pro`
   * plan, but issue #979's acceptance criteria name only the reports, Site Commissions, Sites and
   * the machine detail page - so they keep their provider guard unchanged and carry no plan guard
   * yet. A business below Pro reaches the provider lock's "connect Nayax" wording on these two
   * rather than the plan lock's "needs Pro" - raised as follow-up work in the pull request.
   */
  it('leaves the two Admin provider-locked destinations without a plan guard, by that scope decision', () => {
    for (const path of ['admin/site-commission-agreements', 'admin/avco-transition']) {
      expect(route(path).canActivate).toHaveLength(4);
    }
  });

  /**
   * The Imports page is deliberately **not** plan-locked as a route: only its Nayax sales card is a
   * higher-plan feature, and the pending reimbursement XML import, the product-catalogue link and
   * the client-side template download on the same page are not. Locking the route would withhold
   * three working workflows over one locked card, so that card carries the inline lock instead -
   * `components/admin/imports/admin-imports.component.spec.ts` covers it.
   */
  it('leaves the mixed Imports page on its capability guard alone, because only one card is plan-locked', () => {
    expect(route('admin/imports').canActivate).toHaveLength(3);
  });
});

/**
 * The sign-in page (issue #711). It is the page `SignInAuthorityGuard` sends a signed-out visitor
 * to instead of starting a redirect, so it has to be reachable without authentication - exactly
 * like the `/auth` callback, and for the same reason.
 */
describe('sign-in routing (issue #711)', () => {
  it('serves the sign-in page publicly, guarded only against a visitor who is already signed in', () => {
    expect(route('sign-in').component).toBe(SignInComponent);
    expect(route('sign-in').canActivate).toEqual([signInPageGuard]);
    expect(route('sign-in').canMatch).toBeUndefined();
  });

  it('keeps the MSAL redirect callback public beside it', () => {
    expect(route('auth').canActivate).toBeUndefined();
  });

  /**
   * Both are declared before the wildcard, which would otherwise swallow them and land a visitor
   * on the dashboard they are not signed in for.
   */
  it('declares both authentication pages before the wildcard', () => {
    const wildcard = routes.findIndex((candidate) => candidate.path === '**');

    expect(routes.findIndex((candidate) => candidate.path === 'sign-in')).toBeLessThan(wildcard);
    expect(routes.findIndex((candidate) => candidate.path === 'auth')).toBeLessThan(wildcard);
  });
});

describe('Public customer feedback route (issue #1412)', () => {
  const FEEDBACK_PATH = 'feedback/:token';

  afterEach(() => TestBed.resetTestingModule());

  it('carries no guard of any kind and asks for the public layout', () => {
    const feedback = route(FEEDBACK_PATH);

    expect(feedback.canActivate).toBeUndefined();
    expect(feedback.canActivateChild).toBeUndefined();
    expect(feedback.canMatch).toBeUndefined();
    expect(feedback.canDeactivate).toBeUndefined();
    expect(feedback.redirectTo).toBeUndefined();
    expect(feedback.data).toEqual(PUBLIC_LAYOUT_DATA);
    expect(feedback.title).toBe('Send feedback · Restockroo');
  });

  it('loads the feedback page and is declared above the wildcard', async () => {
    await expect(loadedComponent(FEEDBACK_PATH)).resolves.toBe(FeedbackPageComponent);
    expect(routes.indexOf(route(FEEDBACK_PATH))).toBeLessThan(routes.findIndex((candidate) => candidate.path === '**'));
  });

  /**
   * Over the real route declarations: whoever is signed in - nobody, or a member - the address stays
   * on the page, so nothing sends them to sign-in, onboarding or the dashboard, and a refresh (the
   * same navigation from scratch) lands there again.
   */
  it.each([
    ['signed out', []],
    ['signed in', [{ homeAccountId: 'dana', username: 'dana@example.invalid' }]]
  ])('opens %s, and again after a refresh, without redirecting anywhere', async (_name, accounts) => {
    for (let load = 0; load < 2; load++) {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({
        providers: [
          provideRouter(routes),
          provideHttpClient(),
          provideHttpClientTesting(),
          { provide: ConfigService, useValue: { apiBaseUrl: '/api' } },
          {
            provide: MsalService,
            useValue: {
              instance: { getAllAccounts: () => accounts, getActiveAccount: () => accounts[0] ?? null },
              handleRedirectObservable: () => of(null)
            }
          }
        ]
      });

      const harness = await RouterTestingHarness.create();
      const page = await harness.navigateByUrl('/feedback/synthetic-token', FeedbackPageComponent);

      expect(page).toBeInstanceOf(FeedbackPageComponent);
      expect(TestBed.inject(Router).url).toBe('/feedback/synthetic-token');
      TestBed.inject(HttpTestingController).expectOne('/api/public/feedback/lookup').flush({ publicLabel: 'Level 3' });
    }
  });
});
