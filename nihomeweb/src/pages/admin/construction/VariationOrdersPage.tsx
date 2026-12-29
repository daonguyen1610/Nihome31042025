import { ListPagination } from "@/components/admin/ListPagination";
import { RecordName, RegisterPanel, RegisterTable } from "@/components/admin/RegisterTable";
import {
  constructionProjectPageSize,
  useConstructionProjectPage,
} from "./useConstructionProjectPage";
import { FormEvent, useCallback, useEffect, useState } from "react";
import Decimal from "decimal.js";
import { useSearchParams } from "react-router-dom";
import { FilePlus2, Plus, Trash2 } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Checkbox } from "@/components/ui/checkbox";
import { Button } from "@/components/ui/button";
import BlockedNote from "@/components/admin/BlockedNote";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { PageError, PageLoading } from "@/components/PageState";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatMoney, formatNumber } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { useAppSelector } from "@/store";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { DelegatedDecisionHistory, OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import {
  variationOrdersApi,
  type VariationOrder,
  type VariationOrderLineDraft,
  type VariationOrderReferences,
} from "@/services/variationOrdersApi";
import { VARIATION_ORDER_STATUS_TONE } from "./constructionStatus";
import { ConstructionStatusBadge } from "./constructionUi";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { ConstructionWorkspaceShell } from "./ConstructionWorkspaceShell";
import { VariationOrderClientConfirmation } from "./VariationOrderClientConfirmation";

/** Phát sinh (VO, NICON PH-05 / M-10): CHT/QS lập → Phòng CM kiểm tra → PM ≤ B / BGĐ > B. */
export function VariationOrdersPage() {
  const { t } = useI18n();
  return (
    <ConstructionWorkspaceShell
      title={t("variationOrders.title")}
      description={t("variationOrders.description")}
      testId="variation-orders-page"
      touchFriendly
    >
      {({ projectId, browse }) =>
        browse || projectId == null ? (
          <ConstructionRegisterList register="variationOrders" projectId={projectId} />
        ) : (
          <VariationOrdersPanel key={projectId} projectId={projectId} />
        )
      }
    </ConstructionWorkspaceShell>
  );
}

function VariationOrdersPanel({ projectId }: { projectId: number }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const userId = useAppSelector((s) => s.auth.user?.userId ?? null);
  const [items, setItems] = useState<VariationOrder[]>([]);
  const [references, setReferences] = useState<VariationOrderReferences | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [searchParams] = useSearchParams();
  // Approval emails and Chờ tôi duyệt open one VO with ?voId=.
  const [selectedId, setSelectedId] = useState<number | null>(
    () => Number(searchParams.get("voId")) || null,
  );
  const [editing, setEditing] = useState<VariationOrder | "new" | null>(null);
  const [deciding, setDeciding] = useState<{ kind: "check" | "decide"; approved: boolean } | null>(
    null,
  );
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);

  const { page, setPage, total, readTotal, countAddedRow, recordId } =
    useConstructionProjectPage("voId");
  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [list, refs] = await Promise.all([
        variationOrdersApi.list(projectId, { page, recordId }),
        variationOrdersApi.references(projectId),
      ]);
      readTotal(list.headers["x-total-count"]);
      setItems(list.data);
      setReferences(refs.data);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setLoading(false);
    }
  }, [page, recordId, readTotal, projectId, uiError]);
  useEffect(() => {
    void load();
  }, [load]);

  const selected = items.find((x) => x.id === selectedId) ?? null;
  const canCreate = has(ADMIN_PERMS.variationOrdersCreate);
  const canCheck = has(ADMIN_PERMS.variationOrdersReview);
  const canApprove = has(ADMIN_PERMS.variationOrdersApprove);
  const canApproveOverLimit = has(ADMIN_PERMS.variationOrdersApproveOverLimit);
  const onBehalfOf = useOnBehalfDecisions();
  const decideOnBehalfOf = selected ? onBehalfOf("VariationOrder", selected.id) : null;
  // The preparer and the checker never decide; otherwise the step belongs to the named approver.
  const decideBlocked = !selected
    ? null
    : selected.preparedByUserId === userId || selected.checkedByUserId === userId
      ? "ownRecord"
      : canApproveOverLimit ||
          decideOnBehalfOf !== null ||
          (!selected.requiresBoardApproval && references?.projectManagerUserId === userId)
        ? null
        : "notApprover";

  async function run(action: () => Promise<{ data: VariationOrder }>, message: string) {
    setBusy(true);
    setActionError(null);
    try {
      const { data } = await action();
      if (!items.some((x) => x.id === data.id)) countAddedRow();
      setItems((rows) =>
        rows.some((x) => x.id === data.id)
          ? rows.map((x) => (x.id === data.id ? data : x))
          : [data, ...rows],
      );
      setSelectedId(data.id);
      toast({ title: message });
      return true;
    } catch (cause) {
      setActionError(uiError(cause));
      return false;
    } finally {
      setBusy(false);
    }
  }

  if (loading) return <PageLoading />;
  if (error) return <PageError message={error} onRetry={() => void load()} />;

  const limit = references?.approvalLimit;
  return (
    <div className="space-y-4" data-testid="variation-orders">
      {actionError ? (
        <p role="alert" className="text-sm text-danger-strong">
          {actionError}
        </p>
      ) : null}
      <RegisterPanel
        note={
          <>
            <p>{t("variationOrders.flow")}</p>
            <p className="flex flex-wrap items-center gap-x-3 gap-y-1">
              <span>
                {limit == null
                  ? t("variationOrders.limitUnset")
                  : t("variationOrders.limit", { limit: formatMoney(limit, "VND") })}
              </span>
              {references?.boqRevisionNumber ? (
                <span>
                  {t("variationOrders.currentBoq", { revision: references.boqRevisionNumber })}
                </span>
              ) : (
                <span className="rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-medium text-warning-strong">
                  {t("variationOrders.noBoq")}
                </span>
              )}
            </p>
          </>
        }
        actions={
          canCreate &&
          references?.boqRevisionId && (
            <Button onClick={() => setEditing("new")} disabled={busy}>
              <Plus className="mr-2 h-4 w-4" />
              {t("variationOrders.new")}
            </Button>
          )
        }
        footer={
          !recordId && (
            <ListPagination
              page={page}
              pageSize={constructionProjectPageSize}
              total={total}
              onPageChange={setPage}
              disabled={loading || busy}
            />
          )
        }
      >
        <RegisterTable
          label={t("variationOrders.title")}
          rows={items}
          emptyMessage={t("variationOrders.empty")}
          onOpen={(item) => setSelectedId(item.id)}
          selectedId={selectedId}
          columns={[
            {
              header: t("variationOrders.field.title"),
              className: "w-1/2",
              cell: (item) => (
                <RecordName title={item.title} code={item.code} meta={[item.contractNumber]} />
              ),
            },
            {
              header: t("variationOrders.total"),
              className: "text-right",
              cell: (item) => (
                <span className="block font-mono font-semibold tabular-nums md:text-right">
                  {formatMoney(item.totalAmount, "VND")}
                </span>
              ),
            },
            {
              header: t("variationOrders.approver"),
              cell: (item) =>
                item.status === "Checked" || item.status === "Approved"
                  ? t(
                      item.requiresBoardApproval
                        ? "variationOrders.byBoard"
                        : "variationOrders.byPm",
                    )
                  : "—",
            },
            {
              header: t("variationOrders.statusLabel"),
              cell: (item) => (
                <ConstructionStatusBadge tone={VARIATION_ORDER_STATUS_TONE[item.status] ?? "muted"}>
                  {t(`variationOrders.status.${item.status}`)}
                </ConstructionStatusBadge>
              ),
            },
          ]}
        />
      </RegisterPanel>

      {selected ? (
        <section
          className="space-y-4 rounded-xl border border-border/80 border-t-[3px] border-t-warning/50 bg-card p-5 erp-surface"
          data-testid="variation-order-detail"
        >
          <div className="flex flex-wrap items-start justify-between gap-2">
            <div>
              <h2 className="flex flex-wrap items-center gap-2 text-base font-semibold">
                <span className="rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-mono text-xs font-medium text-warning-strong">
                  {selected.code}
                </span>
                <span>{selected.title}</span>
              </h2>
              <p className="mt-1 text-sm text-muted-foreground">{selected.reason}</p>
            </div>
            <ConstructionStatusBadge tone={VARIATION_ORDER_STATUS_TONE[selected.status] ?? "muted"}>
              {t(`variationOrders.status.${selected.status}`)}
            </ConstructionStatusBadge>
          </div>
          <dl className="grid gap-3 rounded-lg border border-border/60 bg-workspace/40 p-3.5 text-sm sm:grid-cols-2 lg:grid-cols-4">
            <div>
              <dt className="text-muted-foreground">{t("variationOrders.preparedBy")}</dt>
              <dd>{selected.preparedByName}</dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("variationOrders.checkedBy")}</dt>
              <dd>
                {selected.checkedByName
                  ? `${selected.checkedByName} · ${formatDate(selected.checkedAt, lang)}`
                  : "—"}
              </dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("variationOrders.approvedBy")}</dt>
              <dd>
                {selected.approvedByName
                  ? `${selected.approvedByName} · ${formatDate(selected.approvedAt, lang)}`
                  : "—"}
              </dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("variationOrders.total")}</dt>
              <dd className="font-semibold tabular-nums">
                {formatMoney(selected.totalAmount, "VND")}
              </dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("variationOrders.grossAbsoluteAmount")}</dt>
              <dd className="font-semibold tabular-nums">
                {formatMoney(selected.grossAbsoluteAmount, "VND")}
              </dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("variationOrders.priceImpact")}</dt>
              <dd>
                {t(
                  selected.changesContractPrice
                    ? "variationOrders.priceImpact.changes"
                    : "variationOrders.priceImpact.internal",
                )}
              </dd>
            </div>
          </dl>
          {selected.status === "Returned" && selected.returnReason ? (
            <p className="rounded-md border border-destructive/30 bg-destructive/5 p-2 text-sm">
              {t("variationOrders.returnedBecause", { reason: selected.returnReason })}
            </p>
          ) : null}
          {selected.status === "Approved" ? (
            <p className="rounded-md border border-success/30 bg-success-soft p-2 text-sm text-success-strong">
              {selected.changesContractPrice
                ? t("variationOrders.approvedResult", {
                    revision: selected.resultBoqRevisionNumber ?? "",
                    contract: selected.contractNumber,
                    status: t(
                      `variationOrders.appendixStatus.${selected.contractAppendixStatus ?? "Submitted"}`,
                    ),
                  })
                : t("variationOrders.approvedInternal", {
                    revision: selected.resultBoqRevisionNumber ?? "",
                  })}
            </p>
          ) : null}
          {selected.status === "Approved" && selected.changesContractPrice ? (
            <VariationOrderClientConfirmation
              key={selected.id}
              projectId={projectId}
              order={selected}
              canRecord={canCreate}
              busy={busy}
              error={actionError}
              onOpen={() => setActionError(null)}
              run={run}
            />
          ) : null}
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="text-left text-xs text-muted-foreground">
                <tr>
                  <th className="p-2">{t("variationOrders.line.item")}</th>
                  <th className="p-2 text-right">{t("variationOrders.line.current")}</th>
                  <th className="p-2 text-right">{t("variationOrders.line.delta")}</th>
                  <th className="p-2 text-right">{t("variationOrders.line.price")}</th>
                  <th className="p-2 text-right">{t("variationOrders.line.amount")}</th>
                </tr>
              </thead>
              <tbody>
                {selected.lines.map((line) => (
                  <tr key={line.id} className="border-t">
                    <td className="p-2">
                      <span className="font-medium">{line.itemCode}</span> · {line.description} (
                      {line.unit})
                      {line.projectBoqLineId ? null : (
                        <Badge variant="outline" className="ml-2">
                          {t("variationOrders.line.newBadge")}
                        </Badge>
                      )}
                    </td>
                    <td className="p-2 text-right tabular-nums">
                      {formatNumber(line.currentQuantity)}
                    </td>
                    <td className="p-2 text-right tabular-nums">
                      {line.quantityDelta > 0 ? "+" : ""}
                      {formatNumber(line.quantityDelta)}
                    </td>
                    <td className="p-2 text-right tabular-nums">
                      {formatMoney(line.unitPrice, "VND")}
                    </td>
                    <td className="p-2 text-right tabular-nums">
                      {formatMoney(line.amount, "VND")}
                      {line.boqAmount !== line.amount ? (
                        <p className="text-xs text-muted-foreground">
                          {t("variationOrders.line.boqAmount", {
                            amount: formatMoney(line.boqAmount, "VND"),
                          })}
                        </p>
                      ) : null}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className="flex flex-wrap gap-2">
            {(selected.status === "Draft" || selected.status === "Returned") && canCreate ? (
              <>
                <Button
                  variant="outline"
                  disabled={busy || selected.preparedByUserId !== userId}
                  onClick={() => setEditing(selected)}
                >
                  {t("common.edit")}
                </Button>
                <Button
                  disabled={busy || selected.preparedByUserId !== userId}
                  onClick={() =>
                    void run(
                      () => variationOrdersApi.submit(projectId, selected.id, selected.rowVersion),
                      t("variationOrders.submitted"),
                    )
                  }
                >
                  {t("variationOrders.submit")}
                </Button>
                {selected.preparedByUserId !== userId && <BlockedNote reason="notCreator" />}
              </>
            ) : null}
            {selected.status === "Submitted" && canCheck ? (
              <>
                <Button
                  disabled={busy || selected.preparedByUserId === userId}
                  onClick={() => setDeciding({ kind: "check", approved: true })}
                >
                  {t("variationOrders.check")}
                </Button>
                <Button
                  variant="outline"
                  disabled={busy || selected.preparedByUserId === userId}
                  onClick={() => setDeciding({ kind: "check", approved: false })}
                >
                  {t("variationOrders.return")}
                </Button>
                {selected.preparedByUserId === userId && <BlockedNote reason="ownRecord" />}
              </>
            ) : null}
            {selected.status === "Checked" && canApprove ? (
              <>
                <OnBehalfBadge name={decideOnBehalfOf} />
                <Button
                  disabled={busy || !!decideBlocked}
                  onClick={() => setDeciding({ kind: "decide", approved: true })}
                >
                  {t("variationOrders.approve")}
                </Button>
                <Button
                  variant="outline"
                  disabled={busy || !!decideBlocked}
                  onClick={() => setDeciding({ kind: "decide", approved: false })}
                >
                  {t("variationOrders.return")}
                </Button>
                {decideBlocked && <BlockedNote reason={decideBlocked} />}
              </>
            ) : null}
            {selected.status === "Checked" &&
            selected.requiresBoardApproval &&
            !canApproveOverLimit ? (
              <p className="text-sm text-muted-foreground">
                {t(
                  selected.approvalLimit == null
                    ? "approval.limit.boardRequiredUnset"
                    : "approval.limit.boardRequiredExceeded",
                  { limitName: "B" },
                )}
              </p>
            ) : null}
            {selected.status === "Checked" &&
            !selected.requiresBoardApproval &&
            !canApproveOverLimit &&
            decideOnBehalfOf === null &&
            references?.projectManagerUserId !== userId ? (
              <p className="text-sm text-muted-foreground">{t("variationOrders.waitPm")}</p>
            ) : null}
          </div>
          <DelegatedDecisionHistory
            source="VariationOrder"
            recordId={selected.id}
            version={selected.rowVersion}
            className="mt-3"
          />
        </section>
      ) : null}

      <Dialog
        open={deciding !== null}
        onOpenChange={(open) => {
          if (!open) {
            setDeciding(null);
            setReason("");
            setActionError(null);
          }
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {deciding?.approved
                ? t(deciding.kind === "check" ? "variationOrders.check" : "variationOrders.approve")
                : t("variationOrders.return")}
            </DialogTitle>
          </DialogHeader>
          {deciding?.approved && deciding.kind === "decide" ? (
            <p className="text-sm text-muted-foreground">
              {t(
                selected?.changesContractPrice === false
                  ? "variationOrders.approveHintInternal"
                  : "variationOrders.approveHint",
              )}
            </p>
          ) : null}
          {actionError ? (
            <p role="alert" className="text-sm text-danger-strong">
              {actionError}
            </p>
          ) : null}
          <div className="space-y-1.5">
            <Label htmlFor="vo-reason">
              {t(deciding?.approved ? "variationOrders.note" : "variationOrders.returnReason")}
            </Label>
            <Textarea
              id="vo-reason"
              value={reason}
              maxLength={1000}
              onChange={(e) => setReason(e.target.value)}
            />
          </div>
          <DialogFooter>
            <Button
              disabled={busy || !selected || (!deciding?.approved && reason.trim().length < 3)}
              onClick={async () => {
                if (!selected || !deciding) return;
                const call =
                  deciding.kind === "check" ? variationOrdersApi.check : variationOrdersApi.decide;
                const ok = await run(
                  () =>
                    call(
                      projectId,
                      selected.id,
                      deciding.approved,
                      reason.trim(),
                      selected.rowVersion,
                    ),
                  t(deciding.approved ? "variationOrders.saved" : "variationOrders.returned"),
                );
                if (ok) {
                  setDeciding(null);
                  setReason("");
                  if (deciding.approved && deciding.kind === "decide") void load();
                }
              }}
            >
              {t("common.confirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {editing && references ? (
        <VariationOrderForm
          references={references}
          initial={editing === "new" ? null : editing}
          busy={busy}
          onClose={() => setEditing(null)}
          onSave={async (draft) => {
            const ok = await run(
              () =>
                editing === "new"
                  ? variationOrdersApi.create(projectId, draft)
                  : variationOrdersApi.update(projectId, editing.id, {
                      ...draft,
                      rowVersion: editing.rowVersion,
                    }),
              t("variationOrders.saved"),
            );
            if (ok) setEditing(null);
          }}
          error={actionError}
        />
      ) : null}
    </div>
  );
}

interface LineState {
  key: number;
  projectBoqLineId: number | null;
  itemCode: string;
  description: string;
  unit: string;
  quantityDelta: string;
  unitPrice: string;
}

function VariationOrderForm({
  references,
  initial,
  busy,
  error,
  onClose,
  onSave,
}: {
  references: VariationOrderReferences;
  initial: VariationOrder | null;
  busy: boolean;
  error: string | null;
  onClose: () => void;
  onSave: (draft: {
    contractId: number;
    title: string;
    reason: string;
    changesContractPrice: boolean;
    lines: VariationOrderLineDraft[];
  }) => void;
}) {
  const { t, lang } = useI18n();
  const [contractId, setContractId] = useState(
    initial?.contractId ?? references.contracts[0]?.id ?? 0,
  );
  const [title, setTitle] = useState(initial?.title ?? "");
  const [reason, setReason] = useState(initial?.reason ?? "");
  const [changesContractPrice, setChangesContractPrice] = useState(
    initial?.changesContractPrice ?? true,
  );
  const [lines, setLines] = useState<LineState[]>(
    initial?.lines.map((line, index) => ({
      key: index,
      // A returned VO may predate the current BOQ: match its lines by item code.
      projectBoqLineId: line.projectBoqLineId
        ? (references.boqLines.find((boq) => boq.id === line.projectBoqLineId)?.id ??
          references.boqLines.find((boq) => boq.itemCode === line.itemCode)?.id ??
          null)
        : null,
      itemCode: line.itemCode,
      description: line.description,
      unit: line.unit,
      quantityDelta: String(line.quantityDelta),
      unitPrice: String(line.unitPrice),
    })) ?? [],
  );
  const [localError, setLocalError] = useState<string | null>(null);
  const update = (key: number, patch: Partial<LineState>) =>
    setLines((rows) => rows.map((row) => (row.key === key ? { ...row, ...patch } : row)));
  // Without a client price change a BOQ item keeps its BOQ price; an unpriced item still needs one.
  const boqPrice = (line: LineState) =>
    references.boqLines.find((x) => x.id === line.projectBoqLineId)?.budgetUnitPrice ?? 0;
  const lockedPrice = (line: LineState) => (changesContractPrice ? 0 : boqPrice(line));
  const storedPrice = (line: LineState) =>
    new Decimal(lockedPrice(line) || Number(line.unitPrice) || 0).toDecimalPlaces(4);
  const total = lines
    .reduce(
      (sum, line) =>
        sum.plus(
          storedPrice(line)
            .times(Number(line.quantityDelta) || 0)
            .toDecimalPlaces(2),
        ),
      new Decimal(0),
    )
    .toNumber();

  function submit(event: FormEvent) {
    event.preventDefault();
    if (!contractId || !title.trim() || !reason.trim() || lines.length === 0) {
      setLocalError(t("variationOrders.validation.required"));
      return;
    }
    if (
      lines.some(
        (line) =>
          !Number(line.quantityDelta) ||
          (!lockedPrice(line) &&
            ((boqPrice(line) !== 0 && line.unitPrice === "") || Number(line.unitPrice) < 0)) ||
          (!line.projectBoqLineId &&
            (!line.itemCode.trim() || !line.description.trim() || !line.unit.trim())),
      )
    ) {
      setLocalError(t("variationOrders.validation.lines"));
      return;
    }
    // The server keeps four decimals, so a smaller price counts as 0.
    const unpriced = lines.find((line) => !boqPrice(line) && storedPrice(line).isZero());
    if (unpriced) {
      const boq = references.boqLines.find((x) => x.id === unpriced.projectBoqLineId);
      setLocalError(
        boq
          ? t("variationOrders.error.VO_BOQ_PRICE_MISSING", { itemCode: boq.itemCode })
          : t("variationOrders.error.VO_NEW_ITEM_PRICE_REQUIRED", {
              itemCode: unpriced.itemCode.trim(),
            }),
      );
      return;
    }
    setLocalError(null);
    onSave({
      contractId,
      title: title.trim(),
      reason: reason.trim(),
      changesContractPrice,
      lines: lines.map((line) => ({
        projectBoqLineId: line.projectBoqLineId,
        itemCode: line.projectBoqLineId ? undefined : line.itemCode.trim(),
        description: line.projectBoqLineId ? undefined : line.description.trim(),
        unit: line.projectBoqLineId ? undefined : line.unit.trim(),
        quantityDelta: Number(line.quantityDelta),
        unitPrice: lockedPrice(line) ? null : Number(line.unitPrice),
      })),
    });
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-4xl">
        <DialogHeader>
          <DialogTitle>
            {initial ? `${initial.code} · ${t("common.edit")}` : t("variationOrders.new")}
          </DialogTitle>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4">
          {localError || error ? (
            <p role="alert" className="text-sm text-danger-strong">
              {localError ?? error}
            </p>
          ) : null}
          <div className="grid gap-3 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label htmlFor="vo-contract">{t("variationOrders.field.contract")}</Label>
              <Select
                value={contractId ? String(contractId) : undefined}
                onValueChange={(value) => setContractId(Number(value))}
              >
                <SelectTrigger id="vo-contract">
                  <SelectValue placeholder={t("variationOrders.choose")} />
                </SelectTrigger>
                <SelectContent>
                  {references.contracts.map((contract) => (
                    <SelectItem key={contract.id} value={String(contract.id)}>
                      {contract.contractNumber} · {contract.customerName}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
              {references.contracts.length === 0 ? (
                <p className="text-xs text-muted-foreground">{t("variationOrders.noContract")}</p>
              ) : null}
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="vo-title">{t("variationOrders.field.title")}</Label>
              <Input
                id="vo-title"
                value={title}
                maxLength={300}
                onChange={(e) => setTitle(e.target.value)}
              />
            </div>
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="vo-reason-field">{t("variationOrders.field.reason")}</Label>
            <Textarea
              id="vo-reason-field"
              value={reason}
              maxLength={4000}
              onChange={(e) => setReason(e.target.value)}
            />
          </div>
          <div className="space-y-1">
            <label className="flex items-center gap-2 text-sm font-medium">
              <Checkbox
                checked={changesContractPrice}
                onCheckedChange={(value) => setChangesContractPrice(!!value)}
              />
              {t("variationOrders.field.changesContractPrice")}
            </label>
            <p className="text-xs text-muted-foreground">
              {t("variationOrders.field.changesContractPriceHelp")}
            </p>
          </div>
          <div className="space-y-2">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <p className="text-sm font-medium">{t("variationOrders.lines")}</p>
              <div className="flex flex-wrap gap-2">
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() =>
                    setLines((rows) => [
                      ...rows,
                      {
                        key: Date.now(),
                        projectBoqLineId: references.boqLines[0]?.id ?? null,
                        itemCode: "",
                        description: "",
                        unit: "",
                        quantityDelta: "",
                        unitPrice: String(references.boqLines[0]?.budgetUnitPrice ?? ""),
                      },
                    ])
                  }
                >
                  <Plus className="mr-1 h-4 w-4" />
                  {t("variationOrders.addBoqLine")}
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() =>
                    setLines((rows) => [
                      ...rows,
                      {
                        key: Date.now(),
                        projectBoqLineId: null,
                        itemCode: "",
                        description: "",
                        unit: "",
                        quantityDelta: "",
                        unitPrice: "",
                      },
                    ])
                  }
                >
                  <FilePlus2 className="mr-1 h-4 w-4" />
                  {t("variationOrders.addNewItem")}
                </Button>
              </div>
            </div>
            {lines.map((line) => {
              const boq = references.boqLines.find((x) => x.id === line.projectBoqLineId);
              return (
                <div key={line.key} className="grid gap-2 rounded-md border p-3 sm:grid-cols-12">
                  {line.projectBoqLineId !== null ? (
                    <div className="space-y-1 sm:col-span-6">
                      <Label className="text-xs" htmlFor={`vo-line-${line.key}-item`}>
                        {t("variationOrders.line.item")}
                      </Label>
                      <Select
                        value={String(line.projectBoqLineId)}
                        onValueChange={(value) => {
                          const next = references.boqLines.find((x) => x.id === Number(value));
                          update(line.key, {
                            projectBoqLineId: Number(value),
                            unitPrice: String(next?.budgetUnitPrice ?? ""),
                          });
                        }}
                      >
                        <SelectTrigger id={`vo-line-${line.key}-item`}>
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          {references.boqLines.map((x) => (
                            <SelectItem key={x.id} value={String(x.id)}>
                              {x.itemCode} · {x.description} ({x.unit})
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                      {boq ? (
                        <p className="text-xs text-muted-foreground">
                          {t("variationOrders.line.usage", {
                            approved: formatNumber(boq.approvedQuantity),
                            committed: formatNumber(boq.committedQuantity),
                          })}
                        </p>
                      ) : null}
                    </div>
                  ) : (
                    <>
                      <div className="space-y-1 sm:col-span-2">
                        <Label className="text-xs" htmlFor={`vo-line-${line.key}-code`}>
                          {t("variationOrders.line.code")}
                        </Label>
                        <Input
                          id={`vo-line-${line.key}-code`}
                          value={line.itemCode}
                          maxLength={80}
                          onChange={(e) => update(line.key, { itemCode: e.target.value })}
                        />
                      </div>
                      <div className="space-y-1 sm:col-span-3">
                        <Label className="text-xs" htmlFor={`vo-line-${line.key}-description`}>
                          {t("variationOrders.line.description")}
                        </Label>
                        <Input
                          id={`vo-line-${line.key}-description`}
                          value={line.description}
                          maxLength={500}
                          onChange={(e) => update(line.key, { description: e.target.value })}
                        />
                      </div>
                      <div className="space-y-1 sm:col-span-1">
                        <Label className="text-xs" htmlFor={`vo-line-${line.key}-unit`}>
                          {t("variationOrders.line.unit")}
                        </Label>
                        <Input
                          id={`vo-line-${line.key}-unit`}
                          value={line.unit}
                          maxLength={50}
                          onChange={(e) => update(line.key, { unit: e.target.value })}
                        />
                      </div>
                    </>
                  )}
                  <div className="space-y-1 sm:col-span-2">
                    <Label className="text-xs" htmlFor={`vo-line-${line.key}-delta`}>
                      {t("variationOrders.line.delta")}
                    </Label>
                    <Input
                      id={`vo-line-${line.key}-delta`}
                      type="number"
                      step="any"
                      value={line.quantityDelta}
                      onChange={(e) => update(line.key, { quantityDelta: e.target.value })}
                    />
                  </div>
                  <div className="space-y-1 sm:col-span-3">
                    <Label className="text-xs" htmlFor={`vo-line-${line.key}-price`}>
                      {t("variationOrders.line.price")}
                    </Label>
                    <Input
                      id={`vo-line-${line.key}-price`}
                      type="number"
                      min={0}
                      step="any"
                      value={lockedPrice(line) || line.unitPrice}
                      disabled={!!lockedPrice(line)}
                      aria-describedby={
                        lockedPrice(line) ? `vo-line-${line.key}-price-hint` : undefined
                      }
                      onChange={(e) => update(line.key, { unitPrice: e.target.value })}
                    />
                    {lockedPrice(line) ? (
                      <p
                        id={`vo-line-${line.key}-price-hint`}
                        className="text-xs text-muted-foreground"
                      >
                        {t("variationOrders.line.priceLocked")}
                      </p>
                    ) : null}
                  </div>
                  <div className="flex items-end sm:col-span-1">
                    <Button
                      type="button"
                      variant="ghost"
                      size="icon"
                      aria-label={t("common.delete")}
                      onClick={() => setLines((rows) => rows.filter((row) => row.key !== line.key))}
                    >
                      <Trash2 className="h-4 w-4" />
                    </Button>
                  </div>
                </div>
              );
            })}
            <p className="text-right text-sm font-semibold">
              {t("variationOrders.total")}: {formatMoney(total, "VND")}
            </p>
          </div>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={busy}>
              {t("common.save")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
