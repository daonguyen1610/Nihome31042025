import { useRef, useState, type ChangeEvent, type ReactNode } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";

import { ListSkeleton, PageError } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { formatDate, formatDateTime, formatNumber, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import {
  loansApi,
  type LoanDetail,
  type LoanDrawdown,
  type LoanHistoryRow,
} from "@/services/admin/financeApi";

import { LoanForm, LoanScheduleForm, type LoanField, type LoanValues } from "./LoanForm";
import { loanBody, useLoanFields } from "./loanFields";

type Mode =
  | { kind: "edit" }
  | { kind: "cancelLoan" }
  | { kind: "settle" }
  | { kind: "drawdown"; drawdownId?: number }
  | { kind: "schedule"; drawdownId: number }
  | { kind: "repay"; drawdownId: number }
  | { kind: "cancelDrawdown"; drawdownId: number }
  | { kind: "reverse"; repaymentId: number }
  | { kind: "removeFile"; fileId: number };

const reasonField: LoanField = { name: "reason", type: "textarea", required: true, maxLength: 500 };

function useMoney() {
  const { lang } = useI18n();
  return (value: number, currency: string) =>
    `${formatNumber(value, lang, { maximumFractionDigits: 2 })} ${currency}`;
}

function Figure({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-xs text-muted-foreground">{label}</dt>
      <dd className="break-words text-sm font-medium">{children}</dd>
    </div>
  );
}

function EditForm({
  detail,
  onSubmit,
  onCancel,
}: {
  detail: LoanDetail;
  onSubmit: (values: LoanValues) => Promise<void>;
  onCancel: () => void;
}) {
  const { t } = useI18n();
  const fields = useLoanFields(true);
  const { loan } = detail;
  return (
    <LoanForm
      fields={fields}
      note={t("loans.reasonNote")}
      initial={{
        number: loan.number,
        lender: loan.lender,
        signedOn: loan.signedOn,
        expiresOn: loan.expiresOn,
        method: loan.method,
        currency: loan.currency,
        amount: loan.amount,
        followerUserId: detail.followerUserId ? String(detail.followerUserId) : "",
        purpose: detail.purpose,
        interestTerms: detail.interestTerms ?? "",
        collateral: detail.collateral ?? "",
        note: detail.note ?? "",
      }}
      submitLabel={t("loans.save")}
      onSubmit={onSubmit}
      onCancel={onCancel}
    />
  );
}

/** Lists what a history entry changed, with the field names users know. */
function HistoryChanges({ entry }: { entry: LoanHistoryRow }) {
  const { t, lang } = useI18n();
  const parse = (json: string | null) =>
    Object.fromEntries(
      Object.entries(json ? (JSON.parse(json) as Record<string, unknown>) : {}).map(
        ([key, value]) => [key[0].toLowerCase() + key.slice(1), value],
      ),
    );
  const show = (key: string, value: unknown, followerName: string | null): string => {
    if (key === "followerUserId" && typeof value === "number") return followerName || "—";
    if (value === null || value === undefined || value === "") return "—";
    if (key === "method") return t(`loans.method.${String(value)}`);
    if (Array.isArray(value))
      return value
        .map(
          (line: { DueOn: string; Principal: number; Interest: number }) =>
            `${formatDate(line.DueOn, lang)}: ${formatNumber(line.Principal, lang)} + ${formatNumber(line.Interest, lang)}`,
        )
        .join("; ");
    if (typeof value === "number") return formatNumber(value, lang);
    const text = String(value);
    return /^\d{4}-\d{2}-\d{2}$/.test(text) ? formatDate(text, lang) : text;
  };
  const before = parse(entry.beforeJson);
  const after = parse(entry.afterJson);
  const differs = (key: string) => JSON.stringify(before[key]) !== JSON.stringify(after[key]);
  // The drawdown or contract number stays, so an entry says what it is about.
  const listed = [...new Set([...Object.keys(before), ...Object.keys(after)])].filter(
    (key) => key === "drawdown" || key === "number" || differs(key),
  );
  return (
    <ul className="text-muted-foreground">
      {listed.map((key) => (
        <li key={key} className="break-words">
          {t(`loans.field.${key}`)}:{" "}
          {key in before && key in after && differs(key)
            ? `${show(key, before[key], entry.beforeFollowerName)} → ${show(key, after[key], entry.afterFollowerName)}`
            : key in after
              ? show(key, after[key], entry.afterFollowerName)
              : show(key, before[key], entry.beforeFollowerName)}
        </li>
      ))}
    </ul>
  );
}

export function LoanDetailDialog({
  loanId,
  onClose,
  onChanged,
}: {
  loanId: number;
  onClose: () => void;
  onChanged: () => void;
}) {
  const { t, lang } = useI18n();
  const money = useMoney();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const queryClient = useQueryClient();
  const [mode, setMode] = useState<(Mode & { detail: LoanDetail }) | null>(null);
  const fileRowVersion = useRef<string>();

  const query = useQuery({
    queryKey: ["loan", loanId],
    queryFn: async () => (await loansApi.get(loanId)).data,
  });
  const history = useQuery({
    queryKey: ["loan-history", loanId],
    queryFn: async () => (await loansApi.history(loanId)).data,
  });

  const refresh = async () => {
    await Promise.all(
      ["loan", "loan-history", "loans", "finance-loan-totals"].map((key) =>
        queryClient.invalidateQueries({ queryKey: [key] }),
      ),
    );
    onChanged();
  };
  const done = async (message = "loans.saved") => {
    toast({ title: t(message) });
    setMode(null);
    await refresh();
  };
  const fail = (failure: unknown) =>
    toast({
      variant: "destructive",
      title: extractApiError(failure, t("loans.error.save"), t),
    });

  const upload = async (event: ChangeEvent<HTMLInputElement>, drawdownId?: number) => {
    const input = event.target;
    const file = input.files?.[0];
    const rowVersion = fileRowVersion.current ?? query.data?.rowVersion;
    fileRowVersion.current = undefined;
    if (!file || !rowVersion) return;
    try {
      await loansApi.addFile(loanId, file, rowVersion, drawdownId);
      await done("loans.fileAdded");
    } catch (failure) {
      fail(failure);
    }
    input.value = "";
  };
  const download = async (fileId: number, name: string) => {
    try {
      saveBlob((await loansApi.file(loanId, fileId)).data, name);
    } catch (failure) {
      fail(failure);
    }
  };

  const detail = query.data;
  const loan = detail?.loan;
  const currency = loan?.currency ?? "VND";
  const active = loan?.status === "Active";
  const canManage = has(ADMIN_PERMS.financeLoansManage) && active;
  const canReverse = has(ADMIN_PERMS.financeCorrectionsReverse);
  const openForm = (action: Mode) => {
    if (detail) setMode({ ...action, detail });
  };

  const renderForm = (current: LoanDetail, editing: Mode) => {
    const rowVersion = current.rowVersion;
    const { currency } = current.loan;
    const back = () => setMode(null);
    const drawdown =
      "drawdownId" in editing
        ? current.drawdowns.find((item) => item.id === editing.drawdownId)
        : undefined;

    switch (editing.kind) {
      case "edit":
        return (
          <EditForm
            detail={current}
            onCancel={back}
            onSubmit={async (values) => {
              await loansApi.update(loanId, { ...loanBody(values), rowVersion });
              await done();
            }}
          />
        );
      case "drawdown":
        return (
          <LoanForm
            fields={[
              {
                name: "number",
                labelKey: "loans.field.drawdownNumber",
                required: true,
                maxLength: 100,
              },
              { name: "amount", type: "money", required: true },
              { name: "receivedOn", type: "date", required: true },
              { name: "maturesOn", type: "date", required: true },
              { name: "rateText", maxLength: 200 },
              { name: "openingPrincipalPaid", type: "money" },
              {
                name: "openingNote",
                type: "textarea",
                maxLength: 500,
                requiredWhen: (values) => Number(values.openingPrincipalPaid) > 0,
              },
              ...(drawdown ? [{ name: "reason", type: "textarea" as const, maxLength: 500 }] : []),
            ]}
            note={t("loans.drawdownNote")}
            initial={
              drawdown && {
                number: drawdown.number,
                amount: drawdown.amount,
                receivedOn: drawdown.receivedOn,
                maturesOn: drawdown.maturesOn,
                rateText: drawdown.rateText ?? "",
                openingPrincipalPaid: drawdown.openingPrincipalPaid,
                openingNote: drawdown.openingNote ?? "",
              }
            }
            submitLabel={t("loans.saveDrawdown")}
            onCancel={back}
            onSubmit={async (values) => {
              const body = { ...values, rowVersion };
              if (drawdown) await loansApi.updateDrawdown(loanId, drawdown.id, body);
              else await loansApi.addDrawdown(loanId, body);
              await done();
            }}
          />
        );
      case "schedule":
        return (
          <LoanScheduleForm
            initial={drawdown?.schedule ?? []}
            onCancel={back}
            onSubmit={async (lines, reason) => {
              await loansApi.replaceSchedule(loanId, editing.drawdownId, {
                lines,
                reason,
                rowVersion,
              });
              await done();
            }}
          />
        );
      case "repay":
        return (
          <LoanForm
            fields={[
              { name: "paidOn", type: "date", required: true },
              { name: "bankReference", required: true, maxLength: 100 },
              { name: "principal", type: "money" },
              { name: "interest", type: "money" },
            ]}
            note={t("loans.repayNote").replace(
              "{outstanding}",
              money(drawdown?.outstanding ?? 0, currency),
            )}
            initial={{ paidOn: todayIsoDate() }}
            submitLabel={t("loans.saveRepayment")}
            onCancel={back}
            onSubmit={async (values) => {
              const answer = await loansApi.repay(loanId, editing.drawdownId, {
                paidOn: values.paidOn,
                bankReference: values.bankReference,
                principal: Number(values.principal ?? 0),
                interest: Number(values.interest ?? 0),
                rowVersion,
              });
              await done(answer.data.warning ? "loans.interestAboveSchedule" : "loans.saved");
            }}
          />
        );
      case "reverse": {
        const owner = current.drawdowns.find((item) =>
          item.repayments.some((row) => row.id === editing.repaymentId),
        );
        const repayment = owner?.repayments.find((row) => row.id === editing.repaymentId);
        const projected = current.loan.outstanding + (repayment?.principal ?? 0);
        const excess = Number((projected - current.loan.amount).toFixed(2));
        const notes = [
          t("loans.reverseOutstanding", { amount: money(projected, currency) }),
          current.loan.status === "Settled" ? t("loans.reverseReopens") : "",
          current.loan.method === "CreditLine" && excess > 0
            ? t("loans.reverseOverLimit", { amount: money(excess, currency) })
            : "",
          t("loans.reverseNote"),
        ];
        return (
          <LoanForm
            fields={[{ name: "reversedOn", type: "date", required: true }, reasonField]}
            note={notes.filter(Boolean).join(" ")}
            initial={{ reversedOn: todayIsoDate() }}
            submitLabel={t("loans.reverse")}
            onCancel={back}
            onSubmit={async (values) => {
              await loansApi.reverse(editing.repaymentId, { ...values, rowVersion });
              await done();
            }}
          />
        );
      }
      case "settle":
        return (
          <LoanForm
            fields={[{ name: "settledOn", type: "date", required: true }]}
            note={t("loans.settleNote")}
            initial={{ settledOn: todayIsoDate() }}
            submitLabel={t("loans.settle")}
            onCancel={back}
            onSubmit={async (values) => {
              await loansApi.settle(loanId, { ...values, rowVersion });
              await done();
            }}
          />
        );
      default:
        return (
          <LoanForm
            fields={[reasonField]}
            submitLabel={t(`loans.${editing.kind}`)}
            onCancel={back}
            onSubmit={async (values) => {
              const body = { ...values, rowVersion };
              if (editing.kind === "cancelLoan") await loansApi.cancel(loanId, body);
              else if (editing.kind === "removeFile")
                await loansApi.removeFile(loanId, editing.fileId, body);
              else if (editing.kind === "cancelDrawdown")
                await loansApi.cancelDrawdown(loanId, editing.drawdownId, body);
              await done();
            }}
          />
        );
    }
  };

  const fileList = (current: LoanDetail, drawdownId: number | null) => {
    const files = current.files.filter((file) => file.drawdownId === drawdownId);
    return (
      <div className="space-y-1">
        {files.map((file) => (
          <div key={file.id} className="flex flex-wrap items-center gap-2 text-sm">
            <button
              type="button"
              className="break-all text-left text-primary underline-offset-2 hover:underline"
              onClick={() => void download(file.id, file.fileName)}
            >
              {file.fileName}
            </button>
            {canManage && (
              <Button
                variant="ghost"
                size="sm"
                onClick={() => openForm({ kind: "removeFile", fileId: file.id })}
              >
                {t("loans.removeFile")}
              </Button>
            )}
          </div>
        ))}
        {has(ADMIN_PERMS.financeLoansManage) && current.loan.status !== "Cancelled" && (
          <label className="inline-block cursor-pointer text-sm text-primary underline-offset-2 focus-within:outline focus-within:outline-2 hover:underline">
            {t("loans.addFile")}
            <input
              type="file"
              className="sr-only"
              accept=".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg"
              onClick={() => (fileRowVersion.current = current.rowVersion)}
              onChange={(event) => void upload(event, drawdownId ?? undefined)}
            />
          </label>
        )}
      </div>
    );
  };

  const drawdownCard = (current: LoanDetail, item: LoanDrawdown) => (
    <section key={item.id} className="space-y-3 rounded-xl border p-3">
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="break-words font-medium">{item.number}</h3>
        {item.cancelled && <Badge variant="outline">{t("loans.status.Cancelled")}</Badge>}
        {!item.cancelled && item.outstanding === 0 && (
          <Badge variant="outline">
            {t(
              item.scheduledInterest > item.interestPaid
                ? "loans.principalRepaidInterestOwed"
                : "loans.principalRepaid",
            )}
          </Badge>
        )}
        {item.overduePrincipal + item.overdueInterest > 0 && (
          <Badge variant="destructive">
            {t("loans.overdue")}: {money(item.overduePrincipal + item.overdueInterest, currency)}
          </Badge>
        )}
      </div>
      <dl className="grid grid-cols-2 gap-2 sm:grid-cols-4">
        <Figure label={t("loans.field.amount")}>{money(item.amount, currency)}</Figure>
        <Figure label={t("loans.field.receivedOn")}>{formatDate(item.receivedOn, lang)}</Figure>
        <Figure label={t("loans.field.maturesOn")}>{formatDate(item.maturesOn, lang)}</Figure>
        <Figure label={t("loans.outstanding")}>{money(item.outstanding, currency)}</Figure>
        <Figure label={t("loans.principalPaid")}>{money(item.principalPaid, currency)}</Figure>
        <Figure label={t("loans.progress")}>
          {formatNumber((item.principalPaid / item.amount) * 100, lang, {
            maximumFractionDigits: 1,
          })}
          %
        </Figure>
        <Figure label={t("loans.nextDue")}>
          {item.nextDue
            ? `${formatDate(item.nextDue.dueOn, lang)} · ${money(item.nextDue.principal + item.nextDue.interest, currency)}`
            : "—"}
        </Figure>
        {item.rateText && <Figure label={t("loans.field.rateText")}>{item.rateText}</Figure>}
      </dl>
      {item.cancelReason && <p className="text-sm">{item.cancelReason}</p>}
      {!item.cancelled && item.unscheduled > 0 && (
        <p className="text-sm text-warning-strong">
          {t("loans.unscheduled").replace("{amount}", money(item.unscheduled, currency))}
        </p>
      )}
      {item.schedule.length > 0 && (
        <details className="text-sm">
          <summary className="cursor-pointer">{t("loans.schedule")}</summary>
          <ul className="mt-1 space-y-0.5">
            {item.schedule.map((line, index) => (
              <li key={index}>
                {formatDate(line.dueOn, lang)} · {t("loans.field.principal")}{" "}
                {money(line.principal, currency)} · {t("loans.field.interest")}{" "}
                {money(line.interest, currency)}
              </li>
            ))}
          </ul>
        </details>
      )}
      {item.repayments.length > 0 && (
        <ul className="divide-y text-sm">
          {item.repayments.map((row) => (
            <li key={row.id} className="flex flex-wrap items-center justify-between gap-2 py-1.5">
              <div className="min-w-0 break-words">
                <span className={row.reversedOn ? "line-through" : ""}>
                  {formatDate(row.paidOn, lang)} · {row.bankReference} ·{" "}
                  {t("loans.field.principal")} {money(row.principal, currency)} ·{" "}
                  {t("loans.field.interest")} {money(row.interest, currency)}
                </span>
                {row.reversedOn && (
                  <p className="text-muted-foreground">
                    {t("loans.reversed")} {formatDate(row.reversedOn, lang)}: {row.reversalReason}
                  </p>
                )}
              </div>
              {!row.reversedOn && canReverse && (
                <Button
                  variant="ghost"
                  size="sm"
                  onClick={() => openForm({ kind: "reverse", repaymentId: row.id })}
                >
                  {t("loans.reverse")}
                </Button>
              )}
            </li>
          ))}
        </ul>
      )}
      {fileList(current, item.id)}
      {canManage && !item.cancelled && (
        <div className="flex flex-wrap gap-2">
          {/* Interest above the schedule is allowed (FR-078), so a repaid drawdown still takes it. */}
          <Button size="sm" onClick={() => openForm({ kind: "repay", drawdownId: item.id })}>
            {t("loans.repay")}
          </Button>
          <Button
            variant="outline"
            size="sm"
            onClick={() => openForm({ kind: "schedule", drawdownId: item.id })}
          >
            {t("loans.editSchedule")}
          </Button>
          <Button
            variant="outline"
            size="sm"
            onClick={() => openForm({ kind: "drawdown", drawdownId: item.id })}
          >
            {t("common.edit")}
          </Button>
          <Button
            variant="ghost"
            size="sm"
            onClick={() => openForm({ kind: "cancelDrawdown", drawdownId: item.id })}
          >
            {t("loans.cancelDrawdown")}
          </Button>
        </div>
      )}
    </section>
  );

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-3xl">
        <DialogHeader>
          <DialogTitle className="break-words">
            {loan ? `${loan.number} · ${loan.lender}` : t("loans.title")}
          </DialogTitle>
          <DialogDescription>
            {mode ? t(`loans.mode.${mode.kind}`) : (detail?.purpose ?? "")}
          </DialogDescription>
        </DialogHeader>
        {mode ? (
          renderForm(mode.detail, mode)
        ) : query.isError ? (
          <PageError message={uiError(query.error)} onRetry={() => void query.refetch()} />
        ) : !detail || !loan ? (
          <ListSkeleton rows={5} />
        ) : (
          <div className="space-y-4">
            <div className="flex flex-wrap items-center gap-2">
              <Badge variant="outline">{t(`loans.status.${loan.status}`)}</Badge>
              <Badge variant="outline">{t(`loans.method.${loan.method}`)}</Badge>
              {loan.overLimit && <Badge variant="destructive">{t("loans.overLimit")}</Badge>}
            </div>
            <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
              <Figure label={t("loans.field.amount")}>{money(loan.amount, currency)}</Figure>
              <Figure label={t("loans.received")}>{money(loan.received, currency)}</Figure>
              <Figure label={t("loans.principalPaid")}>
                {money(loan.principalPaid, currency)}
              </Figure>
              <Figure label={t("loans.outstanding")}>{money(loan.outstanding, currency)}</Figure>
              <Figure label={t("loans.available")}>{money(loan.available, currency)}</Figure>
              <Figure label={t("loans.overdue")}>{money(loan.overdue, currency)}</Figure>
              <Figure label={t("loans.field.signedOn")}>{formatDate(loan.signedOn, lang)}</Figure>
              <Figure label={t("loans.field.expiresOn")}>{formatDate(loan.expiresOn, lang)}</Figure>
              {loan.followerName && (
                <Figure label={t("loans.field.followerUserId")}>{loan.followerName}</Figure>
              )}
              {detail.settledOn && (
                <Figure label={t("loans.field.settledOn")}>
                  {formatDate(detail.settledOn, lang)}
                </Figure>
              )}
            </dl>
            {[
              ["interestTerms", detail.interestTerms],
              ["collateral", detail.collateral],
              ["note", detail.note],
              ["reason", detail.cancelReason],
            ].map(
              ([name, text]) =>
                text && (
                  <p key={name} className="break-words text-sm">
                    <span className="text-muted-foreground">{t(`loans.field.${name}`)}: </span>
                    {text}
                  </p>
                ),
            )}
            {fileList(detail, null)}
            {canManage && (
              <div className="flex flex-wrap gap-2">
                <Button size="sm" onClick={() => openForm({ kind: "drawdown" })}>
                  {t("loans.addDrawdown")}
                </Button>
                <Button variant="outline" size="sm" onClick={() => openForm({ kind: "edit" })}>
                  {t("common.edit")}
                </Button>
                <Button variant="outline" size="sm" onClick={() => openForm({ kind: "settle" })}>
                  {t("loans.settle")}
                </Button>
                {detail.drawdowns.every((item) => item.cancelled) && (
                  <Button
                    variant="ghost"
                    size="sm"
                    onClick={() => openForm({ kind: "cancelLoan" })}
                  >
                    {t("loans.cancelLoan")}
                  </Button>
                )}
              </div>
            )}
            {detail.drawdowns.map((item) => drawdownCard(detail, item))}
            <details className="text-sm">
              <summary className="cursor-pointer font-medium">{t("loans.history.title")}</summary>
              <ul className="mt-2 space-y-2">
                {(history.data ?? []).map((entry) => (
                  <li key={entry.id}>
                    <p>
                      {formatDateTime(entry.at, lang)} · {entry.actorName} ·{" "}
                      {t(`loans.history.${entry.action}`)}
                      {entry.reason ? `: ${entry.reason}` : ""}
                    </p>
                    <HistoryChanges entry={entry} />
                  </li>
                ))}
              </ul>
            </details>
          </div>
        )}
      </DialogContent>
    </Dialog>
  );
}
