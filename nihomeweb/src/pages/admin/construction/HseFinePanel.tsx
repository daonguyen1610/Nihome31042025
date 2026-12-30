import { useCallback, useEffect, useRef, useState } from "react";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { MoneyInput } from "@/components/ui/money-input";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import {
  formatDate,
  formatDateTime,
  formatMoney,
  getDisplaySettings,
  todayIsoDate,
  toDateTimeLocalValue,
} from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { randomId } from "@/lib/randomId";
import {
  adminApi,
  type HseFine,
  type HseFineAction,
  type HseFineContract,
  type HseViolationResponse,
} from "@/services/adminApi";
import { useAppSelector } from "@/store";
import { HseUpload } from "./HseEvidence";

type FormAction = "propose" | HseFineAction;
type Field =
  | "contract"
  | "penaltyClause"
  | "deductionClause"
  | "maximumAmount"
  | "amount"
  | "approver"
  | "reason"
  | "notifiedOn"
  | "replyDueOn"
  | "bookedOn"
  | "reference"
  | "document";

const FINE_TONES: Record<string, StatusTone> = {
  Proposed: "neutral",
  PendingApproval: "warning",
  Approved: "info",
  Disputed: "danger",
  Collected: "success",
  Cancelled: "neutral",
  Rejected: "danger",
};

const FIELDS: Record<FormAction, Field[]> = {
  propose: ["contract", "penaltyClause", "deductionClause", "maximumAmount", "amount", "document"],
  submit: ["approver"],
  approve: [],
  reject: ["reason"],
  cancel: ["reason"],
  notify: ["notifiedOn", "replyDueOn", "document"],
  consent: ["document"],
  dispute: ["reason"],
  resolve: ["amount", "document"],
  collect: ["amount", "bookedOn", "reference", "document"],
  reverse: ["bookedOn", "reason"],
};

const emptyValues = () => ({
  contractId: "",
  penaltyClause: "",
  deductionClause: "",
  maximumAmount: 0,
  amount: 0,
  approverId: "",
  reason: "",
  bookedOn: todayIsoDate(),
  reference: "",
  rate: getDisplaySettings().usdVndRate,
  notifiedOn: todayIsoDate(),
  replyDueOn: "",
  documentId: "",
});

/** Fines on the subcontractor for one confirmed violation (FR-024a). */
export function HseFinePanel({
  projectId,
  record,
  canManage,
  onRecordChanged,
}: {
  projectId: number;
  record: HseViolationResponse;
  canManage: boolean;
  onRecordChanged: (next: HseViolationResponse) => void;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { has } = usePermissions();
  const onBehalfOf = useOnBehalfDecisions();
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const canConfirm = has(ADMIN_PERMS.constructionHseConfirm);
  const canCollect = has(ADMIN_PERMS.financePaymentsManage);
  const canReverse = has(ADMIN_PERMS.financeCorrectionsReverse);
  const readOnly = !!record.archivedAt || record.status === "Cancelled";
  const [fines, setFines] = useState<HseFine[] | null>(null);
  const proposal = useRef<{ body: string; key: string } | null>(null);
  const [contracts, setContracts] = useState<HseFineContract[]>([]);
  const [approvers, setApprovers] = useState<{ id: number; name: string }[]>([]);
  const [form, setForm] = useState<{
    fine: HseFine | null;
    action: FormAction;
    collection?: HseFine["events"][number];
  } | null>(null);
  const [values, setValues] = useState(emptyValues);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      const { data } = await adminApi.getHseFines(projectId, record.id);
      setFines(data);
      setForm((current) => {
        if (!current?.fine) return current;
        const fine = data.find((item) => item.id === current.fine?.id);
        return fine && fine.status === current.fine.status ? { ...current, fine } : null;
      });
    } catch (cause) {
      setError(uiError(cause));
    }
  }, [projectId, record.id, uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  const open = async (
    fine: HseFine | null,
    action: FormAction,
    collection?: HseFine["events"][number],
  ) => {
    setError(null);
    setValues(emptyValues());
    proposal.current = null;
    setForm({ fine, action, collection });
    setApprovers([]);
    setContracts([]);
    try {
      if (action === "propose")
        setContracts((await adminApi.getHseFineContracts(projectId, record.id)).data);
      if (action === "submit" && fine) {
        const step = (await adminApi.getHseFineCandidates(projectId, record.id, fine.id)).data;
        setApprovers(step.candidates);
      }
    } catch (cause) {
      setError(uiError(cause));
    }
  };

  const save = async () => {
    if (!form) return;
    const { fine, action } = form;
    setBusy(true);
    setError(null);
    try {
      if (!fine) {
        const body = {
          contractId: Number(values.contractId),
          penaltyClause: values.penaltyClause,
          deductionClause: values.deductionClause,
          maximumAmount: values.maximumAmount,
          amount: values.amount,
          evidenceDocumentId: Number(values.documentId),
        };
        const serialized = JSON.stringify(body);
        if (proposal.current?.body !== serialized) {
          proposal.current = { body: serialized, key: randomId() };
        }
        await adminApi.proposeHseFine(projectId, record.id, body, proposal.current.key);
      } else {
        await adminApi.actOnHseFine(projectId, record.id, fine.id, action as HseFineAction, {
          rowVersion: fine.rowVersion,
          collectionId: form.collection?.id,
          bookedOn: FIELDS[action].includes("bookedOn") ? values.bookedOn : undefined,
          reference: action === "collect" ? values.reference.trim() : undefined,
          // A zero rate goes to the server, which refuses it, instead of silently using the default.
          exchangeRateToVnd:
            action === "collect" && fine.currency !== "VND" ? values.rate : undefined,
          approverUserId: values.approverId ? Number(values.approverId) : undefined,
          reason: values.reason || undefined,
          notifiedOn: action === "notify" ? values.notifiedOn : undefined,
          replyDueOn: values.replyDueOn || undefined,
          documentId: values.documentId ? Number(values.documentId) : undefined,
          amount: FIELDS[action].includes("amount") ? values.amount : undefined,
        });
      }
      setForm(null);
      await load();
      // Proposing, disputing and reversing move the violation's row version on.
      onRecordChanged((await adminApi.getHseViolation(projectId, record.id)).data);
    } catch (cause) {
      setError(uiError(cause));
      // Someone else may have moved the fine on; show what it is now.
      await load();
    } finally {
      setBusy(false);
    }
  };

  const canDecide = (fine: HseFine) =>
    has(ADMIN_PERMS.constructionHseFineApprove) &&
    (fine.approverUserId === userId || onBehalfOf("HseFine", fine.id) !== null);

  const actionsFor = (fine: HseFine): HseFineAction[] => {
    const actions: HseFineAction[] = [];
    if (fine.status === "PendingApproval" && canDecide(fine)) actions.push("approve", "reject");
    if (fine.status === "Disputed" && canDecide(fine)) actions.push("resolve");
    if (canCollect && fine.status === "Approved" && fine.available > 0) actions.push("collect");
    if (!canConfirm) return actions;
    if (fine.status === "Proposed" && fine.proposedByUserId === userId) actions.push("submit");
    if (fine.status === "Proposed" || fine.status === "PendingApproval") actions.push("cancel");
    if (fine.status === "Approved" || fine.status === "Collected") {
      if (!fine.notifiedOn || !fine.hasLiveAllocation) actions.push("notify");
      if (fine.notifiedOn && !fine.consentDocumentId) actions.push("consent");
      actions.push("dispute");
    }
    return actions;
  };

  const actionLabel = (action: FormAction, fine: HseFine | null) =>
    action === "notify" && fine?.notifiedOn
      ? t("hse.fine.button.renotify")
      : t(`hse.fine.button.${action}`);

  const set = (patch: Partial<ReturnType<typeof emptyValues>>) =>
    setValues((current) => ({ ...current, ...patch }));
  const fileNames = new Map(record.evidence.map((file) => [file.documentId, file.fileName]));
  const documents = record.evidence.filter((file) => {
    if (file.kind === "Violation") return form?.action === "propose";
    if (file.kind !== "FineDocument") return false;
    return !form?.fine?.events.some(
      (event) =>
        event.documentId === file.documentId &&
        ((form.action === "consent" && event.action === "Notify") ||
          (form.action === "collect" && event.action === "Collect" && !event.reversed)),
    );
  });
  const currency =
    form?.fine?.currency ??
    contracts.find((item) => item.id === Number(values.contractId))?.currency;

  const repeatNotice = form?.action === "notify" && !!form.fine?.notifiedOn;
  const fields: Field[] = form ? FIELDS[form.action] : [];
  const required: Field[] = repeatNotice ? [...fields, "reason"] : fields;
  const collectedOn = form?.collection
    ? (form.collection.bookedOn ?? toDateTimeLocalValue(form.collection.createdAt).slice(0, 10))
    : undefined;
  const today = todayIsoDate();
  const fieldLabel = (field: Field) => {
    if (field === "bookedOn")
      return t(form?.collection ? "cashFlow.field.reversedOn" : "cashFlow.field.receivedOn");
    if (field === "reference") return t("cashFlow.field.reference");
    return t(`hse.fine.field.${field}`);
  };
  const missing = required.find((field) => {
    if (field === "bookedOn")
      return !values.bookedOn || values.bookedOn > today || values.bookedOn < (collectedOn ?? "");
    if (field === "contract") return !values.contractId;
    if (field === "approver") return !values.approverId;
    if (field === "document") return !values.documentId;
    if (field === "reason") return values.reason.trim().length < 3;
    if (field === "maximumAmount") return values.maximumAmount <= 0;
    if (field === "amount") return form?.action !== "resolve" && values.amount <= 0;
    return !values[field].trim();
  });

  const fieldMessage = (field: Field) => {
    if (field === "bookedOn" && collectedOn)
      return t("cashFlow.error.CASH_REVERSAL_DATE_INVALID", {
        from: formatDate(collectedOn, lang),
      });
    if (field === "bookedOn") return t("hse.fine.error.RECEIPT_DATE");
    if (field === "reference") return t("hse.fine.error.RECEIPT_REFERENCE");
    if (field === "reason" && form?.collection)
      return t("cashFlow.error.CASH_REVERSAL_REASON_INVALID");
    if (field === "reason") return t("hse.fine.error.REASON");
    if (field === "contract" && !contracts.length) return t("hse.fine.error.CONTRACT");
    return t("hse.fine.completeField", { field: fieldLabel(field) });
  };

  // A rated foreign receipt shows its own currency; converting it would use today's rate.
  const eventAmount = (event: HseFine["events"][number], currency: string) =>
    currency !== "VND" && event.amount != null && event.exchangeRateToVnd
      ? `${groupNumber(event.amount)} ${currency}`
      : formatMoney(event.amount, currency);
  const bookedLine = (event: HseFine["events"][number], currency: string) => {
    const dateLabel = t(
      event.action === "Reverse" ? "cashFlow.field.reversedOn" : "cashFlow.field.receivedOn",
    );
    return [
      event.bookedOn
        ? `${dateLabel}: ${formatDate(event.bookedOn, lang)}`
        : t("cashFlow.unverified"),
      event.reference,
      currency !== "VND" && event.exchangeRateToVnd
        ? `${t("cashFlow.field.rate")}: ${groupNumber(event.exchangeRateToVnd)}`
        : null,
    ]
      .filter(Boolean)
      .join(" · ");
  };

  // The label and its control share `id`, which the field label check reads.
  const control = (field: Field, id: string) => {
    switch (field) {
      case "contract":
        return (
          <Select value={values.contractId} onValueChange={(contractId) => set({ contractId })}>
            <SelectTrigger id={id}>
              <SelectValue placeholder={t("hse.fine.choose")} />
            </SelectTrigger>
            <SelectContent>
              {contracts.map((contract) => (
                <SelectItem key={contract.id} value={String(contract.id)}>
                  {contract.contractNumber} · {contract.vendorName} · {contract.currency}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        );
      case "approver":
        return (
          <Select value={values.approverId} onValueChange={(approverId) => set({ approverId })}>
            <SelectTrigger id={id}>
              <SelectValue placeholder={t("hse.fine.choose")} />
            </SelectTrigger>
            <SelectContent>
              {approvers.map((person) => (
                <SelectItem key={person.id} value={String(person.id)}>
                  {person.name}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        );
      case "document":
        return (
          <div className="space-y-2">
            <Select value={values.documentId} onValueChange={(documentId) => set({ documentId })}>
              <SelectTrigger id={id}>
                <SelectValue placeholder={t("hse.fine.choose")} />
              </SelectTrigger>
              <SelectContent>
                {documents.map((file) => (
                  <SelectItem key={file.documentId} value={String(file.documentId)}>
                    {file.fileName}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            {!canManage && !values.documentId && (
              <p className="text-sm text-muted-foreground">{t("hse.fine.askUpload")}</p>
            )}
            {canManage && (
              <HseUpload
                projectId={projectId}
                record={record}
                kind="FineDocument"
                multiple={false}
                label={t("hse.fine.upload")}
                onChanged={(next) => {
                  // The file just uploaded is the one the person means to attach.
                  const added = next.evidence.find(
                    (file) => !record.evidence.some((old) => old.documentId === file.documentId),
                  );
                  if (added) set({ documentId: String(added.documentId) });
                  onRecordChanged(next);
                }}
              />
            )}
          </div>
        );
      case "reference":
        return (
          <Input
            id={id}
            maxLength={100}
            aria-describedby={`${id}-hint`}
            value={values.reference}
            onChange={(event) => set({ reference: event.target.value })}
          />
        );
      case "penaltyClause":
      case "deductionClause":
      case "reason":
        return (
          <Textarea
            id={id}
            maxLength={form?.action === "reverse" ? 500 : 2000}
            value={values[field]}
            onChange={(event) => set({ [field]: event.target.value })}
          />
        );
      case "maximumAmount":
      case "amount":
        return (
          <MoneyInput
            id={id}
            decimalScale={2}
            showZero={form?.action === "resolve"}
            value={values[field]}
            onChange={(next) => set({ [field]: next })}
          />
        );
      default:
        return (
          <Input
            id={id}
            type="date"
            min={field === "bookedOn" ? collectedOn : undefined}
            max={field === "bookedOn" ? today : undefined}
            value={values[field]}
            onChange={(event) => set({ [field]: event.target.value })}
          />
        );
    }
  };

  const formView = form && (
    <div className="space-y-3 rounded-md border border-border p-3">
      <h4 className="text-sm font-semibold">{actionLabel(form.action, form.fine)}</h4>
      {form.action === "collect" && form.fine && (
        <p className="text-sm text-muted-foreground">
          {t("hse.fine.collectLimit", {
            amount: formatMoney(form.fine.available, form.fine.currency),
          })}
        </p>
      )}
      {repeatNotice && (
        <p className="text-sm text-muted-foreground">{t("hse.fine.clearsConsent")}</p>
      )}
      {form.collection && form.fine && (
        <div className="break-words text-sm">
          <p>
            {eventAmount(form.collection, form.fine.currency)} ·{" "}
            {fileNames.get(form.collection.documentId!)}
          </p>
          <p className="text-muted-foreground">{bookedLine(form.collection, form.fine.currency)}</p>
        </div>
      )}
      {required.map((field) => {
        const id = `hse-fine-${record.id}-${field}`;
        const label = fieldLabel(field);
        return (
          <div key={field} className="space-y-1.5">
            <Label htmlFor={id}>
              {currency && (field === "maximumAmount" || field === "amount")
                ? t("hse.fine.moneyLabel", { label, currency })
                : label}{" "}
              *
            </Label>
            {control(field, id)}
            {field === "amount" && form.action === "collect" && currency !== "VND" && (
              <div className="space-y-1.5 pt-1.5">
                <Label htmlFor={`${id}-rate`}>{t("cashFlow.field.rate")}</Label>
                <MoneyInput
                  id={`${id}-rate`}
                  decimalScale={6}
                  value={values.rate}
                  onChange={(rate) => set({ rate })}
                />
              </div>
            )}
            {field === "reference" && form?.fine?.events.some((event) => event.reversed) && (
              <p id={`${id}-hint`} className="text-xs text-muted-foreground">
                {t("hse.fine.newReferenceHint")}
              </p>
            )}
            {field === "maximumAmount" && (
              <p className="text-xs text-muted-foreground">{t("hse.fine.maximumHint")}</p>
            )}
          </div>
        );
      })}
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      {missing && !error && (
        <p role="status" className="text-sm text-muted-foreground">
          {fieldMessage(missing)}
        </p>
      )}
      <div className="flex flex-wrap justify-end gap-2">
        <Button type="button" variant="ghost" disabled={busy} onClick={() => setForm(null)}>
          {t("hse.fine.close")}
        </Button>
        <Button type="button" disabled={busy || !!missing} onClick={() => void save()}>
          {busy ? t("common.saving") : actionLabel(form.action, form.fine)}
        </Button>
      </div>
    </div>
  );

  return (
    <section className="min-w-0 space-y-3 border-t border-border pt-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="font-semibold">{t("hse.fine.title")}</h3>
        {canConfirm && !readOnly && !form && (
          <Button type="button" variant="outline" size="sm" onClick={() => open(null, "propose")}>
            {t("hse.fine.button.propose")}
          </Button>
        )}
        {canManage && !readOnly && !form && fines && fines.length > 0 && (
          <HseUpload
            projectId={projectId}
            record={record}
            kind="FineDocument"
            label={t("hse.fine.upload")}
            onChanged={onRecordChanged}
          />
        )}
      </div>
      {readOnly && <p className="text-sm text-muted-foreground">{t("hse.fine.readOnly")}</p>}
      {!readOnly && !canConfirm && (
        <p className="text-sm text-muted-foreground">{t("hse.fine.confirmPermission")}</p>
      )}
      {fines?.length === 0 && !form && !error && (
        <p className="text-sm text-muted-foreground">{t("hse.fine.empty")}</p>
      )}
      {form && !form.fine && formView}
      {!form && error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <ul className="divide-y">
        {fines?.map((fine) => (
          <li key={fine.id} className="space-y-2 py-3">
            <div className="flex flex-wrap items-baseline justify-between gap-x-3">
              <p className="font-semibold tabular-nums">
                {formatMoney(fine.resolvedAmount ?? fine.amount, fine.currency)}
              </p>
              <StatusPill tone={FINE_TONES[fine.status] ?? "neutral"}>
                {t(`hse.fine.status.${fine.status}`)}
              </StatusPill>
            </div>
            <p className="break-words text-sm text-muted-foreground">
              {fine.contractNumber}
              {/* Nothing is owed before approval, or on a rejected or cancelled fine. */}
              {["Approved", "Disputed", "Collected"].includes(fine.status) && (
                <>
                  {" "}
                  · {t("hse.fine.received")} {formatMoney(fine.received, fine.currency)} ·{" "}
                  {t(fine.outstanding < 0 ? "hse.fine.toRefund" : "hse.fine.outstanding")}{" "}
                  {formatMoney(Math.abs(fine.outstanding), fine.currency)}
                </>
              )}
            </p>
            {fine.notifiedOn && (
              <p className="text-sm text-muted-foreground">
                {t("hse.fine.field.notifiedOn")}: {formatDate(fine.notifiedOn, lang)} ·{" "}
                {t("hse.fine.field.replyDueOn")}: {formatDate(fine.replyDueOn!, lang)}
              </p>
            )}
            {fine.eligible && fine.available > 0 && (
              <p className="text-sm text-muted-foreground">{t("hse.fine.eligible")}</p>
            )}
            {fine.status === "Approved" && fine.outstanding > 0 && fine.available === 0 && (
              <p className="text-sm text-muted-foreground">{t("hse.fine.held")}</p>
            )}
            {!readOnly && fine.status === "Proposed" && fine.proposedByUserId !== userId && (
              <p className="text-sm text-muted-foreground">{t("hse.fine.proposerOnly")}</p>
            )}
            {!readOnly && fine.status === "PendingApproval" && !canDecide(fine) && (
              <p className="text-sm text-muted-foreground">{t("hse.fine.error.NOT_APPROVER")}</p>
            )}
            {!readOnly && fine.status === "Disputed" && (
              <p className="text-sm text-muted-foreground">{t("hse.fine.disputeHold")}</p>
            )}
            {!readOnly && fine.status === "Approved" && fine.available > 0 && !canCollect && (
              <p className="text-sm text-muted-foreground">{t("hse.fine.financeCollects")}</p>
            )}
            {!readOnly && canConfirm && fine.notifiedOn && fine.hasLiveAllocation && (
              <p className="text-sm text-muted-foreground">{t("hse.fine.error.NOTICE_LOCKED")}</p>
            )}
            <details className="text-sm">
              <summary className="cursor-pointer text-muted-foreground pointer-coarse:min-h-11 pointer-coarse:py-3">
                {t("hse.fine.details")}
              </summary>
              <dl className="mt-2 space-y-1">
                <dt className="text-xs text-muted-foreground">
                  {t("hse.fine.field.penaltyClause")}
                </dt>
                <dd className="break-words">{fine.penaltyClause}</dd>
                <dt className="text-xs text-muted-foreground">
                  {t("hse.fine.field.deductionClause")}
                </dt>
                <dd className="break-words">{fine.deductionClause}</dd>
                <dt className="text-xs text-muted-foreground">
                  {t("hse.fine.field.maximumAmount")}
                </dt>
                <dd>{formatMoney(fine.maximumAmount, fine.currency)}</dd>
              </dl>
              <ol className="mt-2 space-y-3 border-l border-border pl-3">
                {fine.events.map((event) => (
                  <li key={event.id} className="break-words">
                    {t(`hse.fine.event.${event.action}`)}
                    {event.reversed && <strong> · {t("hse.fine.reversed")}</strong>}
                    {event.amount != null && ` · ${eventAmount(event, fine.currency)}`}
                    {(event.action === "Collect" || event.action === "Reverse") && (
                      <span className="block">{bookedLine(event, fine.currency)}</span>
                    )}
                    {event.documentId != null && (
                      <span className="block">{fileNames.get(event.documentId)}</span>
                    )}
                    <span className="block text-xs text-muted-foreground">
                      {formatDateTime(event.createdAt, lang)} · {event.userName}
                      {event.reason ? ` · ${event.reason}` : ""}
                    </span>
                    {event.action === "Collect" &&
                      !event.reversed &&
                      !readOnly &&
                      !form &&
                      (fine.status === "Approved" || fine.status === "Collected") &&
                      (canReverse ? (
                        <Button
                          type="button"
                          size="sm"
                          variant="outline"
                          onClick={() => open(fine, "reverse", event)}
                        >
                          {t("hse.fine.button.reverse")}
                        </Button>
                      ) : (
                        <span className="text-xs text-muted-foreground">
                          {t("hse.fine.reversePermission")}
                        </span>
                      ))}
                  </li>
                ))}
              </ol>
            </details>
            {!readOnly && !form && (
              <div className="flex flex-wrap gap-2">
                {actionsFor(fine).map((action) => (
                  <Button
                    key={action}
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={() => open(fine, action)}
                  >
                    {actionLabel(action, fine)}
                  </Button>
                ))}
              </div>
            )}
            {form?.fine?.id === fine.id && formView}
          </li>
        ))}
      </ul>
    </section>
  );
}
