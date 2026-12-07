# PWA device test and release checklist

This is the blank form a person fills in before a release that includes the installable app and its
service worker goes from `develop` to `main` (issue #1390, part of #1385). It records what happened
on real phones and computers, so the release decision rests on written results instead of
assumptions. Nothing in this file is a result: every Result and Notes cell starts empty, apart from
step 1 (Install) of the ordinary browser table, which cannot apply to a browser tab and says why.

What is being tested is described elsewhere and is not repeated here:

- Installing, the **Install Restockroo** entry and the offline strip: README.md
  [§ Installing Restockroo on a phone or computer](../README.md#installing-restockroo-on-a-phone-or-computer)
  (issues #1386, #1387, #1391).
- Unsaved-work protection on New/Edit purchase, Machine refill and Sync Restock review (issue #1392),
  the static-only service worker and the "new version" banner (issue #1388): docs/architecture.md
  [§ Installable app (PWA)](architecture.md#installable-app-pwa-issue-1386).
- How a release reaches installed apps, rollback and the emergency switch-off:
  docs/automation.md [§ How a release reaches installed apps](automation.md#how-a-release-reaches-installed-apps-the-service-worker-issue-1388).
- The testing site and how Deploy Testing works: [docs/testing-environment.md](testing-environment.md).
- The first sign-in check on iPhone and Android is the separate manual check in issue #1389. This
  checklist repeats sign-in because it must pass on the exact commit being released.

## How to fill it in

**Where.** Always on the hosted **testing site**, never on production, using test accounts and the
testing business's data only. Write down the `develop` commit the testing site is running (the
Deploy Testing run that deployed it) in the sign-off section; every result in this file belongs to
that commit.

**One copy per release.** Copy this file's tables into the release pull request (`develop` → `main`)
or into an issue linked from it, and fill in that copy. Do not commit filled-in results to this
file: it stays a blank form.

**Columns.** Every platform table has the same columns:

| Column | What to write |
| --- | --- |
| # | The step number, which matches [The steps](#the-steps) below |
| Step | The short name of the step (the full instructions and the expected result are in [The steps](#the-steps)) |
| Required | **Yes** if a release cannot be signed off without a pass; **No** if the step is useful evidence but does not block |
| Device | The phone or computer model, for example "iPhone 13" or "Pixel 7" or "Windows laptop" |
| OS / browser version | The operating system version and the browser version, for example "iOS 18.1, Safari 18.1" or "Android 15, Chrome 131" |
| Result | Exactly one of the results below |
| Notes | What you saw, especially for anything other than PASS; a defect's issue number once it is filed |

**Results.** Use only these:

| Result | Meaning | Counts as a pass for a required step? |
| --- | --- | --- |
| `PASS` | The expected result happened, exactly as written | Yes |
| `FAIL` | Anything else happened. Describe it in Notes and file an issue (see [Release sign-off](#release-sign-off)) | No |
| `NOT TESTED` | The step was not run. Say why in Notes | **No** |
| `N/A` | The step cannot apply on this platform. Notes must give the specific reason; "N/A" with no reason is not a valid entry | **No** |

A required step that is `FAIL`, `NOT TESTED` or `N/A` blocks sign-off. If a required step genuinely
cannot apply to a platform, that is a decision for the person signing off, recorded in the sign-off
section, not something a tester settles by writing `N/A`.

**Evidence and privacy.** Never write a password, a token, a one-time code, an email address of a
real customer, or a screenshot that shows one, into the form, an issue or a pull request. Cache
Storage evidence is the list of cache names and request URLs, never a response body that contains
account data. Use the browser's developer tools where you have them; where you do not (an iPhone
without a Mac, an Android phone without a USB cable and a computer), record the closest equivalent
evidence you do have, such as the same check on desktop Chrome against the same commit, and say so
in Notes, or record `NOT TESTED`.

**What you need before you start.**

- The testing site URL (see [docs/testing-environment.md](testing-environment.md)) and the testing
  API's URL, so that you can recognise API requests in Cache Storage.
- A test account for each sign-in provider: Microsoft work account, Google, and email and password.
- For [step 8](#8-switch-business), a second test account that belongs to a **different** testing
  business (a person belongs to one business at a time, so switching business means signing in as a
  member of the other business), and, if you are a Super Admin, a support session to start and end.
- For [step 23](#23-new-version-banner) and [step 24](#24-update-while-work-is-unsaved-or-being-saved),
  a second `develop` deployment: any merged pull request that changes the frontend bundle produces a
  new version. Plan the run so that one happens while you are testing.
- For [step 25](#25-rollback-and-worker-recovery-on-the-testing-site) and
  [step 26](#26-deployed-worker-switch-off-and-recovery), the reviewed `develop` changes they
  describe, arranged by a human: a revert of a frontend change (step 25); and for step 26, the 404
  bundle, a restoration that brings the normal worker back before the safety-worker case (or
  independently prepared client profiles instead), the safety-worker bundle, and the final change
  that restores the worker. They change what every tester sees, so run steps 25
  and 26 last, on all platforms together.
- A machine on the testing business with something to refill, and at least one machine where Sync
  Restock has restock events to review, or a note that none was available.

## The steps

Each step says what to do and what counts as `PASS`. Run them in this order on each platform: the
later ones assume you are signed in, and the update and recovery steps need the deployments above.

### Install and sign in

#### 1. Install

Install Restockroo from the testing site: on iPhone, Safari → **Share** → **Add to Home Screen**
(keep **Open as Web App** on when it is offered); on Android, Chrome's menu (⋮) → **Install app**; on
desktop, the address-bar install icon or **Install Restockroo** in the landing page or user menu.
Then open it from the home screen, app drawer or desktop shortcut.

PASS: the Restockroo icon and name look right, and it opens in its own window without the browser's
address bar.

#### 2. Sign in with Microsoft

Inside the installed app, sign in with the Microsoft work test account.

PASS: you land back inside the installed app (not in a browser tab), signed in.

#### 3. Sign out

Sign out from the user menu, then close the app fully and reopen it.

PASS: the sign-in page is shown and none of the business's data is visible.

#### 4. Sign in with Google

Sign in with the Google test account, check the Dashboard loads, then sign out.

PASS: as step 2, and signing out behaves as step 3.

#### 5. Sign in with email

Sign in with the email-and-password test account, check the Dashboard loads, then sign out and sign
in again with the account you will use for the rest of the run.

PASS: as step 2, and signing out behaves as step 3.

#### 6. OAuth callback

During steps 2, 4 and 5, watch the redirect back from the provider; then start a sign-in and cancel
it, or press back, on the provider's page.

PASS: every redirect returns to `/auth` and then into the app inside the same installed window; no
second window or browser tab is left open on the sign-in page; cancelling returns to Restockroo's
sign-in page cleanly, without an error page or a loop.

#### 7. Session expiry

Close the installed app and reopen it the next day (or after leaving it unused long enough for the
sign-in to need renewing).

PASS: it either opens signed in, or asks you to sign in cleanly. It never shows stale business data
without a valid sign-in, an endless spinner or a redirect loop.

#### 8. Switch business

Sign out and sign in as the test member of the other testing business; if you are a Super Admin,
also start a support session for a business and end it.

PASS: every page shows only the business you are now in. Nothing from the previous business (names,
products, machines, figures) is visible, including after closing and reopening the app.

### Main screens

#### 9. Dashboard

Open the Dashboard and let it finish loading.

PASS: the cards and Needs attention load with the same figures as an ordinary browser tab on the
same account; nothing is cut off or hidden under the header or the bottom bar.

#### 10. Products

Open Products, search, open one product and go back.

PASS: the list, search and product page work as in an ordinary browser tab.

#### 11. Purchase with a receipt photo

Open **Purchases** → **Add Purchase**, take a photo of a receipt with the device's camera (or choose
one from the photo library) and attach it; if receipt scanning is configured on the testing site,
use **Scan receipt** too. Save the purchase.

PASS: the camera or photo picker opens and returns to the installed app, the file is attached (and,
with scanning on, the draft fills in), and the purchase saves once with its receipt.

#### 12. Machine refill

Record a machine refill (Stock History → **Adjust stock**, reason **Machine refill**) and save it.

PASS: the refill saves once and the stock figures change as they would in an ordinary browser tab.

#### 13. Sync Restock

Open a machine's **Sync Restock** review, resolve or review what is there, and apply or cancel.

PASS: the review loads and applies (or cancels) as in an ordinary browser tab. If no machine had
restock events to review, record `NOT TESTED` and say so.

### Layout and input

#### 14. Rotate the device

On the Dashboard, a form (Add Purchase) and the Sync Restock review, rotate between portrait and
landscape.

PASS: the layout reflows each time; nothing is cut off, overlapped or left off-screen, and nothing
typed is lost.

#### 15. On-screen keyboard over inputs

On Add Purchase and the machine refill form, tap fields near the bottom of the screen and type.

PASS: the field being typed into stays visible above the on-screen keyboard, and the Save button is
reachable once the keyboard is closed.

#### 16. Safe areas

On a device with a notch, camera cut-out, rounded corners or home bar, look at the top header (with
the offline strip and the update banner when they show) and the bottom bar, in both orientations.

PASS: no text or button sits under the notch, the status bar or the home bar, and everything stays
tappable.

### Offline

#### 17. Offline strip appears

Turn on airplane mode (or disconnect the computer's network) while signed in on any page.

PASS: the strip "You're offline. Reconnect to continue using Restockroo." appears at the top, without
covering the header controls (issue #1391).

#### 18. Try to save while offline

Still offline, fill in a form (for example Add Purchase) and press Save.

PASS: the save fails with the page's normal error; nothing claims it was saved; nothing is queued.

#### 19. Reconnect

Turn airplane mode off.

PASS: the offline strip disappears; the page does **not** reload or navigate by itself; what you had
typed is still there; the failed save is **not** retried automatically. Then check the list (for
example Purchases): **nothing was saved twice**.

#### 20. Uncertain write, reconciled before retry

This step needs a save whose answer genuinely never reached the device. Racing airplane mode against
Save does not reliably give one: if the server's answer arrived before the connection dropped, the
page shows its normal success (or its normal error), and that is the ordinary path, not this one.

Make the attempt reproducible: on desktop Chrome or Edge, or a phone connected to them for remote
inspection, set DevTools → **Network** throttling to a slow profile (for example "Slow 3G"), press
Save on a purchase, refill or Sync Restock apply, and switch the throttling to **Offline** while the
request is still shown as pending in the Network panel. On a device with no way to hold a request
pending, try airplane mode immediately after Save and look at the outcome.

Record in Notes which of these happened:

- **The answer arrived** (the page showed its normal success or error before the connection
  dropped): not an application failure, and not this scenario. Try again; if you cannot produce an
  interrupted attempt on this device, record `NOT TESTED` with that reason.
- **The answer never arrived** (the request failed with no response): this is the scenario.

PASS (only for an attempt whose answer never arrived): Restockroo does not say the save succeeded and
does not resubmit it by itself. Reconnect, then check the list or the record before saving again and
record whether the change had reached the server. It exists at most once, and if it was saved you do
not save it again; after any retry you make, it still exists exactly once.

### Updates and caching

#### 21. Cache Storage holds static files only

On a signed-in session that has used every main screen, inspect the service worker's caches: desktop
Chrome or Edge DevTools → **Application** → **Cache Storage** (or remote inspection of the phone:
Safari Web Inspector from a Mac for iPhone, `chrome://inspect` over USB for Android). List every
cache and the request URLs in it.

PASS: there is **no** entry for any testing API URL, any sign-in page or provider (`/auth`,
`login.microsoftonline.com`, `ciamlogin.com`, Google), or `assets/config.json`; only the app's own
static files (index page, scripts, styles, manifest, icons, brand images, fonts) appear. Where
developer tools are not available on that device, see
[Evidence and privacy](#how-to-fill-it-in).

#### 22. Service worker is active

In the same developer tools, open **Application** → **Service workers** (or the equivalent).

PASS: `ngsw-worker.js` is activated for the testing site's origin. On a device without developer
tools, record `NOT TESTED` with the reason and rely on step 21's desktop evidence.

#### 23. New version banner

With the app open, wait for (or trigger) a new `develop` deployment of the frontend to the testing
site to finish, then navigate or reopen the app.

PASS: "A new version of Restockroo is ready." appears with a **Reload** button; nothing reloads by
itself; tapping Reload loads the new version and the banner does not come back for it.

#### 24. Update while work is unsaved or being saved

Two versions again (the next deployment after step 23): before the new version arrives, have
**unsaved changes** on New purchase, a Machine refill, and a Sync Restock review in turn, then tap
Reload on the banner for each; separately, tap Reload while a save is still running (on a slow
connection, or by pressing Save and then Reload at once).

PASS: with unsaved changes, the reload waits or asks first, and the work is still there if you choose
to stay. While a save is running the banner says "Saving… the update will be ready when this
finishes." and Reload is disabled until it ends. After a save that may not have reached the server,
the first tap shows "Check that your last change was saved before reloading." and only **Reload
anyway** reloads. Mobile browsers do not always show a "leave this page?" prompt: record exactly what
happened, and a lost draft is a `FAIL`.

#### 25. Rollback and worker recovery on the testing site

The testing site never deploys an older commit (Deploy Testing refuses one, see
[docs/testing-environment.md § Ordering and concurrency](testing-environment.md#ordering-and-concurrency)),
so a rollback there is a fix-forward: a reviewed pull request into `develop` that restores the
earlier frontend. Check both of these, and record each sub-result in Notes:

1. **Client recovery.** In developer tools, unregister the service worker and clear site data, then
   reopen the app. PASS: it loads from the network, signs in, and registers the worker again.
2. **Rollback to a worker-enabled bundle.** After a revert of a frontend change is merged to
   `develop` and deployed, PASS: the device is offered it through the "new version" banner like any
   other version (step 23).
The step's Result is `PASS` only if both sub-checks were run and both passed. Client recovery in
developer tools does not prove that a deployed switch-off works; that is step 26.

#### 26. Deployed worker switch-off and recovery

This is the deployed recovery check that docs/automation.md
[§ How a release reaches installed apps](automation.md#how-a-release-reaches-installed-apps-the-service-worker-issue-1388)
assigns to this checklist: what an installed app does when the testing site serves a bundle that
switches the worker off. It is **required**. It needs deployments that only a human arranges, each a
normal reviewed pull request into `develop` deployed by Deploy Testing; no agent opens, merges or
deploys them, and this checklist does not ask anyone to skip that review. Until they have happened
and every device has been checked, the step is `NOT TESTED`, which blocks sign-off.

**Each case starts from a verified baseline.** The 404 case unregisters the worker and clears its
caches, so a safety-worker check run straight after it would only install and remove a worker on a
browser that no longer has one, which proves nothing about replacing a cached normal worker. Before
**each** case, every device in this run must therefore have a verified baseline, recorded in Notes
with the device and the `develop` commit:

- the normal Restockroo worker (`ngsw-worker.js`, not the safety worker) is **activated and
  controlling the page** (step 22, or for a device without developer tools the desktop evidence step
  22 allows, said so in Notes), and
- the site's Cache Storage holds the app's **static caches with entries in them** (step 21), after
  the app has been opened and used on that device under the normal worker.

A device whose baseline was not established and recorded is `NOT TESTED` for that case, which blocks
the required result.

Run it in this order, recording each part in Notes with its commit:

1. **Baseline A.** With a normal worker-enabled bundle deployed, open and use the app on every device
   and record its baseline as above.
2. **Case 1: genuine 404 for `/ngsw.json`** (the same situation as a rollback to a pre-worker
   bundle). With a deployed bundle that has no `ngsw.json`, check in a browser or with `curl -I` that
   `/ngsw.json` returns a real HTTP 404, not the app page. Then open the app on each device. PASS:
   the worker unregisters itself, its caches are gone (Cache Storage empty for the site, where you
   can inspect it), no "new version" banner appears, and the app keeps working from the network,
   signed in. Record this on **every** device before going on.
3. **Restoration and baseline B.** A human-arranged reviewed change on `develop`, deployed by Deploy
   Testing, serves a normal worker-enabled bundle again. Record that commit, then re-establish and
   record the baseline on every device as in part 1 (open the app, let the worker register, use the
   main screens, check the worker is active and the caches are populated). The safety-worker case
   must not start on any device until its baseline B is recorded.
4. **Case 2: Angular's `safety-worker.js` served at `/ngsw-worker.js`.** With a deployed bundle
   whose `ngsw-worker.js` is a copy of `safety-worker.js`, open the app on each device and let the
   browser check for a worker update (open the app, navigate, close and reopen it). PASS: the safety
   worker **replaces the existing normal worker** on that device, unregisters itself and clears the
   caches it found populated in baseline B, and the app keeps working from the network.
5. **Final restoration** (a separate check, not part of either case). Only after every device has
   recorded case 2: a further reviewed change restores the normal worker; run step 22 again on each
   device and record that the worker registers again.

Instead of part 3's restoration on the same browser profile, case 2 may use **independently prepared
client profiles** (for example a second browser profile, or a second installed copy on another
device), each with its own baseline B established and recorded the same way before the safety-worker
bundle is deployed. The evidence must still come from the real devices and browsers named in the
table, never from a simulated or scripted client.

Precautions from docs/automation.md, which hold on the testing site too:

- A device only runs the switch-off when it next opens the app. **Do not deploy the next bundle**
  (the restoration in part 3, or the final restoration in part 5) until every device in this run has
  opened the app under the current switch-off and its result is recorded; a device that was not
  opened keeps its old worker and must be listed in Notes.
- Every restoration is its own reviewed change with a working worker, not a revert of the
  switch-off. On production, the default stays as docs/automation.md says: the safety worker is kept
  at the old worker URL until every affected client has unregistered.

The step's Result is `PASS` only if both cases are `PASS` on that platform, each from a recorded
baseline.

## iPhone Safari home-screen app

| # | Step | Required | Device | OS / browser version | Result | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Install | Yes | | | | |
| 2 | Sign in with Microsoft | Yes | | | | |
| 3 | Sign out | Yes | | | | |
| 4 | Sign in with Google | Yes | | | | |
| 5 | Sign in with email | Yes | | | | |
| 6 | OAuth callback | Yes | | | | |
| 7 | Session expiry | Yes | | | | |
| 8 | Switch business | Yes | | | | |
| 9 | Dashboard | Yes | | | | |
| 10 | Products | Yes | | | | |
| 11 | Purchase with a receipt photo | Yes | | | | |
| 12 | Machine refill | Yes | | | | |
| 13 | Sync Restock | Yes | | | | |
| 14 | Rotate the device | Yes | | | | |
| 15 | On-screen keyboard over inputs | Yes | | | | |
| 16 | Safe areas (notch, home bar) | Yes | | | | |
| 17 | Offline strip appears | Yes | | | | |
| 18 | Try to save while offline | Yes | | | | |
| 19 | Reconnect: no reload, draft kept, no retry, nothing saved twice | Yes | | | | |
| 20 | Uncertain write reconciled before retry | Yes | | | | |
| 21 | Cache Storage holds static files only | No: needs a Mac with Safari Web Inspector; the same worker is inspected on desktop | | | | |
| 22 | Service worker is active | No: needs a Mac with Safari Web Inspector | | | | |
| 23 | New version banner | Yes | | | | |
| 24 | Update while work is unsaved or being saved | Yes | | | | |
| 25 | Rollback and worker recovery | Yes | | | | |
| 26 | Deployed worker switch-off and recovery (baseline A, 404, baseline B, safety worker) | Yes | | | | |

## Android Chrome installed app

| # | Step | Required | Device | OS / browser version | Result | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Install | Yes | | | | |
| 2 | Sign in with Microsoft | Yes | | | | |
| 3 | Sign out | Yes | | | | |
| 4 | Sign in with Google | Yes | | | | |
| 5 | Sign in with email | Yes | | | | |
| 6 | OAuth callback | Yes | | | | |
| 7 | Session expiry | Yes | | | | |
| 8 | Switch business | Yes | | | | |
| 9 | Dashboard | Yes | | | | |
| 10 | Products | Yes | | | | |
| 11 | Purchase with a receipt photo | Yes | | | | |
| 12 | Machine refill | Yes | | | | |
| 13 | Sync Restock | Yes | | | | |
| 14 | Rotate the device | Yes | | | | |
| 15 | On-screen keyboard over inputs | Yes | | | | |
| 16 | Safe areas (camera cut-out, gesture bar) | Yes | | | | |
| 17 | Offline strip appears | Yes | | | | |
| 18 | Try to save while offline | Yes | | | | |
| 19 | Reconnect: no reload, draft kept, no retry, nothing saved twice | Yes | | | | |
| 20 | Uncertain write reconciled before retry | Yes | | | | |
| 21 | Cache Storage holds static files only | No: needs `chrome://inspect` over USB; the same worker is inspected on desktop | | | | |
| 22 | Service worker is active | No: needs `chrome://inspect` over USB | | | | |
| 23 | New version banner | Yes | | | | |
| 24 | Update while work is unsaved or being saved | Yes | | | | |
| 25 | Rollback and worker recovery | Yes | | | | |
| 26 | Deployed worker switch-off and recovery (baseline A, 404, baseline B, safety worker) | Yes | | | | |

## Desktop Chrome or Edge installed app

| # | Step | Required | Device | OS / browser version | Result | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Install | Yes | | | | |
| 2 | Sign in with Microsoft | Yes | | | | |
| 3 | Sign out | Yes | | | | |
| 4 | Sign in with Google | Yes | | | | |
| 5 | Sign in with email | Yes | | | | |
| 6 | OAuth callback | Yes | | | | |
| 7 | Session expiry | Yes | | | | |
| 8 | Switch business | Yes | | | | |
| 9 | Dashboard | Yes | | | | |
| 10 | Products | Yes | | | | |
| 11 | Purchase with a receipt photo (a photo file chosen from disk) | Yes | | | | |
| 12 | Machine refill | Yes | | | | |
| 13 | Sync Restock | Yes | | | | |
| 14 | Rotate the device: resize the app window between narrow and wide instead | Yes | | | | |
| 15 | On-screen keyboard over inputs: a touch-screen laptop's on-screen keyboard, or `N/A` with the reason | No | | | | |
| 16 | Safe areas: window edges and title bar instead | Yes | | | | |
| 17 | Offline strip appears | Yes | | | | |
| 18 | Try to save while offline | Yes | | | | |
| 19 | Reconnect: no reload, draft kept, no retry, nothing saved twice | Yes | | | | |
| 20 | Uncertain write reconciled before retry | Yes | | | | |
| 21 | Cache Storage holds static files only | Yes | | | | |
| 22 | Service worker is active | Yes | | | | |
| 23 | New version banner | Yes | | | | |
| 24 | Update while work is unsaved or being saved | Yes | | | | |
| 25 | Rollback and worker recovery | Yes | | | | |
| 26 | Deployed worker switch-off and recovery (baseline A, 404, baseline B, safety worker) | Yes | | | | |

## Ordinary browser (not installed)

Any phone or desktop browser tab, not the installed app. The production build registers the same
service worker here, so the caching and update steps apply in full. Name the browser in the OS /
browser version column; running it in more than one browser is welcome, one row set per browser.

Run this table on **at least one phone browser**. Steps 14 to 16 then follow the same rule as the
installed tables: on a phone or tablet they are required as written; on a desktop browser they
follow the desktop installed table (resize the window for 14; 15 is not required, use a touch-screen
laptop's on-screen keyboard where there is one or record `N/A` with the reason; window edges for
16), so a desktop run without a touch screen can still be signed off.

| # | Step | Required | Device | OS / browser version | Result | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Install | No | | | N/A | Installation-specific: an ordinary browser tab is the not-installed case. Instead, check the site opens normally and the **Install Restockroo** entry, where shown, offers the browser's prompt or help without installing anything by itself |
| 2 | Sign in with Microsoft | Yes | | | | |
| 3 | Sign out | Yes | | | | |
| 4 | Sign in with Google | Yes | | | | |
| 5 | Sign in with email | Yes | | | | |
| 6 | OAuth callback (returns to the same tab) | Yes | | | | |
| 7 | Session expiry | Yes | | | | |
| 8 | Switch business | Yes | | | | |
| 9 | Dashboard | Yes | | | | |
| 10 | Products | Yes | | | | |
| 11 | Purchase with a receipt photo | Yes | | | | |
| 12 | Machine refill | Yes | | | | |
| 13 | Sync Restock | Yes | | | | |
| 14 | Rotate the device (desktop: resize the window instead) | Yes | | | | |
| 15 | On-screen keyboard over inputs | Yes on a phone or tablet; No on a desktop browser (see above) | | | | |
| 16 | Safe areas: in landscape and in full-screen or minimal-toolbar modes the page can reach the notch, cut-out or home bar, so inspect it; desktop: window edges instead | Yes | | | | |
| 17 | Offline strip appears | Yes | | | | |
| 18 | Try to save while offline | Yes | | | | |
| 19 | Reconnect: no reload, draft kept, no retry, nothing saved twice | Yes | | | | |
| 20 | Uncertain write reconciled before retry | Yes | | | | |
| 21 | Cache Storage holds static files only | Yes | | | | |
| 22 | Service worker is active | Yes | | | | |
| 23 | New version banner | Yes | | | | |
| 24 | Update while work is unsaved or being saved | Yes | | | | |
| 25 | Rollback and worker recovery | Yes | | | | |
| 26 | Deployed worker switch-off and recovery (baseline A, 404, baseline B, safety worker) | Yes | | | | |

## Release sign-off

A human runs this whole checklist **on the testing site, against the `develop` commit being
released, before the `develop` → `main` release pull request is merged**. The person who merges that
release pull request signs off here (in the filled-in copy on the release pull request or its linked
issue). An agent never fills in results or signs off.

Sign-off is blocked while any **required** step on any platform is `FAIL`, `NOT TESTED`, `N/A` or
empty. Each defect found is filed as a new GitHub issue (with the platform, device, OS/browser
version, step number and what happened), fixed through the normal pull request process, deployed to
the testing site, and the affected steps are run again and recorded against the new commit. A
defect is not signed off by explanation alone.

| Item | Record |
| --- | --- |
| Release pull request (`develop` → `main`) | |
| `develop` commit tested on the testing site | |
| Deployments used for steps 23 to 26 (commits) | |
| Step 26: 404 bundle, restoration before the safety worker (or the prepared profiles used), safety-worker bundle and final restoration (commits) | |
| Dates tested | |
| Tested by | |
| iPhone table complete, every required step `PASS` | |
| Android table complete, every required step `PASS` | |
| Desktop table complete, every required step `PASS` | |
| Ordinary browser table complete, every required step `PASS` | |
| Defects filed (issue numbers) | |
| Defects fixed and the affected steps retested (commit, steps, result) | |
| Any exception to a required step, and who decided it | |
| Decision: **Approved for release** or **Blocked** | |
| Signed off by (the person who merges the release pull request) | |
