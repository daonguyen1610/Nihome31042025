import { useI18n } from "@/lib/i18n";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import type {
  EquipmentListItem,
  EquipmentRequestStatus,
  EquipmentStatus,
  EquipmentTransferStatus,
} from "@/services/equipmentApi";

const EQUIPMENT_TONE: Record<EquipmentStatus, StatusTone> = {
  Active: "success",
  InService: "warning",
  Retired: "muted",
};

const TRANSFER_TONE: Record<EquipmentTransferStatus, StatusTone> = {
  Pending: "warning",
  Confirmed: "success",
  Cancelled: "muted",
};

const REQUEST_TONE: Record<EquipmentRequestStatus, StatusTone> = {
  Open: "warning",
  InProgress: "info",
  Done: "success",
  Cancelled: "muted",
};

export function EquipmentCode({ code }: { code: string }) {
  return (
    <span className="rounded-md border border-info/30 bg-info-soft px-2 py-0.5 font-mono text-xs font-medium tabular-nums text-info-strong">
      {code}
    </span>
  );
}

export function EquipmentStatusPill({ status }: { status: EquipmentStatus }) {
  const { t } = useI18n();
  return <StatusPill tone={EQUIPMENT_TONE[status]}>{t(`equipment.status.${status}`)}</StatusPill>;
}

export function TransferStatusPill({ status }: { status: EquipmentTransferStatus }) {
  const { t } = useI18n();
  return (
    <StatusPill tone={TRANSFER_TONE[status]}>{t(`equipment.transferStatus.${status}`)}</StatusPill>
  );
}

export function RequestStatusPill({ status }: { status: EquipmentRequestStatus }) {
  const { t } = useI18n();
  return (
    <StatusPill tone={REQUEST_TONE[status]}>{t(`equipment.requestStatus.${status}`)}</StatusPill>
  );
}

/** The word, not the colour, says a service day has passed. */
export function OverdueBadge({ item }: { item: EquipmentListItem }) {
  const { t } = useI18n();
  return item.serviceOverdue ? (
    <StatusPill tone="danger">{t(`equipment.overdue.${item.serviceKind}`)}</StatusPill>
  ) : null;
}
