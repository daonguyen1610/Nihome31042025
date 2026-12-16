import { useI18n } from "@/lib/i18n";
import { ConstructionStatusBadge } from "@/pages/admin/construction/constructionUi";
import type { StatusTone } from "@/pages/admin/construction/constructionStatus";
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

export function EquipmentStatusPill({ status }: { status: EquipmentStatus }) {
  const { t } = useI18n();
  return (
    <ConstructionStatusBadge tone={EQUIPMENT_TONE[status]}>
      {t(`equipment.status.${status}`)}
    </ConstructionStatusBadge>
  );
}

export function TransferStatusPill({ status }: { status: EquipmentTransferStatus }) {
  const { t } = useI18n();
  return (
    <ConstructionStatusBadge tone={TRANSFER_TONE[status]}>
      {t(`equipment.transferStatus.${status}`)}
    </ConstructionStatusBadge>
  );
}

export function RequestStatusPill({ status }: { status: EquipmentRequestStatus }) {
  const { t } = useI18n();
  return (
    <ConstructionStatusBadge tone={REQUEST_TONE[status]}>
      {t(`equipment.requestStatus.${status}`)}
    </ConstructionStatusBadge>
  );
}

/** The word, not the colour, says a service day has passed. */
export function OverdueBadge({ item }: { item: EquipmentListItem }) {
  const { t } = useI18n();
  return item.serviceOverdue ? (
    <ConstructionStatusBadge tone="danger">
      {t(`equipment.overdue.${item.serviceKind}`)}
    </ConstructionStatusBadge>
  ) : null;
}
