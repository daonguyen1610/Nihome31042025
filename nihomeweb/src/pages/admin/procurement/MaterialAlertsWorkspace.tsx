import { ControlCode } from "./components/ControlRecord";
import { getUiError } from "@/lib/apiError";
import { personOption, type PersonIdentity } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useCallback, useEffect, useRef, useState } from "react";
import { ListPanel, ListTabs, statusTabs } from "@/components/admin/ListLayout";
import { Label } from "@/components/ui/label";
import { FieldScope } from "@/components/ui/field-scope";
import { ArrowDown, ArrowUp, Download, Eye, RefreshCw, Search, TriangleAlert } from "lucide-react";
import { Link } from "react-router-dom";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { extractApiError } from "@/lib/apiError";
import { createCsvFilename, downloadCsv } from "@/lib/exportCsv";
import {
  adminApi,
  type MaterialAlertListParams,
  type MaterialAlertResponse,
  type MaterialAlertSeverity,
  type MaterialAlertStatus,
  type MaterialAlertType,
} from "@/services/adminApi";
import { formatDate } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { InfoTip } from "@/components/ui/info-tip";
import {
  alertSeverityClass as severityClass,
  alertStatusClass as statusClass,
} from "./components/procurementValues";

type UserOption = PersonIdentity & { userId: number; userName: string };
type Translate = (key: string, params?: Record<string, string | number>) => string;

interface MaterialAlertsWorkspaceProps {
  projectId: number;
  initialStatus?: string;
  users: UserOption[];
  t: Translate;
  formatDate: (value?: string | null) => string;
  formatNumber: (value: number) => string;
  refreshToken: number;
  canManage: boolean;
}

const MaterialAlertsWorkspace = ({
  projectId,
  initialStatus,
  users,
  t,
  formatDate,
  formatNumber,
  refreshToken,
  canManage,
}: MaterialAlertsWorkspaceProps) => {
  const [rows, setRows] = useState<MaterialAlertResponse[]>([]);
  const [counts, setCounts] = useState<Partial<Record<MaterialAlertStatus, number>>>({});
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [type, setType] = useState("all");
  const [status, setStatus] = useState(
    initialStatus && ["Open", "Acknowledged", "Resolved", "all"].includes(initialStatus)
      ? initialStatus
      : "Open",
  );
  const [severity, setSeverity] = useState("all");
  const [assignee, setAssignee] = useState("all");
  const [sortBy, setSortBy] = useState<MaterialAlertListParams["sortBy"]>("severity");
  const [sortDirection, setSortDirection] = useState<"asc" | "desc">("desc");
  const [loading, setLoading] = useState(false);
  const [exporting, setExporting] = useState(false);
  const [evaluating, setEvaluating] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const pageSize = 20;

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setSearch(searchInput.trim());
      setPage(1);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  useEffect(() => {
    setRows([]);
    setCounts({});
    setTotal(0);
    setPage(1);
  }, [projectId]);

  const parameters = useCallback(
    (requestedPage = page, requestedPageSize = pageSize): MaterialAlertListParams => ({
      page: requestedPage,
      pageSize: requestedPageSize,
      sortBy,
      sortDirection,
      ...(search ? { search } : {}),
      ...(type !== "all" ? { type: type as MaterialAlertType } : {}),
      ...(status !== "all" ? { status: status as MaterialAlertStatus } : {}),
      ...(severity !== "all" ? { severity: severity as MaterialAlertSeverity } : {}),
      ...(assignee !== "all" ? { assignedToUserId: Number(assignee) } : {}),
    }),
    [assignee, page, search, severity, sortBy, sortDirection, status, type],
  );

  const [evaluationVersion, setEvaluationVersion] = useState(0);
  const latestLoad = useRef(0);
  const load = useCallback(async () => {
    const loadId = ++latestLoad.current;
    setLoading(true);
    setError(null);
    try {
      const { data } = await adminApi.listMaterialAlerts(projectId, parameters());
      if (latestLoad.current !== loadId) return;
      setRows(data.items);
      setCounts(data.statusCounts);
      setTotal(data.total);
    } catch (reason) {
      if (latestLoad.current === loadId) setError(getUiError(reason, t));
    } finally {
      if (latestLoad.current === loadId) setLoading(false);
    }
  }, [parameters, projectId, t]);

  useEffect(() => {
    void load();
  }, [load, refreshToken, evaluationVersion]);

  const exportRows = async () => {
    setExporting(true);
    try {
      const first = (await adminApi.listMaterialAlerts(projectId, parameters(1, 100))).data;
      const allRows = [...first.items];
      for (let nextPage = 2; nextPage <= Math.ceil(first.total / first.pageSize); nextPage += 1) {
        allRows.push(
          ...(await adminApi.listMaterialAlerts(projectId, parameters(nextPage, 100))).data.items,
        );
      }
      downloadCsv({
        filename: createCsvFilename(`material-alerts-project-${projectId}`),
        rows: allRows,
        columns: [
          { header: t("procurement.field.code"), value: "code" },
          {
            header: t("procurement.alerts.type"),
            value: (row) => t(`procurement.alerts.type.${row.type}`),
          },
          {
            header: t("procurement.field.status"),
            value: (row) => t(`procurement.alerts.status.${row.status}`),
          },
          {
            header: t("procurement.alerts.severity"),
            value: (row) => t(`procurement.alerts.severity.${row.severity}`),
          },
          { header: t("procurement.field.itemCode"), value: "itemCode" },
          { header: t("procurement.alerts.variance"), value: "varianceQuantity" },
          {
            header: t("procurement.alerts.assignee"),
            value: (row) => row.assignedToUserName ?? `#${row.assignedToUserId}`,
          },
          {
            header: t("procurement.alerts.detectedAt"),
            value: (row) => formatDate(row.detectedAt),
          },
        ],
      });
    } catch (reason) {
      setError(getUiError(reason, t));
    } finally {
      setExporting(false);
    }
  };

  const evaluate = async () => {
    setEvaluating(true);
    setError(null);
    try {
      await adminApi.evaluateMaterialAlerts(projectId);
      setEvaluationVersion((value) => value + 1);
    } catch (reason) {
      setError(getUiError(reason, t));
    } finally {
      setEvaluating(false);
    }
  };

  const pages = Math.max(1, Math.ceil(total / pageSize));
  const resetPage = (operation: () => void) => {
    operation();
    setPage(1);
  };
  const filterCount = [type, severity, assignee].filter((value) => value !== "all").length;
  const clearFilters = () =>
    resetPage(() => {
      setSearchInput("");
      setSearch("");
      setType("all");
      setSeverity("all");
      setAssignee("all");
    });

  return (
    <section aria-labelledby="material-alerts-heading">
      <h2 id="material-alerts-heading" className="sr-only">
        {t("procurement.alerts.title")}
      </h2>
      <ListPanel
        views={
          <ListTabs
            label={t("procurement.alerts.summary")}
            tabs={statusTabs(
              t("procurement.alerts.allStatuses"),
              ["Open", "Acknowledged", "Resolved"],
              counts,
              status === "all" ? "" : status,
              (value) => t(`procurement.alerts.status.${value}`),
            )}
            value={status === "all" ? "" : status}
            onChange={(value) => resetPage(() => setStatus(value || "all"))}
          />
        }
        search={
          <div className="relative">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              className="pl-9 max-md:min-h-11"
              aria-label={t("procurement.alerts.search")}
              placeholder={t("procurement.alerts.searchPlaceholder")}
              value={searchInput}
              onChange={(event) => setSearchInput(event.target.value)}
            />
          </div>
        }
        filterCount={filterCount}
        filtersOpen={filtersOpen}
        onFiltersOpenChange={setFiltersOpen}
        onClear={searchInput || filterCount ? clearFilters : undefined}
        tools={
          <div className="flex flex-wrap items-center justify-end gap-2">
            <InfoTip>{t("procurement.alerts.description")}</InfoTip>
            {canManage && (
              <Button variant="outline" onClick={() => void evaluate()} disabled={evaluating}>
                <RefreshCw className={evaluating ? "mr-2 h-4 w-4 animate-spin" : "mr-2 h-4 w-4"} />
                {t("procurement.alerts.evaluate")}
              </Button>
            )}
            <Button
              variant="outline"
              onClick={() => void exportRows()}
              disabled={exporting || rows.length === 0}
            >
              <Download className="mr-2 h-4 w-4" />
              {t("procurement.alerts.export")}
            </Button>
          </div>
        }
        filters={
          <>
            <FieldScope className="space-y-1.5">
              <Label>{t("procurement.alerts.type")}</Label>
              <Select value={type} onValueChange={(value) => resetPage(() => setType(value))}>
                <SelectTrigger aria-label={t("procurement.alerts.type")}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">{t("procurement.alerts.allTypes")}</SelectItem>
                  {(["OverBoq", "Shortage"] as const).map((value) => (
                    <SelectItem key={value} value={value}>
                      {t(`procurement.alerts.type.${value}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            <FieldScope className="space-y-1.5">
              <Label>{t("procurement.alerts.severity")}</Label>
              <Select
                value={severity}
                onValueChange={(value) => resetPage(() => setSeverity(value))}
              >
                <SelectTrigger aria-label={t("procurement.alerts.severity")}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">{t("procurement.alerts.allSeverities")}</SelectItem>
                  {(["Critical", "Warning"] as const).map((value) => (
                    <SelectItem key={value} value={value}>
                      {t(`procurement.alerts.severity.${value}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            <FieldScope className="space-y-1.5">
              <Label>{t("procurement.alerts.assignee")}</Label>
              <SearchableSelect
                value={assignee}
                onChange={(value) => resetPage(() => setAssignee(value))}
                ariaLabel={t("procurement.alerts.assignee")}
                options={[
                  { value: "all", label: t("procurement.alerts.allAssignees") },
                  ...users.map((user) => personOption(user, t)),
                ]}
              />
            </FieldScope>
            <div className="flex items-end gap-2">
              <FieldScope className="min-w-0 flex-1 space-y-1.5">
                <Label>{t("procurement.alerts.sortBy")}</Label>
                <Select
                  value={sortBy}
                  onValueChange={(value) =>
                    resetPage(() => setSortBy(value as MaterialAlertListParams["sortBy"]))
                  }
                >
                  <SelectTrigger aria-label={t("procurement.alerts.sortBy")}>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {(["severity", "variance", "detectedAt", "updatedAt", "itemCode"] as const).map(
                      (value) => (
                        <SelectItem key={value} value={value}>
                          {t(`procurement.alerts.sort.${value}`)}
                        </SelectItem>
                      ),
                    )}
                  </SelectContent>
                </Select>
              </FieldScope>
              <Button
                variant="outline"
                onClick={() =>
                  resetPage(() => setSortDirection((value) => (value === "asc" ? "desc" : "asc")))
                }
              >
                {sortDirection === "asc" ? (
                  <ArrowUp className="mr-2 h-4 w-4" />
                ) : (
                  <ArrowDown className="mr-2 h-4 w-4" />
                )}
                {t(`procurement.alerts.sort.${sortDirection}`)}
              </Button>
            </div>
          </>
        }
        footer={
          <div className="flex flex-wrap items-center justify-between gap-3">
            <p className="text-sm text-muted-foreground">
              {t("procurement.alerts.total", { count: total })}
            </p>
            <div className="flex items-center gap-2">
              <Button
                variant="outline"
                size="sm"
                disabled={page <= 1}
                onClick={() => setPage((value) => value - 1)}
              >
                {t("common.prev")}
              </Button>
              <span className="text-sm tabular-nums">
                {groupNumber(page)} / {groupNumber(pages)}
              </span>
              <Button
                variant="outline"
                size="sm"
                disabled={page >= pages}
                onClick={() => setPage((value) => value + 1)}
              >
                {t("common.next")}
              </Button>
            </div>
          </div>
        }
      >
        {loading && rows.length === 0 ? (
          <PageLoading />
        ) : error ? (
          <div className="p-3">
            <PageError message={error} onRetry={() => void load()} />
          </div>
        ) : rows.length === 0 ? (
          <div className="p-3">
            <PageEmpty
              message={`${t("procurement.alerts.empty")} ${t("procurement.alerts.emptyHint")}`}
            />
          </div>
        ) : (
          <>
            <div className="hidden overflow-x-auto xl:block">
              <table className="w-full text-sm">
                <thead className="bg-workspace">
                  <tr className="border-b text-left text-xs text-muted-foreground">
                    <th className="px-3 py-3 font-medium">{t("procurement.field.code")}</th>
                    <th className="px-3 py-3 font-medium">{t("procurement.alerts.risk")}</th>
                    <th className="px-3 py-3 font-medium">{t("procurement.field.itemCode")}</th>
                    <th className="px-3 py-3 text-right font-medium">
                      {t("procurement.alerts.variance")}
                    </th>
                    <th className="px-3 py-3 font-medium">{t("procurement.alerts.assignee")}</th>
                    <th className="px-3 py-3 font-medium">{t("procurement.alerts.detectedAt")}</th>
                    <th className="px-3 py-3 font-medium">{t("procurement.field.actions")}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((row) => (
                    <tr className="border-b last:border-0 hover:bg-workspace" key={row.id}>
                      <td className="px-3 py-3 font-medium">
                        <ControlCode code={row.code} />
                      </td>
                      <td className="px-3 py-3">
                        <div className="flex flex-wrap gap-1">
                          <Badge variant="outline" className={severityClass[row.severity]}>
                            {t(`procurement.alerts.severity.${row.severity}`)}
                          </Badge>
                          <Badge variant="outline" className={statusClass[row.status]}>
                            {t(`procurement.alerts.status.${row.status}`)}
                          </Badge>
                        </div>
                        <p className="mt-1 text-xs text-muted-foreground">
                          {t(`procurement.alerts.type.${row.type}`)}
                        </p>
                      </td>
                      <td className="px-3 py-3">
                        <span className="font-medium">{row.itemCode}</span>
                        <span className="ml-2 text-xs text-muted-foreground">{row.unit}</span>
                        <p className="mt-1 max-w-[260px] truncate text-xs text-muted-foreground">
                          {row.description}
                        </p>
                      </td>
                      <td className="px-3 py-3 text-right font-semibold tabular-nums">
                        {formatNumber(row.varianceQuantity)} {row.unit}
                      </td>
                      <td className="max-w-[180px] break-words px-3 py-3">
                        {row.assignedToUserName ?? `#${row.assignedToUserId}`}
                      </td>
                      <td className="px-3 py-3">{formatDate(row.detectedAt)}</td>
                      <td className="px-3 py-3">
                        <Button asChild variant="outline" size="sm">
                          <Link
                            to={`/admin/procurement-control/projects/${projectId}/material-alerts/${row.id}`}
                          >
                            <Eye className="mr-2 h-4 w-4" />
                            {t("procurement.action.view")}
                          </Link>
                        </Button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="divide-y divide-border/80 xl:hidden">
              {rows.map((row) => (
                <article className="p-4" key={row.id}>
                  <div className="flex items-start justify-between gap-3">
                    <div className="min-w-0">
                      <ControlCode code={row.code} />
                      <h3 className="mt-1 break-words font-semibold">
                        {row.itemCode} · {row.description}
                      </h3>
                    </div>
                    <Badge variant="outline" className={severityClass[row.severity]}>
                      {t(`procurement.alerts.severity.${row.severity}`)}
                    </Badge>
                  </div>
                  <div className="mt-3 flex flex-wrap gap-2">
                    <Badge variant="outline" className={statusClass[row.status]}>
                      {t(`procurement.alerts.status.${row.status}`)}
                    </Badge>
                    <Badge variant="outline">{t(`procurement.alerts.type.${row.type}`)}</Badge>
                  </div>
                  <dl className="mt-4 grid grid-cols-2 gap-3">
                    <Datum
                      label={t("procurement.alerts.variance")}
                      value={`${formatNumber(row.varianceQuantity)} ${row.unit}`}
                    />
                    <Datum
                      label={t("procurement.alerts.assignee")}
                      value={row.assignedToUserName ?? `#${row.assignedToUserId}`}
                    />
                    <Datum
                      label={t("procurement.alerts.detectedAt")}
                      value={formatDate(row.detectedAt)}
                    />
                    <Datum
                      label={t("procurement.alerts.lastEvaluated")}
                      value={formatDate(row.lastEvaluatedAt)}
                    />
                  </dl>
                  <Button asChild className="mt-4 w-full sm:w-auto" variant="outline">
                    <Link
                      to={`/admin/procurement-control/projects/${projectId}/material-alerts/${row.id}`}
                    >
                      <Eye className="mr-2 h-4 w-4" />
                      {t("procurement.action.view")}
                    </Link>
                  </Button>
                </article>
              ))}
            </div>
          </>
        )}
      </ListPanel>
    </section>
  );
};

const Datum = ({ label, value }: { label: string; value: string }) => (
  <div className="min-w-0">
    <dt className="text-xs text-muted-foreground">{label}</dt>
    <dd className="mt-1 break-words text-sm font-medium">{value}</dd>
  </div>
);

export default MaterialAlertsWorkspace;
