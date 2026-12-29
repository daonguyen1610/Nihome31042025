import { useCallback, useEffect, useState } from "react";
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
import { formatDate, formatDateTime, formatMoney, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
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
  | "document";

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
  collect: ["amount", "document"],
};

const emptyValues = () => ({
  contractId: "",
  penaltyClause: "",
  deductionClause: "",
  maximumAmount: 0,
  amount: 0,
  approverId: "",
  reason: "",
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
  const [fines, setFines] = useState<HseFine[]>([]);
  const [contracts, setContracts] = useState<HseFineContract[]>([]);
  const [approvers, setApprovers] = useState<{ id: number; name: string }[]>([]);
  const [form, setForm] = useState<{ fine: HseFine | null; action: FormAction } | null>(null);
  const [values, setValues] = useState(emptyValues);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setFines((await adminApi.getHseFines(projectId, record.id)).data);
    } catch (cause) {
      setError(uiError(cause));
    }
  }, [projectId, record.id, uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  const open = async (fine: HseFine | null, action: FormAction) => {
    setError(null);
    setValues(emptyValues());
    setForm({ fine, action });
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
        await adminApi.proposeHseFine(projectId, record.id, {
          contractId: Number(values.contractId),
          penaltyClause: values.penaltyClause,
          deductionClause: values.deductionClause,
          maximumAmount: values.maximumAmount,
          amount: values.amount,
          evidenceDocumentId: Number(values.documentId),
        });
      } else {
        await adminApi.actOnHseFine(projectId, record.id, fine.id, action as HseFineAction, {
          rowVersion: fine.rowVersion,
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
    } catch (cause) {
      setError(uiError(cause));
      // Someone else may have moved the fine on; show what it is now.
      await load();
    } finally {
      setBusy(false);
    }
  };

  const actionsFor = (fine: HseFine): HseFineAction[] => {
    const decides =
      has(ADMIN_PERMS.constructionHseFineApprove) &&
      (fine.approverUserId === userId || onBehalfOf("HseFine", fine.id) !== null);
    const actions: HseFineAction[] = [];
    if (fine.status === "PendingApproval" && decides) actions.push("approve", "reject");
    if (fine.status === "Disputed" && decides) actions.push("resolve");
    if (!canConfirm) return actions;
    if (fine.status === "Proposed" && fine.proposedByUserId === userId) actions.push("submit");
    if (fine.status === "Proposed" || fine.status === "PendingApproval") actions.push("cancel");
    if (fine.status === "Approved" || fine.status === "Collected") {
      if (!fine.notifiedOn) actions.push("notify");
      else if (!fine.consentDocumentId) actions.push("consent");
      if (fine.status === "Approved" && fine.available > 0) actions.push("collect");
      actions.push("dispute");
    }
    return actions;
  };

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
          (form.action === "collect" && event.action === "Collect")),
    );
  });
  const currency =
    form?.fine?.currency ??
    contracts.find((item) => item.id === Number(values.contractId))?.currency;

  const ready =
    !!form &&
    FIELDS[form.action].every((field) => {
      if (field === "contract") return !!values.contractId;
      if (field === "penaltyClause") return !!values.penaltyClause.trim();
      if (field === "deductionClause") return !!values.deductionClause.trim();
      if (field === "maximumAmount") return values.maximumAmount > 0;
      if (field === "amount") return form.action === "resolve" || values.amount > 0;
      if (field === "approver") return !!values.approverId;
      if (field === "reason") return values.reason.trim().length >= 3;
      if (field === "document") return !!values.documentId;
      if (field === "replyDueOn") return !!values.replyDueOn;
      return !!values.notifiedOn;
    });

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
            {canManage && (
              <HseUpload
                projectId={projectId}
                record={record}
                kind="FineDocument"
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
      case "penaltyClause":
      case "deductionClause":
      case "reason":
        return (
          <Textarea
            id={id}
            maxLength={2000}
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
            value={values[field]}
            onChange={(event) => set({ [field]: event.target.value })}
          />
        );
    }
  };

  const formView = form && (
    <div className="space-y-3 rounded-md border border-border p-3">
      <h4 className="text-sm font-semibold">{t(`hse.fine.button.${form.action}`)}</h4>
      {FIELDS[form.action].map((field) => {
        const id = `hse-fine-${field}`;
        const label = t(`hse.fine.field.${field}`);
        return (
          <div key={field} className="space-y-1.5">
            <Label htmlFor={id}>
              {currency && (field === "maximumAmount" || field === "amount")
                ? t("hse.fine.moneyLabel", { label, currency })
                : label}{" "}
              *
            </Label>
            {control(field, id)}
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
      <div className="flex justify-end gap-2">
        <Button type="button" variant="ghost" disabled={busy} onClick={() => setForm(null)}>
          {t("hse.fine.close")}
        </Button>
        <Button type="button" disabled={busy || !ready} onClick={() => void save()}>
          {t(`hse.fine.button.${form.action}`)}
        </Button>
      </div>
    </div>
  );

  return (
    <section className="min-w-0 space-y-3 border-t border-border pt-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="font-semibold">{t("hse.fine.title")}</h3>
        {canConfirm && !record.archivedAt && !form && (
          <Button type="button" variant="outline" size="sm" onClick={() => open(null, "propose")}>
            {t("hse.fine.button.propose")}
          </Button>
        )}
      </div>
      {!fines.length && !form && (
        <p className="text-sm text-muted-foreground">{t("hse.fine.empty")}</p>
      )}
      {form && !form.fine && formView}
      {!form && error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <ul className="divide-y">
        {fines.map((fine) => (
          <li key={fine.id} className="space-y-2 py-3">
            <div className="flex flex-wrap items-baseline justify-between gap-x-3">
              <p className="font-semibold tabular-nums">
                {formatMoney(fine.resolvedAmount ?? fine.amount, fine.currency)}
              </p>
              <p className="text-sm font-medium">{t(`hse.fine.status.${fine.status}`)}</p>
            </div>
            <p className="break-words text-sm text-muted-foreground">
              {fine.contractNumber} · {t("hse.fine.received")}{" "}
              {formatMoney(fine.received, fine.currency)} ·{" "}
              {t(fine.outstanding < 0 ? "hse.fine.toRefund" : "hse.fine.outstanding")}{" "}
              {formatMoney(Math.abs(fine.outstanding), fine.currency)}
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
            <details className="text-sm">
              <summary className="cursor-pointer text-muted-foreground">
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
              <ol className="mt-2 space-y-1 border-l border-border pl-3">
                {fine.events.map((event, index) => (
                  <li key={index} className="break-words">
                    {t(`hse.fine.event.${event.action}`)}
                    {event.amount != null && ` · ${formatMoney(event.amount, fine.currency)}`}
                    {event.documentId != null && (
                      <span className="block">{fileNames.get(event.documentId)}</span>
                    )}
                    <span className="block text-xs text-muted-foreground">
                      {formatDateTime(event.createdAt, lang)} · {event.userName}
                      {event.reason ? ` · ${event.reason}` : ""}
                    </span>
                  </li>
                ))}
              </ol>
            </details>
            {!record.archivedAt && !form && (
              <div className="flex flex-wrap gap-2">
                {actionsFor(fine).map((action) => (
                  <Button
                    key={action}
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={() => open(fine, action)}
                  >
                    {t(`hse.fine.button.${action}`)}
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
