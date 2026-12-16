# PR 1430 (#1408) browser evidence

Run on 16 Dec 2026 at PR head `0d016c41402073d0f3ff0340a0768bcdf77e8b17` (clean tree), Playwright 1.63.0, Chromium headless, repository E2E harness (API in `E2ETest`, Angular dev server), viewport 390 x 844.

Command, from `frontend/inventory-app/e2e`:

    npx playwright test tests/bulk-reorder-ai-chat-keyboard-layout.e2e.ts --trace off

Result: 2 passed (see playwright-run.txt). Screenshots in this folder are the ones that run wrote.
This branch holds evidence only; it is not part of the PR.
