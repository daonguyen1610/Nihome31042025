import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope, FieldControl } from "@/components/ui/field-scope";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Download, Loader2, Pencil, Plus, RefreshCcw, Search, Trash2, Upload } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import { useListExport } from "@/hooks/useListExport";
import { useI18n } from "@/lib/i18n";
import { useBusinessFileCheck } from "@/hooks/useBusinessFileCheck";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { ListPanel, PageHeader } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { PageEmpty, PageError, PageLoading, PageNoMatches } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Badge } from "@/components/ui/badge";
import { Textarea } from "@/components/ui/textarea";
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
import {
  adminApi,
  CAPABILITY_DOCUMENT_EXPIRY_STATES,
  type CapabilityDocumentDetailResponse,
  type CapabilityDocumentExpiryState,
  type CapabilityDocumentListParams,
  type CapabilityDocumentResponse,
  type DeletionImpactResponse,
  type MasterDataOption,
  type UpsertCapabilityDocumentRequest,
} from "@/services/adminApi";
import { formatDate as formatDateInZone } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

const ALL_VALUE = "__all__";

const EXPIRY_BADGE_STYLES: Record<CapabilityDocumentExpiryState, string> = {
  none: "border-border bg-muted/30 text-muted-foreground",
  ok: "border-success/30 bg-success-soft text-success-strong",
  warning: "border-warning/40 bg-warning-soft text-warning-strong",
  critical: "border-warning/40 bg-warning-soft text-warning-strong",
  expired: "border-danger/40 bg-danger-soft text-danger-strong",
};

const formatBytes = (n: number) => {
  if (!Number.isFinite(n) || n <= 0) return "—";
  const units = ["B", "KB", "MB", "GB"];
  let size = n;
  let unit = 0;
  while (size >= 1024 && unit < units.length - 1) {
    size /= 1024;
    unit++;
  }
  return `${groupNumber(size.toFixed(size < 10 && unit > 0 ? 1 : 0))} ${units[unit]}`;
};

const formatDate = (iso?: string | null, lang: string = "vi") => {
  if (!iso) return "—";
  try {
    return formatDateInZone(iso, lang);
  } catch {
    return iso;
  }
};

const CapabilityDocuments = () => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const fileCheck = useBusinessFileCheck("capability");
  const [searchParams, setSearchParams] = useSearchParams();
  const { toast } = useToast();
  const { has } = usePermissions();
  const { exporting, exportList } = useListExport();
  const canManage = has(ADMIN_PERMS.capabilityDocsManage);

  // -------- state --------
  const [rows, setRows] = useState<CapabilityDocumentResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [tagFilter, setTagFilter] = useState<string>("");
  const [expiryFilter, setExpiryFilter] = useState<CapabilityDocumentExpiryState | "">("");
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");

  const [tags, setTags] = useState<MasterDataOption[]>([]);
  const [busy, setBusy] = useState(false);
  const [filtersOpen, setFiltersOpen] = useState(false);

  useEffect(() => {
    const h = window.setTimeout(() => {
      setSearch(searchInput);
      setPage(1);
    }, 350);
    return () => window.clearTimeout(h);
  }, [searchInput]);

  const fetchList = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const params: CapabilityDocumentListParams = { page, pageSize };
      if (tagFilter) params.tagCode = tagFilter;
      if (expiryFilter) params.expiryState = expiryFilter;
      if (search.trim()) params.search = search.trim();
      const { data } = await adminApi.listCapabilityDocuments(params);
      setRows(data.items);
      setTotal(data.total);
    } catch (err) {
      setError(uiError(err));
    } finally {
      setLoading(false);
    }
  }, [page, tagFilter, expiryFilter, search, uiError]);

  useEffect(() => {
    void fetchList();
  }, [fetchList]);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const { data } = await adminApi.getMasterDataOptions("capability_document_tag", lang);
        if (!cancelled) setTags(data);
      } catch {
        /* non-fatal — filters will just be empty */
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [lang]);

  // -------- create dialog flow --------
  const [createOpen, setCreateOpen] = useState(false);
  const [createForm, setCreateForm] = useState({
    name: "",
    tagCode: "",
    issuedDate: "",
    expiryDate: "",
    description: "",
  });
  const [createFile, setCreateFile] = useState<File | null>(null);
  const [createError, setCreateError] = useState<string | null>(null);
  const [savingCreate, setSavingCreate] = useState(false);
  const createFileInputRef = useRef<HTMLInputElement | null>(null);

  const openCreateDialog = () => {
    setCreateForm({ name: "", tagCode: "", issuedDate: "", expiryDate: "", description: "" });
    setCreateFile(null);
    setCreateError(null);
    setCreateOpen(true);
  };

  const handleCreateFileChange = (file: File | null) => {
    setCreateFile(file);
    // Auto-fill name from file name if empty
    if (file && !createForm.name.trim()) {
      setCreateForm((prev) => ({ ...prev, name: file.name.replace(/\.[^.]+$/, "") }));
    }
  };

  const submitCreate = async () => {
    if (!createForm.name.trim() || !createForm.tagCode) {
      setCreateError(t("capDocs.validation.missingFields"));
      return;
    }
    if (!createFile) {
      setCreateError(t("capDocs.validation.missingFile"));
      return;
    }
    const createFileProblem = fileCheck.problemFor(createFile);
    if (createFileProblem) {
      setCreateError(createFileProblem);
      return;
    }
    setSavingCreate(true);
    setCreateError(null);
    try {
      const uploaded = await adminApi.uploadCapabilityDocument(createFile);
      await adminApi.createCapabilityDocument({
        name: createForm.name.trim(),
        tagCode: createForm.tagCode,
        issuedDate: createForm.issuedDate || null,
        expiryDate: createForm.expiryDate || null,
        description: createForm.description || null,
        filePath: uploaded.data.filePath,
        originalFileName: uploaded.data.originalFileName,
        fileSize: uploaded.data.fileSize,
        contentType: uploaded.data.contentType,
      });
      toast({ title: t("capDocs.uploaded").replace("{count}", "1") });
      setCreateOpen(false);
      await fetchList();
    } catch (err) {
      setCreateError(uiError(err));
    } finally {
      setSavingCreate(false);
    }
  };

  // Legacy drag-drop upload (for quick multi-file upload)
  const [uploadTag, setUploadTag] = useState<string>("");
  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const [dragging, setDragging] = useState(false);

  const doUpload = useCallback(
    async (files: FileList | File[]) => {
      if (!canManage) return;
      if (!uploadTag) {
        toast({
          title: t("common.error"),
          description: t("capDocs.form.selectTagFirst"),
          variant: "destructive",
        });
        return;
      }
      const list = Array.from(files);
      if (list.length === 0) return;
      setBusy(true);
      let successCount = 0;
      for (const file of list) {
        const problem = fileCheck.problemFor(file);
        if (problem) {
          toast({
            title: t("designFiles.refusedTitle"),
            description: problem,
            variant: "destructive",
          });
          continue;
        }
        try {
          const uploaded = await adminApi.uploadCapabilityDocument(file);
          await adminApi.createCapabilityDocument({
            name: file.name.replace(/\.[^.]+$/, ""),
            tagCode: uploadTag,
            filePath: uploaded.data.filePath,
            originalFileName: uploaded.data.originalFileName,
            fileSize: uploaded.data.fileSize,
            contentType: uploaded.data.contentType,
          });
          successCount++;
        } catch (err) {
          toast({
            title: t("common.error"),
            description: t("capDocs.form.uploadFailed").replace("{message}", uiError(err)),
            variant: "destructive",
          });
        }
      }
      setBusy(false);
      if (successCount > 0) {
        toast({
          title: t("capDocs.uploaded").replace("{count}", groupNumber(successCount)),
        });
        await fetchList();
      }
    },
    [canManage, uploadTag, toast, t, uiError, fetchList, fileCheck],
  );

  const onDrop = (e: React.DragEvent<HTMLDivElement>) => {
    e.preventDefault();
    setDragging(false);
    if (e.dataTransfer.files?.length) void doUpload(e.dataTransfer.files);
  };

  // -------- edit dialog --------
  const [editing, setEditing] = useState<CapabilityDocumentDetailResponse | null>(null);
  const [editForm, setEditForm] = useState<UpsertCapabilityDocumentRequest | null>(null);
  const [editError, setEditError] = useState<string | null>(null);
  const [savingEdit, setSavingEdit] = useState(false);

  const openEdit = useCallback(
    async (id: number) => {
      try {
        const { data } = await adminApi.getCapabilityDocument(id);
        setEditing(data);
        setEditForm({
          name: data.name,
          tagCode: data.tagCode,
          issuedDate: data.issuedDate ?? null,
          expiryDate: data.expiryDate ?? null,
          description: data.description ?? "",
        });
        setEditError(null);
      } catch (err) {
        toast({
          title: t("common.error"),
          description: uiError(err),
          variant: "destructive",
        });
      }
    },
    [t, toast, uiError],
  );

  useEffect(() => {
    const rawId = searchParams.get("documentId");
    const documentId = rawId ? Number(rawId) : 0;
    if (!Number.isInteger(documentId) || documentId <= 0) return;
    void openEdit(documentId);
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        next.delete("documentId");
        return next;
      },
      { replace: true },
    );
  }, [openEdit, searchParams, setSearchParams]);

  const submitEdit = async () => {
    if (!editing || !editForm) return;
    if (!editForm.name.trim() || !editForm.tagCode) {
      setEditError(t("capDocs.validation.missingFields"));
      return;
    }
    setSavingEdit(true);
    try {
      await adminApi.updateCapabilityDocument(editing.id, {
        name: editForm.name.trim(),
        tagCode: editForm.tagCode,
        issuedDate: editForm.issuedDate || null,
        expiryDate: editForm.expiryDate || null,
        description: editForm.description || null,
      });
      toast({ title: t("capDocs.saved") });
      setEditing(null);
      setEditForm(null);
      await fetchList();
    } catch (err) {
      setEditError(uiError(err));
    } finally {
      setSavingEdit(false);
    }
  };

  const replaceFileForEditing = async (file: File) => {
    if (!editing) return;
    const problem = fileCheck.problemFor(file);
    if (problem) {
      setEditError(problem);
      return;
    }
    setSavingEdit(true);
    try {
      const uploaded = await adminApi.uploadCapabilityDocument(file);
      const { data } = await adminApi.replaceCapabilityDocumentFile(editing.id, {
        filePath: uploaded.data.filePath,
        originalFileName: uploaded.data.originalFileName,
        fileSize: uploaded.data.fileSize,
        contentType: uploaded.data.contentType,
      });
      toast({ title: t("capDocs.replaced") });
      // Refresh detail so version list shows the new snapshot.
      const detail = await adminApi.getCapabilityDocument(data.id);
      setEditing(detail.data);
      await fetchList();
    } catch (err) {
      setEditError(uiError(err));
    } finally {
      setSavingEdit(false);
    }
  };

  // -------- delete --------
  const [deleting, setDeleting] = useState<CapabilityDocumentResponse | null>(null);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteImpactLoading, setDeleteImpactLoading] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);
  const openDelete = async (row: CapabilityDocumentResponse) => {
    setDeleting(row);
    setDeleteImpact(null);
    setDeleteError(null);
    setDeleteImpactLoading(true);
    try {
      const response = await adminApi.getCapabilityDocumentDeletionImpact(row.id);
      setDeleteImpact(response.data);
    } catch (err) {
      setDeleteError(uiError(err));
    } finally {
      setDeleteImpactLoading(false);
    }
  };
  const confirmDelete = async (confirmation: string) => {
    if (!deleting || !deleteImpact) return null;
    setBusy(true);
    setDeleteError(null);
    try {
      const response = await adminApi.deleteCapabilityDocument(deleting.id, {
        planToken: deleteImpact.planToken,
        confirmation,
      });
      return response.status === 204 ? null : response.data;
    } catch (err) {
      setDeleteError(uiError(err));
      throw err;
    } finally {
      setBusy(false);
    }
  };
  const completeDelete = async () => {
    setDeleting(null);
    setDeleteImpact(null);
    toast({ title: t("capDocs.deleted") });
    await fetchList();
  };

  // -------- quick-view preview --------
  // The list row already contains every field we want to show, so no extra
  // fetch is needed. Full editing still happens through openEdit(), which the
  // preview footer can invoke as a shortcut.
  const [previewRow, setPreviewRow] = useState<CapabilityDocumentResponse | null>(null);

  // -------- helpers --------
  const filterCount = [tagFilter, expiryFilter].filter(Boolean).length;
  const hasFilter = Boolean(searchInput.trim() || filterCount);
  const clearFilters = () => {
    setSearchInput("");
    setSearch("");
    setTagFilter("");
    setExpiryFilter("");
    setPage(1);
  };

  const expiryLabel = (state: CapabilityDocumentExpiryState) => t(`capDocs.expiry.${state}`);
  const tagsById = useMemo(() => new Map(tags.map((tag) => [tag.code, tag])), [tags]);
  const localTagLabel = (code: string, fallback?: string | null) =>
    tagsById.get(code)?.name ?? fallback ?? code;

  const exportCapabilityDocuments = () =>
    exportList<CapabilityDocumentResponse>({
      filename: "capability-documents",
      loadPage: (page) =>
        adminApi.listCapabilityDocuments({
          page,
          pageSize: 100,
          ...(tagFilter ? { tagCode: tagFilter } : {}),
          ...(expiryFilter ? { expiryState: expiryFilter } : {}),
          ...(search.trim() ? { search: search.trim() } : {}),
        }),
      columns: [
        { header: t("capDocs.field.name"), value: "name" },
        {
          header: t("capDocs.field.tag"),
          value: (row) => localTagLabel(row.tagCode, row.tagLabel),
        },
        { header: t("capDocs.field.issuedDate"), value: (row) => formatDate(row.issuedDate, lang) },
        { header: t("capDocs.field.expiryDate"), value: (row) => formatDate(row.expiryDate, lang) },
        { header: t("capDocs.field.expiryState"), value: (row) => expiryLabel(row.expiryState) },
        { header: t("capDocs.field.file"), value: "originalFileName" },
        { header: t("capDocs.field.version"), value: "currentVersion" },
        { header: t("capDocs.field.uploadedBy"), value: (row) => row.uploadedByName ?? "" },
        { header: t("capDocs.field.updatedAt"), value: (row) => formatDate(row.updatedAt, lang) },
      ],
    });

  const renderRowActions = (r: CapabilityDocumentResponse) => (
    <>
      <AdminFilePreview
        url={r.filePath}
        fileName={r.originalFileName}
        contentType={r.contentType}
        variant="ghost"
        fetchFile={async () => (await adminApi.getCapabilityDocumentContent(r.filePath)).data}
      />
      {canManage && (
        <>
          <Button
            size="icon"
            variant="ghost"
            onClick={() => void openEdit(r.id)}
            title={t("capDocs.action.edit")}
            aria-label={t("capDocs.action.edit")}
          >
            <Pencil className="h-4 w-4" />
          </Button>
          <Button
            size="icon"
            variant="ghost"
            className="text-destructive hover:bg-destructive/10 hover:text-destructive"
            onClick={() => void openDelete(r)}
            title={t("capDocs.action.delete")}
            aria-label={t("capDocs.action.delete")}
          >
            <Trash2 className="h-4 w-4" />
          </Button>
        </>
      )}
    </>
  );

  // -------- render --------
  return (
    <AdminLayout>
      <div className="space-y-4 md:space-y-6">
        <PageHeader
          title={t("capDocs.title")}
          count={total}
          description={t("capDocs.subtitle")}
          actions={
            <>
              <Button
                aria-label={t("common.refresh")}
                variant="outline"
                onClick={() => void fetchList()}
                disabled={loading}
              >
                <RefreshCcw className={cn("h-4 w-4", loading && "animate-spin")} />
              </Button>
              <AdminExportButton
                onClick={() => void exportCapabilityDocuments()}
                disabled={total === 0 || loading || exporting}
                label={exporting ? t("common.exporting") : undefined}
              />
              {canManage && (
                <Button onClick={openCreateDialog} disabled={busy}>
                  <Plus className="mr-2 h-4 w-4" />
                  {t("capDocs.new")}
                </Button>
              )}
              <input
                ref={fileInputRef}
                type="file"
                multiple
                accept={fileCheck.accept}
                className="hidden"
                onChange={(e) => {
                  if (e.target.files) void doUpload(e.target.files);
                  if (fileInputRef.current) fileInputRef.current.value = "";
                }}
              />
            </>
          }
        />

        {/* Upload area */}
        {canManage && (
          <div
            className={cn(
              "erp-surface bg-blueprint-grid rounded-xl border border-dashed bg-card p-4 transition-colors",
              dragging ? "border-blue-500 bg-blue-50/40" : "border-border hover:border-blue-400/70",
            )}
            onDragOver={(e) => {
              e.preventDefault();
              setDragging(true);
            }}
            onDragLeave={() => setDragging(false)}
            onDrop={onDrop}
          >
            <div className="flex flex-col gap-3 md:flex-row md:items-center md:justify-between">
              <div className="flex items-start gap-2 text-sm text-muted-foreground md:items-center">
                <Upload className="mt-0.5 h-5 w-5 shrink-0 md:mt-0" />
                <span className="text-left">
                  {t("capDocs.form.dropHintRule", { rule: fileCheck.rule })}
                </span>
              </div>
              <FieldScope className="flex flex-col gap-2 sm:flex-row sm:items-center md:shrink-0">
                <Label className="text-xs text-muted-foreground">{t("capDocs.field.tag")}</Label>
                <Select value={uploadTag} onValueChange={setUploadTag}>
                  <SelectTrigger className="w-full min-w-[160px] md:w-[200px]">
                    <SelectValue placeholder={t("capDocs.field.tag")} />
                  </SelectTrigger>
                  <SelectContent>
                    {tags.map((tag) => (
                      <SelectItem key={tag.code} value={tag.code}>
                        {tag.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
                <Button
                  type="button"
                  variant="outline"
                  data-testid="capability-select-file"
                  onClick={() => fileInputRef.current?.click()}
                  disabled={busy || !uploadTag}
                  className="min-h-11"
                >
                  <Upload className="mr-2 h-4 w-4" />
                  {t("capDocs.create.selectFile")}
                </Button>
              </FieldScope>
            </div>
            {busy && (
              <p className="mt-2 flex items-center gap-2 text-xs text-muted-foreground">
                <Loader2 className="h-3 w-3 animate-spin" />
                {t("capDocs.form.uploading")}
              </p>
            )}
          </div>
        )}

        <ListPanel
          search={
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                aria-label={t("common.search")}
                className="pl-9"
                placeholder={t("capDocs.filter.search")}
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
              />
            </div>
          }
          filterCount={filterCount}
          filtersOpen={filtersOpen}
          onFiltersOpenChange={setFiltersOpen}
          onClear={hasFilter ? clearFilters : undefined}
          filters={
            <>
              <Select
                value={tagFilter || ALL_VALUE}
                onValueChange={(v) => {
                  setTagFilter(v === ALL_VALUE ? "" : v);
                  setPage(1);
                }}
              >
                <SelectTrigger aria-label={t("capDocs.field.tag")}>
                  <SelectValue placeholder={t("capDocs.filter.allTags")} />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value={ALL_VALUE}>{t("capDocs.filter.allTags")}</SelectItem>
                  {tags.map((tag) => (
                    <SelectItem key={tag.code} value={tag.code}>
                      {tag.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
              <Select
                value={expiryFilter || ALL_VALUE}
                onValueChange={(v) => {
                  setExpiryFilter(v === ALL_VALUE ? "" : (v as CapabilityDocumentExpiryState));
                  setPage(1);
                }}
              >
                <SelectTrigger aria-label={t("a11yUi.expiryState")}>
                  <SelectValue placeholder={t("capDocs.filter.allExpiry")} />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value={ALL_VALUE}>{t("capDocs.filter.allExpiry")}</SelectItem>
                  {CAPABILITY_DOCUMENT_EXPIRY_STATES.map((state) => (
                    <SelectItem key={state} value={state}>
                      {expiryLabel(state)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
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
            <PageError message={error} onRetry={() => void fetchList()} />
          ) : rows.length === 0 ? (
            hasFilter ? (
              <PageNoMatches onClear={clearFilters} />
            ) : (
              <PageEmpty message={t("capDocs.empty")} />
            )
          ) : (
            <>
              {/* Mobile / tablet card view (<lg) */}
              <div className="grid gap-3 p-3 xl:hidden">
                {rows.map((r) => (
                  <article
                    key={r.id}
                    className="erp-surface erp-surface-interactive rounded-xl border bg-card p-4"
                  >
                    <header className="flex items-start gap-2">
                      <div className="min-w-0 flex-1">
                        <button
                          type="button"
                          className="min-h-11 break-words text-left text-sm font-semibold leading-tight text-foreground hover:text-blue-700 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                          onClick={() => setPreviewRow(r)}
                        >
                          {r.name}
                        </button>
                        <p className="mt-0.5 break-all font-mono text-[11px] text-muted-foreground">
                          {r.originalFileName}
                        </p>
                      </div>
                      <Badge
                        variant="outline"
                        className="shrink-0 whitespace-nowrap border-sky-200/90 bg-sky-50/90 font-mono text-xs font-semibold text-sky-800"
                      >
                        V{r.currentVersion}
                      </Badge>
                    </header>

                    <div className="mt-2.5 flex flex-wrap items-center gap-1.5">
                      <Badge
                        variant="outline"
                        className="border-indigo-200/80 bg-indigo-50/70 text-indigo-800"
                      >
                        {localTagLabel(r.tagCode, r.tagLabel)}
                      </Badge>
                      {r.expiryState !== "none" && r.expiryState !== "ok" && (
                        <Badge variant="outline" className={EXPIRY_BADGE_STYLES[r.expiryState]}>
                          {expiryLabel(r.expiryState)}
                        </Badge>
                      )}
                    </div>

                    <dl className="mt-3 grid grid-cols-2 gap-x-3 gap-y-2 rounded-lg border border-border/60 bg-workspace/40 px-3 py-2 text-xs">
                      <div>
                        <dt className="text-muted-foreground">{t("capDocs.field.issuedDate")}</dt>
                        <dd className="font-mono font-medium tabular-nums">
                          {formatDate(r.issuedDate, lang)}
                        </dd>
                      </div>
                      <div>
                        <dt className="text-muted-foreground">{t("capDocs.field.expiryDate")}</dt>
                        <dd className="font-mono font-medium tabular-nums">
                          {formatDate(r.expiryDate, lang)}
                        </dd>
                      </div>
                      <div>
                        <dt className="text-muted-foreground">{t("capDocs.field.fileSize")}</dt>
                        <dd className="font-mono font-medium tabular-nums">
                          {formatBytes(r.fileSize)}
                        </dd>
                      </div>
                      <div>
                        <dt className="text-muted-foreground">{t("capDocs.field.updatedAt")}</dt>
                        <dd className="font-mono font-medium tabular-nums">
                          {formatDate(r.updatedAt, lang)}
                        </dd>
                      </div>
                    </dl>

                    <footer
                      className="mt-2.5 flex items-center justify-end gap-1 border-t border-border/60 pt-2"
                      onClick={(e) => e.stopPropagation()}
                    >
                      {renderRowActions(r)}
                    </footer>
                  </article>
                ))}
              </div>

              {/* Desktop table view (lg+) */}
              <div className="hidden overflow-x-auto xl:block">
                <table className="w-full min-w-[960px] text-sm">
                  <thead className="bg-slate-50/90 text-left text-[11px] font-semibold uppercase tracking-[0.04em] text-muted-foreground">
                    <tr>
                      <th className="min-w-[240px] px-3.5 py-3">{t("capDocs.field.name")}</th>
                      <th className="min-w-[140px] px-3.5 py-3">{t("capDocs.field.tag")}</th>
                      <th className="whitespace-nowrap px-3.5 py-3">
                        {t("capDocs.field.issuedDate")}
                      </th>
                      <th className="whitespace-nowrap px-3.5 py-3">
                        {t("capDocs.field.expiryDate")}
                      </th>
                      <th className="whitespace-nowrap px-3.5 py-3">
                        {t("capDocs.field.version")}
                      </th>
                      <th className="whitespace-nowrap px-3.5 py-3">
                        {t("capDocs.field.fileSize")}
                      </th>
                      <th className="whitespace-nowrap px-3.5 py-3">
                        {t("capDocs.field.updatedAt")}
                      </th>
                      <th className="w-32 px-3.5 py-3 text-right">{t("common.actions")}</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border/70">
                    {rows.map((r) => (
                      <tr
                        key={r.id}
                        className="group align-top transition-colors hover:bg-sky-50/50"
                      >
                        <td className="min-w-[240px] px-3.5 py-3">
                          <button
                            type="button"
                            className="text-left font-semibold text-foreground hover:text-blue-700 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                            onClick={() => setPreviewRow(r)}
                          >
                            {r.name}
                          </button>
                          <div className="mt-0.5 break-all font-mono text-[11px] text-muted-foreground">
                            {r.originalFileName}
                          </div>
                        </td>
                        <td className="px-3.5 py-3">
                          <Badge
                            variant="outline"
                            className="whitespace-nowrap border-indigo-200/80 bg-indigo-50/70 text-indigo-800"
                          >
                            {localTagLabel(r.tagCode, r.tagLabel)}
                          </Badge>
                        </td>
                        <td className="whitespace-nowrap px-3.5 py-3 font-mono text-xs tabular-nums">
                          {formatDate(r.issuedDate, lang)}
                        </td>
                        <td className="whitespace-nowrap px-3.5 py-3">
                          <div className="font-mono text-xs tabular-nums">
                            {formatDate(r.expiryDate, lang)}
                          </div>
                          {r.expiryState !== "none" && r.expiryState !== "ok" && (
                            <Badge
                              className={cn("mt-1", EXPIRY_BADGE_STYLES[r.expiryState])}
                              variant="outline"
                            >
                              {expiryLabel(r.expiryState)}
                            </Badge>
                          )}
                        </td>
                        <td className="whitespace-nowrap px-3.5 py-3">
                          <span className="inline-flex rounded-md border border-sky-200/90 bg-sky-50/90 px-2 py-0.5 font-mono text-xs font-semibold text-sky-800">
                            V{r.currentVersion}
                          </span>
                        </td>
                        <td className="whitespace-nowrap px-3.5 py-3 font-mono text-xs tabular-nums text-muted-foreground">
                          {formatBytes(r.fileSize)}
                        </td>
                        <td className="whitespace-nowrap px-3.5 py-3 font-mono text-xs tabular-nums text-muted-foreground">
                          {formatDate(r.updatedAt, lang)}
                        </td>
                        <td className="px-3.5 py-3" onClick={(e) => e.stopPropagation()}>
                          <div className="row-actions-reveal flex justify-end gap-1">
                            {renderRowActions(r)}
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </ListPanel>
      </div>

      {/* Edit dialog */}
      <Dialog open={!!editing} onOpenChange={(v) => !v && (setEditing(null), setEditForm(null))}>
        <DialogContent className="max-h-[90vh] w-[95vw] max-w-2xl overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle className="break-words text-base md:text-lg">{editing?.name}</DialogTitle>
            <DialogDescription className="break-all text-xs md:text-sm">
              V{editing?.currentVersion} · {editing?.originalFileName}
            </DialogDescription>
          </DialogHeader>
          {editForm && (
            <div className="space-y-3">
              <div className="grid gap-3 md:grid-cols-2">
                <FieldScope className="space-y-1">
                  <Label>{t("capDocs.field.name")}</Label>
                  <Input
                    value={editForm.name}
                    onChange={(e) => setEditForm({ ...editForm, name: e.target.value })}
                  />
                </FieldScope>
                <FieldScope className="space-y-1">
                  <Label>{t("capDocs.field.tag")}</Label>
                  <Select
                    value={editForm.tagCode}
                    onValueChange={(v) => setEditForm({ ...editForm, tagCode: v })}
                  >
                    <SelectTrigger>
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {tags.map((tag) => (
                        <SelectItem key={tag.code} value={tag.code}>
                          {tag.name}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </FieldScope>
                <FieldScope className="space-y-1">
                  <Label>{t("capDocs.field.issuedDate")}</Label>
                  <Input
                    type="date"
                    value={editForm.issuedDate ? editForm.issuedDate.slice(0, 10) : ""}
                    onChange={(e) =>
                      setEditForm({ ...editForm, issuedDate: e.target.value || null })
                    }
                  />
                </FieldScope>
                <FieldScope className="space-y-1">
                  <Label>{t("capDocs.field.expiryDate")}</Label>
                  <Input
                    type="date"
                    value={editForm.expiryDate ? editForm.expiryDate.slice(0, 10) : ""}
                    onChange={(e) =>
                      setEditForm({ ...editForm, expiryDate: e.target.value || null })
                    }
                  />
                </FieldScope>
              </div>
              <FieldScope className="space-y-1">
                <Label>{t("capDocs.field.description")}</Label>
                <Textarea
                  value={editForm.description ?? ""}
                  onChange={(e) => setEditForm({ ...editForm, description: e.target.value })}
                  rows={2}
                />
              </FieldScope>

              {/* Replace file */}
              {canManage && (
                <FieldScope className="rounded-md border bg-muted/30 p-3">
                  <Label className="text-xs text-muted-foreground">
                    {t("capDocs.action.replace")}
                  </Label>
                  <Input
                    type="file"
                    accept={fileCheck.accept}
                    className="mt-1"
                    onChange={(e) => {
                      const file = e.target.files?.[0];
                      if (file) void replaceFileForEditing(file);
                      e.target.value = "";
                    }}
                  />
                </FieldScope>
              )}

              {/* Version history */}
              <div>
                <span className="text-xs text-muted-foreground">{t("capDocs.versions.title")}</span>
                {editing && editing.versions.length === 0 ? (
                  <p className="mt-1 text-xs text-muted-foreground">
                    {t("capDocs.versions.empty")}
                  </p>
                ) : (
                  <ul className="mt-1 divide-y rounded-md border">
                    {editing?.versions.map((v) => (
                      <li
                        key={v.id}
                        className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 text-sm"
                      >
                        <div className="min-w-0 flex-1">
                          <div className="break-words font-medium">
                            V{v.versionNumber} · {v.originalFileName}
                          </div>
                          <div className="text-xs text-muted-foreground">
                            {formatDate(v.createdAt, lang)} · {formatBytes(v.fileSize)}
                          </div>
                        </div>
                        <AdminFilePreview
                          url={v.filePath}
                          fileName={v.originalFileName}
                          contentType={v.contentType}
                          variant="ghost"
                          fetchFile={async () =>
                            (await adminApi.getCapabilityDocumentContent(v.filePath)).data
                          }
                        />
                      </li>
                    ))}
                  </ul>
                )}
              </div>

              {editError && <p className="text-sm text-destructive">{editError}</p>}
            </div>
          )}
          <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <Button
              variant="ghost"
              onClick={() => (setEditing(null), setEditForm(null))}
              disabled={savingEdit}
              className="w-full sm:w-auto"
            >
              {t("common.cancel") ?? "Cancel"}
            </Button>
            <Button
              onClick={() => void submitEdit()}
              disabled={savingEdit || !canManage}
              className="w-full sm:w-auto"
            >
              {savingEdit && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
              {t("common.save") ?? "Save"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <DeletionImpactDialog
        open={deleting != null}
        impact={deleteImpact}
        loading={deleteImpactLoading}
        deleting={busy}
        error={deleteError}
        onOpenChange={(open) => {
          if (!open && !busy) {
            setDeleting(null);
            setDeleteImpact(null);
            setDeleteError(null);
          }
        }}
        onConfirm={confirmDelete}
        onCompleted={completeDelete}
      />

      {/* Quick-view preview dialog — read-only summary of the row.
          The list already contains every field the preview shows, so
          no extra API call is needed. Full editing still happens in
          the Edit dialog above. */}
      <Dialog open={previewRow !== null} onOpenChange={(o) => !o && setPreviewRow(null)}>
        <DialogContent className="max-h-[90vh] w-[95vw] max-w-2xl overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle className="break-words text-base md:text-lg">
              {previewRow?.name}
            </DialogTitle>
            <DialogDescription className="break-all text-xs md:text-sm">
              V{previewRow?.currentVersion} · {previewRow?.originalFileName}
            </DialogDescription>
          </DialogHeader>

          {previewRow && (
            <div className="space-y-4 text-sm">
              <div className="flex flex-wrap items-center gap-2">
                <Badge variant="outline">
                  {localTagLabel(previewRow.tagCode, previewRow.tagLabel)}
                </Badge>
                {previewRow.expiryState !== "none" && previewRow.expiryState !== "ok" && (
                  <Badge variant="outline" className={EXPIRY_BADGE_STYLES[previewRow.expiryState]}>
                    {expiryLabel(previewRow.expiryState)}
                  </Badge>
                )}
              </div>

              <dl className="grid grid-cols-1 gap-x-4 gap-y-2 sm:grid-cols-2">
                <div>
                  <dt className="text-xs text-muted-foreground">{t("capDocs.field.issuedDate")}</dt>
                  <dd className="font-medium">{formatDate(previewRow.issuedDate, lang)}</dd>
                </div>
                <div>
                  <dt className="text-xs text-muted-foreground">{t("capDocs.field.expiryDate")}</dt>
                  <dd className="font-medium">{formatDate(previewRow.expiryDate, lang)}</dd>
                </div>
                <div>
                  <dt className="text-xs text-muted-foreground">{t("capDocs.field.fileSize")}</dt>
                  <dd className="font-medium">{formatBytes(previewRow.fileSize)}</dd>
                </div>
                <div>
                  <dt className="text-xs text-muted-foreground">{t("capDocs.field.version")}</dt>
                  <dd className="font-medium">
                    V{previewRow.currentVersion}
                    {previewRow.previousVersionCount > 0 && (
                      <span className="ml-1 text-xs text-muted-foreground">
                        (+{groupNumber(previewRow.previousVersionCount)})
                      </span>
                    )}
                  </dd>
                </div>
                {previewRow.uploadedByName && (
                  <div>
                    <dt className="text-xs text-muted-foreground">
                      {t("capDocs.field.uploadedBy")}
                    </dt>
                    <dd className="font-medium">{previewRow.uploadedByName}</dd>
                  </div>
                )}
                <div>
                  <dt className="text-xs text-muted-foreground">{t("capDocs.field.updatedAt")}</dt>
                  <dd className="font-medium">{formatDate(previewRow.updatedAt, lang)}</dd>
                </div>
              </dl>

              {previewRow.description && (
                <div>
                  <div className="text-xs text-muted-foreground">
                    {t("capDocs.field.description")}
                  </div>
                  <p className="whitespace-pre-wrap break-words">{previewRow.description}</p>
                </div>
              )}
            </div>
          )}

          <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <Button
              variant="outline"
              onClick={() => setPreviewRow(null)}
              className="w-full sm:w-auto"
            >
              {t("common.close")}
            </Button>
            {previewRow && (
              <AdminFilePreview
                url={previewRow.filePath}
                fileName={previewRow.originalFileName}
                contentType={previewRow.contentType}
                fetchFile={async () =>
                  (await adminApi.getCapabilityDocumentContent(previewRow.filePath)).data
                }
                showLabel
                className="w-full sm:w-auto"
              />
            )}
            {previewRow && canManage && (
              <Button
                onClick={() => {
                  const id = previewRow.id;
                  setPreviewRow(null);
                  void openEdit(id);
                }}
                className="w-full sm:w-auto"
              >
                <Pencil className="mr-1.5 h-3.5 w-3.5" />
                {t("capDocs.action.edit")}
              </Button>
            )}
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* Create dialog — user fills form before uploading */}
      <Dialog open={createOpen} onOpenChange={(v) => !v && setCreateOpen(false)}>
        <DialogContent className="max-h-[90vh] w-[95vw] max-w-2xl overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle>{t("capDocs.create.title")}</DialogTitle>
            <DialogDescription>{t("capDocs.create.description")}</DialogDescription>
          </DialogHeader>
          <div className="space-y-3">
            <div className="grid gap-3 md:grid-cols-2">
              <FieldScope className="space-y-1">
                <Label>{t("capDocs.field.name")} *</Label>
                <Input
                  value={createForm.name}
                  onChange={(e) => setCreateForm({ ...createForm, name: e.target.value })}
                  placeholder={t("capDocs.placeholder.name")}
                />
              </FieldScope>
              <FieldScope className="space-y-1">
                <Label>{t("capDocs.field.tag")} *</Label>
                <Select
                  value={createForm.tagCode}
                  onValueChange={(v) => setCreateForm({ ...createForm, tagCode: v })}
                >
                  <SelectTrigger>
                    <SelectValue placeholder={t("capDocs.placeholder.tag")} />
                  </SelectTrigger>
                  <SelectContent>
                    {tags.map((tag) => (
                      <SelectItem key={tag.code} value={tag.code}>
                        {tag.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
            </div>
            <div className="grid gap-3 md:grid-cols-2">
              <FieldScope className="space-y-1">
                <Label>{t("capDocs.field.issuedDate")}</Label>
                <Input
                  type="date"
                  value={createForm.issuedDate}
                  onChange={(e) => setCreateForm({ ...createForm, issuedDate: e.target.value })}
                />
              </FieldScope>
              <FieldScope className="space-y-1">
                <Label>{t("capDocs.field.expiryDate")}</Label>
                <Input
                  type="date"
                  value={createForm.expiryDate}
                  onChange={(e) => setCreateForm({ ...createForm, expiryDate: e.target.value })}
                />
              </FieldScope>
            </div>
            <FieldScope className="space-y-1">
              <Label>{t("capDocs.field.description")}</Label>
              <Textarea
                value={createForm.description}
                onChange={(e) => setCreateForm({ ...createForm, description: e.target.value })}
                rows={3}
                placeholder={t("capDocs.placeholder.description")}
              />
            </FieldScope>
            <FieldScope className="space-y-1">
              <Label>{t("capDocs.field.file")} *</Label>
              <div className="flex flex-col gap-2 sm:flex-row sm:items-center">
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => createFileInputRef.current?.click()}
                  className="shrink-0"
                >
                  <Upload className="mr-2 h-4 w-4" />
                  {t("capDocs.create.selectFile")}
                </Button>
                <FieldControl>
                  <input
                    ref={createFileInputRef}
                    type="file"
                    accept={fileCheck.accept}
                    className="hidden"
                    onChange={(e) => {
                      handleCreateFileChange(e.target.files?.[0] ?? null);
                      if (createFileInputRef.current) createFileInputRef.current.value = "";
                    }}
                  />
                </FieldControl>
                {createFile && (
                  <span className="min-w-0 truncate text-sm text-muted-foreground">
                    {createFile.name} ({formatBytes(createFile.size)})
                  </span>
                )}
              </div>
            </FieldScope>
            {createError && <p className="text-sm text-destructive">{createError}</p>}
          </div>
          <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <Button
              variant="ghost"
              onClick={() => setCreateOpen(false)}
              disabled={savingCreate}
              className="w-full sm:w-auto"
            >
              {t("common.cancel") ?? "Cancel"}
            </Button>
            <Button
              onClick={() => void submitCreate()}
              disabled={
                savingCreate || !createForm.name.trim() || !createForm.tagCode || !createFile
              }
              className="w-full sm:w-auto"
            >
              {savingCreate && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
              {t("capDocs.create.submit")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

export default CapabilityDocuments;
