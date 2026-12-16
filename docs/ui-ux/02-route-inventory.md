# Route and page inventory

Every route below is verified directly from `nihomeweb/src/App.tsx` (lines 240 to 916). No routes are invented or omitted.

## Summary counts

- Public and portal routes: 17 (including `/my-profile`, `/vendor/rfqs`, `/forbidden`, and catch-all `*`).
- Authenticated admin routes: 109 total route declarations (94 active screen routes and 15 legacy redirect routes).
- Pages importing `AdminLayout`: 66 distinct page components.
- Sidebar navigation sections: 4 (`My work`, `Projects`, `Company`, `Administration`) grouping 13 collapsible module groups plus 6 top-level personal links.

## Public, auth, and external portal routes

| Route | Page Component | Auth / Permission Gate | Scope Note |
| --- | --- | --- | --- |
| `/` | `pages/Index.tsx` | Public | Public NICON site (outside `DESIGN.md` admin scope) |
| `/profile` | `pages/Profile.tsx` | Public | Public company profile |
| `/services`, `/services/:slug` | `Services.tsx`, `ServiceDetail.tsx` | Public | Public services catalog |
| `/projects`, `/projects/:slug` | `Projects.tsx`, `ProjectDetail.tsx` | Public | Public project portfolio |
| `/news`, `/news/:slug` | `News.tsx`, `NewsDetail.tsx` | Public | Public news |
| `/activities`, `/activities/:slug` | `Activities.tsx`, `ActivityDetail.tsx` | Public | Public company activities |
| `/clients` | `pages/Clients.tsx` | Public | Public client list |
| `/recruitment` | `pages/Recruitment.tsx` | Public | Public careers page |
| `/contact` | `pages/Contact.tsx` | Public | Public contact form |
| `/login` | `pages/Login.tsx` | Public | Sign-in screen |
| `/forgot-password` | `pages/ForgotPassword.tsx` | Public | OTP password reset |
| `/vendor/rfqs` | `pages/VendorRfqPortal.tsx` | Public token | External vendor RFQ quote portal |
| `/my-profile` | `pages/MyProfile.tsx` | `ProtectedRoute` | Signed-in user profile and password |
| `/forbidden` | `pages/Forbidden.tsx` | Public | 403 permission recovery page |
| `*` | `pages/NotFound.tsx` | Public | 404 fallback |

## Phase 1 and Phase 2: Application shell, dashboard, and personal workspace

| Route | Page Component | Permission Gate | Current Anatomy |
| --- | --- | --- | --- |
| `/admin` | `pages/admin/Dashboard.tsx` | `dashboard` | `PageHeader`, `AttentionPanel`, 4 gradient `StatTile`s, `SalesFunnelPanel`, 3 CMS/HR charts |
| `/admin/notifications` | `pages/admin/Notifications.tsx` | `dashboard` | Custom header, list of notifications (no `PageHeader`) |
| `/admin/my-work` | `pages/admin/MyWork.tsx` | `workPackages` | `PageHeader`, `Tabs` (4 tabs: attention, approvals, plan, board), `ListTabs`, `MyWorkBoard` |
| `/admin/daily-reports` | `pages/admin/DailyReports.tsx` | `workPackages` | `PageHeader`, custom report composer and history |
| `/admin/approval-delegations` | `pages/admin/ApprovalDelegations.tsx` | `workPackages` | `PageHeader`, delegation list and dialog |
| `/admin/complaints` | `pages/admin/Complaints.tsx` | `COMPLAINT_PERMS` | `PageHeader`, `ListTabs`, `ListPanel`, `ComplaintDetailSheet` |

## Phase 3: CRM and sales

| Route | Page Component | Permission Gate | Current Anatomy |
| --- | --- | --- | --- |
| `/admin/customers` | `pages/admin/Customers.tsx` (2,647L) | `customers` | `PageHeader`, `ListTabs`, `ListPanel`, detail dialog with tabs |
| `/admin/leads`, `/admin/leads/:id` | `pages/admin/Leads.tsx` (1,564L) | `leads` | `PageHeader`, `ListTabs`, `ListPanel`, detail dialog |
| `/admin/opportunities`, `/admin/opportunities/:id` | `pages/admin/Opportunities.tsx` (2,601L) | `opportunities` | `PageHeader`, `ListTabs`, `ListPanel`, list + Kanban board + detail dialog |
| `/admin/surveys` | `pages/admin/Surveys.tsx` (1,170L) | `surveys` | `PageHeader`, `ListPanel`, raw table |
| `/admin/surveys/:id` | `pages/admin/SurveyDetail.tsx` | `surveys` | Custom detail header, conditions and media panels |
| `/admin/quotes` | `pages/admin/Quotes.tsx` (966L) | `quotes` | `PageHeader`, `ListTabs`, `ListPanel`, raw table |
| `/admin/quotes/:id` | `pages/admin/QuoteDetail.tsx` (2,710L) | `quotes` | Custom detail header, pricing/BOQ, approval chain, documents |
| `/admin/tenders` | `pages/admin/Tenders.tsx` (1,234L) | `tenders` | `PageHeader`, `PageTabs`, `ListPanel`, statistics panel |
| `/admin/tenders/:id` | `pages/admin/TenderDetail.tsx` (2,617L) | `tenders` | Custom detail header, stage/checklist/estimate panels |
| `/admin/contracts` | `pages/admin/Contracts.tsx` (2,723L) | `contracts` | `PageHeader`, `ListTabs`, `ListPanel` (reference list implementation) |
| `/admin/contracts/:id` | `pages/admin/ContractDetail.tsx` (1,074L) | `contracts` | `ContractHeader`, 2-column detail + review panel (reference detail implementation) |
| `/admin/material-rates`, `/admin/material-rates/investment` | `pages/admin/MaterialRates.tsx` (1,932L) | `materialRates` | `PageHeader`, `MaterialRatesNav`, custom filters and raw tables |
| `/admin/material-rates/boq` | `pages/admin/BoqTemplateLibrary.tsx` | `materialRates` | `PageHeader`, `MaterialRatesNav`, BOQ template manager |
| `/admin/capability-documents` | `pages/admin/CapabilityDocuments.tsx` (1,238L) | `capabilityDocs` | `PageHeader`, `ListPanel`, raw table |

## Phase 4: Design projects

| Route | Page Component | Permission Gate | Current Anatomy |
| --- | --- | --- | --- |
| `/admin/design-projects` | `pages/admin/DesignProjects.tsx` (1,167L) | `designProjects` | `PageHeader`, `ListTabs`, `ListPanel`, raw table |
| `/admin/design-projects/:id` | `pages/admin/DesignProjectDetail.tsx` | `DesignProjectDetailAccess` | Back link, `PageHeader`, 3-stage progress strip, `ScrollableTabsList` (5 tabs: overview, concept, basic, shop, ifc) |
| `/admin/design-projects/:id/coordination` | `pages/admin/DesignProjectDetail.tsx` (`group="coordination"`) | `DesignProjectDetailAccess` | Same frame with 4 tabs: team, schedule, reviews, docs |
| `/admin/design-approvals` | `pages/admin/DesignApprovals.tsx` | Authenticated | `PageHeader`, `PageTabs`, approval inbox |
| `/admin/design-reviews/:id` | `pages/admin/DesignReviewInbox.tsx` | Authenticated | Redirect/wrapper to review tab |
| `/admin/ifc-releases/:id` | `pages/admin/IfcReleaseApproval.tsx` | Authenticated | Standalone IFC release approval view |

## Phase 5 and Phase 6: Project management, work packages, permits, reports, and documents

Note: Document management does not have a standalone global route. It lives inside Operational Project Detail (`ProjectDocumentsPanel`), Design Project Detail (`DesignProjectDocumentsTab`), Contract Detail (`ContractDocumentsTab`), Capability Documents (`/admin/capability-documents`), and Settings Google Drive (`/admin/settings?tab=drive`).

| Route | Page Component | Permission Gate | Current Anatomy |
| --- | --- | --- | --- |
| `/admin/operational-projects`, `/admin/operational-projects/:id` | `pages/admin/OperationalProjects.tsx` (2,055L) | `operationalProjects` | List uses `PageHeader` + `ListPanel`; detail stacks summary, site details, master schedule, closure gates, BOQ, and 6 open accordions (`team`, `documents`, `timeline`, `opportunities`, `quotes`, `contracts`) |
| `/admin/work-packages`, `/projects`, `/contracts`, `/internal`, `/:id` | `pages/admin/DepartmentWorkPackages.tsx` (2,477L) | `workPackages` | Custom header, board/list toggle, `WorkTaskDetail` |
| `/admin/reports/projects` | `pages/admin/ProjectReports.tsx` (1,098L) | `projectReports` | `PageHeader`, project picker (not `ProjectBar`), `PageTabs` (6 tabs) |
| `/admin/permits` | `pages/admin/Permits.tsx` | `permits` | `PageHeader`, `PageTabs`, permit register and legal checklist templates |
| `/admin/kpi` | `pages/admin/KpiDashboard.tsx` (901L) | `kpi` | `PageHeader`, KPI filters, raw tables and appeals |
| `/admin/kpi/configuration` | `pages/admin/KpiConfiguration.tsx` (964L) | `kpiManage` | `PageHeader`, `PageTabs`, raw tables |

## Additional ERP modules present in repository: Procurement and finance

These two major ERP modules exist in `App.tsx` and share layout/design-system components with Projects and Construction.

| Route | Page Component | Permission Gate | Current Anatomy |
| --- | --- | --- | --- |
| `/admin/vendors` | `pages/admin/procurement/VendorPage.tsx` | `vendors` | `PageHeader`, `ListPanel`, raw table |
| `/admin/vendors/:id` | `pages/admin/procurement/VendorDetail.tsx` | `vendors` | Custom detail header, raw table |
| `/admin/procurement-control/rfqs` | `pages/admin/procurement/RfqPage.tsx` (1,246L) | `procurementRfqs` | `PageHeader`, `ProjectBar`, `ListPanel`, quote comparison table |
| `/admin/procurement-control` | `pages/admin/procurement/ProcurementControlPage.tsx` (1,688L) | Multi-perm procurement | `PageHeader`, `ProjectBar`, `ScrollableTabsList` |
| `/admin/procurement-control/execution` | `ProcurementControlPage` (`group="execution"`) | Multi-perm procurement | `PageHeader`, `ProjectBar`, `ScrollableTabsList` |
| `/admin/procurement-control/projects/:projectId/boq/:boqId` | `BoqRevisionDetailPage.tsx` (1,048L) | `procurement` | Custom detail view, raw table |
| `/admin/procurement-control/projects/:projectId/material-requests/:requestId` | `MaterialRequestDetailPage.tsx` (1,020L) | `procurementMaterialRequests` | Custom detail view, raw table |
| `/admin/procurement-control/projects/:projectId/material-alerts/:alertId` | `MaterialAlertDetailPage.tsx` | `procurementMaterialAlerts` | Custom detail view |
| `/admin/procurement-control/projects/:projectId/warehouse/:transactionType/:transactionId` | `WarehouseTransactionDetailPage.tsx` | `procurementWarehouse` | Custom detail view, raw table |
| `/admin/finance-control` | `pages/admin/finance/FinanceControlPage.tsx` (1,959L) | Multi-perm finance | `PageHeader`, unscrollable `TabsList`, payments/periods/corrections |
| `/admin/finance/contracts` | `ContractsPage` (`mode="upstream"`) | Upstream contract perms | Shared with `Contracts.tsx` |
| `/admin/finance/input-contracts` | `ContractsPage` (`mode="downstream"`) | Downstream contract perms | Shared with `Contracts.tsx` |

## Phase 7 and Phase 8: Construction management, completion, and handover

Completion and handover (`asbuilt`, `handover`) live inside CM Quality (`/admin/construction/cm/quality`) alongside `AsBuiltDocumentCategoriesPage`, plus project-level closure gates inside `/admin/operational-projects/:id`.

| Route | Page Component | Permission Gate | Current Anatomy |
| --- | --- | --- | --- |
| `/admin/construction/bch/operations` | `BchOperationsPortal.tsx` | Resource / diary / rolling plans | `ConstructionWorkspaceShell` (`ProjectBar`, `touchFriendly`), `ScrollableTabsList` (3 tabs: resources, diary, rollingPlan) |
| `/admin/construction/bch/qa-qc` | `BchQaQcPortal.tsx` | QA/QC / punch / acceptance / HSE | `ConstructionWorkspaceShell` (`touchFriendly`), `ScrollableTabsList` (4 tabs: dossiers, punchlist, acceptance, hse) |
| `/admin/construction/bch/qs` | `BchQsPage.tsx` | `constructionQs` | `ConstructionWorkspaceShell` (`touchFriendly`), `QsBatchesPanel` |
| `/admin/construction/variation-orders` | `VariationOrdersPage.tsx` | `variationOrders` | `ConstructionWorkspaceShell`, VO list and review |
| `/admin/construction/schedule-extensions` | `ScheduleExtensionsPage.tsx` | `scheduleExtensions` | `ConstructionWorkspaceShell`, extension requests |
| `/admin/construction/rfis` | `RfisPage.tsx` | `rfis` | `ConstructionWorkspaceShell`, RFI workspace |
| `/admin/construction/rfis/queue` | `RfiQueuePage.tsx` | `rfis` | Standalone cross-project RFI queue (no `PageHeader`) |
| `/admin/construction/material-samples` | `MaterialSamplesPage.tsx` | `materialSamples` | `ConstructionWorkspaceShell`, material samples |
| `/admin/construction/site-submittals` | `SiteSubmittalsPage.tsx` | `shopDrawings` | `ConstructionWorkspaceShell`, site submittals |
| `/admin/construction/cm/schedule` | `CmAreaPage` (`area="schedule"`) | CM prep / tasks | `ConstructionWorkspaceShell`, `ScrollableTabsList` (plan, tasks, diary) |
| `/admin/construction/cm/commercial` | `CmAreaPage` (`area="commercial"`) | Resources / QS review | `ConstructionWorkspaceShell`, `ScrollableTabsList` (resources, qs) |
| `/admin/construction/cm/quality` | `CmAreaPage` (`area="quality"`) | Quality / acceptance / as-built / handover | `ConstructionWorkspaceShell`, `ScrollableTabsList` (dossiers, punchlist, acceptance, asbuilt, handover) |
| `/admin/construction/cm/safety` | `CmAreaPage` (`area="safety"`) | HSE confirm / close | `ConstructionWorkspaceShell`, `HseViolationsPanel` |
| `/admin/construction/cm/contracts` | `CmAreaPage` (`area="contracts"`) | `contracts` | `ConstructionWorkspaceShell`, `CmContractsPanel` |
| `/admin/construction/asbuilt-categories` | `AsBuiltDocumentCategoriesPage.tsx` | `constructionAsBuiltCategories` | `PageHeader`, category management |

## Phase 9: Administration, company content, branding, and processes

| Route | Page Component | Permission Gate | Current Anatomy |
| --- | --- | --- | --- |
| `/admin/users` | `pages/admin/users/UserList.tsx` | `users` | `PageHeader`, `ListPanel`, raw table, `UserFormModal` |
| `/admin/roles`, `/admin/roles/:id` | `pages/admin/users/RoleList.tsx` (1,726L) | `rbacRoles` | `PageHeader`, `PageTabs` (editor, groups, matrix), raw tables and `<select>` |
| `/admin/settings` | `pages/admin/SettingsCenter.tsx` (1,060L) | `settings` | `PageHeader`, `PageTabs` (5 tabs: general, limits, files, content, drive) |
| `/admin/translations` | `pages/admin/settings/Translations.tsx` (1,177L) | Translations perms | `PageHeader`, `PageTabs`, `ListPanel` |
| `/admin/master-data` | `pages/admin/MasterData.tsx` | `masterData` | `PageHeader`, raw table |
| `/admin/workflows` | `pages/admin/Workflows.tsx` (1,089L) | `workflow` | `PageHeader`, raw table |
| `/admin/email-templates` | `pages/admin/EmailTemplateConfig.tsx` | `emailTemplates` | `PageHeader`, template editor and preview |
| `/admin/email-queue` | `pages/admin/ApprovalEmailQueue.tsx` | `settings` | `PageHeader`, raw table, raw `<select>` |
| `/admin/activity-log` | `pages/admin/ActivityLog.tsx` (826L) | `activityLog` | `PageHeader`, `ListTabs`, `ListPanel`, raw table, raw `<select>` |
| `/admin/activities` (+ `new`, `:slug/edit`, `:slug`) | `Activities.tsx`, `ActivityForm`, `ActivityView` | `activities` | Legacy unmigrated list (custom header, stacked filter card, raw table) |
| `/admin/news` (+ `new`, `:slug/edit`, `:slug`) | `News.tsx`, `NewsForm`, `NewsView` | `news` | Legacy unmigrated list |
| `/admin/projects` (+ `new`, `:slug/edit`, `:slug`) | `Projects.tsx`, `ProjectForm`, `ProjectView` | `projects` | Legacy unmigrated list (website portfolio projects) |
| `/admin/services` | `Services.tsx` (1,153L) | `services` | Legacy unmigrated list |
| `/admin/recruitment` (+ `new`, `:id/edit`), `employment-types` | `Recruitment.tsx`, `JobPositionForm`, `EmploymentTypes.tsx` | `recruitment` / `recruitmentOptions` | Legacy unmigrated lists |
| `/admin/contacts`, `/admin/categories` | `Contacts.tsx`, `Categories.tsx` | `contacts`, `categories` | Legacy unmigrated lists |
| `/admin/clients`, `/partners`, `/suppliers`, `/awards` | `LogosManager.tsx` (4 routes) | `logos` | Legacy custom CSS (`.admin-logo-manager`, `.logo-modal`) |
| `/admin/about` | `AboutContent.tsx` (2,396L) | `about` | Legacy custom CSS (`.admin-about-page`, `.admin-about-dialog`) |
| `/admin/processes/:group` (8 routes: `general`, `ptcskh`, `dt`, `tk`, `tc`, `ttqtct`, `qlns`, `mhdgncu`) | `ProcessList.tsx` (938L) | `processes` | Custom header, process document manager |

## Legacy redirect routes (15)

Preserve all 15 redirects unchanged to avoid breaking bookmarks, notifications, and emails:

- `/admin/posts`, `/admin/posts/new`, `/admin/posts/:slug`, `/admin/posts/:slug/edit` -> `/admin/activities...`
- `/admin/finance/contracts/:id`, `/admin/finance/input-contracts/:id` -> `/admin/contracts/:id?returnTo=...`
- `/admin/construction/tasks`, `/progress`, `/diary`, `/punchlist`, `/hse`, `/acceptance`, `/asbuilt`, `/handover`, `/bch/resource-requests`, `/cm` -> role-based BCH or CM workspace routes
- `/admin/languages` -> `/admin/translations`
- `/admin/project-categories` -> `/admin/categories?tab=projects`
- `/admin/slideshow` -> `/admin/settings?tab=content&section=slideshow`
