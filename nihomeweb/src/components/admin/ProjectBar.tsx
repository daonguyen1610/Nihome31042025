import type { ReactNode } from "react";
import { Building2, FolderKanban, UserRound } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { PersonChip } from "@/components/admin/PersonChip";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useI18n } from "@/lib/i18n";
import { operationalProjectStatusClass } from "@/lib/operationalProjectStatus";
import type { OperationalProjectListItemResponse } from "@/services/adminApi";

type ProjectBarItem = Pick<OperationalProjectListItemResponse, "id" | "code" | "name"> &
  Partial<
    Pick<OperationalProjectListItemResponse, "customerName" | "projectManagerName" | "status">
  >;

/**
 * The project frame of a project workspace (DESIGN.md, "Project workspace"): the one project
 * selector with the project's status on its label row and, from `sm`, the customer and manager.
 * Below `sm` only the selector and the status show, so open work stays near the top on a phone.
 */
export function ProjectBar({
  id,
  testId,
  label,
  placeholder,
  projects,
  selectedProjectId,
  onChange,
  disabled,
  actions,
  allProjectsLabel,
  search,
}: {
  id: string;
  testId?: string;
  label: string;
  placeholder: string;
  projects: ProjectBarItem[];
  selectedProjectId: number | null;
  onChange: (projectId: string) => void;
  disabled?: boolean;
  /** Page-level buttons such as a refresh, kept at the end of the bar. */
  actions?: ReactNode;
  allProjectsLabel?: string;
  search?: { value: string; onChange: (value: string) => void; loading: boolean };
}) {
  const { t } = useI18n();
  const selectedProject = projects.find((project) => project.id === selectedProjectId);

  return (
    <div className="erp-surface flex flex-wrap items-center gap-x-5 gap-y-2.5 rounded-xl border border-border/80 border-l-[3px] border-l-info bg-card px-4 py-3 hover:border-border lg:flex-nowrap lg:items-center">
      <div className="flex w-full min-w-0 items-center gap-2.5 lg:w-[29rem] lg:shrink-0">
        <div className="min-w-0 flex-1 space-y-1">
          <div className="flex items-center justify-between gap-2">
            <Label
              htmlFor={id}
              className="flex items-center gap-1.5 text-[11px] font-medium text-muted-foreground"
            >
              <FolderKanban className="h-3.5 w-3.5 shrink-0" aria-hidden />
              {label}
            </Label>
            {selectedProject?.status && (
              <Badge
                variant="outline"
                className={operationalProjectStatusClass[selectedProject.status]}
              >
                {t(`operationalProjects.status.${selectedProject.status}`)}
              </Badge>
            )}
          </div>
          <div className="flex items-center gap-2">
            <SearchableSelect
              id={id}
              data-testid={testId}
              ariaLabel={label}
              value={
                selectedProjectId == null
                  ? allProjectsLabel
                    ? "all"
                    : ""
                  : String(selectedProjectId)
              }
              onChange={onChange}
              options={[
                ...(allProjectsLabel ? [{ value: "all", label: allProjectsLabel }] : []),
                ...projects.map((project) => ({
                  value: String(project.id),
                  label: project.code ? `${project.code} · ${project.name}` : project.name,
                })),
              ]}
              searchValue={search?.value}
              onSearchValueChange={search?.onChange}
              shouldFilter={!search}
              loading={search?.loading}
              loadingText={t("common.loading")}
              placeholder={placeholder}
              searchPlaceholder={t("common.search")}
              disabled={disabled}
              className="h-auto min-h-9 min-w-0 flex-1 whitespace-normal py-1.5 text-left text-[13px] font-medium [&>span>span]:whitespace-normal [&>span>span]:break-words [&>span>span]:overflow-visible"
            />
            {actions}
          </div>
        </div>
      </div>
      {selectedProject?.customerName && (
        <dl className="hidden min-w-0 basis-full grid-cols-2 gap-x-5 gap-y-1.5 border-t border-border/70 pt-2.5 sm:grid lg:flex-1 lg:basis-auto lg:border-l lg:border-t-0 lg:pl-5 lg:pt-0">
          <div className="min-w-0">
            <dt className="flex items-center gap-1.5 text-[11px] text-muted-foreground">
              <Building2 className="h-3 w-3 shrink-0" aria-hidden />
              {t("operationalProjects.field.customer")}
            </dt>
            <dd className="mt-0.5 truncate text-[13px] font-medium text-foreground">
              {selectedProject.customerName}
            </dd>
          </div>
          {selectedProject.projectManagerName && (
            <div className="min-w-0">
              <dt className="flex items-center gap-1.5 text-[11px] text-muted-foreground">
                <UserRound className="h-3 w-3 shrink-0" aria-hidden />
                {t("operationalProjects.field.manager")}
              </dt>
              <dd className="mt-1 truncate text-[13px] font-medium text-foreground">
                <PersonChip name={selectedProject.projectManagerName} size="xs" />
              </dd>
            </div>
          )}
        </dl>
      )}
    </div>
  );
}
