import { useCallback, useMemo } from "react";
import { useI18n } from "@/lib/i18n";
import type { KpiMetricUnit } from "@/services/adminApi";

/** A measured value with its unit, so 24 reads "24 hours" and 50 reads "50%". */
export const useKpiValueFormat = () => {
  const { t, lang } = useI18n();
  const number = useMemo(() => new Intl.NumberFormat(lang, { maximumFractionDigits: 2 }), [lang]);
  return useCallback(
    (value: number | null | undefined, unit: KpiMetricUnit) =>
      value == null ? "—" : t(`kpi.unit.${unit}`, { value: number.format(value) }),
    [number, t],
  );
};
