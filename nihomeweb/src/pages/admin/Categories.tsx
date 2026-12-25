import { useConfirm } from "@/components/ui/confirmation";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { Plus, Search as SearchIcon, Pencil, Trash2 } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageEmpty, PageLoading } from "@/components/PageState";
import { ListPanelFrame, PageHeader, PageTabs } from "@/components/admin/ListLayout";
import { RegisterTable } from "@/components/admin/RegisterTable";
import { StatusPill } from "@/components/admin/StatusPill";
import { useI18n } from "@/lib/i18n";
import { localizedName } from "@/lib/category";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import {
  adminApi,
  type ActivityCategoryResponse,
  type NewsCategoryResponse,
  type ProjectCategoryResponse,
  type UpsertActivityCategoryRequest,
  type UpsertNewsCategoryRequest,
  type UpsertProjectCategoryRequest,
} from "@/services/adminApi";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useBulkSelection } from "@/hooks/useBulkSelection";
import { createCsvFilename, downloadCsv } from "@/lib/exportCsv";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Switch } from "@/components/ui/switch";
import { groupNumber } from "@/lib/numberFormat";

type CategoryKind = "activities" | "projects" | "news";

type CategoryItem = ActivityCategoryResponse | ProjectCategoryResponse | NewsCategoryResponse;

type CategoryFormData = {
  nameVi: string;
  isActive: boolean;
  sortOrder: number;
};

const emptyForm: CategoryFormData = {
  nameVi: "",
  isActive: true,
  sortOrder: 0,
};

const translationTypeByCategory: Record<CategoryKind, string> = {
  activities: "ActivityCategory",
  news: "NewsCategory",
  projects: "ProjectCategory",
};

const getErrorMessage = (error: unknown) => {
  if (
    typeof error === "object" &&
    error !== null &&
    "response" in error &&
    typeof error.response === "object" &&
    error.response !== null &&
    "data" in error.response &&
    typeof error.response.data === "object" &&
    error.response.data !== null
  ) {
    const data = error.response.data as { detail?: unknown; message?: unknown };
    if (typeof data.detail === "string") return data.detail;
    if (typeof data.message === "string") return data.message;
  }

  return undefined;
};

const parseTab = (raw: string | null): CategoryKind => {
  if (raw === "projects" || raw === "news") return raw;
  return "activities";
};

const Categories = () => {
  const confirmAction = useConfirm();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canViewTranslations = has(ADMIN_PERMS.entityTranslations);
  const [searchParams, setSearchParams] = useSearchParams();
  const kind = parseTab(searchParams.get("tab"));

  const [items, setItems] = useState<CategoryItem[]>([]);
  const [q, setQ] = useState("");
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [form, setForm] = useState<CategoryFormData>(emptyForm);
  const [dialogOpen, setDialogOpen] = useState(false);

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const result =
        kind === "projects"
          ? await adminApi.getProjectCategories(true)
          : kind === "news"
            ? await adminApi.getNewsCategories(true)
            : await adminApi.getActivityCategories(true);
      setItems(result.data);
    } catch {
      toast({ title: t("common.error"), variant: "destructive" });
    } finally {
      setLoading(false);
    }
  }, [kind, t, toast]);

  useEffect(() => {
    setEditingId(null);
    setForm(emptyForm);
    setDialogOpen(false);
    setQ("");
    loadData();
  }, [loadData]);

  const filtered = useMemo(
    () =>
      items.filter(
        (i) =>
          localizedName(i, lang).toLowerCase().includes(q.trim().toLowerCase()) ||
          (i.nameVi || i.name || "").toLowerCase().includes(q.trim().toLowerCase()),
      ),
    [items, q, lang],
  );

  const switchTab = (next: CategoryKind) => {
    if (next === kind) return;
    const params = new URLSearchParams(searchParams);
    if (next === "activities") {
      params.delete("tab");
    } else {
      params.set("tab", next);
    }
    setSearchParams(params, { replace: true });
  };

  const startCreate = () => {
    setEditingId(null);
    setForm({ ...emptyForm, sortOrder: items.length + 1 });
    setDialogOpen(true);
  };

  const startEdit = (item: CategoryItem) => {
    setEditingId(item.id);
    setForm({
      nameVi: item.nameVi || item.name,
      isActive: item.isActive,
      sortOrder: item.sortOrder,
    });
    setDialogOpen(true);
  };

  const closeDialog = () => {
    setDialogOpen(false);
    setEditingId(null);
    setForm(emptyForm);
  };

  const submitForm = async (e: React.FormEvent) => {
    e.preventDefault();

    if (!form.nameVi.trim()) {
      toast({ title: t("form.required"), description: t("cat.nameVi"), variant: "destructive" });
      return;
    }

    setSubmitting(true);
    try {
      const payload:
        UpsertActivityCategoryRequest | UpsertProjectCategoryRequest | UpsertNewsCategoryRequest = {
        name: form.nameVi.trim(),
        nameVi: form.nameVi.trim(),
        isActive: form.isActive,
        sortOrder: Number.isFinite(form.sortOrder) ? form.sortOrder : 0,
      };

      if (editingId == null) {
        if (kind === "projects") {
          await adminApi.createProjectCategory(payload);
        } else if (kind === "news") {
          await adminApi.createNewsCategory(payload);
        } else {
          await adminApi.createActivityCategory(payload);
        }
        toast({ title: t("form.created") });
      } else {
        if (kind === "projects") {
          await adminApi.updateProjectCategory(editingId, payload);
        } else if (kind === "news") {
          await adminApi.updateNewsCategory(editingId, payload);
        } else {
          await adminApi.updateActivityCategory(editingId, payload);
        }
        toast({ title: t("form.updated") });
      }

      setEditingId(null);
      setForm(emptyForm);
      setDialogOpen(false);
      await loadData();
    } catch (error: unknown) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(error),
        variant: "destructive",
      });
    } finally {
      setSubmitting(false);
    }
  };

  const remove = async (item: CategoryItem) => {
    if (!(await confirmAction(t("form.confirmDelete")))) return;

    try {
      if (kind === "projects") {
        await adminApi.deleteProjectCategory(item.id);
      } else if (kind === "news") {
        await adminApi.deleteNewsCategory(item.id);
      } else {
        await adminApi.deleteActivityCategory(item.id);
      }
      setItems((prev) => prev.filter((i) => i.id !== item.id));
      toast({ title: t("form.deleted") });
    } catch (error: unknown) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(error),
        variant: "destructive",
      });
    }
  };

  // Bulk delete uses a ref so the deleter always dispatches on the active tab.
  const kindRef = useRef(kind);
  useEffect(() => {
    kindRef.current = kind;
  }, [kind]);
  const visibleIds = useMemo(() => filtered.map((i) => i.id), [filtered]);
  const {
    selectedIds,
    bulkDeleting,
    allVisibleSelected,
    someVisibleSelected,
    toggleAllVisible,
    toggleOne,
    clearSelection,
    handleBulkDelete,
  } = useBulkSelection<number>({
    visibleIds,
    deleteOne: (id) => {
      const currentKind = kindRef.current;
      if (currentKind === "projects") return adminApi.deleteProjectCategory(id);
      if (currentKind === "news") return adminApi.deleteNewsCategory(id);
      return adminApi.deleteActivityCategory(id);
    },
    onAfter: async () => {
      await loadData();
    },
  });
  useEffect(() => {
    clearSelection();
  }, [kind, q, clearSelection]);

  const handleExport = () => {
    downloadCsv({
      filename: createCsvFilename(
        kind === "projects"
          ? "admin-project-categories"
          : kind === "news"
            ? "admin-news-categories"
            : "admin-activity-categories",
      ),
      columns: [
        { header: "ID", value: "id" },
        { header: t("cat.nameVi"), value: "nameVi" },
        { header: t("cat.nameEn"), value: "nameEn" },
        { header: t("cat.nameZh"), value: "nameZh" },
        { header: t("cat.nameJa"), value: "nameJa" },
        { header: t("cat.published"), value: (row) => (row.isActive ? "Yes" : "No") },
        { header: t("cat.order"), value: "sortOrder" },
      ],
      rows: filtered,
    });
  };

  const tabs: { key: CategoryKind; label: string }[] = [
    { key: "activities", label: t("cat.tabActivities") },
    { key: "news", label: t("cat.tabNews") },
    { key: "projects", label: t("cat.tabProjects") },
  ];

  return (
    <AdminLayout>
      <div className="space-y-4">
        <PageHeader
          title={t("cat.title")}
          count={loading ? undefined : filtered.length}
          actions={
            <>
              <AdminExportButton
                onClick={handleExport}
                disabled={loading || filtered.length === 0}
              />
              <Button type="button" onClick={startCreate}>
                <Plus className="mr-1.5 h-4 w-4" /> {t("cat.add")}
              </Button>
            </>
          }
        />

        <PageTabs
          label={t("cat.title")}
          value={kind}
          onChange={switchTab}
          tabs={tabs.map((tab) => ({ value: tab.key, label: tab.label }))}
        />

        <Dialog
          open={dialogOpen}
          onOpenChange={(open) => (open ? setDialogOpen(true) : closeDialog())}
        >
          <DialogContent className="sm:max-w-md">
            <DialogHeader>
              <DialogTitle>{editingId == null ? t("cat.add") : t("common.edit")}</DialogTitle>
            </DialogHeader>
            <form onSubmit={submitForm} className="space-y-4">
              <div className="space-y-1.5">
                <Label className="text-xs" htmlFor="cat-name-vi">
                  {t("cat.nameVi")}
                </Label>
                <Input
                  id="cat-name-vi"
                  value={form.nameVi}
                  onChange={(e) => setForm((prev) => ({ ...prev, nameVi: e.target.value }))}
                  placeholder={t("cat.nameViPh")}
                  autoFocus
                  required
                />
                <p className="text-xs text-muted-foreground">{t("cat.sourceNameHint")}</p>
              </div>
              <div className="flex flex-col gap-3 rounded-lg border border-info/30 bg-info-soft/60 p-4 sm:flex-row sm:items-center sm:justify-between">
                <p className="text-sm text-info-strong">{t("cat.manageTranslationsHint")}</p>
                {canViewTranslations && (
                  <Button
                    asChild
                    type="button"
                    variant="outline"
                    size="sm"
                    className="shrink-0 bg-background"
                  >
                    <Link
                      to={`/admin/translations?tab=entity&type=${translationTypeByCategory[kind]}`}
                    >
                      {t("cat.openTranslations")}
                    </Link>
                  </Button>
                )}
              </div>
              <div className="space-y-1.5">
                <Label className="text-xs" htmlFor="cat-order">
                  {t("cat.order")}
                </Label>
                <Input
                  id="cat-order"
                  type="number"
                  value={form.sortOrder}
                  onChange={(e) =>
                    setForm((prev) => ({ ...prev, sortOrder: Number(e.target.value) }))
                  }
                />
              </div>
              <div className="flex items-center justify-between gap-3 rounded-md border px-4 py-3">
                <span className="text-sm font-medium">{t("cat.published")}</span>
                <Switch
                  checked={form.isActive}
                  onCheckedChange={(checked) => setForm((prev) => ({ ...prev, isActive: checked }))}
                  aria-label={t("cat.published")}
                />
              </div>
              <DialogFooter>
                <Button type="button" variant="outline" onClick={closeDialog} disabled={submitting}>
                  {t("common.cancel")}
                </Button>
                <Button type="submit" disabled={submitting}>
                  {submitting
                    ? t("common.loading")
                    : editingId == null
                      ? t("form.create")
                      : t("form.update")}
                </Button>
              </DialogFooter>
            </form>
          </DialogContent>
        </Dialog>

        <ListPanelFrame
          toolbar={
            <div className="relative min-w-0 flex-1 basis-56 sm:max-w-md">
              <SearchIcon className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                id="category-search"
                aria-label={t("common.search")}
                value={q}
                onChange={(e) => setQ(e.target.value)}
                placeholder={t("cat.name")}
                className="h-9 pl-9"
              />
            </div>
          }
        >
          <div className="p-3 empty:hidden">
            <BulkActionBar
              selectedCount={selectedIds.size}
              bulkDeleting={bulkDeleting}
              onClear={clearSelection}
              onBulkDelete={() => void handleBulkDelete()}
            />
          </div>
          {loading ? (
            <PageLoading />
          ) : filtered.length === 0 ? (
            <div className="p-3">
              <PageEmpty message={t("cat.empty")} />
            </div>
          ) : (
            <>
              <label className="flex items-center gap-3 border-b px-4 py-2 text-xs text-muted-foreground">
                <Checkbox
                  checked={
                    allVisibleSelected ? true : someVisibleSelected ? "indeterminate" : false
                  }
                  onCheckedChange={(v) => toggleAllVisible(v === true)}
                />
                {t("common.selectAll")}
              </label>
              <RegisterTable
                label={t("cat.title")}
                rows={filtered}
                emptyMessage={t("cat.empty")}
                columns={[
                  {
                    header: t("cat.name"),
                    cell: (item) => (
                      <div className="flex items-start gap-3">
                        <Checkbox
                          className="mt-0.5 shrink-0"
                          checked={selectedIds.has(item.id)}
                          onCheckedChange={(v) => toggleOne(item.id, v === true)}
                          aria-label={`${t("common.selectItem")} · ${localizedName(item, lang)}`}
                        />
                        <div className="min-w-0">
                          <span className="font-semibold">{localizedName(item, lang)}</span>
                        </div>
                      </div>
                    ),
                  },
                  {
                    header: t("cat.published"),
                    className: "w-32",
                    cell: (item) => (
                      <StatusPill tone={item.isActive ? "success" : "muted"}>
                        {t(item.isActive ? "common.on" : "common.off")}
                      </StatusPill>
                    ),
                  },
                  {
                    header: t("cat.order"),
                    className: "w-24",
                    cell: (item) => (
                      <span className="tabular-nums">{groupNumber(item.sortOrder)}</span>
                    ),
                  },
                  {
                    header: t("common.actions"),
                    className: "w-44 text-right",
                    cell: (item) => (
                      <div className="flex flex-wrap items-center gap-1 md:justify-end">
                        <Button variant="ghost" size="sm" onClick={() => startEdit(item)}>
                          <Pencil className="mr-1 h-3.5 w-3.5" /> {t("common.edit")}
                        </Button>
                        <Button
                          variant="ghost"
                          size="sm"
                          onClick={() => remove(item)}
                          className="text-destructive hover:text-destructive"
                        >
                          <Trash2 className="mr-1 h-3.5 w-3.5" /> {t("common.delete")}
                        </Button>
                      </div>
                    ),
                  },
                ]}
              />
            </>
          )}
        </ListPanelFrame>
      </div>
    </AdminLayout>
  );
};

export default Categories;
