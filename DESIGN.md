---
name: Nicon Admin
description: Luminous Executive ERP and site handover log for construction staff.
colors:
  primary: "hsl(352 78% 48%)"
  primary-gradient: "linear-gradient(90deg, #D91E36, #DC253C)"
  primary-foreground: "hsl(0 0% 100%)"
  foreground: "hsl(222 47% 11%)"
  admin-text: "hsl(222 47% 11%)"
  card: "hsl(0 0% 100%)"
  workspace: "hsl(220 45% 97%)"
  sidebar: "hsl(222 47% 11%)"
  sidebar-text: "hsl(214 32% 84%)"
  muted: "hsl(218 32% 94%)"
  muted-foreground: "hsl(215 16% 42%)"
  border: "hsl(216 26% 88%)"
  input: "hsl(215 16% 52%)"
  ring: "hsl(352 78% 52%)"
  destructive: "hsl(354 68% 34%)"
  destructive-foreground: "hsl(0 0% 100%)"
  success-soft: "hsl(152 80% 94%)"
  success-strong: "hsl(158 78% 26%)"
  warning-soft: "hsl(42 96% 93%)"
  warning-strong: "hsl(28 88% 32%)"
  info-soft: "hsl(214 95% 94%)"
  info-strong: "hsl(221 83% 40%)"
  danger-soft: "hsl(354 92% 95%)"
  danger-strong: "hsl(350 82% 40%)"
typography:
  display:
    fontFamily: '"Be Vietnam Pro", Inter, system-ui, sans-serif'
    fontSize: "1.5rem"
    fontWeight: 600
    lineHeight: "2rem"
    letterSpacing: "-0.02em"
  headline:
    fontFamily: '"Be Vietnam Pro", Inter, system-ui, sans-serif'
    fontSize: "1.125rem"
    fontWeight: 600
    lineHeight: "1.75rem"
    letterSpacing: "-0.02em"
  body:
    fontFamily: '"Be Vietnam Pro", Inter, system-ui, sans-serif'
    fontSize: "0.875rem"
    fontWeight: 400
    lineHeight: "1.25rem"
  label:
    fontFamily: '"Be Vietnam Pro", Inter, system-ui, sans-serif'
    fontSize: "0.875rem"
    fontWeight: 500
    lineHeight: "1.25rem"
  metadata:
    fontFamily: '"Be Vietnam Pro", Inter, system-ui, sans-serif'
    fontSize: "0.75rem"
    fontWeight: 400
    lineHeight: "1rem"
  mono:
    fontFamily: '"IBM Plex Mono", ui-monospace, monospace'
    fontSize: "0.75rem"
    fontWeight: 500
    lineHeight: "1rem"
rounded:
  sm: "6px"
  md: "10px"
  lg: "12px"
  full: "9999px"
spacing:
  xs: "4px"
  sm: "8px"
  md: "12px"
  lg: "16px"
  xl: "20px"
  2xl: "24px"
  3xl: "32px"
components:
  button-primary:
    backgroundColor: "{colors.primary-gradient}"
    textColor: "{colors.primary-foreground}"
    rounded: "{rounded.md}"
    height: "36px"
    touchMinHeight: "44px"
    padding: "8px 14px"
  button-outline:
    backgroundColor: "{colors.card}"
    textColor: "{colors.foreground}"
    rounded: "{rounded.md}"
    height: "36px"
    touchMinHeight: "44px"
    padding: "8px 14px"
  button-destructive:
    backgroundColor: "{colors.destructive}"
    textColor: "{colors.destructive-foreground}"
    rounded: "{rounded.md}"
    height: "36px"
    touchMinHeight: "44px"
    padding: "8px 14px"
  input:
    backgroundColor: "{colors.card}"
    textColor: "{colors.foreground}"
    rounded: "{rounded.md}"
    height: "36px"
    padding: "8px 12px"
  card:
    backgroundColor: "{colors.card}"
    textColor: "{colors.foreground}"
    rounded: "{rounded.lg}"
    padding: "16px"
    shadow: "0 2px 10px -3px rgba(15, 23, 42, 0.06)"
  status-tag:
    textColor: "{colors.foreground}"
    padding: "2px 0"
---

# Design system: Nicon Admin

## Overview

**Creative north star: "The Site Handover Log" (Sổ giao ca công trường)**

A handover log is read at the start of a shift: it says what is waiting, which
project it belongs to, who has it and what happens next. Every Nicon admin screen
answers the same four questions before anything else: **Where am I? What is
waiting for me? What can I do next? Did it work?**

Staff are nontechnical construction people working in Vietnamese first. The admin
shell uses a **Luminous Executive ERP** palette: a deep navy navigation sidebar,
a bright sky-porcelain workspace (`#F1F5FB`), elevated white cards with thin
borders and soft depth, a crimson-coral Nicon primary button, restrained jewel
accents per module, and `IBM Plex Mono` for codes and figures. Records that need
action stand out; finished records stay quiet.

The voice is clear and friendly. Sentences are short, use construction and Nicon
business words, and say what happened and what to do next. No technical jargon,
error codes or internal names appear in ordinary screens.

This standard covers authenticated admin screens. The public website has its own
visual language and does not lend it to the workspace. `CLAUDE.md` and the
business contracts take precedence over visual choices.

**Key characteristics:**

- One project context and one page title; related panels share the frame.
- Waiting and blocked work is more visible than finished work.
- The reason for a state sits beside the action that resolves it.
- Motion confirms what the user just did, and stops when they ask for less.
- Loading, empty, error, success and no-permission states look different.
- BCH works well on a phone; CM supports desktop comparison and the keyboard.

## Design principles

These apply to every screen, whatever library draws it. A screen that passes
contrast and width checks and still breaks one of them is not done.

1. **Answer first.** The state of the thing, who it waits for and the next step
   come before its stored fields.
2. **One lead.** Blur the screen: one element stands out, the major groups can be
   counted, and the reading order is clear.
3. **Group by meaning.** Tight space inside a group, wide space between groups. A
   card is for a separate object or task, never a wrapper for one line.
4. **Type carries the hierarchy.** Quiet labels, strong values, at most three text
   levels in one region.
5. **Human terms.** Names instead of user numbers, "9 days late" beside the date,
   units beside quantities.
6. **Process reads as a timeline.** What happened, where it is now, what comes
   next, with the person and the time.
7. **Icons support words.** An icon sits beside a written label. Icon-only is for
   universal actions and carries an accessible name. One icon family per screen.
8. **Every state is designed.** Loading, empty, partial, error and no permission
   each say what to do.
9. **No generic look.** No decorative gradient or blob, no grid of identical
   cards, no invented figure, no emoji as an icon, no centred text column on a
   work screen.
10. **Beauty serves use.** Alignment, rhythm and contrast are part of the
    acceptance check, judged on screenshots with real data.

## States, forms and tables

**Every data screen tells these apart.**

| State | Show | Offer |
| --- | --- | --- |
| First loading | A skeleton shaped like the result | Nothing fake |
| Refreshing the same list | The old rows with a quiet progress mark | Other controls stay usable |
| Nothing yet | What will appear here | The one next action |
| Nothing matches | The filters in effect | Clear filters; keep the search text |
| Missing prerequisite | What is missing | A link to the screen that fixes it |
| No permission | A plain statement, no record details | Go back |
| Load or save failed | What did not happen; typed input stays | Retry, only when safe |
| Changed by someone else | That the record is newer | Reload and review, never overwrite |
| Saved | What the server changed | The updated record |

A toast never carries the only copy of a blocking error or a required next step.

**Forms.** Every field keeps a visible label; a placeholder is an example. State
units, formats and limits before submit. Report errors beside each field and
link them with `aria-describedby` and `aria-invalid`. Block a double submit.
Warn before typed input is thrown away. Text fields use at least 16px on phones.

**Tables.** Real headers; numbers right-aligned with their unit; sort and filter
run on the whole server result, not the current page. On phones show the
identifying fields first, as stacked records. A missing value is a dash, never 0.

**Access.** Target WCAG 2.2 AA: text 4.5:1 (large text 3:1), control edges and
meaningful icons 3:1, touch targets 44px on coarse pointers, reflow at 320px,
visible focus that no sticky bar hides, and a non-drag way to do anything that
can be dragged.

**Words.** A button names its action ("Gửi phê duyệt", not "Xác nhận"). A block
names its cause ("Chưa gửi được vì thiếu hồ sơ nghiệm thu"). A success names
what changed ("Đã gửi yêu cầu phê duyệt").

## Libraries

The base is shadcn/Radix, Tailwind and `lucide-react`. Another library is welcome
when it does a job clearly better. Add it in the pull request that first uses it,
and state the reason and the bundle size there.

- **MUI** (`@mui/icons-material`, `@mui/material`, MUI X): an icon that lucide
  lacks, or a component the base does not have (dense data grid, stepper,
  timeline). Theme it from the tokens in this file through one `ThemeProvider`.
  Keep the Nicon fonts, colours, radii and borders; no default Material look.
  Never rebuild a button, dialog or input that the base already has.
- **three.js** (through `@react-three/fiber`): only where 3D carries information
  (a building model, site massing) or shows real NICON work on a public page.
  Load it lazily, give a still image as fallback, and stop movement under reduced
  motion. Never on forms, lists or site (BCH) screens used on weak connections.

## Colors

Sources are `nihomeweb/src/index.css` (`.admin-scope` and `:root`) and
`nihomeweb/tailwind.config.ts`. Keep this file aligned with them.

### Shell and neutrals

- **Deep navy sidebar** (`--admin-sidebar`, `hsl(222 47% 11%)`): anchors global
  navigation with light slate labels (`--admin-sidebar-text`, `hsl(214 32% 84%)`)
  and jewel-toned group icons.
- **Sky-porcelain desk** (`--admin-bg`, `hsl(220 45% 97%)`): the bright cool
  backdrop behind cards so white surfaces separate cleanly.
- **Paper** (`--card`, `hsl(0 0% 100%)`): elevated working surfaces for lists,
  forms, detail headers and settings sections.
- **Ink** (`--foreground`, `hsl(222 47% 11%)`): headings, labels and primary
  record text.
- **Quiet ink** (`--muted-foreground`, `hsl(215 16% 42%)`): help text and
  secondary metadata.
- **Rule** (`--border`, `hsl(216 26% 88%)`): 1px dividers and card outlines.
- **Control edge** (`--input`, `hsl(215 16% 52%)`): the outline of inputs,
  selects and unchecked switches, 3:1 or more against white.

### Primary action

- **Nicon crimson-coral** (`--primary`, `hsl(352 78% 48%)`, gradient `#D91E36` to
  `#DC253C`, white text 4.5:1 along its whole length): reserved for the main next action button, the active sidebar item
  pill, the active tab underline and keyboard focus (`--ring`).

### Module accents

Updated on 2026-12-16 to replace the monochrome light-grey frame with a clear
visual anchor per business area. Module hues apply only to sidebar group icons,
3px card top or left accent rules, and compact monospace code badges. Never wash
an entire card or page background in a module colour.

| Area                               | Hue     | Used on                                                   |
| ---------------------------------- | ------- | --------------------------------------------------------- |
| CRM and operational projects       | Blue    | Sidebar icon, project hero top rule, `PJ-` code pills     |
| Design                             | Violet  | Sidebar icon, design detail accent, `DP-` code pills      |
| Procurement and variation orders   | Amber   | Sidebar icon, procurement and VO rules, `R1` / `HD-` / `VO-` pills |
| Equipment identifiers              | Blue    | Equipment code pills in lists and detail sheets |
| Finance                            | Emerald | Sidebar icon, finance KPI strip top rule, voucher pills   |
| Legal and permits                  | Cyan    | Sidebar icon, permit register project code pills          |
| Site BCH and schedule extensions   | Orange  | Sidebar icon, EOT left rule, `RR-` / `QA-` / `EOT-` / `MV-` pills |
| CM control                         | Rose    | Sidebar icon, CM schedule setup top rule                  |
| RFI and processes                  | Sky     | Sidebar icon, RFI left rule and `RFI-` code pills         |
| Analytics, KPI and RBAC roles      | Indigo  | Sidebar icon, KPI scorecard and role hero top rules       |
| Content and daily reports          | Teal    | Sidebar icon and subtle section highlights                |

### Status tones

One tone map serves every module: five general tones and two narrow ones. A status
is a tone **and** a written label. A tag is a coloured dot and a dark word, with
no fill and no border, so a table of statuses reads as text.

| Tone    | Dot                        | Means                                             |
| ------- | -------------------------- | ------------------------------------------------- |
| Neutral | `muted-foreground`         | Draft, not started, cancelled, closed without win |
| Info    | `info`                     | Submitted, sent, in review, in progress           |
| Warning | `warning`                  | Waiting on someone, needs verification            |
| Success | `success`                  | Approved, completed, synchronized                 |
| Danger  | `danger`                   | Rejected, failed, blocked, lost or broken         |
| Indigo  | `indigo`                   | Fixed and awaiting closure (HSE remediated)       |
| Late    | `danger`, semibold word    | Past its due date                                 |

**Severity and priority.** How serious something is must not read as a status.
Severity is a 3px coloured bar and the word, bold for High and Critical
(`SEVERITY_CLASSES`). Task priority is its chevron icon in the level's colour and
the word.

**Category tags** (customer type, news category, role) are dark text alone, with
no dot: a dot means a state. Record codes keep their tinted code badge.

`destructive` is for deleting and for error text. It is not a status fill.

**Filled status colour.** `bg-success`, `bg-warning` and `bg-info` are for dots,
bars and markers only: white text on them is about 2:1. A filled control or label
with white text uses the `-strong` shade (5.8:1 or better).

### Construction lifecycles

| Lifecycle  | State interpretation                                                             |
| ---------- | -------------------------------------------------------------------------------- |
| CM review  | Draft neutral; pending info; approved success; rejected danger                   |
| HSE        | Reported info; confirmed warning (still open); remediated indigo; closed success |
| Punch list | Open neutral; in progress info; fixed warning until verified; verified success   |
| Acceptance | Draft or cancelled neutral; submitted info; approved success; rejected danger    |

`constructionStatus.ts` holds these maps. Missing actual progress is not 0%.

### Headline tiles

`StatTile` uses `.tile-indigo`, `.tile-coral`, `.tile-green` and `.tile-sky`.
Their white text is large and bold (36px number, 19px label), which needs 3:1;
each gradient stays at 3.1:1 or better along its length. Do not put smaller text
on them, and do not reuse these gradients on records, forms or status badges.
Coral is a tile colour, not a warning.

### Named rules

**The One Red Voice Rule.** Each working area has at most one filled crimson-coral
button. Active navigation and open tabs carry Nicon red; secondary actions use
outline or ghost buttons.

**The Words First Rule.** Remove all colour and every status must still be
understood from its label.

**The Same Word, Same Tone Rule.** A lifecycle meaning maps to one tone across
modules. Decide what the state means in its own lifecycle, not by matching an
English word. A confirmed HSE violation is still open (warning), not a success.

Normal text needs 4.5:1 contrast and large text needs 3:1, checked in the
rendered theme. Dark values exist in CSS, but a screen is not dark-ready until
its text, controls, charts and overlays are verified in dark mode.

## Typography

- **Body and display font:** Be Vietnam Pro (with Inter, system-ui, sans-serif).
- **Technical and numeric font:** IBM Plex Mono (with `tabular-nums`) for record
  codes, WBS codes, revision numbers, currency amounts, dates, slugs and KPI
  scores.
- **Large metric accent:** Manrope, optional for oversized dashboard counters.

**Character:** a Vietnamese-first sans keeps diacritics clear at small sizes, and
`IBM Plex Mono` keeps codes and right-aligned numbers aligned across table rows.
Let the platform supply Chinese and Japanese glyphs.

### Hierarchy

- **Display** (600, 24px/32px): the one page title.
- **Headline** (600, 18px/28px): a section, card or drawer title.
- **Body** (400, 14px/20px): instructions, forms and tables. Prose stays within
  65 to 75 characters per line.
- **Label** (500, 14px/20px): field and control labels.
- **Metadata** (400, 12px/16px): short secondary facts, never an instruction the
  user needs.

### Named rules

**The Record Sheet Rule.** A record page shows its facts on one sheet divided
by rules, not one box per field. Section titles inside a sheet are 600, 14px.
Facts the page heading already shows are not repeated, and a view has one filled
button.

**The Sentence Case Rule.** Use sentence case for page headings, section titles,
tabs and table headers.

**The Never Broken Word Rule.** Names, codes and reasons wrap at spaces or
hyphens. When a column is too narrow, merge reference data into one metadata line
or switch to stacked cards.

Inputs keep 16px text on phones and 13 to 14px text on desktop. Compare numbers
with `font-mono tabular-nums`, right alignment and shown units. Format money,
numbers, dates and file sizes with `src/lib/displaySettings.ts` and
`src/lib/numberFormat.ts`.

## Layout

`AdminLayout` owns the main landmark and the outer inset: 16px on phones, 20px
from `sm`, 32px from `lg`. The sidebar is 256px expanded or 72px collapsed on
desktop, under a 56px sticky white top bar with breadcrumbs, command search
(`Ctrl K`), language toggle, notifications and profile menu. Feature panels add
no second `<main>`, page padding or narrow page width.

Spacing steps are 4, 8, 12, 16, 20, 24 and 32px. Use 20px between major sections,
16px inside a group, 8px between a label and its control, and 16 to 20px card
padding. More space sits above a heading than below it.

Order each screen by urgency: context, what needs attention, the working records,
then history and reference.

Use one project selector per workspace, with project code and name visible. When
the project changes, validate or clear every dependent design-project, task,
record and filter ID. A design project must belong to the selected operational
project, and an old link's identifier is translated at that boundary, never
reinterpreted. Navigation, refresh and redirects keep the project, tab and record.

CM plans and reviews in five areas (Schedule, Quantity and cost, Quality, Safety,
Contracts); BCH executes in three portals grouped by responsibility. Both reuse
the same records and panels instead of copying a workflow.

Breakpoints are 640, 768, 1024 and 1280px. The sidebar takes width from `lg`, so
judge desktop tables at both 1280px and 1440px: tighten padding and column widths
so action buttons never clip at 1280px, or switch to stacked cards until `xl`. A
table that must stay wide scrolls inside its own container with readable
headings; the page never scrolls sideways (`0px` document overflow at 390, 1280
and 1440px). Each paginated dataset has its own pagination and shows its true
total.

### Page anatomy

**Page help.** A page's help text is not printed under its title. `PageHeader`
puts it in a popover behind an info button named "About this page", so a page
opens on its work. Text a person needs to act stays on the page: the reason an
action is blocked, the rule beside a field that is easy to get wrong, an empty
state and its next step. The same sentence never appears twice on one screen, and
an empty state does not repeat a button that the toolbar already shows.

**List.** `PageHeader` (title, count pill, actions with one primary; help behind
an info button) -> `ListTabs` (quick views with counts, overdue first after
"All"; empty views are left out) -> `ListPanel` (one elevated white card holding
search, a "Filters" button with active count, "Columns" where optional columns
exist, the table or mobile cards, and pagination). Filter fields open inside the
panel.

**Record detail.** Elevated hero card (with a 3px module-coloured top accent bar)
holding the back link, the `<h1>` heading (containing the monospace code pill and
record title together so accessible heading queries match both), the status pill,
and the next step as the single filled primary button at the top right -> one
key-figure strip -> from `xl`, working tabs on the left and a 352px action and
summary column on the right. Below `xl`, the side column comes first by default.
When the header shows both the status and the next step, the facts column may
follow the body.

**Dashboard.** Executive greeting and action items waiting for this person
(overdue, due soon, open, most urgent first) -> the work overview (one group at a
time: company, department, mine; donut rings, each with its figures table and a
note of what it leaves out) -> department tiles -> company summaries.

**Sidebar.** Groups sit under four headings: My work, Projects, Company,
Administration. Command jump (`Ctrl K` / "Find a page") searches every page the
account can open and ignores Vietnamese accents.

### Department overview

The first entry of a department menu group. A page heading, then the department's home page count blocks, then one `WorkBlockCard` with the projects the person may see (`RegisterTable`, ten rows a page). It adds no charts and no second navigation. The menu decides who sees it; the page follows the menu.

### Project workspace patterns

**Project workspace.** A page that lists or edits records inside one project (the
construction portals, procurement control, project reports, a project's contracts
and documents) opens with the same frame: `PageHeader` -> one elevated
`ProjectBar` (blue left accent, project selector showing code and name, status
pill, customer and `PersonChip` PM from `sm`) -> one underlined tab row if the
page has tabs -> content. Below `sm` only the selector and status show, keeping
open work near the top of a phone.

A record's own page keeps the Record detail anatomy and has no project bar. Its
back link names the project (code and name), so the project's status and the
record's status never sit side by side.

A page shows one underlined tab row. When a tab holds a list that has quick
views, the `ListTabs` move inside that list's `ListPanel` header instead of
stacking a second identical row above it.

**Project overview.** A project's home page follows the Dashboard order: the open
work of this project, overdue first, each row naming the record, its owner and
the next step -> one quiet strip of key figures -> one ruled panel for each of
the five CM areas (Schedule, Quantity and cost, Quality, Safety, Contracts) that
the account can open, each with its headline figure and a link to the tool. An
area with no data says what is missing and links to the record that provides it;
it never shows 0.

**Menu depth.** Navigation has two levels: a sidebar group, then a page. A page
may have tabs, at most six. A seventh tab means the page is really two pages. Add
no third menu level and no menu inside a tab.

**Wide lists.** Inside `ListPanel` the first column (record name and code) stays
in view (`.table-sticky-col`) when the table scrolls sideways. A wrapped name
makes its row taller, as the Never Broken Word Rule says; reference facts go on
the metadata line under the name. "Columns" and the export button sit in the
panel toolbar.

**Selecting rows.** A screen offers row selection only for an action that its
spec lists as a bulk action and that the server authorizes for each record.
Selected rows replace the toolbar with a bar showing the count and the action's
name. The result names every record that failed and why.

**Saved views.** `ListTabs` are the built-in quick views. Saved filters are a
`Target` in `specs/009-reports-kpi` and `specs/010-platform`. When delivered, the
"Views" menu sits at the right end of the `ListTabs` row.

**Side-by-side quote comparison.** The vendor quotes of one RFQ sit in one table:
items in rows, one column per vendor, in invitation order. Totals are compared in
VND with the vendor's own currency beside them. Incomplete, expired, withdrawn or
inactive-vendor quotes go last with the reason written in their column. "Lowest
total" appears only on the server's own lowest-among-eligible result. The score
sits beside the total as reference only (`specs/006-procurement-boq` FR-008).
"Selected" marks every vendor that received an award. Required award reasons sit
in a notice under the table and stay in the record's history. Below `xl` each
vendor becomes a stacked card with the same rows.

**Phone first screen.** On a phone, the first screen of a site portal (BCH) shows
the person's open work, with the one primary action within thumb reach. The other
portals and tabs come below it. Tabs never make the page scroll sideways.

## Elevation and depth

Primary working surfaces sit as crisp elevated white paper on the sky-porcelain
desk:

- **Elevated card (`.erp-surface`):** `rounded-xl border border-border/80 bg-card`
  with dual-layer depth (`--erp-shadow-card`: crisp `0 1px 2px` contact edge plus
  soft `0 4px 16px -4px` ambient lift). Interactive tiles and cards add
  `.erp-surface-interactive` for a `200ms` border sharpening and `--erp-shadow-hover`
  elevation.
- **Tactile row hover:** clickable table rows transition over `150ms` to a soft
  sky tint, giving clear row focus with zero layout shift. Rows carry no side
  bar.
- **Accent rules:** a 3px top rule (`border-t-[3px]`) marks hero cards, status
  cards (such as QS batches and payment vouchers) and KPI scorecards. A 3px left
  rule (`border-l-[3px]`) marks project bars, workflow guidance toolbars (VO, EOT,
  RFI), unread notifications and KPI readiness rows.
- **Inner metadata trays:** inside a card, group read-only key-value pairs in a
  quiet tinted box (`rounded-lg border border-border/60 bg-workspace/40 p-3`),
  leaving nested shadowed cards out.
- **Empty states:** use the `.bg-blueprint-grid` subtle dot-grid surface inside a
  dashed border to mark an empty panel clearly.
- **Floating layers:** dialogs, drawers (`Sheet`), popovers, dropdown menus,
  select lists and toasts carry `--erp-shadow-float` over a soft dimmed backdrop
  (`bg-slate-950/45 backdrop-blur-[2px]`). The sticky top bar stays opaque so
  scrolled colour never smears through it.

## Shapes

- `6px` (`rounded-md`) for compact code pills and inline tags.
- `10px` (`--radius: 0.625rem`, `rounded-md` / `rounded-lg`) for buttons, inputs
  and select controls.
- `12px` (`rounded-xl`) for elevated cards, panels, tables and dialogs.
- `9999px` (`rounded-full`) for person monogram avatars and step
  numbers.

## Components

Firm and easy to hit: every control shows that it can be pressed and that it
heard you.

### Buttons

- **Shape:** `h-9` (36px) default and `h-8` (32px) small on desktop; `min-h-11`
  (44px) on touch screens (`pointer-coarse`), including icon-only buttons.
- **Primary (`default`):** crimson-coral gradient (`#D91E36` to `#DC253C`) with
  white text and soft red shadow. Apply the gradient unconditionally and clear it
  on `:disabled` (`disabled:bg-muted disabled:[background-image:none]`) so
  `<Button asChild><Link>` renders identically to `<button>`. Label with the
  action ("Save plan", "Send for approval"), never a bare "Confirm".
- **Outline / ghost:** secondary actions. Row actions use `.row-actions-reveal`
  on desktop (subtle until row hover or keyboard focus, always full opacity on
  touch). A row-level delete is ghost with `destructive` hover styling and always
  asks for confirmation.
- **Destructive:** pass `variant="destructive"` (never stack `bg-destructive` on
  `default` gradient) only for the final, named destructive decision inside a
  confirmation dialog such as `DeletionImpactDialog`.
- **States:** hover, pressed (`active:scale-[0.985]`), focus ring, disabled and
  busy. While saving, block a second submit and accidental dismissal.

Custom tappable elements outside `Button` need their own 44px touch target on
touch screens and a visible focus ring.

### Person chips and avatars

Use `PersonChip` (`src/components/admin/PersonChip.tsx`) for owners, project
managers, design leads, preparers and accountants across lists, detail strips and
cards. Each person receives a deterministic 2-letter monogram in one of six
mineral hues (`blue`, `emerald`, `amber`, `rose`, `violet`, `cyan`) with a 1px
inset ring. `UserList` uses the same deterministic monogram pattern at `h-9 w-9`.

### Record code badges

Display record identifiers (`PJ-`, `DP-`, `HD-`, `RR-`, `QA-`, `VO-`, `EOT-`,
`RFI-`, `R1`) as compact monospace pills (`font-mono text-xs`) tinted with their
module accent. On detail pages, place the code badge inside the `<h1>` element
alongside the record name so screen readers and heading locators match both.

Equipment codes such as `MTC-002` use `border-info/30 bg-info-soft text-info-strong`
in the list and detail sheet. Keep the code blue throughout the equipment
lifecycle. Show service warnings and overdue notices in separate status pills.

### Status pills

One shared tag: 13px medium text, an 8px dot, no fill, no border, never wrapping. Tone comes from the status tone map (`StatusPill.tsx`); construction
screens use `ConstructionStatusBadge` and `constructionStatus.ts`. Severity and
status are shown separately. Each construction register must define a tone
for its statuses and share that mapping with the project view. Keep the
translated label visible at every screen width.

### Notices and workflow banners

A problem that belongs to a record sits directly under that record, full width,
on a soft tone with an icon: the reason in body text (75 characters per line at
most) and the buttons that resolve it beside it. Page-level workflow guidance and
policy limits (such as VO, EOT and RFI) sit in a compact elevated card with a 3px
left module rule beside the primary create button.

### Cards, tables and lists

Elevated white cards (`rounded-xl border border-border/80 bg-card`) with a crisp
slate table header (`bg-slate-50/90` or `bg-workspace/65`) and subtle row hover.
Tables keep to the columns a person compares; reference facts go in one metadata
line under the record name.

Reuse `PageLoading`, `PageEmpty`, `PageError`, `InlineWarning` and
`ListPagination`. Prefer an in-place skeleton when it keeps the layout stable.
Loading never looks like "no records"; a failed load never looks like an empty
project. Distinguish first use, no matches, missing prerequisite, no permission
and load failure, each with its next step. An expired session sends the person to
sign in. Pagination keeps search focus and resets or clamps the page when the
data changes.

### Progress curves

An S-curve names its sources (CRM master schedule, the selected CM plan and BCH
site actuals), the date axis, completion percentage, plan version and period. Use
different line patterns as well as colour, give the same values in an accessible
table, and leave gaps where actuals are missing; never draw an illustrative curve
or an unapproved formula. Without a baseline, say what is missing and link to the
record that provides it.

### Forms and settings

Use the shared `Input`, `Select`, `Textarea`, `Dialog`, `AlertDialog` and
`SettingsSection` components so heights, borders, focus rings and headers match
across modules. Every field carries a persistent label, a unique ID through
`FieldScope`, consistent required/optional markers, and the format rule with an
example beside the field before submission. Validate on the client for guidance
and on the server for protection. A rejected save keeps everything the user typed
and says why, in the user's language. Dialogs close only after the server
confirms success, then return focus to the control that opened them.

`SettingsSection` frames each section icon in a `36px` tinted badge
(`bg-rose-50/85 text-brand ring-rose-200/75`) above a thin header rule across all
Settings Center tabs.

### Navigation

Sidebar, breadcrumb, page title and tab use the same business noun. The active
sidebar item carries a filled Nicon crimson-coral pill, a written label and
`aria-current`. Hidden navigation is not authorization.

### Motion

Motion answers an action. It never decorates and never delays work.

| Moment                                      | Duration | Properties                                  |
| ------------------------------------------- | -------- | ------------------------------------------- |
| Hover, focus, pressed, colour, row tint     | 150ms    | colour, background, border, box-shadow      |
| Filter bar and tab panel reveal             | 160ms    | opacity, transform (`translateY(3px -> 0)`) |
| Sidebar group expand and collapse           | 200ms    | grid-template-rows, opacity                 |
| Menu, popover, select, tooltip              | 150ms    | opacity, transform                          |
| Dialog and toast enter or leave             | 200ms    | opacity, transform                          |
| Drawer (sheet) open; close is shorter       | 250ms    | transform, opacity                          |
| Accordion and disclosure                    | 200ms    | height                                      |
| Skeleton while loading                      | looping  | opacity                                     |

Use `cubic-bezier(0.22, 1, 0.36, 1)` for smooth ease-out deceleration without
spring bounce. Name the properties you animate and avoid `transition-all` on
layout containers. Apart from sidebar and accordion disclosure height, do not
animate layout.

**The Reduced Motion Rule.** Under `prefers-reduced-motion: reduce`, movement,
zoom and smooth scrolling stop and changes happen at once. This is one global
rule in `nihomeweb/src/index.css`. A busy spinner may keep turning.

No page-entrance animation, staggered lists, counting numbers, bouncing or
looping decoration.

## Do's and Don'ts

### Do

- **Do** show project, record, state and next permitted action together. Inside a
  project, the project bar does this for the whole page.
- **Do** put waiting, overdue and blocked work where the eye lands first.
- **Do** explain a blocked action: the reason and the step that unblocks it.
- **Do** say what is true: a file waiting for Google Drive is not synchronized, a
  lost file is not "synced", missing actual progress is not 0%, a draft plan is
  not a published baseline.
- **Do** keep typed input and decision reasons until the server confirms success.
- **Do** write short, friendly Vietnamese first, with keys in all four languages.
- **Do** use `PersonChip` for people and `IBM Plex Mono` for codes, WBS, dates
  and amounts.
- **Do** check real content at 390, 768, 1024, 1280 and 1440px, at 200% zoom,
  with the keyboard, and with reduced motion on.
- **Do** follow the server's authorization, independent-review and
  deletion-impact contracts: permanent deletion shows impact, blockers and file
  consequences and asks for the record code (`CLAUDE.md`, Hard-delete policy).

### Don't

- **Don't** wash whole cards or pages in colour; restrict module hues to sidebar
  icons, 3px accent rules and compact code badges.
- **Don't** use `enabled:` selectors on `Button` gradients (breaks `<Button asChild><Link>`)
  or stack `bg-destructive` over a gradient button.
- **Don't** add a third menu level, a menu inside a tab, a seventh tab, or a
  checkbox, "Views" control or bulk bar that no spec has delivered.
- **Don't** use colour alone, or a tooltip or truncation alone, to carry a name,
  reason or prerequisite.
- **Don't** make a row-level delete the loudest thing in a row.
- **Don't** replace business names with internal IDs, abbreviations or raw JSON.
- **Don't** invent records, formulas or counts to fill a dashboard, or call a
  list or chart complete when data is missing or truncated.
- **Don't** close a dialog after a failed action or reset the user's work.
- **Don't** nest heavy shadowed cards inside cards or add page-entrance
  animations.
