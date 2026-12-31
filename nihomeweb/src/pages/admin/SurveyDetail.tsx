import {
  ArchivedBadge,
  RecordArchiveActions,
  RecordArchiveInfo,
} from "@/components/admin/RecordArchive";
import { CustomerName } from "@/components/admin/SurveyProject";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { surveyArchiveApi } from "@/services/admin/recordArchiveApi";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import {
  AlertTriangle,
  ArrowLeft,
  CheckCircle2,
  Calendar,
  ClipboardList,
  Cloud,
  CloudOff,
  History,
  Image as ImageIcon,
  Info,
  Loader2,
  Route,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { PageEmpty, PageError } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { PersonChip } from "@/components/admin/PersonChip";
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import { Tooltip, TooltipContent, TooltipProvider, TooltipTrigger } from "@/components/ui/tooltip";
import {
  adminApi,
  type SurveyDriveSyncStatus,
  type SurveyResponse,
  type SurveyTimelineEvent,
} from "@/services/adminApi";
import { extractApiError } from "@/lib/apiError";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { Button } from "@/components/ui/button";
import { SurveyStatusBadge } from "@/components/admin/SurveyStatus";
import { surveyProgress, surveyTimeLabel } from "@/lib/surveyStatus";
import SurveyMediaPanel from "./SurveyMediaPanel";
import SurveyConditionsPanel from "./SurveyConditionsPanel";
import {
  formatDate as formatDateInZone,
  formatDateTime as formatDateTimeInZone,
  todayIsoDate,
} from "@/lib/displaySettings";

import { SURVEY_DRIVE_STATUS_STYLES as DRIVE_STATUS_BADGE } from "@/lib/crmStatusStyles";

// ---------------------------- shared ----------------------------

/** Same look as the list's badge — kept local because SurveyDetail is a
 * placeholder page that will be replaced once NIH-101 gets its full media
 * / sync-log slice; extracting to a shared component now would be
 * premature. */
/** Audit actions with a readable label; anything else reads as a generic change. */
const TIMELINE_ACTIONS = new Set([
  "survey.create",
  "survey.update",
  "survey.complete",
  "survey.reopen",
  "survey.media.add",
  "survey.media.remove",
  "survey.media.retry",
  "survey.checklist.update",
  "survey.conditions.import",
  "survey.conditions.replace",
]);

const DriveStatusBadge = ({
  status,
  error,
}: {
  status: SurveyDriveSyncStatus;
  error?: string | null;
}) => {
  const { t } = useI18n();
  const Icon =
    status === "Synced"
      ? Cloud
      : status === "Syncing"
        ? Loader2
        : status === "Failed"
          ? AlertTriangle
          : CloudOff;

  const badge = (
    <Badge variant="outline" className={cn("gap-1 whitespace-nowrap", DRIVE_STATUS_BADGE[status])}>
      {status === "Syncing" && <Icon className="h-3 w-3 animate-spin" />}
      {t(`surveys.driveStatus.${status}`)}
    </Badge>
  );

  if (status === "Failed" && error) {
    return (
      <TooltipProvider>
        <Tooltip>
          <TooltipTrigger asChild>
            <span>{badge}</span>
          </TooltipTrigger>
          <TooltipContent className="max-w-xs break-words text-xs">{t(error)}</TooltipContent>
        </Tooltip>
      </TooltipProvider>
    );
  }
  return badge;
};

// ---------------------------- page ----------------------------

const AdminSurveyDetail = () => {
  const uiError = useUiError();
  const { id } = useParams<{ id: string }>();
  const [searchParams] = useSearchParams();
  const surveyId = Number(id);
  const isValidId = Number.isFinite(surveyId) && surveyId > 0;
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const navigate = useNavigate();

  const [survey, setSurvey] = useState<SurveyResponse | null>(null);
  const canManage = has(ADMIN_PERMS.surveysManage) && !survey?.archivedAt;
  const [loading, setLoading] = useState(isValidId);
  const [error, setError] = useState<string | null>(null);
  const [activeTab, setActiveTab] = useState("info");
  const surveyLoadedRef = useRef(false);

  const { toast } = useToast();
  const [statusBusy, setStatusBusy] = useState(false);
  const [timeline, setTimeline] = useState<SurveyTimelineEvent[] | null>(null);
  const [timelineLoading, setTimelineLoading] = useState(false);

  const formatDate = useCallback(
    (iso?: string | null) => {
      if (!iso) return "—";
      try {
        return formatDateInZone(iso, lang);
      } catch {
        return iso;
      }
    },
    [lang],
  );

  const formatDateTime = useCallback(
    (iso?: string | null) => {
      if (!iso) return "—";
      try {
        return formatDateTimeInZone(iso, lang);
      } catch {
        return iso;
      }
    },
    [lang],
  );

  const fetchSurvey = useCallback(async () => {
    if (!isValidId) return;
    if (!surveyLoadedRef.current) setLoading(true);
    setError(null);
    try {
      const { data } = await adminApi.getSurvey(surveyId);
      setSurvey(data);
      surveyLoadedRef.current = true;
    } catch (err) {
      // 404 falls through to the not-found branch via a null survey; other
      // errors surface through PageError.
      const status = (err as { response?: { status?: number } })?.response?.status;
      if (status !== 404) {
        setError(uiError(err));
      }
    } finally {
      setLoading(false);
    }
  }, [isValidId, surveyId, uiError]);

  const fetchTimeline = useCallback(async () => {
    if (!isValidId) return;
    setTimelineLoading(true);
    try {
      const { data } = await adminApi.getSurveyTimeline(surveyId, 100);
      setTimeline(data);
    } catch {
      // Timeline is a soft dependency — the tab shows an empty-state on
      // failure rather than breaking the whole detail page.
      setTimeline([]);
    } finally {
      setTimelineLoading(false);
    }
  }, [isValidId, surveyId]);

  useEffect(() => {
    void fetchSurvey();
  }, [fetchSurvey]);

  // Audit entries are written shortly after each change, so read the history
  // whenever the tab is opened rather than once with the page.
  useEffect(() => {
    if (activeTab === "timeline") void fetchTimeline();
  }, [activeTab, fetchTimeline]);

  /** Records that the survey took place, or reopens one recorded by mistake. */
  const setCompleted = async (completed: boolean) => {
    if (!survey || !canManage) return;
    setStatusBusy(true);
    try {
      const { data } = completed
        ? await adminApi.completeSurvey(survey.id)
        : await adminApi.reopenSurvey(survey.id);
      setSurvey(data);
      toast({
        title: t(completed ? "surveys.status.completedToast" : "surveys.status.reopenedToast"),
        description: completed ? t("surveys.status.completedNext") : undefined,
      });
    } catch (err) {
      toast({ variant: "destructive", title: t("common.error"), description: uiError(err) });
    } finally {
      setStatusBusy(false);
    }
  };

  const requestedMediaId = useMemo(() => {
    const value = searchParams.get("mediaId");
    if (!value || !/^[1-9]\d*$/.test(value)) return null;
    const parsed = Number(value);
    return Number.isSafeInteger(parsed) ? parsed : null;
  }, [searchParams]);

  const targetMediaId = useMemo(
    () =>
      requestedMediaId != null && survey?.media.some((media) => media.id === requestedMediaId)
        ? requestedMediaId
        : null,
    [requestedMediaId, survey],
  );

  useEffect(() => {
    if (targetMediaId != null) setActiveTab("media");
  }, [targetMediaId]);

  // The page heading already names the place and the lead surveyor.
  const infoGroups: [string, ReactNode][][] = survey
    ? [
        [
          [
            t("surveys.field.constructionType"),
            survey.constructionTypeLabel ?? survey.constructionTypeCode ?? "—",
          ],
          [
            t("surveys.field.surveyDate"),
            [formatDate(survey.surveyDate), surveyTimeLabel(survey.surveyTime)]
              .filter(Boolean)
              .join(" · "),
          ],
          [
            t("surveys.field.status"),
            survey.status === "Completed"
              ? survey.completedByName
                ? t("surveys.status.completedBy", {
                    name: survey.completedByName,
                    at: formatDateTime(survey.completedAt),
                  })
                : t("surveys.status.completedOn", { at: formatDate(survey.completedAt) })
              : t(`surveys.progress.${surveyProgress(survey, todayIsoDate())}`),
          ],
          [
            t("surveys.field.participants"),
            survey.participants.map((participant) => participant.fullName).join(", ") || "—",
          ],
        ],
        [
          // The legacy website project is shown only when set; the project below is the real one.
          ...(survey.linkedProjectName
            ? [[t("surveys.field.linkedProject"), survey.linkedProjectName] as [string, ReactNode]]
            : []),
          [
            t("surveys.field.linkedOpportunity"),
            <>
              {survey.linkedOpportunityName ?? "—"}
              <ArchivedBadge archived={survey.linkedOpportunityArchived} />
            </>,
          ],
          [t("surveys.field.operationalProject"), survey.operationalProjectName ?? "—"],
          [t("surveys.field.customer"), <CustomerName survey={survey} />],
        ],
        [
          [t("surveys.detail.info.createdAt"), formatDateTime(survey.createdAt)],
          [t("surveys.detail.info.updatedAt"), formatDateTime(survey.updatedAt)],
          [t("surveys.detail.info.lastSyncedAt"), formatDateTime(survey.lastSyncedAt)],
        ],
      ]
    : [];

  if (!isValidId) {
    return (
      <AdminLayout>
        <div className="p-4">
          <PageError message={t("common.notFound")} />
        </div>
      </AdminLayout>
    );
  }

  return (
    <AdminLayout>
      <div className="space-y-4">
        <Link
          to="/admin/surveys"
          className="inline-flex items-center gap-1 text-sm text-muted-foreground pointer-coarse:py-1.5 hover:text-foreground"
        >
          <ArrowLeft className="h-4 w-4" />
          {t("surveys.detail.back")}
        </Link>

        {loading ? (
          <div className="flex items-center gap-2 text-sm text-muted-foreground">
            <Loader2 className="h-4 w-4 animate-spin" />
            {t("common.loading")}
          </div>
        ) : error ? (
          <PageError message={error} onRetry={() => void fetchSurvey()} />
        ) : !survey ? (
          <PageError message={t("common.notFound")} />
        ) : (
          <>
            {/* Header */}
            <div className="rounded-xl border border-border/80 border-t-[3px] border-t-info bg-card p-5 erp-surface">
              <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
                <div className="min-w-0 flex-1">
                  <div className="flex flex-wrap items-center gap-2.5">
                    <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-info-soft text-info-strong ring-1 ring-info/30">
                      <ClipboardList className="h-4.5 w-4.5" />
                    </span>
                    <h1 className="text-xl font-semibold tracking-tight sm:text-2xl font-mono text-foreground [overflow-wrap:anywhere]">
                      {survey.code}
                    </h1>
                    <SurveyStatusBadge survey={survey} />
                    <ArchivedBadge record={survey} />
                    <DriveStatusBadge
                      status={survey.driveSyncStatus}
                      error={survey.driveSyncError}
                    />
                  </div>
                  <div className="mt-2 flex flex-wrap items-center gap-x-2.5 gap-y-1.5 text-sm text-muted-foreground">
                    <span className="break-words font-medium text-foreground/90">
                      {survey.location}
                    </span>
                    <span className="font-mono">{formatDate(survey.surveyDate)}</span>
                    <span aria-hidden="true" className="hidden text-border sm:inline">
                      ·
                    </span>
                    <span className="inline-flex flex-wrap items-center gap-1.5">
                      {t("surveys.field.leadSurveyor")}:
                      {survey.surveyorName ? (
                        <PersonChip name={survey.surveyorName} size="xs" />
                      ) : (
                        "—"
                      )}
                    </span>
                  </div>
                  <RecordArchiveInfo record={survey} />
                </div>
                <div className="flex flex-wrap gap-2">
                  {canManage ? (
                    survey.status === "Completed" ? (
                      <Button
                        variant="outline"
                        className="min-h-10"
                        disabled={statusBusy}
                        onClick={() => void setCompleted(false)}
                      >
                        {statusBusy ? <Loader2 className="mr-1.5 h-4 w-4 animate-spin" /> : null}
                        {t("surveys.status.reopen")}
                      </Button>
                    ) : (
                      <Button
                        className="min-h-10"
                        disabled={statusBusy}
                        onClick={() => void setCompleted(true)}
                      >
                        {statusBusy ? (
                          <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
                        ) : (
                          <CheckCircle2 className="mr-1.5 h-4 w-4" />
                        )}
                        {t("surveys.status.complete")}
                      </Button>
                    )
                  ) : null}
                  <RecordArchiveActions
                    record={survey}
                    name={survey.location}
                    api={surveyArchiveApi}
                    {...survey.archiveActions}
                    canArchive={!statusBusy && survey.archiveActions.canArchive}
                    showArchivedInfo={false}
                    onChanged={(change) => {
                      if (change === "purged") navigate("/admin/surveys");
                      else {
                        setLoading(true);
                        void fetchSurvey();
                        if (activeTab === "timeline") void fetchTimeline();
                      }
                    }}
                  />
                </div>
              </div>
              {!survey.archivedAt && surveyProgress(survey, todayIsoDate()) === "overdue" ? (
                <p
                  role="status"
                  className="mt-3 flex items-start gap-2 rounded-md border border-warning/40 bg-warning-soft p-3 text-sm text-warning-strong"
                >
                  <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
                  {t(
                    canManage ? "surveys.status.overdueHint" : "surveys.status.overdueHintReadOnly",
                    {
                      date: formatDate(survey.surveyDate),
                    },
                  )}
                </p>
              ) : null}
            </div>

            {/* Tabs */}
            <Tabs value={activeTab} onValueChange={setActiveTab} className="w-full">
              <ScrollableTabsList previousLabel={t("common.prev")} nextLabel={t("common.next")}>
                <TabsTrigger value="info">
                  <Info className="mr-1 h-4 w-4" />
                  {t("surveys.detail.tab.info")}
                </TabsTrigger>
                <TabsTrigger value="media" data-testid="survey-media-tab">
                  <ImageIcon className="mr-1 h-4 w-4" />
                  {t("surveys.detail.tab.media")}
                </TabsTrigger>
                <TabsTrigger value="conditions" data-testid="survey-conditions-tab">
                  <Route className="mr-1 h-4 w-4" />
                  {t("surveys.detail.tab.conditions")}
                </TabsTrigger>
                <TabsTrigger value="timeline">
                  <History className="mr-1 h-4 w-4" />
                  {t("surveys.detail.tab.timeline")}
                </TabsTrigger>
              </ScrollableTabsList>

              <TabsContent value="info" className="mt-3">
                <div className="erp-surface divide-y divide-border/80 rounded-xl border border-border bg-card">
                  {infoGroups.map((rows) => (
                    <dl
                      key={rows[0][0]}
                      className="grid gap-x-6 gap-y-4 p-5 sm:grid-cols-2 lg:grid-cols-3"
                    >
                      {rows.map(([label, value]) => (
                        <div key={label} className="min-w-0">
                          <dt className="text-xs text-muted-foreground">{label}</dt>
                          <dd className="mt-1 break-words text-sm font-medium text-foreground">
                            {value}
                          </dd>
                        </div>
                      ))}
                    </dl>
                  ))}
                  {survey.note ? (
                    <div className="p-5">
                      <div className="text-sm font-semibold text-foreground">
                        {t("surveys.field.note")}
                      </div>
                      <p className="mt-2 whitespace-pre-wrap break-words text-sm text-foreground">
                        {survey.note}
                      </p>
                    </div>
                  ) : null}
                </div>
              </TabsContent>

              <TabsContent value="media" className="mt-3">
                <SurveyMediaPanel
                  survey={survey}
                  canManage={canManage}
                  onRefresh={fetchSurvey}
                  formatDateTime={formatDateTime}
                  targetMediaId={targetMediaId}
                />
              </TabsContent>

              <TabsContent value="conditions" className="mt-3">
                <SurveyConditionsPanel
                  survey={survey}
                  canManage={canManage}
                  onRefresh={fetchSurvey}
                />
              </TabsContent>

              <TabsContent value="timeline" className="mt-3">
                <div className="rounded-xl border border-border/80 bg-card p-5 erp-surface">
                  {timelineLoading ? (
                    <div className="flex items-center gap-2 text-sm text-muted-foreground">
                      <Loader2 className="h-4 w-4 animate-spin" />
                      {t("common.loading")}
                    </div>
                  ) : !timeline || timeline.length === 0 ? (
                    <PageEmpty message={t("surveys.detail.timelineEmpty")} />
                  ) : (
                    <ol className="space-y-3">
                      {timeline.map((ev) => (
                        <li
                          key={ev.id}
                          className="flex items-start gap-2.5 border-b border-border/60 pb-3 text-sm last:border-b-0 last:pb-0"
                        >
                          <div className="mt-1.5 h-2 w-2 shrink-0 rounded-full bg-info" />
                          <div className="min-w-0 flex-1">
                            <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                              <Calendar className="h-3 w-3" />
                              <span className="font-mono">{formatDateTime(ev.occurredAt)}</span>
                              {ev.userName ? <PersonChip name={ev.userName} size="xs" /> : null}
                            </div>
                            <div className="mt-1 break-words text-sm font-medium text-foreground">
                              {t(
                                TIMELINE_ACTIONS.has(ev.action)
                                  ? `surveys.timeline.${ev.action}`
                                  : "surveys.timeline.other",
                              )}
                            </div>
                          </div>
                        </li>
                      ))}
                    </ol>
                  )}
                </div>
              </TabsContent>
            </Tabs>
          </>
        )}
      </div>
    </AdminLayout>
  );
};

export default AdminSurveyDetail;
