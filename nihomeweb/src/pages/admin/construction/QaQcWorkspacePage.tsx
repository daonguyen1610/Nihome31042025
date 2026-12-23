import { ListPagination } from "@/components/admin/ListPagination";
import {
  constructionProjectPageSize,
  useConstructionProjectPage,
} from "./useConstructionProjectPage";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { FormEvent, useEffect, useState } from "react";
import { Eye, FileCheck2, Pencil, Plus, Send } from "lucide-react";
import { ConstructionReviewActions } from "./ConstructionReviewActions";
import { ConstructionDeletionControl } from "./ConstructionDeletionControl";
import { type ScopeProps, useConstructionActions } from "./constructionScope";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { ConstructionStatusBadge } from "./constructionUi";
import { QA_QC_STATUS_TONE } from "./constructionStatus";
import { QaQcOwnerActions, QaQcReviewHistory } from "./QaQcAcceptanceParts";
import { QaQcDossierDetailDialog } from "./QaQcDossierDetailDialog";
import { ProjectWbsField } from "./ProjectWbsField";
import { usePublishedProjectWbs } from "./usePublishedProjectWbs";
import { Button } from "@/components/ui/button";
import BlockedNote from "@/components/admin/BlockedNote";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type IfcReleaseResponse,
  type ProjectDocumentResponse,
  type QaQcDossierResponse,
  type QaQcEvidenceType,
  type QaQcOwnerResultRequest,
  type QaQcTemplateResponse,
} from "@/services/adminApi";
import {
  buildQaQcChecklistResults,
  parseQaQcChecklistResults,
  parseQaQcTemplateSchema,
  serializeQaQcChecklistResults,
  type QaQcChecklistResult,
  type QaQcChecklistResultValue,
  type QaQcTemplateItem,
} from "./qaQcChecklist";
import { groupQaQcTemplates } from "./qaQcTemplateGroups";
import { formatDate, formatNumber } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

const evidenceTypes: QaQcEvidenceType[] = [
  "General",
  "AcceptanceRecord",
  "Sample",
  "LaboratoryResult",
  "MaterialCertificate",
  "SiteDiary",
];

const checklistResultValues: QaQcChecklistResultValue[] = [
  "Pending",
  "Pass",
  "Fail",
  "NotApplicable",
];

export function QaQcDossiersPanel({
  projectId,
  scope = "execute",
  templatesVersion = 0,
}: ScopeProps & { templatesVersion?: number }) {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManageTemplates = has(ADMIN_PERMS.constructionQaQcTemplateManage);
  const canSiteCheck = has(ADMIN_PERMS.constructionQaQcSiteCheck);
  const { canManage, canApprove, canEditRow, canDeleteRow } = useConstructionActions(scope, {
    manage: ADMIN_PERMS.constructionQaQcCreate,
    supervisor: ADMIN_PERMS.constructionQaQcReview,
    approve: ADMIN_PERMS.constructionQaQcReview,
  });
  const [templates, setTemplates] = useState<QaQcTemplateResponse[]>([]);
  const [documents, setDocuments] = useState<ProjectDocumentResponse[]>([]);
  const [ifcReleases, setIfcReleases] = useState<
    Array<{ release: IfcReleaseResponse; designProjectCode: string }>
  >([]);
  const [ifcLoading, setIfcLoading] = useState(false);
  const [rows, setRows] = useState<QaQcDossierResponse[]>([]);
  const { page, setPage, total, readTotal, recordId } = useConstructionProjectPage("dossierId");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);
  const [open, setOpen] = useState(false);
  const [editing, setEditing] = useState<QaQcDossierResponse | null>(null);
  const [detailRow, setDetailRow] = useState<QaQcDossierResponse | null>(null);
  const [saving, setSaving] = useState(false);
  const [evidence, setEvidence] = useState<
    Array<{ projectDocumentId: string; evidenceType: QaQcEvidenceType }>
  >([]);
  const [checklistItems, setChecklistItems] = useState<QaQcTemplateItem[]>([]);
  const [checklistResults, setChecklistResults] = useState<QaQcChecklistResult[]>([]);
  const [advancedResultsJson, setAdvancedResultsJson] = useState("[]");
  const {
    items: wbsItems,
    loading: wbsLoading,
    failed: wbsFailed,
    retry: retryWbs,
  } = usePublishedProjectWbs(projectId);
  const [form, setForm] = useState({
    templateId: "",
    projectScheduleNodeId: "",
    wbsCode: "",
    title: "",
    ifcReleaseId: "",
  });

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError(null);
    void Promise.all([
      adminApi.listQaQcTemplates(projectId),
      adminApi.listQaQcDossiers(projectId, { page, recordId }),
      adminApi.listProjectDocuments(projectId),
    ])
      .then(([templateResponse, dossierResponse, documentResponse]) => {
        if (!active) return;
        setTemplates(templateResponse.data);
        readTotal(dossierResponse.headers["x-total-count"]);
        setRows(dossierResponse.data);
        setDocuments(documentResponse.data);
      })
      .catch((cause) => active && setError(uiError(cause, t("construction.qaQc.loadError"))))
      .finally(() => active && setLoading(false));
    return () => {
      active = false;
    };
  }, [page, recordId, readTotal, projectId, reload, templatesVersion, t, uiError]);

  useEffect(() => {
    let active = true;
    setIfcLoading(true);
    void adminApi
      .getOperationalProject(projectId)
      .then(async ({ data }) => {
        const perProject = await Promise.all(
          data.designProjects.map(async (designProject) => {
            try {
              const { data: list } = await adminApi.listIfcReleases({
                designProjectId: designProject.id,
                status: "Released",
                pageSize: 100,
              });
              return list.items.map((release) => ({
                release,
                designProjectCode: designProject.projectCode,
              }));
            } catch {
              return [];
            }
          }),
        );
        if (active) setIfcReleases(perProject.flat());
      })
      .catch(() => active && setIfcReleases([]))
      .finally(() => active && setIfcLoading(false));
    return () => {
      active = false;
    };
  }, [projectId]);

  const ifcLabel = (releaseId: number) => {
    const match = ifcReleases.find((item) => item.release.id === releaseId);
    return match ? match.release.releaseNumber : `#${releaseId}`;
  };

  const templateName = (template: QaQcTemplateResponse) => {
    if (lang === "vi") return template.nameVi;
    if (lang === "zh") return template.nameZh;
    if (lang === "ja") return template.nameJa;
    return template.name || template.nameVi;
  };

  const emptyForm = () => ({
    templateId: "",
    projectScheduleNodeId: "",
    wbsCode: "",
    title: "",
    ifcReleaseId: "",
  });

  const loadChecklist = (schemaJson: string, resultsJson = "[]") => {
    try {
      const items = parseQaQcTemplateSchema(schemaJson);
      const results = buildQaQcChecklistResults(items, resultsJson);
      setChecklistItems(items);
      setChecklistResults(results);
      setAdvancedResultsJson(serializeQaQcChecklistResults(results));
      return true;
    } catch {
      setChecklistItems([]);
      setChecklistResults([]);
      setAdvancedResultsJson("[]");
      return false;
    }
  };

  const openCreate = () => {
    setEditing(null);
    setForm(emptyForm());
    setChecklistItems([]);
    setChecklistResults([]);
    setAdvancedResultsJson("[]");
    setEvidence([]);
    setOpen(true);
  };

  const openEdit = (row: QaQcDossierResponse) => {
    setEditing(row);
    setForm({
      templateId: String(row.templateId),
      projectScheduleNodeId: row.projectScheduleNodeId ?? "",
      wbsCode: row.wbsCode,
      title: row.title,
      ifcReleaseId: row.ifcReleaseId ? String(row.ifcReleaseId) : "",
    });
    loadChecklist(row.templateSnapshotJson, row.checklistResultsJson);
    setEvidence(
      row.evidence.map((item) => ({
        projectDocumentId: String(item.projectDocumentId),
        evidenceType: item.evidenceType,
      })),
    );
    setOpen(true);
  };

  const save = async (event: FormEvent) => {
    event.preventDefault();
    const selectedWbs = wbsItems.find((item) => item.nodeId === form.projectScheduleNodeId);
    const keepsLegacyWbs =
      Boolean(editing && !editing.projectScheduleNodeId) &&
      form.wbsCode.trim() === editing?.wbsCode.trim();
    if (!selectedWbs && !keepsLegacyWbs) {
      toast({ variant: "destructive", title: t("construction.common.wbsRequired") });
      return;
    }
    if (!form.ifcReleaseId) {
      toast({ variant: "destructive", title: t("construction.qaQc.ifcRequired") });
      return;
    }
    if (checklistItems.length === 0 || checklistResults.length !== checklistItems.length) {
      toast({ variant: "destructive", title: t("construction.qaQc.invalidPublishedTemplate") });
      return;
    }
    const evidenceIds = evidence.map((item) => Number(item.projectDocumentId));
    if (
      evidenceIds.some((id) => !Number.isSafeInteger(id) || id <= 0) ||
      new Set(evidenceIds).size !== evidenceIds.length
    ) {
      toast({ variant: "destructive", title: t("construction.qaQc.invalidEvidence") });
      return;
    }
    const body = {
      templateId: Number(form.templateId),
      projectScheduleNodeId: form.projectScheduleNodeId || null,
      wbsCode: selectedWbs?.wbsCode ?? editing?.wbsCode ?? "",
      title: form.title.trim(),
      ifcReleaseId: form.ifcReleaseId ? Number(form.ifcReleaseId) : null,
      checklistResultsJson: serializeQaQcChecklistResults(checklistResults),
      evidence: evidence.map((item, index) => ({
        projectDocumentId: evidenceIds[index],
        evidenceType: item.evidenceType,
      })),
    };
    setSaving(true);
    try {
      if (editing) {
        await adminApi.updateQaQcDossier(projectId, editing.id, {
          ...body,
          rowVersion: editing.rowVersion,
        });
        toast({ title: t("construction.common.updated") });
      } else {
        await adminApi.createQaQcDossier(projectId, body);
        toast({ title: t("construction.qaQc.created") });
      }
      setOpen(false);
      setEditing(null);
      setForm(emptyForm());
      setChecklistItems([]);
      setChecklistResults([]);
      setAdvancedResultsJson("[]");
      setEvidence([]);
      setReload((value) => value + 1);
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("construction.qaQc.saveError")),
      });
      // A refused save can mean a newer template version was published meanwhile.
      setReload((value) => value + 1);
    } finally {
      setSaving(false);
    }
  };

  const submit = async (row: QaQcDossierResponse) => {
    try {
      await adminApi.submitQaQcDossier(projectId, row.id, row.rowVersion);
      setReload((value) => value + 1);
      toast({ title: t("construction.common.submitted") });
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("construction.common.actionError")),
      });
    }
  };

  const decide = async (row: QaQcDossierResponse, approved: boolean, reason: string) => {
    try {
      await adminApi.decideQaQcDossier(projectId, row.id, approved, reason, row.rowVersion);
      setReload((value) => value + 1);
      toast({ title: t("construction.cm.decisionSaved") });
      return true;
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("construction.common.actionError")),
      });
      return false;
    }
  };

  const act = async (run: () => Promise<unknown>, successKey = "construction.cm.decisionSaved") => {
    try {
      await run();
      setReload((value) => value + 1);
      toast({ title: t(successKey) });
      return true;
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("construction.common.actionError")),
      });
      return false;
    }
  };

  const siteCheck = (row: QaQcDossierResponse, approved: boolean, reason: string) =>
    act(() => adminApi.siteCheckQaQcDossier(projectId, row.id, approved, reason, row.rowVersion));

  const invite = (row: QaQcDossierResponse, invitedDate: string) =>
    act(() => adminApi.inviteQaQcOwner(projectId, row.id, invitedDate, row.rowVersion));

  const ownerResult = (row: QaQcDossierResponse, body: QaQcOwnerResultRequest) =>
    act(() => adminApi.recordQaQcOwnerResult(projectId, row.id, body, row.rowVersion));

  const publishedTemplates = groupQaQcTemplates(templates).flatMap(({ inUse }) => inUse ?? []);
  const pinnedTemplate = templates.find((template) => template.id === editing?.templateId);
  const templateOptions =
    pinnedTemplate && !publishedTemplates.includes(pinnedTemplate)
      ? [...publishedTemplates, pinnedTemplate]
      : publishedTemplates;
  const applyAdvancedResults = () => {
    try {
      const parsed = parseQaQcChecklistResults(advancedResultsJson);
      const templateCodes = new Set(checklistItems.map((item) => item.code.toLocaleUpperCase()));
      if (parsed.some((entry) => !templateCodes.has(entry.code.toLocaleUpperCase()))) {
        throw new Error("unknown-checklist-code");
      }
      const merged = buildQaQcChecklistResults(
        checklistItems,
        serializeQaQcChecklistResults(parsed),
      );
      setChecklistResults(merged);
      setAdvancedResultsJson(serializeQaQcChecklistResults(merged));
      toast({ title: t("construction.qaQc.advancedApplied") });
    } catch {
      toast({ variant: "destructive", title: t("construction.qaQc.invalidChecklistJson") });
    }
  };

  const dossierActions = (row: QaQcDossierResponse) => {
    if (row.status !== "Draft") {
      return (
        <p className="text-sm text-muted-foreground">
          {t("construction.qaQc.detail.onlyDraft", {
            status: t(`construction.qaQc.status.${row.status}`),
          })}
        </p>
      );
    }
    if (!canManage) return null;
    return (
      <>
        <Button
          size="sm"
          variant="outline"
          disabled={!canEditRow(row.createdByUserId)}
          onClick={() => {
            setDetailRow(null);
            openEdit(row);
          }}
        >
          <Pencil className="mr-2 h-3.5 w-3.5" />
          {t("common.edit")}
        </Button>
        {canDeleteRow(row.createdByUserId) ? (
          <ConstructionDeletionControl
            rowVersion={row.rowVersion}
            getImpact={() => adminApi.getQaQcDossierDeletionImpact(projectId, row.id)}
            deleteRecord={(request) => adminApi.deleteQaQcDossier(projectId, row.id, request)}
            onDeleted={() => {
              setDetailRow(null);
              setReload((value) => value + 1);
            }}
          />
        ) : (
          <BlockedNote reason="notCreator" />
        )}
      </>
    );
  };

  return (
    <>
      {!recordId && (
        <ListPagination
          page={page}
          pageSize={constructionProjectPageSize}
          total={total}
          onPageChange={setPage}
          disabled={loading}
        />
      )}
      <section className="space-y-4">
        <div className="flex flex-col gap-2 rounded-xl border border-border/80 bg-card p-3.5 text-sm sm:flex-row sm:items-center sm:justify-between erp-surface">
          <div className="space-y-1">
            <span>
              {t("construction.qaQc.templateSummary", { count: publishedTemplates.length })}
            </span>
            {publishedTemplates.length === 0 && (
              <p className="text-xs text-muted-foreground">
                {t("construction.qaQc.noTemplatesHint")}
              </p>
            )}
          </div>
          {canManage && (
            <Button
              onClick={openCreate}
              disabled={publishedTemplates.length === 0}
              data-testid="qa-qc-new"
            >
              <Plus className="mr-2 h-4 w-4" />
              {t("construction.qaQc.new")}
            </Button>
          )}
        </div>
        {loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} onRetry={() => setReload((value) => value + 1)} />
        ) : rows.length === 0 ? (
          <PageEmpty message={t("construction.qaQc.empty")} />
        ) : (
          <div className="overflow-hidden rounded-xl border border-border/90 bg-card erp-surface">
            <div
              className="hidden border-b border-border/80 bg-workspace/65 px-4 py-2.5 text-xs font-medium text-muted-foreground lg:grid lg:grid-cols-[minmax(0,2.2fr)_minmax(0,0.9fr)_minmax(0,1.2fr)_minmax(0,1fr)_minmax(0,1fr)] lg:gap-3"
              aria-hidden
            >
              <span>{t("construction.qaQc.dossierTitle")}</span>
              <span>{t("construction.common.wbs")}</span>
              <span>{t("construction.qaQc.template")}</span>
              <span>{t("construction.qaQc.ifcRelease")}</span>
              <span className="text-right">{t("common.status")}</span>
            </div>
            <div className="divide-y divide-border/80">
              {rows.map((row) => (
                <article
                  key={row.id}
                  id={`qa-qc-${row.id}`}
                  ref={(element) => {
                    if (element && window.location.hash === `#qa-qc-${row.id}`)
                      element.scrollIntoView({ block: "center" });
                  }}
                  className="space-y-2.5 px-4 py-3 transition-colors hover:bg-workspace/45"
                  data-testid={`qa-qc-row-${row.id}`}
                >
                  <div className="grid gap-2.5 lg:grid-cols-[minmax(0,2.2fr)_minmax(0,0.9fr)_minmax(0,1.2fr)_minmax(0,1fr)_minmax(0,1fr)] lg:items-center lg:gap-3">
                    <div className="min-w-0">
                      <span className="inline-block rounded-md border border-warning/30 bg-warning-soft px-1.5 py-0.5 font-mono text-[11px] font-semibold text-warning-strong">
                        {row.code}
                      </span>
                      <button
                        type="button"
                        onClick={() => setDetailRow(row)}
                        className="mt-1 block max-w-full break-words rounded text-left text-[13px] font-semibold text-foreground underline-offset-2 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                      >
                        {row.title}
                      </button>
                    </div>
                    <div className="min-w-0 text-xs">
                      <span className="text-muted-foreground lg:hidden">
                        {t("construction.common.wbs")}:{" "}
                      </span>
                      <span className="rounded bg-muted px-1.5 py-0.5 font-mono text-[11px] font-medium text-foreground">
                        {row.wbsCode}
                      </span>
                    </div>
                    <div className="min-w-0 text-xs text-muted-foreground">
                      <span className="lg:hidden">{t("construction.qaQc.template")}: </span>
                      <span className="font-mono text-foreground/85">
                        {templates.find((template) => template.id === row.templateId)?.code ??
                          `#${row.templateId}`}{" "}
                        · v{row.templateVersion}
                      </span>
                    </div>
                    <div className="min-w-0 text-xs text-muted-foreground">
                      <span className="lg:hidden">{t("construction.qaQc.ifcRelease")}: </span>
                      <span className="font-mono text-foreground/85">
                        {row.ifcReleaseId ? ifcLabel(row.ifcReleaseId) : "—"}
                      </span>
                    </div>
                    <div className="flex flex-wrap gap-1 lg:justify-end">
                      <ConstructionStatusBadge tone={QA_QC_STATUS_TONE[row.status]}>
                        {t(`construction.qaQc.status.${row.status}`)}
                      </ConstructionStatusBadge>
                    </div>
                  </div>
                  <div className="flex flex-wrap items-center gap-2">
                    <Button size="sm" variant="outline" onClick={() => setDetailRow(row)}>
                      <Eye className="mr-2 h-3.5 w-3.5" />
                      {t("construction.qaQc.viewDetail")}
                    </Button>
                    {row.status === "Draft" && canManage && (
                      <>
                        <Button
                          size="sm"
                          disabled={!canEditRow(row.createdByUserId)}
                          onClick={() => void submit(row)}
                          data-testid={`qa-qc-submit-${row.id}`}
                        >
                          <Send className="mr-2 h-3.5 w-3.5" />
                          {t("construction.qaQc.submitForCheck")}
                        </Button>
                        {!canEditRow(row.createdByUserId) && <BlockedNote reason="notCreator" />}
                      </>
                    )}
                    <ConstructionReviewActions
                      allowed={canSiteCheck && scope === "execute"}
                      status={row.status}
                      pendingStatus="PendingSiteCheck"
                      step="site"
                      createdByUserId={row.createdByUserId}
                      lastEditedByUserId={row.lastEditedByUserId}
                      onDecide={(approved, reason) => siteCheck(row, approved, reason)}
                    />
                    <ConstructionReviewActions
                      allowed={canApprove}
                      status={row.status}
                      pendingStatus="PendingCm"
                      step="cm"
                      createdByUserId={row.createdByUserId}
                      lastEditedByUserId={row.lastEditedByUserId}
                      onDecide={(approved, reason) => decide(row, approved, reason)}
                    />
                    <QaQcOwnerActions
                      row={row}
                      canAct={canSiteCheck && scope === "execute"}
                      documents={documents}
                      onInvite={(invitedDate) => invite(row, invitedDate)}
                      onResult={(body) => ownerResult(row, body)}
                    />
                  </div>
                  <QaQcReviewHistory row={row} documents={documents} />
                </article>
              ))}
            </div>
          </div>
        )}
      </section>
      <QaQcDossierDetailDialog
        projectId={projectId}
        row={detailRow}
        templateCode={
          templates.find((template) => template.id === detailRow?.templateId)?.code ??
          `#${detailRow?.templateId}`
        }
        ifcLabel={detailRow?.ifcReleaseId ? ifcLabel(detailRow.ifcReleaseId) : "—"}
        documents={documents}
        canManageFiles={has(ADMIN_PERMS.operationalProjectsManage)}
        onFilesChanged={() => setReload((value) => value + 1)}
        onClose={() => setDetailRow(null)}
        actions={detailRow && dossierActions(detailRow)}
      />
      <Dialog open={open} onOpenChange={(nextOpen) => !saving && setOpen(nextOpen)}>
        <DialogContent
          className="max-h-[calc(100dvh-2rem)] overflow-hidden p-0 sm:max-w-2xl"
          onEscapeKeyDown={(event) => saving && event.preventDefault()}
          onInteractOutside={(event) => saving && event.preventDefault()}
        >
          <form
            onSubmit={save}
            className="flex max-h-[calc(100dvh-2rem)] min-h-0 flex-col"
            aria-busy={saving}
          >
            <div className="min-h-0 space-y-4 overflow-y-auto px-4 pb-6 pt-5 sm:px-6 sm:pt-6">
              <DialogHeader className="pr-8">
                <DialogTitle className="flex items-center gap-2">
                  <FileCheck2 className="h-5 w-5" />
                  {t(editing ? "construction.qaQc.editDossier" : "construction.qaQc.new")}
                </DialogTitle>
                <DialogDescription>{t("construction.qaQc.formIntro")}</DialogDescription>
              </DialogHeader>
              {!ifcLoading && ifcReleases.length === 0 && (
                <p role="status" className="rounded-lg chip-warning p-3 text-sm">
                  {t("construction.qaQc.noIfcRelease")}
                </p>
              )}
              <div className="grid gap-4 sm:grid-cols-2">
                <div className="space-y-1.5 sm:col-span-2">
                  <Label htmlFor="qa-title">
                    {t("construction.qaQc.dossierTitle")}
                    <span className="ml-0.5 text-destructive" aria-hidden="true">
                      *
                    </span>
                  </Label>
                  <Input
                    id="qa-title"
                    required
                    maxLength={300}
                    placeholder={t("construction.qaQc.titleExample")}
                    aria-describedby="qa-title-hint"
                    value={form.title}
                    onChange={(e) => setForm({ ...form, title: e.target.value })}
                  />
                  <p id="qa-title-hint" className="text-xs text-muted-foreground">
                    {t("construction.qaQc.titleHint")}
                  </p>
                </div>
                <FieldScope className="space-y-1.5 sm:col-span-2">
                  <Label>
                    {t("construction.qaQc.templateLabel")}
                    <span className="ml-0.5 text-destructive" aria-hidden="true">
                      *
                    </span>
                  </Label>
                  <Select
                    required
                    value={
                      // A version replaced while the form is open is no longer offered.
                      templateOptions.some((item) => String(item.id) === form.templateId)
                        ? form.templateId
                        : ""
                    }
                    onValueChange={(value) => {
                      setForm({ ...form, templateId: value });
                      const template = templateOptions.find((item) => item.id === Number(value));
                      if (template && !loadChecklist(template.schemaJson)) {
                        toast({
                          variant: "destructive",
                          title: t("construction.qaQc.invalidPublishedTemplate"),
                        });
                      }
                    }}
                  >
                    <SelectTrigger data-testid="qa-qc-template">
                      <SelectValue placeholder={t("construction.qaQc.selectTemplatePlaceholder")} />
                    </SelectTrigger>
                    <SelectContent>
                      {templateOptions.map((template) => (
                        <SelectItem key={template.id} value={String(template.id)}>
                          {templateName(template)} · v{template.version}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                  <p className="text-xs text-muted-foreground">
                    {t("construction.qaQc.selectTemplateHint")}
                  </p>
                </FieldScope>
                <ProjectWbsField
                  projectId={projectId}
                  items={wbsItems}
                  value={form.projectScheduleNodeId}
                  onChange={(value) => {
                    const selected = wbsItems.find((item) => item.nodeId === value);
                    setForm({
                      ...form,
                      projectScheduleNodeId: value,
                      wbsCode: selected?.wbsCode ?? form.wbsCode,
                    });
                  }}
                  loading={wbsLoading}
                  failed={wbsFailed}
                  onRetry={retryWbs}
                  legacyWbsCode={editing?.projectScheduleNodeId ? null : editing?.wbsCode}
                  disabled={saving}
                />
                <div className="space-y-1.5">
                  <Label htmlFor="qa-ifc">
                    {t("construction.qaQc.ifcReleaseLabel")}
                    <span className="ml-0.5 text-destructive" aria-hidden="true">
                      *
                    </span>
                  </Label>
                  <SearchableSelect
                    id="qa-ifc"
                    required
                    data-testid="qa-qc-ifc-release"
                    ariaLabel={t("construction.qaQc.ifcRelease")}
                    value={form.ifcReleaseId}
                    onChange={(value) => setForm({ ...form, ifcReleaseId: value })}
                    placeholder={t("construction.qaQc.selectIfcRelease")}
                    searchPlaceholder={t("construction.qaQc.ifcRelease")}
                    emptyText={t("common.noResults")}
                    loading={ifcLoading}
                    disabled={ifcLoading || ifcReleases.length === 0}
                    options={ifcReleases.map(({ release, designProjectCode }) => ({
                      value: String(release.id),
                      label: `${release.releaseNumber} · ${release.title}`,
                      hint: `${designProjectCode}${
                        release.releaseDate ? ` · ${formatDate(release.releaseDate, lang)}` : ""
                      }`,
                    }))}
                  />
                  {ifcReleases.length > 0 && (
                    <p className="text-xs text-muted-foreground">
                      {t("construction.qaQc.ifcHint")}
                    </p>
                  )}
                </div>
                <fieldset className="space-y-3 rounded-lg border p-4 sm:col-span-2">
                  <legend className="px-1 text-sm font-semibold">
                    {t("construction.qaQc.inspectionResults")}
                  </legend>
                  <p className="text-sm text-muted-foreground">
                    {t("construction.qaQc.inspectionResultsHint")}
                  </p>
                  {!form.templateId ? (
                    <p className="rounded-lg bg-muted/50 p-3 text-sm text-muted-foreground">
                      {t("construction.qaQc.chooseTemplateForChecklist")}
                    </p>
                  ) : checklistItems.length === 0 ? (
                    <p className="rounded-lg chip-warning p-3 text-sm" role="alert">
                      {t("construction.qaQc.invalidPublishedTemplate")}
                    </p>
                  ) : (
                    <div className="space-y-3">
                      {checklistItems.map((item, index) => (
                        <div key={item.code} className="rounded-lg border bg-card p-3">
                          <div className="mb-3">
                            <p className="font-medium">
                              {groupNumber(index + 1)}. {item.title}
                            </p>
                            {item.acceptanceCriteria && (
                              <p className="mt-1 text-sm text-muted-foreground">
                                {t("construction.qaQc.acceptanceCriteria")}:{" "}
                                {item.acceptanceCriteria}
                              </p>
                            )}
                          </div>
                          <div className="grid gap-3 sm:grid-cols-[12rem_1fr]">
                            <div className="space-y-1.5">
                              <Label htmlFor={`qa-result-${index}`}>
                                {t("construction.qaQc.result")}
                              </Label>
                              <Select
                                value={checklistResults[index]?.result ?? "Pending"}
                                onValueChange={(result: QaQcChecklistResultValue) => {
                                  const next = checklistResults.map((entry, resultIndex) =>
                                    resultIndex === index ? { ...entry, result } : entry,
                                  );
                                  setChecklistResults(next);
                                  setAdvancedResultsJson(serializeQaQcChecklistResults(next));
                                }}
                              >
                                <SelectTrigger id={`qa-result-${index}`}>
                                  <SelectValue />
                                </SelectTrigger>
                                <SelectContent>
                                  {checklistResultValues.map((result) => (
                                    <SelectItem key={result} value={result}>
                                      {t(`construction.qaQc.resultValue.${result}`)}
                                    </SelectItem>
                                  ))}
                                </SelectContent>
                              </Select>
                            </div>
                            <div className="space-y-1.5">
                              <Label htmlFor={`qa-note-${index}`}>
                                {t("construction.qaQc.resultNote")}
                              </Label>
                              <Input
                                id={`qa-note-${index}`}
                                maxLength={1000}
                                placeholder={t("construction.qaQc.resultNotePlaceholder")}
                                value={checklistResults[index]?.note ?? ""}
                                onChange={(event) => {
                                  const next = checklistResults.map((entry, resultIndex) =>
                                    resultIndex === index
                                      ? { ...entry, note: event.target.value }
                                      : entry,
                                  );
                                  setChecklistResults(next);
                                  setAdvancedResultsJson(serializeQaQcChecklistResults(next));
                                }}
                              />
                            </div>
                          </div>
                        </div>
                      ))}
                    </div>
                  )}
                </fieldset>
                {canManageTemplates && checklistItems.length > 0 && (
                  <details className="rounded-lg border bg-muted/30 px-4 py-3 sm:col-span-2">
                    <summary className="cursor-pointer text-sm font-medium">
                      {t("construction.qaQc.advancedJson")}
                    </summary>
                    <div className="mt-3 space-y-3">
                      <p className="text-xs text-muted-foreground">
                        {t("construction.qaQc.checklistHelpAdvanced")}
                      </p>
                      <Textarea
                        id="qa-checklist"
                        aria-label={t("construction.qaQc.checklistLabel")}
                        className="min-h-28 font-mono text-xs"
                        value={advancedResultsJson}
                        onChange={(event) => setAdvancedResultsJson(event.target.value)}
                      />
                      <Button
                        type="button"
                        size="sm"
                        variant="outline"
                        onClick={applyAdvancedResults}
                      >
                        {t("construction.qaQc.applyJson")}
                      </Button>
                    </div>
                  </details>
                )}
                <div className="space-y-1.5 sm:col-span-2">
                  <span className="text-sm font-medium">{t("construction.qaQc.evidence")}</span>
                  <p className="text-xs text-muted-foreground">
                    {t("construction.qaQc.evidenceHint")}
                  </p>
                  {documents.length === 0 && (
                    <p className="text-xs text-muted-foreground">
                      {t("construction.qaQc.noEvidenceDocuments")}
                    </p>
                  )}
                  {evidence.map((item, index) => (
                    <div key={index} className="grid gap-2 sm:grid-cols-[1fr_1fr_auto]">
                      <SearchableSelect
                        data-testid={`qa-evidence-document-${index}`}
                        ariaLabel={t("construction.qaQc.selectEvidenceDocument")}
                        value={item.projectDocumentId}
                        onChange={(value) =>
                          setEvidence((current) =>
                            current.map((entry, entryIndex) =>
                              entryIndex === index ? { ...entry, projectDocumentId: value } : entry,
                            ),
                          )
                        }
                        placeholder={t("construction.qaQc.selectEvidenceDocument")}
                        options={documents.map((document) => ({
                          value: String(document.id),
                          label: document.originalFileName,
                        }))}
                      />
                      <Select
                        value={item.evidenceType}
                        onValueChange={(value: QaQcEvidenceType) =>
                          setEvidence((current) =>
                            current.map((entry, entryIndex) =>
                              entryIndex === index ? { ...entry, evidenceType: value } : entry,
                            ),
                          )
                        }
                      >
                        <SelectTrigger
                          data-testid={`qa-evidence-type-${index}`}
                          aria-label={t("construction.qaQc.evidenceType")}
                        >
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          {evidenceTypes.map((type) => (
                            <SelectItem key={type} value={type}>
                              {t(`construction.qaQc.evidenceType.${type}`)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                      <Button
                        type="button"
                        variant="outline"
                        onClick={() =>
                          setEvidence((current) => current.filter((_, i) => i !== index))
                        }
                      >
                        {t("construction.qaQc.removeEvidence")}
                      </Button>
                    </div>
                  ))}
                  <Button
                    data-testid="qa-add-evidence"
                    type="button"
                    variant="outline"
                    disabled={documents.length === 0}
                    onClick={() =>
                      setEvidence((current) => [
                        ...current,
                        { projectDocumentId: "", evidenceType: "General" },
                      ])
                    }
                  >
                    <Plus className="mr-2 h-4 w-4" />
                    {t("construction.qaQc.addEvidence")}
                  </Button>
                </div>
              </div>
            </div>
            <DialogFooter className="shrink-0 gap-2 border-t bg-background px-4 py-3 sm:px-6">
              <Button
                type="button"
                variant="outline"
                disabled={saving}
                onClick={() => setOpen(false)}
              >
                {t("common.cancel")}
              </Button>
              <Button
                type="submit"
                disabled={saving || (!ifcLoading && ifcReleases.length === 0)}
                data-testid="qa-qc-save"
              >
                {t(editing ? "common.save" : "construction.qaQc.createSubmit")}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </>
  );
}
