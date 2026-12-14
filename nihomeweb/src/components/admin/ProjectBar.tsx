import type { ReactNode } from "react";
import { Badge } from "@/components/ui/badge";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useI18n } from "@/lib/i18n";
import { operationalProjectStatusClass } from "@/lib/operationalProjectStatus";
import type { OperationalProjectListItemResponse } from "@/services/adminApi";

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
}: {
  id: string;
  testId?: string;
  label: string;
  placeholder: string;
  projects: OperationalProjectListItemResponse[];
  selectedProjectId: number | null;
  onChange: (projectId: string) => void;
  disabled?: boolean;
  /** Page-level buttons such as a refresh, kept at the end of the bar. */
  actions?: ReactNode;
}) {
  const { t } = useI18n();
  const selectedProject = projects.find((project) => project.id === selectedProjectId);

  return (
    <div className="flex flex-wrap items-center gap-x-6 gap-y-3 rounded-lg border bg-card p-4 lg:flex-nowrap lg:items-end">
      <div className="w-full min-w-0 space-y-1.5 lg:w-[30rem] lg:shrink-0">
        <div className="flex items-center justify-between gap-2">
          <Label htmlFor={id}>{label}</Label>
          {selectedProject?.status && (
            <Badge
              variant="outline"
              className={operationalProjectStatusClass[selectedProject.status]}
            >
              {t(`operationalProjects.status.${selectedProject.status}`)}
            </Badge>
          )}
        </div>
        <div className="flex items-start gap-2">
          <SearchableSelect
            id={id}
            data-testid={testId}
            ariaLabel={label}
            value={selectedProjectId == null ? "" : String(selectedProjectId)}
            onChange={onChange}
            options={projects.map((project) => ({
              value: String(project.id),
              label: `${project.code} · ${project.name}`,
            }))}
            placeholder={placeholder}
            searchPlaceholder={t("common.search")}
            disabled={disabled}
            className="h-auto min-h-11 min-w-0 flex-1 whitespace-normal py-2 text-left [&>span>span]:whitespace-normal [&>span>span]:break-words [&>span>span]:overflow-visible"
          />
          {actions}
        </div>
      </div>
      {selectedProject?.customerName && (
        <dl className="hidden min-w-0 basis-full grid-cols-2 gap-x-6 gap-y-3 sm:grid lg:flex-1 lg:basis-auto">
          <div className="min-w-0">
            <dt className="text-xs text-muted-foreground">
              {t("operationalProjects.field.customer")}
            </dt>
            <dd className="break-words text-sm">{selectedProject.customerName}</dd>
          </div>
          {selectedProject.projectManagerName && (
            <div className="min-w-0">
              <dt className="text-xs text-muted-foreground">
                {t("operationalProjects.field.manager")}
              </dt>
              <dd className="break-words text-sm">{selectedProject.projectManagerName}</dd>
            </div>
          )}
        </dl>
      )}
    </div>
  );
}
