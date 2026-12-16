import { Link } from "react-router-dom";
import { Kanban, LayoutGrid, Plus, Search } from "lucide-react";
import { ListPagination } from "@/components/admin/ListPagination";
import { ListPanel, PageHeader } from "@/components/admin/ListLayout";
import { ListSkeleton } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { cn } from "@/lib/utils";
import type { WorkPackagePurpose, WorkPackageStatus } from "@/services/adminApi";
import { WorkPackageBoard } from "./WorkPackageBoard";
import { WorkPackageCard } from "./WorkPackageCard";
import {
  statusTone,
  type WorkPackageListView,
  type useDepartmentWorkPackages,
} from "./useDepartmentWorkPackages";

type ListState = ReturnType<typeof useDepartmentWorkPackages>;

const PURPOSES: readonly WorkPackagePurpose[] = [
  "General",
  "ProcurementInputPricing",
  "FinanceCommercialReview",
  "FinanceTenderReview",
  "TenderPlanning",
  "LegalPermitting",
];

const ALL_FILTER = "__all__";

const VIEWS: readonly { value: WorkPackageListView; icon: typeof Kanban; labelKey: string }[] = [
  { value: "board", icon: Kanban, labelKey: "workPackages.view.board" },
  { value: "cards", icon: LayoutGrid, labelKey: "workPackages.view.cards" },
];

/** Board or cards: the same packages and filters, two ways to read them. */
function ViewSwitch({
  value,
  onChange,
  label,
  t,
}: {
  value: WorkPackageListView;
  onChange: (next: WorkPackageListView) => void;
  label: string;
  t: ListState["t"];
}) {
  return (
    <div role="group" aria-label={label} className="flex gap-1 rounded-lg bg-muted p-1">
      {VIEWS.map(({ value: view, icon: Icon, labelKey }) => (
        <button
          key={view}
          type="button"
          aria-pressed={value === view}
          onClick={() => onChange(view)}
          className={cn(
            "flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring pointer-coarse:min-h-11",
            value === view
              ? "bg-background text-foreground"
              : "text-muted-foreground hover:text-foreground",
          )}
        >
          <Icon className="h-4 w-4" aria-hidden="true" />
          {t(labelKey)}
        </button>
      ))}
    </div>
  );
}

/** The work package list page: heading, project/internal switch, filters and the packages. */
export function WorkPackageList({ state }: { state: ListState }) {
  const {
    t,
    activeSubPage,
    canCreate,
    openCreatePackage,
    subPages,
    params,
    kind,
    kindFromPath,
    search,
    updateFilter,
    setParams,
    filtersOpen,
    setFiltersOpen,
    activeFilterCount,
    departmentFilter,
    statusFilter,
    purposeFilter,
    projectFilter,
    canViewProjects,
    options,
    projects,
    loading,
    rows,
    total,
    page,
    setPage,
    LIST_PAGE_SIZE,
    view,
    setView,
  } = state;
  const narrowed = Boolean(search) || activeFilterCount > 0;
  return (
    <>
      <PageHeader
        title={t(activeSubPage.titleKey)}
        description={t(activeSubPage.descriptionKey)}
        actions={
          canCreate ? (
            <Button className="w-full sm:w-auto" onClick={openCreatePackage}>
              <Plus className="mr-2 h-4 w-4" />
              {t("workPackages.action.create")}
            </Button>
          ) : undefined
        }
      />
      <nav
        className="flex gap-1 overflow-x-auto shadow-[inset_0_-1px_0_hsl(var(--border))]"
        aria-label={t("workPackages.subpage.navLabel")}
      >
        {subPages.map((subPage) => {
          const next = new URLSearchParams(params);
          next.delete("kind");
          next.delete("projectId");
          const query = next.toString();
          const active = subPage.kind === kind;
          return (
            <Link
              key={subPage.kind}
              to={query ? `${subPage.path}?${query}` : subPage.path}
              aria-current={active ? "page" : undefined}
              className={cn(
                "shrink-0 whitespace-nowrap border-b-2 px-3 py-2.5 text-sm font-medium transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring pointer-coarse:min-h-11",
                active
                  ? "border-primary text-primary"
                  : "border-transparent text-muted-foreground hover:text-foreground",
              )}
            >
              {t(subPage.tabKey)}
            </Link>
          );
        })}
      </nav>
      <ListPanel
        search={
          <div className="relative">
            <Label htmlFor="wp-search" className="sr-only">
              {t("workPackages.filters.search")}
            </Label>
            <Search
              className="pointer-events-none absolute left-3 top-3 h-4 w-4 text-muted-foreground"
              aria-hidden="true"
            />
            <Input
              id="wp-search"
              value={search}
              onChange={(event) => updateFilter("search", event.target.value)}
              placeholder={t("workPackages.search")}
              className="pl-9"
            />
          </div>
        }
        filterCount={activeFilterCount}
        filtersOpen={filtersOpen}
        onFiltersOpenChange={setFiltersOpen}
        onClear={
          narrowed
            ? () =>
                setParams({
                  ...(kindFromPath || kind === "Project" ? {} : { kind }),
                  ...(view === "cards" ? { view } : {}),
                })
            : undefined
        }
        tools={
          <ViewSwitch value={view} onChange={setView} label={t("workPackages.view.label")} t={t} />
        }
        filters={
          <>
            <div className="min-w-0 space-y-1">
              <Label htmlFor="wp-department">{t("workPackages.field.department")}</Label>
              <Select
                value={departmentFilter || ALL_FILTER}
                onValueChange={(value) =>
                  updateFilter("departmentId", value === ALL_FILTER ? "" : value)
                }
              >
                <SelectTrigger id="wp-department">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value={ALL_FILTER}>
                    {t("workPackages.filters.allDepartments")}
                  </SelectItem>
                  {options.departments.map((department) => (
                    <SelectItem key={department.id} value={String(department.id)}>
                      {t(department.labelKey)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="min-w-0 space-y-1">
              <Label htmlFor="wp-status">{t("workPackages.filters.status")}</Label>
              <Select
                value={statusFilter || ALL_FILTER}
                onValueChange={(value) => updateFilter("status", value === ALL_FILTER ? "" : value)}
              >
                <SelectTrigger id="wp-status">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value={ALL_FILTER}>
                    {t("workPackages.filters.allStatuses")}
                  </SelectItem>
                  {(Object.keys(statusTone) as WorkPackageStatus[]).map((status) => (
                    <SelectItem key={status} value={status}>
                      {t(`workPackages.status.${status}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            {kind !== "Internal" && canViewProjects && (
              <div className="min-w-0 space-y-1">
                <Label htmlFor="wp-project">{t("workPackages.field.project")}</Label>
                <Select
                  value={projectFilter || ALL_FILTER}
                  onValueChange={(value) =>
                    updateFilter("projectId", value === ALL_FILTER ? "" : value)
                  }
                >
                  <SelectTrigger id="wp-project">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value={ALL_FILTER}>
                      {t("workPackages.filters.allProjects")}
                    </SelectItem>
                    {projects.map((project) => (
                      <SelectItem key={project.id} value={String(project.id)}>
                        {project.code} · {project.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
            )}
            <div className="min-w-0 space-y-1">
              <Label htmlFor="wp-purpose">{t("workPackages.field.purpose")}</Label>
              <Select
                value={purposeFilter || ALL_FILTER}
                onValueChange={(value) =>
                  updateFilter("purpose", value === ALL_FILTER ? "" : value)
                }
              >
                <SelectTrigger id="wp-purpose">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value={ALL_FILTER}>
                    {t("workPackages.filters.allPurposes")}
                  </SelectItem>
                  {PURPOSES.map((purpose) => (
                    <SelectItem key={purpose} value={purpose}>
                      {t(`workPackages.purpose.${purpose}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
          </>
        }
        footer={
          !loading && total > 0 ? (
            <ListPagination
              page={page}
              pageSize={LIST_PAGE_SIZE}
              total={total}
              onPageChange={setPage}
            />
          ) : undefined
        }
      >
        {loading ? (
          <div className="p-4">
            <ListSkeleton rows={5} />
          </div>
        ) : rows.length === 0 ? (
          <p className="px-4 py-12 text-center text-muted-foreground">{t("workPackages.empty")}</p>
        ) : view === "board" ? (
          <WorkPackageBoard rows={rows} statusFilter={statusFilter} />
        ) : (
          <div className="grid gap-4 p-3 md:grid-cols-2 xl:grid-cols-3">
            {rows.map((item) => (
              <WorkPackageCard key={item.id} item={item} />
            ))}
          </div>
        )}
      </ListPanel>
    </>
  );
}
