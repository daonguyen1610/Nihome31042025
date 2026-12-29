import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { Cell, Pie, PieChart, Tooltip } from "recharts";
import { ArrowRight, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useUiError } from "@/hooks/useUiError";
import { auditName } from "@/lib/auditNames";
import { formatNumber, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { adminApi } from "@/services/adminApi";
import type { AuditSummary } from "@/services/admin/types/usersAudit";

const PERIODS = [7, 30] as const;
const TOP = 5;
const OTHER_COLOR = "hsl(var(--muted-foreground) / 0.45)";

/** First day of the period as yyyy-MM-dd, the same value the activity log date filter takes. */
const firstDay = (days: number) => {
  const day = new Date(`${todayIsoDate()}T00:00:00Z`);
  day.setUTCDate(day.getUTCDate() - (days - 1));
  return day.toISOString().slice(0, 10);
};

export function ActivityPanel() {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [days, setDays] = useState<(typeof PERIODS)[number]>(7);
  const [picked, setPicked] = useState<string[]>([]);
  const [data, setData] = useState<AuditSummary | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [revision, setRevision] = useState(0);
  const from = firstDay(days);

  useEffect(() => {
    let current = true;
    setData(null);
    setError(null);
    adminApi
      .getAuditSummary(from)
      .then((res) => current && setData(res.data))
      .catch((e) => current && setError(uiError(e)));
    return () => {
      current = false;
    };
  }, [from, revision, uiError]);

  const all = data?.items ?? [];
  const shown = picked.length ? all.filter((i) => picked.includes(i.action)) : all;
  const total = shown.reduce((sum, i) => sum + i.count, 0);
  const top = shown.slice(0, TOP);
  // A top action of the whole period keeps its colour when the list is filtered.
  const fixed = all.slice(0, TOP).map((i) => i.action);
  const free = fixed
    .map((a, n) => (top.some((i) => i.action === a) ? -1 : n))
    .filter((n) => n >= 0);
  const slices = top.map((item) => {
    const slot = fixed.indexOf(item.action);
    return {
      key: item.action,
      name: auditName(t, "action", item.action),
      count: item.count,
      color: `hsl(var(--chart-${(slot >= 0 ? slot : (free.shift() ?? 0)) + 1}))`,
      to: `/admin/activity-log?${new URLSearchParams({ action: item.action, from })}`,
    };
  });
  const rest = total - top.reduce((sum, i) => sum + i.count, 0);
  if (rest > 0) {
    slices.push({
      key: "",
      name: t("dash.activity.other"),
      count: rest,
      color: OTHER_COLOR,
      to: "",
    });
  }
  const percent = (count: number) => {
    const value = (count / total) * 100;
    return value < 1 ? "<1%" : `${Math.round(value)}%`;
  };
  const options = all
    .filter((i) => !picked.includes(i.action))
    .map((i) => ({ value: i.action, label: auditName(t, "action", i.action) }));

  return (
    <section
      className="space-y-4 rounded-lg border bg-card p-5"
      aria-labelledby="dash-activity-title"
      data-testid="dashboard-activity"
    >
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 id="dash-activity-title" className="font-semibold">
          {t("dash.activity.title")}
        </h2>
        <div className="flex flex-wrap gap-2">
          {PERIODS.map((period) => (
            <Button
              key={period}
              size="sm"
              variant={days === period ? "secondary" : "ghost"}
              aria-pressed={days === period}
              onClick={() => setDays(period)}
            >
              {t(`dash.activity.days${period}`)}
            </Button>
          ))}
          <Button asChild size="sm" variant="outline">
            <Link to="/admin/activity-log">
              {t("dash.activity.openLog")} <ArrowRight />
            </Link>
          </Button>
        </div>
      </div>

      <div className="max-w-md space-y-2">
        <SearchableSelect
          value=""
          onChange={(action) => setPicked([...picked, action])}
          options={options}
          placeholder={t("dash.activity.filter")}
          ariaLabel={t("dash.activity.filter")}
          popoverWidthPx={360}
        />
        {picked.length > 0 && (
          <div className="flex flex-wrap gap-2">
            {picked.map((action) => (
              <Button
                key={action}
                size="sm"
                variant="secondary"
                className="h-auto min-h-8 whitespace-normal text-left"
                onClick={() => setPicked(picked.filter((a) => a !== action))}
              >
                {auditName(t, "action", action)} <X aria-hidden="true" />
                <span className="sr-only">{t("common.delete")}</span>
              </Button>
            ))}
          </div>
        )}
      </div>

      {error ? (
        <div role="alert" className="space-y-2">
          <p className="text-sm text-destructive">{error}</p>
          <Button size="sm" variant="outline" onClick={() => setRevision((v) => v + 1)}>
            {t("common.retry")}
          </Button>
        </div>
      ) : !data ? (
        <p className="py-6 text-center text-sm text-muted-foreground">{t("common.loading")}</p>
      ) : total === 0 ? (
        <p className="py-6 text-center text-sm text-muted-foreground">
          {t(picked.length ? "dash.activity.emptyFiltered" : "dash.activity.empty")}
        </p>
      ) : (
        <div className="grid items-center gap-6 md:grid-cols-[12rem_minmax(0,36rem)]">
          <div className="relative mx-auto h-48 w-48">
            <PieChart width={192} height={192}>
              <Pie
                data={slices}
                dataKey="count"
                nameKey="name"
                innerRadius={62}
                outerRadius={92}
                strokeWidth={2}
                stroke="hsl(var(--card))"
                isAnimationActive={false}
              >
                {slices.map((slice) => (
                  <Cell key={slice.key} fill={slice.color} />
                ))}
              </Pie>
              <Tooltip formatter={(value: number) => formatNumber(value, lang)} />
            </PieChart>
            <div className="pointer-events-none absolute inset-0 flex flex-col items-center justify-center text-center">
              <strong className="text-2xl tabular-nums" data-testid="dash-activity-total">
                {formatNumber(total, lang)}
              </strong>
              <span className="max-w-24 text-xs text-muted-foreground">
                {t("dash.activity.total")}
              </span>
            </div>
          </div>
          <ul className="divide-y text-sm">
            {slices.map((slice) => {
              const row = (
                <>
                  <span
                    aria-hidden="true"
                    className="h-3 w-3 shrink-0 rounded-sm"
                    style={{ backgroundColor: slice.color }}
                  />
                  <span className="min-w-0 flex-1 [overflow-wrap:anywhere]">{slice.name}</span>
                  <span className="tabular-nums">{formatNumber(slice.count, lang)}</span>
                  <span className="w-10 text-right tabular-nums text-muted-foreground">
                    {percent(slice.count)}
                  </span>
                </>
              );
              const className = "flex min-h-11 items-center gap-3 px-1";
              return (
                <li key={slice.key}>
                  {slice.to ? (
                    <Link to={slice.to} className={`${className} rounded-sm hover:bg-muted/60`}>
                      {row}
                    </Link>
                  ) : (
                    <div className={className}>{row}</div>
                  )}
                </li>
              );
            })}
          </ul>
        </div>
      )}
    </section>
  );
}
