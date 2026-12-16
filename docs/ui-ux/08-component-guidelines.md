# Component guidelines

This document defines the shared UI component rules established across `nihomeweb/src/` during the UI/UX redesign. Every admin screen uses these primitives so spacing, status color, navigation, and keyboard interactions stay consistent with `DESIGN.md`.

## Design tokens and surfaces

- **Workspace canvas:** Authenticated admin main content uses `bg-workspace` (`--admin-bg`, cool paper gray) behind flat `bg-card` white panels separated by `1px solid hsl(var(--border))`.
- **Brand accent:** Primary interactive controls, active navigation indicators, and open tabs use `--primary` (`354 84% 43%`). Keep primary accent focused on one clear action per header or panel.
- **Chart palette:** Recharts components read `--chart-1` through `--chart-5` wrapped in `hsl(var(--chart-N))`. Never pass raw HSL triples (`var(--chart-1)`) without `hsl(...)`, and avoid hardcoded hex fills.
- **Legacy CSS policy:** Page-specific stylesheet blocks (such as the removed `.admin-about-*` and `.logo-modal` rules in `src/index.css`) must not be reintroduced. Use Tailwind utility classes wired to theme tokens.

## Shared admin primitives

### PageHeader and RecordHeader

- List and workspace pages open with `PageHeader` (`src/components/admin/ListLayout.tsx`) providing a single `h1`, optional subtitle, and right-aligned actions.
- Entity detail screens use `RecordHeader` (`src/components/admin/RecordHeader.tsx`) for back links, record code, status pill, metadata line, and primary/secondary actions.

### KeyFigureStrip and StatTile

- Summary rows use `KeyFigureStrip` (`src/components/admin/KeyFigureStrip.tsx`) or `ConstructionStatTile` (`rounded-lg border border-border bg-card p-4`) with `tabular-nums` alignment on all counters and currency values.
- Never show summary tiles or links for modules the signed-in user lacks permission to open.

### StatusPill and semantic status maps

- Every status indicator uses `StatusPill` (`src/components/admin/StatusPill.tsx`) or `STATUS_TONE_CLASSES` (`neutral`, `info`, `warning`, `success`, `danger`, `indigo`, `muted`).
- Domain status maps live in shared helpers instead of page-local duplicates:
  - CRM and sales: `src/lib/crmStatusStyles.ts`
  - Design projects: `src/lib/designStatusStyles.ts`
  - Construction: `src/pages/admin/construction/constructionStatus.ts`
  - Procurement: `src/pages/admin/procurement/components/procurementValues.ts`
- Never use `bg-destructive/10 text-destructive` on status badges; use `STATUS_TONE_CLASSES.danger` (`border-danger/30 bg-danger-soft text-danger-strong`) to maintain AA contrast. Destructive action buttons may still use `hover:bg-destructive/10 hover:text-destructive`.
- Never rely on color alone for status; every pill carries a localized text label.

### Tabs and section navigation

- Multi-tab admin workspaces and detail pages use `ScrollableTabsList` (`src/components/ui/scrollable-tabs-list.tsx`), which defaults to `variant="underlined"` matching `DESIGN.md`.
- Avoid unscrollable raw `TabsList` blocks on admin pages because they wrap or clip on 390px screens.

### Tables and loading skeletons

- Use the shared `Table` primitives (`src/components/ui/table.tsx`) with compact cell padding, `numeric` alignment for counts and monetary columns, and optional `sticky` first-column support (`.table-sticky-col`).
- Replace centered page spinners (`PageLoading`) on list and workspace loads with `ListSkeleton`, `TableSkeleton`, or `CardGridSkeleton` (`src/components/PageState.tsx`).

### Form selects and E2E contract compatibility

- Standard admin forms and filter bars use the Radix `Select` component (`src/components/ui/select.tsx`) paired with explicit `<Label htmlFor="...">` or `FieldScope` / `FieldControl` so `npm run check:a11y` passes with zero warnings.
- Exception for native `<select>`: keep a cleanly styled native `<select>` where existing Playwright suites call `.selectOption(...)` directly (`RoleList`, `ApprovalEmailQueue`, `RfqForms`, `RfqPage`, and the four filter selects in `WorkPackageList`).

### Notifications and toast provider

- Use `useToast()` (`src/hooks/use-toast.ts`) backed by `<Toaster />` in `App.tsx`. Do not import `sonner` or mount a second toast container.

### Localization and accessibility rules

- Every user-facing string comes from the four-language i18n dictionary (`vi`, `en`, `zh`, `ja`). Do not add hardcoded display text.
- Do not use `window.confirm` or `window.alert`; use `useConfirm()` from `src/components/ui/confirmation.tsx`.
- Keep all interactive links and buttons keyboard focusable with `focus-visible:ring-2 focus-visible:ring-ring`.
