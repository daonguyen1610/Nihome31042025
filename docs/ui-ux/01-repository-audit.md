# Repository UI architecture audit

This document records the verified frontend architecture, tooling, state management, API integration, and governance rules of `nihomeweb` as of commit `114a687a` (checked out on branch `feat/529-closed-readonly-and-approval-email`, matching `main`).

## Workspace and branch status

- Current checkout: `feat/529-closed-readonly-and-approval-email` at commit `114a687a` (same commit as `main`).
- Assigned branch `ux/redesign`: does not exist locally or on `origin` yet. No branch switch or commit was performed during discovery.
- Untracked working tree file outside frontend scope: `nihomebackend/wwwroot/files/design/shop/kc-sd-002.pdf`. Left untouched.
- Verification scope: this discovery is based on static source inspection, CSS and token scans, `npm run check:a11y`, and `npm run test:unit`. Docker Compose was unavailable inside the sandbox, so live rendered inspection at 390px, 768px, 1024px, and 1440px must run before any implementation phase is approved.

## Verified technology stack

All versions below come directly from `nihomeweb/package.json`.

| Layer | Package / Tool | Verified Version | Notes |
| --- | --- | --- | --- |
| UI library | `react`, `react-dom` | `18.3.1` | Functional components, hooks, `React.lazy` via `lazyWithReload` |
| Build tool | `vite`, `@vitejs/plugin-react-swc` | `8.3.3`, `4.3.3` | TypeScript `5.8.3` |
| Routing | `react-router-dom` | `7.18.7` | `BrowserRouter` with route-level `ProtectedRoute` and `RequirePermission` |
| Styling | `tailwindcss`, `@tailwindcss/postcss` | `4.3.3` | Tailwind v4 with `@config "../tailwind.config.ts"` and `tailwindcss-animate` `1.0.7` |
| Primitives | `@radix-ui/react-*` (16 packages), `cmdk` | `1.1.x` to `2.2.x` | shadcn/ui wrappers in `src/components/ui/`; `cmdk` `1.1.1` installed |
| Class utilities | `class-variance-authority`, `clsx`, `tailwind-merge` | `0.7.1`, `2.1.1`, `2.6.0` | Shared `cn()` helper in `src/lib/utils.ts` |
| Icons | `lucide-react` | `0.462.0` | Single icon library across public and admin UI |
| Charts | `recharts` | `3.8.1` | Wrapped by `src/components/ui/chart.tsx` |
| Drag and drop | `@dnd-kit/core`, `@dnd-kit/sortable` | `6.3.1`, `10.0.0` | Used in Kanban boards (`MyWorkBoard`, `WorkPackageBoard`) |
| Document preview | `pdfjs-dist`, `docx-preview` | `5.4.296`, `0.3.7` | Used inside `src/components/admin/AdminFilePreview.tsx` |
| Notifications | `@radix-ui/react-toast` and `sonner` | `1.2.14`, `1.7.4` | Both mounted in `App.tsx`; 135 files use `use-toast`, 3 files reference `sonner` |
| Server state | `@tanstack/react-query`, `axios` | `5.83.0`, `1.20.0` | Mixed pattern: some pages use `useQuery`, many use `useEffect` + `useState` |
| Client state | `@reduxjs/toolkit`, `react-redux` | `2.11.2`, `9.2.0` | Two slices: `auth` (`authSlice.ts`) and `notifications` (`notificationSlice.ts`) |
| Testing and QA | Node test runner, `@playwright/test`, ESLint, Prettier | Playwright `1.49.0`, Prettier `3.9.10` | 27 unit test files (140 passing tests), 149 Playwright E2E specs, `check:a11y` script |

No dedicated form library (such as React Hook Form or Formik) is installed. Forms use controlled React state, `FieldScope` (`src/components/ui/field-scope.tsx`) for unique accessible field IDs, and shared validation in `src/lib/validation.ts`.

## Frontend directory map

`nihomeweb/src` contains 469 source files organized into seven directories:

| Directory | File Count | Responsibility |
| --- | --- | --- |
| `src/pages/admin/` | 183 | Admin ERP pages across Dashboard, My Work, CRM, Design, Projects, Procurement, Finance, Permits, Construction (BCH and CM), KPI, Content, Branding, Processes, Users/RBAC, Settings |
| `src/pages/` (root) | 18 | Public NICON corporate website pages (13), auth pages (2), vendor portal (1), profile (1), error pages (2: `Forbidden`, `NotFound`) |
| `src/components/admin/` | 52 | Shared admin presentation and domain components (`ListLayout`, `ProjectBar`, `StatTile`, `AttentionPanel`, `AdminFilePreview`, `DeletionImpactDialog`, etc.) |
| `src/components/ui/` | 35 | Radix/shadcn UI primitives and specialized inputs (`MoneyInput`, `NumberInput`, `SearchableSelect`, `MultiFilePicker`, `ScrollableTabsList`, `FieldScope`) |
| `src/components/layout/` | 6 | `AdminLayout`, `NotificationBell`, `notificationUtils`, and public `Layout`, `Header`, `Footer` |
| `src/components/auth/` | 4 | `ProtectedRoute`, `RequirePermission`, `Can`, `OtpResendButton` |
| `src/hooks/` | 20 | Reusable hooks (`useListPage`, `useListExport`, `useBulkSelection`, `usePermissions`, `useFormDialog`, `useUiError`, `useRequestGuard`, `useUrlChoice`, etc.) |
| `src/lib/` | 47 | Helpers for API client, i18n, permissions, formatting (`numberFormat`, `displaySettings`), validation, chunked uploads, CSV export, search matching |
| `src/services/` | 61 | Axios API clients (`adminApi.ts` facade over 16 domain APIs, 29 DTO type modules, plus standalone service clients) |
| `src/store/` | 3 | Redux store (`authSlice`, `notificationSlice`) |

## State management and API integration patterns

1. **Auth and permissions:** Redux `authSlice` stores the signed-in user and JWT tokens. `src/lib/api.ts` attaches bearer tokens via an Axios interceptor wired to `store.getState`. `usePermissions()` returns a `Set<string>` of permission codes and a `has()` helper. All UI visibility and route guards check permission codes from `ADMIN_PERMS` / `COMPLAINT_PERMS`, never role codes or departments.
2. **Data fetching:** The codebase uses two patterns side by side. Newer screens (`Dashboard`, `AttentionPanel`, `RoleList`, `ProjectReports`) use `@tanstack/react-query` with the shared `queryClient`. Most list and detail pages (`OperationalProjects`, `Customers`, `Opportunities`, `Quotes`, `Contracts`, `ConstructionWorkspaceShell`, `ProcurementControlPage`, `FinanceControlPage`, `UserList`) manage `loading`, `error`, and `data` via `useEffect` + `useState` + `useRequestGuard` or sequence refs. UI refactoring must preserve each page's existing data-fetching hooks and callbacks.
3. **Localization (`src/lib/i18n.tsx`):** Supports four languages (`vi`, `en`, `zh`, `ja`). Translations are loaded from the backend API and cached in `localStorage` (`nicon_i18n_<lang>`). Every user-facing string must use an i18n key (`t(...)`), never hardcoded display prose. Number formatting uses comma thousands separators and dot decimals (`groupNumber`, `formatMoney`, `formatVnd`, `formatNumber`) across all languages.
4. **Error handling and confirmations:** `useUiError()` and `extractApiError()` translate coded backend responses into localized actionable guidance. Destructive root deletions use `DeletionImpactDialog`; other confirmations use `useConfirm()` (`ConfirmationProvider`), never `window.confirm` (enforced by `tests/uiSafety.test.mjs`).

## Governing project rules

The following repository documents bind all UI/UX work in priority order:

1. **Current user request:** UI/UX and frontend presentation refactoring only, zero backend/API/DB/RBAC/business-logic changes, documentation under `docs/ui-ux/`.
2. **Constitution (`.specify/memory/constitution.md` v1.4.1):** Server authority (Principle II), ADMIN-configured values (Principle III), data integrity and hard-delete contracts (Principle IV), usability for nontechnical construction staff (Principle V), four languages (Principle VI), smallest complete change (Principle VIII), RBAC permission codes always (Principle X).
3. **`DESIGN.md` (Nicon Admin Design System):** Creative North Star "The Site Handover Log" (`Sổ giao ca công trường`). Light grey desk (`workspace`), flat white paper (`card`), thin 1px rules, Nicon red (`hsl(354 84% 43%)`) reserved for one primary action and active navigation, five status tones plus indigo, `Be Vietnam Pro` typography, sentence case headings, no nested cards, 44px touch targets on coarse pointers, and defined anatomies for List, Record Detail, Dashboard, and Project Workspace.
4. **`CLAUDE.md` and `AGENTS.md`:** Spec-driven checks before modifying module behavior, Prettier formatting, ESLint, Vite build, plain writing (`check.py`), and mandatory live browser testing at desktop and 390px widths.

## Baseline quality gate status

Executed read-only on `nihomeweb`:

- `npm run check:a11y`: passed (`0` failures across 497 explicit labels, 409 `FieldScope` associations, 3 implicit labels, 1,206 named controls).
- `npm run test:unit`: passed (`140` of `140` tests green across 27 suites, including `designTokens.test.mjs`, `uiSafety.test.mjs`, `rowAction.test.mjs`, and `popoverScroll.test.mjs`).
