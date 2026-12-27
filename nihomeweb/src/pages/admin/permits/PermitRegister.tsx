import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Search } from "lucide-react";
import { useUiError } from "@/hooks/useUiError";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { useI18n } from "@/lib/i18n";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { personOption, type PersonIdentity } from "@/lib/people";
import { ListPanel, ListTabs } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { PersonChip } from "@/components/admin/PersonChip";
import { ListSkeleton, PageEmpty, PageError, PageNoMatches } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { FieldScope } from "@/components/ui/field-scope";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  adminApi,
  PERMIT_STATUSES,
  type MasterDataOption,
  type PermitChecklistItemResponse,
  type PermitChecklistListParams,
  type PermitChecklistRiskSummary,
  type PermitStatus,
} from "@/services/adminApi";
import PermitDetailDialog from "./PermitDetailDialog";
import PermitFormDialog from "./PermitFormDialog";
import {
  keyDate,
  permitNextStep,
  PermitExemptionBadge,
  PermitStatusBadge,
  riskLabels,
  taskStatusLabel,
} from "./permitDisplay";

const PAGE_SIZE = 20;
type Flag = "" | "overdue" | "dueSoon" | "expiringSoon";

interface UserOption extends PersonIdentity {
  id: number;
  fullName: string;
}

export default function PermitRegister({
  projectId,
  onProjectChange,
  projectOptions,
  reloadToken,
}: {
  projectId: number | null;
  onProjectChange: (id: number | null) => void;
  projectOptions: { value: string; label: string }[];
  /** Changes when legal setup adds permits. */
  reloadToken: number;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const [searchParams, setSearchParams] = useSearchParams();
  const canManage = has(ADMIN_PERMS.permitsManage);
  const canPickUser = has(ADMIN_PERMS.peopleDirectory);

  const [rows, setRows] = useState<PermitChecklistItemResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [risk, setRisk] = useState<PermitChecklistRiskSummary | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [search, setSearch] = useState("");
  const settledSearch = useDebouncedValue(search);
  const [permitTypeCode, setPermitTypeCode] = useState("");
  const [status, setStatus] = useState<PermitStatus | "">("");
  const [ownerUserId, setOwnerUserId] = useState<number | null>(null);
  const [approverUserId, setApproverUserId] = useState<number | null>(null);
  const [flag, setFlag] = useState<Flag>(() => {
    const value = searchParams.get("flag");
    return value === "overdue" || value === "dueSoon" || value === "expiringSoon" ? value : "";
  });
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [page, setPage] = useState(1);

  const [permitTypes, setPermitTypes] = useState<MasterDataOption[]>([]);
  const [users, setUsers] = useState<UserOption[]>([]);

  const [viewing, setViewing] = useState<PermitChecklistItemResponse | null>(null);
  const [editing, setEditing] = useState<PermitChecklistItemResponse | null>(null);
  const openedPermitIdRef = useRef<number | null>(null);

  useEffect(() => setPage(1), [projectId]);

  useEffect(() => {
    let cancelled = false;
    void (async () => {
      const types = await adminApi
        .getMasterDataOptions("permit_type", lang)
        .catch(() => ({ data: [] as MasterDataOption[] }));
      if (!cancelled) setPermitTypes(types.data.filter((option) => option.isActive));
      if (!canPickUser) return;
      try {
        const { data } = await adminApi.getPeopleDirectory();
        if (!cancelled)
          setUsers(
            (data.items ?? []).map((user) => ({
              ...user,
              fullName: user.fullName ?? user.email ?? `#${user.id}`,
            })),
          );
      } catch {
        // Without the directory the person filters stay hidden.
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [canPickUser, lang]);

  const startListRequest = useRequestGuard();
  const fetchList = useCallback(async () => {
    const isCurrent = startListRequest();
    setLoading(true);
    setError(null);
    try {
      const params: PermitChecklistListParams = { page, pageSize: PAGE_SIZE };
      if (settledSearch.trim()) params.search = settledSearch.trim();
      if (projectId != null) params.operationalProjectId = projectId;
      if (permitTypeCode) params.permitTypeCode = permitTypeCode;
      if (status) params.status = status;
      if (ownerUserId != null) params.ownerUserId = ownerUserId;
      if (approverUserId != null) params.approverUserId = approverUserId;
      if (flag) params[flag] = true;
      const { data } = await adminApi.listPermits(params);
      if (!isCurrent()) return;
      // The last row of this page left the filter: show the page before instead of "no results".
      if (page > 1 && data.total > 0 && (data.items ?? []).length === 0) {
        setPage(Math.ceil(data.total / PAGE_SIZE));
        return;
      }
      setRows(data.items ?? []);
      setTotal(data.total ?? 0);
      setRisk(data.risk);
    } catch (cause) {
      if (isCurrent()) setError(uiError(cause));
    } finally {
      if (isCurrent()) setLoading(false);
    }
  }, [
    startListRequest,
    page,
    settledSearch,
    projectId,
    permitTypeCode,
    status,
    ownerUserId,
    approverUserId,
    flag,
    uiError,
  ]);

  useEffect(() => {
    void fetchList();
  }, [fetchList, reloadToken]);

  useEffect(() => {
    const permitId = Number(searchParams.get("permitId"));
    if (!Number.isInteger(permitId) || permitId <= 0 || openedPermitIdRef.current === permitId)
      return;
    openedPermitIdRef.current = permitId;
    void adminApi
      .getPermit(permitId)
      .then(({ data }) => setViewing(data))
      .catch((cause) =>
        toast({ title: t("common.error"), description: uiError(cause), variant: "destructive" }),
      );
  }, [searchParams, t, toast, uiError]);

  const userOptions = useMemo(() => users.map((user) => personOption(user, t)), [users, t]);
  const filterCount = [
    projectId != null,
    permitTypeCode !== "",
    status !== "",
    ownerUserId != null,
    approverUserId != null,
  ].filter(Boolean).length;
  const narrowed = filterCount > 0 || flag !== "" || search.trim() !== "";

  const clearFilters = () => {
    setSearch("");
    onProjectChange(null);
    setPermitTypeCode("");
    setStatus("");
    setOwnerUserId(null);
    setApproverUserId(null);
    setFlag("");
    setPage(1);
  };

  const filterSelect = (
    label: string,
    value: string,
    onChange: (next: string) => void,
    options: { value: string; label: string }[],
  ) => (
    <FieldScope className="space-y-1">
      <Label className="text-xs">{label}</Label>
      <SearchableSelect
        ariaLabel={label}
        value={value}
        onChange={(next) => {
          onChange(next);
          setPage(1);
        }}
        options={options}
        placeholder={options[0]?.label}
      />
    </FieldScope>
  );

  const openButton = (row: PermitChecklistItemResponse) => (
    <button
      type="button"
      className="break-words text-left font-medium underline-offset-4 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring pointer-coarse:min-h-11"
      onClick={() => setViewing(row)}
    >
      {row.permitTypeLabel ||
        permitTypes.find((type) => type.code === row.permitTypeCode)?.name ||
        t("permits.field.permitType")}
    </button>
  );
  const statusBlock = (row: PermitChecklistItemResponse) => (
    <div className="flex flex-col items-start gap-1">
      <PermitStatusBadge status={row.status} />
      <PermitExemptionBadge status={row.exemptionStatus} />
      <p className="text-xs text-muted-foreground">{permitNextStep(row, t, lang)}</p>
      {row.returnCount > 0 ? (
        <p className="text-xs text-muted-foreground">
          {t("permits.returnCount", { count: row.returnCount })}
        </p>
      ) : null}
    </div>
  );
  const dateBlock = (row: PermitChecklistItemResponse) => {
    const date = keyDate(row, t, lang);
    return (
      <div>
        <p className="whitespace-nowrap tabular-nums">
          <span className="text-muted-foreground">{date.label}: </span>
          {date.value}
        </p>
        {riskLabels(row, t).map((label) => (
          <p key={label} className="text-xs font-medium text-danger-strong">
            {label}
          </p>
        ))}
      </div>
    );
  };
  const approverLine = (row: PermitChecklistItemResponse) =>
    row.approverName ? (
      <p className="text-xs text-muted-foreground">
        {t("permits.approverShort")}: {row.approverName}
      </p>
    ) : null;
  const updateButton = (row: PermitChecklistItemResponse) =>
    canManage ? (
      <Button variant="outline" size="sm" onClick={() => setEditing(row)}>
        {t("permits.action.updateShort")}
      </Button>
    ) : null;

  const quickViews = [
    { value: "" as Flag, label: t("common.all") },
    {
      value: "overdue" as Flag,
      label: t("permits.risk.overdue"),
      count: risk?.overdue,
      urgent: true,
    },
    { value: "dueSoon" as Flag, label: t("permits.risk.dueSoon"), count: risk?.dueSoon },
    {
      value: "expiringSoon" as Flag,
      label: t("permits.risk.expiringSoon"),
      count: risk?.expiringSoon,
    },
  ].filter((view) => view.value === "" || view.value === flag || (view.count ?? 0) > 0);

  return (
    <div>
      <ListPanel
        views={
          <ListTabs
            label={t("permits.views")}
            tabs={quickViews}
            value={flag}
            onChange={(next) => {
              setFlag(next);
              setPage(1);
            }}
          />
        }
        search={
          <div className="relative">
            <Search className="pointer-events-none absolute left-2.5 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              aria-label={t("permits.filter.searchLabel")}
              className="pl-8"
              value={search}
              onChange={(event) => {
                setSearch(event.target.value);
                setPage(1);
              }}
              placeholder={t("permits.filter.search")}
            />
          </div>
        }
        filterCount={filterCount}
        filtersOpen={filtersOpen}
        onFiltersOpenChange={setFiltersOpen}
        onClear={narrowed ? clearFilters : undefined}
        filters={
          <>
            {projectOptions.length > 0
              ? filterSelect(
                  t("permits.field.project"),
                  projectId != null ? String(projectId) : "",
                  (next) => onProjectChange(next ? Number(next) : null),
                  [{ value: "", label: t("permits.filter.allProjects") }, ...projectOptions],
                )
              : null}
            <FieldScope className="space-y-1">
              <Label className="text-xs">{t("permits.field.status")}</Label>
              <Select
                value={status || "__all__"}
                onValueChange={(value) => {
                  setStatus(value === "__all__" ? "" : (value as PermitStatus));
                  setPage(1);
                }}
              >
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="__all__">{t("permits.filter.allStatuses")}</SelectItem>
                  {PERMIT_STATUSES.map((option) => (
                    <SelectItem key={option} value={option}>
                      {t(`permits.status.${option}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            {filterSelect(t("permits.field.permitType"), permitTypeCode, setPermitTypeCode, [
              { value: "", label: t("permits.filter.allTypes") },
              ...permitTypes.map((type) => ({ value: type.code, label: type.name })),
            ])}
            {userOptions.length > 0 ? (
              <>
                {filterSelect(
                  t("permits.field.owner"),
                  ownerUserId != null ? String(ownerUserId) : "",
                  (next) => setOwnerUserId(next ? Number(next) : null),
                  [{ value: "", label: t("permits.filter.allOwners") }, ...userOptions],
                )}
                {filterSelect(
                  t("permits.field.approver"),
                  approverUserId != null ? String(approverUserId) : "",
                  (next) => setApproverUserId(next ? Number(next) : null),
                  [{ value: "", label: t("permits.filter.allApprovers") }, ...userOptions],
                )}
              </>
            ) : null}
          </>
        }
        footer={
          total > PAGE_SIZE ? (
            <ListPagination
              page={page}
              pageSize={PAGE_SIZE}
              total={total}
              onPageChange={setPage}
              disabled={loading}
            />
          ) : undefined
        }
      >
        {loading ? (
          <div className="p-3">
            <ListSkeleton />
          </div>
        ) : error ? (
          <div className="p-3">
            <PageError message={error} onRetry={() => void fetchList()} />
          </div>
        ) : rows.length === 0 ? (
          <div className="p-3">
            {narrowed ? (
              <PageNoMatches onClear={clearFilters} />
            ) : (
              <PageEmpty message={t("permits.empty")} />
            )}
          </div>
        ) : (
          <>
            <div className="divide-y xl:hidden">
              {rows.map((row) => (
                <article key={row.id} className="space-y-2 p-3 text-sm">
                  <div>
                    {openButton(row)}
                    <p className="break-words text-xs text-muted-foreground">
                      {row.operationalProjectCode} · {row.operationalProjectName}
                    </p>
                    <p className="break-words text-xs text-muted-foreground">
                      {[row.issuingAgency, row.isRequired ? t("legalTemplates.required") : null]
                        .filter(Boolean)
                        .join(" · ")}
                    </p>
                  </div>
                  {statusBlock(row)}
                  {dateBlock(row)}
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="text-xs text-muted-foreground">
                      <p>
                        {t("permits.field.owner")}: {row.ownerName ?? "—"}
                      </p>
                      {approverLine(row)}
                    </div>
                    {updateButton(row)}
                  </div>
                </article>
              ))}
            </div>

            <table className="hidden w-full table-fixed text-sm xl:table">
              <thead className="border-b bg-muted/30 text-left text-xs text-muted-foreground">
                <tr>
                  <th className="w-[19%] px-3 py-2 font-medium">{t("permits.field.permitType")}</th>
                  <th className="w-[20%] px-3 py-2 font-medium">{t("permits.field.project")}</th>
                  <th className="w-[21%] px-3 py-2 font-medium">{t("permits.field.status")}</th>
                  <th className="w-[14%] px-3 py-2 font-medium">{t("permits.table.dates")}</th>
                  <th className="w-[13%] px-3 py-2 font-medium">{t("permits.table.people")}</th>
                  <th className="w-32 px-3 py-2">
                    <span className="sr-only">{t("common.actions")}</span>
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y">
                {rows.map((row) => (
                  <tr key={row.id} className="align-top hover:bg-muted/40">
                    <td className="px-3 py-3">
                      {openButton(row)}
                      {row.issuingAgency ? (
                        <p className="break-words text-xs text-muted-foreground">
                          {row.issuingAgency}
                        </p>
                      ) : null}
                      {row.isRequired ? (
                        <p className="text-xs text-muted-foreground">
                          {t("legalTemplates.required")}
                        </p>
                      ) : null}
                    </td>
                    <td className="break-words px-3 py-3">
                      <p className="font-medium text-foreground">
                        {row.operationalProjectName ?? "—"}
                      </p>
                      {row.operationalProjectCode ? (
                        <p className="mt-1 font-mono text-xs text-muted-foreground">
                          {row.operationalProjectCode}
                        </p>
                      ) : null}
                    </td>
                    <td className="px-3 py-3">{statusBlock(row)}</td>
                    <td className="px-3 py-3">{dateBlock(row)}</td>
                    <td className="break-words px-3 py-3">
                      <PersonChip name={row.ownerName} size="xs" />
                      <div className="mt-1 space-y-0.5">
                        {approverLine(row)}
                        {row.workTaskId ? (
                          <p className="text-xs text-muted-foreground">
                            {taskStatusLabel(t, row.workTaskStatus)} · {row.progressPercent}%
                          </p>
                        ) : null}
                      </div>
                    </td>
                    <td className="px-3 py-3 text-right">{updateButton(row)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </>
        )}
      </ListPanel>

      <PermitDetailDialog
        permit={viewing}
        canManage={canManage}
        onClose={() => setViewing(null)}
        onEdit={(row) => {
          setViewing(null);
          setEditing(row);
        }}
        onChanged={async (row) => {
          // An upload can finish after the dialog closed; do not reopen it.
          setViewing((current) => (current?.id === row.id ? row : current));
          await fetchList();
        }}
        onRemoved={async (id) => {
          setViewing(null);
          if (Number(searchParams.get("permitId")) === id) {
            const next = new URLSearchParams(searchParams);
            next.delete("permitId");
            setSearchParams(next, { replace: true });
          }
          await fetchList();
        }}
      />
      {editing ? (
        <PermitFormDialog
          key={editing.id}
          permit={editing}
          ownerOptions={userOptions}
          onClose={() => setEditing(null)}
          onSaved={async () => {
            setEditing(null);
            await fetchList();
          }}
          onUploaded={async (id) => {
            const { data } = await adminApi.getPermit(id);
            setEditing((current) => (current?.id === id ? data : current));
            await fetchList();
          }}
        />
      ) : null}
    </div>
  );
}
