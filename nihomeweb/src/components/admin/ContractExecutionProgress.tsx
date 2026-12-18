import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useEffect, useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { ClipboardCheck, ClipboardList, RefreshCcw, Wallet, type LucideIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";
import { useI18n } from "@/lib/i18n";
import { extractApiError } from "@/lib/apiError";
import {
  adminApi,
  type ContractResponse,
  type ContractExecutionProgressResponse,
  type ContractProgressSource,
} from "@/services/adminApi";
import { formatDateTime, formatMoney, formatNumber, DATE_TIME_2DIGIT } from "@/lib/displaySettings";
import { InfoTip } from "@/components/ui/info-tip";

function ProgressCard({
  icon: Icon,
  title,
  hint,
  className,
  children,
}: {
  icon: LucideIcon;
  title: string;
  hint: string;
  className?: string;
  children: ReactNode;
}) {
  return (
    <article
      className={cn(
        "erp-surface flex min-w-0 flex-col rounded-xl border bg-card p-4 sm:p-5",
        className,
      )}
    >
      <h3 className="flex items-center gap-2.5 font-semibold">
        <span
          aria-hidden="true"
          className="flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-muted text-muted-foreground"
        >
          <Icon className="h-4 w-4" />
        </span>
        <span className="min-w-0 break-words">{title}</span>
        <InfoTip>{hint}</InfoTip>
      </h3>
      {children}
    </article>
  );
}

function HeroFigure({ label, value }: { label: string; value: string }) {
  return (
    <div className="mt-4 rounded-lg bg-muted/40 px-3.5 py-3">
      <p className="text-xs text-muted-foreground">{label}</p>
      <p className="mt-0.5 break-words text-2xl font-semibold tabular-nums">{value}</p>
    </div>
  );
}

export default function ContractExecutionProgress({
  contract,
  onPayment,
}: {
  contract: ContractResponse;
  onPayment: () => void;
}) {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const [data, setData] = useState<ContractExecutionProgressResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [revision, setRevision] = useState(0);
  const key = (suffix: string) => t(`contracts.progress.${suffix}`);
  useEffect(() => {
    const controller = new AbortController();
    setData(null);
    setError(null);
    setLoading(true);
    adminApi
      .getContractExecutionProgress(contract.id, controller.signal)
      .then(
        ({ data: result }) => {
          if (!controller.signal.aborted) setData(result);
        },
        (cause: unknown) => {
          if (!controller.signal.aborted) setError(uiError(cause));
        },
      )
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [contract, revision, uiError]);
  const metric = (label: string, value: number, money = false) => (
    <div key={label} className="flex items-start justify-between gap-3 py-2">
      <dt className="text-sm text-muted-foreground">{key(label)}</dt>
      <dd className="shrink-0 text-sm font-semibold tabular-nums">
        {money ? formatMoney(value, contract.currency) : formatNumber(value, lang)}
      </dd>
    </div>
  );
  const sources = (items: ContractProgressSource[], type: "work" | "qs", total: number) => (
    <div className="mt-4 border-t pt-3">
      <p className="text-xs text-muted-foreground">
        {key("latestSources")} ({formatNumber(items.length, lang)}/{formatNumber(total, lang)})
      </p>
      <ul className="mt-2 space-y-1.5">
        {items.map((item) => (
          <li key={item.id}>
            <Link
              className="block rounded-lg border px-3 py-2 text-sm transition-colors hover:bg-muted/50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
              to={
                type === "work"
                  ? `/admin/work-packages/${item.id}`
                  : `/admin/construction/bch/qs?projectId=${contract.operationalProjectId}&contractId=${contract.id}#qs-${item.id}`
              }
            >
              <span className="font-mono text-xs font-medium text-primary">{item.code}</span>
              <span className="mt-0.5 block break-words text-xs text-muted-foreground">
                {item.name}
              </span>
            </Link>
          </li>
        ))}
      </ul>
    </div>
  );
  const paidShare = (paid: number, total: number) =>
    total > 0 ? Math.min(100, (paid / total) * 100) : 0;
  return (
    <section data-testid="contract-execution-progress" aria-labelledby="contract-progress-heading">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2
          id="contract-progress-heading"
          className="flex items-center gap-2 text-lg font-semibold"
        >
          {key("title")}
          <InfoTip>{key("description")}</InfoTip>
        </h2>
        <div className="flex items-center gap-3">
          {data && !loading ? (
            <p className="text-xs text-muted-foreground">
              {key("updated")} {formatDateTime(data.calculatedAt, lang, DATE_TIME_2DIGIT)}
            </p>
          ) : null}
          <Button
            variant="outline"
            size="sm"
            aria-label={key("refresh")}
            disabled={loading}
            onClick={() => setRevision((value) => value + 1)}
          >
            <RefreshCcw className="mr-2 h-4 w-4" />
            {t("common.refresh")}
          </Button>
        </div>
      </div>
      <div className="mt-4" aria-live="polite" aria-busy={loading}>
        {loading ? (
          <p className="py-8 text-center text-sm text-muted-foreground">{t("common.loading")}</p>
        ) : error ? (
          <div role="alert" className="erp-surface rounded-xl border bg-card p-5">
            <p className="text-sm text-destructive">{error}</p>
            <Button
              variant="outline"
              size="sm"
              className="mt-3"
              onClick={() => setRevision((value) => value + 1)}
            >
              {t("common.retry")}
            </Button>
          </div>
        ) : (
          data && (
            <div className="grid items-start gap-4 md:grid-cols-2 2xl:grid-cols-3">
              <ProgressCard icon={ClipboardList} title={key("work")} hint={key("workHint")}>
                {data.work == null ? (
                  <p className="mt-4 text-sm text-muted-foreground">{key("restricted")}</p>
                ) : (
                  <>
                    <HeroFigure
                      label={key("tasks")}
                      value={formatNumber(data.work.taskCount, lang)}
                    />
                    <dl className="mt-2 divide-y">
                      {metric("packages", data.work.packageCount)}
                      {metric("cancelledPackages", data.work.cancelledPackageCount)}
                      {metric("completed", data.work.completedTaskCount)}
                      {metric("verified", data.work.verifiedTaskCount)}
                      {metric("cancelledTasks", data.work.cancelledTaskCount)}
                    </dl>
                    {data.work.packageCount === 0 ? (
                      <p className="mt-3 text-sm text-muted-foreground">{key("emptyWork")}</p>
                    ) : (
                      sources(data.work.sources, "work", data.work.packageCount)
                    )}
                  </>
                )}
              </ProgressCard>
              <ProgressCard icon={ClipboardCheck} title={key("qs")} hint={key("qsHint")}>
                {data.qs == null ? (
                  <p className="mt-4 text-sm text-muted-foreground">{key("restricted")}</p>
                ) : (
                  <>
                    <HeroFigure
                      label={key("dossiers")}
                      value={formatNumber(data.qs.dossierCount, lang)}
                    />
                    <dl className="mt-2 divide-y">
                      {metric("activeApproved", data.qs.activeApprovedCount)}
                      {metric("pending", data.qs.pendingReviewCount)}
                    </dl>
                    {data.qs.dossierCount === 0 ? (
                      <p className="mt-3 text-sm text-muted-foreground">{key("emptyQs")}</p>
                    ) : (
                      sources(data.qs.sources, "qs", data.qs.dossierCount)
                    )}
                  </>
                )}
              </ProgressCard>
              <ProgressCard
                icon={Wallet}
                title={key("payment")}
                hint={key("paymentHint")}
                className="md:col-span-2 2xl:col-span-1"
              >
                <HeroFigure
                  label={key("scheduled")}
                  value={formatMoney(data.payment.scheduledAmount, contract.currency)}
                />
                <div
                  className="mt-3 h-1.5 overflow-hidden rounded-full bg-muted"
                  role="progressbar"
                  aria-label={key("paidScheduled")}
                  aria-valuemin={0}
                  aria-valuemax={100}
                  aria-valuenow={Math.round(
                    paidShare(data.payment.paidScheduledAmount, data.payment.scheduledAmount),
                  )}
                >
                  <div
                    className="h-full rounded-full bg-success"
                    style={{
                      width: `${paidShare(data.payment.paidScheduledAmount, data.payment.scheduledAmount)}%`,
                    }}
                  />
                </div>
                <dl className="mt-1 divide-y">
                  {metric("paidScheduled", data.payment.paidScheduledAmount, true)}
                  {metric("milestones", data.payment.milestoneCount)}
                  {metric("paid", data.payment.paidCount)}
                  {metric("requested", data.payment.requestedCount)}
                </dl>
                <Button variant="outline" size="sm" className="mt-4 self-start" onClick={onPayment}>
                  {key("viewSchedule")}
                </Button>
              </ProgressCard>
            </div>
          )
        )}
      </div>
    </section>
  );
}
