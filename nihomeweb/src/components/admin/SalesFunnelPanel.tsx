import { useCallback, useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { adminApi, type SalesFunnelResponse } from "@/services/adminApi";
import { useI18n } from "@/lib/i18n";
import { useUiError } from "@/hooks/useUiError";
import { formatDate, formatNumber, todayIsoDate } from "@/lib/displaySettings";
import { InlineWarning, ListSkeleton } from "@/components/PageState";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";

type RangeKey = "30" | "90" | "year";

const shiftIsoDate = (iso: string, days: number) => {
  const date = new Date(`${iso}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
};

const rangeFor = (key: RangeKey) => {
  const to = todayIsoDate();
  if (key === "year") return { from: `${to.slice(0, 4)}-01-01`, to };
  return { from: shiftIsoDate(to, -(Number(key) - 1)), to };
};

/** Sales funnel on the dashboard: how leads turn into opportunities, wins and signed contracts. */
// Vibrant executive funnel progression: Sky -> Cobalt -> Indigo -> Amber -> Emerald.
const FUNNEL_SHADES = ["#0EA5E9", "#2563EB", "#6366F1", "#F59E0B", "#10B981"];

export function SalesFunnelPanel() {
  const { t } = useI18n();
  const uiError = useUiError();
  const [range, setRange] = useState<RangeKey>("90");
  const [data, setData] = useState<SalesFunnelResponse | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      setData((await adminApi.getSalesFunnel(rangeFor(range))).data);
    } catch (reason) {
      setError(uiError(reason));
    }
  }, [range, uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  const steps = data
    ? [
        { key: "leads", value: data.leadsCreated, to: "/admin/leads" },
        { key: "converted", value: data.leadsConverted, to: "/admin/leads" },
        { key: "opportunities", value: data.opportunitiesCreated, to: "/admin/opportunities" },
        { key: "won", value: data.opportunitiesWon, to: "/admin/opportunities" },
        { key: "contracts", value: data.contractsSigned, to: "/admin/contracts" },
      ]
    : [];
  const max = Math.max(1, ...steps.map((step) => step.value));
  const rate = (value: number | null) =>
    value === null ? "—" : `${formatNumber(value, undefined, { maximumFractionDigits: 1 })}%`;

  return (
    <section
      className="erp-surface flex h-full flex-col overflow-hidden rounded-xl border border-border/85 bg-card"
      aria-labelledby="sales-funnel-title"
    >
      <div className="flex flex-wrap items-center justify-between gap-2.5 border-b border-border/80 bg-workspace/70 px-4 py-3">
        <div className="min-w-0">
          <h2 id="sales-funnel-title" className="text-sm font-semibold tracking-tight">
            {t("dash.funnel.title")}
          </h2>
          {data && (
            <p className="mt-0.5 text-[11px] text-muted-foreground">
              {formatDate(data.from)} – {formatDate(data.to)} ·{" "}
              {t(data.includesAllOwners ? "dash.funnel.scopeAll" : "dash.funnel.scopeOwn")}
            </p>
          )}
        </div>
        <Select value={range} onValueChange={(value) => setRange(value as RangeKey)}>
          <SelectTrigger className="h-8 w-32 bg-card text-xs" aria-label={t("dash.funnel.range")}>
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="30">{t("dash.funnel.range30")}</SelectItem>
            <SelectItem value="90">{t("dash.funnel.range90")}</SelectItem>
            <SelectItem value="year">{t("dash.funnel.rangeYear")}</SelectItem>
          </SelectContent>
        </Select>
      </div>

      {error ? (
        <div className="p-4">
          <InlineWarning message={error} onRetry={() => void load()} />
        </div>
      ) : !data ? (
        <div className="p-4">
          <ListSkeleton rows={4} />
        </div>
      ) : (
        <div className="flex flex-1 flex-col">
          <dl className="grid grid-cols-3 divide-x divide-border/80 border-b border-border/80">
            <div className="flex flex-col justify-between border-t-[3px] border-t-info/50 px-4 py-3">
              <dt className="text-[11px] font-medium leading-snug text-muted-foreground">
                {t("dash.funnel.conversionRate")}
              </dt>
              <dd className="mt-1.5 text-xl font-semibold leading-none tracking-tight tabular-nums text-foreground">
                {rate(data.leadConversionRate)}
              </dd>
            </div>
            <div className="flex flex-col justify-between border-t-[3px] border-t-success/50 px-4 py-3">
              <dt className="text-[11px] font-medium leading-snug text-muted-foreground">
                {t("dash.funnel.winRate")}
              </dt>
              <dd className="mt-1.5 text-xl font-semibold leading-none tracking-tight tabular-nums text-success-strong">
                {rate(data.winRate)}
              </dd>
            </div>
            <div className="flex flex-col justify-between border-t-[3px] border-t-indigo/50 px-4 py-3">
              <dt className="text-[11px] font-medium leading-snug text-muted-foreground">
                {t("dash.funnel.open")}
              </dt>
              <dd className="mt-1.5 text-xl font-semibold leading-none tracking-tight tabular-nums text-indigo">
                {formatNumber(data.opportunitiesOpen)}
              </dd>
            </div>
          </dl>
          <div className="flex flex-1 flex-col justify-between px-4 py-3.5">
            <ol className="space-y-2" aria-label={t("dash.funnel.title")}>
              {steps.map((step, index) => (
                <li key={step.key}>
                  <Link
                    to={step.to}
                    className="group grid grid-cols-[minmax(0,8.5rem)_1fr_auto] items-center gap-3 rounded-md px-1.5 py-1 text-sm transition-colors hover:bg-workspace/90 sm:grid-cols-[minmax(0,10rem)_1fr_auto]"
                    title={`${t(`dash.funnel.step.${step.key}`)}: ${formatNumber(step.value)}`}
                  >
                    <span className="min-w-0 truncate text-xs font-medium text-foreground/85 transition-colors group-hover:text-primary">
                      {t(`dash.funnel.step.${step.key}`)}
                    </span>
                    <span className="h-2 overflow-hidden rounded-full bg-muted" aria-hidden>
                      <span
                        className="block h-full rounded-full transition-[width] duration-300 group-hover:opacity-85"
                        style={{
                          width: `${(step.value / max) * 100}%`,
                          backgroundColor: FUNNEL_SHADES[index % FUNNEL_SHADES.length],
                        }}
                      />
                    </span>
                    <span className="min-w-[3ch] text-right font-mono text-xs font-semibold tabular-nums text-foreground">
                      {formatNumber(step.value)}
                    </span>
                  </Link>
                </li>
              ))}
            </ol>
            <p className="mt-3 border-t border-border/60 pt-2 text-[11px] text-muted-foreground">
              {t("dash.funnel.help")}
            </p>
          </div>
        </div>
      )}
    </section>
  );
}
