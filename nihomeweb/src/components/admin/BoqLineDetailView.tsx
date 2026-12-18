import { formatMoney } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import type { ProjectBoqLineDetail } from "@/services/adminApi";

const TEXT_FIELDS = ["customerCode", "brand", "workCode", "note"] as const;
const MONEY_FIELDS = [
  "materialUnitPrice",
  "labourUnitPrice",
  "materialAmount",
  "labourAmount",
] as const;
// The three Dự trù columns are plain numbers (decision 18/12/2026), shown without a currency.
const PLANNED_FIELDS = ["plannedMaterial", "plannedLabour", "plannedMachine"] as const;

// The columns of the 18-column template that are not part of the main table. Closed by default so
// a long BOQ stays readable; only the columns that hold a value are listed.
export function BoqLineDetailView({
  detail,
  currency,
}: {
  detail?: ProjectBoqLineDetail | null;
  currency: string;
}) {
  const { t } = useI18n();
  if (!detail) return null;
  const texts = TEXT_FIELDS.filter((field) => detail[field]);
  // A 0 in these columns is a blank cell in the customer's files, so it is not worth a line.
  const moneys = MONEY_FIELDS.filter((field) => Boolean(detail[field]));
  const planned = PLANNED_FIELDS.filter((field) => Boolean(detail[field]));
  if (texts.length === 0 && moneys.length === 0 && planned.length === 0 && !detail.isMaterial)
    return null;
  return (
    <details className="mt-1.5 text-xs" data-testid="boq-line-detail">
      <summary className="inline-flex cursor-pointer select-none items-center gap-1 rounded text-muted-foreground transition-colors hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
        {t("boqWorkbook.detail.toggle")}
      </summary>
      <dl className="mt-2 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
        {detail.isMaterial && (
          <>
            <dt className="text-muted-foreground">{t("boqWorkbook.detail.isMaterial")}</dt>
            <dd>{t("common.yes")}</dd>
          </>
        )}
        {texts.map((field) => (
          <div className="contents" key={field}>
            <dt className="text-muted-foreground">{t(`boqWorkbook.detail.${field}`)}</dt>
            <dd className="break-words">{detail[field]}</dd>
          </div>
        ))}
        {moneys.map((field) => (
          <div className="contents" key={field}>
            <dt className="text-muted-foreground">{t(`boqWorkbook.detail.${field}`)}</dt>
            <dd className="tabular-nums">{formatMoney(detail[field] ?? 0, currency)}</dd>
          </div>
        ))}
        {planned.map((field) => (
          <div className="contents" key={field}>
            <dt className="text-muted-foreground">{t(`boqWorkbook.detail.${field}`)}</dt>
            <dd className="tabular-nums">{groupNumber(detail[field])}</dd>
          </div>
        ))}
      </dl>
    </details>
  );
}
