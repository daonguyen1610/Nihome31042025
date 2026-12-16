# Responsive guidelines

This document records the responsive layout strategy verified across desktop (`1440px`, `1280px`), tablet (`1024px`, `768px`), and mobile (`430px`, `390px`) viewports in `nihomeweb`.

## Viewport breakpoints

| Band | Widths tested | Layout behavior |
| --- | --- | --- |
| Desktop | `1440px`, `1280px` | Persistent collapsible left rail (`AdminLayout`), multi-column detail grids, side category rail in `ProjectDocumentsPanel` (`xl`), full data tables |
| Tablet | `1024px`, `768px` | Collapsible navigation drawer below `lg`, two-column form and stat grids, horizontally scrollable tab bars and tables |
| Mobile | `430px`, `390px` | Off-canvas slide drawer with focus trap, single-column stacked cards or compact horizontal-scroll tables, 44px touch targets on coarse pointers |

## Navigation and application shell

- **Mobile drawer focus management:** Opening the mobile menu in `AdminLayout.tsx` moves focus into the drawer on the next animation frame, traps `Tab` and `Shift+Tab` across visible focusable controls (`el.getClientRects().length > 0`), closes on `Escape`, and returns focus to the menu button.
- **Desktop collapsed rail:** Icon-only navigation renders group dividers and Radix `Tooltip` labels while keeping `<a href>` directly clickable for pointer, keyboard, and E2E navigation.
- **Quick jump (`Ctrl/Cmd+K`):** `CommandJumpDialog` fits within mobile and desktop viewports with accent-insensitive Vietnamese search (`matchesAllTerms`) filtered across the signed-in user's permitted routes only.
- **Breadcrumbs:** Nested detail pages show a clickable parent list link in the top bar without overflowing at 390px.

## Tables, lists, and document browsers

- **Zero page-level horizontal overflow:** Wide data tables sit inside `overflow-x-auto` containers (or pair a `md:block` desktop table with a `md:hidden` stacked card list as in Procurement and Construction). The root document must satisfy `document.documentElement.scrollWidth <= document.documentElement.clientWidth` at every viewport width.
- **Sticky identifier column:** Wide registers can apply `sticky` on `TableHead` / `TableCell` (`.table-sticky-col`) so record codes remain legible while scrolling horizontally.
- **Document category filter:** `ProjectDocumentsPanel` shows a left folder category rail at `xl` (`>= 1280px`) and switches automatically to a compact category `Select` below `xl` so mobile and tablet screens keep full width for the document list and inline preview.
- **Flat nested sections:** Detail accordions (such as `OperationalProjects`) render flat `divide-y` rows instead of nested bordered cards so narrow 390px screens do not lose horizontal space to stacked padding and borders.

## Tabs, forms, and dialogs

- **Scrollable tabs:** `ScrollableTabsList` keeps multi-tab workspaces (`MyWork`, `FinanceControlPage`, `ProcurementControlPage`, `QuoteDetail`, `SurveyDetail`, `TenderDetail`, `Customers`, `Opportunities`, `ConceptDossierPanel`) on one horizontal scrollable strip with `whitespace-nowrap` labels and `pointer-coarse:min-h-11` targets.
- **Touch targets:** Mobile icon buttons (including `NotificationBell`, drawer toggle, row actions, and tab triggers) maintain a minimum `44px` (`min-h-11 min-w-11` or `pointer-coarse:min-h-11`) hit area on coarse pointers.
- **Dialog scrolling:** Multi-section dialogs (such as `AboutContent`, `LogosManager`, and construction workflow forms) cap height at `max-h-[90vh] overflow-y-auto` and stack side preview panes below the form on screens narrower than `lg`/`xl`.
