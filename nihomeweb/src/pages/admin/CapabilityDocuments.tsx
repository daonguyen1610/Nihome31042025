import { useRequestGuard } from "@/hooks/useRequestGuard";
import { useUiError } from "@/hooks/useUiError";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { DatePair, RegisterTable } from "@/components/admin/RegisterTable";
import { getUiError } from "@/lib/apiError";
import { FieldScope, FieldControl } from "@/components/ui/field-scope";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Download, Loader2, Pencil, Plus, RefreshCcw, Search, Upload } from "lucide-react";
import {
  ArchivedBadge,
  RecordArchiveActions,
  RecordArchiveInfo,
  RecordArchiveViews,
} from "@/components/admin/RecordArchive";
import { capabilityDocumentArchiveApi } from "@/services/admin/recordArchiveApi";
import AdminLayout from "@/components/layout/AdminLayout";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import AdminExportButton from "@/components/admin/AdminExportButton";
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
  type MasterDataOption,
  type UpsertCapabilityDocumentRequest,
} from "@/services/adminApi";
import { formatDate as formatDateInZone } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

const ALL_VALUE = "__all__";

const EXPIRY_BADGE_STYLES: Record<CapabilityDocumentExpiryState, string> = {
  none: STATUS_TONE_CLASSES.muted,
  ok: STATUS_TONE_CLASSES.success,
  warning: STATUS_TONE_CLASSES.warning,
  critical: STATUS_TONE_CLASSES.warning,
  expired: STATUS_TONE_CLASSES.danger,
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
  const { accept, rule, problemFor } = useBusinessFileCheck("capability");
  const checkUpload = useCallback(
    async (file: File) => {
      const limit = await adminApi.getUploadLimit("capability").catch(() => null);
      return problemFor(file, limit?.data.maxFileSizeMb ?? null);
    },
    [problemFor],
  );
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
  const [archived, setArchived] = useState(false);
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

  const startListRequest = useRequestGuard();
  const fetchList = useCallback(async () => {
    const isCurrent = startListRequest();
    setLoading(true);
    setError(null);
    try {
      const params: CapabilityDocumentListParams = { archived, page, pageSize };
      if (tagFilter) params.tagCode = tagFilter;
      if (expiryFilter) params.expiryState = expiryFilter;
      if (search.trim()) params.search = search.trim();
      const { data } = await adminApi.listCapabilityDocuments(params);
      if (!isCurrent()) return;
      setRows(data.items);
      setTotal(data.total);
    } catch (err) {
      if (isCurrent()) setError(uiError(err));
    } finally {
      if (isCurrent()) setLoading(false);
    }
  }, [startListRequest, archived, page, tagFilter, expiryFilter, search, uiError]);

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
    setSavingCreate(true);
    setCreateError(null);
    try {
      const problem = await checkUpload(createFile);
      if (problem) {
        setCreateError(problem);
        return;
      }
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
        const problem = await checkUpload(file);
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
    [canManage, uploadTag, toast, t, uiError, fetchList, checkUpload],
  );

  const onDrop = (e: React.DragEvent<HTMLDivElement>) => {
    e.preventDefault();
    setDragging(false);
    if (e.dataTransfer.files?.length) void doUpload(e.dataTransfer.files);
  };

  // -------- edit dialog --------
  const [editing, setEditing] = useState<CapabilityDocumentDetailResponse | null>(null);
  const canEdit = canManage && !editing?.archivedAt;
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
    if (!editing || !editForm || !canEdit) return;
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
    if (!editing || !canEdit) return;
    setSavingEdit(true);
    setEditError(null);
    try {
      const problem = await checkUpload(file);
      if (problem) {
        setEditError(problem);
        return;
      }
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
          archived,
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
      {canManage && !r.archivedAt && (
        <Button
          size="icon"
          variant="ghost"
          onClick={() => void openEdit(r.id)}
          title={t("capDocs.action.edit")}
          aria-label={t("capDocs.action.edit")}
        >
          <Pencil className="h-4 w-4" />
        </Button>
      )}
      <RecordArchiveActions
        record={r}
        name={r.name}
        api={capabilityDocumentArchiveApi}
        canArchive={has(ADMIN_PERMS.capabilityDocsArchive)}
        canRestore={has(ADMIN_PERMS.capabilityDocsRestore)}
        canPurge={has(ADMIN_PERMS.capabilityDocsPurge)}
        showArchivedInfo={false}
        onChanged={() => void fetchList()}
      />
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
              {canManage && !archived && (
                <Button onClick={openCreateDialog} disabled={busy}>
                  <Plus className="mr-2 h-4 w-4" />
                  {t("capDocs.new")}
                </Button>
              )}
              <input
                ref={fileInputRef}
                type="file"
                multiple
                accept={accept}
                className="hidden"
                onChange={(e) => {
                  if (e.target.files) void doUpload(e.target.files);
                  if (fileInputRef.current) fileInputRef.current.value = "";
                }}
              />
            </>
          }
        />

        <RecordArchiveViews
          archived={archived}
          onChange={(next) => {
            setPage(1);
            setArchived(next);
          }}
        />

        {/* Upload area */}
        {canManage && !archived && (
          <div
            className={cn(
              "erp-surface bg-blueprint-grid rounded-xl border border-dashed bg-card p-4 transition-colors",
              dragging ? "border-info/50 bg-info-soft" : "border-border hover:border-info/50",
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
                <span className="text-left">{t("capDocs.form.dropHintRule", { rule })}</span>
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
              <PageEmpty message={t(archived ? "recordArchive.empty" : "capDocs.empty")} />
            )
          ) : (
            <RegisterTable
              label={t("capDocs.title")}
              rows={rows}
              emptyMessage={t(archived ? "recordArchive.empty" : "capDocs.empty")}
              columns={[
                {
                  header: t("capDocs.field.name"),
                  className: "w-2/5",
                  cell: (r) => (
                    <>
                      <button
                        type="button"
                        className="break-words text-left font-semibold text-foreground hover:text-info-strong hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring pointer-coarse:min-h-11"
                        onClick={() => setPreviewRow(r)}
                      >
                        {r.name}
                      </button>
                      <ArchivedBadge record={r} />
                      <RecordArchiveInfo record={r} />
                      <span className="mt-1 block break-all text-xs text-muted-foreground">
                        {localTagLabel(r.tagCode, r.tagLabel)}
                        {" · "}
                        <span className="font-mono">{r.originalFileName}</span>
                      </span>
                    </>
                  ),
                },
                {
                  header: `${t("capDocs.field.issuedDate")} / ${t("capDocs.field.expiryDate")}`,
                  cell: (r) => (
                    <>
                      <DatePair
                        rows={[
                          [t("capDocs.field.issuedDate"), formatDate(r.issuedDate, lang)],
                          [t("capDocs.field.expiryDate"), formatDate(r.expiryDate, lang)],
                        ]}
                      />
                      {r.expiryState !== "none" && r.expiryState !== "ok" && (
                        <Badge variant="outline" className={EXPIRY_BADGE_STYLES[r.expiryState]}>
                          {expiryLabel(r.expiryState)}
                        </Badge>
                      )}
                    </>
                  ),
                },
                {
                  header: `${t("capDocs.field.version")} / ${t("capDocs.field.updatedAt")}`,
                  cell: (r) => (
                    <span className="block font-mono text-xs tabular-nums">
                      <span className="block font-semibold">
                        V{r.currentVersion} · {formatBytes(r.fileSize)}
                      </span>
                      <span className="mt-1 block text-muted-foreground">
                        {formatDate(r.updatedAt, lang)}
                      </span>
                    </span>
                  ),
                },
                {
                  header: t("common.actions"),
                  className: "text-right",
                  cell: (r) => (
                    <div className="row-actions-reveal flex flex-wrap gap-1 md:justify-end">
                      {renderRowActions(r)}
                    </div>
                  ),
                },
              ]}
            />
          )}
        </ListPanel>
      </div>

      {/* Edit dialog */}
      <Dialog open={!!editing} onOpenChange={(v) => !v && (setEditing(null), setEditForm(null))}>
        <DialogContent className="max-h-[90vh] w-[95vw] max-w-2xl overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle className="break-words text-base md:text-lg">
              {editing?.name}
              {editing && <ArchivedBadge record={editing} />}
            </DialogTitle>
            <DialogDescription className="break-all text-xs md:text-sm">
              V{editing?.currentVersion} · {editing?.originalFileName}
            </DialogDescription>
          </DialogHeader>
          {editing && <RecordArchiveInfo record={editing} />}
          {editForm && (
            <div className="space-y-3">
              <div className="grid gap-3 md:grid-cols-2">
                <FieldScope className="space-y-1">
                  <Label>{t("capDocs.field.name")}</Label>
                  <Input
                    disabled={!canEdit}
                    value={editForm.name}
                    onChange={(e) => setEditForm({ ...editForm, name: e.target.value })}
                  />
                </FieldScope>
                <FieldScope className="space-y-1">
                  <Label>{t("capDocs.field.tag")}</Label>
                  <Select
                    disabled={!canEdit}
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
                    disabled={!canEdit}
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
                    disabled={!canEdit}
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
                  disabled={!canEdit}
                  value={editForm.description ?? ""}
                  onChange={(e) => setEditForm({ ...editForm, description: e.target.value })}
                  rows={2}
                />
              </FieldScope>

              {/* Replace file */}
              {canEdit && (
                <FieldScope className="rounded-md border bg-muted/30 p-3">
                  <Label className="text-xs text-muted-foreground">
                    {t("capDocs.action.replace")}
                  </Label>
                  <Input
                    type="file"
                    accept={accept}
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
              {t(canEdit ? "common.cancel" : "common.close")}
            </Button>
            {canEdit && (
              <Button
                onClick={() => void submitEdit()}
                disabled={savingEdit}
                className="w-full sm:w-auto"
              >
                {savingEdit && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
                {t("common.save")}
              </Button>
            )}
            {editing && (
              <RecordArchiveActions
                record={editing}
                name={editing.name}
                api={capabilityDocumentArchiveApi}
                canArchive={!savingEdit && has(ADMIN_PERMS.capabilityDocsArchive)}
                canRestore={!savingEdit && has(ADMIN_PERMS.capabilityDocsRestore)}
                canPurge={!savingEdit && has(ADMIN_PERMS.capabilityDocsPurge)}
                showArchivedInfo={false}
                onChanged={() => {
                  setEditing(null);
                  setEditForm(null);
                  void fetchList();
                }}
              />
            )}
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* Quick-view preview dialog — read-only summary of the row.
          The list already contains every field the preview shows, so
          no extra API call is needed. Full editing still happens in
          the Edit dialog above. */}
      <Dialog open={previewRow !== null} onOpenChange={(o) => !o && setPreviewRow(null)}>
        <DialogContent className="max-h-[90vh] w-[95vw] max-w-2xl overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle className="break-words text-base md:text-lg">
              {previewRow?.name}
              {previewRow && <ArchivedBadge record={previewRow} />}
            </DialogTitle>
            <DialogDescription className="break-all text-xs md:text-sm">
              {previewRow?.originalFileName}
            </DialogDescription>
          </DialogHeader>

          {previewRow && (
            <div className="erp-surface min-w-0 divide-y divide-border/80 rounded-xl border border-border bg-card">
              <div className="flex flex-wrap items-center gap-2 p-5">
                <Badge variant="outline">
                  {localTagLabel(previewRow.tagCode, previewRow.tagLabel)}
                </Badge>
                {previewRow.expiryState !== "none" && previewRow.expiryState !== "ok" && (
                  <Badge variant="outline" className={EXPIRY_BADGE_STYLES[previewRow.expiryState]}>
                    {expiryLabel(previewRow.expiryState)}
                  </Badge>
                )}
              </div>

              <dl className="grid grid-cols-2 gap-x-6 gap-y-4 p-5 lg:grid-cols-3">
                <div className="min-w-0">
                  <dt className="text-xs text-muted-foreground">{t("capDocs.field.issuedDate")}</dt>
                  <dd className="mt-1 break-words text-sm font-medium text-foreground">
                    {formatDate(previewRow.issuedDate, lang)}
                  </dd>
                </div>
                <div className="min-w-0">
                  <dt className="text-xs text-muted-foreground">{t("capDocs.field.expiryDate")}</dt>
                  <dd className="mt-1 break-words text-sm font-medium text-foreground">
                    {formatDate(previewRow.expiryDate, lang)}
                  </dd>
                </div>
                <div className="min-w-0">
                  <dt className="text-xs text-muted-foreground">{t("capDocs.field.fileSize")}</dt>
                  <dd className="mt-1 break-words text-sm font-medium text-foreground">
                    {formatBytes(previewRow.fileSize)}
                  </dd>
                </div>
                <div className="min-w-0">
                  <dt className="text-xs text-muted-foreground">{t("capDocs.field.version")}</dt>
                  <dd className="mt-1 break-words text-sm font-medium text-foreground">
                    V{previewRow.currentVersion}
                    {previewRow.previousVersionCount > 0 && (
                      <span className="ml-1 text-xs text-muted-foreground">
                        (+{groupNumber(previewRow.previousVersionCount)})
                      </span>
                    )}
                  </dd>
                </div>
                {previewRow.uploadedByName && (
                  <div className="min-w-0">
                    <dt className="text-xs text-muted-foreground">
                      {t("capDocs.field.uploadedBy")}
                    </dt>
                    <dd className="mt-1 break-words text-sm font-medium text-foreground">
                      {previewRow.uploadedByName}
                    </dd>
                  </div>
                )}
                <div className="min-w-0">
                  <dt className="text-xs text-muted-foreground">{t("capDocs.field.updatedAt")}</dt>
                  <dd className="mt-1 break-words text-sm font-medium text-foreground">
                    {formatDate(previewRow.updatedAt, lang)}
                  </dd>
                </div>
              </dl>

              {previewRow.description && (
                <div className="min-w-0 p-5">
                  <div className="text-xs text-muted-foreground">
                    {t("capDocs.field.description")}
                  </div>
                  <p className="mt-1 whitespace-pre-wrap break-words text-sm">
                    {previewRow.description}
                  </p>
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
            {previewRow && (canManage || previewRow.archivedAt) && (
              <Button
                onClick={() => {
                  const id = previewRow.id;
                  setPreviewRow(null);
                  void openEdit(id);
                }}
                className="w-full sm:w-auto"
              >
                {previewRow.archivedAt ? (
                  t("common.view")
                ) : (
                  <>
                    <Pencil className="mr-1.5 h-3.5 w-3.5" />
                    {t("capDocs.action.edit")}
                  </>
                )}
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
                    accept={accept}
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
