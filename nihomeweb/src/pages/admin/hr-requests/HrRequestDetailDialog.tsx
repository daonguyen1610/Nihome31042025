import { useCallback, useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { ReasonDialog } from "@/components/admin/ReasonDialog";
import { PageError, PageLoading } from "@/components/PageState";
import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirmation";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useToast } from "@/hooks/use-toast";
import { extractApiError, isConcurrencyConflict } from "@/lib/apiError";
import { formatDate, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import {
  hrRequestsApi,
  type HrReceiver,
  type HrRequestDetail,
} from "@/services/admin/hrRequestsApi";
import { HR_STATUS_TONE, hrDate, hrSummary } from "./hrRequestText";

type ReasonAction = "Return" | "Reject" | "Cancel";
const REASON_DONE: Record<ReasonAction, string> = {
  Return: "hrRequests.toast.returned",
  Reject: "hrRequests.toast.rejected",
  Cancel: "hrRequests.toast.cancelled",
};
type Prompt = {
  action: ReasonAction;
  approvedLeave: boolean;
  rowVersion: string;
};

export function HrRequestDetailDialog({
  id,
  onClose,
  onChanged,
  onResubmit,
}: {
  id: number;
  onClose: () => void;
  onChanged: () => void;
  onResubmit: (request: HrRequestDetail) => void;
}) {
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const confirm = useConfirm();
  const [request, setRequest] = useState<HrRequestDetail | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [needsDelegation, setNeedsDelegation] = useState(false);
  const [prompt, setPrompt] = useState<Prompt | null>(null);
  const [receivers, setReceivers] = useState<HrReceiver[]>([]);
  const [receiverId, setReceiverId] = useState("");
  const [decisionNumber, setDecisionNumber] = useState("");
  const [decisionDate, setDecisionDate] = useState(todayIsoDate());
  const [busy, setBusy] = useState(false);

  const load = useCallback(() => {
    setLoadError(null);
    hrRequestsApi
      .get(id)
      .then((response) => {
        setRequest(response.data);
        setReceiverId(response.data.handoverUserId ? String(response.data.handoverUserId) : "");
      })
      .catch((err) => setLoadError(extractApiError(err, t("hrRequests.loadError"), t)));
  }, [id, t]);

  useEffect(load, [load]);

  const picksReceiver = request?.actions.needsReceiver || request?.actions.canChangeReceiver;
  const leaverId = request?.requesterUserId;

  useEffect(() => {
    if (!picksReceiver || !leaverId) return;
    hrRequestsApi
      .receivers(leaverId)
      .then((response) => setReceivers(response.data))
      .catch((err) => setError(extractApiError(err, t("hrRequests.loadError"), t)));
  }, [picksReceiver, leaverId, t]);

  const run = async (
    action: () => Promise<{ data: HrRequestDetail }>,
    doneKey: string,
  ): Promise<boolean> => {
    if (busy) return false;
    setBusy(true);
    setError(null);
    setNeedsDelegation(false);
    try {
      const response = await action();
      setRequest(response.data);
      toast({ title: t(doneKey, { code: response.data.code }) });
      onChanged();
      return true;
    } catch (err) {
      const code = (err as { response?: { data?: { code?: string } } }).response?.data?.code;
      setNeedsDelegation(code === "HR_LEAVE_DELEGATION_REQUIRED");
      setError(extractApiError(err, t("hrRequests.saveError"), t));
      // Someone else changed it: show what is saved now and keep the message.
      if (isConcurrencyConflict(err)) load();
      return false;
    } finally {
      setBusy(false);
    }
  };

  const approve = async (current: HrRequestDetail) => {
    if (current.actions.needsReceiver && !receiverId) {
      setError(t("hrRequests.error.receiverRequired"));
      return;
    }
    const confirmed = await confirm(t("hrRequests.confirm.approve", { code: current.code }), {
      confirmLabel: t("hrRequests.action.approve"),
    });
    if (!confirmed) return;
    await run(
      () =>
        hrRequestsApi.decide(current.id, {
          action: "Approve",
          handoverUserId: current.actions.needsReceiver ? Number(receiverId) : null,
          rowVersion: current.rowVersion,
        }),
      "hrRequests.toast.approved",
    );
  };

  const withdraw = async (current: HrRequestDetail) => {
    const confirmed = await confirm(t("hrRequests.confirm.withdraw", { code: current.code }), {
      confirmLabel: t("hrRequests.action.withdraw"),
      destructive: true,
    });
    if (confirmed)
      await run(
        () => hrRequestsApi.withdraw(current.id, current.rowVersion),
        "hrRequests.toast.withdrawn",
      );
  };

  const confirmDrive = async (current: HrRequestDetail) => {
    const confirmed = await confirm(
      t("hrRequests.confirm.drive", { name: current.requesterName }),
      { confirmLabel: t("hrRequests.action.confirmDrive") },
    );
    if (confirmed)
      await run(
        () => hrRequestsApi.confirmDriveRemoved(current.id, current.rowVersion),
        "hrRequests.toast.saved",
      );
  };

  const fact = (label: string, value: string | null | undefined) =>
    value ? (
      <div className="min-w-0">
        <dt className="text-xs text-muted-foreground">{t(label)}</dt>
        <dd className="mt-1 whitespace-pre-wrap text-sm font-medium">{value}</dd>
      </div>
    ) : null;

  const actions = request?.actions;
  const askReason = (action: ReasonAction) => {
    if (!request) return;
    setError(null);
    setPrompt({
      action,
      approvedLeave: request.actions.canCorrectApprovedLeave,
      rowVersion: request.rowVersion,
    });
  };
  const cancelLeave = prompt?.action === "Cancel" && prompt.approvedLeave;

  return (
    <Dialog open onOpenChange={(open) => !open && !busy && onClose()}>
      <DialogContent className="overflow-x-hidden [overflow-wrap:anywhere] sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>
            {request
              ? `${request.code} · ${t(`hrRequests.type.${request.type}`)}`
              : t("hrRequests.title")}
          </DialogTitle>
          <DialogDescription>
            {request ? `${request.requesterName} · ${hrSummary(request, lang, t)}` : ""}
          </DialogDescription>
        </DialogHeader>
        {loadError && <PageError message={loadError} onRetry={load} />}
        {!loadError && !request && <PageLoading />}
        {request && actions && (
          <div className="min-w-0 divide-y divide-border/80">
            {/* What happens next comes first, so nobody scrolls to find it. */}
            <section className="flex flex-col gap-3 pb-4">
              <div className="flex flex-wrap items-center gap-2">
                <span className={`status-pill ${HR_STATUS_TONE[request.status]}`}>
                  {t(`hrRequests.status.${request.status}`)}
                </span>
                {request.currentApproverName && (
                  <span className="text-sm">
                    {t("hrRequests.waitingFor", {
                      step: request.currentStepName ?? "",
                      name: request.currentApproverName,
                    })}
                  </span>
                )}
                {request.accessLockedAt && (
                  <span className="text-sm">
                    {t(
                      request.driveRemovedAt
                        ? "hrRequests.stage.driveRemoved"
                        : "hrRequests.stage.locked",
                    )}
                  </span>
                )}
              </div>
              {request.noEligibleDelegate && (
                <p className="text-sm text-warning-strong">{t("hrRequests.noEligibleDelegate")}</p>
              )}
              {picksReceiver && (
                <div className="space-y-2">
                  <Label htmlFor="hr-receiver">{t("hrRequests.field.receiver")}</Label>
                  <SearchableSelect
                    aria-invalid={error === t("hrRequests.error.receiverRequired") || undefined}
                    aria-describedby={
                      error === t("hrRequests.error.receiverRequired")
                        ? "hr-receiver-error"
                        : undefined
                    }
                    id="hr-receiver"
                    value={receiverId}
                    onChange={(value) => {
                      setReceiverId(value);
                      if (error === t("hrRequests.error.receiverRequired")) setError(null);
                    }}
                    options={receivers.map((person) => ({
                      value: String(person.id),
                      label: person.name,
                      hint: person.departmentLabelKey ? t(person.departmentLabelKey) : undefined,
                    }))}
                    placeholder={t("hrRequests.form.choose")}
                    emptyText={t("hrRequests.noReceiver")}
                  />
                  <AdminFieldError
                    id="hr-receiver-error"
                    message={error === t("hrRequests.error.receiverRequired") ? error : null}
                  />
                </div>
              )}
              {actions.canRecordDecision && (
                <form
                  className="grid grid-cols-1 gap-2 sm:grid-cols-2 sm:items-end"
                  onSubmit={(event) => {
                    event.preventDefault();
                    void run(
                      () =>
                        hrRequestsApi.recordDecision(request.id, {
                          decisionNumber,
                          decisionDate,
                          rowVersion: request.rowVersion,
                        }),
                      "hrRequests.toast.saved",
                    );
                  }}
                >
                  <div className="space-y-1">
                    <Label htmlFor="hr-decision-number">
                      {t("hrRequests.field.decisionNumber")} *
                    </Label>
                    <Input
                      id="hr-decision-number"
                      value={decisionNumber}
                      maxLength={50}
                      required
                      onChange={(event) => setDecisionNumber(event.target.value)}
                    />
                  </div>
                  <div className="space-y-1">
                    <Label htmlFor="hr-decision-date">{t("hrRequests.field.decisionDate")} *</Label>
                    <Input
                      id="hr-decision-date"
                      type="date"
                      value={decisionDate}
                      max={todayIsoDate()}
                      required
                      onChange={(event) => setDecisionDate(event.target.value)}
                    />
                  </div>
                  <Button
                    className="h-auto min-h-9 max-w-full whitespace-normal sm:col-span-2 sm:justify-self-start"
                    variant={actions.canConfirmDrive ? "outline" : "default"}
                    type="submit"
                    disabled={busy}
                  >
                    {t("hrRequests.action.recordDecision")}
                  </Button>
                </form>
              )}
              <div className="flex flex-wrap gap-2 empty:hidden [&>button]:h-auto [&>button]:min-h-9 [&>button]:max-w-full [&>button]:whitespace-normal pointer-coarse:[&>button]:min-h-11">
                {actions.canDecide && (
                  <>
                    <Button disabled={busy} onClick={() => void approve(request)}>
                      {t("hrRequests.action.approve")}
                    </Button>
                    <Button variant="outline" disabled={busy} onClick={() => askReason("Return")}>
                      {t("hrRequests.action.return")}
                    </Button>
                    <Button
                      variant="outline"
                      className="text-destructive"
                      disabled={busy}
                      onClick={() => askReason("Reject")}
                    >
                      {t("hrRequests.action.reject")}
                    </Button>
                  </>
                )}
                {actions.canResubmit && (
                  <Button disabled={busy} onClick={() => onResubmit(request)}>
                    {t("hrRequests.action.resubmit")}
                  </Button>
                )}
                {actions.canWithdraw && (
                  <Button variant="outline" disabled={busy} onClick={() => void withdraw(request)}>
                    {t("hrRequests.action.withdraw")}
                  </Button>
                )}
                {actions.canChangeReceiver && (
                  <Button
                    variant="outline"
                    disabled={busy || !receiverId || Number(receiverId) === request.handoverUserId}
                    onClick={() =>
                      void run(
                        () =>
                          hrRequestsApi.setReceiver(
                            request.id,
                            Number(receiverId),
                            request.rowVersion,
                          ),
                        "hrRequests.toast.saved",
                      )
                    }
                  >
                    {t("hrRequests.action.changeReceiver")}
                  </Button>
                )}
                {actions.canConfirmDrive && (
                  <Button disabled={busy} onClick={() => void confirmDrive(request)}>
                    {t("hrRequests.action.confirmDrive")}
                  </Button>
                )}
                {actions.canCorrectApprovedLeave && (
                  <Button variant="outline" disabled={busy} onClick={() => askReason("Return")}>
                    {t("hrRequests.action.return")}
                  </Button>
                )}
                {(actions.canCancel || actions.canCorrectApprovedLeave) && (
                  <Button
                    variant="ghost"
                    className="text-destructive"
                    disabled={busy}
                    onClick={() => askReason("Cancel")}
                  >
                    {t(
                      actions.canCorrectApprovedLeave
                        ? "hrRequests.action.cancelLeave"
                        : "hrRequests.action.cancel",
                    )}
                  </Button>
                )}
              </div>
              {error && !prompt && error !== t("hrRequests.error.receiverRequired") && (
                <p role="alert" className="text-sm text-destructive">
                  {error}
                </p>
              )}
              {needsDelegation && (
                <Link
                  className="self-start text-sm text-primary underline"
                  to="/admin/approval-delegations"
                >
                  {t("hrRequests.form.createDelegation")}
                </Link>
              )}
            </section>

            <dl className="grid gap-x-6 gap-y-4 py-4 empty:hidden sm:grid-cols-2">
              {fact("hrRequests.field.reason", request.reason)}
              {fact(
                "hrRequests.field.leaveWorkingDays",
                request.leaveWorkingDays == null
                  ? null
                  : t("hrRequests.days", { count: request.leaveWorkingDays }),
              )}
              {fact(
                request.type === "Leave" ? "hrRequests.field.cover" : "hrRequests.field.receiver",
                request.handoverName,
              )}
              {fact(
                "hrRequests.field.noticeDays",
                request.noticeDays === null
                  ? null
                  : t("hrRequests.days", { count: request.noticeDays }),
              )}
              {fact(
                "hrRequests.field.department",
                request.departmentLabelKey ? t(request.departmentLabelKey) : null,
              )}
              {fact(
                "hrRequests.field.recruitReason",
                request.recruitReason
                  ? t(`hrRequests.recruitReason.${request.recruitReason}`)
                  : null,
              )}
              {fact(
                "hrRequests.field.workingTime",
                request.workingTime ? t(`hrRequests.workingTime.${request.workingTime}`) : null,
              )}
              {fact("hrRequests.field.requirements", request.requirements)}
              {fact("hrRequests.field.decisionNumber", request.decisionNumber)}
              {fact(
                "hrRequests.field.decisionDate",
                request.decisionDate ? hrDate(request.decisionDate, lang) : null,
              )}
              {fact("hrRequests.field.driveRemovedBy", request.driveRemovedByName)}
            </dl>

            {(request.openWork.length > 0 ||
              Object.keys(request.openWorkCounts ?? {}).length > 0) && (
              <section className="space-y-2 py-4">
                <h3 className="text-sm font-semibold text-foreground">
                  {t("hrRequests.openWork.title")}
                </h3>
                <ul className="divide-y divide-border">
                  {Object.entries(request.openWorkCounts ?? {}).map(([kind, count]) => (
                    <li key={kind} className="py-2 text-sm first:pt-0 last:pb-0">
                      {t(`hrRequests.openWork.${kind}`)} · {groupNumber(count)}
                    </li>
                  ))}
                  {request.openWork.map((work) => (
                    <li
                      key={`${work.kind}-${work.linkUrl}-${work.code}`}
                      className="py-2 first:pt-0 last:pb-0"
                    >
                      <span className="text-sm text-muted-foreground">
                        {t(`hrRequests.openWork.${work.kind}`)} ·{" "}
                      </span>
                      <Link
                        to={work.linkUrl}
                        className="text-primary underline-offset-2 hover:underline"
                      >
                        {work.code} {work.title}
                      </Link>
                    </li>
                  ))}
                </ul>
              </section>
            )}

            <section className="space-y-2 py-4">
              <h3 className="text-sm font-semibold text-foreground">{t("hrRequests.chain")}</h3>
              <ol className="space-y-2 text-sm">
                {request.steps.map((step) => (
                  <li
                    key={step.order}
                    aria-current={step.state === "Current" ? "step" : undefined}
                    className="flex flex-wrap items-baseline gap-x-2 gap-y-1 text-muted-foreground aria-[current=step]:font-semibold aria-[current=step]:text-foreground"
                  >
                    <span>
                      {step.name}: {step.approverName}
                    </span>
                    <span className="text-muted-foreground">
                      {t(`hrRequests.step.${step.state}`)}
                      {step.decidedAt ? ` · ${formatDate(step.decidedAt, lang)}` : ""}
                    </span>
                  </li>
                ))}
              </ol>
            </section>

            <section className="space-y-2 pt-4">
              <h3 className="text-sm font-semibold text-foreground">{t("hrRequests.history")}</h3>
              <ul className="space-y-1 text-sm">
                {request.events.map((event, index) => (
                  <li key={index} className="break-words">
                    {formatDate(event.at, lang)} · {t(`hrRequests.event.${event.action}`)}
                    {" · "}
                    {event.actorName ?? t("hrRequests.system")}
                    {event.onBehalfOfName &&
                      ` (${t("hrRequests.onBehalfOf", { name: event.onBehalfOfName })})`}
                    {event.note && `: ${event.note}`}
                  </li>
                ))}
              </ul>
            </section>
          </div>
        )}
        {request && (
          <ReasonDialog
            open={prompt !== null}
            title={t(
              cancelLeave
                ? "hrRequests.prompt.CancelLeave"
                : `hrRequests.prompt.${prompt?.action ?? "Return"}`,
              { code: request.code },
            )}
            description={
              <>
                {prompt?.approvedLeave && (
                  <p className="text-sm text-muted-foreground">
                    {t("hrRequests.leaveDelegationsStayActive")}
                  </p>
                )}
                {error && (
                  <p role="alert" className="text-sm text-destructive">
                    {error}
                  </p>
                )}
              </>
            }
            label={t("hrRequests.field.note")}
            confirmLabel={t(
              cancelLeave
                ? "hrRequests.action.cancelLeave"
                : `hrRequests.action.${(prompt?.action ?? "Return").toLowerCase()}`,
            )}
            maxLength={1000}
            onCancel={() => setPrompt(null)}
            onConfirm={async (note) => {
              if (!prompt) return false;
              const saved = await run(
                () =>
                  prompt.approvedLeave
                    ? hrRequestsApi.correctApprovedLeave(
                        request.id,
                        prompt.action === "Cancel" ? "cancel" : "return",
                        note,
                        prompt.rowVersion,
                      )
                    : prompt.action === "Cancel"
                      ? hrRequestsApi.cancel(request.id, note, prompt.rowVersion)
                      : hrRequestsApi.decide(request.id, {
                          action: prompt.action,
                          note,
                          rowVersion: prompt.rowVersion,
                        }),
                REASON_DONE[prompt.action],
              );
              if (saved) setPrompt(null);
              return saved;
            }}
          />
        )}
      </DialogContent>
    </Dialog>
  );
}
