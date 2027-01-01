import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import {
  AlertTriangle,
  CheckCheck,
  Ban,
  Loader2,
  Pencil,
  Plus,
  RefreshCw,
  Search,
  Send,
  ThumbsUp,
} from "lucide-react";
import { ListPanel, ListTabs, PageHeader, statusTabs } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { RegisterTable } from "@/components/admin/RegisterTable";
import {
  ArchivedBadge,
  RecordArchiveActions,
  RecordArchiveInfo,
  RecordArchiveViews,
} from "@/components/admin/RecordArchive";
import { quoteArchiveApi } from "@/services/admin/recordArchiveApi";
import {
  isPendingApprover,
  quoteActionButtons,
  quoteArchiveNeedsApproval,
} from "@/lib/quoteActions";
import BlockedNote from "@/components/admin/BlockedNote";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { useI18n } from "@/lib/i18n";
import { useListExport } from "@/hooks/useListExport";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { cn } from "@/lib/utils";
import { randomId } from "@/lib/randomId";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useAppSelector } from "@/store";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { PageError, PageNoMatches, ListSkeleton } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { MoneyInput } from "@/components/ui/money-input";
import { Textarea } from "@/components/ui/textarea";
import { Label } from "@/components/ui/label";
import { Badge } from "@/components/ui/badge";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  adminApi,
  QUOTE_STATUSES,
  type CreateQuoteRequest,
  type QuoteCreationOptions,
  type QuotePickerOption,
  type QuoteListItemResponse,
  type QuoteListParams,
  type QuoteType,
  QUOTE_TYPES,
  type QuoteStatus,
} from "@/services/adminApi";
import { todayIsoDate, formatDate, formatMoney } from "@/lib/displaySettings";
import { QUOTE_STATUS_STYLES as STATUS_STYLES, quoteStatusLabelKey } from "@/lib/crmStatusStyles";

// -------- Static styling --------

// Which workflow buttons make sense given the current status.
const ACTIONS_BY_STATUS: Record<QuoteStatus, Array<"submit" | "approve" | "send" | "cancel">> = {
  Draft: ["submit"],
  PendingApproval: ["approve", "cancel"],
  Approved: ["send", "cancel"],
  SentToCustomer: ["cancel"],
  CustomerApproved: [],
  Rejected: [],
  Expired: ["cancel"],
  Cancelled: [],
};

type BasicQuoteDraft = Pick<
  CreateQuoteRequest,
  "customerId" | "operationalProjectId" | "opportunityId" | "note" | "type"
>;

const workspaceQuoteStatuses = QUOTE_STATUSES.filter(
  (status) => status !== "SentToCustomer" && status !== "CustomerApproved",
);

const emptyCreate = (): BasicQuoteDraft => ({
  opportunityId: 0,
  note: "",
  type: undefined,
});

const pickerOption = ({ id, name, code }: QuotePickerOption) => ({
  value: String(id),
  label: name,
  hint: code || "#" + id,
});

// -------- Component --------

const AdminQuotes = () => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const currentUserId = useAppSelector((state) => state.auth.user?.userId ?? null);
  const onBehalfOf = useOnBehalfDecisions();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();

  const canManage = has(ADMIN_PERMS.quotesManage);
  const canApprove = has(ADMIN_PERMS.quotesApprove);
  const canSend = has(ADMIN_PERMS.quotesSend);
  const canSeeAll = has(ADMIN_PERMS.quotesViewAll);
  // The server lets only the owner, or someone who sees every quote, change or send one.
  const reaches = (row: QuoteListItemResponse) => canSeeAll || row.ownerUserId === currentUserId;

  // ---------- list state ----------
  const [rows, setRows] = useState<QuoteListItemResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [archived, setArchived] = useState(false);
  const [page, setPage] = useState(1);
  // null until the first response: a count that is not known yet must not read as zero.
  const [tabCounts, setTabCounts] = useState<Record<string, number> | null>(null);
  const tabCount = tabCounts
    ? Object.values(tabCounts).reduce((sum, value) => sum + value, 0)
    : undefined;
  const [filtersOpen, setFiltersOpen] = useState(false);
  const pageSize = 20;

  // filters
  const [statusFilter, setStatusFilter] = useState<QuoteStatus | "">(
    () => QUOTE_STATUSES.find((value) => value === searchParams.get("status")) ?? "",
  );
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [minValue, setMinValue] = useState<string>("");
  const [maxValue, setMaxValue] = useState<string>("");
  const customerIdParam = Number(searchParams.get("customerId"));
  const customerIdFilter =
    Number.isInteger(customerIdParam) && customerIdParam > 0 ? customerIdParam : undefined;

  useEffect(() => {
    const h = window.setTimeout(() => {
      setSearch(searchInput);
      setPage(1);
    }, 350);
    return () => window.clearTimeout(h);
  }, [searchInput]);

  // The filters shared by the visible page and the export.
  const listFilters = useMemo(() => {
    const params: QuoteListParams = {};
    if (customerIdFilter) params.customerId = customerIdFilter;
    if (statusFilter) params.status = statusFilter;
    if (minValue) params.minValue = Number(minValue);
    if (maxValue) params.maxValue = Number(maxValue);
    if (search.trim()) params.search = search.trim();
    return params;
  }, [customerIdFilter, statusFilter, minValue, maxValue, search]);

  const listRequest = useRef(0);
  const fetchList = useCallback(async () => {
    const request = ++listRequest.current;
    setLoading(true);
    setError(null);
    try {
      const { data } = await adminApi.listQuotes({ ...listFilters, archived, page, pageSize });
      if (request !== listRequest.current) return;
      setRows(data.items);
      setTotal(data.total);
      setTabCounts(data.statusCounts ?? {});
    } catch (err) {
      if (request === listRequest.current) setError(uiError(err));
    } finally {
      if (request === listRequest.current) setLoading(false);
    }
  }, [archived, page, listFilters, uiError]);

  useEffect(() => {
    void fetchList();
  }, [fetchList]);

  // ---------- create dialog ----------
  const [creating, setCreating] = useState(false);
  const [fileMode, setFileMode] = useState(true);
  const [mainFile, setMainFile] = useState<File | null>(null);
  const [projectNameText, setProjectNameText] = useState("");
  const [createForm, setCreateForm] = useState<BasicQuoteDraft>(emptyCreate());
  const [saving, setSaving] = useState(false);
  const [createError, setCreateError] = useState<string | null>(null);
  const createAttempt = useRef({ body: "", key: "" });

  // ---------- server-backed opportunity picker ----------
  const [customers, setCustomers] = useState<QuotePickerOption[]>([]);
  const [picker, setPicker] = useState<QuoteCreationOptions | null>(null);
  const [pickerLoading, setPickerLoading] = useState(false);
  const [pickerFailed, setPickerFailed] = useState(false);
  const pickerRequest = useRef(0);
  const [customerSearch, setCustomerSearch] = useState("");
  const customerSearched = useRef(false);
  const opportunities = picker?.opportunities ?? [];
  const loadPicker = useCallback(
    async (params: Parameters<typeof adminApi.getQuoteCreationOptions>[0]) => {
      const request = ++pickerRequest.current;
      setPickerLoading(true);
      setPickerFailed(false);
      try {
        const { data } = await adminApi.getQuoteCreationOptions(params);
        if (pickerRequest.current !== request) return;
        if (!params.customerId)
          setCustomers((current) => (data.customers.length ? data.customers : current));
        else if (!data.customer && data.emptyReason === "scope")
          setCustomers((current) => current.filter((item) => item.id !== params.customerId));
        setPicker(data);
        setCreateForm((current) => {
          const retained = data.opportunities.find(
            (item) => item.id === (params.opportunityId ?? current.opportunityId),
          );
          return {
            ...current,
            customerId: data.customer?.id,
            operationalProjectId: data.customer
              ? params.opportunityId
                ? (retained?.projectId ?? params.projectId)
                : params.projectId
              : undefined,
            opportunityId:
              retained?.id ??
              (!params.method && data.opportunities.length === 1 ? data.opportunities[0].id : 0),
          };
        });
      } catch {
        if (pickerRequest.current !== request) return;
        setPickerFailed(true);
      } finally {
        if (pickerRequest.current === request) setPickerLoading(false);
      }
    },
    [],
  );

  // The list is capped, so typing asks the server again. Clearing restores the first page.
  useEffect(() => {
    if (!creating || (!customerSearch && !customerSearched.current)) return;
    customerSearched.current = true;
    let cancelled = false;
    const timer = window.setTimeout(async () => {
      try {
        const { data } = await adminApi.getQuoteCreationOptions({
          search: customerSearch.trim() || undefined,
          ...(fileMode ? { method: "File" as const } : {}),
        });
        if (!cancelled) setCustomers(data.customers);
      } catch {
        if (!cancelled) setPickerFailed(true);
      }
    }, 300);
    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [creating, customerSearch, fileMode]);

  const openedFromQuery = useRef(false);
  const openCreate = useCallback(
    (opportunityId?: number, customerId?: number, file = true) => {
      createAttempt.current = { body: "", key: "" };
      setFileMode(file);
      setMainFile(null);
      setProjectNameText("");
      setCreateForm(emptyCreate());
      setCustomers([]);
      setCustomerSearch("");
      customerSearched.current = false;
      setPicker(null);
      setCreateError(null);
      setCreating(true);
      void loadPicker({ opportunityId, customerId, method: file ? "File" : undefined });
    },
    [loadPicker],
  );

  useEffect(() => {
    if (openedFromQuery.current || !canManage || archived) return;
    if (searchParams.get("create") !== "1") return;
    // ?create=1 alone (e.g. returning from catalog setup) opens an empty form;
    // with an opportunityId it is preselected.
    const opportunityId = Number(searchParams.get("opportunityId"));
    openedFromQuery.current = true;
    const customerId = Number(searchParams.get("customerId"));
    openCreate(
      Number.isInteger(opportunityId) && opportunityId > 0 ? opportunityId : undefined,
      Number.isInteger(customerId) && customerId > 0 ? customerId : undefined,
      searchParams.get("method") !== "calculated",
    );
  }, [archived, canManage, openCreate, searchParams]);

  const changePickerScope = (customerId: number, projectId?: number) => {
    setCreateError(null);
    if (customerId !== createForm.customerId) setPicker(null);
    setCreateForm((current) => ({ ...current, customerId, operationalProjectId: projectId }));
    void loadPicker({ customerId, projectId, method: fileMode ? "File" : undefined });
  };

  const handleCreate = async () => {
    if (saving) return;
    setCreateError(null);
    if (!createForm.customerId) {
      setCreateError(t("quotes.opportunityPicker.pickCustomer"));
      return;
    }
    if (fileMode) {
      if (!mainFile) {
        setCreateError(t("quotes.error.fileMainRequired"));
        return;
      }
      setSaving(true);
      try {
        const payload = {
          customerId: createForm.customerId,
          operationalProjectId: createForm.operationalProjectId,
          opportunityId: createForm.opportunityId || undefined,
          projectNameText: createForm.operationalProjectId
            ? undefined
            : projectNameText.trim() || undefined,
          file: mainFile,
        };
        const body = JSON.stringify({
          ...payload,
          file: [mainFile.name, mainFile.size, mainFile.lastModified],
        });
        if (createAttempt.current.body !== body) createAttempt.current = { body, key: randomId() };
        const { data } = await adminApi.createFileQuote(payload, createAttempt.current.key);
        toast({ title: t("quotes.created") });
        setCreating(false);
        navigate(`/admin/quotes/${data.id}`);
      } catch (err) {
        setCreateError(uiError(err));
      } finally {
        setSaving(false);
      }
      return;
    }
    if (
      pickerLoading ||
      pickerFailed ||
      !opportunities.some((opportunity) => opportunity.id === createForm.opportunityId)
    ) {
      setCreateError(t("quotes.validation.pickOpportunity"));
      return;
    }
    if (!createForm.type) {
      setCreateError(t("quotes.validation.pickType"));
      return;
    }
    setSaving(true);
    try {
      const payload = {
        opportunityId: createForm.opportunityId,
        customerId: createForm.customerId,
        operationalProjectId: createForm.operationalProjectId,
        note: createForm.note?.trim() || undefined,
        type: createForm.type,
        discountPercent: 0,
        vatPercent: 8,
        draftOnly: true,
      };
      const body = JSON.stringify(payload);
      if (createAttempt.current.body !== body) createAttempt.current = { body, key: randomId() };
      const { data } = await adminApi.createQuote(payload, createAttempt.current.key);
      toast({ title: t("quotes.created") });
      setCreating(false);
      navigate(`/admin/quotes/${data.id}`);
    } catch (err) {
      setCreateError(uiError(err));
    } finally {
      setSaving(false);
    }
  };
  // ---------- inline workflow actions ----------
  const [pendingAction, setPendingAction] = useState<number | null>(null);

  const runAction = async (id: number, fn: () => Promise<unknown>, successKey: string) => {
    setPendingAction(id);
    try {
      await fn();
      toast({ title: t(successKey) });
      await fetchList();
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setPendingAction(null);
    }
  };

  const rowVersionFor = (id: number) => rows.find((row) => row.id === id)?.rowVersion;
  const handleSubmit = (id: number) => navigate(`/admin/quotes/${id}`);
  const handleApprove = (id: number) => navigate(`/admin/quotes/${id}`);
  const handleSend = (id: number) => navigate(`/admin/quotes/${id}`);
  const handleCancel = (id: number) =>
    runAction(
      id,
      () =>
        adminApi.cancelQuote(id, {
          note: t("quotes.action.cancel"),
          rowVersion: rowVersionFor(id),
        }),
      "quotes.updated",
    );
  const { exporting, exportList } = useListExport();
  const exportQuotes = () =>
    exportList<QuoteListItemResponse>({
      filename: "quotes",
      loadPage: (nextPage) =>
        adminApi.listQuotes({ ...listFilters, archived, page: nextPage, pageSize: 100 }),
      columns: [
        { header: t("quotes.field.code"), value: "code" },
        { header: t("quotes.field.opportunity"), value: (q) => q.opportunityName ?? "" },
        { header: t("quotes.field.customer"), value: (q) => q.customerName ?? "" },
        { header: t("quotes.field.method"), value: (q) => t(`quotes.method.${q.method}`) },
        { header: t("quotes.field.grandTotal"), value: "grandTotal" },
        { header: t("common.currency"), value: "currency" },
        { header: t("quotes.field.status"), value: (q) => t(quoteStatusLabelKey(q.status)) },
        {
          header: t("quotes.field.validUntil"),
          value: (q) => formatDate(q.validUntil?.slice(0, 10)),
        },
        { header: t("quotes.field.owner"), value: (q) => q.ownerName ?? "" },
        { header: t("quotes.field.version"), value: "version" },
      ],
    });

  const rowActions = (r: QuoteListItemResponse, compact?: boolean) => (
    <RowActions
      row={r}
      canManage={canManage}
      canApprove={canApprove}
      decides={r.approvalApproverUserId === currentUserId || !!onBehalfOf("Quote", r.id)}
      reaches={reaches(r)}
      canSend={canSend}
      pending={pendingAction === r.id}
      onSubmit={handleSubmit}
      onApprove={handleApprove}
      onSend={handleSend}
      onCancel={handleCancel}
      t={t}
      compact={compact}
    />
  );

  return (
    <>
      <div className="space-y-4">
        <PageHeader
          title={t("quotes.title")}
          count={tabCount}
          description={t("quotes.subtitle")}
          actions={
            <>
              <RecordArchiveViews
                archived={archived}
                onChange={(next) => {
                  listRequest.current++;
                  setLoading(true);
                  setArchived(next);
                  setPage(1);
                }}
              />
              <Button
                aria-label={t("common.refresh")}
                variant="outline"
                onClick={() => void fetchList()}
                disabled={loading}
              >
                <RefreshCw className={cn("h-4 w-4", loading && "animate-spin")} />
              </Button>
              <AdminExportButton
                onClick={() => void exportQuotes()}
                disabled={total === 0 || exporting}
                label={exporting ? t("common.exporting") : undefined}
              />
              {canManage && !archived && (
                <Button onClick={() => openCreate(undefined, customerIdFilter)}>
                  <Plus className="mr-1.5 h-4 w-4" />
                  {t("quotes.create.upload")}
                </Button>
              )}
            </>
          }
        />

        <ListPanel
          views={
            <ListTabs
              label={t("quotes.field.status")}
              tabs={statusTabs(
                t("common.all"),
                workspaceQuoteStatuses,
                tabCounts,
                statusFilter,
                (value) => t(quoteStatusLabelKey(value)),
              )}
              value={statusFilter}
              onChange={(next) => {
                setStatusFilter(next);
                setPage(1);
              }}
            />
          }
          footer={
            !error && (
              <ListPagination
                page={page}
                pageSize={pageSize}
                total={total}
                onPageChange={setPage}
                disabled={loading}
              />
            )
          }
          search={
            <>
              <div className="relative flex-1 min-w-[220px]">
                <Search className="pointer-events-none absolute left-2 top-1/2 -translate-y-1/2 h-4 w-4 text-muted-foreground" />
                <Input
                  aria-label={t("common.search")}
                  className="pl-8"
                  placeholder={t("quotes.filter.search")}
                  value={searchInput}
                  onChange={(e) => setSearchInput(e.target.value)}
                />
              </div>
            </>
          }
          filterCount={
            [minValue !== "", maxValue !== "", customerIdFilter !== undefined].filter(Boolean)
              .length
          }
          filtersOpen={filtersOpen}
          onFiltersOpenChange={setFiltersOpen}
          onClear={
            searchInput !== "" ||
            statusFilter !== "" ||
            [minValue !== "", maxValue !== "", customerIdFilter !== undefined].some(Boolean)
              ? () => {
                  setSearchInput("");
                  setSearch("");
                  setStatusFilter("");
                  setMinValue("");
                  setMaxValue("");
                  setPage(1);
                  setSearchParams({});
                }
              : undefined
          }
          filters={
            <>
              <div className="space-y-1">
                <Label className="text-xs" htmlFor="quote-minValue">
                  {t("quotes.filter.minValue")}
                </Label>
                <MoneyInput
                  id="quote-minValue"
                  aria-label={t("quotes.filter.minValue")}
                  value={Number(minValue) || 0}
                  onChange={(value) => setMinValue(value ? String(value) : "")}
                />
              </div>
              <div className="space-y-1">
                <Label className="text-xs" htmlFor="quote-maxValue">
                  {t("quotes.filter.maxValue")}
                </Label>
                <MoneyInput
                  id="quote-maxValue"
                  aria-label={t("quotes.filter.maxValue")}
                  value={Number(maxValue) || 0}
                  onChange={(value) => setMaxValue(value ? String(value) : "")}
                />
              </div>
            </>
          }
        >
          {loading && rows.length === 0 ? (
            <div className="p-3">
              <ListSkeleton />
            </div>
          ) : error ? (
            <PageError message={error} onRetry={() => void fetchList()} />
          ) : rows.length === 0 && Object.keys(listFilters).length > 0 ? (
            <div className="p-3">
              <PageNoMatches
                onClear={() => {
                  setSearchInput("");
                  setSearch("");
                  setStatusFilter("");
                  setMinValue("");
                  setMaxValue("");
                  setPage(1);
                  setSearchParams({});
                }}
              />
            </div>
          ) : rows.length === 0 ? (
            <div className="p-10 text-center">
              <p className="text-muted-foreground">
                {t(archived ? "recordArchive.empty" : "quotes.empty")}
              </p>
              {canManage && !archived && (
                <Button
                  variant="outline"
                  className="mt-4"
                  onClick={() => openCreate(undefined, customerIdFilter)}
                >
                  <Plus className="mr-1.5 h-4 w-4" />
                  {t("quotes.emptyCta")}
                </Button>
              )}
            </div>
          ) : (
            <RegisterTable
              label={t("quotes.title")}
              rows={rows}
              emptyMessage={t(archived ? "recordArchive.empty" : "quotes.empty")}
              onOpen={(r) => navigate(`/admin/quotes/${r.id}`)}
              columns={[
                {
                  header: `${t("quotes.field.opportunity")} / ${t("quotes.field.customer")}`,
                  className: "w-2/5",
                  cell: (r) => (
                    <>
                      <span className="block break-words font-semibold text-foreground">
                        {r.opportunityName ?? r.projectName ?? r.projectNameText ?? "—"}
                      </span>
                      <span className="mt-1 block break-words text-xs text-muted-foreground">
                        <Link
                          to={`/admin/quotes/${r.id}`}
                          className="font-mono text-primary hover:underline"
                          onClick={(event) => event.stopPropagation()}
                        >
                          {r.code}
                        </Link>
                        {` · V${r.version}`}
                        {r.customerName && ` · ${r.customerName}`}
                        <ArchivedBadge archived={r.customerArchived} />
                      </span>
                      <ArchivedBadge record={r} />
                      <RecordArchiveInfo record={r} />
                    </>
                  ),
                },
                {
                  header: `${t("quotes.field.grandTotal")} / ${t("quotes.field.validUntil")}`,
                  className: "md:text-right",
                  cell: (r) => (
                    <span className="block md:text-right">
                      <span className="block whitespace-nowrap font-mono font-semibold tabular-nums">
                        {r.status === "Draft" && r.grandTotal === 0
                          ? t("quotes.inputPrice.pricePending")
                          : formatMoney(r.grandTotal, r.currency)}
                      </span>
                      <span className="mt-1 block font-mono text-xs tabular-nums text-muted-foreground">
                        {formatDate(r.validUntil?.slice(0, 10))}
                      </span>
                    </span>
                  ),
                },
                {
                  header: `${t("quotes.field.status")} / ${t("quotes.field.owner")}`,
                  cell: (r) => (
                    <>
                      <StatusCell
                        status={r.status}
                        expiring={r.isExpiringSoon}
                        expired={isPastValidity(r) && r.status !== "Expired"}
                        t={t}
                      />
                      <span className="mt-1 block text-xs text-muted-foreground">
                        {r.ownerName ?? "—"}
                      </span>
                    </>
                  ),
                },
                {
                  header: t("common.actions"),
                  className: "text-right",
                  cellClassName: "max-md:col-span-2",
                  cell: (r) => {
                    const canMove =
                      reaches(r) && (canApprove || !quoteArchiveNeedsApproval(r.status));
                    return (
                      <div
                        className="flex flex-wrap items-center gap-2 md:justify-end"
                        onClick={(event) => event.stopPropagation()}
                      >
                        {!r.archivedAt && (
                          <>
                            <div className="xl:hidden">{rowActions(r, true)}</div>
                            <div className="row-actions-reveal hidden xl:block">
                              {rowActions(r)}
                            </div>
                          </>
                        )}
                        <RecordArchiveActions
                          record={r}
                          name={r.code}
                          api={quoteArchiveApi}
                          canArchive={
                            canMove && pendingAction !== r.id && has(ADMIN_PERMS.quotesArchive)
                          }
                          canRestore={canMove && has(ADMIN_PERMS.quotesRestore)}
                          canPurge={reaches(r) && has(ADMIN_PERMS.quotesPurge)}
                          showArchivedInfo={false}
                          onChanged={() => void fetchList()}
                        />
                      </div>
                    );
                  },
                },
              ]}
            />
          )}
        </ListPanel>
      </div>

      <Dialog
        open={creating && canManage && !archived}
        onOpenChange={(open) => !open && setCreating(false)}
      >
        <DialogContent
          className="min-w-0 w-[calc(100vw-1rem)] max-w-xl max-h-[90dvh] overflow-y-auto overflow-x-hidden"
          data-testid="quote-create-dialog"
        >
          <DialogHeader className="min-w-0">
            <DialogTitle>
              {t(fileMode ? "quotes.create.upload" : "quotes.create.usePricing")}
            </DialogTitle>
            {!fileMode && (
              <DialogDescription>{t("quotes.opportunityPicker.createHint")}</DialogDescription>
            )}
          </DialogHeader>
          <div className="min-w-0 space-y-4">
            <Button
              type="button"
              variant="outline"
              onClick={() => {
                const file = !fileMode;
                setFileMode(file);
                setMainFile(null);
                setCreateError(null);
                void loadPicker({
                  customerId: createForm.customerId,
                  opportunityId: createForm.opportunityId || undefined,
                  method: file ? "File" : undefined,
                });
              }}
            >
              {t(fileMode ? "quotes.create.usePricing" : "quotes.create.upload")}
            </Button>
            {fileMode && (
              <FieldScope className="min-w-0">
                <Label htmlFor="quote-main-file">{t("quotes.documents.main")} *</Label>
                <Input
                  id="quote-main-file"
                  type="file"
                  required
                  accept=".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg"
                  onChange={(event) => {
                    createAttempt.current = { body: "", key: "" };
                    setMainFile(event.target.files?.[0] ?? null);
                  }}
                />
              </FieldScope>
            )}
            <FieldScope className="min-w-0">
              <Label>{t("quotes.field.customer")} *</Label>
              <SearchableSelect
                required
                data-testid="quote-create-customer"
                value={createForm.customerId?.toString()}
                onChange={(value) => changePickerScope(Number(value))}
                options={[
                  ...(picker?.customer && !customers.some((c) => c.id === picker.customer?.id)
                    ? [picker.customer]
                    : []),
                  ...customers,
                ].map(pickerOption)}
                searchValue={customerSearch}
                onSearchValueChange={setCustomerSearch}
                shouldFilter={false}
                placeholder={t("customers.picker.select")}
                searchPlaceholder={t("customers.picker.search")}
                loading={pickerLoading && customers.length === 0}
                loadingText={t("common.loading")}
              />
            </FieldScope>
            <FieldScope className="min-w-0">
              <Label>
                {t(
                  fileMode
                    ? "tenders.field.operationalProject"
                    : "quotes.opportunityPicker.projectFilter",
                )}
              </Label>
              <SearchableSelect
                data-testid="quote-create-project"
                value={createForm.operationalProjectId?.toString() ?? "all"}
                onChange={(value) => {
                  if (createForm.customerId)
                    changePickerScope(
                      createForm.customerId,
                      value === "all" ? undefined : Number(value),
                    );
                }}
                options={[
                  {
                    value: "all",
                    label: t(
                      fileMode ? "quotes.field.noProject" : "quotes.opportunityPicker.allProjects",
                    ),
                  },
                  ...(picker?.projects ?? []).map(pickerOption),
                ]}
                disabled={!createForm.customerId || !picker?.projects.length}
              />
            </FieldScope>
            {fileMode && !createForm.operationalProjectId && (
              <FieldScope>
                <Label htmlFor="quote-create-project-name">
                  {t("quotes.field.projectNameText")}
                </Label>
                <Input
                  id="quote-create-project-name"
                  value={projectNameText}
                  maxLength={300}
                  onChange={(event) => setProjectNameText(event.target.value)}
                />
              </FieldScope>
            )}
            <FieldScope className="min-w-0">
              <Label>
                {t("quotes.field.opportunity")}
                {!fileMode && " *"}
              </Label>
              <SearchableSelect
                required={!fileMode}
                data-testid="quote-create-opportunity"
                className="min-w-0"
                value={!pickerLoading && !pickerFailed ? createForm.opportunityId.toString() : null}
                onChange={(value) =>
                  setCreateForm((current) => ({ ...current, opportunityId: Number(value) }))
                }
                options={[
                  ...(fileMode ? [{ value: "0", label: t("quotes.field.noOpportunity") }] : []),
                  ...opportunities.map((opportunity) => ({
                    value: String(opportunity.id),
                    label: [`#${opportunity.id}`, opportunity.name, opportunity.projectName]
                      .filter(Boolean)
                      .join(" · "),
                    hint: opportunity.projectCode ?? undefined,
                  })),
                ]}
                placeholder={t("quotes.opportunityPicker.placeholder")}
                emptyText={t("quotes.opportunityPicker.empty")}
                disabled={!createForm.customerId || pickerLoading || pickerFailed}
                loading={pickerLoading}
                loadingText={t("common.loading")}
              />
            </FieldScope>
            {pickerFailed && (
              <p role="alert" className="text-sm text-destructive">
                {t("quotes.opportunityPicker.loadError")}
              </p>
            )}
            {fileMode &&
              !createForm.opportunityId &&
              picker?.warnings?.some(
                (warning) => warning.code === "QUOTE_OPEN_OPPORTUNITY_NOT_SELECTED",
              ) && (
                <p className="text-sm text-muted-foreground">
                  {t("quotes.warning.openOpportunityNotSelected")}
                </p>
              )}
            {!fileMode && !pickerLoading && !pickerFailed && picker?.emptyReason && (
              <div aria-live="polite" className="space-y-1 text-sm text-muted-foreground">
                {picker.emptyReason === "scope" && <p>{t("quotes.opportunityPicker.scope")}</p>}
                {picker.emptyReason === "noOpportunity" && (
                  <>
                    <p>{t("quotes.opportunityPicker.noOpportunity")}</p>
                    {picker.canCreateOpportunity ? (
                      <Button asChild variant="outline">
                        <Link to={`/admin/opportunities/new?customerId=${createForm.customerId}`}>
                          {t("opportunities.new")}
                        </Link>
                      </Button>
                    ) : (
                      <p>{t("quotes.opportunityPicker.createPermission")}</p>
                    )}
                  </>
                )}
                {picker.blockers?.map((blocker) => (
                  <p key={blocker.id}>
                    {picker.emptyReason === "gateRequired" ? (
                      <Link
                        className="text-primary underline"
                        to={`/admin/opportunities/${blocker.id}?tab=assessment`}
                      >
                        {t("quotes.opportunityPicker.gateRequired", { name: blocker.name })}
                      </Link>
                    ) : (
                      <Link
                        className="text-primary underline"
                        to={`/admin/opportunities/${blocker.id}`}
                      >
                        {t("quotes.opportunityPicker.projectRequired", { name: blocker.name })}
                      </Link>
                    )}
                  </p>
                ))}
              </div>
            )}
            {!fileMode && (
              <>
                <FieldScope>
                  <Label>{t("quotes.field.type")}</Label>
                  <Select
                    value={createForm.type ?? undefined}
                    onValueChange={(value) =>
                      setCreateForm({ ...createForm, type: value as QuoteType })
                    }
                  >
                    <SelectTrigger data-testid="quote-create-type">
                      <SelectValue placeholder={t("quotes.type.notSet")} />
                    </SelectTrigger>
                    <SelectContent>
                      {QUOTE_TYPES.map((type) => (
                        <SelectItem key={type} value={type}>
                          {t(`contracts.type.${type}`)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </FieldScope>
                <FieldScope>
                  <Label>{t("quotes.field.note")}</Label>
                  <Textarea
                    rows={3}
                    maxLength={4000}
                    value={createForm.note ?? ""}
                    onChange={(event) => setCreateForm({ ...createForm, note: event.target.value })}
                  />
                </FieldScope>
              </>
            )}
            {createError && <p className="text-sm text-destructive">{createError}</p>}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setCreating(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              data-testid="quote-create-save"
              onClick={() => void handleCreate()}
              disabled={saving || pickerLoading}
            >
              {saving && <Loader2 className="mr-1.5 h-3.5 w-3.5 animate-spin" />}
              {t("quotes.createAction")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
};

// -------- small local presentation helpers --------

interface RowActionsProps {
  row: QuoteListItemResponse;
  canManage: boolean;
  canApprove: boolean;
  canSend: boolean;
  decides: boolean;
  reaches: boolean;
  pending: boolean;
  onSubmit: (id: number) => void;
  onApprove: (id: number) => void;
  onSend: (id: number) => void;
  onCancel: (id: number) => void;
  t: (k: string) => string;
  /** When true, action labels render alongside the icon for touch targets. */
  compact?: boolean;
}

const CLOSED_QUOTE_STATUSES: QuoteStatus[] = ["CustomerApproved", "Rejected", "Cancelled"];

/** Same rule as the server: an open quote is valid through its whole validity day. */
const isPastValidity = (quote: { status: QuoteStatus; validUntil: string | null }) =>
  !CLOSED_QUOTE_STATUSES.includes(quote.status) &&
  quote.validUntil != null &&
  quote.validUntil.slice(0, 10) < todayIsoDate();

const RowActions = ({
  row,
  canManage,
  canApprove,
  canSend,
  decides,
  reaches,
  pending,
  onSubmit,
  onApprove,
  onSend,
  onCancel,
  t,
  compact,
}: RowActionsProps) => {
  const expired = isPastValidity(row);
  // After the validity day the server refuses submit and send; a pending approval still decides.
  const actions = ACTIONS_BY_STATUS[row.status].filter(
    (action) =>
      (action !== "submit" || row.grandTotal > 0) &&
      (action !== "send" || row.method !== "File") &&
      !(expired && (action === "submit" || action === "send")),
  );
  const run = { submit: onSubmit, approve: onApprove, send: onSend, cancel: onCancel };
  const icons = {
    submit: <ThumbsUp className="h-3.5 w-3.5" />,
    approve: <CheckCheck className="h-3.5 w-3.5" />,
    send: <Send className="h-3.5 w-3.5" />,
    cancel: <Ban className="h-3.5 w-3.5" />,
  };
  const buttons = quoteActionButtons(
    actions.filter((action): action is keyof typeof run => action in run),
    { canApprove, decides, canManage, canSend, reaches },
  );
  const approverOnly = isPendingApprover(actions, { canApprove, decides });
  const reasons = new Set(buttons.flatMap((button) => button.blocked ?? []));
  if (canManage && !approverOnly && !reaches) reasons.add("notOwner");
  return (
    <div className={cn("flex gap-1", compact ? "flex-wrap justify-start" : "justify-end")}>
      {buttons.map(({ action, blocked }) => {
        const label = t(`quotes.action.${action}`);
        return (
          // A disabled button gets no pointer events, so the wrapper carries the reason.
          <span
            key={action}
            title={blocked ? `${label}. ${t(`common.blocked.${blocked}`)}` : label}
          >
            <Button
              variant="ghost"
              size="sm"
              className="px-2 text-muted-foreground hover:text-foreground"
              aria-label={label}
              onClick={() => run[action](row.id)}
              disabled={pending || !!blocked}
            >
              {icons[action]}
              {compact && <span className="ml-1 text-xs">{label}</span>}
            </Button>
          </span>
        );
      })}
      {compact && [...reasons].map((reason) => <BlockedNote key={reason} reason={reason} />)}
      <Button
        asChild
        variant="ghost"
        size="sm"
        className="px-2 text-muted-foreground hover:text-foreground"
        title={t(canManage && reaches ? "common.edit" : "common.view")}
        disabled={pending}
      >
        <Link to={`/admin/quotes/${row.id}`}>
          <Pencil className="h-3.5 w-3.5" />
          {compact && (
            <span className="ml-1 text-xs">
              {t(canManage && reaches ? "common.edit" : "common.view")}
            </span>
          )}
        </Link>
      </Button>
    </div>
  );
};

const StatusCell = ({
  status,
  expiring,
  expired,
  t,
}: {
  status: QuoteStatus;
  expiring: boolean;
  expired: boolean;
  t: (k: string) => string;
}) => (
  <div className="flex flex-wrap items-center gap-1.5">
    <Badge variant="outline" className={cn("whitespace-nowrap", STATUS_STYLES[status])}>
      {t(quoteStatusLabelKey(status))}
    </Badge>
    {expired && (
      <span className="inline-flex items-center gap-1 text-xs font-medium text-destructive">
        <AlertTriangle className="h-3 w-3" />
        {t("quotes.status.Expired")}
      </span>
    )}
    {expiring && (
      <span
        className="inline-flex items-center gap-1 text-xs font-medium text-destructive"
        title={t("quotes.expiringSoon")}
      >
        <AlertTriangle className="h-3 w-3" />
        {t("quotes.expiringSoon")}
      </span>
    )}
  </div>
);

export default AdminQuotes;
