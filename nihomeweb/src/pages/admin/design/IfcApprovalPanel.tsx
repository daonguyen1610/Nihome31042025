import { useState } from "react";
import {
  CheckCircle2,
  CircleDashed,
  Clock,
  CornerUpLeft,
  Loader2,
  Send,
  TriangleAlert,
  Undo2,
} from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import { useConfirm } from "@/components/ui/confirmation";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { useI18n } from "@/lib/i18n";
import { formatDate } from "@/lib/displaySettings";
import { cn } from "@/lib/utils";
import {
  adminApi,
  type IfcReleaseApprovalChain,
  type IfcReleaseResponse,
} from "@/services/adminApi";

const REASON_MAX = 1000;

const STEP_STATE_STYLE = {
  Approved: "border-success/30 bg-success-soft text-success-strong",
  Current: "border-warning/40 bg-warning-soft text-warning-strong",
  Waiting: "border-border bg-muted/30 text-muted-foreground",
} as const;

interface Props {
  release: IfcReleaseResponse;
  /** Whether the viewer manages the dossier; only they can send a Draft for approval. */
  canSend: boolean;
  /** Called with the packet as the server now holds it, after every send, decision or withdrawal. */
  onChanged: (release: IfcReleaseResponse) => void | Promise<void>;
}

/**
 * Duyệt phát hành of one IFC packet: send it, follow the two steps, decide the step that is
 * the signed-in person's, take it back, and read who did what. Shown in the dossier's packet
 * dialog and on the page the "Chờ tôi duyệt" link opens.
 */
export const IfcApprovalPanel = ({ release, canSend: mayManage, onChanged }: Props) => {
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const confirmAction = useConfirm();
  const onBehalfOf = useOnBehalfDecisions();
  const approval = release.approval;
  const isPending = release.status === "PendingCheck" || release.status === "PendingApproval";
  const onBehalfName = onBehalfOf("IfcRelease", release.id);
  const lastDecision = release.decisions[release.decisions.length - 1];
  const lastReturn =
    release.status === "Draft" && lastDecision?.action === "Return" ? lastDecision : null;
  const isFinalStep =
    approval.steps.length > 0 &&
    approval.steps[approval.steps.length - 1].order === approval.currentStepOrder;

  const [busy, setBusy] = useState(false);
  const [submitOpen, setSubmitOpen] = useState(false);
  const [chain, setChain] = useState<IfcReleaseApprovalChain | null>(null);
  const [chainError, setChainError] = useState<string | null>(null);
  const [chosen, setChosen] = useState<Record<number, string>>({});
  const [submitError, setSubmitError] = useState<string | null>(null);
  const [returnOpen, setReturnOpen] = useState(false);
  const [reason, setReason] = useState("");
  const [returnError, setReturnError] = useState<string | null>(null);

  const done = async (data: IfcReleaseResponse, message: string) => {
    toast({ title: message });
    await onChanged(data);
  };

  const openSubmit = async () => {
    setSubmitOpen(true);
    setChain(null);
    setChainError(null);
    setSubmitError(null);
    setChosen({});
    try {
      const { data } = await adminApi.getIfcReleaseApprovalChain(release.id);
      setChain(data);
      // A step with a single eligible person needs no choosing.
      setChosen(
        Object.fromEntries(
          data.steps
            .filter((s) => s.kind === "Chosen" && !s.skipped && s.candidates.length === 1)
            .map((s) => [s.order, String(s.candidates[0].userId)]),
        ),
      );
    } catch (err) {
      setChainError(uiError(err));
    }
  };

  const chosenSteps = (chain?.steps ?? []).filter((s) => s.kind === "Chosen" && !s.skipped);
  const canSend =
    chain !== null &&
    chain.blockers.length === 0 &&
    chosenSteps.every((s) => chosen[s.order] !== undefined);

  const blockerText = (b: IfcReleaseApprovalChain["blockers"][number]) => {
    const key = `ifcRelease.error.${b.code}`;
    const text = t(key, {
      stepName: b.stepName ?? "",
      personName: b.personName ?? "",
      reason: b.reason ? t(`ifcRelease.error.reason.${b.reason}`) : "",
    });
    return text === key ? b.message : text;
  };

  const submit = async () => {
    setBusy(true);
    setSubmitError(null);
    try {
      const { data } = await adminApi.submitIfcRelease(release.id, {
        rowVersion: release.rowVersion,
        approverUserIds: chosenSteps.map((s) => Number(chosen[s.order])),
      });
      setSubmitOpen(false);
      await done(data, t("ifcRelease.submitted"));
    } catch (err) {
      setSubmitError(uiError(err));
    } finally {
      setBusy(false);
    }
  };

  const approve = async () => {
    const message = (
      isFinalStep ? t("ifcRelease.confirmFinalApprove") : t("ifcRelease.confirmApprove")
    )
      .replace("{code}", release.releaseNumber)
      .replace("{step}", approval.currentStepName ?? "");
    const confirmed = await confirmAction(message, {
      confirmLabel: isFinalStep
        ? t("ifcRelease.action.approveAndRelease")
        : t("ifcRelease.action.approve"),
    });
    if (!confirmed) return;
    setBusy(true);
    try {
      const { data } = await adminApi.approveIfcRelease(release.id, {
        rowVersion: release.rowVersion,
      });
      await done(data, isFinalStep ? t("ifcRelease.released") : t("ifcRelease.approved"));
    } catch (err) {
      toast({ title: t("common.error"), description: uiError(err), variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  const sendBack = async () => {
    setBusy(true);
    setReturnError(null);
    try {
      const { data } = await adminApi.returnIfcRelease(release.id, {
        rowVersion: release.rowVersion,
        reason: reason.trim(),
      });
      setReturnOpen(false);
      setReason("");
      await done(data, t("ifcRelease.returned"));
    } catch (err) {
      setReturnError(uiError(err));
    } finally {
      setBusy(false);
    }
  };

  const withdraw = async () => {
    const confirmed = await confirmAction(
      t("ifcRelease.confirmWithdraw").replace("{code}", release.releaseNumber),
      { confirmLabel: t("ifcRelease.action.withdraw") },
    );
    if (!confirmed) return;
    setBusy(true);
    try {
      const { data } = await adminApi.withdrawIfcRelease(release.id, {
        rowVersion: release.rowVersion,
      });
      await done(data, t("ifcRelease.withdrawn"));
    } catch (err) {
      toast({ title: t("common.error"), description: uiError(err), variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  const waitingBlock = approval.waitingBlock;
  const showSection =
    isPending ||
    (approval.canSubmit && mayManage) ||
    lastReturn !== null ||
    release.decisions.length > 0;
  if (!showSection) return null;

  return (
    <section className="space-y-3" data-testid="ifc-approval-panel">
      <p className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
        {t("ifcRelease.approval.title")}
      </p>

      {lastReturn ? (
        <p
          role="status"
          className="rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-sm text-warning-strong"
          data-testid="ifc-last-return"
        >
          <span className="font-medium">{t("ifcRelease.approval.lastReturn")}: </span>
          {lastReturn.reason}
          {lastReturn.actorName ? ` (${lastReturn.actorName})` : null}
        </p>
      ) : null}

      {isPending ? (
        <>
          <ol className="space-y-1.5" data-testid="ifc-approval-steps">
            {approval.steps.map((step) => (
              <li
                key={step.order}
                className={cn(
                  "flex flex-wrap items-center justify-between gap-2 rounded-md border px-3 py-2 text-sm",
                  STEP_STATE_STYLE[step.state],
                )}
                data-testid={`ifc-approval-step-${step.order}`}
              >
                <span className="flex items-center gap-2">
                  {step.state === "Approved" ? (
                    <CheckCircle2 className="h-4 w-4" aria-hidden />
                  ) : step.state === "Current" ? (
                    <Clock className="h-4 w-4" aria-hidden />
                  ) : (
                    <CircleDashed className="h-4 w-4" aria-hidden />
                  )}
                  <span className="font-medium">
                    {step.order}. {step.name}
                  </span>
                  {step.approverName ? <span>· {step.approverName}</span> : null}
                </span>
                <span className="text-xs">
                  {t(`ifcRelease.approval.state.${step.state}`)}
                  {step.decidedAt ? ` · ${formatDate(step.decidedAt, lang)}` : null}
                </span>
              </li>
            ))}
          </ol>

          <dl className="grid gap-x-4 gap-y-1 text-sm sm:grid-cols-2">
            <div className="flex gap-2">
              <dt className="text-muted-foreground">{t("ifcRelease.approval.submittedBy")}:</dt>
              <dd className="text-foreground">
                {approval.submittedByName ?? "—"}
                {approval.submittedAt ? ` · ${formatDate(approval.submittedAt, lang)}` : null}
              </dd>
            </div>
            <div className="flex gap-2">
              <dt className="text-muted-foreground">{t("ifcRelease.approval.currentApprover")}:</dt>
              <dd className="text-foreground">{approval.currentApproverName ?? "—"}</dd>
            </div>
            {approval.dueAt ? (
              <div className="flex flex-wrap items-center gap-2">
                <dt className="text-muted-foreground">{t("ifcRelease.approval.dueAt")}:</dt>
                <dd className="text-foreground">{formatDate(approval.dueAt, lang)}</dd>
                {approval.isOverdue ? (
                  <Badge
                    variant="outline"
                    className="border-destructive/30 bg-destructive/10 text-destructive"
                    data-testid="ifc-overdue"
                  >
                    {t("ifcRelease.approval.overdue")}
                  </Badge>
                ) : null}
              </div>
            ) : null}
          </dl>

          {waitingBlock ? (
            <p
              role="alert"
              className="flex items-start gap-2 rounded-md border border-destructive/30 bg-destructive/10 px-3 py-2 text-sm text-destructive"
              data-testid="ifc-waiting-block"
            >
              <TriangleAlert className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
              {t(`ifcRelease.waitingBlock.${waitingBlock.reason}`, {
                stepName: waitingBlock.stepName,
                personName: waitingBlock.personName ?? "",
              })}
            </p>
          ) : null}

          <p className="text-xs text-muted-foreground" data-testid="ifc-approval-locked">
            {t("ifcRelease.approval.lockedHint")}
          </p>

          {approval.canDecide || approval.canWithdraw ? (
            <div className="flex flex-wrap items-center gap-2">
              {approval.canDecide ? (
                <>
                  <Button onClick={() => void approve()} disabled={busy} data-testid="ifc-approve">
                    {busy ? <Loader2 className="mr-1 h-4 w-4 animate-spin" /> : null}
                    <CheckCircle2 className="mr-1 h-4 w-4" aria-hidden />
                    {isFinalStep
                      ? t("ifcRelease.action.approveAndRelease")
                      : t("ifcRelease.action.approve")}
                  </Button>
                  <Button
                    variant="outline"
                    onClick={() => setReturnOpen(true)}
                    disabled={busy}
                    data-testid="ifc-return"
                  >
                    <CornerUpLeft className="mr-1 h-4 w-4" aria-hidden />
                    {t("ifcRelease.action.return")}
                  </Button>
                  <OnBehalfBadge name={onBehalfName} />
                </>
              ) : null}
              {approval.canWithdraw ? (
                <Button
                  variant="outline"
                  onClick={() => void withdraw()}
                  disabled={busy}
                  data-testid="ifc-withdraw"
                >
                  <Undo2 className="mr-1 h-4 w-4" aria-hidden />
                  {t("ifcRelease.action.withdraw")}
                </Button>
              ) : null}
            </div>
          ) : null}
        </>
      ) : null}

      {release.status === "Draft" && approval.canSubmit && mayManage ? (
        <Button onClick={() => void openSubmit()} disabled={busy} data-testid="ifc-submit">
          <Send className="mr-1 h-4 w-4" aria-hidden />
          {t("ifcRelease.action.submit")}
        </Button>
      ) : null}

      {release.decisions.length > 0 ? (
        <div data-testid="ifc-history">
          <p className="mb-1 text-xs font-medium text-muted-foreground">
            {t("ifcRelease.history.title")}
          </p>
          <ul className="divide-y divide-border rounded-md border border-border text-sm">
            {release.decisions.map((d, index) => (
              <li key={`${d.at}-${index}`} className="space-y-0.5 px-3 py-2">
                <p className="flex flex-wrap items-center gap-x-2">
                  <span className="font-medium text-foreground">
                    {t(`ifcRelease.history.action.${d.action}`)}
                    {d.stepName ? ` · ${d.stepName}` : null}
                  </span>
                  <span className="text-muted-foreground">
                    {d.actorName ?? "—"} · {formatDate(d.at, lang)}
                  </span>
                  {d.onBehalfOfName ? <OnBehalfBadge name={d.onBehalfOfName} /> : null}
                </p>
                {d.reason ? (
                  <p className="text-muted-foreground">
                    {t("ifcRelease.history.reason", { reason: d.reason })}
                  </p>
                ) : null}
              </li>
            ))}
          </ul>
        </div>
      ) : null}

      <Dialog open={submitOpen} onOpenChange={(open) => (!busy ? setSubmitOpen(open) : undefined)}>
        <DialogContent className="max-w-lg" data-testid="ifc-submit-dialog">
          <DialogHeader>
            <DialogTitle>
              {t("ifcRelease.submit.title", { code: release.releaseNumber })}
            </DialogTitle>
            <DialogDescription>{t("ifcRelease.submit.hint")}</DialogDescription>
          </DialogHeader>

          {chainError ? (
            <p role="alert" className="break-words text-sm text-destructive">
              {chainError}
            </p>
          ) : chain === null ? (
            <p className="flex items-center gap-2 text-sm text-muted-foreground">
              <Loader2 className="h-4 w-4 animate-spin" aria-hidden /> {t("common.loading")}
            </p>
          ) : (
            <div className="space-y-3">
              {chain.blockers.length > 0 ? (
                <div
                  role="alert"
                  className="space-y-1 rounded-md border border-destructive/30 bg-destructive/10 px-3 py-2 text-sm text-destructive"
                  data-testid="ifc-submit-blockers"
                >
                  <p className="font-medium">{t("ifcRelease.submit.blocked")}</p>
                  <ul className="list-disc space-y-1 pl-5">
                    {chain.blockers.map((b, index) => (
                      <li key={`${b.code}-${index}`}>{blockerText(b)}</li>
                    ))}
                  </ul>
                </div>
              ) : null}

              <ol className="space-y-2">
                {chain.steps.map((step) => (
                  <li
                    key={step.order}
                    className="space-y-1.5 rounded-md border border-border px-3 py-2"
                    data-testid={`ifc-submit-step-${step.order}`}
                  >
                    <p className="flex flex-wrap items-center justify-between gap-2 text-sm">
                      <span className="font-medium text-foreground">
                        {step.order}. {step.name}
                      </span>
                      <Badge variant="outline">{t(`ifcRelease.kind.${step.kind}`)}</Badge>
                    </p>
                    {step.skipped ? (
                      <p className="text-xs text-muted-foreground">
                        {t("ifcRelease.submit.skipped")}
                      </p>
                    ) : step.kind === "Chosen" ? (
                      step.candidates.length === 0 ? (
                        <p className="text-xs text-destructive">
                          {t("ifcRelease.submit.noCandidates")}
                        </p>
                      ) : (
                        <div className="space-y-1">
                          <Label htmlFor={`ifc-approver-${step.order}`}>
                            {t("ifcRelease.submit.chooseApprover")}
                          </Label>
                          <Select
                            value={chosen[step.order] ?? ""}
                            onValueChange={(value) =>
                              setChosen((prev) => ({ ...prev, [step.order]: value }))
                            }
                          >
                            <SelectTrigger
                              id={`ifc-approver-${step.order}`}
                              data-testid={`ifc-submit-approver-${step.order}`}
                            >
                              <SelectValue placeholder={t("ifcRelease.submit.choosePlaceholder")} />
                            </SelectTrigger>
                            <SelectContent>
                              {step.candidates.map((c) => (
                                <SelectItem key={c.userId} value={String(c.userId)}>
                                  {c.name}
                                </SelectItem>
                              ))}
                            </SelectContent>
                          </Select>
                        </div>
                      )
                    ) : (
                      <p className="text-sm text-foreground">{step.approverName ?? "—"}</p>
                    )}
                  </li>
                ))}
              </ol>
            </div>
          )}

          {submitError ? (
            <p role="alert" className="break-words text-sm text-destructive">
              {submitError}
            </p>
          ) : null}
          <DialogFooter>
            <Button variant="outline" onClick={() => setSubmitOpen(false)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              onClick={() => void submit()}
              disabled={busy || !canSend}
              data-testid="ifc-submit-confirm"
            >
              {busy ? <Loader2 className="mr-1 h-4 w-4 animate-spin" /> : null}
              {t("ifcRelease.action.submit")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={returnOpen} onOpenChange={(open) => (!busy ? setReturnOpen(open) : undefined)}>
        <DialogContent className="max-w-lg" data-testid="ifc-return-dialog">
          <DialogHeader>
            <DialogTitle>
              {t("ifcRelease.return.title", { code: release.releaseNumber })}
            </DialogTitle>
          </DialogHeader>
          <div className="space-y-1.5">
            <Label htmlFor="ifc-return-reason">{t("ifcRelease.return.reason")} *</Label>
            <Textarea
              id="ifc-return-reason"
              value={reason}
              maxLength={REASON_MAX}
              rows={4}
              onChange={(e) => setReason(e.target.value)}
              placeholder={t("ifcRelease.return.reasonPlaceholder")}
              data-testid="ifc-return-reason"
            />
          </div>
          {returnError ? (
            <p role="alert" className="break-words text-sm text-destructive">
              {returnError}
            </p>
          ) : null}
          <DialogFooter>
            <Button variant="outline" onClick={() => setReturnOpen(false)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              onClick={() => void sendBack()}
              disabled={busy || reason.trim().length === 0}
              data-testid="ifc-return-confirm"
            >
              {busy ? <Loader2 className="mr-1 h-4 w-4 animate-spin" /> : null}
              {t("ifcRelease.action.return")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </section>
  );
};
