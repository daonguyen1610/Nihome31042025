import { useCallback, useEffect, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Plus, Search } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { ListPanel, PageHeader } from "@/components/admin/ListLayout";
import { WorkspaceTabList, workspaceTabClass } from "@/components/admin/WorkspaceTabList";
import { Tabs, TabsTrigger, TabsContent } from "@/components/ui/tabs";
import { PersonChip } from "@/components/admin/PersonChip";
import {
  InlineWarning,
  PageEmpty,
  PageError,
  PageLoading,
  PageNoMatches,
} from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import {
  EQUIPMENT_KINDS,
  EQUIPMENT_STATUSES,
  equipmentApi,
  type EquipmentDetail,
  type EquipmentKind,
  type EquipmentList,
  type EquipmentListItem,
  type EquipmentPerson,
  type EquipmentProjectOption,
  type EquipmentStatus,
} from "@/services/equipmentApi";
import {
  CancelPaperDialog,
  CompleteRequestDialog,
  ConfirmTransferDialog,
  EquipmentFormDialog,
  RequestDialog,
  RetireDialog,
  ServiceLogDialog,
  TransferDialog,
} from "./EquipmentDialogs";
import {
  EquipmentDetailSheet,
  type EquipmentDialogKind,
  type RunEquipmentAction,
} from "./EquipmentDetailSheet";
import { EquipmentCode, EquipmentStatusPill, OverdueBadge } from "./equipmentUi";
import { usePlaceLabel } from "./usePlaceLabel";

const PAGE_SIZE = 25;
const selectClass =
  "flex h-9 w-full rounded-md border border-input bg-card px-3 py-1.5 text-[13px] ring-offset-background transition-[border-color,box-shadow] duration-150 hover:border-border focus-visible:border-brand/60 focus-visible:outline-none focus-visible:ring-[3px] focus-visible:ring-brand/15 pointer-coarse:h-11";
/** The filter value for the company warehouse; a project is its id. */
const COMPANY = "company";

type View = "" | "overdue";

/** Máy móc, thiết bị (M-12): where each machine is, who holds it and when it is due for maintenance. */
export default function EquipmentPage() {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const placeLabel = usePlaceLabel();
  const [searchParams, setSearchParams] = useSearchParams();
  const [list, setList] = useState<EquipmentList | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [view, setView] = useState<View>("");
  const [search, setSearch] = useState("");
  const [typed, setTyped] = useState("");
  const [place, setPlace] = useState("");
  const [kind, setKind] = useState<"" | EquipmentKind>("");
  const [status, setStatus] = useState<"" | EquipmentStatus>("");
  const [page, setPage] = useState(1);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [places, setPlaces] = useState<EquipmentProjectOption[]>([]);
  const [holders, setHolders] = useState<EquipmentPerson[]>([]);
  const [confirmers, setConfirmers] = useState<EquipmentPerson[] | null>(null);
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [detail, setDetail] = useState<EquipmentDetail | null>(null);
  const [dialog, setDialog] = useState<EquipmentDialogKind | { kind: "create" } | null>(null);
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const canManage = has(ADMIN_PERMS.equipmentManage);
  const canTransfer = has(ADMIN_PERMS.equipmentTransfer);

  // A notification link can arrive while the page is open, so follow the address, not only the first load.
  const linkedId = Number(searchParams.get("id")) || null;
  useEffect(() => {
    if (linkedId) setSelectedId(linkedId);
  }, [linkedId]);

  // The search runs a moment after typing stops, so each key press is not a request.
  useEffect(() => {
    const timer = window.setTimeout(() => {
      setSearch(typed.trim());
      setPage(1);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [typed]);

  // Only the newest answer counts: a slow, older one must not replace it.
  const listRequest = useRef(0);
  const wantedId = useRef<number | null>(null);

  const load = useCallback(async () => {
    const request = ++listRequest.current;
    setLoading(true);
    setError(null);
    try {
      const { data } = await equipmentApi.list({
        search: search || undefined,
        atCompany: place === COMPANY || undefined,
        projectId: place && place !== COMPANY ? Number(place) : undefined,
        kind: kind || undefined,
        status: status || undefined,
        overdue: view === "overdue" || undefined,
        page,
        pageSize: PAGE_SIZE,
      });
      if (request === listRequest.current) setList(data);
    } catch (cause) {
      if (request === listRequest.current) setError(uiError(cause));
    } finally {
      if (request === listRequest.current) setLoading(false);
    }
  }, [search, place, kind, status, view, page, uiError]);
  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    equipmentApi
      .places()
      .then((response) => setPlaces(response.data))
      .catch((cause) => toast({ variant: "destructive", title: uiError(cause) }));
  }, [toast, uiError]);

  const loadDetail = useCallback(
    async (id: number) => {
      try {
        const { data } = await equipmentApi.get(id);
        if (wantedId.current === id) setDetail(data);
      } catch (cause) {
        if (wantedId.current !== id) return;
        setSelectedId(null);
        toast({ variant: "destructive", title: uiError(cause) });
      }
    },
    [toast, uiError],
  );
  useEffect(() => {
    wantedId.current = selectedId;
    setDetail(null);
    if (selectedId !== null) void loadDetail(selectedId);
  }, [selectedId, loadDetail]);

  const closeSheet = () => {
    setSelectedId(null);
    setActionError(null);
    if (searchParams.has("id")) setSearchParams({}, { replace: true });
  };
  const closeDialog = () => {
    setActionError(null);
    setDialog(null);
  };

  /** Pickers load when a dialog first needs them; a person who cannot use the dialog never asks. */
  const openDialog = (next: EquipmentDialogKind | { kind: "create" }) => {
    setActionError(null);
    const fail = (cause: unknown) => {
      setDialog(null);
      toast({ variant: "destructive", title: uiError(cause) });
    };
    if ((next.kind === "create" || next.kind === "edit") && holders.length === 0)
      equipmentApi
        .holders()
        .then((response) => setHolders(response.data))
        .catch(fail);
    if (next.kind === "transfer") {
      setConfirmers(null);
      equipmentApi
        .confirmers()
        .then((response) => setConfirmers(response.data))
        .catch(fail);
    }
    setDialog(next);
  };

  const run: RunEquipmentAction = async (action, message) => {
    setBusy(true);
    setActionError(null);
    try {
      const { data } = await action();
      setDetail(data);
      setSelectedId(data.item.id);
      setDialog(null);
      toast({ title: message });
      void load();
      return true;
    } catch (cause) {
      setActionError(uiError(cause));
      // A refusal often means the paper changed under this person, so show it as it is now.
      if (selectedId !== null) void loadDetail(selectedId);
      return false;
    } finally {
      setBusy(false);
    }
  };

  const reset = () => {
    setView("");
    setTyped("");
    setSearch("");
    setPlace("");
    setKind("");
    setStatus("");
    setPage(1);
  };
  const filterCount = [place, kind, status].filter(Boolean).length;
  const narrowed = Boolean(search || filterCount || view);
  const items = list?.items ?? [];
  const overdueCount = list?.overdueCount ?? 0;
  const calibrationOverdue = list?.overdueCalibrationCount ?? 0;

  return (
    <AdminLayout>
      <div className="space-y-4" data-testid="equipment-page">
        <PageHeader
          title={t("equipment.title")}
          count={list?.total}
          description={t("equipment.description")}
          actions={
            canManage ? (
              <Button onClick={() => openDialog({ kind: "create" })}>
                <Plus className="mr-2 h-4 w-4" />
                {t("equipment.register")}
              </Button>
            ) : null
          }
        />
        {calibrationOverdue > 0 ? (
          <InlineWarning
            message={t("equipment.calibrationOverdue", { count: calibrationOverdue })}
            action={
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => {
                  // The count covers the whole company, so no earlier filter may hide a machine.
                  reset();
                  setView("overdue");
                  setKind("Surveying");
                }}
              >
                {t("equipment.showThem")}
              </Button>
            }
          />
        ) : null}
        <Tabs
          value={view || "all"}
          onValueChange={(value) => {
            setView(value === "overdue" ? "overdue" : "");
            setPage(1);
          }}
        >
          <WorkspaceTabList
            aria-label={t("equipment.viewsLabel")}
            previousLabel={t("common.prev")}
            nextLabel={t("common.next")}
          >
            <TabsTrigger value="all" className={workspaceTabClass}>
              {t("common.all")}
            </TabsTrigger>
            <TabsTrigger value="overdue" className={workspaceTabClass}>
              {t("equipment.tab.overdue")}
              <span className="ml-2 tabular-nums">{overdueCount}</span>
            </TabsTrigger>
          </WorkspaceTabList>
          <TabsContent value={view || "all"} className="mt-4 animate-none">
            <ListPanel
              search={
                <div className="relative">
                  <Search
                    className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
                    aria-hidden
                  />
                  <Input
                    type="search"
                    className="pl-9 max-md:min-h-11"
                    value={typed}
                    placeholder={t("common.search")}
                    aria-label={t("equipment.search")}
                    onChange={(event) => setTyped(event.target.value)}
                  />
                </div>
              }
              filterCount={filterCount}
              filtersOpen={filtersOpen}
              onFiltersOpenChange={setFiltersOpen}
              onClear={narrowed ? reset : undefined}
              filters={
                <>
                  <div className="space-y-1">
                    <Label htmlFor="equipment-filter-place">{t("equipment.field.place")}</Label>
                    <SearchableSelect
                      id="equipment-filter-place"
                      value={place}
                      onChange={(next) => {
                        setPlace(next);
                        setPage(1);
                      }}
                      options={[
                        { value: "", label: t("equipment.allPlaces") },
                        { value: COMPANY, label: t("equipment.place.company") },
                        ...places.map((x) => ({
                          value: String(x.id),
                          label: `${x.code} · ${x.name}`,
                        })),
                      ]}
                      ariaLabel={t("equipment.field.place")}
                    />
                  </div>
                  <div className="space-y-1">
                    <Label htmlFor="equipment-filter-kind">{t("equipment.field.kind")}</Label>
                    <select
                      id="equipment-filter-kind"
                      className={selectClass}
                      value={kind}
                      onChange={(event) => {
                        setKind(event.target.value as "" | EquipmentKind);
                        setPage(1);
                      }}
                    >
                      <option value="">{t("equipment.allKinds")}</option>
                      {EQUIPMENT_KINDS.map((value) => (
                        <option key={value} value={value}>
                          {t(`equipment.kind.${value}`)}
                        </option>
                      ))}
                    </select>
                  </div>
                  <div className="space-y-1">
                    <Label htmlFor="equipment-filter-status">{t("equipment.field.status")}</Label>
                    <select
                      id="equipment-filter-status"
                      className={selectClass}
                      value={status}
                      onChange={(event) => {
                        setStatus(event.target.value as "" | EquipmentStatus);
                        setPage(1);
                      }}
                    >
                      <option value="">{t("equipment.allStatuses")}</option>
                      {EQUIPMENT_STATUSES.map((value) => (
                        <option key={value} value={value}>
                          {t(`equipment.status.${value}`)}
                        </option>
                      ))}
                    </select>
                  </div>
                </>
              }
              footer={
                list && list.total > 0 ? (
                  <ListPagination
                    page={page}
                    pageSize={PAGE_SIZE}
                    total={list.total}
                    onPageChange={setPage}
                    disabled={loading}
                  />
                ) : undefined
              }
            >
              {!error && (
                <div
                  className={cn(
                    "hidden border-b bg-workspace px-4 py-3 text-xs font-medium text-muted-foreground",
                    equipmentGrid,
                  )}
                >
                  <span>
                    {t("equipment.field.code")} · {t("equipment.field.name")}
                  </span>
                  <span>{t("equipment.field.place")}</span>
                  <span>{t("equipment.field.holder")}</span>
                  <span className="text-right">{t("equipment.field.status")}</span>
                </div>
              )}
              {error ? (
                <div className="p-4">
                  <PageError message={error} onRetry={() => void load()} />
                </div>
              ) : loading && !list ? (
                <PageLoading />
              ) : items.length === 0 ? (
                <div className="p-4">
                  {narrowed ? (
                    <PageNoMatches onClear={reset} />
                  ) : (
                    <PageEmpty
                      message={t(canManage ? "equipment.emptyManage" : "equipment.empty")}
                    />
                  )}
                </div>
              ) : (
                <ul className={cn("divide-y", loading && "opacity-60")}>
                  {items.map((item) => (
                    <EquipmentRow
                      key={item.id}
                      item={item}
                      place={placeLabel(item.place)}
                      lang={lang}
                      current={item.id === selectedId}
                      onSelect={() => setSelectedId(item.id)}
                    />
                  ))}
                </ul>
              )}
            </ListPanel>
          </TabsContent>
        </Tabs>
      </div>

      <EquipmentDetailSheet
        detail={detail}
        loading={selectedId !== null}
        busy={busy}
        error={dialog === null ? actionError : null}
        onOpenDialog={openDialog}
        onRun={run}
        onClose={closeSheet}
      />

      {dialog?.kind === "create" ? (
        <EquipmentFormDialog
          detail={null}
          places={places}
          holders={holders}
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={(fields, projectId) =>
            run(() => equipmentApi.create({ ...fields, projectId }), t("equipment.created"))
          }
        />
      ) : null}
      {dialog?.kind === "edit" && detail ? (
        <EquipmentFormDialog
          detail={detail}
          places={places}
          holders={holders}
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={(fields) =>
            run(
              () =>
                equipmentApi.update(detail.item.id, {
                  ...fields,
                  rowVersion: dialog.rowVersion,
                }),
              t("equipment.saved"),
            )
          }
        />
      ) : null}
      {dialog?.kind === "transfer" && detail && canTransfer ? (
        <TransferDialog
          detail={detail}
          places={places}
          confirmers={confirmers}
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={(body) =>
            run(
              () => equipmentApi.createTransfer(detail.item.id, body),
              t("equipment.transfers.created"),
            )
          }
        />
      ) : null}
      {dialog?.kind === "confirmTransfer" && detail ? (
        <ConfirmTransferDialog
          detail={detail}
          transfer={dialog.transfer}
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={(conditionOnReceipt) =>
            run(
              () =>
                equipmentApi.confirmTransfer(dialog.transfer.id, {
                  conditionOnReceipt,
                  rowVersion: dialog.transfer.rowVersion,
                }),
              t("equipment.transfers.confirmed"),
            )
          }
        />
      ) : null}
      {dialog?.kind === "cancelTransfer" && detail ? (
        <CancelPaperDialog
          detail={detail}
          paper="cancelTransfer"
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={() =>
            run(
              () => equipmentApi.cancelTransfer(dialog.transfer.id, dialog.transfer.rowVersion),
              t("equipment.transfers.cancelled"),
            )
          }
        />
      ) : null}
      {dialog?.kind === "cancelRequest" && detail ? (
        <CancelPaperDialog
          detail={detail}
          paper="cancelRequest"
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={() =>
            run(
              () => equipmentApi.cancelRequest(dialog.request.id, dialog.request.rowVersion),
              t("equipment.requests.cancelled"),
            )
          }
        />
      ) : null}
      {dialog?.kind === "request" && detail ? (
        <RequestDialog
          detail={detail}
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={(body) =>
            run(
              () => equipmentApi.createRequest(detail.item.id, body),
              t("equipment.requests.created"),
            )
          }
        />
      ) : null}
      {dialog?.kind === "completeRequest" && detail ? (
        <CompleteRequestDialog
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={(conditionAfter) =>
            run(
              () =>
                equipmentApi.completeRequest(dialog.request.id, {
                  conditionAfter,
                  rowVersion: dialog.request.rowVersion,
                }),
              t("equipment.requests.completed"),
            )
          }
        />
      ) : null}
      {dialog?.kind === "serviceLog" && detail ? (
        <ServiceLogDialog
          detail={detail}
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={(body) =>
            run(
              () =>
                equipmentApi.recordService(detail.item.id, {
                  ...body,
                  rowVersion: detail.item.rowVersion,
                }),
              t("equipment.logs.recorded"),
            )
          }
        />
      ) : null}
      {dialog?.kind === "retire" && detail ? (
        <RetireDialog
          detail={detail}
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={() =>
            run(
              () => equipmentApi.retire(detail.item.id, detail.item.rowVersion),
              t("equipment.retired"),
            )
          }
        />
      ) : null}
    </AdminLayout>
  );
}

/** One machine: its code and name first, where it is and who holds it, then its status and next due day. */
const equipmentGrid =
  "md:grid md:grid-cols-[minmax(0,2fr)_minmax(0,1.25fr)_minmax(0,1fr)_minmax(0,1.4fr)] md:items-center md:gap-4";

function EquipmentRow({
  item,
  place,
  lang,
  current,
  onSelect,
}: {
  item: EquipmentListItem;
  place: string;
  lang: string;
  current: boolean;
  onSelect: () => void;
}) {
  const { t } = useI18n();
  const note = item.hasPendingTransfer
    ? t("equipment.row.pendingTransfer")
    : item.openRequestKind
      ? t(`equipment.row.openRequest.${item.openRequestKind}`)
      : null;
  return (
    <li>
      <button
        type="button"
        aria-current={current ? "true" : undefined}
        onClick={onSelect}
        className={cn(
          "flex w-full flex-col gap-2.5 p-4 text-left transition-[background-color,box-shadow] duration-150 hover:bg-info-soft hover:shadow-[inset_2.5px_0_0_hsl(var(--brand)/0.7)] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring pointer-coarse:min-h-11",
          equipmentGrid,
          current && "bg-info-soft shadow-[inset_3px_0_0_hsl(var(--brand))]",
        )}
      >
        <span className="min-w-0 space-y-1.5">
          <span className="flex flex-wrap items-center gap-x-2 gap-y-1">
            <EquipmentCode code={item.code} />
            <span className="text-xs text-muted-foreground">
              {t(`equipment.kind.${item.kind}`)}
            </span>
          </span>
          <span className="line-clamp-2 text-sm font-medium text-foreground sm:line-clamp-1">
            {item.name}
          </span>
        </span>
        <span className="min-w-0 break-words text-sm text-muted-foreground">
          <span className="mr-2 text-xs md:hidden">{t("equipment.field.place")}</span>
          {place}
        </span>
        <span className="flex min-w-0 items-center gap-2">
          <span className="text-xs text-muted-foreground md:hidden">
            {t("equipment.field.holder")}
          </span>
          <PersonChip name={item.holderName} size="xs" />
        </span>
        <span className="flex min-w-0 flex-col items-start gap-1 text-left md:items-end md:text-right">
          <span className="text-xs text-muted-foreground md:hidden">
            {t("equipment.field.status")}
          </span>
          <span className="flex flex-wrap justify-end gap-1">
            <EquipmentStatusPill status={item.status} />
            <OverdueBadge item={item} />
          </span>
          {note ? (
            <span className="flex max-w-44 items-start gap-1.5 text-xs font-medium">
              <span className="mt-1 h-2 w-2 shrink-0 rounded-full bg-primary" aria-hidden />
              {note}
            </span>
          ) : null}
          {item.nextServiceDueOn ? (
            <span className="font-mono text-xs tabular-nums text-muted-foreground">
              {t(`equipment.nextDue.${item.serviceKind}`)}:{" "}
              {formatDate(item.nextServiceDueOn, lang)}
            </span>
          ) : null}
        </span>
      </button>
    </li>
  );
}
