import { type Dispatch, type SetStateAction, useEffect, useId, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { DelegatedDecisionHistory, OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import { ListPanelFrame } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { ReasonDialog } from "@/components/admin/ReasonDialog";
import { InlineWarning, PageEmpty, PageError, PageLoading } from "@/components/PageState";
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
import { NumberInput } from "@/components/ui/number-input";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { formatDate, formatNumber } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { matchesAllTerms } from "@/lib/searchMatch";
import { adminApi } from "@/services/adminApi";
import type {
  ConstructionBoqComparisonLine,
  ConstructionBoqComparisonResponse,
  QuantityPlanCell,
  QuantityPlanEmailPreview,
  QuantityPlanResponse,
  QuantityPlanVersion,
} from "@/services/admin/constructionApi";
import { constructionProjectPageSize } from "./useConstructionProjectPage";

/** Typed, unsaved quantities keyed by project, table, month and BOQ line. */
export type PlanEdits = Record<string, string>;

const prefix = "construction.qs.plan";
const lineKey = (itemCode: string, unit: string) =>
  `${itemCode.trim().toUpperCase()}|${unit.trim().toUpperCase()}`;
const number = (value: number) => formatNumber(value, null, { maximumFractionDigits: 6 });
const total = (cells: QuantityPlanCell[], key: string, month?: string) =>
  cells
    .filter((cell) => lineKey(cell.itemCode, cell.unit) === key && (!month || cell.month === month))
    .reduce((sum, cell) => sum + cell.quantity, 0);

export function QsQuantityPlan({
  projectId,
  edits,
  onEditsChange,
}: {
  projectId: number;
  edits: PlanEdits;
  onEditsChange: Dispatch<SetStateAction<PlanEdits>>;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const onBehalfOf = useOnBehalfDecisions();
  const id = useId();
  const [params, setParams] = useSearchParams();
  const month = params.get("boqMonth");
  const contract = Number(params.get("boqContractId")) || undefined;
  const [versionId, setVersionId] = useState<number>();
  const [attempt, setAttempt] = useState(0);
  const [data, setData] = useState<{
    comparison: ConstructionBoqComparisonResponse;
    plan: QuantityPlanResponse;
  }>();
  const [error, setError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [returning, setReturning] = useState(false);
  const [preview, setPreview] = useState<QuantityPlanEmailPreview | null>(null);
  const [reason, setReason] = useState("");

  useEffect(() => {
    const controller = new AbortController();
    setError(undefined);
    void Promise.all([
      adminApi.getConstructionBoqComparison(
        projectId,
        { contractId: contract, month: month ?? undefined },
        controller.signal,
      ),
      adminApi.getQuantityPlan(projectId, { contractId: contract, versionId }, controller.signal),
    ])
      .then(([comparison, plan]) => setData({ comparison: comparison.data, plan: plan.data }))
      .catch((cause: unknown) => {
        if (!controller.signal.aborted) setError(uiError(cause));
      });
    return () => controller.abort();
  }, [attempt, contract, month, projectId, uiError, versionId]);

  const scope = `${projectId}:${data?.comparison.contractId}:`;
  const pending = Object.entries(edits).filter(([key]) => key.startsWith(scope));
  const dirty = pending.length > 0;
  useEffect(() => {
    if (!dirty) return;
    const warn = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [dirty]);

  // Open on the month the plan covers: an approver must not land on a month of zeros.
  useEffect(() => {
    if (month || !data) return;
    const months = ((data.plan.open ?? data.plan.published)?.cells ?? [])
      .map((cell) => cell.month)
      .sort();
    const today = new Date();
    const now = `${today.getFullYear()}-${String(today.getMonth() + 1).padStart(2, "0")}`;
    const target = months.find((value) => value >= now) ?? months.at(-1) ?? now;
    setParams(
      (previous) => {
        const next = new URLSearchParams(previous);
        next.set("boqMonth", target);
        return next;
      },
      { replace: true },
    );
  }, [data, month, setParams]);

  if (error) return <PageError message={error} onRetry={() => setAttempt((value) => value + 1)} />;
  if (!data) return <PageLoading />;

  const { comparison, plan } = data;
  if (comparison.state === "NoApprovedBoq")
    return (
      <PageEmpty
        message={t("construction.qs.comparison.noBoq")}
        action={<p>{t("construction.qs.comparison.noBoqNext")}</p>}
      />
    );

  const { open, published } = plan;
  const shown: QuantityPlanVersion | null = versionId ? published : (open ?? published);
  const cells = shown?.cells ?? [];
  const locked = !!plan.lockedBeforeMonth && comparison.month < plan.lockedBeforeMonth;
  const editable =
    plan.canManage &&
    !plan.projectClosed &&
    !versionId &&
    (!open || open.status === "Draft") &&
    !locked;
  const lines = comparison.lines.filter((line) => line.issue !== "NotInBoq");
  const matches = lines.filter((line) =>
    matchesAllTerms(`${line.itemCode} ${line.description}`, search),
  );
  const pageSize = constructionProjectPageSize;
  const current = Math.min(page, Math.max(1, Math.ceil(matches.length / pageSize)));
  const boqKeys = new Set(lines.map((line) => lineKey(line.itemCode, line.unit)));
  const stale = editable
    ? (open?.cells ?? []).filter(
        (cell) =>
          !boqKeys.has(lineKey(cell.itemCode, cell.unit)) &&
          (!plan.lockedBeforeMonth || cell.month >= plan.lockedBeforeMonth),
      )
    : [];

  const run = async (action: () => Promise<unknown>, done?: () => void) => {
    if (busy) return false;
    setActionError(null);
    setBusy(true);
    try {
      await action();
      done?.();
      setVersionId(undefined);
      setAttempt((value) => value + 1);
      return true;
    } catch (cause) {
      setActionError(uiError(cause));
      // A conflict means the row version moved; reload it and keep what was typed.
      setAttempt((value) => value + 1);
      return false;
    } finally {
      setBusy(false);
    }
  };
  const clearEdits = () =>
    onEditsChange((all) =>
      Object.fromEntries(Object.entries(all).filter(([key]) => !key.startsWith(scope))),
    );
  const save = (removed: QuantityPlanCell[] = []) =>
    run(
      () =>
        adminApi.saveQuantityPlan(projectId, {
          contractId: comparison.contractId,
          rowVersion: open?.rowVersion,
          entries: [
            ...pending.map(([key, value]) => {
              const [cellMonth, itemCode, unit] = JSON.parse(key.slice(scope.length)) as string[];
              return {
                month: cellMonth,
                itemCode,
                unit,
                quantity: value === "" ? null : Number(value),
              };
            }),
            ...removed.map((cell) => ({ ...cell, quantity: null })),
          ],
        }),
      clearEdits,
    );
  const updateParams = (key: string, value: string) =>
    setParams((previous) => {
      const next = new URLSearchParams(previous);
      if (value) next.set(key, value);
      else next.delete(key);
      return next;
    });

  const row = (line: ConstructionBoqComparisonLine) => {
    const key = lineKey(line.itemCode, line.unit);
    const editKey = scope + JSON.stringify([comparison.month, line.itemCode, line.unit]);
    const inMonth = total(cells, key, comparison.month);
    const planned = total(cells, key);
    const figures = [
      ["current", number(line.current)],
      ["done", line.batches.length ? number(line.doneToDate) : t(`${prefix}.noData`)],
      ["planned", number(planned)],
      ["remaining", number(line.current - planned)],
      ...(open && published && !versionId
        ? [["published", number(total(published.cells, key, comparison.month))]]
        : []),
    ];
    return (
      <li
        key={key}
        className="grid gap-3 p-4 lg:grid-cols-[minmax(0,1fr)_minmax(0,2fr)_12rem] lg:items-center"
      >
        <div className="min-w-0">
          <p className="break-words text-sm font-medium">{line.description}</p>
          <p className="break-words text-xs text-muted-foreground">
            <span className="font-mono">{line.itemCode}</span> · {line.unit}
          </p>
        </div>
        <dl className="grid grid-cols-2 gap-2 sm:grid-cols-5">
          {figures.map(([name, value]) => (
            <div key={name} className="min-w-0">
              <dt className="text-xs text-muted-foreground">{t(`${prefix}.column.${name}`)}</dt>
              <dd className="break-words text-sm tabular-nums">{value}</dd>
            </div>
          ))}
        </dl>
        <div className="space-y-1">
          <Label htmlFor={`${id}-${key}`} className="text-xs">
            {t(`${prefix}.column.inMonth`, {
              month: comparison.month.split("-").reverse().join("/"),
            })}
          </Label>
          {editable ? (
            <NumberInput
              id={`${id}-${key}`}
              disabled={busy}
              className="flex h-11 w-full rounded-md border border-input bg-background px-3 text-right text-base tabular-nums focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring sm:h-9 sm:text-sm"
              min={0}
              max={999999999999}
              value={edits[editKey] ?? (inMonth || "")}
              onChange={(event) => {
                const value = event.target.value;
                onEditsChange((all) => ({ ...all, [editKey]: value }));
              }}
            />
          ) : (
            <p id={`${id}-${key}`} className="text-sm font-semibold tabular-nums">
              {number(inMonth)}
            </p>
          )}
        </div>
      </li>
    );
  };

  const describe = (version: QuantityPlanVersion) =>
    t(`${prefix}.versionLine`, {
      version: version.version,
      status: t(`${prefix}.status.${version.status}`),
    });
  const hint = plan.projectClosed
    ? "error.PROJECT_CLOSED"
    : plan.isProjectManager
      ? "pmHint"
      : !plan.canManage
        ? null
        : open?.status === "PendingApproval"
          ? "pendingHint"
          : locked
            ? "lockedHint"
            : dirty
              ? "saveFirst"
              : null;

  return (
    <div className="min-w-0 space-y-4">
      <div className="space-y-2 text-sm">
        {actionError && !preview && !returning && (
          <p role="alert" className="text-destructive">
            {actionError}
          </p>
        )}
        <p className="font-medium">
          {published
            ? `${describe(published)} · ${published.approverName ?? ""} · ${formatDate(published.publishedAt, lang)}`
            : t(`${prefix}.noPublished`)}
        </p>
        {published?.reason && <p className="break-words">{published.reason}</p>}
        {open && !versionId && (
          <p className="break-words">
            {describe(open)}
            {open.status === "PendingApproval" &&
              ` · ${t(`${prefix}.waitingFor`, { name: plan.approverName ?? "" })}: ${open.reason}`}
          </p>
        )}
        {open?.decisionNote && (
          <InlineWarning message={t(`${prefix}.returnedNote`, { note: open.decisionNote })} />
        )}
        {!plan.approverName && <InlineWarning message={t(`${prefix}.noApprover`)} />}
        {!!shown?.unmatchedCellCount && (
          <InlineWarning message={t(`${prefix}.unmatched`, { count: shown.unmatchedCellCount })} />
        )}
        {hint && <p className="text-muted-foreground">{t(`${prefix}.${hint}`)}</p>}
        <div className="flex flex-wrap items-center gap-2">
          {editable && (
            <Button
              variant={open?.canDecide && !versionId ? "outline" : "default"}
              disabled={busy || !dirty}
              onClick={() => void save()}
            >
              {t(`${prefix}.save`)}
            </Button>
          )}
          {stale.length > 0 && (
            <Button variant="outline" disabled={busy} onClick={() => void save(stale)}>
              {t(`${prefix}.removeUnmatched`)}
            </Button>
          )}
          {plan.canManage && !versionId && open?.status === "Draft" && (
            <>
              <Button
                variant={dirty ? "outline" : "default"}
                disabled={busy || dirty || plan.projectClosed}
                onClick={() =>
                  void adminApi
                    .previewQuantityPlanEmail(projectId, open.id)
                    .then((response) => {
                      setReason("");
                      setActionError(null);
                      setPreview(response.data);
                    })
                    .catch((cause: unknown) =>
                      toast({ title: uiError(cause), variant: "destructive" }),
                    )
                }
              >
                {t(`${prefix}.submit`)}
              </Button>
              <Button
                variant="outline"
                disabled={busy}
                onClick={() =>
                  void run(
                    () => adminApi.discardQuantityPlan(projectId, open.id, open.rowVersion),
                    clearEdits,
                  )
                }
              >
                {t(`${prefix}.discard`)}
              </Button>
            </>
          )}
          {plan.canManage && !versionId && open?.status === "PendingApproval" && (
            <Button
              variant="outline"
              disabled={busy}
              onClick={() =>
                void run(() => adminApi.withdrawQuantityPlan(projectId, open.id, open.rowVersion))
              }
            >
              {t(`${prefix}.withdraw`)}
            </Button>
          )}
          {open?.canDecide && !versionId && (
            <>
              <OnBehalfBadge name={onBehalfOf("QuantityPlan", open.id)} />
              <Button
                disabled={busy || plan.projectClosed}
                onClick={() =>
                  void run(() =>
                    adminApi.decideQuantityPlan(projectId, open.id, {
                      rowVersion: open.rowVersion,
                      approve: true,
                    }),
                  )
                }
              >
                {t(`${prefix}.approve`)}
              </Button>
              <Button
                variant="outline"
                disabled={busy}
                onClick={() => {
                  setActionError(null);
                  setReturning(true);
                }}
              >
                {t(`${prefix}.return`)}
              </Button>
            </>
          )}
        </div>
        {shown && (
          <DelegatedDecisionHistory
            source="QuantityPlan"
            recordId={shown.id}
            version={shown.status}
          />
        )}
      </div>

      <ListPanelFrame
        toolbar={
          <div className="flex w-full min-w-0 flex-wrap items-end gap-3">
            <div className="w-full space-y-2 sm:w-44">
              <Label htmlFor={`${id}-month`}>{t("construction.qs.comparison.month")}</Label>
              <Input
                key={comparison.month}
                id={`${id}-month`}
                type="month"
                min="2000-01"
                max="2100-12"
                defaultValue={comparison.month}
                onChange={(event) => {
                  // A half-typed year must not reload the page with a month the server refuses.
                  if (/^20\d{2}-(0[1-9]|1[0-2])$/.test(event.target.value))
                    updateParams("boqMonth", event.target.value);
                }}
              />
            </div>
            {comparison.groups.length >= 2 && (
              <div className="w-full space-y-2 sm:w-44">
                <Label htmlFor={`${id}-contract`}>{t("construction.qs.contract")}</Label>
                <Select
                  value={String(comparison.contractId)}
                  onValueChange={(value) => {
                    setVersionId(undefined);
                    updateParams("boqContractId", value);
                  }}
                >
                  <SelectTrigger id={`${id}-contract`} className="w-full">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {comparison.groups.map((group, index) => (
                      <SelectItem key={group.contractId} value={String(group.contractId)}>
                        {group.code ||
                          t("construction.qs.comparison.unnamedContract", { number: index + 1 })}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
            )}
            <div className="min-w-0 flex-auto basis-full space-y-2 sm:basis-48">
              <Label htmlFor={`${id}-search`}>{t("construction.qs.comparison.search")}</Label>
              <Input
                id={`${id}-search`}
                type="search"
                value={search}
                onChange={(event) => {
                  setSearch(event.target.value);
                  setPage(1);
                }}
              />
            </div>
          </div>
        }
      >
        {matches.length === 0 ? (
          <PageEmpty message={t("construction.qs.comparison.noMatches")} />
        ) : (
          <>
            <ul className="divide-y">
              {matches.slice((current - 1) * pageSize, current * pageSize).map(row)}
            </ul>
            <div className="border-t p-4">
              <ListPagination
                page={current}
                pageSize={pageSize}
                total={matches.length}
                onPageChange={setPage}
              />
            </div>
          </>
        )}
      </ListPanelFrame>

      {plan.history.length > 0 && (
        <section className="space-y-2">
          <h3 className="text-sm font-semibold">{t(`${prefix}.history`)}</h3>
          <ul className="divide-y text-sm">
            {plan.history.map((version) => (
              <li key={version.id} className="flex flex-wrap items-center gap-2 py-2">
                <span className="min-w-0 flex-1 break-words">
                  {describe(version)} · {version.approverName} ·{" "}
                  {formatDate(version.publishedAt, lang)} · {version.reason}
                </span>
                <Button
                  variant="ghost"
                  size="sm"
                  aria-pressed={versionId === version.id}
                  onClick={() => setVersionId(versionId === version.id ? undefined : version.id)}
                >
                  {t(`${prefix}.${versionId === version.id ? "backToCurrent" : "view"}`)}
                </Button>
              </li>
            ))}
          </ul>
        </section>
      )}

      <ReasonDialog
        open={returning}
        title={t(`${prefix}.return`)}
        confirmLabel={t(`${prefix}.return`)}
        label={t(`${prefix}.returnNote`)}
        description={
          actionError && (
            <p role="alert" className="text-sm text-destructive [overflow-wrap:anywhere]">
              {actionError}
            </p>
          )
        }
        minLength={3}
        maxLength={500}
        onCancel={() => {
          setActionError(null);
          setReturning(false);
        }}
        onConfirm={(note) =>
          run(
            () =>
              adminApi.decideQuantityPlan(projectId, open!.id, {
                rowVersion: open!.rowVersion,
                approve: false,
                note,
              }),
            () => setReturning(false),
          )
        }
      />
      <Dialog open={preview !== null} onOpenChange={(value) => !value && !busy && setPreview(null)}>
        <DialogContent className="max-h-[calc(100dvh-2rem)] grid-rows-[auto_minmax(0,1fr)_auto] overflow-hidden sm:max-w-3xl">
          <DialogHeader>
            <DialogTitle>{t(`${prefix}.submit`)}</DialogTitle>
            <DialogDescription>{t(`${prefix}.submitHint`)}</DialogDescription>
          </DialogHeader>
          <div className="min-h-0 space-y-4 overflow-y-auto overscroll-contain pr-1 [overflow-wrap:anywhere]">
            <Label htmlFor={`${id}-reason`}>{t(`${prefix}.reason`)} *</Label>
            <Textarea
              id={`${id}-reason`}
              required
              minLength={3}
              maxLength={500}
              placeholder={t(`${prefix}.reasonExample`)}
              value={reason}
              onChange={(event) => setReason(event.target.value)}
            />
            {preview?.emails.map((email) => (
              <div key={email.toEmail} className="min-w-0 space-y-2">
                <p className="break-all">{email.toEmail}</p>
                <p className="break-words font-medium">{email.subject}</p>
                <iframe
                  className="h-80 w-full border"
                  sandbox=""
                  title={email.subject}
                  srcDoc={email.body}
                />
              </div>
            ))}
            {preview?.emailEnabled === false && (
              <p role="status">{t("approvalEmail.disabledNotice")}</p>
            )}
          </div>
          <DialogFooter className="flex-wrap items-start sm:justify-between">
            {actionError && (
              <p role="alert" className="text-sm text-destructive">
                {actionError}
              </p>
            )}
            <Button
              className="sm:ml-auto"
              disabled={busy || reason.trim().length < 3}
              onClick={() =>
                void run(
                  () =>
                    adminApi.submitQuantityPlan(projectId, open!.id, {
                      rowVersion: open!.rowVersion,
                      reason: reason.trim(),
                      previewToken: preview!.previewToken,
                    }),
                  () => setPreview(null),
                )
              }
            >
              {t(`${prefix}.submit`)}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
