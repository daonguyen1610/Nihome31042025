import { useCallback, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Download, Lock } from "lucide-react";
import { ListPanelFrame } from "@/components/admin/ListLayout";
import { InlineWarning, ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { Textarea } from "@/components/ui/textarea";
import { useApprovalEmailSwitches } from "@/hooks/useApprovalEmailSwitches";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { formatDate, formatDateTime, formatMoney } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { personOption, reachableWhen } from "@/lib/people";
import {
  adminApi,
  type PaymentBatchApproverResponse,
  type PaymentBatchBoardResponse,
  type PaymentBatchItemResponse,
  type PaymentBatchProjectTotalResponse,
  type PaymentBatchResponse,
  type PaymentBatchTotalResponse,
} from "@/services/adminApi";

// Staff read the cut-off to the minute, not to the second.
import { BudgetPosition } from "./BudgetPosition";

const TO_THE_MINUTE: Intl.DateTimeFormatOptions = {
  year: "numeric",
  month: "numeric",
  day: "numeric",
  hour: "2-digit",
  minute: "2-digit",
};

const MIN_REASON_LENGTH = 3;
const REQUEST_EMAIL = "payment-batch.approval-requested";

const DECISION_CLASSES: Record<PaymentBatchItemResponse["decision"], string> = {
  Pending: STATUS_TONE_CLASSES.warning,
  Approved: STATUS_TONE_CLASSES.success,
  Returned: STATUS_TONE_CLASSES.danger,
  Withdrawn: STATUS_TONE_CLASSES.neutral,
};

const BATCH_CLASSES: Record<PaymentBatchResponse["status"], string> = {
  AwaitingApproval: STATUS_TONE_CLASSES.warning,
  AwaitingPayment: STATUS_TONE_CLASSES.info,
  Completed: STATUS_TONE_CLASSES.success,
};

type PayFromBatch = (item: PaymentBatchItemResponse, refresh: () => Promise<void>) => void;

/** Đợt chi tuần (HD-03): the run being collected, then the locked runs; a locked run opens in a dialog. */
export function PaymentBatchPanel({
  onChanged,
  onPay,
}: {
  onChanged: () => void;
  onPay: PayFromBatch;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const [searchParams, setSearchParams] = useSearchParams();
  const openId = Number(searchParams.get("batch")) || null;
  const [board, setBoard] = useState<PaymentBatchBoardResponse | null>(null);
  const [error, setError] = useState("");
  const [submitting, setSubmitting] = useState(false);

  const load = useCallback(async () => {
    try {
      setBoard((await adminApi.getPaymentBatchBoard()).data);
      setError("");
    } catch (reason) {
      setError(uiError(reason));
    }
  }, [uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  const showBatch = (id: number | null) =>
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        next.set("tab", "batches");
        if (id) next.set("batch", String(id));
        else next.delete("batch");
        return next;
      },
      { replace: true },
    );

  const changed = () => {
    void load();
    onChanged();
  };

  if (error) return <PageError message={error} onRetry={() => void load()} />;
  if (!board) return <ListSkeleton rows={4} />;
  const run = board.openRun;

  return (
    <div className="space-y-6">
      <section className="space-y-3 rounded-xl border bg-card p-4" data-testid="payment-run-open">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h2 className="font-semibold">
              {t("finance.batch.open.title", { date: formatDate(run.cutoffDate, lang) })}
            </h2>
            <p className="text-sm text-muted-foreground">
              {t("finance.batch.open.schedule", {
                cutoff: formatDateTime(run.cutoffAt, lang, TO_THE_MINUTE),
                pay: formatDate(run.payDate, lang),
              })}
            </p>
          </div>
          {run.canSubmit && (
            <Button onClick={() => setSubmitting(true)}>
              <Lock className="mr-2 h-4 w-4" />
              {t("finance.batch.submit")}
            </Button>
          )}
        </div>
        {!run.cutoffPassed && (
          <p className="text-sm text-muted-foreground">{t("finance.batch.open.waitCutoff")}</p>
        )}
        {run.laterCount > 0 && (
          <p className="text-sm text-muted-foreground">
            {t("finance.batch.open.later", { count: run.laterCount })}
          </p>
        )}
        {run.blockedByQs.length > 0 && (
          <p className="text-sm text-warning-strong" role="alert">
            {t("finance.batch.open.blocked", { codes: run.blockedByQs.join(", ") })}
          </p>
        )}
        {run.items.length === 0 ? (
          <PageEmpty message={t("finance.batch.open.empty")} />
        ) : (
          <>
            <ul className="divide-y border-y">
              {run.items.map((item) => (
                <li key={item.paymentRequestId} className="p-3">
                  <BatchLine item={item} />
                </li>
              ))}
            </ul>
            <Totals totals={run.totals} projects={run.projectTotals} />
          </>
        )}
      </section>

      <ListPanelFrame toolbar={<h2 className="font-semibold">{t("finance.batch.history")}</h2>}>
        {board.batches.length === 0 ? (
          <div className="p-3">
            <PageEmpty message={t("finance.batch.historyEmpty")} />
          </div>
        ) : (
          <ul className="divide-y">
            {board.batches.map((batch) => (
              <li key={batch.id}>
                <button
                  type="button"
                  className="flex w-full flex-col gap-2 p-3 text-left hover:bg-muted/50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring sm:flex-row sm:items-center sm:justify-between"
                  onClick={() => showBatch(batch.id)}
                >
                  <span>
                    <span className="font-medium">{batch.code}</span>
                    <span className="block text-sm text-muted-foreground">
                      {t("finance.batch.summary", {
                        count: batch.itemCount,
                        pay: formatDate(batch.payDate, lang),
                        approver: batch.approverName,
                      })}
                    </span>
                  </span>
                  <span className="flex flex-wrap items-center gap-3">
                    <span className="font-medium tabular-nums">
                      {batch.totals
                        .map((total) => formatMoney(total.amount, total.currency))
                        .join(" · ")}
                    </span>
                    <Badge variant="outline" className={BATCH_CLASSES[batch.status]}>
                      {t(`finance.batch.status.${batch.status}`)}
                    </Badge>
                  </span>
                </button>
              </li>
            ))}
          </ul>
        )}
      </ListPanelFrame>

      {submitting && (
        <ApproverDialog
          batchId={null}
          onClose={() => setSubmitting(false)}
          onConfirm={async (approverUserId) => {
            const { data } = await adminApi.submitPaymentBatch(run.cutoffDate, approverUserId);
            setSubmitting(false);
            toast({ title: t("finance.batch.done.submit", { code: data.code }) });
            changed();
            showBatch(data.id);
          }}
        />
      )}
      {openId && (
        <BatchDialog
          id={openId}
          onClose={() => showBatch(null)}
          onChanged={changed}
          onPay={onPay}
        />
      )}
    </div>
  );
}

function BatchLine({ item }: { item: PaymentBatchItemResponse }) {
  const { t } = useI18n();
  const [showBudget, setShowBudget] = useState(false);
  const { qs } = item;
  return (
    <div className="flex flex-col gap-1 sm:flex-row sm:items-start sm:justify-between sm:gap-4">
      <div className="min-w-0">
        <p className="break-words font-medium">{item.vendorName}</p>
        <p className="break-words text-sm text-muted-foreground">
          {item.projectCode} · {item.projectName}
        </p>
        <p className="break-words text-xs text-muted-foreground">
          {t("finance.batch.line", {
            code: item.code,
            contract: item.contractNumber,
            invoice: item.supplierInvoiceNumber,
          })}
        </p>
        {/* Loaded on demand: one batch can hold dozens of lines. */}
        <details onToggle={(event) => setShowBudget(event.currentTarget.open)}>
          <summary className="cursor-pointer py-1 text-sm font-medium pointer-coarse:min-h-11">
            {t("budgetPosition.title")}
          </summary>
          {showBudget && <BudgetPosition contractId={item.contractId} />}
        </details>
        {qs && (
          <div className="mt-2 space-y-1.5 text-sm [overflow-wrap:anywhere]">
            <p className="font-medium">
              {qs.code ? t("finance.qs.linked", { code: qs.code }) : t("finance.qs.noBatch")}
            </p>
            {!qs.code && qs.noQsReason && (
              <p className="text-muted-foreground">
                {t("finance.qs.reason", { reason: qs.noQsReason })}
              </p>
            )}
            {qs.pendingCodes.length > 0 && (
              <InlineWarning
                message={t("finance.qs.pending", { codes: qs.pendingCodes.join(", ") })}
              />
            )}
            {qs.otherBasisTotals.map(({ currency, amount }) => (
              <InlineWarning
                key={currency}
                message={t(
                  qs.code ? "finance.qs.countedWithoutBatch" : "finance.qs.countedWithBatch",
                  {
                    amount: formatMoney(amount, currency),
                  },
                )}
              />
            ))}
          </div>
        )}
      </div>
      <p className="font-semibold tabular-nums">{formatMoney(item.amount, item.currency)}</p>
    </div>
  );
}

function Totals({
  totals,
  projects,
}: {
  totals: PaymentBatchTotalResponse[];
  projects: PaymentBatchProjectTotalResponse[];
}) {
  const { t } = useI18n();
  return (
    <dl className="space-y-1 text-sm">
      {projects.map((total) => (
        <div key={`${total.projectCode}-${total.currency}`} className="flex justify-between gap-4">
          <dt className="min-w-0 break-words text-muted-foreground">
            {total.projectCode} · {total.projectName}
          </dt>
          <dd className="tabular-nums">{formatMoney(total.amount, total.currency)}</dd>
        </div>
      ))}
      {totals.map((total) => (
        <div
          key={total.currency}
          className="flex justify-between gap-4 border-t pt-1 font-semibold"
        >
          <dt>{t("finance.batch.total")}</dt>
          <dd className="tabular-nums">{formatMoney(total.amount, total.currency)}</dd>
        </div>
      ))}
    </dl>
  );
}

/** Lists everyone who may decide and picks nobody: the accountant chooses (constitution X). */
function ApproverPicker({
  batchId,
  value,
  onChange,
}: {
  batchId: number | null;
  value: string;
  onChange: (value: string) => void;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const reachable = reachableWhen(useApprovalEmailSwitches()(REQUEST_EMAIL));
  const [people, setPeople] = useState<PaymentBatchApproverResponse[] | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    adminApi
      .listPaymentBatchApprovers(batchId)
      .then(({ data }) => setPeople(data))
      .catch((reason) => {
        setPeople([]);
        setError(uiError(reason));
      });
  }, [batchId, uiError]);

  const noEmail = (people ?? []).filter((person) => !reachable(person));
  return (
    <div className="space-y-1.5">
      <Label htmlFor="batch-approver">{t("finance.batch.approver")} *</Label>
      <SearchableSelect
        id="batch-approver"
        value={value}
        onChange={onChange}
        loading={people === null}
        options={(people ?? []).filter(reachable).map((person) => personOption(person, t))}
        placeholder={t("finance.batch.approver.choose")}
        searchPlaceholder={t("common.search")}
        emptyText={t("finance.batch.approver.none")}
      />
      {people?.length === 0 && !error && (
        <p className="text-sm text-warning-strong">{t("finance.batch.approver.none")}</p>
      )}
      {noEmail.length > 0 && (
        <p className="text-xs text-destructive" role="alert">
          {t("contracts.review.noEmailHidden", {
            names: noEmail.map((person) => person.name).join(", "),
          })}
        </p>
      )}
      {error && (
        <p className="text-sm text-destructive" role="alert">
          {error}
        </p>
      )}
    </div>
  );
}

function ApproverDialog({
  batchId,
  onClose,
  onConfirm,
}: {
  batchId: number | null;
  onClose: () => void;
  onConfirm: (approverUserId: number) => Promise<void>;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const [approverId, setApproverId] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const action = batchId ? "finance.batch.reassign" : "finance.batch.submit";

  const confirm = async () => {
    setBusy(true);
    setError("");
    try {
      await onConfirm(Number(approverId));
    } catch (reason) {
      setError(uiError(reason));
      setBusy(false);
    }
  };

  return (
    <Dialog open onOpenChange={(open) => !open && !busy && onClose()}>
      <DialogContent className="max-w-lg">
        <DialogHeader>
          <DialogTitle>{t(action)}</DialogTitle>
          <DialogDescription>{t(`${action}.hint`)}</DialogDescription>
        </DialogHeader>
        <ApproverPicker batchId={batchId} value={approverId} onChange={setApproverId} />
        {error && (
          <p className="text-sm text-destructive" role="alert">
            {error}
          </p>
        )}
        <DialogFooter>
          <Button variant="outline" onClick={onClose} disabled={busy}>
            {t("common.cancel")}
          </Button>
          <Button onClick={() => void confirm()} disabled={busy || !approverId}>
            {busy ? t("common.saving") : t(action)}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

function BatchDialog({
  id,
  onClose,
  onChanged,
  onPay,
}: {
  id: number;
  onClose: () => void;
  onChanged: () => void;
  onPay: PayFromBatch;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const onBehalfName = useOnBehalfDecisions()("PaymentBatch", id);
  const [batch, setBatch] = useState<PaymentBatchResponse | null>(null);
  const [loadError, setLoadError] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [returning, setReturning] = useState<number | null>(null);
  const [reason, setReason] = useState("");
  const [reassigning, setReassigning] = useState(false);

  const load = useCallback(async () => {
    try {
      setBatch((await adminApi.getPaymentBatch(id)).data);
      setLoadError("");
    } catch (failure) {
      setLoadError(uiError(failure));
    }
  }, [id, uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  const run = async (operation: () => Promise<unknown>, done: string) => {
    setBusy(true);
    setError("");
    try {
      await operation();
      toast({ title: t(done) });
      setReturning(null);
      setReason("");
    } catch (failure) {
      setError(uiError(failure));
    } finally {
      await load();
      onChanged();
      setBusy(false);
    }
  };

  const decide = (item: PaymentBatchItemResponse, approved: boolean) =>
    run(
      () =>
        adminApi.decidePaymentBatchItem(
          id,
          item.id,
          approved,
          item.paymentRowVersion,
          approved ? undefined : reason.trim(),
        ),
      approved ? "finance.batch.done.approve" : "finance.batch.done.return",
    );

  const exportSheet = async () => {
    setError("");
    try {
      saveBlob((await adminApi.exportPaymentBatch(id)).data, `${batch?.code}.xlsx`);
    } catch (failure) {
      setError(uiError(failure));
    }
  };

  return (
    <Dialog open onOpenChange={(open) => !open && !busy && onClose()}>
      <DialogContent className="max-h-[92vh] w-[95vw] max-w-3xl overflow-y-auto">
        <DialogHeader>
          <DialogTitle>{t("finance.batch.title", { code: batch?.code ?? "" })}</DialogTitle>
          <DialogDescription>
            {batch
              ? t("finance.batch.people", {
                  submitter: batch.submittedByName,
                  approver: batch.approverName,
                  pay: formatDate(batch.payDate, lang),
                })
              : ""}
          </DialogDescription>
        </DialogHeader>
        {loadError ? (
          <PageError message={loadError} onRetry={() => void load()} />
        ) : !batch ? (
          <ListSkeleton rows={3} />
        ) : (
          <div className="space-y-4">
            {onBehalfName && (
              <p className="text-sm text-muted-foreground">
                {t("finance.batch.onBehalf", { name: onBehalfName })}
              </p>
            )}
            <ul className="divide-y rounded-lg border" data-testid="payment-batch-items">
              {batch.items.map((item) => (
                <li key={item.id} className="space-y-2 p-3">
                  <BatchLine item={item} />
                  <div className="flex flex-wrap items-center gap-2">
                    <Badge
                      variant="outline"
                      className={
                        item.paymentStatus === "Superseded"
                          ? STATUS_TONE_CLASSES.neutral
                          : DECISION_CLASSES[item.decision]
                      }
                    >
                      {["Paid", "Reversed", "Cancelled", "Superseded"].includes(item.paymentStatus)
                        ? t(`finance.status.${item.paymentStatus}`)
                        : t(`finance.batch.decision.${item.decision}`)}
                    </Badge>
                    {item.decisionReason && (
                      <span className="text-sm text-muted-foreground">{item.decisionReason}</span>
                    )}
                    <span className="ml-auto flex flex-wrap gap-2">
                      {item.canDecide && returning !== item.id && (
                        <>
                          <Button
                            size="sm"
                            variant="outline"
                            disabled={busy}
                            onClick={() => void decide(item, true)}
                          >
                            {t("finance.batch.approve")}
                          </Button>
                          <Button
                            size="sm"
                            variant="outline"
                            disabled={busy}
                            onClick={() => {
                              setReturning(item.id);
                              setReason("");
                            }}
                          >
                            {t("finance.batch.return")}
                          </Button>
                        </>
                      )}
                      {item.canPay && (
                        <Button
                          size="sm"
                          variant="outline"
                          disabled={busy}
                          onClick={() => onPay(item, load)}
                        >
                          {t("finance.action.pay")}
                        </Button>
                      )}
                    </span>
                  </div>
                  {returning === item.id && (
                    <div className="space-y-2">
                      <Label htmlFor="batch-return-reason">
                        {t("finance.batch.returnReason")} *
                      </Label>
                      <Textarea
                        id="batch-return-reason"
                        maxLength={2000}
                        value={reason}
                        onChange={(event) => setReason(event.target.value)}
                      />
                      <div className="flex justify-end gap-2">
                        <Button
                          size="sm"
                          variant="outline"
                          disabled={busy}
                          onClick={() => setReturning(null)}
                        >
                          {t("common.cancel")}
                        </Button>
                        <Button
                          size="sm"
                          variant="destructive"
                          disabled={busy || reason.trim().length < MIN_REASON_LENGTH}
                          onClick={() => void decide(item, false)}
                        >
                          {t("finance.batch.return.confirm")}
                        </Button>
                      </div>
                    </div>
                  )}
                </li>
              ))}
            </ul>
            <Totals totals={batch.totals} projects={batch.projectTotals} />
            {error && (
              <p className="text-sm text-destructive" role="alert">
                {error}
              </p>
            )}
            <DialogFooter className="gap-2">
              {batch.canReassign && (
                <Button variant="outline" disabled={busy} onClick={() => setReassigning(true)}>
                  {t("finance.batch.reassign")}
                </Button>
              )}
              <Button variant="outline" onClick={() => void exportSheet()}>
                <Download className="mr-2 h-4 w-4" />
                {t("finance.batch.export")}
              </Button>
            </DialogFooter>
          </div>
        )}
        {reassigning && batch && (
          <ApproverDialog
            batchId={id}
            onClose={() => setReassigning(false)}
            onConfirm={async (approverUserId) => {
              await adminApi.reassignPaymentBatch(id, approverUserId, batch.rowVersion);
              setReassigning(false);
              toast({ title: t("finance.batch.done.reassign") });
              await load();
              onChanged();
            }}
          />
        )}
      </DialogContent>
    </Dialog>
  );
}
