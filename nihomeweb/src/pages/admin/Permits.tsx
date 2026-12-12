import { useCallback, useEffect, useMemo, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Plus } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import LegalActivationWizard from "@/components/admin/LegalActivationWizard";
import LegalChecklistTemplates from "@/components/admin/LegalChecklistTemplates";
import { PageHeader, PageTabs } from "@/components/admin/ListLayout";
import { useI18n } from "@/lib/i18n";
import { useUiError } from "@/hooks/useUiError";
import { PageError } from "@/components/PageState";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { collectLookupPages } from "@/lib/pagination";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { FieldScope } from "@/components/ui/field-scope";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { adminApi, type OperationalProjectListItemResponse } from "@/services/adminApi";
import PermitRegister from "./permits/PermitRegister";

type PageTab = "permits" | "templates";

const AdminPermits = () => {
  const { t } = useI18n();
  const uiError = useUiError();
  const { has } = usePermissions();
  const [searchParams, setSearchParams] = useSearchParams();
  const canManage = has(ADMIN_PERMS.permitsManage);
  const canViewTemplates = has("permit.templates.view");
  const tab: PageTab =
    canViewTemplates && searchParams.get("tab") === "templates" ? "templates" : "permits";

  const [projectId, setProjectId] = useState<number | null>(() => {
    const value = Number(searchParams.get("operationalProjectId"));
    return Number.isInteger(value) && value > 0 ? value : null;
  });
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [projectsError, setProjectsError] = useState("");
  const [pickingProject, setPickingProject] = useState(false);
  const [pickedId, setPickedId] = useState<number | null>(null);
  const [setupProjectId, setSetupProjectId] = useState<number | null>(null);
  const [reloadToken, setReloadToken] = useState(0);

  const loadProjects = useCallback(() => {
    setProjectsError("");
    void collectLookupPages((page) => adminApi.listOperationalProjects({ pageSize: 200, page }))
      .then(({ data }) => setProjects(data.items ?? []))
      .catch((cause) => setProjectsError(uiError(cause)));
  }, [uiError]);

  useEffect(loadProjects, [loadProjects]);

  const projectOptions = useMemo(
    () =>
      projects.map((project) => ({
        value: String(project.id),
        label: `${project.code} — ${project.name}`,
      })),
    [projects],
  );

  const startSetup = () => {
    if (projectId) {
      setSetupProjectId(projectId);
      return;
    }
    setPickedId(null);
    setPickingProject(true);
  };

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("permits.pageTitle")}
          description={t("permits.intro")}
          actions={
            canManage ? (
              <Button onClick={startSetup}>
                <Plus className="mr-1 h-4 w-4" />
                {t("permits.setupLegal")}
              </Button>
            ) : undefined
          }
        />

        {canViewTemplates ? (
          <PageTabs<PageTab>
            label={t("permits.pageTitle")}
            tabs={[
              { value: "permits", label: t("permits.tab.permits"), testId: "permits-tab-list" },
              {
                value: "templates",
                label: t("legalTemplates.title"),
                testId: "permits-tab-templates",
              },
            ]}
            value={tab}
            onChange={(next) =>
              setSearchParams(
                (current) => {
                  const params = new URLSearchParams(current);
                  if (next === "templates") params.set("tab", next);
                  else params.delete("tab");
                  return params;
                },
                { replace: true },
              )
            }
          />
        ) : null}

        {tab === "templates" ? <LegalChecklistTemplates /> : null}
        {/* Stays mounted so filters and the page number survive a tab switch. */}
        <div hidden={tab !== "permits"}>
          <PermitRegister
            projectId={projectId}
            onProjectChange={setProjectId}
            projectOptions={projectOptions}
            reloadToken={reloadToken}
          />
        </div>
      </div>

      <Dialog open={pickingProject} onOpenChange={setPickingProject}>
        <DialogContent className="max-w-lg">
          <DialogHeader>
            <DialogTitle>{t("permits.setupLegal")}</DialogTitle>
            <DialogDescription>{t("permits.setup.pickHint")}</DialogDescription>
          </DialogHeader>
          {projectsError ? <PageError message={projectsError} onRetry={loadProjects} /> : null}
          <FieldScope className="space-y-1">
            <Label>{t("permits.field.project")} *</Label>
            <SearchableSelect
              ariaLabel={t("permits.field.project")}
              value={pickedId != null ? String(pickedId) : ""}
              onChange={(value) => setPickedId(value ? Number(value) : null)}
              options={projectOptions}
              placeholder={t("permits.form.selectProject")}
            />
          </FieldScope>
          <DialogFooter className="gap-2">
            <Button variant="outline" onClick={() => setPickingProject(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              disabled={pickedId == null}
              onClick={() => {
                setPickingProject(false);
                setSetupProjectId(pickedId);
              }}
            >
              {t("common.next")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {setupProjectId ? (
        <LegalActivationWizard
          operationalProjectId={setupProjectId}
          open
          onOpenChange={(next) => {
            if (!next) setSetupProjectId(null);
          }}
          onActivated={async () => setReloadToken((current) => current + 1)}
        />
      ) : null}
    </AdminLayout>
  );
};

export default AdminPermits;
