import type { ReactNode } from "react";
import { OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import { PersonChip } from "@/components/admin/PersonChip";
import { Button } from "@/components/ui/button";
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatDateTime } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import {
  equipmentApi,
  type EquipmentDetail,
  type EquipmentRequest,
  type EquipmentTransfer,
} from "@/services/equipmentApi";
import {
  EquipmentStatusPill,
  OverdueBadge,
  RequestStatusPill,
  TransferStatusPill,
} from "./equipmentUi";
import { usePlaceLabel } from "./usePlaceLabel";

// Staff read when a paper was raised, not to the second.
const TO_THE_MINUTE: Intl.DateTimeFormatOptions = {
  year: "numeric",
  month: "numeric",
  day: "numeric",
  hour: "2-digit",
  minute: "2-digit",
};

/** The dialogs a machine can open; the page owns them so a failed save keeps what was typed. */
export type EquipmentDialogKind =
  // The version when the form opened: a save after someone else's change stays refused.
  | { kind: "edit"; rowVersion: string }
  | { kind: "transfer" }
  | { kind: "request" }
  | { kind: "serviceLog" }
  | { kind: "retire" }
  | { kind: "confirmTransfer"; transfer: EquipmentTransfer }
  | { kind: "cancelTransfer"; transfer: EquipmentTransfer }
  | { kind: "cancelRequest"; request: EquipmentRequest }
  | { kind: "completeRequest"; request: EquipmentRequest };

export type RunEquipmentAction = (
  action: () => Promise<{ data: EquipmentDetail }>,
  message: string,
) => Promise<boolean>;

interface SheetProps {
  detail: EquipmentDetail | null;
  loading: boolean;
  busy: boolean;
  error: string | null;
  onOpenDialog: (dialog: EquipmentDialogKind) => void;
  onRun: RunEquipmentAction;
  onClose: () => void;
}

export function EquipmentDetailSheet({
  detail,
  loading,
  busy,
  error,
  onClose,
  ...rest
}: SheetProps) {
  const { t } = useI18n();
  const open = detail !== null || loading;
  return (
    // While a save is running the panel stays open, so a second tap or Esc cannot hide the result.
    <Sheet open={open} onOpenChange={(next) => (next || busy ? null : onClose())}>
      <SheetContent className="w-full overflow-y-auto sm:max-w-xl" data-testid="equipment-detail">
        {detail ? (
          <Detail detail={detail} busy={busy} error={error} {...rest} />
        ) : (
          <SheetHeader className="text-left">
            <SheetTitle>{t("common.loading")}</SheetTitle>
            <SheetDescription className="sr-only">{t("common.loading")}</SheetDescription>
          </SheetHeader>
        )}
      </SheetContent>
    </Sheet>
  );
}

function Detail({
  detail,
  busy,
  error,
  onOpenDialog,
  onRun,
}: Omit<SheetProps, "loading" | "onClose"> & { detail: EquipmentDetail }) {
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const placeLabel = usePlaceLabel();
  const onBehalfOf = useOnBehalfDecisions();
  const { item } = detail;
  const retired = item.status === "Retired";
  // Why the machine cannot move or take a new request right now; a missing button always has its reason beside it.
  const blockedReason = retired
    ? "retired"
    : item.status === "InService"
      ? "inService"
      : item.hasPendingTransfer
        ? "pendingTransfer"
        : item.openRequestKind
          ? "openRequest"
          : null;
  const canTransfer = has(ADMIN_PERMS.equipmentTransfer);
  const canRequest = has(ADMIN_PERMS.equipmentRequest);
  const canManage = has(ADMIN_PERMS.equipmentManage);

  const transfersSection = (
    <Section
      title={t("equipment.transfers.title")}
      empty={t("equipment.transfers.empty")}
      count={detail.transfers.length}
    >
      {detail.transfers.map((transfer) => {
        // The delegation list is read once, so a decided transfer must not keep offering the decision.
        const decidesFor =
          transfer.status === "Pending" ? onBehalfOf("EquipmentTransfer", transfer.id) : null;
        return (
          <li key={transfer.id} className="space-y-2 py-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span className="font-medium">
                {placeLabel(transfer.from)} → {placeLabel(transfer.to)}
              </span>
              <TransferStatusPill status={transfer.status} />
            </div>
            <p className="text-xs text-muted-foreground">
              {t("equipment.transfers.by", {
                name: transfer.createdByName,
                date: formatDateTime(transfer.createdAt, lang, TO_THE_MINUTE),
              })}
              {" · "}
              {t("equipment.transfers.confirmer", { name: transfer.confirmerName })}
            </p>
            {transfer.note ? <p className="text-sm">{transfer.note}</p> : null}
            {transfer.conditionOnReceipt ? (
              <p className="text-sm">
                {t("equipment.transfers.condition", { text: transfer.conditionOnReceipt })}
              </p>
            ) : null}
            <OnBehalfBadge name={decidesFor} />
            <div className="flex flex-wrap gap-2">
              {transfer.canConfirm || decidesFor ? (
                <Button
                  disabled={busy}
                  onClick={() => onOpenDialog({ kind: "confirmTransfer", transfer })}
                >
                  {t("equipment.action.confirmReceipt")}
                </Button>
              ) : null}
              {transfer.canCancel ? (
                <Button
                  variant="outline"
                  disabled={busy}
                  onClick={() => onOpenDialog({ kind: "cancelTransfer", transfer })}
                >
                  {t("equipment.action.cancelTransfer")}
                </Button>
              ) : null}
            </div>
          </li>
        );
      })}
    </Section>
  );
  const requestsSection = (
    <Section
      title={t("equipment.requests.title")}
      empty={t("equipment.requests.empty")}
      count={detail.requests.length}
    >
      {detail.requests.map((request) => (
        <li key={request.id} className="space-y-2 py-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <span className="font-medium">{t(`equipment.requestKind.${request.kind}`)}</span>
            <RequestStatusPill status={request.status} />
          </div>
          <p className="text-sm">{request.description}</p>
          <p className="text-xs text-muted-foreground">
            {t("equipment.requests.by", {
              name: request.requestedByName,
              date: formatDateTime(request.requestedAt, lang, TO_THE_MINUTE),
            })}
            {request.handlerName
              ? ` · ${t("equipment.requests.handler", { name: request.handlerName })}`
              : ""}
          </p>
          {request.conditionAfter ? (
            <p className="text-sm">
              {t("equipment.requests.conditionAfter", { text: request.conditionAfter })}
            </p>
          ) : null}
          <div className="flex flex-wrap gap-2">
            {request.canAccept ? (
              <Button
                disabled={busy}
                onClick={() =>
                  void onRun(
                    () => equipmentApi.acceptRequest(request.id, request.rowVersion),
                    t("equipment.requests.accepted"),
                  )
                }
              >
                {t("equipment.action.accept")}
              </Button>
            ) : null}
            {request.canComplete ? (
              <Button
                disabled={busy}
                onClick={() => onOpenDialog({ kind: "completeRequest", request })}
              >
                {t("equipment.action.complete")}
              </Button>
            ) : null}
            {request.canCancel ? (
              <Button
                variant="outline"
                disabled={busy}
                onClick={() => onOpenDialog({ kind: "cancelRequest", request })}
              >
                {t("equipment.action.cancelRequest")}
              </Button>
            ) : null}
          </div>
        </li>
      ))}
    </Section>
  );
  // The paper that waits for someone comes first, so the next step is not buried under old history.
  const requestsFirst = detail.requests.some(
    (x) => x.status === "Open" || x.status === "InProgress",
  );

  return (
    <div className="space-y-5">
      <SheetHeader className="text-left">
        <SheetTitle className="flex flex-wrap items-center gap-x-2.5 gap-y-1 pr-7">
          <span className="rounded-md border border-orange-200/80 bg-orange-50/80 px-2 py-0.5 font-mono text-xs font-semibold tabular-nums text-orange-800">
            {item.code}
          </span>
          <EquipmentStatusPill status={item.status} />
          <OverdueBadge item={item} />
        </SheetTitle>
        <SheetDescription className="pt-0.5 text-sm font-medium text-foreground">
          {item.name}
          <span className="font-normal text-muted-foreground">
            {" "}
            · {t(`equipment.kind.${item.kind}`)}
          </span>
        </SheetDescription>
      </SheetHeader>

      {error ? (
        <p role="alert" className="rounded-md bg-danger-soft px-3 py-2 text-sm text-danger-strong">
          {error}
        </p>
      ) : null}

      <dl className="grid gap-x-4 gap-y-3 rounded-xl border border-border/70 bg-workspace/45 p-3.5 text-sm sm:grid-cols-2">
        <Fact label={t("equipment.field.place")}>{placeLabel(item.place)}</Fact>
        <Fact label={t("equipment.field.holder")}>
          <PersonChip name={item.holderName} size="xs" />
        </Fact>
        <Fact label={t("equipment.field.serial")}>
          <span className="font-mono text-xs">{item.serialNumber ?? "—"}</span>
        </Fact>
        <Fact label={t("equipment.field.purchasedOn")}>
          <span className="font-mono text-xs">
            {detail.purchasedOn ? formatDate(detail.purchasedOn, lang) : "—"}
          </span>
        </Fact>
        <Fact label={t("equipment.field.cycle")}>
          {detail.serviceCycleMonths
            ? t("equipment.cycleMonths", { months: detail.serviceCycleMonths })
            : t("equipment.noSchedule")}
        </Fact>
        <Fact label={t(`equipment.nextDue.${item.serviceKind}`)}>
          <span className="font-mono text-xs">
            {item.nextServiceDueOn ? formatDate(item.nextServiceDueOn, lang) : "—"}
          </span>
        </Fact>
        <Fact label={t("equipment.field.condition")} wide>
          {detail.condition ?? "—"}
        </Fact>
      </dl>

      <div className="flex flex-wrap gap-2">
        {canTransfer && !blockedReason ? (
          <Button
            variant="outline"
            disabled={busy}
            onClick={() => onOpenDialog({ kind: "transfer" })}
          >
            {t("equipment.action.transfer")}
          </Button>
        ) : null}
        {canRequest && !retired && !item.hasPendingTransfer && !item.openRequestKind ? (
          <Button
            variant="outline"
            disabled={busy}
            onClick={() => onOpenDialog({ kind: "request" })}
          >
            {t("equipment.action.request")}
          </Button>
        ) : null}
        {canManage && !retired ? (
          <Button
            variant="outline"
            disabled={busy}
            onClick={() => onOpenDialog({ kind: "serviceLog" })}
          >
            {t(`equipment.action.recordService.${item.serviceKind}`)}
          </Button>
        ) : null}
        {/* Changing the card sits apart from the daily actions, and its buttons wrap together. */}
        <div className="flex gap-2">
          {canManage && !retired ? (
            <Button
              variant="outline"
              disabled={busy}
              onClick={() => onOpenDialog({ kind: "edit", rowVersion: item.rowVersion })}
            >
              {t("common.edit")}
            </Button>
          ) : null}
          {canManage && retired ? (
            <Button
              variant="outline"
              disabled={busy}
              onClick={() =>
                void onRun(
                  () => equipmentApi.reactivate(item.id, item.rowVersion),
                  t("equipment.reactivated"),
                )
              }
            >
              {t("equipment.action.reactivate")}
            </Button>
          ) : null}
          {canManage && !retired ? (
            <Button
              variant="ghost"
              disabled={busy}
              onClick={() => onOpenDialog({ kind: "retire" })}
            >
              {t("equipment.action.retire")}
            </Button>
          ) : null}
        </div>
      </div>
      {blockedReason && (canTransfer || canRequest) ? (
        <p className="text-sm text-muted-foreground">{t(`equipment.blocked.${blockedReason}`)}</p>
      ) : null}

      {requestsFirst ? requestsSection : transfersSection}

      {requestsFirst ? transfersSection : requestsSection}

      <Section
        title={t("equipment.logs.title")}
        empty={t("equipment.logs.empty")}
        count={detail.serviceLogs.length}
      >
        {detail.serviceLogs.map((log) => (
          <li key={log.id} className="space-y-1 py-3 text-sm">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span className="font-medium">{t(`equipment.serviceKind.${log.kind}`)}</span>
              <span className="tabular-nums text-muted-foreground">
                {formatDate(log.doneOn, lang)}
              </span>
            </div>
            {log.note ? <p>{log.note}</p> : null}
            <p className="text-xs text-muted-foreground">{log.recordedByName}</p>
          </li>
        ))}
      </Section>
    </div>
  );
}

function Fact({ label, wide, children }: { label: string; wide?: boolean; children: ReactNode }) {
  return (
    <div className={wide ? "sm:col-span-2" : undefined}>
      <dt className="text-xs text-muted-foreground">{label}</dt>
      <dd className="mt-0.5 break-words">{children}</dd>
    </div>
  );
}

function Section({
  title,
  empty,
  count,
  children,
}: {
  title: string;
  empty: string;
  count: number;
  children: ReactNode;
}) {
  return (
    <section className="space-y-1">
      <h3 className="text-sm font-semibold">{title}</h3>
      {count === 0 ? (
        <p className="text-sm text-muted-foreground">{empty}</p>
      ) : (
        <ul className="divide-y rounded-lg border px-3">{children}</ul>
      )}
    </section>
  );
}
