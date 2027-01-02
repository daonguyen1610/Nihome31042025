import { CompleteDesignStageDialog } from "./design/CompleteDesignStageDialog";
import { ArchivedBadge } from "@/components/admin/RecordArchive";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, Navigate, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { ArrowLeft, ArrowRight, Check } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { extractApiError } from "@/lib/apiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { InlineWarning, PageLoading, PageError } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { PageHeader } from "@/components/admin/ListLayout";
import { PersonChip } from "@/components/admin/PersonChip";
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import {
  adminApi,
  type DesignProjectResponse,
  type DesignProjectStage,
  type DesignProjectStatus,
} from "@/services/adminApi";
import { ConceptOptionsTab } from "./design/ConceptOptionsTab";
import { BasicDesignTab } from "./design/BasicDesignTab";
import { ShopDrawingTab } from "./design/ShopDrawingTab";
import { IfcReleasesTab } from "./design/IfcReleasesTab";
import { OperationalProjectTeamPanel } from "./design/DesignProjectTeamTab";
import { DesignProjectDocumentsTab } from "./design/DesignProjectDocumentsTab";
import { DesignScheduleTab } from "./design/DesignScheduleTab";
import { DesignReviewsTab } from "./design/DesignReviewsTab";
import { DesignNextStepPanel } from "./design/DesignNextStepPanel";
import {
  formatDate as formatDateInZone,
  formatDateTime as formatDateTimeInZone,
} from "@/lib/displaySettings";

import {
  DESIGN_STAGE_BADGE as STAGE_BADGE,
  DESIGN_STATUS_BADGE as STATUS_BADGE,
} from "@/lib/designStatusStyles";

const STAGE_ORDER: DesignProjectStage[] = ["Concept", "BasicDesign", "ShopDrawing", "Completed"];

const formatDate = (iso?: string | null, lang: string = "vi"): string => {
  if (!iso) return "—";
  try {
    return formatDateInZone(iso, lang);
  } catch {
    return iso;
  }
};

const formatDateTime = (iso?: string | null, lang: string = "vi"): string => {
  if (!iso) return "—";
  try {
    return formatDateTimeInZone(iso, lang);
  } catch {
    return iso;
  }
};

// One page holds at most six tabs, so stages and the design deliverables sit apart from coordination and records.
const TAB_GROUPS = {
  design: ["overview", "schedule", "concept", "basic", "shop", "ifc"],
  coordination: ["team", "reviews", "docs"],
} as const;
type TabGroup = keyof typeof TAB_GROUPS;
const groupOfTab = (tab: string | null): TabGroup | null =>
  (Object.keys(TAB_GROUPS) as TabGroup[]).find((g) =>
    (TAB_GROUPS[g] as readonly string[]).includes(tab ?? ""),
  ) ?? null;
const groupPath = (id: string | undefined, group: TabGroup) =>
  `/admin/design-projects/${id ?? ""}${group === "coordination" ? "/coordination" : ""}`;

// Older links name a tab that now lives on the other page; send them there with the same query.
const AdminDesignProjectDetail = ({ group = "design" }: { group?: TabGroup }) => {
  const { id } = useParams<{ id: string }>();
  const [searchParams] = useSearchParams();
  const tabGroup = groupOfTab(searchParams.get("tab"));
  if (tabGroup && tabGroup !== group)
    return (
      <Navigate
        replace
        to={{ pathname: groupPath(id, tabGroup), search: searchParams.toString() }}
      />
    );
  return <DesignProjectDetailView group={group} />;
};

const DesignProjectDetailView = ({ group }: { group: TabGroup }) => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const navigate = useNavigate();
  const { id: idParam } = useParams<{ id: string }>();
  const [searchParams, setSearchParams] = useSearchParams();
  const otherGroup: TabGroup = group === "design" ? "coordination" : "design";
  const selectTab = (tab: string) => {
    if (groupOfTab(tab) === otherGroup) {
      const next = new URLSearchParams(searchParams);
      next.set("tab", tab);
      navigate({ pathname: groupPath(idParam, otherGroup), search: next.toString() });
      return;
    }
    setSearchParams((current) => {
      const next = new URLSearchParams(current);
      next.set("tab", tab);
      return next;
    });
  };
  const requestedTab = searchParams.get("tab");
  const groupTabs: readonly string[] = TAB_GROUPS[group];
  const initialTab = groupTabs.includes(requestedTab ?? "") ? requestedTab! : groupTabs[0];
  const numericId = Number(idParam);
  const isValidId = Number.isFinite(numericId) && numericId > 0;

  const [project, setProject] = useState<DesignProjectResponse | null>(null);
  const [loading, setLoading] = useState(isValidId);
  const [error, setError] = useState<string | null>(null);
  const [recipientOnly, setRecipientOnly] = useState(false);

  const fetchProject = useCallback(async () => {
    if (!isValidId) return;
    // Only show the full-page spinner on the first load. Later refetches
    // (e.g. after finalizing a concept option) must keep the current
    // content on screen so the Tabs component doesn't remount and reset
    // the selected tab back to Overview.
    setError(null);
    setRecipientOnly(false);
    try {
      const { data } = await adminApi.getDesignProject(numericId);
      setProject(data);
    } catch (err) {
      const status = (err as { response?: { status?: number } })?.response?.status;
      if ((status === 403 || status === 404) && requestedTab === "reviews") {
        setProject(null);
        setRecipientOnly(true);
      } else if (status === 404) {
        setProject(null);
      } else {
        setError(uiError(err));
      }
    } finally {
      setLoading(false);
    }
  }, [isValidId, numericId, requestedTab, uiError]);

  useEffect(() => {
    void fetchProject();
  }, [fetchProject]);

  const infoRows = useMemo(() => {
    if (!project) return [] as { label: string; value: string; href?: string }[];
    // The heading already names the customer.
    return [
      {
        label: t("designProjects.field.contract"),
        value: project.contractNumber ?? "—",
        href:
          project.contractId && has(ADMIN_PERMS.contracts)
            ? `/admin/contracts/${project.contractId}`
            : undefined,
      },
      {
        label: t("designProjects.field.pm"),
        value: project.designManagerName ?? project.projectManagerName ?? "—",
      },
      { label: t("designProjects.field.designLead"), value: project.designLeadName ?? "—" },
      { label: t("designProjects.field.startDate"), value: formatDate(project.startDate, lang) },
      { label: t("designProjects.field.deadline"), value: formatDate(project.deadline, lang) },
      {
        label: t("designProjects.field.createdAt"),
        value: formatDateTime(project.createdAt, lang),
      },
      {
        label: t("designProjects.field.updatedAt"),
        value: formatDateTime(project.updatedAt, lang),
      },
    ];
  }, [project, t, lang, has]);

  if (!isValidId) {
    return (
      <AdminLayout>
        <div className="p-4">
          <PageError message={t("common.notFound")} />
        </div>
      </AdminLayout>
    );
  }

  if (loading) {
    return (
      <AdminLayout>
        <div className="p-4">
          <PageLoading />
        </div>
      </AdminLayout>
    );
  }

  if (recipientOnly) {
    return (
      <AdminLayout>
        <div className="p-4">
          <DesignReviewsTab recipientProjectId={numericId} />
        </div>
      </AdminLayout>
    );
  }

  if (error) {
    return (
      <AdminLayout>
        <div className="p-4">
          <PageError message={error} onRetry={() => void fetchProject()} />
        </div>
      </AdminLayout>
    );
  }

  if (!project) {
    return (
      <AdminLayout>
        <div className="p-4">
          <PageError message={t("common.notFound")} />
        </div>
      </AdminLayout>
    );
  }

  const stageIndex = STAGE_ORDER.indexOf(project.currentStage);

  return (
    <AdminLayout>
      <div className="min-w-0 space-y-4">
        {/* Unified Design Project Record Header & Stage Stepper */}
        <section className="overflow-hidden rounded-xl border border-border/80 border-t-[3px] border-t-indigo/50 bg-card erp-surface [overflow-wrap:anywhere]">
          <div className="p-5">
            <Link
              to="/admin/design-projects"
              className="mb-2 inline-flex min-h-9 items-center gap-1.5 text-sm text-muted-foreground transition-colors hover:text-foreground pointer-coarse:min-h-11"
            >
              <ArrowLeft className="h-4 w-4" />
              {t("designProjects.detail.back")}
            </Link>

            <PageHeader
              title={project.name}
              description={t(`designProjects.detail.help.${group}`)}
              actions={
                <Button
                  asChild
                  variant="outline"
                  className="h-auto min-h-9 whitespace-normal bg-card py-2 text-left pointer-coarse:min-h-11"
                >
                  <Link to={groupPath(idParam, otherGroup)}>
                    {group === "design" ? null : (
                      <ArrowLeft className="mr-2 h-4 w-4 shrink-0" aria-hidden="true" />
                    )}
                    {t(`designProjects.detail.switch.${otherGroup}`)}
                    {group === "design" ? (
                      <ArrowRight className="ml-2 h-4 w-4 shrink-0" aria-hidden="true" />
                    ) : null}
                  </Link>
                </Button>
              }
            />

            <div className="mt-3 flex flex-wrap items-center gap-2 text-sm text-muted-foreground">
              <span className="rounded-md border border-indigo/30 bg-indigo/10 px-2 py-0.5 font-mono text-xs font-semibold text-[color:hsl(var(--indigo-strong))]">
                {project.projectCode}
              </span>
              {project.customerName && (
                <>
                  <span aria-hidden>·</span>
                  {has(ADMIN_PERMS.customers) ? (
                    <Link
                      className="font-medium text-primary underline underline-offset-4"
                      to={`/admin/customers?open=${project.customerId}`}
                    >
                      {project.customerName}
                    </Link>
                  ) : (
                    <span className="font-medium text-foreground/85">{project.customerName}</span>
                  )}
                  <ArchivedBadge archived={project.customerArchived} />
                </>
              )}
              {project.designLeadName && (
                <>
                  <span aria-hidden>·</span>
                  <PersonChip name={project.designLeadName} size="xs" />
                </>
              )}
              <div className="flex flex-wrap items-center gap-1.5 sm:ml-auto">
                <Badge
                  variant="outline"
                  className={cn("whitespace-nowrap", STAGE_BADGE[project.currentStage])}
                >
                  {t(`designProjects.stage.${project.currentStage}`)}
                </Badge>
                <Badge
                  variant="outline"
                  className={cn("whitespace-nowrap", STATUS_BADGE[project.status])}
                >
                  {t(`designProjects.status.${project.status}`)}
                </Badge>
              </div>
            </div>
          </div>

          {/* 3-stage connected architectural progress stepper */}
          <div className="border-t border-border bg-muted/15 px-5 py-3.5">
            <p className="mb-2.5 text-xs font-medium text-muted-foreground">
              {t("designProjects.detail.progress")}
            </p>
            <ol className="flex flex-col gap-2 sm:flex-row sm:flex-wrap sm:gap-x-8">
              {STAGE_ORDER.slice(0, 3).map((s, i) => {
                const done = i < stageIndex;
                const current = i === stageIndex;
                return (
                  <li
                    key={s}
                    aria-current={current ? "step" : undefined}
                    className={cn(
                      "flex items-center gap-2.5 text-sm",
                      current ? "font-semibold text-foreground" : "text-muted-foreground",
                    )}
                  >
                    <span
                      className={cn(
                        "flex size-5 shrink-0 items-center justify-center rounded-full font-mono text-xs",
                        current
                          ? "bg-primary text-primary-foreground"
                          : done
                            ? "text-success-strong"
                            : "border border-border",
                      )}
                      aria-hidden="true"
                    >
                      {done ? <Check className="size-4" /> : i + 1}
                    </span>
                    <span className="min-w-0 [overflow-wrap:anywhere]">
                      {t(`designProjects.stage.${s}`)}
                    </span>
                    {done ? (
                      <span className="sr-only">{t("designProjects.detail.stageDone")}</span>
                    ) : null}
                  </li>
                );
              })}
            </ol>
          </div>
        </section>

        {project.deadlineDaysPastContract ? (
          <InlineWarning
            message={t("designProjects.deadlinePastContract", {
              days: project.deadlineDaysPastContract,
            })}
          />
        ) : null}

        {project.status === "Cancelled" ? (
          <div
            role="status"
            data-testid="design-project-closed"
            className="rounded-lg border border-warning/40 bg-warning-soft p-3 text-sm text-warning-strong"
          >
            <p className="font-medium">
              {t("designProjects.close.banner")}
              {project.closedAt ? ` (${formatDate(project.closedAt, lang)})` : ""}
            </p>
            {project.closedReason ? (
              <p className="mt-1 whitespace-pre-wrap break-words">
                {t("designProjects.close.reason")}: {project.closedReason}
              </p>
            ) : null}
          </div>
        ) : null}

        <Tabs value={initialTab} onValueChange={selectTab}>
          <ScrollableTabsList
            previousLabel={t("common.prev")}
            nextLabel={t("common.next")}
            centerActiveTab
            className="whitespace-nowrap"
          >
            {groupTabs.includes("overview") && (
              <TabsTrigger value="overview">{t("designProjects.detail.tab.overview")}</TabsTrigger>
            )}
            {groupTabs.includes("schedule") && (
              <TabsTrigger value="schedule">{t("designProjects.detail.tab.schedule")}</TabsTrigger>
            )}
            {groupTabs.includes("concept") && (
              <TabsTrigger value="concept">{t("designProjects.detail.tab.concept")}</TabsTrigger>
            )}
            {groupTabs.includes("basic") && (
              <TabsTrigger value="basic">{t("designProjects.detail.tab.basic")}</TabsTrigger>
            )}
            {groupTabs.includes("shop") && (
              <TabsTrigger value="shop">{t("designProjects.detail.tab.shop")}</TabsTrigger>
            )}
            {groupTabs.includes("ifc") && (
              <TabsTrigger value="ifc">{t("designProjects.detail.tab.ifc")}</TabsTrigger>
            )}
            {groupTabs.includes("team") && (
              <TabsTrigger value="team">{t("designProjects.detail.tab.team")}</TabsTrigger>
            )}
            {groupTabs.includes("reviews") && (
              <TabsTrigger value="reviews">{t("designProjects.detail.tab.reviews")}</TabsTrigger>
            )}
            {groupTabs.includes("docs") && (
              <TabsTrigger value="docs">{t("designProjects.detail.tab.docs")}</TabsTrigger>
            )}
          </ScrollableTabsList>

          {group === "design" && (
            <TabsContent value="overview" className="space-y-4">
              <div className="erp-surface divide-y divide-border/80 rounded-xl border border-border bg-card">
                {project.status !== "Cancelled" ? (
                  <DesignNextStepPanel project={project} onOpenTab={selectTab} />
                ) : null}
                <div className="p-5">
                  <dl className="grid gap-x-6 gap-y-4 sm:grid-cols-2 lg:grid-cols-3">
                    {infoRows.map((r) => (
                      <div key={r.label} className="min-w-0">
                        <dt className="text-xs text-muted-foreground">{r.label}</dt>
                        <dd className="mt-1 break-words text-sm font-medium text-foreground">
                          {r.href ? (
                            <Link className="text-primary underline underline-offset-4" to={r.href}>
                              {r.value}
                            </Link>
                          ) : (
                            r.value
                          )}
                        </dd>
                      </div>
                    ))}
                  </dl>
                  {project.note ? (
                    <div className="mt-4">
                      <p className="text-xs text-muted-foreground">
                        {t("designProjects.field.note")}
                      </p>
                      <p className="mt-1 whitespace-pre-wrap text-sm text-foreground">
                        {project.note}
                      </p>
                    </div>
                  ) : null}
                </div>
              </div>
            </TabsContent>
          )}

          {(["concept", "basic", "shop", "ifc", "team", "schedule", "reviews", "docs"] as const)
            .filter((tab) => groupTabs.includes(tab))
            .map((tab) => (
              <TabsContent key={tab} value={tab}>
                {tab === "concept" ? (
                  <ConceptOptionsTab
                    project={project}
                    onProjectMayHaveChanged={fetchProject}
                    onOpenReviews={() => selectTab("reviews")}
                  />
                ) : tab === "basic" ? (
                  <BasicDesignTab
                    project={project}
                    onProjectMayHaveChanged={fetchProject}
                    onOpenReviews={() => selectTab("reviews")}
                  />
                ) : tab === "shop" ? (
                  <>
                    <div className="mb-2 flex justify-end">
                      <CompleteDesignStageDialog
                        project={project}
                        stage="ShopDrawing"
                        onChanged={fetchProject}
                        onOpenReviews={() => selectTab("reviews")}
                      />
                    </div>
                    <ShopDrawingTab project={project} onProjectMayHaveChanged={fetchProject} />
                  </>
                ) : tab === "ifc" ? (
                  <IfcReleasesTab project={project} />
                ) : tab === "team" ? (
                  <OperationalProjectTeamPanel
                    operationalProjectId={project.operationalProjectId}
                    designProjectId={project.id}
                    designManagerUserId={project.projectManagerUserId}
                    designLeadUserId={project.designLeadUserId}
                    designProjectContext
                    onProjectMayHaveChanged={fetchProject}
                  />
                ) : tab === "schedule" ? (
                  <DesignScheduleTab project={project} />
                ) : tab === "reviews" ? (
                  <DesignReviewsTab project={project} onProjectMayHaveChanged={fetchProject} />
                ) : (
                  <DesignProjectDocumentsTab project={project} />
                )}
              </TabsContent>
            ))}
        </Tabs>
      </div>
    </AdminLayout>
  );
};

export default AdminDesignProjectDetail;
