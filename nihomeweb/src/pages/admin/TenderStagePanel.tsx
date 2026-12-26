import { useApprovalEmailSwitches } from "@/hooks/useApprovalEmailSwitches";
import { useEffect, useState, useMemo } from "react";
import { Link } from "react-router-dom";
import { Check } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { useI18n } from "@/lib/i18n";
import { personOption, reachableWhen } from "@/lib/people";
import { formatDateTime } from "@/lib/displaySettings";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { useAppSelector } from "@/store";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { DelegatedDecisionHistory, OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import {
  adminApi,
  TENDER_STAGES,
  type TenderResponse,
  type TenderStageApproverOptionsResponse,
} from "@/services/adminApi";
import { groupNumber } from "@/lib/numberFormat";

interface Props {
  tender: TenderResponse;
  canManage: boolean;
  onChanged: (tender: TenderResponse) => void;
}

/** Steps that finish on an approval; Result ends with Won/Lost. Submission opens with Cổng 2 (see below). */
const APPROVAL_STAGES = TENDER_STAGES.slice(0, TENDER_STAGES.indexOf("Submission"));

export const needsTenderStageApproval = (tender: TenderResponse) =>
  !["Won", "Lost", "Cancelled"].includes(tender.status) &&
  (APPROVAL_STAGES.includes(tender.stage) ||
    (tender.stage === "Submission" && tender.status === "Preparing" && !tender.gateTwoApprovedAt));

/** One step of the flow; only the current one stands out, the rest read as quiet text. */
function StageStep({
  state,
  marker,
  label,
}: {
  state: "done" | "current" | "next";
  marker: string;
  label: string;
}) {
  const { t } = useI18n();
  return (
    <li
      aria-current={state === "current" ? "step" : undefined}
      className={cn(
        "flex items-start gap-2.5 text-sm",
        state === "current" ? "font-semibold text-foreground" : "text-muted-foreground",
      )}
    >
      <span
        aria-hidden
        className={cn(
          "flex size-5 shrink-0 items-center justify-center rounded-full font-mono text-xs",
          state === "current"
            ? "bg-primary text-primary-foreground"
            : state === "done"
              ? "text-success-strong"
              : "border border-border",
        )}
      >
        {state === "done" ? <Check className="size-4" /> : marker}
      </span>
      <span className="min-w-0 break-words">
        {label}
        <span className={state === "current" ? "block text-xs font-normal" : "sr-only"}>
          {" "}
          {t(`tenders.stage.state.${state}`)}
        </span>
      </span>
    </li>
  );
}

const TenderStagePanel = ({ tender, canManage, onChanged }: Props) => {
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const [returnError, setReturnError] = useState<string | null>(null);
  const uiError = useUiError();
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);
  const [options, setOptions] = useState<TenderStageApproverOptionsResponse | null>(null);
  const [approverId, setApproverId] = useState("");
  const [note, setNote] = useState("");
  const [returnOpen, setReturnOpen] = useState(false);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);

  const currentIndex = TENDER_STAGES.indexOf(tender.stage);
  // Cổng 2: at Nộp thầu the sales manager checks, then the Board approves, before the bid can be submitted.
  const gateTwo = tender.stage === "Submission" && tender.status === "Preparing";
  const gateTwoOpen = gateTwo && !tender.gateTwoApprovedAt;
  const gateStep = tender.gateTwoCheckedAt ? "GateTwoApprove" : "GateTwoCheck";
  const needsApproval = needsTenderStageApproval(tender);
  const pending = tender.stageApproverUserId != null;
  const canRequest = needsApproval && !pending && canManage;
  const onBehalfOf = useOnBehalfDecisions();
  const decideOnBehalfOf = onBehalfOf("TenderStage", tender.id);
  const isApprover =
    needsApproval &&
    pending &&
    (tender.stageApproverUserId === currentUserId || decideOnBehalfOf !== null);

  useEffect(() => {
    if (!canRequest) return;
    let cancelled = false;
    setOptions(null);
    setApproverId("");
    adminApi
      .listTenderStageApprovers(tender.id)
      .then(({ data }) => {
        if (!cancelled) setOptions(data);
      })
      .catch((err) => {
        if (!cancelled)
          toast({ title: t("common.error"), description: uiError(err), variant: "destructive" });
      });
    return () => {
      cancelled = true;
    };
  }, [canRequest, tender.id, tender.stage, tender.gateTwoCheckedAt, t, toast, uiError]);

  const run = async (
    action: () => Promise<{ data: TenderResponse }>,
    done: string,
    onError?: (message: string) => void,
  ) => {
    setBusy(true);
    try {
      const { data } = await action();
      onChanged(data);
      toast({ title: done });
      return true;
    } catch (err) {
      const message = uiError(err);
      if (onError) onError(message);
      else toast({ title: t("common.error"), description: message, variant: "destructive" });
      return false;
    } finally {
      setBusy(false);
    }
  };

  const stageLabel = (stage: string) => t(`tenders.stage.${stage}`);
  const emailRequired = useApprovalEmailSwitches()("tender.stage-requested");
  const reachable = useMemo(() => reachableWhen(emailRequired), [emailRequired]);
  const noEmail = options?.candidates.filter((person) => !reachable(person)) ?? [];
  const roleLabel = options?.stepName ?? "";

  return (
    <section
      aria-labelledby="tender-stage-title"
      data-testid="tender-stage-panel"
      className="rounded-xl border border-border/80 bg-card p-4 md:p-5 erp-surface"
    >
      <h2 id="tender-stage-title" className="text-sm font-semibold tracking-tight text-foreground">
        {t("tenders.stage.title")}
      </h2>
      <div className="mt-3 lg:grid lg:grid-cols-[minmax(0,18rem)_minmax(0,1fr)] lg:gap-6">
        <div>
          <ol className="space-y-2">
            {TENDER_STAGES.map((stage, index) => (
              <StageStep
                key={stage}
                state={index < currentIndex ? "done" : index === currentIndex ? "current" : "next"}
                marker={groupNumber(index + 1)}
                label={stageLabel(stage)}
              />
            ))}
          </ol>

          {gateTwo ? (
            <div className="mt-4 border-t border-border/80 pt-3" data-testid="tender-gate-two">
              <h3 className="text-sm font-semibold text-foreground">
                {t("tenders.stage.gate.title")}
              </h3>
              <ol className="mt-2 space-y-2">
                {(["GateTwoCheck", "GateTwoApprove"] as const).map((step, index) => {
                  const done =
                    step === "GateTwoCheck"
                      ? !!tender.gateTwoCheckedAt
                      : !!tender.gateTwoApprovedAt;
                  return (
                    <StageStep
                      key={step}
                      state={done ? "done" : step === gateStep ? "current" : "next"}
                      marker={groupNumber(index + 1)}
                      label={t(`tenders.stage.${step}`)}
                    />
                  );
                })}
              </ol>
            </div>
          ) : null}
        </div>
        <div className="mt-4 min-w-0 border-t border-border/80 pt-4 lg:mt-0 lg:border-l lg:border-t-0 lg:pl-6 lg:pt-0">
          <DelegatedDecisionHistory
            source="TenderStage"
            recordId={tender.id}
            version={tender.rowVersion}
            className="mb-3"
          />
          <div className="space-y-3 text-sm">
            {tender.status === "Cancelled" ? (
              <p className="text-muted-foreground">{t("tenders.stage.hint.cancelled")}</p>
            ) : pending && needsApproval ? (
              <div className="rounded-lg border border-warning/40 bg-warning-soft p-3 text-warning-strong">
                <p data-testid="tender-stage-pending">
                  {t("tenders.stage.pending", {
                    approver: tender.stageApproverName ?? "—",
                    requester: tender.stageRequestedByName ?? "—",
                    at: tender.stageRequestedAt
                      ? formatDateTime(tender.stageRequestedAt, lang)
                      : "—",
                  })}
                </p>
                {tender.stageRequestNote ? (
                  <p className="mt-1 break-words">
                    {t("tenders.stage.noteLabel")}: {tender.stageRequestNote}
                  </p>
                ) : null}
                {isApprover ? (
                  <div className="mt-3 flex flex-col gap-2 sm:flex-row">
                    <OnBehalfBadge name={decideOnBehalfOf} />
                    <Button
                      disabled={busy}
                      data-testid="tender-stage-approve"
                      onClick={() =>
                        void run(
                          () =>
                            adminApi.decideTenderStage(tender.id, "approve", {
                              rowVersion: tender.rowVersion,
                            }),
                          t("tenders.stage.approved"),
                        )
                      }
                    >
                      {gateTwoOpen
                        ? t("tenders.stage.gate.approve", { step: t(`tenders.stage.${gateStep}`) })
                        : t("tenders.stage.approve", {
                            next: stageLabel(TENDER_STAGES[currentIndex + 1]),
                          })}
                    </Button>
                    <Button
                      variant="outline"
                      disabled={busy}
                      onClick={() => {
                        setReturnError(null);
                        setReturnOpen(true);
                      }}
                    >
                      {t("tenders.stage.return")}
                    </Button>
                  </div>
                ) : null}
              </div>
            ) : canRequest ? (
              options == null ? (
                <p className="text-muted-foreground">{t("common.loading")}</p>
              ) : !options.stepName ? (
                <p className="text-warning-strong">
                  {gateTwoOpen
                    ? t("tenders.stage.gate.noPermissionConfigured", {
                        step: t(`tenders.stage.${gateStep}`),
                      })
                    : t("tenders.stage.noPermissionConfigured", {
                        stage: stageLabel(tender.stage),
                      })}
                </p>
              ) : options.candidates.length === 0 ? (
                <p className="text-warning-strong">
                  {t("tenders.stage.noApproverForSender", { role: roleLabel })}
                </p>
              ) : (
                <div className="grid gap-3 md:grid-cols-2">
                  <p className="text-muted-foreground md:col-span-2">
                    {gateTwoOpen
                      ? t("tenders.stage.gate.requestHint", {
                          step: t(`tenders.stage.${gateStep}`),
                          role: roleLabel,
                        })
                      : t("tenders.stage.requestHint", {
                          stage: stageLabel(tender.stage),
                          next: stageLabel(TENDER_STAGES[currentIndex + 1]),
                          role: roleLabel,
                        })}
                  </p>
                  <div className="space-y-1">
                    <Label htmlFor="tender-stage-approver">{t("tenders.stage.approver")}</Label>
                    <SearchableSelect
                      id="tender-stage-approver"
                      value={approverId}
                      onChange={setApproverId}
                      required
                      placeholder={t("tenders.stage.approverPlaceholder")}
                      data-testid="tender-stage-approver"
                      options={options.candidates
                        .filter(reachable)
                        .map((person) => personOption(person, t))}
                    />
                    {noEmail.length > 0 && (
                      <p role="alert" className="text-xs text-destructive">
                        {t("contracts.review.noEmailHidden", {
                          names: noEmail.map((person) => person.fullName).join(", "),
                        })}
                      </p>
                    )}
                  </div>
                  <div className="space-y-1">
                    <Label htmlFor="tender-stage-note">{t("tenders.stage.noteLabel")}</Label>
                    <Textarea
                      id="tender-stage-note"
                      value={note}
                      maxLength={1000}
                      onChange={(event) => setNote(event.target.value)}
                    />
                  </div>
                  <div className="md:col-span-2">
                    <Button
                      className="w-full sm:w-auto"
                      disabled={busy || !approverId}
                      data-testid="tender-stage-request"
                      onClick={async () => {
                        const ok = await run(
                          () =>
                            adminApi.requestTenderStageApproval(tender.id, {
                              approverUserId: Number(approverId),
                              note: note.trim() || null,
                              rowVersion: tender.rowVersion,
                            }),
                          t("tenders.stage.requested"),
                        );
                        if (ok) setNote("");
                      }}
                    >
                      {t("tenders.stage.request")}
                    </Button>
                    {!approverId ? (
                      <p className="mt-1 text-xs text-muted-foreground">
                        {t("tenders.stage.chooseApproverFirst")}
                      </p>
                    ) : null}
                  </div>
                </div>
              )
            ) : needsApproval ? (
              <p className="text-muted-foreground">{t("tenders.stage.hint.waitingForPreparer")}</p>
            ) : tender.stage === "Submission" && tender.status === "Preparing" ? (
              <p className="text-muted-foreground">{t("tenders.stage.hint.submission")}</p>
            ) : tender.status === "Won" ? (
              <div className="flex flex-col gap-2 sm:flex-row sm:items-center">
                <p className="text-success-strong">{t("tenders.stage.hint.won")}</p>
                {tender.wonOpportunityId && tender.operationalProjectId ? (
                  <Button asChild variant="outline" className="w-full sm:w-auto">
                    <Link
                      to={`/admin/contracts?opportunityId=${tender.wonOpportunityId}&operationalProjectId=${tender.operationalProjectId}&customerId=${tender.customerId}`}
                    >
                      {t("tenders.detail.result.createContract")}
                    </Link>
                  </Button>
                ) : null}
              </div>
            ) : tender.status === "Lost" ? (
              <p className="text-muted-foreground">{t("tenders.stage.hint.lost")}</p>
            ) : (
              <p className="text-muted-foreground">{t("tenders.stage.hint.result")}</p>
            )}
          </div>
        </div>
      </div>

      <Dialog open={returnOpen} onOpenChange={(open) => !busy && setReturnOpen(open)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("tenders.stage.returnTitle")}</DialogTitle>
            <DialogDescription>
              {t("tenders.stage.returnDescription", { stage: stageLabel(tender.stage) })}
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-1">
            <Label htmlFor="tender-stage-return-reason">{t("tenders.stage.returnReason")} *</Label>
            <Textarea
              id="tender-stage-return-reason"
              aria-invalid={!!returnError}
              aria-describedby={returnError ? "tender-stage-return-error" : undefined}
              value={reason}
              maxLength={1000}
              required
              placeholder={t("tenders.stage.returnReasonExample")}
              onChange={(event) => setReason(event.target.value)}
            />
            {returnError && (
              <p id="tender-stage-return-error" role="alert" className="text-sm text-destructive">
                {returnError}
              </p>
            )}
          </div>
          <DialogFooter>
            <Button variant="outline" disabled={busy} onClick={() => setReturnOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              disabled={busy || !reason.trim()}
              onClick={async () => {
                setReturnError(null);
                const ok = await run(
                  () =>
                    adminApi.decideTenderStage(tender.id, "return", {
                      note: reason.trim(),
                      rowVersion: tender.rowVersion,
                    }),
                  t("tenders.stage.returned"),
                  setReturnError,
                );
                if (ok) {
                  setReturnOpen(false);
                  setReason("");
                }
              }}
            >
              {t("tenders.stage.returnConfirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </section>
  );
};

export default TenderStagePanel;
