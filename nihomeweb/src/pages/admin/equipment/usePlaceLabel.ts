import { useI18n } from "@/lib/i18n";
import type { EquipmentPlace } from "@/services/equipmentApi";

/** A project by its code and name, or the company warehouse. */
export function usePlaceLabel() {
  const { t } = useI18n();
  return (place: EquipmentPlace) =>
    place.projectId === null
      ? t("equipment.place.company")
      : `${place.projectCode ?? ""} · ${place.projectName ?? ""}`;
}
