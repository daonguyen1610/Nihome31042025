# Design system audit

This audit compares `DESIGN.md` (Nicon Admin Design System, Creative North Star: "The Site Handover Log") against its actual implementation in `nihomeweb/src/index.css`, `nihomeweb/tailwind.config.ts`, `nihomeweb/src/components/ui/`, and `nihomeweb/src/components/admin/`.

## Foundations audit

### 1. Color palette and CSS variables

| Token Group | `DESIGN.md` Standard | Current Implementation (`index.css` & `tailwind.config.ts`) | Status / Gap |
| --- | --- | --- | --- |
| Primary brand | `hsl(354 84% 43%)` (`--primary`), foreground white | `:root --primary: 354 84% 43%` (passes AA 4.5:1 via `designTokens.test.mjs`). **Conflict:** `.admin-scope` still declares `--admin-primary: 354 84% 57%` (`index.css:438`), which fails AA contrast for white text and leaks into legacy `AboutContent` / `LogosManager` CSS. | Drift in `.admin-scope` |
| Neutrals & workspace | `card` white (`0 0% 100%`) on `workspace` (`230 25% 97%`), `foreground` (`222 25% 12%`), `muted-foreground` (`220 9% 40%`), `border` (`220 15% 90%`) | Properly defined in `:root`. However `AdminLayout.tsx:1249` sets `<main className="... bg-muted/15">` instead of `hsl(var(--admin-bg))` (`workspace`), making the page desk nearly indistinguishable from white cards (`bg-card`). | Low desk-to-paper separation |
| Status tones (5 + indigo) | `muted`, `info-soft/strong`, `warning-soft/strong`, `success-soft/strong`, `danger-soft/strong`, `indigo`; `destructive` never used as status fill | Tokens exist in `tailwind.config.ts:54-73`, but `-strong` colors (`success.strong`, `warning.strong`, `danger.strong`, `info.strong`) are hardcoded directly in `tailwind.config.ts` rather than CSS variables, and 117 occurrences of `bg-destructive/10` mix delete buttons with status fills. | Hardcoded strong tones; widespread `destructive` status misuse |
| Chart palette | One hue per series, accessible contrast | No `--chart-1`..`--chart-5` variables in `index.css`. `CmScheduleWorkspace.tsx` falls back to `#2563eb`, `#d97706`, `#16a34a`; `TenderStatistics.tsx` hardcodes hex; `Dashboard.tsx` hardcodes HSL. | Missing chart tokens |
| Headline tiles | `.tile-indigo`, `.tile-coral`, `.tile-green`, `.tile-sky` (3.1:1+ contrast for 36px/19px bold white text) | Implemented cleanly in `index.css:1217-1228` and `StatTile.tsx`. | Compliant |
| Dark mode | `.dark` CSS vars exist; screens not dark-ready until verified | `.dark` block exists (`index.css:93-114`), but `.admin-scope` does not override `--admin-bg` / `--admin-surface` / `--admin-text` for `.dark`, and `tailwind.config.ts` hardcodes light-mode `-strong` HSL values. | Incomplete (keep light mode authoritative) |

### 2. Typography

- **Fonts:** `Be Vietnam Pro` (display/sans) and `Manrope` (numeric accent via `font-mono` / `font-mono-display`) are loaded from Google Fonts in `index.css:1` and mapped in `tailwind.config.ts:109-113`.
- **Scale:** `DESIGN.md` defines Display (`24px/32px`, 600), Headline (`18px/28px`, 600), Body (`14px/20px`, 400), Label (`14px/20px`, 500), Metadata (`12px/16px`, 400).
- **Gaps:**
  - `index.css:1` imports 7 font weights of `Be Vietnam Pro` (`300;400;500;600;700;800;900`) and 5 weights of `Manrope` (`400;500;600;700;800`), heavier than the 400/500/600/700 weights used in admin UI.
  - 6 legacy `uppercase` / `tracking-wider` labels remain in admin (`IfcApprovalPanel`, `IfcReleaseApproval`, `ActivityTimeline`, `ContentBlockEditor`, `FeaturedImageUploader`), plus `.admin-about-page` and `.logo-modal` CSS (`uppercase`, `letter-spacing: 0.16em`), violating `DESIGN.md`'s Sentence Case Rule.
  - Several legacy tables omit `tabular-nums` and right alignment on numeric/currency columns.

### 3. Spacing, shapes, elevation, and motion

- **Shapes (`DESIGN.md`):** `8px` (`rounded-sm`), `12px` (`rounded-md`), `16px` (`rounded-lg`, equal to `rounded-xl`), `9999px` (`rounded-full` for avatars and status pills only).
  - **Gap:** `index.css` legacy admin classes use `rounded-full` on buttons (`.admin-btn-primary`, `.about-tab`, `.about-secondary-btn`, `.logo-secondary-btn`) and `1.5rem` / `1.6rem` (`24px+`) radii on cards/modals. Across admin TSX, 16 matches of `rounded-2xl/3xl` remain in 3 files.
- **Elevation (`DESIGN.md`):** Flat work surfaces separated by tone, spacing, and 1px border; shadows only on floating layers (dialogs, drawers, popovers, menus, toasts) and Dashboard headline tiles.
  - **Gap:** `tabs.tsx:30` puts `shadow-sm` on active tabs; `index.css:457-1186` adds drop shadows, hover lifts, gradients, and `backdrop-filter: blur(10px)` to `AboutContent` and `LogosManager`.
- **Motion (`DESIGN.md`):** 150ms for hover/focus/menus, 200ms for dialogs/toasts/accordions, 250ms for drawers; no `transition-all`; global `prefers-reduced-motion: reduce` rule.
  - **Status:** Global reduced-motion rule is properly implemented (`index.css:143-157`). Two `transition-all` violations remain in `AdminLayout.tsx:930,969` plus several in legacy `index.css` blocks (`.admin-btn-primary`, `.about-tab`, `.about-visibility-toggle`, `.logo-secondary-btn`).

### 4. Stylesheet bloat (`src/index.css`)

`src/index.css` is 1,233 lines long. Breaking it down reveals severe technical debt:

| Line Range | Lines | Content | Assessment |
| --- | --- | --- | --- |
| `1-191` | 191 | Font import, Tailwind v4, `:root` / `.dark` tokens, base typography, reduced motion, dialog grid fix, focus rings | Core foundation (keep, add `--chart-*` and `--status-*-strong` vars) |
| `193-416` | 224 | Public site marketing utilities (`btn-gradient`, `btn-pill`, `card-hover`, `hover-lift`, `eyebrow`, `animate-marquee`) + admin `.status-pill` / `.chip-*` / `.construction-touch` | Mixes public marketing utilities with admin status pills |
| `418-532` | 115 | Legacy `.admin-scope` overrides (`.admin-card`, `.admin-chip`, `.admin-btn-primary`, `.admin-input`, `.admin-stat-card`) | Mostly obsolete (`.admin-chip` has 0 uses; others used only in `AboutContent` / `LogosManager`) |
| `534-975` | 442 | Bespoke CSS exclusively for `AboutContent.tsx` | Violates `DESIGN.md` flat/sentence-case/shape rules; retire when `AboutContent` is refactored |
| `977-1212` | 236 | Bespoke CSS exclusively for `LogosManager.tsx` | Violates `DESIGN.md` flat/sentence-case/shape rules; retire when `LogosManager` is refactored |
| `1214-1233` | 20 | `.tile-*` headline tile gradients and active tab red rule | Core `DESIGN.md` rules (keep) |

Over **680 lines (55% of `index.css`)** are legacy single-page CSS for just two branding screens.

## Components audit

| Component | Existing Primitive | Audit Verdict & Standardization Needed |
| --- | --- | --- |
| Buttons | `ui/button.tsx` | Solid (`default`, `destructive`, `destructiveOutline`, `outline`, `secondary`, `ghost`, `link`, `pointer-coarse:min-h-11`). Add optional `loading` state helper or consistent spinner pattern; audit and replace unnecessary raw `<button>` tags (121 matches). |
| Inputs & Selects | `ui/input.tsx`, `textarea.tsx`, `select.tsx`, `searchable-select.tsx`, `money-input.tsx`, `number-input.tsx` | Well-built, `FieldScope`-compatible (`check:a11y` passes with 0 failures). Replace 55 raw `<select>` tags across 25 admin files. |
| Tables | `ui/table.tsx` | Underused (only 2 files vs 60 files with raw `<table>`). Upgrade `ui/table.tsx` with compact ERP density (`h-10` header, `px-3 py-2.5` cells), `bg-muted/40` header surface, sticky first-column utility, and numeric cell helper (`text-right tabular-nums`). |
| Cards & Sections | None (`ui/card.tsx` missing) | Create a flat `Surface` / `Card` primitive (`rounded-lg border bg-card`, 16px or 20px padding, zero shadow) to eliminate inconsistent `rounded-xl` vs `rounded-lg` vs `rounded-md` container drift. |
| Status Pills | 5 competing patterns | Create one canonical `StatusPill` component (`tone: "neutral" | "info" | "warning" | "success" | "danger" | "indigo"`) in `src/components/admin/StatusPill.tsx` backed by semantic CSS variables, eliminating `bg-destructive/10` status fills and 32 duplicated maps. |
| Tabs | `ui/tabs.tsx`, `ui/scrollable-tabs-list.tsx`, `ListLayout.PageTabs` | Unify on underlined tabs matching `DESIGN.md`. Make `ScrollableTabsList` support an underlined variant (or default in `.admin-scope`) and replace unscrollable `TabsList` in `FinanceControlPage` and `MyWork`. |
| Page Headers | `ListLayout.PageHeader` vs `components/PageHeader.tsx` | Keep `components/PageHeader.tsx` scoped to public marketing pages (consider clearer naming internally during refactor) and migrate the remaining 20 admin pages to `ListLayout.PageHeader` or the standardized Record Detail header. |
| Project Context Bar | `components/admin/ProjectBar.tsx` | Clean `DESIGN.md` implementation. Expand reuse to `ProjectReports`, `Permits`, and `FinanceControlPage` where project-scoped filtering applies. |
| Empty, Loading, Error | `components/PageState.tsx` | Well-designed semantic separation. Add `TableSkeleton` and `CardGridSkeleton` helpers and replace remaining ad-hoc loading/error divs (e.g., `ProjectDocumentsPanel`). |
| Dialogs & Drawers | `ui/dialog.tsx`, `ui/alert-dialog.tsx`, `ui/sheet.tsx` | Good accessibility (`useReturnFocus`, `UploadTray` guard). Use `Sheet` for the mobile sidebar drawer in `AdminLayout` to gain native Radix focus trapping. |
| Notifications / Toasts | `ui/toaster.tsx` + `ui/sonner.tsx` | Consolidate on Radix `Toaster` (used by 135 files) after confirming the single non-`App` reference to `sonner`. |

## Design token governance rules for refactoring

1. Never break `tests/designTokens.test.mjs` (every text token on `background`, `card`, and `muted` must keep >= 4.5:1 AA contrast; `.text-gradient-primary` stays solid; no overshoot cubic-bezier).
2. Never break `tests/uiSafety.test.mjs` (no `window.confirm`, safe `rel="noopener noreferrer"` on `target="_blank"`, keyboard-accessible clickable `tr`/`li` via `rowAction()`).
3. Never break `npm run check:a11y` (every input/select/textarea keeps an explicit label or `FieldScope` association).
4. Never introduce raw Tailwind palette colors (`amber-`, `emerald-`, `slate-`, `red-`, etc.) or inline hardcoded display text (all strings must stay in the four-language i18n catalog).
5. Preserve Nicon red (`hsl(354 84% 43%)`), `Be Vietnam Pro`, and `DESIGN.md`'s flat "Site Handover Log" identity across every redesigned module.
