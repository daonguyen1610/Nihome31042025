import { ListPagination } from "@/components/admin/ListPagination";
import {
  constructionProjectPageSize,
  useConstructionProjectPage,
} from "./useConstructionProjectPage";
import { FormEvent, useCallback, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Plus } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import BlockedNote from "@/components/admin/BlockedNote";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Dialog,
  DialogContent,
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
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { DelegatedDecisionHistory, OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { useAppSelector } from "@/store";
import { rowAction } from "@/lib/utils";
import { adminApi } from "@/services/adminApi";
import type { ProjectDocumentResponse } from "@/services/admin/types/operationalProjects";
import {
  SCHEDULE_EXTENSION_CAUSES,
  scheduleExtensionsApi,
  type ScheduleExtension,
  type ScheduleExtensionCause,
  type ScheduleExtensionDraft,
  type ScheduleExtensionReferences,
} from "@/services/scheduleExtensionsApi";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { ConstructionWorkspaceShell } from "./ConstructionWorkspaceShell";

const STATUS_TONE: Record<ScheduleExtension["status"], string> = {
  Draft: "border-border text-muted-foreground",
  Submitted: "border-info/40 text-info-strong",
  Approved: "border-success/40 text-success-strong",
  Returned: "border-destructive/40 text-danger-strong",
};

const MIN_RETURN_NOTE_LENGTH = 3;
const MAX_EXTRA_DAYS = 365;

const addDays = (isoDate: string, days: number) => {
  const value = new Date(`${isoDate}T00:00:00Z`);
  value.setUTCDate(value.getUTCDate() + days);
  return value.toISOString().slice(0, 10);
};

/** Phiếu gia hạn tiến độ (PH-09, M-08): CHT/KS hiện trường lập → PM của dự án duyệt. */
export function ScheduleExtensionsPage() {
  const { t } = useI18n();
  return (
    <ConstructionWorkspaceShell
      title={t("scheduleExtension.title")}
      description={t("scheduleExtension.description")}
      testId="schedule-extensions-page"
      touchFriendly
    >
      {({ projectId, browse }) =>
        browse || projectId == null ? (
          <ConstructionRegisterList
            key={projectId}
            register="scheduleExtensions"
            projectId={projectId}
          />
        ) : (
          <ScheduleExtensionsPanel key={projectId} projectId={projectId} />
        )
      }
    </ConstructionWorkspaceShell>
  );
}

function ScheduleExtensionsPanel({ projectId }: { projectId: number }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const userId = useAppSelector((s) => s.auth.user?.userId ?? null);
  const [items, setItems] = useState<ScheduleExtension[]>([]);
  const [references, setReferences] = useState<ScheduleExtensionReferences | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [searchParams] = useSearchParams();
  // The PM notification and Chờ tôi duyệt open one request with ?requestId=.
  const [selectedId, setSelectedId] = useState<number | null>(
    () => Number(searchParams.get("requestId")) || null,
  );
  const [editing, setEditing] = useState<ScheduleExtension | "new" | null>(null);
  const [deciding, setDeciding] = useState<{ approved: boolean } | null>(null);
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const onBehalfOf = useOnBehalfDecisions();

  const { page, setPage, total, readTotal, recordId } = useConstructionProjectPage("requestId");
  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [list, refs] = await Promise.all([
        scheduleExtensionsApi.list(projectId, { page, recordId }),
        scheduleExtensionsApi.references(projectId),
      ]);
      readTotal(list.headers["x-total-count"]);
      setItems(list.data);
      setReferences(refs.data);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setLoading(false);
    }
  }, [page, recordId, readTotal, projectId, uiError]);
  useEffect(() => {
    void load();
  }, [load]);

  const selected = items.find((x) => x.id === selectedId) ?? null;
  const decideOnBehalfOf = selected ? onBehalfOf("ScheduleExtension", selected.id) : null;
  const decideBlocked = !selected
    ? null
    : selected.requestedByUserId === userId
      ? "ownRecord"
      : selected.approverUserId === userId || decideOnBehalfOf !== null
        ? null
        : "notApprover";
  const canCreate = has(ADMIN_PERMS.scheduleExtensionsCreate);
  const canApprove = has(ADMIN_PERMS.scheduleExtensionsApprove);

  async function run(action: () => Promise<{ data: ScheduleExtension }>, message: string) {
    setBusy(true);
    setActionError(null);
    try {
      const { data } = await action();
      setItems((rows) =>
        rows.some((x) => x.id === data.id)
          ? rows.map((x) => (x.id === data.id ? data : x))
          : [data, ...rows],
      );
      setSelectedId(data.id);
      toast({ title: message });
      return true;
    } catch (cause) {
      setActionError(uiError(cause));
      return false;
    } finally {
      setBusy(false);
    }
  }

  if (loading) return <PageLoading />;
  if (error) return <PageError message={error} onRetry={() => void load()} />;

  return (
    <div className="space-y-4" data-testid="schedule-extensions">
      {!recordId && (
        <ListPagination
          page={page}
          pageSize={constructionProjectPageSize}
          total={total}
          onPageChange={setPage}
          disabled={loading}
        />
      )}
      <div className="flex flex-col gap-3 rounded-xl border border-border/80 border-l-[3px] border-l-warning/50 bg-card p-4 sm:flex-row sm:items-start sm:justify-between erp-surface">
        <div className="space-y-1.5 text-sm text-muted-foreground">
          <p className="text-foreground/85">{t("scheduleExtension.flow")}</p>
          <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs">
            {references?.approverName ? (
              <span className="font-medium text-foreground/80">
                {t("scheduleExtension.approver", { name: references.approverName })}
              </span>
            ) : (
              <span className="inline-flex rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-medium text-warning-strong">
                {t("scheduleExtension.noApprover")}
              </span>
            )}
            {references?.approverName && !references.approverCanApprove ? (
              <span className="inline-flex rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-medium text-warning-strong">
                {t("scheduleExtension.approverNoRight")}
              </span>
            ) : null}
          </div>
        </div>
        {canCreate ? (
          <Button onClick={() => setEditing("new")} disabled={busy} className="shrink-0">
            <Plus className="mr-2 h-4 w-4" />
            {t("scheduleExtension.new")}
          </Button>
        ) : null}
      </div>
      {actionError ? (
        <p role="alert" className="text-sm text-danger-strong">
          {actionError}
        </p>
      ) : null}
      {items.length === 0 ? (
        <PageEmpty message={t("scheduleExtension.empty")} />
      ) : (
        <div className="overflow-x-auto rounded-xl border border-border/80 bg-card erp-surface">
          <table className="w-full text-sm">
            <thead className="border-b border-border/80 bg-workspace/90 text-left text-xs font-medium text-muted-foreground">
              <tr>
                <th className="px-4 py-3 font-medium">{t("scheduleExtension.code")}</th>
                <th className="px-4 py-3 font-medium">{t("scheduleExtension.field.task")}</th>
                <th className="px-4 py-3 text-right font-medium">
                  {t("scheduleExtension.field.extraDays")}
                </th>
                <th className="px-4 py-3 font-medium">{t("scheduleExtension.newEnd")}</th>
                <th className="px-4 py-3 font-medium">{t("scheduleExtension.field.cause")}</th>
                <th className="px-4 py-3 font-medium">{t("scheduleExtension.statusLabel")}</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border/70">
              {items.map((item) => (
                <tr
                  key={item.id}
                  className={`cursor-pointer transition-colors hover:bg-workspace/70 ${item.id === selectedId ? "bg-warning-soft" : ""}`}
                  {...rowAction(() => setSelectedId(item.id))}
                >
                  <td className="whitespace-nowrap px-4 py-3">
                    <span className="inline-flex rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-mono text-xs font-medium text-warning-strong">
                      {item.code}
                    </span>
                  </td>
                  <td className="px-4 py-3">
                    <span className="mr-1.5 inline-flex rounded bg-muted px-1.5 py-0.5 font-mono text-[11px] font-medium text-foreground">
                      {item.taskCode}
                    </span>
                    <span className="font-medium text-foreground">{item.taskName}</span>
                  </td>
                  <td className="whitespace-nowrap px-4 py-3 text-right font-mono font-semibold tabular-nums text-warning-strong">
                    +{groupNumber(item.extraDays)}
                  </td>
                  <td className="whitespace-nowrap px-4 py-3 font-mono text-xs tabular-nums">
                    {formatDate(item.newEnd, lang)}
                  </td>
                  <td className="px-4 py-3 text-muted-foreground">
                    {t(`scheduleExtension.cause.${item.cause}`)}
                  </td>
                  <td className="px-4 py-3">
                    <Badge variant="outline" className={STATUS_TONE[item.status]}>
                      {t(`scheduleExtension.status.${item.status}`)}
                    </Badge>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {selected ? (
        <section
          className="space-y-4 rounded-xl border border-border/80 border-t-[3px] border-t-warning/50 bg-card p-5 erp-surface"
          data-testid="schedule-extension-detail"
        >
          <div className="flex flex-wrap items-start justify-between gap-2">
            <div>
              <h2 className="flex flex-wrap items-center gap-2 text-base font-semibold">
                <span className="rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-mono text-xs font-medium text-warning-strong">
                  {selected.code}
                </span>
                <span className="rounded bg-muted px-1.5 py-0.5 font-mono text-xs font-medium text-foreground">
                  {selected.taskCode}
                </span>
                <span>{selected.taskName}</span>
              </h2>
              <p className="mt-1 text-sm text-muted-foreground">{selected.explanation}</p>
            </div>
            <Badge variant="outline" className={STATUS_TONE[selected.status]}>
              {t(`scheduleExtension.status.${selected.status}`)}
            </Badge>
          </div>
          <dl className="grid gap-3 rounded-lg border border-border/60 bg-workspace/40 p-3.5 text-sm sm:grid-cols-2 lg:grid-cols-4">
            <div>
              <dt className="text-muted-foreground">{t("scheduleExtension.requestedBy")}</dt>
              <dd>{selected.requestedByName}</dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("scheduleExtension.currentEnd")}</dt>
              <dd>{formatDate(selected.taskPlannedEnd, lang)}</dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("scheduleExtension.newEnd")}</dt>
              <dd className="font-semibold">
                {formatDate(selected.newEnd, lang)} (+{groupNumber(selected.extraDays)})
              </dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("scheduleExtension.decidedBy")}</dt>
              <dd>
                {selected.decidedAt && selected.approverName
                  ? `${selected.approverName} · ${formatDate(selected.decidedAt, lang)}`
                  : "—"}
              </dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("scheduleExtension.field.cause")}</dt>
              <dd>{t(`scheduleExtension.cause.${selected.cause}`)}</dd>
            </div>
            <div className="sm:col-span-2 lg:col-span-4">
              <dt className="text-muted-foreground">{t("scheduleExtension.evidence")}</dt>
              <dd>
                {selected.evidenceFiles.length === 0 ? (
                  "—"
                ) : (
                  <ul className="space-y-1">
                    {selected.evidenceFiles.map((file) => (
                      <li key={file.id} className="flex items-center gap-2">
                        <span className="min-w-0 break-all">{file.fileName}</span>
                        <AdminFilePreview
                          fileName={file.fileName}
                          fetchFile={async () =>
                            (await scheduleExtensionsApi.evidence(projectId, selected.id, file.id))
                              .data
                          }
                        />
                      </li>
                    ))}
                  </ul>
                )}
              </dd>
            </div>
          </dl>
          {selected.exceedsContractEnd && selected.contractEndDate ? (
            <p
              role="status"
              className="rounded-md border border-warning/40 bg-warning-soft p-2 text-sm text-warning-strong"
            >
              {t("scheduleExtension.exceedsContract", {
                date: formatDate(selected.contractEndDate, lang),
              })}
            </p>
          ) : null}
          {selected.status === "Returned" && selected.decisionNote ? (
            <p className="rounded-md border border-destructive/30 bg-destructive/5 p-2 text-sm">
              {t("scheduleExtension.returnedBecause", { reason: selected.decisionNote })}
            </p>
          ) : null}
          {selected.status === "Approved" ? (
            <p className="rounded-md border border-success/30 bg-success-soft p-2 text-sm text-success-strong">
              {t("scheduleExtension.approvedResult")}
            </p>
          ) : null}
          <div className="flex flex-wrap gap-2">
            {(selected.status === "Draft" || selected.status === "Returned") && canCreate ? (
              <>
                <Button
                  variant="outline"
                  disabled={busy || selected.requestedByUserId !== userId}
                  onClick={() => setEditing(selected)}
                >
                  {t("common.edit")}
                </Button>
                <Button
                  disabled={busy || selected.requestedByUserId !== userId}
                  onClick={() =>
                    void run(
                      () =>
                        scheduleExtensionsApi.submit(projectId, selected.id, selected.rowVersion),
                      t("scheduleExtension.submitted"),
                    )
                  }
                >
                  {t("scheduleExtension.submit")}
                </Button>
                {selected.requestedByUserId !== userId && <BlockedNote reason="notCreator" />}
              </>
            ) : null}
            {selected.status === "Submitted" && canApprove ? (
              <>
                <OnBehalfBadge name={decideOnBehalfOf} />
                <Button
                  disabled={busy || !!decideBlocked}
                  onClick={() => setDeciding({ approved: true })}
                >
                  {t("scheduleExtension.approve")}
                </Button>
                <Button
                  variant="outline"
                  disabled={busy || !!decideBlocked}
                  onClick={() => setDeciding({ approved: false })}
                >
                  {t("scheduleExtension.return")}
                </Button>
                {decideBlocked === "ownRecord" && <BlockedNote reason="ownRecord" />}
              </>
            ) : null}
            {selected.status === "Submitted" &&
            selected.approverUserId !== userId &&
            decideOnBehalfOf === null ? (
              <p className="text-sm text-muted-foreground">
                {t("scheduleExtension.waitPm", { name: selected.approverName ?? "" })}
              </p>
            ) : null}
          </div>
          <DelegatedDecisionHistory
            source="ScheduleExtension"
            recordId={selected.id}
            version={selected.rowVersion}
            className="mt-3"
          />
        </section>
      ) : null}

      <Dialog
        open={deciding !== null}
        onOpenChange={(open) => {
          if (!open) {
            setDeciding(null);
            setNote("");
          }
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {t(deciding?.approved ? "scheduleExtension.approve" : "scheduleExtension.return")}
            </DialogTitle>
          </DialogHeader>
          {deciding?.approved ? (
            <p className="text-sm text-muted-foreground">{t("scheduleExtension.approveHint")}</p>
          ) : null}
          <div className="space-y-1.5">
            <Label htmlFor="se-note">
              {t(deciding?.approved ? "scheduleExtension.note" : "scheduleExtension.returnReason")}
            </Label>
            <Textarea
              id="se-note"
              value={note}
              maxLength={1000}
              onChange={(e) => setNote(e.target.value)}
            />
          </div>
          {actionError ? (
            <p role="alert" className="text-sm text-danger-strong">
              {actionError}
            </p>
          ) : null}
          <DialogFooter>
            <Button
              disabled={
                busy ||
                !selected ||
                (!deciding?.approved && note.trim().length < MIN_RETURN_NOTE_LENGTH)
              }
              onClick={async () => {
                if (!selected || !deciding) return;
                const ok = await run(
                  () =>
                    scheduleExtensionsApi.decide(
                      projectId,
                      selected.id,
                      deciding.approved,
                      note.trim(),
                      selected.rowVersion,
                    ),
                  t(
                    deciding.approved ? "scheduleExtension.approved" : "scheduleExtension.returned",
                  ),
                );
                if (ok) {
                  setDeciding(null);
                  setNote("");
                }
              }}
            >
              {t("common.confirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {editing && references ? (
        <ScheduleExtensionForm
          projectId={projectId}
          references={references}
          initial={editing === "new" ? null : editing}
          busy={busy}
          error={actionError}
          onClose={() => setEditing(null)}
          onSave={async (draft) => {
            const ok = await run(
              () =>
                editing === "new"
                  ? scheduleExtensionsApi.create(projectId, draft)
                  : scheduleExtensionsApi.update(projectId, editing.id, {
                      ...draft,
                      rowVersion: editing.rowVersion,
                    }),
              t("scheduleExtension.saved"),
            );
            if (ok) setEditing(null);
          }}
        />
      ) : null}
    </div>
  );
}

function ScheduleExtensionForm({
  projectId,
  references,
  initial,
  busy,
  error,
  onClose,
  onSave,
}: {
  projectId: number;
  references: ScheduleExtensionReferences;
  initial: ScheduleExtension | null;
  busy: boolean;
  error: string | null;
  onClose: () => void;
  onSave: (draft: ScheduleExtensionDraft) => void;
}) {
  const { t, lang } = useI18n();
  const [taskId, setTaskId] = useState(initial?.taskId ?? 0);
  const [extraDays, setExtraDays] = useState(initial ? String(initial.extraDays) : "");
  const [cause, setCause] = useState<ScheduleExtensionCause | "">(initial?.cause ?? "");
  const [explanation, setExplanation] = useState(initial?.explanation ?? "");
  const [evidence, setEvidence] = useState<number[]>(initial?.evidenceDocumentIds ?? []);
  const [documents, setDocuments] = useState<ProjectDocumentResponse[] | null>(null);
  const [documentsError, setDocumentsError] = useState<string | null>(null);
  const [localError, setLocalError] = useState<string | null>(null);
  const uiError = useUiError();

  useEffect(() => {
    let active = true;
    adminApi
      .listProjectDocuments(projectId)
      .then(({ data }) => active && setDocuments(data))
      .catch((cause) => active && setDocumentsError(uiError(cause)));
    return () => {
      active = false;
    };
  }, [projectId, uiError]);

  const task = references.tasks.find((x) => x.id === taskId);
  const days = Number(extraDays);
  const newEnd = task && Number.isInteger(days) && days > 0 ? addDays(task.plannedEnd, days) : null;
  const toggleEvidence = (id: number) =>
    setEvidence((rows) => (rows.includes(id) ? rows.filter((x) => x !== id) : [...rows, id]));

  function submit(event: FormEvent) {
    event.preventDefault();
    if (!task || !cause || explanation.trim().length < 10) {
      setLocalError(t("scheduleExtension.validation.required"));
      return;
    }
    if (!Number.isInteger(days) || days < 1 || days > MAX_EXTRA_DAYS) {
      setLocalError(t("scheduleExtension.validation.days", { max: MAX_EXTRA_DAYS }));
      return;
    }
    setLocalError(null);
    onSave({
      constructionTaskId: task.id,
      extraDays: days,
      cause,
      explanation: explanation.trim(),
      evidenceDocumentIds: evidence,
    });
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>
            {t(initial ? "scheduleExtension.edit" : "scheduleExtension.new")}
          </DialogTitle>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4">
          <div className="space-y-1.5">
            <Label htmlFor="se-task">{t("scheduleExtension.field.task")}</Label>
            <Select
              value={taskId > 0 ? String(taskId) : undefined}
              onValueChange={(value) => setTaskId(Number(value))}
            >
              <SelectTrigger id="se-task">
                <SelectValue placeholder={t("scheduleExtension.pickTask")} />
              </SelectTrigger>
              <SelectContent>
                {references.tasks.map((x) => (
                  <SelectItem key={x.id} value={String(x.id)}>
                    {x.code} · {x.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            {references.tasks.length === 0 ? (
              <p className="text-sm text-muted-foreground">{t("scheduleExtension.noTasks")}</p>
            ) : null}
          </div>
          <div className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label htmlFor="se-days">{t("scheduleExtension.field.extraDays")}</Label>
              <Input
                id="se-days"
                type="number"
                inputMode="numeric"
                min={1}
                max={MAX_EXTRA_DAYS}
                value={extraDays}
                onChange={(e) => setExtraDays(e.target.value)}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="se-cause">{t("scheduleExtension.field.cause")}</Label>
              <Select
                value={cause || undefined}
                onValueChange={(value) => setCause(value as ScheduleExtensionCause)}
              >
                <SelectTrigger id="se-cause">
                  <SelectValue placeholder={t("scheduleExtension.pickCause")} />
                </SelectTrigger>
                <SelectContent>
                  {SCHEDULE_EXTENSION_CAUSES.map((x) => (
                    <SelectItem key={x} value={x}>
                      {t(`scheduleExtension.cause.${x}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
          </div>
          {task && newEnd ? (
            <p className="text-sm text-muted-foreground">
              {t("scheduleExtension.preview", {
                from: formatDate(task.plannedEnd, lang),
                to: formatDate(newEnd, lang),
              })}
              {references.contractEndDate && newEnd > references.contractEndDate ? (
                <span className="block text-warning-strong">
                  {t("scheduleExtension.exceedsContract", {
                    date: formatDate(references.contractEndDate, lang),
                  })}
                </span>
              ) : null}
            </p>
          ) : null}
          <div className="space-y-1.5">
            <Label htmlFor="se-explanation">{t("scheduleExtension.field.explanation")}</Label>
            <Textarea
              id="se-explanation"
              value={explanation}
              maxLength={4000}
              onChange={(e) => setExplanation(e.target.value)}
            />
          </div>
          <fieldset className="space-y-2">
            <legend className="text-sm font-medium">{t("scheduleExtension.evidence")}</legend>
            {documentsError ? (
              <p role="alert" className="text-sm text-danger-strong">
                {documentsError}
              </p>
            ) : documents === null ? (
              <p className="text-sm text-muted-foreground">{t("common.loading")}</p>
            ) : documents.length === 0 ? (
              <p className="text-sm text-muted-foreground">{t("scheduleExtension.noDocuments")}</p>
            ) : (
              <ul className="max-h-40 space-y-1 overflow-y-auto rounded-md border p-2">
                {documents.map((doc) => (
                  <li key={doc.id} className="flex items-center gap-2 text-sm">
                    <Checkbox
                      id={`se-doc-${doc.id}`}
                      checked={evidence.includes(doc.id)}
                      onCheckedChange={() => toggleEvidence(doc.id)}
                    />
                    <Label htmlFor={`se-doc-${doc.id}`} className="font-normal">
                      {doc.originalFileName}
                    </Label>
                  </li>
                ))}
              </ul>
            )}
          </fieldset>
          {localError || error ? (
            <p role="alert" className="text-sm text-danger-strong">
              {localError ?? error}
            </p>
          ) : null}
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={busy}>
              {t("common.save")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
