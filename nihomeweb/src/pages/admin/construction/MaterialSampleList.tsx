import { useI18n } from "@/lib/i18n";
import { useEffect, useId, useState, type ReactNode } from "react";
import { ChevronRight, Search } from "lucide-react";
import { Link, useSearchParams } from "react-router-dom";
import { ListPanelFrame, ListTabs, statusTabs, type ListTab } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { Deadline } from "@/components/admin/RegisterTable";
import { PageEmpty, PageError, TableSkeleton } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useUiError } from "@/hooks/useUiError";
import { formatDate, formatNumber } from "@/lib/displaySettings";
import {
  materialSamplesApi,
  type MaterialSampleCounts,
  type MaterialSampleRecipient,
  type MaterialSampleStatus,
} from "@/services/materialSamplesApi";
import { ConstructionProjectFilter } from "./ConstructionProjectFilter";
import { ConstructionStatusBadge } from "./constructionUi";
import { MATERIAL_SAMPLE_STATUS_TONE } from "./constructionStatus";
import { constructionProjectPageSize as pageSize } from "./useConstructionProjectPage";

const statuses = [
  "Submitted",
  "Failed",
  "Draft",
  "Passed",
  "PassedWithComments",
  "Cancelled",
] as const;
const views = ["Late", ...statuses] as const;
type View = (typeof views)[number] | "";

interface SampleRow {
  id: number;
  projectId: number;
  projectLabel?: string;
  code: string;
  name: string;
  lineCount?: number;
  passedCount?: number;
  brand?: string;
  origin?: string;
  status: MaterialSampleStatus;
  recipient?: MaterialSampleRecipient | null;
  needByDate?: string | null;
  resultDate?: string | null;
  daysUntilReply?: number | null;
  lateDays?: number;
}

interface SamplePage {
  rows: SampleRow[];
  counts?: MaterialSampleCounts;
  total: number;
}

export function SampleDeadline({
  status,
  needByDate,
  daysUntilReply,
  lateDays,
}: Pick<SampleRow, "status" | "needByDate" | "daysUntilReply" | "lateDays">) {
  if (status !== "Submitted" || !needByDate) return null;
  return <Deadline date={needByDate} days={daysUntilReply ?? (lateDays ? -lateDays : null)} />;
}

export function MaterialSampleList({
  projectId,
  browse = false,
  canManage = false,
  toolbarActions,
}: {
  projectId: number | null;
  browse?: boolean;
  canManage?: boolean;
  toolbarActions?: ReactNode;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const id = useId();
  const [params, setParams] = useSearchParams();
  const rawStatus = params.get("sampleStatus");
  const status = views.find((view) => view === rawStatus) ?? "";
  const committedSearch = params.get("q") ?? "";
  const [search, setSearch] = useState(committedSearch);
  const term = useDebouncedValue(search.trim());
  const page = term === committedSearch ? Math.max(1, Number(params.get("p")) || 1) : 1;
  const [result, setResult] = useState<SamplePage | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    if (term === committedSearch) return;
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        if (term) next.set("q", term);
        else next.delete("q");
        next.delete("p");
        return next;
      },
      { replace: true, preventScrollReset: true },
    );
  }, [committedSearch, setParams, term]);

  useEffect(() => {
    const controller = new AbortController();
    const args = { page, search: term || undefined, status: status || undefined };
    setLoading(true);
    setError(null);
    const load = async (): Promise<SamplePage> => {
      if (browse) {
        const { data } = await materialSamplesApi.register(
          { ...args, projectId },
          controller.signal,
        );
        return {
          total: data.total,
          counts: data.statusCounts,
          rows: data.items.map((row) => ({
            ...row.materialSample,
            id: row.id,
            projectId: row.projectId,
            projectLabel:
              projectId == null
                ? [row.projectCode, row.projectName].filter(Boolean).join(" · ")
                : undefined,
            code: row.code,
            name: row.title || row.projectName,
            status: row.status,
          })),
        };
      }
      if (projectId == null) return { total: 0, rows: [] };
      const response = await materialSamplesApi.list(projectId, args, controller.signal);
      const rawCounts: unknown = response.headers["x-status-counts"];
      return {
        total: Number(response.headers["x-total-count"]) || 0,
        counts:
          typeof rawCounts === "string"
            ? (JSON.parse(rawCounts) as MaterialSampleCounts)
            : undefined,
        rows: response.data.map((item) => ({
          id: item.id,
          projectId,
          code: item.code,
          name: item.summary,
          lineCount: item.lineCount,
          passedCount: item.lines.filter((line) => line.passed).length,
          brand: item.lines[0]?.brand,
          origin: item.lines[0]?.origin,
          status: item.status,
          needByDate: item.needByDate,
          daysUntilReply: item.daysUntilReply,
          lateDays: item.lateDays,
          recipient: item.rounds.at(-1)?.recipient,
          resultDate: item.rounds.at(-1)?.resultDate,
        })),
      };
    };
    void load()
      .then((next) => {
        if (!controller.signal.aborted) setResult(next);
      })
      .catch((cause: unknown) => {
        if (!controller.signal.aborted) setError(uiError(cause));
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [browse, page, projectId, reload, status, term, uiError]);

  function update(key: "p" | "sampleStatus", value: string) {
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        if (value) next.set(key, value);
        else next.delete(key);
        if (key !== "p") next.delete("p");
        return next;
      },
      { replace: true, preventScrollReset: true },
    );
  }

  function toRecord(row: SampleRow) {
    const next = new URLSearchParams(params);
    if (projectId == null) next.set("fromAll", "1");
    next.set("projectId", String(row.projectId));
    next.set("id", String(row.id));
    next.set("p", String(page));
    return `?${next}`;
  }

  const changing = loading || term !== search.trim();
  const tabLabel = (value: (typeof views)[number]) =>
    t(
      value === "Late" || value === "Submitted"
        ? `materialSamples.view.${value}`
        : `materialSamples.status.${value}`,
    );
  const { Late, ...statusCounts } = result?.counts ?? {};
  const tabs: ListTab<View>[] = result?.counts
    ? statusTabs(t("common.all"), statuses, statusCounts, status, tabLabel)
    : [
        { value: "" as View, label: t("common.all") },
        ...statuses.map((value) => ({ value, label: tabLabel(value) })),
      ];
  if ((Late ?? 0) > 0 || status === "Late") {
    tabs.splice(1, 0, { value: "Late", label: tabLabel("Late"), count: Late, urgent: true });
  }
  const workspace = new URLSearchParams(params);
  workspace.delete("browse");
  workspace.delete("p");
  return (
    <div
      className="min-w-0 space-y-4"
      data-testid={browse ? "construction-register-materialSamples" : undefined}
    >
      <ListPanelFrame
        views={
          <ListTabs
            label={t("materialSamples.view.label")}
            tabs={tabs}
            value={status}
            onChange={(next) => update("sampleStatus", next)}
          />
        }
        toolbar={
          <div className="flex w-full flex-wrap items-end gap-3">
            <div className="min-w-0 flex-1 basis-56 space-y-1.5 sm:max-w-md">
              <Label htmlFor={id}>{t("materialSamples.searchLabel")}</Label>
              <div className="relative">
                <Search
                  className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground"
                  aria-hidden
                />
                <Input
                  id={id}
                  type="search"
                  maxLength={200}
                  className="pl-9 max-md:min-h-11 max-md:text-base"
                  value={search}
                  placeholder={t("materialSamples.searchPlaceholder")}
                  onChange={(event) => setSearch(event.target.value)}
                />
              </div>
            </div>
            {browse && (
              <div className="min-w-0 flex-1 basis-56 sm:max-w-md">
                <ConstructionProjectFilter />
              </div>
            )}
            {toolbarActions && <div className="ml-auto">{toolbarActions}</div>}
            {browse && projectId != null && (
              <Button asChild variant="outline">
                <Link to={`?${workspace}`}>{t("construction.common.openWorkspace")}</Link>
              </Button>
            )}
          </div>
        }
        footer={
          result &&
          !error && (
            <ListPagination
              page={page}
              pageSize={pageSize}
              total={result.total}
              onPageChange={(next) => update("p", String(next))}
              disabled={changing}
            />
          )
        }
      >
        <div className="relative min-w-0" aria-busy={changing}>
          {changing && result && (
            <div
              className="pointer-events-none absolute inset-x-0 top-0 z-10 h-0.5 bg-info/55"
              role="status"
            >
              <span className="sr-only">{t("common.loading")}</span>
            </div>
          )}
          {error ? (
            <div className="p-3">
              <PageError message={error} onRetry={() => setReload((value) => value + 1)} />
            </div>
          ) : !result ? (
            <TableSkeleton columns={3} />
          ) : result.rows.length ? (
            <SampleRows rows={result.rows} toRecord={toRecord} />
          ) : (
            <div className="p-3">
              <PageEmpty
                message={t(
                  status || term
                    ? "common.noResults"
                    : projectId == null
                      ? "materialSamples.emptyAll"
                      : canManage
                        ? "materialSamples.emptyManage"
                        : "materialSamples.empty",
                )}
                action={
                  status && (
                    <Button variant="outline" onClick={() => update("sampleStatus", "")}>
                      {t("common.clearFilters")}
                    </Button>
                  )
                }
              />
            </div>
          )}
        </div>
      </ListPanelFrame>
    </div>
  );
}

function SampleRows({
  rows,
  toRecord,
}: {
  rows: SampleRow[];
  toRecord: (row: SampleRow) => string;
}) {
  const { t, lang } = useI18n();
  const material = (row: SampleRow) => (
    <>
      <span className="block break-words font-semibold text-foreground underline-offset-4 group-hover:underline group-focus-visible:underline">
        {row.name}
      </span>
      <span className="mt-1 block break-words text-xs text-muted-foreground">
        <span className="font-mono text-orange-800">{row.code}</span>
        {[row.brand, row.origin].filter(Boolean).map((value, index) => (
          <span key={index}> · {value}</span>
        ))}
      </span>
      {row.lineCount != null && (
        <span className="mt-1 block text-xs text-muted-foreground">
          {row.status === "Failed" && row.passedCount != null ? (
            t("materialSamples.passedCount", { passed: row.passedCount, total: row.lineCount })
          ) : (
            <>
              {t("materialSamples.lineCountLabel")} · {formatNumber(row.lineCount)}
            </>
          )}
        </span>
      )}
      {row.projectLabel && (
        <span className="mt-1 block break-words text-xs text-muted-foreground">
          {row.projectLabel}
        </span>
      )}
    </>
  );
  const reply = (row: SampleRow) => {
    const waiting = row.status === "Submitted";
    const date = waiting ? row.needByDate : row.resultDate;
    if (!date) return null;
    return (
      <span className="flex flex-wrap items-baseline gap-x-2 gap-y-1 text-xs">
        <span className="w-full text-muted-foreground">
          {waiting && row.recipient
            ? t(`materialSamples.recipient.${row.recipient}`)
            : t(waiting ? "materialSamples.field.needBy" : "materialSamples.field.resultDate")}
        </span>
        <time dateTime={date} className="font-mono tabular-nums">
          {formatDate(date, lang, { timeZone: "UTC" })}
        </time>
        <SampleDeadline {...row} />
      </span>
    );
  };
  const badge = (row: SampleRow) => (
    <ConstructionStatusBadge tone={MATERIAL_SAMPLE_STATUS_TONE[row.status]}>
      {t(
        row.status === "Submitted"
          ? "materialSamples.view.Submitted"
          : `materialSamples.status.${row.status}`,
      )}
    </ConstructionStatusBadge>
  );
  return (
    <>
      <ul className="divide-y divide-border/80 md:hidden lg:block xl:hidden">
        {rows.map((row) => (
          <li key={row.id}>
            <Link
              to={toRecord(row)}
              className="group grid grid-cols-[minmax(0,1fr)_auto] items-start gap-3 px-4 py-3.5 hover:bg-workspace focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring"
            >
              <div className="min-w-0 space-y-2.5">
                <div className="text-sm">{material(row)}</div>
                {badge(row)}
                {reply(row)}
              </div>
              <ChevronRight className="mt-0.5 size-4 text-muted-foreground" aria-hidden />
            </Link>
          </li>
        ))}
      </ul>
      <table className="hidden w-full table-fixed text-left text-sm md:table lg:hidden xl:table">
        <thead className="border-b text-xs text-muted-foreground">
          <tr>
            <th scope="col" className="w-[48%] px-4 py-3 font-medium">
              {t("materialSamples.col.material")}
            </th>
            <th scope="col" className="w-[30%] px-4 py-3 font-medium">
              {t("materialSamples.col.reply")}
            </th>
            <th scope="col" className="px-4 py-3 font-medium">
              {t("materialSamples.col.status")}
            </th>
          </tr>
        </thead>
        <tbody className="divide-y divide-border/80">
          {rows.map((row) => (
            <tr
              key={row.id}
              className="relative align-top [overflow-wrap:anywhere] hover:bg-workspace"
            >
              <td className="px-4 py-3">
                <Link
                  to={toRecord(row)}
                  className="group inline-block max-w-full rounded-sm after:absolute after:inset-0 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                >
                  {material(row)}
                </Link>
              </td>
              <td className="px-4 py-3">{reply(row)}</td>
              <td className="px-4 py-3">{badge(row)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}
