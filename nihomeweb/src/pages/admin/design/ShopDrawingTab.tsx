import { useUiError } from "@/hooks/useUiError";
import { DesignFileUploadButton } from "./DesignFileUploadButton";
import { getUiError } from "@/lib/apiError";
import { findRecordPage } from "@/lib/pagination";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useListPage } from "@/hooks/useListPage";
import { ListPagination } from "@/components/admin/ListPagination";
import { FieldScope } from "@/components/ui/field-scope";
import { useDesignTeamOwners } from "./useDesignTeamOwners";
import { useCallback, useEffect, useMemo, useState } from "react";
import { useSearchParams } from "react-router-dom";
import {
  CheckCircle2,
  ChevronDown,
  ChevronUp,
  History,
  Loader2,
  Pencil,
  Plus,
  Send,
  ShieldCheck,
  Trash2,
  Undo2,
  XCircle,
} from "lucide-react";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { translateError, useI18n } from "@/lib/i18n";
import { useDesignDisciplines } from "./useDesignDisciplines";
import { DisciplineSelectField } from "./DisciplineSelectField";
import { focusFormField } from "@/lib/formFocus";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { useConfirm } from "@/components/ui/confirmation";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import {
  SHOP_DRAWING_STATUSES,
  adminApi,
  type CreateShopDrawingRequest,
  type DesignProjectResponse,
  type DeletionImpactResponse,
  type ShopDrawingResponse,
  type ShopDrawingStatus,
} from "@/services/adminApi";
import { RevisionsPanel } from "./RevisionsPanel";
import { StartRevisionDialog } from "./StartRevisionDialog";
import { formatDate as formatDateInZone } from "@/lib/displaySettings";

const STATUS_BADGE: Record<ShopDrawingStatus, string> = {
  Drafting: "border-info/30 bg-info-soft text-info-strong",
  InReview: "border-warning/40 bg-warning-soft text-warning-strong",
  Approved: "border-success/30 bg-success-soft text-success-strong",
  PendingIfc: "border-warning/40 bg-warning-soft text-warning-strong",
  Released: "border-success/40 bg-success-soft text-success-strong",
  Rejected: "border-destructive/20 bg-destructive/10 text-destructive",
};

const STATUS_STAT_KEY: Record<ShopDrawingStatus, string> = {
  Drafting: "shopDrawing.stats.drafting",
  InReview: "shopDrawing.stats.inReview",
  Approved: "shopDrawing.stats.approved",
  PendingIfc: "shopDrawing.stats.pendingIfc",
  Released: "shopDrawing.stats.released",
  Rejected: "shopDrawing.status.Rejected",
};

const formatDate = (iso?: string | null, lang: string = "vi"): string => {
  if (!iso) return "—";
  try {
    return formatDateInZone(iso, lang);
  } catch {
    return iso;
  }
};

interface FormState {
  disciplineCode: string;
  constructionItem: string;
  title: string;
  description: string;
  ownerUserId: number | null;
  note: string;
}

const emptyForm = (): FormState => ({
  disciplineCode: "",
  constructionItem: "",
  title: "",
  description: "",
  ownerUserId: null,
  note: "",
});

interface Props {
  project: DesignProjectResponse;
  onProjectMayHaveChanged?: () => void | Promise<void>;
}

/**
 * NIH-116 Shop Drawing tab. Renders drawings grouped by discipline then
 * construction item, exposes the state-machine actions, and provides
 * bulk-delete for drafts. Locked when the parent project is not at the
 * ShopDrawing stage — the Basic Design tab handles unlocking.
 */
export const ShopDrawingTab = ({ project }: Props) => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const confirm = useConfirm();
  const { has } = usePermissions();
  const effective = project.effectivePermissions;
  const canCreate = effective?.canCreate ?? has(ADMIN_PERMS.designShopManage);
  const canManage = effective?.canUpdate ?? has(ADMIN_PERMS.designShopManage);
  const canApprove = canManage && has(ADMIN_PERMS.designShopApprove);
  const canViewRevisions = has(ADMIN_PERMS.designRevisions);
  const canPickOwner = canCreate || canManage;
  const {
    options: userOptions,
    error: ownersError,
    loading: ownersLoading,
  } = useDesignTeamOwners(project, canPickOwner);
  const canDeleteAction =
    (effective?.canDelete ?? true) && has(ADMIN_PERMS.designRecordsHardDelete);
  const canHardDelete = canDeleteAction;
  const [searchParams] = useSearchParams();
  const focusedDocumentId = Number(searchParams.get("documentId"));

  const isShopStage = project.currentStage === "ShopDrawing";
  const isBeforeShop = project.currentStage === "Concept" || project.currentStage === "BasicDesign";
  const canDelete = canDeleteAction && !isBeforeShop;

  const [rows, setRows] = useState<ShopDrawingResponse[]>([]);
  const [statusCounts, setStatusCounts] = useState<Partial<Record<ShopDrawingStatus, number>>>({});
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  // filter state
  const [filterDiscipline, setFilterDiscipline] = useState<string>("");
  const [filterStatus, setFilterStatus] = useState<string>("");
  const [search, setSearch] = useState<string>("");
  const settledSearch = useDebouncedValue(search);

  const [page, setPage] = useListPage(
    JSON.stringify([project.id, filterDiscipline, filterStatus, settledSearch]),
  );
  const [total, setTotal] = useState(0);
  const startRequest = useRequestGuard();
  const fetchRows = useCallback(async () => {
    const isCurrent = startRequest();
    setError(null);
    try {
      const { data } = await adminApi.listShopDrawings({
        designProjectId: project.id,
        disciplineCode: filterDiscipline || undefined,
        status: filterStatus || undefined,
        search: settledSearch.trim() || undefined,
        page,
        pageSize: 20,
      });
      if (!isCurrent()) return;
      setRows(data.items ?? []);
      setTotal(data.total);
      setStatusCounts(data.statusCounts ?? {});
    } catch (err) {
      if (isCurrent()) setError(uiError(err));
    } finally {
      if (isCurrent()) setLoading(false);
    }
  }, [startRequest, project.id, filterDiscipline, filterStatus, settledSearch, page, uiError]);

  useEffect(() => {
    if (!Number.isInteger(focusedDocumentId) || focusedDocumentId <= 0) return;
    let active = true;
    void findRecordPage(
      (page) =>
        adminApi.listShopDrawings({
          designProjectId: project.id,
          page,
          pageSize: 20,
          disciplineCode: filterDiscipline || undefined,
          status: filterStatus || undefined,
          search: settledSearch.trim() || undefined,
        }),
      focusedDocumentId,
    )
      .then((locatedPage) => {
        if (active && locatedPage !== null) setPage(locatedPage);
      })
      .catch((cause) => {
        if (active) setError(uiError(cause));
      });
    return () => {
      active = false;
    };
  }, [
    focusedDocumentId,
    project.id,
    setPage,
    filterDiscipline,
    filterStatus,
    settledSearch,
    uiError,
  ]);

  useEffect(() => {
    if (!Number.isInteger(focusedDocumentId) || focusedDocumentId <= 0 || loading) return;
    document.getElementById(`shop-drawing-${focusedDocumentId}`)?.scrollIntoView({
      behavior: "smooth",
      block: "center",
    });
  }, [focusedDocumentId, loading, rows]);

  useEffect(() => {
    void fetchRows();
  }, [fetchRows]);

  const disciplines = useDesignDisciplines();
  const { options: disciplineOptions, labelByCode: disciplineLabelByCode } = disciplines;

  // Group by discipline → construction item so PMs see the site-team hierarchy.
  const grouped = useMemo(() => {
    const byDiscipline = new Map<string, Map<string, ShopDrawingResponse[]>>();
    for (const r of rows) {
      let byItem = byDiscipline.get(r.disciplineCode);
      if (!byItem) {
        byItem = new Map();
        byDiscipline.set(r.disciplineCode, byItem);
      }
      const bucket = byItem.get(r.constructionItem) ?? [];
      bucket.push(r);
      byItem.set(r.constructionItem, bucket);
    }
    return byDiscipline;
  }, [rows]);

  // -------- revisions panel --------
  const [revisionsFor, setRevisionsFor] = useState<ShopDrawingResponse | null>(null);
  const [revisingFor, setRevisingFor] = useState<ShopDrawingResponse | null>(null);

  // -------- file upload --------
  const [uploadingId, setUploadingId] = useState<number | null>(null);

  const handleUploadFile = async (docId: number, file: File) => {
    setUploadingId(docId);
    try {
      await adminApi.uploadShopDrawingFile(docId, file);
      toast({ title: t("shopDrawing.fileUploaded") });
      await fetchRows();
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setUploadingId(null);
    }
  };

  // -------- create / edit dialog --------
  const [dialogOpen, setDialogOpen] = useState(false);
  const [editing, setEditing] = useState<ShopDrawingResponse | null>(null);
  const [form, setForm] = useState<FormState>(emptyForm());
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  // Field messages appear after the first save attempt and follow the form as it is fixed.
  const [showFieldErrors, setShowFieldErrors] = useState(false);
  const isEdit = !!editing;

  const openCreate = () => {
    setEditing(null);
    setForm(emptyForm());
    setFormError(null);
    setShowFieldErrors(false);
    setDialogOpen(true);
  };
  const openEdit = (row: ShopDrawingResponse) => {
    setEditing(row);
    setForm({
      disciplineCode: row.disciplineCode,
      constructionItem: row.constructionItem,
      title: row.title,
      description: row.description ?? "",
      ownerUserId: row.ownerUserId ?? null,
      note: row.note ?? "",
    });
    setFormError(null);
    setShowFieldErrors(false);
    setDialogOpen(true);
  };

  const validation = useMemo(
    () => ({
      discipline: form.disciplineCode ? undefined : t("shopDrawing.form.disciplineRequired"),
      constructionItem: form.constructionItem.trim()
        ? undefined
        : t("shopDrawing.form.constructionItemRequired"),
      title: form.title.trim() ? undefined : t("shopDrawing.form.titleRequired"),
    }),
    [form.disciplineCode, form.constructionItem, form.title, t],
  );
  const fieldErrors: Partial<typeof validation> = showFieldErrors ? validation : {};

  const submitForm = async () => {
    setFormError(null);
    setShowFieldErrors(true);
    const firstInvalid = (["discipline", "constructionItem", "title"] as const).find(
      (field) => validation[field],
    );
    if (firstInvalid) {
      focusFormField(firstInvalid);
      return;
    }
    setSaving(true);
    try {
      if (isEdit && editing) {
        await adminApi.updateShopDrawing(editing.id, {
          disciplineCode: form.disciplineCode,
          constructionItem: form.constructionItem.trim(),
          title: form.title.trim(),
          description: form.description.trim() || null,
          ownerUserId: form.ownerUserId ?? null,
          note: form.note.trim() || null,
        });
        toast({ title: t("shopDrawing.updated") });
      } else {
        const payload: CreateShopDrawingRequest = {
          designProjectId: project.id,
          disciplineCode: form.disciplineCode,
          constructionItem: form.constructionItem.trim(),
          title: form.title.trim(),
          description: form.description.trim() || null,
          ownerUserId: form.ownerUserId ?? null,
          note: form.note.trim() || null,
        };
        await adminApi.createShopDrawing(payload);
        toast({ title: t("shopDrawing.created") });
      }
      setDialogOpen(false);
      setEditing(null);
      await fetchRows();
    } catch (err) {
      setFormError(translateError(t, uiError(err)));
    } finally {
      setSaving(false);
    }
  };

  // -------- delete (single) confirmation --------
  const [deleting, setDeleting] = useState<ShopDrawingResponse | null>(null);
  const [busyDelete, setBusyDelete] = useState(false);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [loadingDeleteImpact, setLoadingDeleteImpact] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);

  useEffect(() => {
    if (!deleting) {
      setDeleteImpact(null);
      setDeleteError(null);
      return;
    }
    let active = true;
    setLoadingDeleteImpact(true);
    setDeleteError(null);
    void adminApi
      .getShopDrawingDeletionImpact(deleting.id)
      .then(({ data }) => {
        if (active) setDeleteImpact(data);
      })
      .catch((err) => {
        if (active) setDeleteError(uiError(err));
      })
      .finally(() => {
        if (active) setLoadingDeleteImpact(false);
      });
    return () => {
      active = false;
    };
  }, [deleting, uiError]);

  const confirmDelete = async (confirmation: string) => {
    if (!deleting || !deleteImpact) return null;
    setBusyDelete(true);
    setDeleteError(null);
    try {
      await adminApi.deleteShopDrawing(deleting.id, {
        planToken: deleteImpact.planToken,
        confirmation,
      });
      toast({ title: t("shopDrawing.deleted") });
      return null;
    } catch (err) {
      setDeleteError(uiError(err));
      throw err;
    } finally {
      setBusyDelete(false);
    }
  };

  // -------- transitions --------
  const [transitioning, setTransitioning] = useState<number | null>(null);
  const transition = async (row: ShopDrawingResponse, next: ShopDrawingStatus) => {
    // Rejected is final for a shop drawing; a new revision is needed afterwards.
    if (
      next === "Rejected" &&
      !(await confirm(t("shopDrawing.confirmReject", { title: row.title }), {
        destructive: true,
        confirmLabel: t("shopDrawing.status.Rejected"),
      }))
    )
      return;
    setTransitioning(row.id);
    try {
      await adminApi.transitionShopDrawing(row.id, { status: next });
      toast({
        title: t("shopDrawing.transitionedTo", { status: t(`shopDrawing.status.${next}`) }),
      });
      await fetchRows();
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setTransitioning(null);
    }
  };

  if (loading) {
    return (
      <div className="rounded-lg border border-border bg-card p-8 text-center text-sm text-muted-foreground">
        <Loader2 className="mx-auto mb-2 h-5 w-5 animate-spin" />
      </div>
    );
  }
  if (error) {
    return (
      <div className="rounded-lg border border-destructive/20 bg-danger-soft/60 p-4 text-sm text-destructive">
        {error}
      </div>
    );
  }

  return (
    <div className="space-y-4" data-testid="shop-drawing-tab">
      {isBeforeShop ? (
        <p
          className="rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-xs text-warning-strong"
          data-testid="shop-drawing-locked-before"
        >
          {t("shopDrawing.lockedBefore")}
        </p>
      ) : !isShopStage ? (
        <p className="rounded-md border border-border bg-muted/30 px-3 py-2 text-xs text-foreground">
          {t("shopDrawing.lockedAfter")}
        </p>
      ) : null}

      {/* Status stat pills */}
      <section className="grid grid-cols-2 gap-2 sm:grid-cols-3 lg:grid-cols-6">
        <StatPill
          label={t("shopDrawing.stats.total")}
          value={total}
          icon={<ShieldCheck className="h-3.5 w-3.5" />}
          tone="slate"
        />
        {SHOP_DRAWING_STATUSES.filter((s) => s !== "Rejected").map((s) => (
          <StatPill
            key={s}
            label={t(STATUS_STAT_KEY[s])}
            value={statusCounts[s] ?? 0}
            tone={
              s === "Drafting"
                ? "sky"
                : s === "InReview"
                  ? "amber"
                  : s === "Approved"
                    ? "emerald"
                    : s === "PendingIfc"
                      ? "indigo"
                      : "emerald"
            }
          />
        ))}
      </section>

      {/* Toolbar: filters + create + bulk actions */}
      <section className="flex flex-wrap items-center gap-2 rounded-lg border border-border bg-card p-2">
        <div className="flex-1 min-w-[180px]">
          <Input
            aria-label={t("common.search")}
            placeholder={t("shopDrawing.filter.search")}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            className="h-9"
            data-testid="shop-drawing-search"
          />
        </div>
        <Select
          value={filterDiscipline || "__all__"}
          onValueChange={(v) => setFilterDiscipline(v === "__all__" ? "" : v)}
        >
          <SelectTrigger
            aria-label={t("shopDrawing.field.discipline")}
            className="h-9 w-[170px]"
            data-testid="shop-drawing-filter-discipline"
          >
            <SelectValue placeholder={t("shopDrawing.filter.allDisciplines")} />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="__all__">{t("shopDrawing.filter.allDisciplines")}</SelectItem>
            {disciplineOptions.map((o) => (
              <SelectItem key={o.value} value={o.value}>
                {o.label}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
        <Select
          value={filterStatus || "__all__"}
          onValueChange={(v) => setFilterStatus(v === "__all__" ? "" : v)}
        >
          <SelectTrigger
            aria-label={t("common.status")}
            className="h-9 w-[170px]"
            data-testid="shop-drawing-filter-status"
          >
            <SelectValue placeholder={t("shopDrawing.filter.allStatuses")} />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="__all__">{t("shopDrawing.filter.allStatuses")}</SelectItem>
            {SHOP_DRAWING_STATUSES.map((s) => (
              <SelectItem key={s} value={s}>
                {t(`shopDrawing.status.${s}`)}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
        <div className="ml-auto flex flex-wrap items-center gap-2">
          {canCreate && isShopStage ? (
            <Button size="sm" onClick={openCreate} data-testid="shop-drawing-new">
              <Plus className="mr-1 h-4 w-4" />
              {t("shopDrawing.new")}
            </Button>
          ) : null}
        </div>
      </section>

      <ListPagination
        page={page}
        pageSize={20}
        total={total}
        onPageChange={setPage}
        disabled={loading}
      />
      {rows.length === 0 ? (
        <div
          className="rounded-md border border-dashed p-10 text-center text-sm text-muted-foreground"
          data-testid="shop-drawing-empty"
        >
          {t("shopDrawing.empty")}
        </div>
      ) : (
        <div className="space-y-4">
          {Array.from(grouped.entries()).map(([disciplineCode, byItem]) => (
            <DisciplineSection
              key={disciplineCode}
              disciplineCode={disciplineCode}
              disciplineLabel={disciplineLabelByCode.get(disciplineCode) ?? disciplineCode}
              itemMap={byItem}
              t={t}
              lang={lang}
              canManage={canManage}
              canApprove={canApprove}
              isShopStage={isShopStage}
              canDelete={canDelete}
              canHardDelete={canHardDelete}
              focusedDocumentId={focusedDocumentId}
              transitioningId={transitioning}
              uploadingId={uploadingId}
              onEdit={openEdit}
              onDelete={setDeleting}
              onTransition={(row, next) => void transition(row, next)}
              canViewRevisions={canViewRevisions}
              onOpenRevisions={setRevisionsFor}
              onStartRevision={setRevisingFor}
              onUploadFile={(id, file) => void handleUploadFile(id, file)}
            />
          ))}
        </div>
      )}

      {revisingFor ? (
        <StartRevisionDialog
          drawing={revisingFor}
          onClose={() => setRevisingFor(null)}
          onStarted={() => {
            setRevisingFor(null);
            toast({ title: t("shopDrawing.rev.started") });
            void fetchRows();
          }}
        />
      ) : null}
      {revisionsFor ? (
        <RevisionsPanel
          open={!!revisionsFor}
          onOpenChange={(v) => (!v ? setRevisionsFor(null) : undefined)}
          designProjectId={project.id}
          readOnly={project.status === "Cancelled"}
          targetType="ShopDrawing"
          targetId={revisionsFor.id}
          targetCode={revisionsFor.drawingCode}
          targetTitle={revisionsFor.title}
        />
      ) : null}

      {/* create / edit dialog */}
      <Dialog open={dialogOpen} onOpenChange={setDialogOpen}>
        <DialogContent className="max-w-2xl">
          <DialogHeader>
            <DialogTitle>{isEdit ? t("shopDrawing.edit") : t("shopDrawing.new")}</DialogTitle>
            <DialogDescription>{t("shopDrawing.form.hint")}</DialogDescription>
          </DialogHeader>
          <div className="grid gap-3">
            <DisciplineSelectField
              label={t("shopDrawing.field.discipline")}
              placeholder={t("shopDrawing.form.disciplinePlaceholder")}
              value={form.disciplineCode}
              onChange={(code) => setForm((f) => ({ ...f, disciplineCode: code }))}
              disabled={isEdit && editing?.status !== "Drafting"}
              error={fieldErrors.discipline}
              errorId="shop-drawing-discipline-error"
              disciplines={disciplines}
              triggerTestId="shop-drawing-form-discipline"
            />
            <FieldScope data-form-field="constructionItem">
              <Label>{t("shopDrawing.field.constructionItem")} *</Label>
              <Input
                value={form.constructionItem}
                onChange={(e) => setForm((f) => ({ ...f, constructionItem: e.target.value }))}
                placeholder={t("shopDrawing.form.constructionItemPlaceholder")}
                disabled={isEdit && editing?.status !== "Drafting"}
                data-testid="shop-drawing-form-item"
                aria-invalid={fieldErrors.constructionItem ? true : undefined}
                aria-describedby={
                  fieldErrors.constructionItem ? "shop-drawing-item-error" : undefined
                }
              />
              {fieldErrors.constructionItem && (
                <p id="shop-drawing-item-error" className="mt-1 text-xs text-destructive">
                  {fieldErrors.constructionItem}
                </p>
              )}
            </FieldScope>
            <FieldScope data-form-field="title">
              <Label>{t("shopDrawing.field.title")} *</Label>
              <Input
                autoFocus
                value={form.title}
                onChange={(e) => setForm((f) => ({ ...f, title: e.target.value }))}
                data-testid="shop-drawing-form-title"
                aria-invalid={fieldErrors.title ? true : undefined}
                aria-describedby={fieldErrors.title ? "shop-drawing-title-error" : undefined}
              />
              {fieldErrors.title && (
                <p id="shop-drawing-title-error" className="mt-1 text-xs text-destructive">
                  {fieldErrors.title}
                </p>
              )}
            </FieldScope>
            <FieldScope>
              <Label>{t("shopDrawing.field.description")}</Label>
              <Textarea
                rows={3}
                value={form.description}
                onChange={(e) => setForm((f) => ({ ...f, description: e.target.value }))}
              />
            </FieldScope>
            {canPickOwner ? (
              <FieldScope>
                <Label>{t("shopDrawing.field.owner")}</Label>
                <SearchableSelect
                  ariaLabel={t("shopDrawing.field.owner")}
                  className="mt-1"
                  value={form.ownerUserId != null ? String(form.ownerUserId) : ""}
                  onChange={(v) => setForm((f) => ({ ...f, ownerUserId: v ? Number(v) : null }))}
                  options={[{ value: "", label: t("shopDrawing.form.ownerNone") }, ...userOptions]}
                  placeholder={t("shopDrawing.form.ownerNone")}
                  disabled={!!ownersError || ownersLoading}
                />
                <p className="mt-1 text-xs text-muted-foreground">
                  {t(
                    ownersError
                      ? "designProjects.team.ownerPickerError"
                      : ownersLoading
                        ? "common.loading"
                        : userOptions.length
                          ? "designProjects.team.ownerPickerHint"
                          : "designProjects.team.ownerPickerEmpty",
                  )}
                </p>
              </FieldScope>
            ) : null}
            <FieldScope>
              <Label>{t("shopDrawing.field.note")}</Label>
              <Textarea
                rows={2}
                value={form.note}
                onChange={(e) => setForm((f) => ({ ...f, note: e.target.value }))}
              />
            </FieldScope>
          </div>
          {formError ? (
            <p className="text-sm text-destructive" data-testid="shop-drawing-form-error">
              {formError}
            </p>
          ) : null}
          <DialogFooter>
            <Button variant="outline" onClick={() => setDialogOpen(false)} disabled={saving}>
              {t("common.cancel")}
            </Button>
            <Button
              onClick={() => void submitForm()}
              disabled={saving}
              data-testid="shop-drawing-form-save"
            >
              {t(isEdit ? "common.save" : "shopDrawing.new")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <DeletionImpactDialog
        open={deleting !== null}
        impact={deleteImpact}
        loading={loadingDeleteImpact}
        deleting={busyDelete}
        error={deleteError}
        onOpenChange={(open) => {
          if (!open && !busyDelete) setDeleting(null);
        }}
        onConfirm={confirmDelete}
        onCompleted={async () => {
          setDeleting(null);
          await fetchRows();
        }}
      />
    </div>
  );
};

// ------------------------------ stat pill ------------------------------

const TONE_BG: Record<string, string> = {
  slate: "border-border bg-muted/30 text-foreground",
  sky: "border-info/30 bg-info-soft text-info-strong",
  amber: "border-warning/40 bg-warning-soft text-warning-strong",
  emerald: "border-success/30 bg-success-soft text-success-strong",
  indigo: "border-info/40 bg-info-soft text-info-strong",
};

const StatPill = ({
  label,
  value,
  tone,
  icon,
}: {
  label: string;
  value: number;
  tone: keyof typeof TONE_BG | string;
  icon?: React.ReactNode;
}) => (
  <div className={cn("rounded-md border px-2.5 py-1.5", TONE_BG[tone] ?? TONE_BG.slate)}>
    <p className="flex items-center gap-1 text-xs font-medium opacity-80">
      {icon}
      {label}
    </p>
    <p className="mt-0.5 text-lg font-semibold leading-none">{value}</p>
  </div>
);

// ------------------------------ discipline section ------------------------------

const DisciplineSection = ({
  disciplineCode,
  disciplineLabel,
  itemMap,
  t,
  lang,
  canManage,
  canApprove,
  canViewRevisions,
  isShopStage,
  canDelete,
  canHardDelete,
  focusedDocumentId,
  transitioningId,
  uploadingId,
  onEdit,
  onDelete,
  onTransition,
  onOpenRevisions,
  onStartRevision,
  onUploadFile,
}: {
  disciplineCode: string;
  disciplineLabel: string;
  itemMap: Map<string, ShopDrawingResponse[]>;
  t: (key: string) => string;
  lang: string;
  canManage: boolean;
  canApprove: boolean;
  canViewRevisions: boolean;
  isShopStage: boolean;
  canDelete: boolean;
  canHardDelete: boolean;
  focusedDocumentId: number;
  transitioningId: number | null;
  uploadingId: number | null;
  onEdit: (row: ShopDrawingResponse) => void;
  onDelete: (row: ShopDrawingResponse) => void;
  onTransition: (row: ShopDrawingResponse, next: ShopDrawingStatus) => void;
  onOpenRevisions: (row: ShopDrawingResponse) => void;
  onStartRevision: (row: ShopDrawingResponse) => void;
  onUploadFile: (id: number, file: File) => void;
}) => {
  const [collapsed, setCollapsed] = useState(false);
  const total = Array.from(itemMap.values()).reduce((n, arr) => n + arr.length, 0);
  return (
    <section
      className="rounded-lg border border-border bg-card"
      data-testid={`shop-drawing-discipline-${disciplineCode}`}
    >
      <header className="flex items-center justify-between border-b border-border px-3 py-2">
        <button
          type="button"
          className="flex items-center gap-1.5 text-left"
          onClick={() => setCollapsed((v) => !v)}
        >
          {collapsed ? (
            <ChevronDown className="h-4 w-4 text-muted-foreground" />
          ) : (
            <ChevronUp className="h-4 w-4 text-muted-foreground" />
          )}
          <p className="text-sm font-semibold text-foreground">{disciplineLabel}</p>
        </button>
        <span className="text-xs text-muted-foreground">{total}</span>
      </header>
      {!collapsed ? (
        <div className="divide-y divide-border">
          {Array.from(itemMap.entries()).map(([itemName, docs]) => (
            <div key={itemName} className="p-3">
              <p className="mb-2 text-xs font-medium text-muted-foreground">
                {itemName}
                <span className="ml-1 text-xs font-normal text-muted-foreground">
                  · {docs.length}
                </span>
              </p>
              <ul className="space-y-2">
                {docs.map((row) => (
                  <li
                    id={`shop-drawing-${row.id}`}
                    key={row.id}
                    className={cn(
                      "rounded-md border bg-muted/40 p-2",
                      focusedDocumentId === row.id
                        ? "border-warning/40 ring-2 ring-warning/30"
                        : "border-border",
                    )}
                  >
                    <div className="flex flex-wrap items-start justify-between gap-2">
                      <div className="flex min-w-0 items-start gap-2">
                        <div className="min-w-0">
                          <p className="font-mono text-xs text-muted-foreground">
                            {row.drawingCode}
                            {row.revisionNumber > 0 ? ` · R${row.revisionNumber}` : ""}
                          </p>
                          <p className="mt-0.5 break-words text-sm font-medium text-foreground">
                            {row.title}
                          </p>
                          {row.ownerName ? (
                            <p className="mt-0.5 text-xs text-muted-foreground">{row.ownerName}</p>
                          ) : null}
                          {/* File preview/upload */}
                          {row.filePath ? (
                            <div className="mt-2 flex flex-wrap items-center gap-2">
                              <AdminFilePreview
                                url={row.filePath}
                                fileName={row.originalFileName}
                                contentType={row.contentType}
                                fetchFile={async () =>
                                  (await adminApi.getShopDrawingContent(row.id)).data
                                }
                                className="max-w-xs"
                              />
                              {canManage && isShopStage && row.status !== "Released" ? (
                                <DesignFileUploadButton
                                  label={t("shopDrawing.replaceFile")}
                                  busy={uploadingId === row.id}
                                  onFile={(file) => onUploadFile(row.id, file)}
                                />
                              ) : null}
                            </div>
                          ) : canManage && isShopStage && row.status !== "Released" ? (
                            <div className="mt-2">
                              <DesignFileUploadButton
                                label={t("shopDrawing.uploadFile")}
                                busy={uploadingId === row.id}
                                onFile={(file) => onUploadFile(row.id, file)}
                              />
                            </div>
                          ) : null}
                        </div>
                      </div>
                      <div className="flex flex-col items-end gap-1">
                        <Badge
                          variant="outline"
                          className={cn("whitespace-nowrap", STATUS_BADGE[row.status])}
                          data-testid={`shop-drawing-status-${row.id}`}
                        >
                          {t(`shopDrawing.status.${row.status}`)}
                        </Badge>
                        {row.supersededAt ? (
                          <Badge
                            variant="outline"
                            className="whitespace-nowrap border-border text-muted-foreground"
                            data-testid={`shop-drawing-expired-${row.id}`}
                          >
                            {t("shopDrawing.rev.expired")}
                          </Badge>
                        ) : null}
                        <span className="text-xs text-muted-foreground">
                          {formatDate(row.updatedAt, lang)}
                        </span>
                        {canViewRevisions ? (
                          <Button
                            variant="ghost"
                            size="sm"
                            className="h-6 gap-1 px-1.5 text-xs text-muted-foreground hover:text-foreground"
                            onClick={() => onOpenRevisions(row)}
                            data-testid={`shop-drawing-revisions-${row.id}`}
                          >
                            <History className="h-3 w-3" />
                            {t("drawingRevision.button")}
                          </Button>
                        ) : null}
                      </div>
                    </div>
                    {canManage &&
                    isShopStage &&
                    row.status === "Released" &&
                    !row.supersededAt &&
                    !docs.some(
                      (other) =>
                        other.supersedesShopDrawingId === row.id &&
                        other.status !== "Released" &&
                        other.status !== "Rejected",
                    ) ? (
                      <Button
                        size="sm"
                        variant="outline"
                        className="mt-2 h-8 text-xs"
                        onClick={() => onStartRevision(row)}
                        data-testid={`shop-drawing-start-rev-${row.id}`}
                      >
                        {t("shopDrawing.rev.start")}
                      </Button>
                    ) : null}
                    {canDelete ? (
                      <div className="mt-2 flex flex-wrap gap-1.5">
                        {isShopStage ? (
                          <RowActions
                            row={row}
                            t={t}
                            canApprove={canApprove}
                            canHardDelete={canHardDelete}
                            busy={transitioningId === row.id}
                            onEdit={() => onEdit(row)}
                            onDelete={() => onDelete(row)}
                            onTransition={(next) => onTransition(row, next)}
                          />
                        ) : (
                          <Button
                            size="sm"
                            variant="ghost"
                            className="h-8 text-xs text-destructive hover:bg-destructive/10 hover:text-danger-strong"
                            onClick={() => onDelete(row)}
                            data-testid={`shop-drawing-delete-${row.id}`}
                          >
                            <Trash2 className="mr-1 h-3.5 w-3.5" />
                            {t("shopDrawing.action.delete")}
                          </Button>
                        )}
                      </div>
                    ) : null}
                    {!canDelete && canHardDelete && row.status === "Rejected" ? (
                      <Button
                        size="sm"
                        variant="ghost"
                        className="mt-2 h-8 text-xs text-destructive"
                        onClick={() => onDelete(row)}
                      >
                        <Trash2 className="mr-1 h-3.5 w-3.5" />
                        {t("shopDrawing.action.delete")}
                      </Button>
                    ) : null}
                  </li>
                ))}
              </ul>
            </div>
          ))}
        </div>
      ) : null}
    </section>
  );
};

// ------------------------------ row actions ------------------------------

const RowActions = ({
  row,
  t,
  canApprove,
  canHardDelete,
  busy,
  onEdit,
  onDelete,
  onTransition,
}: {
  row: ShopDrawingResponse;
  t: (key: string) => string;
  canApprove: boolean;
  canHardDelete: boolean;
  busy: boolean;
  onEdit: () => void;
  onDelete: () => void;
  onTransition: (next: ShopDrawingStatus) => void;
}) => {
  const s = row.status;
  const btn = "h-8 text-xs";
  return (
    <>
      {s === "Drafting" && (
        <>
          <Button
            size="sm"
            variant="outline"
            className={btn}
            onClick={onEdit}
            data-testid={`shop-drawing-edit-${row.id}`}
          >
            <Pencil className="mr-1 h-3.5 w-3.5" />
            {t("common.edit")}
          </Button>
          <Button
            size="sm"
            variant="secondary"
            className={btn}
            disabled={busy}
            onClick={() => onTransition("InReview")}
            data-testid={`shop-drawing-send-${row.id}`}
          >
            <Send className="mr-1 h-3.5 w-3.5" />
            {t("shopDrawing.action.sendReview")}
          </Button>
        </>
      )}
      {s === "InReview" && (
        <>
          <Button size="sm" variant="outline" className={btn} onClick={onEdit}>
            <Pencil className="mr-1 h-3.5 w-3.5" />
            {t("common.edit")}
          </Button>
          {canApprove ? (
            <Button
              size="sm"
              className={cn(btn, "bg-success-strong hover:bg-success-strong/90")}
              disabled={busy}
              onClick={() => onTransition("Approved")}
              data-testid={`shop-drawing-approve-${row.id}`}
            >
              <CheckCircle2 className="mr-1 h-3.5 w-3.5" />
              {t("shopDrawing.action.approve")}
            </Button>
          ) : null}
          <Button
            size="sm"
            variant="ghost"
            className={btn}
            disabled={busy}
            onClick={() => onTransition("Drafting")}
          >
            <Undo2 className="mr-1 h-3.5 w-3.5" />
            {t("shopDrawing.action.backToDraft")}
          </Button>
          <Button
            size="sm"
            variant="ghost"
            className={cn(btn, "text-destructive hover:bg-destructive/10")}
            disabled={busy}
            onClick={() => onTransition("Rejected")}
          >
            <XCircle className="mr-1 h-3.5 w-3.5" />
            {t("shopDrawing.action.reject")}
          </Button>
        </>
      )}
      {s === "Approved" && (
        <>
          <Button size="sm" variant="outline" className={btn} onClick={onEdit}>
            <Pencil className="mr-1 h-3.5 w-3.5" />
            {t("common.edit")}
          </Button>
          <Button
            size="sm"
            variant="secondary"
            className={btn}
            disabled={busy}
            onClick={() => onTransition("PendingIfc")}
            data-testid={`shop-drawing-queue-${row.id}`}
          >
            {t("shopDrawing.action.queueIfc")}
          </Button>
        </>
      )}
      {s === "PendingIfc" && (
        <>
          <Button
            size="sm"
            variant="ghost"
            className={btn}
            disabled={busy}
            onClick={() => onTransition("Approved")}
          >
            <Undo2 className="mr-1 h-3.5 w-3.5" />
            {t("shopDrawing.action.unqueueIfc")}
          </Button>
          <Button
            size="sm"
            variant="ghost"
            className={cn(btn, "text-destructive hover:bg-destructive/10")}
            disabled={busy}
            onClick={() => onTransition("Rejected")}
          >
            <XCircle className="mr-1 h-3.5 w-3.5" />
            {t("shopDrawing.action.reject")}
          </Button>
        </>
      )}
      {s === "Released" && (
        <Badge variant="outline" className="border-success/40 bg-success-soft text-success-strong">
          <CheckCircle2 className="mr-1 h-3.5 w-3.5" />
          {t("shopDrawing.status.Released")}
        </Badge>
      )}
      {s === "Rejected" && (
        <Badge
          variant="outline"
          className="border-destructive/20 bg-destructive/10 text-destructive"
        >
          <XCircle className="mr-1 h-3.5 w-3.5" />
          {t("shopDrawing.status.Rejected")}
        </Badge>
      )}
      {canHardDelete && s === "Rejected" ? (
        <Button
          size="sm"
          variant="ghost"
          className={cn(btn, "text-destructive hover:bg-destructive/10 hover:text-danger-strong")}
          onClick={onDelete}
          data-testid={`shop-drawing-delete-${row.id}`}
        >
          <Trash2 className="mr-1 h-3.5 w-3.5" />
          {t("shopDrawing.action.delete")}
        </Button>
      ) : null}
    </>
  );
};
