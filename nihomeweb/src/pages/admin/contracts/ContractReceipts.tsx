import { useEffect, useRef, useState, type FormEvent } from "react";
import { HandCoins } from "lucide-react";
import { PageError } from "@/components/PageState";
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
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { MoneyInput } from "@/components/ui/money-input";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatMoney, todayIsoDate, useDisplaySettings } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { randomId } from "@/lib/randomId";
import { groupNumber } from "@/lib/numberFormat";
import {
  adminApi,
  type ContractPaymentMilestoneResponse,
  type ContractReceiptResponse,
  type ContractResponse,
} from "@/services/adminApi";
import type { useContractReceipts } from "./useContractReceipts";

/** The server accepts receipts on signed sale contracts, and on a cancelled one that already has money. */
const takesReceipts = (contract: ContractResponse, hasHistory: boolean) =>
  ["Signed", "InProgress", "OnHold", "Settled", "Liquidated"].includes(contract.status) ||
  (contract.status === "Cancelled" && hasHistory);

type Action = { kind: "record" } | { kind: "verify" | "reverse"; receipt: ContractReceiptResponse };

const MilestoneReceipts = ({
  contract,
  milestone,
  receipts,
  target,
  onChanged,
}: {
  contract: ContractResponse;
  milestone: ContractPaymentMilestoneResponse;
  receipts: ReturnType<typeof useContractReceipts>;
  target?: string | null;
  onChanged: () => Promise<void>;
}) => {
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const [action, setAction] = useState<Action | null>(null);
  const canRecord = has(ADMIN_PERMS.financePaymentsManage);
  const canReverse = has(ADMIN_PERMS.financeCorrectionsReverse);
  const rows = receipts.items.filter((item) => item.contractPaymentMilestoneId === milestone.id);
  const targetRef = useRef<HTMLElement>(null);
  const hasTarget = rows.some(
    (row) => target === `receipt-${row.id}` || (row.reversedOn && target === `reversal-${row.id}`),
  );
  useEffect(() => {
    if (hasTarget) targetRef.current?.focus();
  }, [hasTarget, target]);
  const close = () => setAction(null);

  return (
    <div className="mt-3 space-y-2 border-t pt-3">
      <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
        {milestone.receivedAmount != null && (
          <p className="text-sm tabular-nums">
            {t("cashFlow.receipt.received")}{" "}
            <span className="font-semibold">
              {formatMoney(milestone.receivedAmount, contract.currency)}
            </span>
            {" · "}
            {t("cashFlow.receipt.remaining")}{" "}
            <span className="font-semibold">
              {formatMoney(milestone.remainingAmount, contract.currency)}
            </span>
          </p>
        )}
        {canRecord && takesReceipts(contract, receipts.items.length > 0) && (
          <Button
            size="sm"
            variant="outline"
            data-testid={`record-receipt-${milestone.order}`}
            onClick={() => setAction({ kind: "record" })}
          >
            <HandCoins className="mr-2 h-4 w-4" />
            {t("cashFlow.action.recordReceipt")}
          </Button>
        )}
      </div>
      {receipts.error ? (
        <PageError message={receipts.error} onRetry={() => void receipts.reload()} />
      ) : null}
      {rows.length > 0 && (
        <ul className="divide-y rounded-lg border">
          {rows.map((row) => (
            <li
              key={row.id}
              ref={
                target === `receipt-${row.id}`
                  ? (node) => {
                      targetRef.current = node;
                    }
                  : undefined
              }
              tabIndex={target === `receipt-${row.id}` ? -1 : undefined}
              className="flex scroll-mt-24 flex-col gap-2 p-2.5 focus-visible:outline-ring sm:flex-row sm:items-center sm:justify-between"
            >
              <div className="min-w-0 text-sm">
                <p className="break-words">
                  {formatDate(row.receivedOn, lang)} · {row.reference} ·{" "}
                  <span className="font-semibold tabular-nums">
                    {groupNumber(row.amount)} {row.currency}
                  </span>
                </p>
                {row.note && <p className="break-words text-muted-foreground">{row.note}</p>}
                {row.isUnverified && !row.reversedOn && (
                  <Badge variant="outline">{t("cashFlow.unverified")}</Badge>
                )}
                {row.reversedOn && (
                  <p
                    ref={
                      target === `reversal-${row.id}`
                        ? (node) => {
                            targetRef.current = node;
                          }
                        : undefined
                    }
                    tabIndex={target === `reversal-${row.id}` ? -1 : undefined}
                    className="scroll-mt-24 break-words text-destructive focus-visible:outline-ring"
                  >
                    {t("cashFlow.reversedNote", {
                      date: formatDate(row.reversedOn, lang),
                      reason: row.reversalReason ?? "",
                    })}
                  </p>
                )}
              </div>
              {!row.reversedOn && (
                <div className="flex flex-wrap gap-2">
                  {canRecord && row.isUnverified && (
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() => setAction({ kind: "verify", receipt: row })}
                    >
                      {t("cashFlow.action.verify")}
                    </Button>
                  )}
                  {canReverse && (
                    <Button
                      size="sm"
                      variant="ghost"
                      className="text-destructive hover:text-destructive"
                      onClick={() => setAction({ kind: "reverse", receipt: row })}
                    >
                      {t("cashFlow.action.reverseReceipt")}
                    </Button>
                  )}
                </div>
              )}
            </li>
          ))}
        </ul>
      )}
      {action && (
        <ReceiptDialog
          contract={contract}
          milestone={milestone}
          action={action}
          onClose={close}
          onDone={async () => {
            close();
            await onChanged();
          }}
        />
      )}
    </div>
  );
};

const ReceiptDialog = ({
  contract,
  milestone,
  action,
  onClose,
  onDone,
}: {
  contract: ContractResponse;
  milestone: ContractPaymentMilestoneResponse;
  action: Action;
  onClose: () => void;
  onDone: () => Promise<void>;
}) => {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { usdVndRate } = useDisplaySettings();
  const foreign = contract.currency !== "VND";
  const [amount, setAmount] = useState(milestone.remainingAmount ?? 0);
  const [date, setDate] = useState(todayIsoDate());
  const [rate, setRate] = useState(usdVndRate);
  const [reference, setReference] = useState("");
  const [text, setText] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const receiptKeys = useRef(new Map<string, string>());
  const title =
    action.kind === "record"
      ? "cashFlow.action.recordReceipt"
      : action.kind === "verify"
        ? "cashFlow.action.verify"
        : "cashFlow.action.reverseReceipt";

  const validate = (): string | null => {
    if (action.kind === "record" && !(amount > 0)) return "cashFlow.validation.amount";
    if (action.kind !== "reverse" && !reference.trim()) return "cashFlow.validation.reference";
    if (action.kind !== "verify" && !date) return "cashFlow.validation.date";
    if (action.kind === "reverse" && text.trim().length < 3) return "cashFlow.validation.reason";
    return null;
  };

  const send = () => {
    if (action.kind === "record") {
      const body = {
        contractPaymentMilestoneId: milestone.id,
        amount,
        receivedOn: date,
        reference: reference.trim(),
        exchangeRateToVnd: foreign ? rate : null,
        note: text.trim() || null,
      };
      const payload = JSON.stringify(body);
      const key = receiptKeys.current.get(payload) ?? randomId();
      receiptKeys.current.set(payload, key);
      return adminApi.recordContractReceipt(contract.id, body, key);
    }
    if (action.kind === "verify")
      return adminApi.verifyContractReceipt(contract.id, action.receipt.id, {
        reference: reference.trim(),
        rowVersion: action.receipt.rowVersion,
      });
    return adminApi.reverseContractReceipt(contract.id, action.receipt.id, {
      reversedOn: date,
      reason: text.trim(),
      rowVersion: action.receipt.rowVersion,
    });
  };

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    const invalid = validate();
    if (invalid) return setError(t(invalid));
    setSaving(true);
    setError(null);
    try {
      await send();
      toast({ title: t(`cashFlow.success.${action.kind}`) });
      await onDone();
    } catch (err) {
      setError(uiError(err));
      setSaving(false);
    }
  };

  return (
    <Dialog open onOpenChange={(open) => !open && !saving && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t(title)}</DialogTitle>
          <DialogDescription>
            {contract.contractNumber} · {milestone.name}
          </DialogDescription>
        </DialogHeader>
        <form className="space-y-4" onSubmit={(event) => void submit(event)}>
          {action.kind === "record" && (
            <div className="space-y-1.5">
              <Label htmlFor="receipt-amount">
                {t("cashFlow.field.amount", { currency: contract.currency })} *
              </Label>
              <MoneyInput
                id="receipt-amount"
                decimalScale={2}
                value={amount}
                onChange={setAmount}
              />
            </div>
          )}
          {action.kind !== "verify" && (
            <div className="space-y-1.5">
              <Label htmlFor="receipt-date">
                {t(
                  action.kind === "record"
                    ? "cashFlow.field.receivedOn"
                    : "cashFlow.field.reversedOn",
                )}{" "}
                *
              </Label>
              <Input
                id="receipt-date"
                type="date"
                required
                min={action.kind === "reverse" ? action.receipt.receivedOn : undefined}
                max={todayIsoDate()}
                value={date}
                onChange={(event) => setDate(event.target.value)}
              />
            </div>
          )}
          {action.kind !== "reverse" && (
            <div className="space-y-1.5">
              <Label htmlFor="receipt-reference">{t("cashFlow.field.reference")} *</Label>
              <Input
                id="receipt-reference"
                maxLength={100}
                value={reference}
                onChange={(event) => setReference(event.target.value)}
              />
            </div>
          )}
          {action.kind === "record" && foreign && (
            <div className="space-y-1.5">
              <Label htmlFor="receipt-rate">{t("cashFlow.field.rate")} *</Label>
              <MoneyInput id="receipt-rate" decimalScale={6} value={rate} onChange={setRate} />
            </div>
          )}
          {action.kind !== "verify" && (
            <div className="space-y-1.5">
              <Label htmlFor="receipt-text">
                {t(action.kind === "record" ? "cashFlow.field.note" : "cashFlow.field.reason")}
                {action.kind === "reverse" ? " *" : ""}
              </Label>
              <Textarea
                id="receipt-text"
                maxLength={500}
                value={text}
                onChange={(event) => setText(event.target.value)}
              />
            </div>
          )}
          {error && (
            <p className="text-sm text-destructive" role="alert">
              {error}
            </p>
          )}
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose} disabled={saving}>
              {t("common.cancel")}
            </Button>
            <Button
              type="submit"
              variant={action.kind === "reverse" ? "destructive" : "default"}
              disabled={saving}
            >
              {saving ? t("common.saving") : t(title)}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
};

export default MilestoneReceipts;
