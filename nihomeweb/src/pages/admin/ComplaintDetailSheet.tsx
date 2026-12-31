import { ArchivedBadge } from "@/components/admin/RecordArchive";
import { useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { FileText, Image as ImageIcon, Info } from "lucide-react";
import { PersonChip } from "@/components/admin/PersonChip";
import { StatusPill } from "@/components/admin/StatusPill";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { DelegatedDecisionHistory } from "@/components/admin/DelegatedDecisions";
import { OwnedFileDriveActions } from "@/components/admin/OwnedFileDriveActions";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { Textarea } from "@/components/ui/textarea";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatDateTime } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { ConstructionStatusBadge } from "@/pages/admin/construction/constructionUi";
import type { StatusTone } from "@/pages/admin/construction/constructionStatus";
import {
  complaintTurn,
  complaintsApi,
  type Complaint,
  type ComplaintStatus,
  type ComplaintTurn,
} from "@/services/complaintsApi";
import { taskStatusKey } from "@/pages/admin/work-packages/workPackageFormatting";

export type ComplaintDialog = "create" | "assign" | "resolve" | "close" | "reopen";

type RunAction = (action: () => Promise<{ data: Complaint }>, message: string) => Promise<boolean>;

const STATUS_TONE: Record<ComplaintStatus, StatusTone> = {
  New: "warning",
  Assigned: "info",
  InProgress: "indigo",
  Closed: "success",
};

export function ComplaintStatusPill({ status }: { status: ComplaintStatus }) {
  const { t } = useI18n();
  return (
    <ConstructionStatusBadge tone={STATUS_TONE[status]}>
      {t(`complaints.status.${status}`)}
    </ConstructionStatusBadge>
  );
}

/** Say where the ticket stands and what comes next, in the words of the person looking at it. */
function nextStepText(
  complaint: Complaint,
  turn: ComplaintTurn | null,
  canReopen: boolean,
  t: ReturnType<typeof useI18n>["t"],
) {
  if (complaint.status === "Closed") return canReopen ? t("complaints.next.reopenHint") : null;
  if (complaint.ownTicketHandlerName) {
    return t("complaints.next.ownTicket", { name: complaint.ownTicketHandlerName });
  }
  if (turn) return t(`complaints.turn.${turn}`);
  if (complaint.status === "New") return t("complaints.waitingAssign");
  return complaint.assigneeName
    ? t("complaints.next.handlerWorking", { name: complaint.assigneeName })
    : null;
}

export function ComplaintDetailSheet({
  complaint,
  busy,
  error,
  onOpen,
  onRun,
  onClose,
}: {
  complaint: Complaint | null;
  busy: boolean;
  error: string | null;
  onOpen: (dialog: Exclude<ComplaintDialog, "create">) => void;
  onRun: RunAction;
  onClose: () => void;
}) {
  return (
    // While a save is running the panel stays open, so a second tap or an Esc cannot hide the result.
    <Sheet open={complaint !== null} onOpenChange={(open) => (open || busy ? null : onClose())}>
      <SheetContent className="w-full overflow-y-auto overflow-x-hidden [overflow-wrap:anywhere] sm:max-w-xl">
        {complaint ? (
          <Detail complaint={complaint} busy={busy} error={error} onOpen={onOpen} onRun={onRun} />
        ) : null}
      </SheetContent>
    </Sheet>
  );
}

function Detail({
  complaint,
  busy,
  error,
  onOpen,
  onRun,
}: {
  complaint: Complaint;
  busy: boolean;
  error: string | null;
  onOpen: (dialog: Exclude<ComplaintDialog, "create">) => void;
  onRun: RunAction;
}) {
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const turn = complaintTurn(complaint);
  // Whoever assigns can reopen too, so a ticket is never stuck when its handler is gone.
  const canReopen = complaint.canHandle || has(ADMIN_PERMS.complaintsAssign);
  const message = nextStepText(complaint, turn, canReopen, t);
  const actions = [
    complaint.canAssign && {
      dialog: "assign" as const,
      label: complaint.assigneeUserId ? t("complaints.reassign") : t("complaints.assign"),
      primary: turn === "assign",
    },
    complaint.canHandle &&
      (complaint.status === "Assigned" || complaint.status === "InProgress") && {
        dialog: "resolve" as const,
        label: t("complaints.resolve"),
        primary: turn === "resolve",
      },
    complaint.canHandle &&
      complaint.status === "InProgress" && {
        dialog: "close" as const,
        label: t("complaints.close"),
        primary: true,
      },
    canReopen &&
      complaint.status === "Closed" && {
        dialog: "reopen" as const,
        label: t("complaints.reopen"),
        primary: false,
      },
  ].filter((x): x is NonNullable<typeof x> => Boolean(x));

  return (
    <div className="space-y-5" data-testid="complaint-detail">
      <SheetHeader className="border-b border-border/75 pb-3.5 text-left">
        <SheetTitle className="flex flex-wrap items-center gap-2.5 pr-7">
          <span className="rounded-md border border-border bg-workspace px-2 py-0.5 font-mono text-sm font-semibold tabular-nums text-foreground">
            {complaint.code}
          </span>
          <ComplaintStatusPill status={complaint.status} />
        </SheetTitle>
        <SheetDescription>
          {t(`complaints.kind.${complaint.kind}`)} ·{" "}
          {t("complaints.receivedOnDate", { date: formatDate(complaint.receivedOn, lang) })}
          {complaint.lateEntryDays > 0 ? (
            <StatusPill tone="warning" className="ml-2">
              {t("complaints.lateEntry", { days: complaint.lateEntryDays })}
            </StatusPill>
          ) : null}
        </SheetDescription>
      </SheetHeader>

      {message || actions.length > 0 ? (
        <div
          className={cn(
            "flex flex-wrap items-center justify-between gap-3 rounded-lg p-3",
            turn ? "bg-info-soft" : "bg-muted/50",
          )}
        >
          <p className="flex min-w-0 flex-1 basis-48 items-start gap-2 text-sm">
            <Info className="mt-0.5 h-4 w-4 shrink-0 text-muted-foreground" aria-hidden />
            {message}
          </p>
          <div className="flex min-w-0 flex-wrap gap-2 [&>button]:h-auto [&>button]:min-h-10 [&>button]:max-w-full [&>button]:whitespace-normal">
            {complaint.onBehalfOfName ? (
              <Badge variant="outline" className="max-w-full self-center whitespace-normal">
                {t("complaints.onBehalfOf", { name: complaint.onBehalfOfName })}
              </Badge>
            ) : null}
            {[...actions]
              .sort((a, b) => Number(b.primary) - Number(a.primary))
              .map((action) => (
                <Button
                  key={action.dialog}
                  variant={action.primary ? "default" : "outline"}
                  disabled={busy}
                  onClick={() => onOpen(action.dialog)}
                >
                  {action.label}
                </Button>
              ))}
          </div>
        </div>
      ) : null}

      {error ? (
        <p role="alert" className="rounded-lg bg-danger-soft p-3 text-sm text-danger-strong">
          {error}
        </p>
      ) : null}

      <p className="whitespace-pre-line rounded-lg bg-muted/40 p-4 text-sm">{complaint.content}</p>

      <dl className="grid grid-cols-1 gap-2.5 text-sm sm:grid-cols-2">
        <Fact label={t("complaints.field.customer")} wide>
          {complaint.customerName} <ArchivedBadge archived={complaint.customerArchived} />
        </Fact>
        <Fact label={t("complaints.field.project")} wide>
          <span className="font-mono text-xs text-info-strong">{complaint.projectCode}</span> ·{" "}
          {complaint.projectName}
        </Fact>
        <Fact label={t("complaints.createdBy")}>
          {complaint.createdByName ? <PersonChip name={complaint.createdByName} size="xs" /> : "—"}
        </Fact>
        <Fact label={t("complaints.assignee")}>
          {complaint.assigneeName ? (
            <PersonChip name={complaint.assigneeName} size="xs" />
          ) : (
            <span className="text-muted-foreground">{t("complaints.unassigned")}</span>
          )}
        </Fact>
        {complaint.dueOn ? (
          <Fact label={t("complaints.dueOnLabel")}>
            <span className="flex flex-wrap items-center gap-2">
              {formatDate(complaint.dueOn, lang)}
              {complaint.isOverdue ? (
                <ConstructionStatusBadge tone="warning">
                  {t("complaints.overdue")}
                </ConstructionStatusBadge>
              ) : null}
            </span>
          </Fact>
        ) : null}
      </dl>

      {complaint.files.length > 0 ? (
        <section className="space-y-2">
          <h3 className="text-sm font-semibold">{t("complaints.files")}</h3>
          <ul className="space-y-2">
            {complaint.files.map((file) => (
              <li
                key={file.id}
                className="flex items-center gap-3 rounded-lg border px-3 py-2 text-sm"
              >
                {file.kind === "Photo" ? (
                  <ImageIcon className="h-4 w-4 shrink-0 text-muted-foreground" aria-hidden />
                ) : (
                  <FileText className="h-4 w-4 shrink-0 text-muted-foreground" aria-hidden />
                )}
                <span className="min-w-0 flex-1">
                  <span className="block break-all">{file.fileName}</span>
                  <span className="block text-xs text-muted-foreground">
                    {t(`complaints.fileKind.${file.kind}`)}
                  </span>
                </span>
                <AdminFilePreview
                  fileName={file.fileName}
                  fetchFile={async () => (await complaintsApi.file(complaint.id, file.id)).data}
                />
                <OwnedFileDriveActions
                  projectId={complaint.operationalProjectId}
                  entityType="ProjectComplaint"
                  recordId={complaint.id}
                  fileName={file.fileName}
                />
              </li>
            ))}
          </ul>
        </section>
      ) : null}

      {complaint.resolutionMode ? (
        <section className="space-y-1">
          <h3 className="text-sm font-semibold">{t("complaints.resolutionLabel")}</h3>
          <p className="text-sm text-muted-foreground">
            {t(`complaints.mode.${complaint.resolutionMode}`)}
          </p>
          <p className="whitespace-pre-line text-sm">{complaint.resolutionNote}</p>
        </section>
      ) : null}

      {complaint.status === "Closed" ? (
        <dl className="grid grid-cols-2 gap-x-4 gap-y-3 rounded-lg border p-4 text-sm">
          <Fact label={t("complaints.confirmation")} wide>
            {complaint.customerConfirmationNote
              ? `${complaint.customerConfirmationNote} (${formatDate(complaint.customerConfirmedOn, lang)})`
              : t("complaints.confirmationFile")}
          </Fact>
          <Fact label={t("complaints.conclusion")} wide>
            {complaint.isJustified ? t("complaints.justified") : t("complaints.notJustified")}
          </Fact>
        </dl>
      ) : null}

      {complaint.tasks.length > 0 ? (
        <section className="space-y-2">
          <h3 className="text-sm font-semibold">{t("complaints.tasks")}</h3>
          <ul className="divide-y rounded-lg border">
            {complaint.tasks.map((task) => (
              <li key={task.taskId} className="flex items-center justify-between gap-3 p-3 text-sm">
                <div className="min-w-0">
                  <p className="font-medium">{t(`complaints.taskStep.${task.step}`)}</p>
                  <p className="text-xs text-muted-foreground">
                    {task.assigneeName} ·{" "}
                    {t("complaints.taskDueShort", { date: formatDate(task.plannedEnd, lang) })} ·{" "}
                    {t(taskStatusKey(task.status))}
                  </p>
                </div>
                <Link
                  className="shrink-0 text-sm font-medium text-primary underline-offset-4 hover:underline"
                  to={`/admin/work-packages/${task.workPackageId}?taskId=${task.taskId}`}
                >
                  {t("complaints.taskOpen")}
                </Link>
              </li>
            ))}
          </ul>
        </section>
      ) : null}

      {complaint.improvement ? (
        <ImprovementForm key={complaint.id} complaint={complaint} busy={busy} onRun={onRun} />
      ) : null}

      <section className="space-y-3">
        <h3 className="text-sm font-semibold">{t("complaints.history")}</h3>
        <ol className="space-y-3 border-l pl-4">
          {complaint.events.map((event, index) => (
            <li key={index} className="relative text-sm">
              <span
                className="absolute -left-[21px] top-1.5 h-2 w-2 rounded-full bg-border"
                aria-hidden
              />
              <p className="font-medium">{t(`complaints.status.${event.toStatus}`)}</p>
              <p className="text-xs text-muted-foreground">
                {formatDateTime(event.createdAt, lang)} · {event.actorName}
              </p>
              {event.dueOn && event.dueOn !== complaint.events[index - 1]?.dueOn ? (
                <p className="text-xs text-muted-foreground">
                  {t("complaints.dueOnDate", { date: formatDate(event.dueOn, lang) })}
                </p>
              ) : null}
              {event.note ? <p className="mt-1">{event.note}</p> : null}
            </li>
          ))}
        </ol>
      </section>
      <DelegatedDecisionHistory
        key={complaint.id}
        source="Complaint"
        recordId={complaint.id}
        version={`${complaint.rowVersion}:${complaint.files.length}`}
      />
    </div>
  );
}

function Fact({ label, children, wide }: { label: string; children: ReactNode; wide?: boolean }) {
  return (
    <div className={wide ? "col-span-2" : undefined}>
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="mt-0.5 font-medium">{children}</dd>
    </div>
  );
}

function ImprovementForm({
  complaint,
  busy,
  onRun,
}: {
  complaint: Complaint;
  busy: boolean;
  onRun: RunAction;
}) {
  const { t } = useI18n();
  const improvement = complaint.improvement!;
  const [cause, setCause] = useState(improvement.cause ?? "");
  const [prevention, setPrevention] = useState(improvement.prevention ?? "");
  const [dueOn, setDueOn] = useState(improvement.dueOn ?? "");
  const [effectiveness, setEffectiveness] = useState(improvement.effectivenessNote ?? "");
  const canEdit = improvement.canEdit;
  const save = (done: boolean) =>
    void onRun(
      () =>
        complaintsApi.saveImprovement(complaint.id, {
          cause,
          prevention,
          dueOn: dueOn || null,
          effectivenessNote: effectiveness,
          done,
        }),
      t("complaints.improvementSaved"),
    );
  return (
    <section className="space-y-3 rounded-lg border p-4" data-testid="complaint-improvement">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="text-sm font-semibold">{t("complaints.improvement")}</h3>
        {improvement.doneAt ? (
          <ConstructionStatusBadge tone="success">
            {t("complaints.improvementDone")}
          </ConstructionStatusBadge>
        ) : null}
      </div>
      <p className="text-sm text-muted-foreground">
        {t("complaints.improvementOwner", { name: improvement.ownerName })}
      </p>
      <div className="space-y-1">
        <Label htmlFor="improvement-cause">{t("complaints.cause")}</Label>
        <Textarea
          id="improvement-cause"
          rows={3}
          value={cause}
          disabled={!canEdit}
          maxLength={2000}
          onChange={(e) => setCause(e.target.value)}
        />
      </div>
      <div className="space-y-1">
        <Label htmlFor="improvement-prevention">{t("complaints.prevention")}</Label>
        <Textarea
          id="improvement-prevention"
          rows={3}
          value={prevention}
          disabled={!canEdit}
          maxLength={2000}
          onChange={(e) => setPrevention(e.target.value)}
        />
      </div>
      <div className="space-y-1">
        <Label htmlFor="improvement-effectiveness">{t("complaints.effectiveness")}</Label>
        <Textarea
          id="improvement-effectiveness"
          rows={2}
          value={effectiveness}
          disabled={!canEdit}
          maxLength={2000}
          placeholder={canEdit ? t("complaints.effectivenessHint") : undefined}
          onChange={(e) => setEffectiveness(e.target.value)}
        />
      </div>
      <div className="space-y-1 sm:max-w-56">
        <Label htmlFor="improvement-due">{t("complaints.dueOn")}</Label>
        <Input
          id="improvement-due"
          type="date"
          min={complaint.receivedOn}
          value={dueOn}
          disabled={!canEdit}
          onChange={(e) => setDueOn(e.target.value)}
        />
      </div>
      {canEdit ? (
        <div className="flex flex-wrap gap-2">
          <Button variant="outline" disabled={busy} onClick={() => save(false)}>
            {t("complaints.saveImprovement")}
          </Button>
          {improvement.doneAt ? null : (
            <Button
              disabled={busy || !cause.trim() || !prevention.trim() || !effectiveness.trim()}
              onClick={() => save(true)}
            >
              {t("complaints.markImprovementDone")}
            </Button>
          )}
        </div>
      ) : null}
    </section>
  );
}
