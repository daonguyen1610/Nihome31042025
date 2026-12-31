import { isOverdue, formatInstantDate } from "./contractDetailShared";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import {
  ArrowDown,
  ArrowUp,
  CheckCircle2,
  Loader2,
  Pencil,
  Plus,
  Send,
  Trash2,
} from "lucide-react";
import { useI18n } from "@/lib/i18n";
import { formatMoney } from "@/lib/displaySettings";
import { cn } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { PageError } from "@/components/PageState";
import {
  type ContractResponse,
  type ContractDirection,
  type PaymentMilestoneStatus,
  type DesignReviewStage,
} from "@/services/adminApi";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { formatDate, MILESTONE_STATUS_STYLES, MilestoneDraft } from "./contractDetailShared";
import MilestonePaymentDemands from "./PaymentDemands";
import MilestoneReceipts from "./ContractReceipts";
import { useContractReceipts } from "./useContractReceipts";
import { usePaymentDemands } from "./usePaymentDemands";
import { groupNumber } from "@/lib/numberFormat";

/** Contract states in which the server asks a customer for money. */
const RECEIVABLE_STATUSES: ContractResponse["status"][] = [
  "Signed",
  "InProgress",
  "OnHold",
  "Settled",
];

export interface ScheduleTabProps {
  contract: ContractResponse;
  receiptTarget?: string | null;
  canManage: boolean;
  onMilestoneStatus: (milestoneId: number, next: PaymentMilestoneStatus) => Promise<void>;
  onEditActualPaymentDate: (milestoneId: number, actualPaymentDate?: string | null) => void;
  busyMilestoneId: number | null;
  /** A receipt changes the milestone status and the contract version. */
  onReceiptsChanged: () => void | Promise<void>;
}

export const ScheduleTab = ({
  contract,
  receiptTarget,
  canManage,
  onMilestoneStatus,
  onEditActualPaymentDate,
  busyMilestoneId,
  onReceiptsChanged,
}: ScheduleTabProps) => {
  const { t } = useI18n();
  const milestones = contract.paymentMilestones;
  const upstream = contract.direction === "Upstream";
  const demands = usePaymentDemands(contract.id);
  const billable = RECEIVABLE_STATUSES.includes(contract.status);
  const receivable = upstream && billable;
  const receipts = useContractReceipts(contract.id, upstream);
  const receiptsChanged = async () => {
    await Promise.all([receipts.reload(), demands.reload(), onReceiptsChanged()]);
  };
  const statusLabel = (status: PaymentMilestoneStatus) =>
    t(upstream ? `contracts.collectionStatus.${status}` : `contracts.milestoneStatus.${status}`);

  if (milestones.length === 0) {
    return (
      <div className="bg-blueprint-grid rounded-xl border border-dashed border-border p-8 text-center text-sm text-muted-foreground">
        {t("contracts.milestonesEmpty")}
      </div>
    );
  }

  return (
    <div className="space-y-3">
      {demands.error ? (
        <PageError message={demands.error} onRetry={() => void demands.reload()} />
      ) : null}
      {milestones.map((m) => {
        const overdue = billable && isOverdue(m.dueDate, m.status);
        const busy = busyMilestoneId === m.id;
        const unrequested =
          overdue &&
          receivable &&
          m.status === "Pending" &&
          (!m.opensOnDesignStage || Boolean(m.openedAt));
        return (
          <div
            key={m.id}
            className={cn(
              "erp-surface erp-surface-interactive rounded-xl border bg-card p-4",
              overdue ? "border-danger/45 ring-1 ring-danger/15" : "border-border",
            )}
          >
            <div className="flex flex-wrap items-start justify-between gap-2">
              <div className="min-w-0">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="rounded-md border border-border bg-workspace px-1.5 py-0.5 font-mono text-xs font-semibold text-foreground">
                    #{m.order}
                  </span>
                  <span className="truncate text-base font-semibold text-foreground">{m.name}</span>
                  <Badge className={cn("border", MILESTONE_STATUS_STYLES[m.status])}>
                    {statusLabel(m.status)}
                  </Badge>
                  {overdue ? (
                    <Badge className={STATUS_TONE_CLASSES.late}>
                      {unrequested
                        ? t("contracts.demand.overdueUnrequested")
                        : t("contracts.schedule.overdue")}
                    </Badge>
                  ) : null}
                </div>
                <div className="mt-2 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted-foreground">
                  <span className="font-mono text-sm font-semibold tabular-nums text-foreground">
                    {m.percentValue}% · {formatMoney(m.amount, contract.currency)}
                  </span>
                  <span className="font-mono tabular-nums">
                    • {t("contracts.milestone.dueDate")}: {formatDate(m.dueDate)}
                  </span>
                  {m.opensOnDesignStage ? (
                    <span>
                      •{" "}
                      {m.openedAt
                        ? t("contracts.milestone.openedByDesign", {
                            stage: t(`designProjects.stage.${m.opensOnDesignStage}`),
                            date: formatInstantDate(m.openedAt),
                          })
                        : t("contracts.milestone.waitingDesign", {
                            stage: t(`designProjects.stage.${m.opensOnDesignStage}`),
                          })}
                    </span>
                  ) : null}
                  {m.status === "Paid" ? (
                    <span className="font-mono font-medium tabular-nums text-success-strong">
                      •{" "}
                      {t(
                        upstream
                          ? "contracts.collection.actualDate"
                          : "contracts.milestone.actualPaymentDate",
                      )}
                      : {formatDate(m.actualPaymentDate)}
                    </span>
                  ) : null}
                </div>
              </div>
              {canManage ? (
                <div className="flex flex-wrap gap-2">
                  {m.status === "Pending" ? (
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={busy}
                      onClick={() => onMilestoneStatus(m.id, "Requested")}
                    >
                      {busy ? (
                        <Loader2 className="mr-1 h-3 w-3 animate-spin" />
                      ) : (
                        <Send className="mr-1 h-3 w-3" />
                      )}
                      {t(
                        upstream
                          ? "contracts.collection.markRequested"
                          : "contracts.schedule.markRequested",
                      )}
                    </Button>
                  ) : null}
                  {!upstream && (m.status === "Pending" || m.status === "Requested") ? (
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={busy}
                      onClick={() => onEditActualPaymentDate(m.id)}
                    >
                      {busy ? (
                        <Loader2 className="mr-1 h-3 w-3 animate-spin" />
                      ) : (
                        <CheckCircle2 className="mr-1 h-3 w-3" />
                      )}
                      {t("contracts.schedule.markPaid")}
                    </Button>
                  ) : null}
                  {!upstream && m.status === "Paid" ? (
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={busy}
                      onClick={() => onEditActualPaymentDate(m.id, m.actualPaymentDate)}
                    >
                      <Pencil className="mr-1 h-3 w-3" />
                      {t("contracts.schedule.editActualPaymentDate")}
                    </Button>
                  ) : null}
                  {m.status !== "Pending" && !(upstream && m.status === "Paid") ? (
                    <Button
                      size="sm"
                      variant="ghost"
                      disabled={busy}
                      onClick={() => onMilestoneStatus(m.id, "Pending")}
                    >
                      {t("contracts.schedule.revertPending")}
                    </Button>
                  ) : null}
                </div>
              ) : null}
            </div>
            {upstream ? (
              <MilestoneReceipts
                contract={contract}
                target={receiptTarget}
                milestone={m}
                receipts={receipts}
                onChanged={receiptsChanged}
              />
            ) : null}
            <MilestonePaymentDemands
              contractId={contract.id}
              demands={demands.items.filter((item) => item.milestoneId === m.id)}
              onChanged={demands.reload}
            />
          </div>
        );
      })}
    </div>
  );
};

const DESIGN_STAGES: DesignReviewStage[] = ["Concept", "BasicDesign", "ShopDrawing"];

export interface EditScheduleTabProps {
  value: number;
  currency: string;
  direction: ContractDirection;
  milestones: MilestoneDraft[];
  onChange: (milestones: MilestoneDraft[]) => void;
}

export const EditScheduleTab = ({
  value,
  currency,
  direction,
  milestones,
  onChange,
}: EditScheduleTabProps) => {
  const { t } = useI18n();
  const total = milestones.reduce((sum, milestone) => sum + milestone.percentValue, 0);
  const totalValid = milestones.length === 0 || Math.abs(total - 100) <= 0.01;
  const patch = (index: number, next: Partial<MilestoneDraft>) =>
    onChange(
      milestones.map((milestone, current) =>
        current === index ? { ...milestone, ...next } : milestone,
      ),
    );
  const move = (index: number, direction: -1 | 1) => {
    const target = index + direction;
    if (target < 0 || target >= milestones.length) return;
    const next = [...milestones];
    [next[index], next[target]] = [next[target], next[index]];
    onChange(next.map((milestone, current) => ({ ...milestone, order: current + 1 })));
  };

  return (
    <div className="space-y-3">
      <div className="flex justify-end">
        <Button
          type="button"
          size="sm"
          variant="outline"
          onClick={() =>
            onChange([
              ...milestones,
              {
                order: milestones.length + 1,
                name: "",
                percentValue: 0,
                dueDate: "",
                actualPaymentDate: "",
                status: "Pending",
                responsibleAccountantUserId: null,
                requestedAt: null,
                note: "",
                opensOnDesignStage: null,
                openedAt: null,
              },
            ])
          }
        >
          <Plus className="mr-1 h-4 w-4" />
          {t("contracts.addMilestone")}
        </Button>
      </div>
      {milestones.length === 0 ? (
        <div className="bg-blueprint-grid rounded-xl border border-dashed border-border p-8 text-center text-sm text-muted-foreground">
          {t("contracts.milestonesEmpty")}
        </div>
      ) : (
        milestones.map((milestone, index) => {
          const amount = Math.round(value * milestone.percentValue) / 100;
          return (
            <div
              key={index}
              className="erp-surface space-y-3 rounded-xl border border-border bg-card p-4"
              data-testid={`contract-detail-milestone-${index}`}
            >
              <div className="flex items-center justify-between gap-2">
                <span className="rounded-md border border-border bg-workspace px-1.5 py-0.5 font-mono text-xs font-semibold text-foreground">
                  #{groupNumber(index + 1)}
                </span>
                <div className="flex gap-1">
                  <Button
                    type="button"
                    size="icon"
                    variant="ghost"
                    className="h-11 w-11 sm:h-8 sm:w-8"
                    disabled={index === 0}
                    onClick={() => move(index, -1)}
                    aria-label={t("workflow.moveUp")}
                  >
                    <ArrowUp className="h-4 w-4" />
                  </Button>
                  <Button
                    type="button"
                    size="icon"
                    variant="ghost"
                    className="h-11 w-11 sm:h-8 sm:w-8"
                    disabled={index === milestones.length - 1}
                    onClick={() => move(index, 1)}
                    aria-label={t("workflow.moveDown")}
                  >
                    <ArrowDown className="h-4 w-4" />
                  </Button>
                  <Button
                    type="button"
                    size="icon"
                    variant="ghost"
                    className="h-11 w-11 text-destructive hover:text-destructive sm:h-8 sm:w-8"
                    onClick={() =>
                      onChange(
                        milestones
                          .filter((_, current) => current !== index)
                          .map((item, current) => ({ ...item, order: current + 1 })),
                      )
                    }
                    aria-label={t("common.delete")}
                  >
                    <Trash2 className="h-4 w-4" />
                  </Button>
                </div>
              </div>
              <div className="grid gap-3 sm:grid-cols-2">
                <div className="space-y-1.5">
                  <Label htmlFor={`milestone-name-${index}`}>
                    {t("contracts.milestone.name")} *
                  </Label>
                  <Input
                    id={`milestone-name-${index}`}
                    value={milestone.name}
                    onChange={(event) => patch(index, { name: event.target.value })}
                  />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor={`milestone-percent-${index}`}>
                    {t("contracts.milestone.percent")} *
                  </Label>
                  <Input
                    id={`milestone-percent-${index}`}
                    type="number"
                    min={0}
                    max={100}
                    step="0.01"
                    value={milestone.percentValue}
                    onChange={(event) =>
                      patch(index, { percentValue: Number(event.target.value) || 0 })
                    }
                  />
                  <p className="text-xs text-muted-foreground">≈ {formatMoney(amount, currency)}</p>
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor={`milestone-due-${index}`}>
                    {t("contracts.milestone.dueDate")}
                  </Label>
                  <Input
                    id={`milestone-due-${index}`}
                    type="date"
                    value={milestone.dueDate}
                    onChange={(event) => patch(index, { dueDate: event.target.value })}
                  />
                </div>
                {direction === "Upstream" && (
                  <div className="space-y-1.5">
                    <Label htmlFor={`milestone-design-stage-${index}`}>
                      {t("contracts.milestone.opensOnDesignStage")}
                    </Label>
                    <Select
                      value={milestone.opensOnDesignStage ?? "none"}
                      disabled={milestone.openedAt != null}
                      onValueChange={(next) =>
                        patch(index, {
                          opensOnDesignStage: next === "none" ? null : (next as DesignReviewStage),
                        })
                      }
                    >
                      <SelectTrigger
                        id={`milestone-design-stage-${index}`}
                        aria-describedby={`milestone-design-stage-hint-${index}`}
                      >
                        <SelectValue />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value="none">
                          {t("contracts.milestone.opensOnDesignStageNone")}
                        </SelectItem>
                        {DESIGN_STAGES.map((stage) => (
                          <SelectItem key={stage} value={stage}>
                            {t(`designProjects.stage.${stage}`)}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                    <p
                      id={`milestone-design-stage-hint-${index}`}
                      className="text-xs text-muted-foreground"
                    >
                      {milestone.openedAt
                        ? t("contracts.milestone.openedByDesign", {
                            stage: t(`designProjects.stage.${milestone.opensOnDesignStage}`),
                            date: formatInstantDate(milestone.openedAt),
                          })
                        : t("contracts.milestone.opensOnDesignStageHint")}
                    </p>
                  </div>
                )}
                <div className="space-y-1.5">
                  <span>{t("contracts.milestone.status")}</span>
                  <div className="flex h-10 items-center">
                    <Badge variant="outline">
                      {t(
                        direction === "Upstream"
                          ? `contracts.collectionStatus.${milestone.status}`
                          : `contracts.milestoneStatus.${milestone.status}`,
                      )}
                    </Badge>
                  </div>
                </div>
                {milestone.status === "Paid" ? (
                  <div className="space-y-1.5">
                    <Label htmlFor={`milestone-actual-${index}`}>
                      {t(
                        direction === "Upstream"
                          ? "contracts.collection.actualDate"
                          : "contracts.milestone.actualPaymentDate",
                      )}{" "}
                      *
                    </Label>
                    <Input
                      id={`milestone-actual-${index}`}
                      type="date"
                      value={milestone.actualPaymentDate}
                      readOnly
                    />
                  </div>
                ) : null}
              </div>
            </div>
          );
        })
      )}
      {milestones.length > 0 ? (
        <div
          className={cn(
            "flex items-center justify-between rounded px-3 py-2 text-sm",
            totalValid
              ? "bg-success-soft text-success-strong"
              : "bg-destructive/10 text-destructive",
          )}
        >
          <span>{t("contracts.milestonesSum")}</span>
          <span className="font-semibold">{total.toFixed(2)}% / 100%</span>
        </div>
      ) : null}
    </div>
  );
};
