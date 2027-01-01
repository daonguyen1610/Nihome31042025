import { ConceptDossierPanel } from "./ConceptDossierPanel";
import { DesignDecisionFields } from "./CompleteDesignStageDialog";
import type { DesignDecisionDetails } from "@/services/adminApi";
import { usePermissions } from "@/hooks/usePermissions";
import { DESIGN_STAGE_BADGE } from "@/lib/designStatusStyles";
import { cn } from "@/lib/utils";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useApprovalEmailSwitches } from "@/hooks/useApprovalEmailSwitches";
import { useUiError } from "@/hooks/useUiError";
import { useToast } from "@/hooks/use-toast";
import { useConfirm } from "@/components/ui/confirmation";
import { getUiError } from "@/lib/apiError";
import { collectLookupPages } from "@/lib/pagination";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  AlertCircle,
  Check,
  Download,
  FileCheck2,
  Loader2,
  MessageSquare,
  Plus,
  RefreshCw,
  Send,
  UserCheck,
  Users,
  Undo2,
} from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { DocumentRecoveryButtons } from "@/components/admin/SyncedFileActions";
import { useProjectDocumentActions } from "@/hooks/useProjectDocumentActions";
import { Button } from "@/components/ui/button";
import BlockedNote from "@/components/admin/BlockedNote";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { LocalizedDateInput, LocalizedFileInput } from "@/components/ui/localized-inputs";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { newIdempotencyKey } from "@/lib/api";
import { extractApiError, extractDownloadError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import { useProjectDocumentSync } from "@/hooks/useProjectDocumentSync";
import { PeopleChecklist } from "@/components/admin/PeopleChecklist";
import { personRole, type PersonIdentity, reachableWhen } from "@/lib/people";
import {
  adminApi,
  type DesignProjectResponse,
  type DesignReviewResponse,
  type DesignReviewStage,
  type ConceptRevisionResponse,
  type ConceptOptionResponse,
  type ProjectDocumentResponse,
} from "@/services/adminApi";
import { formatDate, formatDateTime, formatNumber } from "@/lib/displaySettings";
import { InfoTip } from "@/components/ui/info-tip";

type Props = (
  | { project: DesignProjectResponse; recipientProjectId?: never }
  | { project?: never; recipientProjectId: number }
) & { focusedReviewId?: number; onProjectMayHaveChanged?: () => void };
const categoryByStage: Record<DesignReviewStage, string> = {
  Concept: "DesignConcept",
  BasicDesign: "DesignBasic",
  ShopDrawing: "DesignShopDrawing",
};
const sourceTypeByStage: Record<DesignReviewStage, string> = {
  Concept: "ConceptOption",
  BasicDesign: "BasicDesignDoc",
  ShopDrawing: "ShopDrawing",
};

/**
 * Where the client's signed acceptance is uploaded: TK-M03 on the concept option, BB-02 on
 * the same dossier record as the submitted basic/detail design files (server checks the same).
 */
const acceptanceSource = (review: DesignReviewResponse) => {
  if (review.stage === "Concept")
    return review.conceptOptionId
      ? {
          category: categoryByStage.Concept,
          entityType: "ConceptOption",
          recordId: review.conceptOptionId,
        }
      : null;
  const source = review.documents.find(
    (item) => item.sourceEntityType === sourceTypeByStage[review.stage],
  );
  return source
    ? {
        category: categoryByStage[review.stage],
        entityType: source.sourceEntityType,
        recordId: source.sourceRecordId,
      }
    : null;
};

const isAcceptanceCandidate = (review: DesignReviewResponse, item: ProjectDocumentResponse) =>
  item.category === categoryByStage[review.stage] &&
  (review.stage === "Concept"
    ? item.sourceEntityType === "ConceptOption" && item.sourceRecordId === review.conceptOptionId
    : review.documents.some(
        (source) =>
          source.sourceEntityType === item.sourceEntityType &&
          source.sourceRecordId === item.sourceRecordId,
      )) &&
  !review.projectDocumentIds.includes(item.id) &&
  ["application/pdf", "image/jpeg", "image/png"].includes(item.contentType);

/** Button labels reused as the confirm label of each irreversible review step. */
const REVIEW_ACTION_LABELS = {
  internal: "designProjects.reviews.submitInternal",
  client: "designProjects.reviews.submitClient",
  approve: "designProjects.reviews.approve",
  changes: "designProjects.reviews.changes",
  reject: "designProjects.reviews.reject",
  return: "designProjects.reviews.returnInternal",
} as const;
const APPROVER_ROW_CLASS =
  "flex flex-wrap items-center gap-2 rounded-md border border-indigo/30 bg-indigo/10 px-2 py-1 text-foreground";

// The dossier lead approves, so they get a row even when they are not among the recipients.
const reviewPeopleRows = (review: DesignReviewResponse, t: (key: string) => string) => {
  const rows = review.recipients.map((item) => ({
    userId: item.userId,
    name: item.name,
    role: personRole(item, t),
    isApprover: item.userId === review.designManagerUserId,
  }));
  if (review.designManagerName && !rows.some((row) => row.isApprover))
    rows.unshift({
      userId: review.designManagerUserId ?? 0,
      name: review.designManagerName,
      role: "",
      isApprover: true,
    });
  return rows;
};

export const DesignReviewsTab = ({
  project,
  recipientProjectId,
  focusedReviewId,
  onProjectMayHaveChanged,
}: Props) => {
  const emailRequired = useApprovalEmailSwitches()("design-review.internal-requested");
  const reachable = useMemo(() => reachableWhen(emailRequired), [emailRequired]);
  const uiError = useUiError();
  const projectId = project?.id ?? recipientProjectId ?? 0;
  const operationalProjectId = project?.operationalProjectId;
  const { t, lang } = useI18n();
  const [decisionDetails, setDecisionDetails] = useState<Record<number, DesignDecisionDetails>>({});
  const [feedbackOptions, setFeedbackOptions] = useState<ConceptOptionResponse[]>([]);
  const [feedbackOptionId, setFeedbackOptionId] = useState<number | null>(null);
  useEffect(() => {
    if (!project) return;
    let active = true;
    void adminApi
      .listConceptOptions({ designProjectId: project.id, pageSize: 100 })
      .then(({ data }) => {
        if (active) setFeedbackOptions(data.items);
      })
      .catch(() => {
        if (active) setFeedbackOptions([]);
      });
    return () => {
      active = false;
    };
  }, [project?.id]);
  const { toast } = useToast();
  const confirm = useConfirm();
  const { has } = usePermissions();
  // A closed dossier is read-only for everyone.
  const closed = project?.status === "Cancelled";
  const isDesignTeam =
    !closed &&
    Boolean(project) &&
    // Same rule as the backend: whoever holds the manage-all permission, or a member the dossier grants the
    // Update right (the Chủ nhiệm and Chủ trì always have it). Viewing every project does not make someone the team.
    (has(ADMIN_PERMS.designProjectsManageAll) || Boolean(project?.effectivePermissions?.canUpdate));
  // Creating needs a team right on the whole dossier; a discipline member cannot.
  const canSubmitReviews =
    isDesignTeam &&
    (has(ADMIN_PERMS.designProjectsManageAll) || project?.canSubmitReviews !== false);
  const [reviews, setReviews] = useState<DesignReviewResponse[]>([]);
  const [recipientCandidates, setRecipientCandidates] = useState<
    Array<
      PersonIdentity & {
        userId: number;
        name: string;
        email?: string | null;
        departmentId?: number | null;
        departmentLabelKey?: string | null;
      }
    >
  >([]);
  const [documents, setDocuments] = useState<ProjectDocumentResponse[]>([]);
  const [conceptOptions, setConceptOptions] = useState<ConceptOptionResponse[]>([]);
  const [conceptRevisions, setConceptRevisions] = useState<ConceptRevisionResponse[]>([]);
  const [conceptRevisionId, setConceptRevisionId] = useState("");
  const [acceptanceDocumentIds, setAcceptanceDocumentIds] = useState<Record<number, string>>({});
  const [acceptanceFiles, setAcceptanceFiles] = useState<Record<number, File | null>>({});
  const [signedBy, setSignedBy] = useState<Record<number, string>>({});
  const [signedAt, setSignedAt] = useState<Record<number, string>>({});
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [managerToolsReady, setManagerToolsReady] = useState(false);
  const [busy, setBusy] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [open, setOpen] = useState(false);
  const [stage, setStage] = useState<DesignReviewStage>("Concept");
  const [title, setTitle] = useState("");
  const [recipientIds, setRecipientIds] = useState<number[]>([]);
  const [departmentIds, setDepartmentIds] = useState<number[]>([]);
  const [documentIds, setDocumentIds] = useState<number[]>([]);
  const [notes, setNotes] = useState<Record<number, string>>({});
  const [commentDocumentIds, setCommentDocumentIds] = useState<Record<number, string>>({});
  const createKey = useRef(newIdempotencyKey());
  const createTrigger = useRef<HTMLButtonElement>(null);
  const documentSyncError = useProjectDocumentSync(
    operationalProjectId,
    isDesignTeam &&
      (open ||
        documents.some(
          (item) => item.syncStatus === "Pending" || item.syncStatus === "Processing",
        )),
    setDocuments,
    project?.id,
  );

  const actionableError = useCallback(
    (reason: unknown) => {
      const status =
        typeof reason === "object" && reason !== null
          ? (reason as { response?: { status?: number } }).response?.status
          : undefined;
      if (status === 401) return t("designProjects.reviews.error.sessionExpired");
      if (status === 403) return t("designProjects.reviews.error.forbiddenTeam");
      if (status === 404) return t("designProjects.reviews.error.notFound");
      if (status === 409) return t("designProjects.reviews.error.conflict");
      if (status && status >= 500) return t("designProjects.reviews.error.server");
      return uiError(reason, t("designProjects.reviews.error.generic"));
    },
    [t, uiError],
  );

  const load = useCallback(async () => {
    if (!projectId) {
      setLoading(false);
      return;
    }
    setRefreshing(true);
    setError(null);
    setManagerToolsReady(false);
    try {
      const reviewResponse = await adminApi.listDesignReviews(projectId);
      setReviews(reviewResponse.data);
      if (isDesignTeam) {
        const [teamResponse, documentResponse] = await Promise.all([
          canSubmitReviews
            ? adminApi.listDesignReviewRecipientCandidates(projectId)
            : Promise.resolve({ data: [] }),
          operationalProjectId
            ? adminApi.listProjectDocuments(operationalProjectId, projectId)
            : Promise.resolve({ data: [] }),
        ]);
        setRecipientCandidates(teamResponse.data);
        setDocuments(documentResponse.data);
        const options = (
          await collectLookupPages((page) =>
            adminApi.listConceptOptions({ designProjectId: projectId, pageSize: 100, page }),
          )
        ).data.items;
        setConceptOptions(options);
        const revisionResults = await Promise.all(
          options.map((option) => adminApi.listConceptRevisions(option.id)),
        );
        setConceptRevisions(revisionResults.flatMap((result) => result.data));
        setManagerToolsReady(true);
      }
    } catch (reason) {
      setError(actionableError(reason));
    } finally {
      setLoading(false);
      setRefreshing(false);
    }
  }, [actionableError, isDesignTeam, canSubmitReviews, projectId, operationalProjectId]);
  const documentActions = useProjectDocumentActions(operationalProjectId ?? 0, () => load());
  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    if (!loading && focusedReviewId && reviews.some((review) => review.id === focusedReviewId)) {
      const card = document.getElementById(`design-review-${focusedReviewId}`);
      card?.scrollIntoView({ block: "start" });
      card?.focus({ preventScroll: true });
    }
  }, [focusedReviewId, loading, reviews]);

  const stageDocuments = useMemo(
    () =>
      documents
        .filter(
          (item) =>
            item.category === categoryByStage[stage] &&
            item.sourceEntityType === sourceTypeByStage[stage] &&
            item.sourceRecordId,
        )
        .filter(
          (item) =>
            stage !== "Concept" ||
            conceptRevisions
              .find((revision) => revision.id === Number(conceptRevisionId))
              ?.artifacts.some((artifact) => artifact.projectDocumentId === item.id),
        ),
    [documents, stage, conceptRevisionId, conceptRevisions],
  );
  useEffect(() => {
    setDocumentIds((selected) =>
      selected.filter((id) =>
        stageDocuments.some((document) => document.id === id && document.syncStatus === "Synced"),
      ),
    );
  }, [stageDocuments]);
  const recipients = useMemo(
    () => recipientCandidates.filter(reachable),
    [recipientCandidates, reachable],
  );
  const recipientsWithoutEmail = useMemo(
    () => recipientCandidates.filter((person) => !reachable(person)),
    [recipientCandidates, reachable],
  );
  const departments = useMemo(() => {
    const byId = new Map<number, string>();
    recipientCandidates.forEach((person) => {
      if (person.departmentId && person.departmentLabelKey)
        byId.set(person.departmentId, person.departmentLabelKey);
    });
    return [...byId.entries()]
      .map(([id, labelKey]) => ({ id, labelKey }))
      .sort((left, right) => t(left.labelKey).localeCompare(t(right.labelKey)));
  }, [recipientCandidates, t]);
  const toggle = <T extends number>(items: T[], value: T, checked: boolean) =>
    checked ? [...items, value] : items.filter((item) => item !== value);

  const download = async (review: DesignReviewResponse, documentId: number, fileName: string) => {
    setBusy(review.id);
    setError(null);
    try {
      const response = await adminApi.downloadDesignReviewDocument(
        projectId,
        review.id,
        documentId,
      );
      const url = window.URL.createObjectURL(response.data);
      const anchor = window.document.createElement("a");
      anchor.href = url;
      anchor.download = fileName;
      anchor.click();
      window.URL.revokeObjectURL(url);
    } catch (reason) {
      setError(await extractDownloadError(reason));
    } finally {
      setBusy(null);
    }
  };

  const create = async () => {
    if (!title.trim() || documentIds.length === 0 || (stage === "Concept" && !conceptRevisionId)) {
      setError(t("designProjects.reviews.validation.create"));
      return;
    }
    if (recipientIds.length === 0 && departmentIds.length === 0) {
      setError(t("designProjects.reviews.validation.recipients"));
      return;
    }
    setBusy(0);
    setError(null);
    try {
      await adminApi.createDesignReview(
        projectId,
        {
          stage,
          title: title.trim(),
          recipientUserIds: recipientIds,
          recipientDepartmentRoleGroupIds: departmentIds,
          projectDocumentIds: documentIds,
          conceptRevisionId: stage === "Concept" ? Number(conceptRevisionId) : null,
        },
        createKey.current,
      );
      createKey.current = newIdempotencyKey();
      setOpen(false);
      setTitle("");
      setRecipientIds([]);
      setDepartmentIds([]);
      setDocumentIds([]);
      setConceptRevisionId("");
      await load();
    } catch (reason) {
      setError(actionableError(reason));
    } finally {
      setBusy(null);
    }
  };

  const act = async (
    review: DesignReviewResponse,
    action:
      | "internal"
      | "comment"
      | "consolidate"
      | "client"
      | "approve"
      | "changes"
      | "reject"
      | "return",
  ) => {
    // These steps freeze the revision or record the client's answer and cannot be undone.
    if (
      ["internal", "client", "approve", "changes", "reject", "return"].includes(action) &&
      !(await confirm(t(`designProjects.reviews.confirm.${action}`, { title: review.title }), {
        destructive: action === "reject",
        confirmLabel: t(REVIEW_ACTION_LABELS[action as keyof typeof REVIEW_ACTION_LABELS]),
      }))
    )
      return;
    setBusy(review.id);
    setError(null);
    const note = notes[review.id]?.trim() ?? "";
    try {
      const key = newIdempotencyKey();
      if (action === "internal")
        await adminApi.submitDesignReviewInternal(projectId, review.id, review.rowVersion, key);
      else if (action === "comment")
        await adminApi.commentDesignReview(
          projectId,
          review.id,
          note,
          commentDocumentIds[review.id] && commentDocumentIds[review.id] !== "general"
            ? Number(commentDocumentIds[review.id])
            : null,
          key,
        );
      else if (action === "consolidate")
        await adminApi.consolidateDesignReview(projectId, review.id, note, review.rowVersion, key);
      else if (action === "client")
        await adminApi.submitDesignReviewClient(projectId, review.id, review.rowVersion, key);
      else if (action === "return")
        await adminApi.returnDesignReview(projectId, review.id, note, review.rowVersion, key);
      else
        await adminApi.recordDesignClientDecision(
          projectId,
          review.id,
          action === "approve"
            ? "ClientApproved"
            : action === "changes"
              ? "ClientChangesRequested"
              : "Rejected",
          note || null,
          review.rowVersion,
          key,
          action === "approve"
            ? {
                documentId: Number(acceptanceDocumentIds[review.id]),
                signedBy: signedBy[review.id]?.trim() ?? "",
                signedAt: signedAt[review.id]
                  ? new Date(`${signedAt[review.id]}T00:00:00`).toISOString()
                  : "",
              }
            : undefined,
          decisionDetails[review.id],
        );
      setNotes((current) => ({ ...current, [review.id]: "" }));
      if (action === "comment")
        setCommentDocumentIds((current) => ({ ...current, [review.id]: "general" }));
      toast({ title: t(`designProjects.reviews.done.${action}`) });
      // Client approval can move the dossier to the next stage on the server.
      if (action === "approve") onProjectMayHaveChanged?.();
      await load();
    } catch (reason) {
      setError(actionableError(reason));
    } finally {
      setBusy(null);
    }
  };

  if (loading && reviews.length === 0)
    return (
      <div className="flex justify-center rounded-lg border bg-card py-16">
        <Loader2 className="h-6 w-6 animate-spin" />
      </div>
    );
  return (
    <section className="space-y-4" data-testid="design-reviews-tab">
      <div className="erp-surface rounded-xl border border-t-[3px] border-t-indigo/50 bg-card p-5">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h2 className="font-semibold text-foreground flex items-center gap-2">
              {t("designProjects.reviews.title")}
              <InfoTip>{t("designProjects.reviews.descriptionTeam")}</InfoTip>
            </h2>
          </div>
          <div className="flex flex-wrap gap-2">
            <Button
              className="min-h-11"
              variant="outline"
              disabled={refreshing || busy !== null}
              onClick={() => void load()}
            >
              <RefreshCw
                aria-hidden="true"
                className={refreshing ? "mr-1 h-4 w-4 animate-spin" : "mr-1 h-4 w-4"}
              />
              {t("common.refresh")}
            </Button>
            {canSubmitReviews || has(ADMIN_PERMS.designProjectsManage) ? (
              <Button
                ref={createTrigger}
                data-testid="create-design-review"
                className="min-h-11"
                disabled={!canSubmitReviews || !managerToolsReady || refreshing}
                aria-describedby="design-review-role-guide"
                onClick={() => {
                  setError(null);
                  setOpen(true);
                }}
              >
                <Plus className="mr-1 h-4 w-4" />
                {t("designProjects.reviews.create")}
              </Button>
            ) : null}
            {!canSubmitReviews && has(ADMIN_PERMS.designProjectsManage) && (
              <BlockedNote reason="notTeam" />
            )}
          </div>
        </div>
        <div
          id="design-review-role-guide"
          data-testid="design-review-role-guide"
          className="mt-4 border-t border-border/80 pt-4 text-sm text-foreground"
        >
          <p className="font-medium text-foreground">{t("designProjects.reviews.guide.title")}</p>
          <ol className="mt-2 grid gap-3 md:grid-cols-3">
            <li className="flex gap-2">
              <UserCheck aria-hidden="true" className="mt-0.5 h-4 w-4 shrink-0 text-info-strong" />
              <span>{t("designProjects.reviews.guide.taskApproval")}</span>
            </li>
            <li className="flex gap-2">
              <Users aria-hidden="true" className="mt-0.5 h-4 w-4 shrink-0 text-info-strong" />
              <span>{t("designProjects.reviews.guide.internalReviewTeam")}</span>
            </li>
            <li className="flex gap-2">
              <FileCheck2
                aria-hidden="true"
                className="mt-0.5 h-4 w-4 shrink-0 text-success-strong"
              />
              <span>{t("designProjects.reviews.guide.clientDecisionTeam")}</span>
            </li>
          </ol>
        </div>
        {error && !open ? (
          <div
            role="alert"
            className="mt-3 rounded-md border border-destructive/20 bg-destructive/10 p-3 text-sm text-destructive"
          >
            <div className="flex items-start gap-2">
              <AlertCircle aria-hidden="true" className="mt-0.5 h-4 w-4 shrink-0" />
              <div>
                <p className="font-medium">{t("designProjects.reviews.error.title")}</p>
                <p className="mt-0.5">{error}</p>
              </div>
            </div>
            <Button variant="outline" size="sm" className="mt-2" onClick={() => void load()}>
              <RefreshCw className="mr-1 h-4 w-4" />
              {t("common.retry")}
            </Button>
          </div>
        ) : null}
      </div>
      {reviews.length === 0 ? (
        <div className="bg-blueprint-grid rounded-xl border border-dashed border-border bg-card p-10 text-center text-sm text-muted-foreground">
          <p className="font-semibold text-foreground">{t("designProjects.reviews.emptyTitle")}</p>
          <p className="mx-auto mt-1 max-w-xl">
            {t(
              canSubmitReviews
                ? "designProjects.reviews.emptyTeam"
                : "designProjects.reviews.emptyRecipient",
            )}
          </p>
        </div>
      ) : (
        reviews.map((review) => (
          <article
            key={review.id}
            id={`design-review-${review.id}`}
            tabIndex={-1}
            className="erp-surface erp-surface-interactive overflow-hidden rounded-xl border bg-card p-5"
          >
            <div className="flex flex-wrap items-start justify-between gap-2">
              <div className="min-w-0">
                <h3 className="break-words text-base font-semibold text-foreground">
                  {review.title}
                </h3>
                <p className="mt-1 flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                  <span className={cn("status-pill", DESIGN_STAGE_BADGE[review.stage])}>
                    {t(`designProjects.stage.${review.stage}`)}
                  </span>
                  <span className="font-mono tabular-nums">
                    {t("concepts.dossier.reviewRound")} {formatNumber(review.revisionNumber)}
                  </span>
                </p>
                {review.conceptRevisionId &&
                conceptRevisions.some((item) => item.id === review.conceptRevisionId) ? (
                  <p className="mt-1 text-sm text-muted-foreground">
                    {conceptOptions.find((item) => item.id === review.conceptOptionId)?.name} · R
                    {String(
                      conceptRevisions.find((item) => item.id === review.conceptRevisionId)?.number,
                    ).padStart(2, "0")}
                  </p>
                ) : null}
              </div>
              <Badge variant="outline">{t(`designProjects.reviews.status.${review.status}`)}</Badge>
            </div>
            {review.status === "ReturnedInternally" && review.internalReturnReason ? (
              <p className="mt-2 whitespace-pre-wrap break-words rounded-md border border-warning/40 bg-warning-soft p-2 text-sm text-warning-strong">
                {t("designProjects.reviews.returnReason")}: {review.internalReturnReason}
              </p>
            ) : null}
            <div className="mt-2 text-xs text-muted-foreground">
              <p className="font-medium">{t("designProjects.reviews.recipients")}:</p>
              <ul className="mt-1 space-y-1" data-testid={`review-recipients-${review.id}`}>
                {reviewPeopleRows(review, t).map((row) => (
                  <li
                    key={row.userId}
                    data-testid={row.isApprover ? "review-approver" : undefined}
                    className={row.isApprover ? APPROVER_ROW_CLASS : "px-2 py-1"}
                  >
                    <span className={row.isApprover ? "font-medium" : undefined}>{row.name}</span>
                    {row.role ? <span>· {row.role}</span> : null}
                    {row.isApprover ? (
                      <Badge variant="outline" className="text-indigo">
                        {t("designProjects.reviews.approver")}
                      </Badge>
                    ) : null}
                  </li>
                ))}
              </ul>
            </div>
            <div className="mt-3 flex flex-wrap gap-2">
              {review.documents.map((document) => (
                <Button
                  key={document.projectDocumentId}
                  type="button"
                  size="sm"
                  variant="outline"
                  className="h-auto min-h-11 max-w-full py-2"
                  disabled={busy === review.id}
                  onClick={() =>
                    void download(review, document.projectDocumentId, document.originalFileName)
                  }
                >
                  <Download className="mr-1 h-4 w-4" />
                  <span className="min-w-0 break-all whitespace-normal text-left">
                    {document.originalFileName}
                  </span>
                </Button>
              ))}
            </div>
            {review.internalSummary ? (
              <p className="mt-2 whitespace-pre-wrap break-words rounded bg-muted/30 p-3 text-sm">
                {review.internalSummary}
              </p>
            ) : null}
            {review.comments.length ? (
              <div className="mt-3 space-y-2">
                {review.comments.map((comment) => (
                  <div key={comment.id} className="rounded-md border p-3 text-sm">
                    <div className="flex flex-wrap justify-between gap-2 text-xs text-muted-foreground">
                      <span>{comment.authorName}</span>
                      <time>{formatDateTime(comment.createdAt, lang)}</time>
                    </div>
                    <p className="mt-1 text-xs font-medium text-muted-foreground">
                      {comment.projectDocumentId
                        ? review.documents.find(
                            (document) => document.projectDocumentId === comment.projectDocumentId,
                          )?.originalFileName
                        : t("designProjects.reviews.generalComment")}
                    </p>
                    <p className="mt-1 whitespace-pre-wrap break-words">{comment.body}</p>
                  </div>
                ))}
              </div>
            ) : null}
            {review.status === "SubmittedToClient" && review.canManage && (
              <DesignDecisionFields
                value={decisionDetails[review.id] ?? {}}
                onChange={(value) =>
                  setDecisionDetails((current) => ({ ...current, [review.id]: value }))
                }
              />
            )}
            {review.clientDecisionSpeaker && (
              <p className="text-sm text-muted-foreground">
                {[
                  review.clientDecisionSpeaker,
                  review.clientDecisionChannel,
                  review.clientDecisionStatedOn,
                  review.clientDecisionEvidenceSource,
                ]
                  .filter(Boolean)
                  .join(" · ")}
              </p>
            )}
            {review.clientDecisionNote ? (
              <p className="mt-3 break-words text-sm text-foreground">
                {t("designProjects.reviews.clientNote")}: {review.clientDecisionNote}
              </p>
            ) : null}
            {review.clientAcceptanceDocumentId ? (
              <p className="mt-2 text-xs text-success-strong">
                {t("concepts.dossier.acceptanceRecorded")}: {review.clientAcceptanceSignedBy} ·{" "}
                {review.clientAcceptanceSignedAt
                  ? formatDate(review.clientAcceptanceSignedAt, lang)
                  : null}
              </p>
            ) : null}
            {isDesignTeam &&
            review.canManage &&
            review.status === "SubmittedToClient" &&
            acceptanceSource(review) ? (
              <div className="mt-3 space-y-2 rounded border p-3">
                <Label className="block" htmlFor={`review-${review.id}-file`}>
                  {review.stage === "Concept"
                    ? t("concepts.dossier.acceptance")
                    : t("designProjects.reviews.bb02.acceptance")}
                </Label>
                {review.stage !== "Concept" ? (
                  <p className="text-xs text-muted-foreground">
                    {t("designProjects.reviews.bb02.hint")}
                  </p>
                ) : null}
                <LocalizedFileInput
                  id={`review-${review.id}-file`}
                  disabled={busy === review.id}
                  accept=".pdf,.jpg,.jpeg,.png"
                  selectedFileName={acceptanceFiles[review.id]?.name}
                  onChange={(event) =>
                    setAcceptanceFiles((current) => ({
                      ...current,
                      [review.id]: event.target.files?.[0] ?? null,
                    }))
                  }
                />
                <Button
                  size="sm"
                  variant="outline"
                  disabled={busy === review.id || !acceptanceFiles[review.id]}
                  onClick={() =>
                    void (async () => {
                      const file = acceptanceFiles[review.id];
                      const source = acceptanceSource(review);
                      if (!file || !operationalProjectId || !source) return;
                      setBusy(review.id);
                      try {
                        const uploaded = await adminApi.uploadProjectDocument(
                          operationalProjectId,
                          file,
                          source.category,
                          newIdempotencyKey(),
                          {
                            module: "Design",
                            entityType: source.entityType,
                            recordId: source.recordId,
                          },
                        );
                        setAcceptanceDocumentIds((current) => ({
                          ...current,
                          [review.id]: String(uploaded.data.id),
                        }));
                        await load();
                      } catch (reason) {
                        setError(actionableError(reason));
                      } finally {
                        setBusy(null);
                      }
                    })()
                  }
                >
                  {t("concepts.dossier.uploadAcceptance")}
                </Button>
                <Label className="block" htmlFor={`review-${review.id}-acceptance`}>
                  {review.stage === "Concept"
                    ? t("concepts.dossier.selectAcceptance")
                    : t("designProjects.reviews.bb02.select")}
                </Label>
                <Select
                  disabled={busy === review.id}
                  value={acceptanceDocumentIds[review.id] ?? ""}
                  onValueChange={(value) =>
                    setAcceptanceDocumentIds((current) => ({ ...current, [review.id]: value }))
                  }
                >
                  <SelectTrigger id={`review-${review.id}-acceptance`} className="min-h-11">
                    <SelectValue
                      placeholder={
                        review.stage === "Concept"
                          ? t("concepts.dossier.selectAcceptance")
                          : t("designProjects.reviews.bb02.select")
                      }
                    />
                  </SelectTrigger>
                  <SelectContent>
                    {documents
                      .filter(
                        (item) =>
                          isAcceptanceCandidate(review, item) && item.syncStatus === "Synced",
                      )
                      .map((item) => (
                        <SelectItem key={item.id} value={String(item.id)}>
                          {item.originalFileName}
                        </SelectItem>
                      ))}
                  </SelectContent>
                </Select>
                {acceptanceDocumentIds[review.id] &&
                documents.some(
                  (item) =>
                    item.id === Number(acceptanceDocumentIds[review.id]) &&
                    item.syncStatus !== "Synced",
                ) ? (
                  <p role="status" className="text-sm text-warning-strong">
                    {t("concepts.dossier.awaitingSync")}
                  </p>
                ) : null}
                <Label className="block" htmlFor={`review-${review.id}-signer`}>
                  {t("concepts.dossier.signedBy")}
                </Label>
                <Input
                  id={`review-${review.id}-signer`}
                  disabled={busy === review.id}
                  className="min-h-11"
                  maxLength={200}
                  value={signedBy[review.id] ?? ""}
                  placeholder={t("concepts.dossier.signedBy")}
                  onChange={(event) =>
                    setSignedBy((current) => ({ ...current, [review.id]: event.target.value }))
                  }
                />
                <Label className="block" htmlFor={`review-${review.id}-signed-at`}>
                  {t("concepts.dossier.signedAt")}
                </Label>
                <LocalizedDateInput
                  id={`review-${review.id}-signed-at`}
                  disabled={busy === review.id}
                  className="min-h-11"
                  value={signedAt[review.id] ?? ""}
                  onChange={(event) =>
                    setSignedAt((current) => ({ ...current, [review.id]: event.target.value }))
                  }
                />
              </div>
            ) : null}
            {(!closed && review.canComment) ||
            (isDesignTeam &&
              review.canManage &&
              ["InternalReview", "ReadyForClient", "SubmittedToClient"].includes(review.status)) ? (
              <div className="mt-3 space-y-1.5">
                <Label htmlFor={`review-${review.id}-note`}>
                  {t("designProjects.reviews.notePlaceholder")}
                </Label>
                <Textarea
                  id={`review-${review.id}-note`}
                  disabled={busy === review.id}
                  maxLength={4000}
                  value={notes[review.id] ?? ""}
                  placeholder={t("designProjects.reviews.notePlaceholder")}
                  onChange={(event) =>
                    setNotes((current) => ({ ...current, [review.id]: event.target.value }))
                  }
                />
              </div>
            ) : null}
            {!closed && review.canComment && review.status === "InternalReview" ? (
              <div className="mt-3 max-w-sm">
                <Label htmlFor={`review-${review.id}-comment-target`}>
                  {t("designProjects.reviews.commentTarget")}
                </Label>
                <Select
                  value={commentDocumentIds[review.id] ?? "general"}
                  onValueChange={(value) =>
                    setCommentDocumentIds((current) => ({ ...current, [review.id]: value }))
                  }
                >
                  <SelectTrigger
                    id={`review-${review.id}-comment-target`}
                    className="mt-1 min-h-11"
                  >
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="general">
                      {t("designProjects.reviews.generalComment")}
                    </SelectItem>
                    {review.documents.map((document) => (
                      <SelectItem
                        key={document.projectDocumentId}
                        value={String(document.projectDocumentId)}
                      >
                        {document.originalFileName}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
            ) : null}
            <div className="mt-3 flex flex-wrap gap-2">
              {isDesignTeam && review.canManage && review.status === "Draft" ? (
                <div className="space-y-2">
                  <Button
                    disabled={
                      busy === review.id ||
                      (review.stage === "Concept" &&
                        !!conceptRevisions.find((item) => item.id === review.conceptRevisionId)
                          ?.frozenAt)
                    }
                    onClick={() => void act(review, "internal")}
                  >
                    <Send className="mr-1 h-4 w-4" />
                    {t("designProjects.reviews.submitInternal")}
                  </Button>
                  {review.stage === "Concept" &&
                  conceptRevisions.find((item) => item.id === review.conceptRevisionId)
                    ?.frozenAt ? (
                    <p className="text-sm text-muted-foreground">
                      {t("concepts.dossier.supersededDraft")}
                    </p>
                  ) : null}
                </div>
              ) : null}
              {!closed && review.canComment && review.status === "InternalReview" ? (
                <Button
                  variant="outline"
                  disabled={busy === review.id || !notes[review.id]?.trim()}
                  onClick={() => void act(review, "comment")}
                >
                  <MessageSquare className="mr-1 h-4 w-4" />
                  {t("designProjects.reviews.comment")}
                </Button>
              ) : null}
              {isDesignTeam && review.canManage && review.status === "InternalReview" ? (
                <Button
                  disabled={busy === review.id || !notes[review.id]?.trim()}
                  onClick={() => void act(review, "consolidate")}
                >
                  <Check className="mr-1 h-4 w-4" />
                  {t("designProjects.reviews.consolidate")}
                </Button>
              ) : null}
              {isDesignTeam && review.canManage && review.status === "ReadyForClient" ? (
                <Button disabled={busy === review.id} onClick={() => void act(review, "client")}>
                  <Send className="mr-1 h-4 w-4" />
                  {t("designProjects.reviews.submitClient")}
                </Button>
              ) : null}
              {isDesignTeam &&
              review.canManage &&
              ["InternalReview", "ReadyForClient"].includes(review.status) ? (
                <Button
                  variant="destructiveOutline"
                  disabled={busy === review.id || !notes[review.id]?.trim()}
                  onClick={() => void act(review, "return")}
                >
                  <Undo2 className="mr-1 h-4 w-4" />
                  {t("designProjects.reviews.returnInternal")}
                </Button>
              ) : null}
              {isDesignTeam && review.canManage && review.status === "SubmittedToClient" ? (
                <>
                  <Button
                    disabled={
                      busy === review.id ||
                      (acceptanceSource(review) !== null &&
                        (!acceptanceDocumentIds[review.id] ||
                          !documents.some(
                            (item) =>
                              item.id === Number(acceptanceDocumentIds[review.id]) &&
                              item.syncStatus === "Synced" &&
                              !review.projectDocumentIds.includes(item.id),
                          ) ||
                          !signedBy[review.id]?.trim() ||
                          !signedAt[review.id]))
                    }
                    onClick={() => void act(review, "approve")}
                  >
                    {t("designProjects.reviews.approve")}
                  </Button>
                  <Button
                    variant="outline"
                    disabled={busy === review.id || !notes[review.id]?.trim()}
                    onClick={() => void act(review, "changes")}
                  >
                    {t("designProjects.reviews.changes")}
                  </Button>
                  <Button
                    variant="destructiveOutline"
                    disabled={busy === review.id || !notes[review.id]?.trim()}
                    onClick={() => void act(review, "reject")}
                  >
                    {t("designProjects.reviews.reject")}
                  </Button>
                </>
              ) : null}
            </div>
          </article>
        ))
      )}
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogContent
          className="max-h-[94vh] overflow-y-auto sm:max-w-2xl"
          onCloseAutoFocus={(event) => {
            if (createTrigger.current) {
              event.preventDefault();
              createTrigger.current.focus();
            }
          }}
        >
          <DialogHeader>
            <DialogTitle>{t("designProjects.reviews.create")}</DialogTitle>
            <DialogDescription>{t("designProjects.reviews.createDescription")}</DialogDescription>
          </DialogHeader>
          <div className="space-y-4">
            <div>
              <Label htmlFor="review-stage">{t("designProjects.reviews.stage")}</Label>
              <Select
                value={stage}
                onValueChange={(value) => {
                  setStage(value as DesignReviewStage);
                  setDocumentIds([]);
                  setConceptRevisionId("");
                }}
              >
                <SelectTrigger id="review-stage" className="mt-1 min-h-11">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {(["Concept", "BasicDesign", "ShopDrawing"] as DesignReviewStage[]).map(
                    (item) => (
                      <SelectItem key={item} value={item}>
                        {t(`designProjects.stage.${item}`)}
                      </SelectItem>
                    ),
                  )}
                </SelectContent>
              </Select>
            </div>
            <div>
              <Label htmlFor="review-title">{t("designProjects.reviews.reviewTitle")}</Label>
              <Input
                id="review-title"
                className="mt-1 min-h-11"
                maxLength={300}
                value={title}
                onChange={(event) => setTitle(event.target.value)}
              />
            </div>
            {stage === "Concept" ? (
              <div className="mb-4">
                <Label htmlFor="review-concept-revision">{t("concepts.dossier.revision")}</Label>
                <Select
                  value={conceptRevisionId}
                  onValueChange={(value) => {
                    setConceptRevisionId(value);
                    setDocumentIds(
                      conceptRevisions
                        .find((item) => item.id === Number(value))
                        ?.artifacts.map((item) => item.projectDocumentId) ?? [],
                    );
                  }}
                >
                  <SelectTrigger id="review-concept-revision" className="mt-1 min-h-11">
                    <SelectValue placeholder={t("concepts.dossier.selectRevision")} />
                  </SelectTrigger>
                  <SelectContent>
                    {conceptRevisions
                      .filter(
                        (item) =>
                          !item.frozenAt &&
                          !conceptRevisions.some(
                            (other) =>
                              other.conceptOptionId === item.conceptOptionId &&
                              other.number > item.number,
                          ) &&
                          conceptOptions.some(
                            (option) =>
                              option.id === item.conceptOptionId &&
                              !["Finalized", "Discarded"].includes(option.status),
                          ),
                      )
                      .map((item) => (
                        <SelectItem key={item.id} value={String(item.id)}>
                          {conceptOptions.find((option) => option.id === item.conceptOptionId)
                            ?.name ?? `#${item.conceptOptionId}`}{" "}
                          · R{String(item.number).padStart(2, "0")}
                        </SelectItem>
                      ))}
                  </SelectContent>
                </Select>
              </div>
            ) : null}
            {departments.length > 0 ? (
              <fieldset>
                <legend className="text-sm font-medium">
                  {t("designProjects.reviews.departments")}
                </legend>
                <p className="mt-1 text-xs text-muted-foreground">
                  {t("designProjects.reviews.departmentsHelp")}
                </p>
                <div className="mt-1 max-h-36 overflow-y-auto rounded-md border p-2">
                  {departments.map((department) => (
                    <label
                      key={department.id}
                      data-testid={`review-department-${department.id}`}
                      className="flex min-h-11 items-center gap-3 rounded px-2 py-2"
                    >
                      <Checkbox
                        checked={departmentIds.includes(department.id)}
                        onCheckedChange={(checked) =>
                          setDepartmentIds((items) =>
                            toggle(items, department.id, checked === true),
                          )
                        }
                      />
                      <span className="text-sm">{t(department.labelKey)}</span>
                    </label>
                  ))}
                </div>
              </fieldset>
            ) : null}
            <fieldset>
              <legend className="text-sm font-medium">
                {t("designProjects.reviews.recipients")}
              </legend>
              <div className="mt-1">
                {documentSyncError ? (
                  <p role="status" className="p-2 text-sm text-destructive">
                    {actionableError(documentSyncError)}
                  </p>
                ) : null}
                <PeopleChecklist
                  people={recipients}
                  selected={recipientIds}
                  onChange={setRecipientIds}
                />
                {recipientsWithoutEmail.length > 0 ? (
                  <p role="alert" className="mt-2 text-xs text-destructive">
                    {t("contracts.review.noEmailHidden", {
                      names: recipientsWithoutEmail.map((person) => person.name).join(", "),
                    })}
                  </p>
                ) : null}
              </div>
            </fieldset>
            <fieldset>
              <legend className="text-sm font-medium">
                {t("designProjects.reviews.documents")}
              </legend>
              <div className="mt-1 flex flex-wrap items-center justify-between gap-2">
                <p className="text-xs text-muted-foreground">
                  {t("designProjects.reviews.documentsHelp")}
                </p>
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  disabled={refreshing}
                  onClick={() => void load()}
                >
                  <RefreshCw
                    aria-hidden="true"
                    className={refreshing ? "mr-1 h-4 w-4 animate-spin" : "mr-1 h-4 w-4"}
                  />
                  {t("designProjects.reviews.refreshDocuments")}
                </Button>
              </div>
              <div className="mt-1 max-h-44 overflow-y-auto rounded-md border p-2">
                {stageDocuments.map((document) => (
                  <div key={document.id} className="flex flex-wrap items-start gap-1">
                    <label
                      data-testid={`review-document-${document.id}`}
                      className="flex min-h-11 min-w-0 flex-1 items-start gap-3 rounded px-2 py-2"
                    >
                      <Checkbox
                        className="mt-0.5"
                        checked={documentIds.includes(document.id)}
                        disabled={stage === "Concept" || document.syncStatus !== "Synced"}
                        onCheckedChange={(checked) =>
                          setDocumentIds((items) => toggle(items, document.id, checked === true))
                        }
                      />
                      <span className="min-w-0 space-y-0.5 text-sm">
                        <span className="block break-all text-foreground">
                          {document.originalFileName}
                        </span>
                        <span className="block text-xs text-muted-foreground">
                          {t(`operationalProjects.documents.syncStatus.${document.syncStatus}`)}
                        </span>
                        {document.syncStatus !== "Synced" ? (
                          <span className="block text-xs text-warning-strong">
                            {t(
                              ["Pending", "Processing"].includes(document.syncStatus)
                                ? "designProjects.reviews.documentWaiting"
                                : "designProjects.reviews.documentUnavailable",
                            )}
                          </span>
                        ) : null}
                      </span>
                    </label>
                    <DocumentRecoveryButtons
                      document={document}
                      controller={documentActions}
                      canManage={has(ADMIN_PERMS.operationalProjectsManage)}
                    />
                  </div>
                ))}
                {stageDocuments.length === 0 ? (
                  <p className="p-3 text-sm text-muted-foreground">
                    {t(
                      stage === "Concept" && !conceptRevisionId
                        ? "concepts.dossier.selectRevision"
                        : "designProjects.reviews.noDocuments",
                    )}
                  </p>
                ) : null}
              </div>
            </fieldset>
          </div>
          {error ? (
            <p role="alert" className="text-sm text-destructive">
              {error}
            </p>
          ) : null}
          <DialogFooter>
            <Button variant="outline" onClick={() => setOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              disabled={
                busy === 0 ||
                !title.trim() ||
                (!recipientIds.length && !departmentIds.length) ||
                !documentIds.length ||
                (stage === "Concept" && !conceptRevisionId)
              }
              onClick={() => void create()}
            >
              {busy === 0 ? <Loader2 className="mr-1 h-4 w-4 animate-spin" /> : null}
              {t("designProjects.reviews.createDraft")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
      {project?.operationalProjectId && feedbackOptions.length > 0 && (
        <section className="space-y-3 rounded-lg border p-4">
          <Label htmlFor="concept-feedback-option">{t("concepts.dossier.feedback")}</Label>
          <select
            id="concept-feedback-option"
            className="w-full rounded-md border bg-background p-2"
            value={feedbackOptionId ?? ""}
            onChange={(event) => setFeedbackOptionId(Number(event.target.value) || null)}
          >
            <option value="">{t("designProjects.reviews.complete.choose")}</option>
            {feedbackOptions.map((option) => (
              <option key={option.id} value={option.id}>
                {option.name}
              </option>
            ))}
          </select>
          {feedbackOptionId !== null && (
            <ConceptDossierPanel
              key={feedbackOptionId}
              mode="feedback"
              optionId={feedbackOptionId}
              projectId={project.operationalProjectId}
              reviews={[]}
              locked
              canManage={isDesignTeam}
              onChanged={() => void load()}
            />
          )}
        </section>
      )}
    </section>
  );
};
