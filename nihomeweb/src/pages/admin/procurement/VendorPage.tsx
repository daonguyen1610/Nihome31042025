import { useUiError } from "@/hooks/useUiError";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { getUiError } from "@/lib/apiError";
import { useCallback, useEffect, useState } from "react";
import {
  ArrowDownAZ,
  ArrowRight,
  ArrowUpAZ,
  Eye,
  Pencil,
  Plus,
  Search,
  Trash2,
} from "lucide-react";
import { useNavigate } from "react-router-dom";
import AdminLayout from "@/components/layout/AdminLayout";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import { ListPanel, PageHeader } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { PageEmpty, PageError, PageLoading, PageNoMatches } from "@/components/PageState";
import { Label } from "@/components/ui/label";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { createCsvFilename, downloadCsv } from "@/lib/exportCsv";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type CreateVendorRequest,
  type DeletionImpactResponse,
  type UpdateVendorRequest,
  type VendorListParams,
  type VendorResponse,
  type VendorType,
} from "@/services/adminApi";
import VendorForm from "./VendorForm";

const TYPES: VendorType[] = ["Supplier", "SubContractor", "Both"];

const ACTIVE_VENDOR = STATUS_TONE_CLASSES.success;

export default function VendorPage() {
  const uiError = useUiError();
  const { t } = useI18n();
  const { has } = usePermissions();
  const { toast } = useToast();
  const navigate = useNavigate();
  const canManage = has(ADMIN_PERMS.vendorsManage);
  const canExport = has(ADMIN_PERMS.vendorsExport);
  const [rows, setRows] = useState<VendorResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [type, setType] = useState<VendorType | "all">("all");
  const [status, setStatus] = useState<"all" | "active" | "inactive">("all");
  const [approval, setApproval] = useState<"all" | "approved" | "unapproved">("all");
  const [sortDirection, setSortDirection] = useState<"asc" | "desc">("asc");
  const [page, setPage] = useState(1);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState<VendorResponse | null>(null);
  const [pendingDelete, setPendingDelete] = useState<VendorResponse | null>(null);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteError, setDeleteError] = useState<string | null>(null);
  const [loadingImpact, setLoadingImpact] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [exporting, setExporting] = useState(false);
  const pageSize = 20;

  useEffect(() => {
    const timeout = window.setTimeout(() => {
      setSearch(searchInput.trim());
      setPage(1);
    }, 300);
    return () => window.clearTimeout(timeout);
  }, [searchInput]);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const params: VendorListParams = { page, pageSize, sortBy: "companyName", sortDirection };
      if (type !== "all") params.vendorType = type;
      if (status !== "all") params.isActive = status === "active";
      if (approval !== "all") params.isApproved = approval === "approved";
      if (search) params.search = search;
      const { data } = await adminApi.listVendors(params);
      setRows(data.items);
      setTotal(data.total);
    } catch (loadError) {
      setError(uiError(loadError));
    } finally {
      setLoading(false);
    }
  }, [approval, page, search, sortDirection, status, type, uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  const create = async (request: CreateVendorRequest) => {
    await adminApi.createVendor(request);
    setCreating(false);
    toast({ title: t("proc.vendors.created") });
    await load();
  };

  const update = async (request: UpdateVendorRequest) => {
    if (!editing) return;
    await adminApi.updateVendor(editing.id, request);
    setEditing(null);
    toast({ title: t("proc.vendors.updated") });
    await load();
  };

  const openDelete = async (vendor: VendorResponse) => {
    setPendingDelete(vendor);
    setDeleteImpact(null);
    setDeleteError(null);
    setLoadingImpact(true);
    try {
      setDeleteImpact((await adminApi.getVendorDeletionImpact(vendor.id)).data);
    } catch (impactError) {
      setDeleteError(uiError(impactError) || t("common.error"));
    } finally {
      setLoadingImpact(false);
    }
  };

  const deleteVendor = async (confirmation: string) => {
    if (!pendingDelete) return;
    setDeleting(true);
    setDeleteError(null);
    try {
      return (
        await adminApi.deleteVendor(pendingDelete.id, {
          planToken: deleteImpact!.planToken,
          confirmation,
          rowVersion: pendingDelete.rowVersion,
        })
      ).data;
    } catch (deleteError) {
      setDeleteError(uiError(deleteError) || t("common.error"));
      throw deleteError;
    } finally {
      setDeleting(false);
    }
  };

  const deleteCompleted = async () => {
    setPendingDelete(null);
    setDeleteImpact(null);
    toast({ title: t("proc.vendors.deleted") });
    if (rows.length === 1 && page > 1) setPage((current) => current - 1);
    else await load();
  };

  const exportRows = async () => {
    setExporting(true);
    try {
      const params: VendorListParams = {
        page: 1,
        pageSize: 100,
        sortBy: "companyName",
        sortDirection,
      };
      if (type !== "all") params.vendorType = type;
      if (status !== "all") params.isActive = status === "active";
      if (approval !== "all") params.isApproved = approval === "approved";
      if (search) params.search = search;

      const firstPage = (await adminApi.listVendors(params)).data;
      const exportData = [...firstPage.items];
      const pageCount = Math.ceil(firstPage.total / firstPage.pageSize);
      for (let exportPage = 2; exportPage <= pageCount; exportPage += 1) {
        const response = await adminApi.listVendors({ ...params, page: exportPage });
        exportData.push(...response.data.items);
      }

      downloadCsv({
        filename: createCsvFilename("vendors"),
        rows: exportData,
        columns: [
          { header: t("proc.vendors.field.code"), value: "vendorCode" },
          { header: t("proc.vendors.field.companyName"), value: "companyName" },
          {
            header: t("proc.vendors.field.type"),
            value: (row) => t(`proc.vendors.type.${row.vendorType}`),
          },
          { header: t("proc.vendors.field.taxCode"), value: "taxCode" },
          { header: t("proc.vendors.field.contactPerson"), value: "contactPerson" },
          { header: t("proc.vendors.field.phone"), value: "phone" },
          { header: t("proc.vendors.field.email"), value: "email" },
          {
            header: t("proc.vendors.field.status"),
            value: (row) =>
              t(row.isActive ? "proc.vendors.status.active" : "proc.vendors.status.inactive"),
          },
          {
            header: t("proc.vendors.field.approval"),
            value: (row) =>
              t(row.isApproved ? "proc.vendors.isApproved" : "proc.vendors.notApproved"),
          },
        ],
      });
    } catch (exportError) {
      toast({ variant: "destructive", title: uiError(exportError) || t("common.error") });
    } finally {
      setExporting(false);
    }
  };

  const filterCount = [type, status, approval].filter((value) => value !== "all").length;
  const hasFilter = Boolean(searchInput.trim() || filterCount);
  const clearFilters = () => {
    setSearchInput("");
    setSearch("");
    setType("all");
    setStatus("all");
    setApproval("all");
    setPage(1);
  };

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("proc.vendors.title")}
          count={total}
          description={t("proc.vendors.subtitle")}
          actions={
            <>
              {canExport && (
                <AdminExportButton
                  className="min-h-11 sm:min-h-10"
                  onClick={() => void exportRows()}
                  disabled={total === 0 || loading || exporting}
                />
              )}
              {canManage && (
                <Button onClick={() => setCreating(true)} className="min-h-11 gap-2 sm:min-h-10">
                  <Plus className="h-4 w-4" />
                  {t("proc.vendors.action.create")}
                </Button>
              )}
            </>
          }
        />

        <ListPanel
          search={
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                aria-label={t("common.search")}
                value={searchInput}
                onChange={(event) => setSearchInput(event.target.value)}
                placeholder={t("proc.vendors.searchPlaceholder")}
                className="min-h-11 pl-9 sm:min-h-10"
              />
            </div>
          }
          filterCount={filterCount}
          filtersOpen={filtersOpen}
          onFiltersOpenChange={setFiltersOpen}
          onClear={hasFilter ? clearFilters : undefined}
          tools={
            <Button
              className="min-h-11 gap-2 sm:min-h-10"
              variant="outline"
              title={t("proc.vendors.sort.companyName")}
              onClick={() => setSortDirection((current) => (current === "asc" ? "desc" : "asc"))}
            >
              {sortDirection === "asc" ? (
                <ArrowDownAZ className="h-4 w-4" />
              ) : (
                <ArrowUpAZ className="h-4 w-4" />
              )}
              <span>{t("proc.vendors.sort.companyName")}</span>
            </Button>
          }
          filters={
            <>
              <div>
                <Label htmlFor="vendor-filter-type">{t("proc.vendors.field.type")}</Label>
                <Select
                  value={type}
                  onValueChange={(value) => {
                    setType(value as VendorType | "all");
                    setPage(1);
                  }}
                >
                  <SelectTrigger
                    id="vendor-filter-type"
                    aria-label={t("proc.vendors.field.type")}
                    className="mt-1 min-h-11 sm:min-h-10"
                  >
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">{t("proc.vendors.filter.allTypes")}</SelectItem>
                    {TYPES.map((item) => (
                      <SelectItem key={item} value={item}>
                        {t(`proc.vendors.type.${item}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              <div>
                <Label htmlFor="vendor-filter-status">{t("proc.vendors.field.status")}</Label>
                <Select
                  value={status}
                  onValueChange={(value) => {
                    setStatus(value as typeof status);
                    setPage(1);
                  }}
                >
                  <SelectTrigger
                    id="vendor-filter-status"
                    aria-label={t("proc.vendors.field.status")}
                    className="mt-1 min-h-11 sm:min-h-10"
                  >
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">{t("proc.vendors.filter.allStatuses")}</SelectItem>
                    <SelectItem value="active">{t("proc.vendors.status.active")}</SelectItem>
                    <SelectItem value="inactive">{t("proc.vendors.status.inactive")}</SelectItem>
                  </SelectContent>
                </Select>
              </div>
              <div>
                <Label htmlFor="vendor-filter-approval">{t("proc.vendors.field.approval")}</Label>
                <Select
                  value={approval}
                  onValueChange={(value) => {
                    setApproval(value as typeof approval);
                    setPage(1);
                  }}
                >
                  <SelectTrigger
                    id="vendor-filter-approval"
                    aria-label={t("proc.vendors.field.approval")}
                    className="mt-1 min-h-11 sm:min-h-10"
                  >
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">{t("proc.vendors.filter.allApprovals")}</SelectItem>
                    <SelectItem value="approved">{t("proc.vendors.isApproved")}</SelectItem>
                    <SelectItem value="unapproved">{t("proc.vendors.notApproved")}</SelectItem>
                  </SelectContent>
                </Select>
              </div>
            </>
          }
          footer={
            <ListPagination
              page={page}
              pageSize={pageSize}
              total={total}
              onPageChange={setPage}
              disabled={loading}
            />
          }
        >
          {loading ? (
            <PageLoading />
          ) : error ? (
            <PageError message={error} onRetry={() => void load()} />
          ) : rows.length === 0 ? (
            hasFilter ? (
              <PageNoMatches onClear={clearFilters} />
            ) : (
              <PageEmpty message={t("proc.vendors.empty")} />
            )
          ) : (
            <>
              <div className="hidden overflow-x-auto xl:block">
                <table className="w-full min-w-[820px] divide-y text-sm">
                  <thead className="bg-workspace/65 text-left text-xs text-muted-foreground">
                    <tr>
                      <th className="whitespace-nowrap px-3.5 py-2.5 font-medium">
                        {t("proc.vendors.field.code")}
                      </th>
                      <th className="whitespace-nowrap px-3.5 py-2.5 font-medium">
                        {t("proc.vendors.field.companyName")}
                      </th>
                      <th className="whitespace-nowrap px-3.5 py-2.5 font-medium">
                        {t("proc.vendors.field.type")}
                      </th>
                      <th className="whitespace-nowrap px-3.5 py-2.5 font-medium">
                        {t("proc.vendors.field.contact")}
                      </th>
                      <th className="whitespace-nowrap px-3.5 py-2.5 font-medium">
                        {t("proc.vendors.field.status")}
                      </th>
                      <th className="whitespace-nowrap px-3.5 py-2.5 text-right font-medium">
                        {t("common.actions")}
                      </th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border/80">
                    {rows.map((vendor) => (
                      <tr
                        key={vendor.id}
                        data-testid="vendor-row"
                        role="link"
                        tabIndex={0}
                        aria-label={`${t("common.view")}: ${vendor.companyName}`}
                        className="group cursor-pointer transition-colors hover:bg-workspace/55 focus-visible:bg-workspace/55 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring"
                        onClick={() => navigate(`/admin/vendors/${vendor.id}`)}
                        onKeyDown={(event) => {
                          if (event.currentTarget === event.target && event.key === "Enter")
                            navigate(`/admin/vendors/${vendor.id}`);
                        }}
                      >
                        <td className="px-3.5 py-2.5 font-mono text-xs font-medium text-foreground/90 group-hover:text-brand group-focus-visible:text-brand">
                          {vendor.vendorCode}
                        </td>
                        <td className="px-3.5 py-2.5">
                          <p className="text-[13px] font-semibold group-hover:text-brand group-focus-visible:text-brand">
                            {vendor.companyName}
                          </p>
                          <p className="mt-0.5 text-xs text-muted-foreground">
                            {vendor.tradeCategory || t("common.noData")}
                          </p>
                        </td>
                        <td className="px-3.5 py-2.5 text-[13px] text-foreground/85">
                          {t(`proc.vendors.type.${vendor.vendorType}`)}
                        </td>
                        <td className="px-3.5 py-2.5 text-[13px]">
                          <p>{vendor.contactPerson || t("common.noData")}</p>
                          <p className="mt-0.5 font-mono text-[11px] text-muted-foreground">
                            {vendor.phone || vendor.email || t("common.noData")}
                          </p>
                        </td>
                        <td className="px-3.5 py-2.5">
                          <Badge
                            variant="outline"
                            className={
                              vendor.isActive
                                ? `whitespace-nowrap ${ACTIVE_VENDOR}`
                                : `whitespace-nowrap ${STATUS_TONE_CLASSES.muted}`
                            }
                          >
                            {t(
                              vendor.isActive
                                ? "proc.vendors.status.active"
                                : "proc.vendors.status.inactive",
                            )}
                          </Badge>
                          <p
                            className={
                              vendor.isApproved
                                ? "mt-1 text-xs text-muted-foreground"
                                : "mt-1 text-xs font-medium text-warning-strong"
                            }
                          >
                            {t(
                              vendor.isApproved
                                ? "proc.vendors.isApproved"
                                : "proc.vendors.notApproved",
                            )}
                          </p>
                        </td>
                        <td className="px-3.5 py-2.5">
                          <div className="row-actions-reveal flex justify-end gap-0.5">
                            <Button
                              className="h-11 w-11 hover:bg-background"
                              variant="ghost"
                              size="icon"
                              title={t("common.view")}
                              aria-label={`${t("common.view")}: ${vendor.companyName}`}
                              onClick={(event) => {
                                event.stopPropagation();
                                navigate(`/admin/vendors/${vendor.id}`);
                              }}
                            >
                              <Eye className="h-4 w-4" />
                            </Button>
                            {canManage && (
                              <>
                                <Button
                                  className="h-11 w-11 hover:bg-background"
                                  variant="ghost"
                                  size="icon"
                                  title={t("common.edit")}
                                  aria-label={`${t("common.edit")}: ${vendor.companyName}`}
                                  onClick={(event) => {
                                    event.stopPropagation();
                                    setEditing(vendor);
                                  }}
                                >
                                  <Pencil className="h-4 w-4" />
                                </Button>
                                <Button
                                  variant="ghost"
                                  size="icon"
                                  title={t("common.delete")}
                                  aria-label={`${t("common.delete")}: ${vendor.companyName}`}
                                  className="h-11 w-11 text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                                  onClick={(event) => {
                                    event.stopPropagation();
                                    void openDelete(vendor);
                                  }}
                                >
                                  <Trash2 className="h-4 w-4" />
                                </Button>
                              </>
                            )}
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="divide-y xl:hidden">
                {rows.map((vendor) => (
                  <article
                    key={vendor.id}
                    data-testid="vendor-card"
                    className="transition-colors hover:bg-muted/40"
                  >
                    <button
                      type="button"
                      onClick={() => navigate(`/admin/vendors/${vendor.id}`)}
                      className="group w-full p-4 text-left outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring"
                    >
                      <div className="flex items-start justify-between gap-3">
                        <div className="min-w-0">
                          <p className="font-semibold transition-colors group-hover:text-primary group-focus-visible:text-primary">
                            {vendor.companyName}
                          </p>
                          <p className="mt-1 break-words text-xs text-muted-foreground">
                            {vendor.vendorCode} · {t(`proc.vendors.type.${vendor.vendorType}`)}
                          </p>
                          {!vendor.isApproved && (
                            <p className="mt-1 text-xs font-medium text-warning-strong">
                              {t("proc.vendors.notApproved")}
                            </p>
                          )}
                        </div>
                        <Badge
                          className={
                            vendor.isActive
                              ? `shrink-0 whitespace-nowrap ${ACTIVE_VENDOR}`
                              : `shrink-0 whitespace-nowrap ${STATUS_TONE_CLASSES.muted}`
                          }
                          variant="outline"
                        >
                          {t(
                            vendor.isActive
                              ? "proc.vendors.status.active"
                              : "proc.vendors.status.inactive",
                          )}
                        </Badge>
                      </div>
                      <div className="mt-4 flex items-end justify-between gap-3">
                        <div className="min-w-0">
                          <p className="text-sm">{vendor.contactPerson || t("common.noData")}</p>
                          <p className="mt-0.5 break-all text-xs text-muted-foreground">
                            {vendor.phone || vendor.email || t("common.noData")}
                          </p>
                        </div>
                        <ArrowRight className="h-5 w-5 shrink-0 text-muted-foreground" />
                      </div>
                    </button>
                    <div className="flex flex-wrap gap-1 px-2 pb-2">
                      <Button
                        className="min-h-11 min-w-24 flex-1"
                        variant="ghost"
                        size="sm"
                        onClick={() => navigate(`/admin/vendors/${vendor.id}`)}
                      >
                        <Eye className="mr-1.5 h-4 w-4" />
                        {t("common.view")}
                      </Button>
                      {canManage && (
                        <>
                          <Button
                            className="min-h-11 min-w-24 flex-1"
                            variant="ghost"
                            size="sm"
                            onClick={() => setEditing(vendor)}
                          >
                            <Pencil className="mr-1.5 h-4 w-4" />
                            {t("common.edit")}
                          </Button>
                          <Button
                            className="min-h-11 min-w-24 flex-1 text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                            variant="ghost"
                            size="sm"
                            onClick={() => void openDelete(vendor)}
                          >
                            <Trash2 className="mr-1.5 h-4 w-4" />
                            {t("common.delete")}
                          </Button>
                        </>
                      )}
                    </div>
                  </article>
                ))}
              </div>
            </>
          )}
        </ListPanel>
      </div>
      <Dialog open={creating} onOpenChange={setCreating}>
        <DialogContent className="max-h-[90vh] max-w-3xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t("proc.vendors.createTitle")}</DialogTitle>
            <DialogDescription>{t("proc.vendors.formDescription")}</DialogDescription>
          </DialogHeader>
          <VendorForm onSubmit={create} onCancel={() => setCreating(false)} />
        </DialogContent>
      </Dialog>
      <Dialog
        open={editing !== null}
        onOpenChange={(open) => {
          if (!open) setEditing(null);
        }}
      >
        <DialogContent className="max-h-[90vh] max-w-3xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t("proc.vendors.editTitle")}</DialogTitle>
            <DialogDescription>{t("proc.vendors.formDescription")}</DialogDescription>
          </DialogHeader>
          {editing && (
            <VendorForm
              vendor={editing}
              onSubmit={(request) => update(request as UpdateVendorRequest)}
              onCancel={() => setEditing(null)}
            />
          )}
        </DialogContent>
      </Dialog>
      <DeletionImpactDialog
        open={pendingDelete !== null}
        impact={deleteImpact}
        loading={loadingImpact}
        deleting={deleting}
        error={deleteError}
        onOpenChange={(open) => {
          if (!open && !deleting) setPendingDelete(null);
        }}
        onConfirm={deleteVendor}
        onCompleted={deleteCompleted}
      />
    </AdminLayout>
  );
}
