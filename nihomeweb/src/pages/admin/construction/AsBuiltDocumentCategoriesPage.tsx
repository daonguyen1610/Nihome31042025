import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { Pencil, Plus, RefreshCcw, Search as SearchIcon, Trash2, X } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { ConstructionStatusBadge } from "./constructionUi";
import { useI18n } from "@/lib/i18n";
import { localizedName } from "@/lib/category";
import { extractApiError } from "@/lib/apiError";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import {
  adminApi,
  type AsBuiltDocumentCategoryResponse,
  type UpsertAsBuiltDocumentCategoryRequest,
} from "@/services/adminApi";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";

import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { ListPanelFrame, ListTabs, PageHeader, type ListTab } from "@/components/admin/ListLayout";
import { RecordName, RegisterTable } from "@/components/admin/RegisterTable";
import { groupNumber } from "@/lib/numberFormat";

type StatusFilter = "all" | "active" | "inactive";

interface FormData {
  code: string;
  name: string;
  isRequired: boolean;
  isActive: boolean;
  sortOrder: number;
}

const emptyForm: FormData = {
  code: "",
  name: "",
  isRequired: false,
  isActive: true,
  sortOrder: 0,
};

export default function AsBuiltDocumentCategoriesPage() {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.constructionAsBuiltCategoriesManage);
  const canViewTranslations = has(ADMIN_PERMS.entityTranslations);

  const [items, setItems] = useState<AsBuiltDocumentCategoryResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [q, setQ] = useState("");
  const [statusFilter, setStatusFilter] = useState<StatusFilter>("all");
  const [loadError, setLoadError] = useState<string | null>(null);

  const [dialogOpen, setDialogOpen] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [form, setForm] = useState<FormData>(emptyForm);
  const [formError, setFormError] = useState<string | null>(null);

  const [pendingDelete, setPendingDelete] = useState<AsBuiltDocumentCategoryResponse | null>(null);

  const loadData = useCallback(async () => {
    setLoading(true);
    setLoadError(null);
    try {
      const res = await adminApi.getAsBuiltDocumentCategories(true);
      setItems(res.data ?? []);
    } catch (error) {
      const message = uiError(error) || t("asbuiltCat.error.load");
      setLoadError(message);
      toast({ title: t("common.error"), description: message, variant: "destructive" });
    } finally {
      setLoading(false);
    }
  }, [t, toast, uiError]);

  useEffect(() => {
    loadData();
  }, [loadData]);

  const filtered = useMemo(() => {
    const search = q.trim().toLowerCase();
    return items.filter((item) => {
      if (statusFilter === "active" && !item.isActive) return false;
      if (statusFilter === "inactive" && item.isActive) return false;
      if (!search) return true;
      return (
        item.code.toLowerCase().includes(search) ||
        localizedName(item, lang).toLowerCase().includes(search) ||
        item.nameVi.toLowerCase().includes(search) ||
        item.nameEn.toLowerCase().includes(search) ||
        item.nameZh.toLowerCase().includes(search) ||
        item.nameJa.toLowerCase().includes(search)
      );
    });
  }, [items, q, lang, statusFilter]);

  const activeCount = items.filter((item) => item.isActive).length;
  const viewTabs: ListTab<StatusFilter>[] = (
    [
      { value: "all", label: t("asbuiltCat.filter.all"), count: items.length },
      { value: "active", label: t("asbuiltCat.filter.active"), count: activeCount },
      {
        value: "inactive",
        label: t("asbuiltCat.filter.inactive"),
        count: items.length - activeCount,
      },
    ] as const
  ).filter((view) => view.value === "all" || view.value === statusFilter || view.count > 0);

  const openCreate = () => {
    setEditingId(null);
    setForm({ ...emptyForm, sortOrder: items.length + 1 });
    setFormError(null);
    setDialogOpen(true);
  };

  const openEdit = (item: AsBuiltDocumentCategoryResponse) => {
    setEditingId(item.id);
    setForm({
      code: item.code,
      name: item.nameVi || item.name,
      isRequired: item.isRequired,
      isActive: item.isActive,
      sortOrder: item.sortOrder,
    });
    setFormError(null);
    setDialogOpen(true);
  };

  const closeDialog = () => {
    setDialogOpen(false);
    setEditingId(null);
    setForm(emptyForm);
    setFormError(null);
  };

  const submitForm = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    const code = form.code.trim();
    const name = form.name.trim();
    if (!code) {
      setFormError(t("asbuiltCat.error.codeRequired"));
      return;
    }
    if (!/^[A-Za-z][A-Za-z0-9_]*$/.test(code)) {
      setFormError(t("asbuiltCat.error.codeInvalid"));
      return;
    }
    if (code.length > 50) {
      setFormError(t("asbuiltCat.error.codeTooLong"));
      return;
    }
    if (!name) {
      setFormError(t("asbuiltCat.error.nameRequired"));
      return;
    }
    if (name.length > 200) {
      setFormError(t("asbuiltCat.error.nameTooLong"));
      return;
    }

    setSubmitting(true);
    try {
      const payload: UpsertAsBuiltDocumentCategoryRequest = {
        code,
        name,
        isRequired: form.isRequired,
        isActive: form.isActive,
        sortOrder: Number.isFinite(form.sortOrder) ? form.sortOrder : 0,
      };

      if (editingId == null) {
        await adminApi.createAsBuiltDocumentCategory(payload);
        toast({ title: t("form.created") });
      } else {
        await adminApi.updateAsBuiltDocumentCategory(editingId, payload);
        toast({ title: t("form.saved") });
      }
      closeDialog();
      await loadData();
    } catch (err) {
      setFormError(uiError(err) || t("common.error"));
    } finally {
      setSubmitting(false);
    }
  };

  const handleDelete = async () => {
    if (!pendingDelete) return;
    const id = pendingDelete.id;
    setPendingDelete(null);
    try {
      await adminApi.deleteAsBuiltDocumentCategory(id);
      toast({ title: t("form.deleted") });
      await loadData();
    } catch (err) {
      toast({
        title: uiError(err) || t("common.error"),
        variant: "destructive",
      });
    }
  };

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("asbuiltCat.title")}
          description={t("asbuiltCat.subtitle")}
          actions={
            <>
              <Button
                variant="outline"
                size="sm"
                onClick={() => void loadData()}
                disabled={loading}
              >
                <RefreshCcw className={`mr-2 h-4 w-4 ${loading ? "animate-spin" : ""}`} />
                {t("common.refresh")}
              </Button>
              {canManage && (
                <Button size="sm" onClick={openCreate}>
                  <Plus className="mr-2 h-4 w-4" />
                  {t("asbuiltCat.action.new")}
                </Button>
              )}
            </>
          }
        />

        <ListPanelFrame
          views={
            <ListTabs<StatusFilter>
              label={t("asbuiltCat.filter.status")}
              tabs={viewTabs}
              value={statusFilter}
              onChange={setStatusFilter}
            />
          }
          toolbar={
            <>
              <div className="relative min-w-0 flex-1 basis-56 sm:max-w-md">
                <SearchIcon className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                <Input
                  aria-label={t("common.search")}
                  placeholder={t("asbuiltCat.search.placeholder")}
                  value={q}
                  onChange={(e) => setQ(e.target.value)}
                  className="h-9 pl-9 pr-9"
                />
                {q && (
                  <Button
                    type="button"
                    variant="ghost"
                    size="icon"
                    className="absolute right-0 top-0 h-9 w-9"
                    onClick={() => setQ("")}
                    aria-label={t("common.clearSearch")}
                  >
                    <X className="h-4 w-4" />
                  </Button>
                )}
              </div>
              <p className="ml-auto text-xs text-muted-foreground">
                {t("asbuiltCat.resultCount")
                  .replace("{shown}", groupNumber(filtered.length))
                  .replace("{total}", groupNumber(items.length))}
              </p>
            </>
          }
        >
          {loadError ? (
            <div className="p-3">
              <PageError message={loadError} onRetry={() => void loadData()} />
            </div>
          ) : loading ? (
            <PageLoading />
          ) : filtered.length === 0 ? (
            <div className="p-3">
              <PageEmpty
                message={t("asbuiltCat.empty.description")}
                action={
                  (q || statusFilter !== "all") && (
                    <Button
                      variant="outline"
                      size="sm"
                      onClick={() => {
                        setQ("");
                        setStatusFilter("all");
                      }}
                    >
                      {t("asbuiltCat.filter.clear")}
                    </Button>
                  )
                }
              />
            </div>
          ) : (
            <RegisterTable
              label={t("asbuiltCat.title")}
              rows={filtered}
              emptyMessage={t("asbuiltCat.empty.description")}
              columns={[
                {
                  header: t("asbuiltCat.field.name"),
                  cell: (item) => <RecordName title={localizedName(item, lang)} code={item.code} />,
                },
                {
                  header: t("asbuiltCat.field.documentCount"),
                  cell: (item) => (
                    <span className="font-mono text-xs tabular-nums">
                      {groupNumber(item.documentCount)}
                    </span>
                  ),
                },
                {
                  header: t("asbuiltCat.field.isRequired"),
                  cell: (item) =>
                    item.isRequired ? (
                      <ConstructionStatusBadge tone="warning">
                        {t("common.yes")}
                      </ConstructionStatusBadge>
                    ) : (
                      <span className="text-muted-foreground">{t("common.no")}</span>
                    ),
                },
                {
                  header: t("asbuiltCat.field.isActive"),
                  cell: (item) => (
                    <ConstructionStatusBadge tone={item.isActive ? "success" : "muted"}>
                      {item.isActive ? t("common.active") : t("common.inactive")}
                    </ConstructionStatusBadge>
                  ),
                },
                {
                  header: t("asbuiltCat.field.sortOrder"),
                  cell: (item) => (
                    <span className="font-mono text-xs tabular-nums text-muted-foreground">
                      {groupNumber(item.sortOrder)}
                    </span>
                  ),
                },
                ...(canManage
                  ? [
                      {
                        header: t("common.actions"),
                        className: "md:text-right",
                        cell: (item: AsBuiltDocumentCategoryResponse) => (
                          <>
                            <div className="row-actions-reveal flex gap-1 md:justify-end">
                              <Button
                                variant="ghost"
                                size="icon"
                                onClick={() => openEdit(item)}
                                aria-label={`${t("common.edit")} ${localizedName(item, lang)}`}
                                title={t("common.edit")}
                              >
                                <Pencil className="h-4 w-4" />
                              </Button>
                              <Button
                                variant="ghost"
                                size="icon"
                                className="aria-disabled:cursor-not-allowed aria-disabled:opacity-50"
                                onClick={() => item.documentCount === 0 && setPendingDelete(item)}
                                aria-disabled={item.documentCount > 0}
                                aria-label={`${t("common.delete")} ${localizedName(item, lang)}`}
                                title={
                                  item.documentCount > 0
                                    ? t("asbuiltCat.delete.inUseHint")
                                    : t("common.delete")
                                }
                              >
                                <Trash2 className="h-4 w-4 text-destructive" />
                              </Button>
                            </div>
                            {/* Touch screens show no tooltip, so the reason is written out. */}
                            {item.documentCount > 0 && (
                              <p className="text-xs text-muted-foreground md:hidden">
                                {t("asbuiltCat.delete.inUseHint")}
                              </p>
                            )}
                          </>
                        ),
                      },
                    ]
                  : []),
              ]}
            />
          )}
        </ListPanelFrame>
      </div>

      <Dialog open={dialogOpen} onOpenChange={(open) => !open && closeDialog()}>
        <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl">
          <DialogHeader>
            <DialogTitle>
              {editingId ? t("asbuiltCat.form.titleEdit") : t("asbuiltCat.form.titleCreate")}
            </DialogTitle>
            <p className="text-sm text-muted-foreground">{t("asbuiltCat.form.description")}</p>
          </DialogHeader>
          <form onSubmit={submitForm} className="space-y-4">
            {formError && (
              <div
                role="alert"
                className="rounded-lg border border-destructive/30 bg-destructive/5 px-3 py-2 text-sm text-destructive"
              >
                {formError}
              </div>
            )}
            <div className="grid gap-4 sm:grid-cols-[minmax(0,1fr)_140px]">
              <div className="space-y-1.5">
                <Label htmlFor="code">{t("asbuiltCat.field.code")} *</Label>
                <Input
                  id="code"
                  value={form.code}
                  onChange={(e) => setForm({ ...form, code: e.target.value })}
                  placeholder={t("asbuiltCat.form.codePlaceholder")}
                  disabled={editingId != null}
                  maxLength={50}
                  autoFocus
                  required
                  aria-invalid={Boolean(formError && !form.code.trim())}
                />
                <p className="text-xs text-muted-foreground">
                  {editingId != null
                    ? t("asbuiltCat.hint.codeReadonly")
                    : t("asbuiltCat.hint.codeFormat")}
                </p>
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="sortOrder">{t("asbuiltCat.field.sortOrder")}</Label>
                <Input
                  id="sortOrder"
                  type="number"
                  min={0}
                  value={form.sortOrder}
                  onChange={(e) => setForm({ ...form, sortOrder: Number(e.target.value) })}
                />
                <p className="text-xs text-muted-foreground">{t("asbuiltCat.hint.sortOrder")}</p>
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="name">{t("asbuiltCat.field.name")} *</Label>
              <Input
                id="name"
                value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })}
                placeholder={t("asbuiltCat.form.nameViPlaceholder")}
                maxLength={200}
                required
              />
              <p className="text-xs text-muted-foreground">{t("asbuiltCat.hint.sourceName")}</p>
            </div>

            <div className="flex flex-col gap-3 rounded-lg border border-info/40 bg-info-soft p-4 sm:flex-row sm:items-center sm:justify-between">
              <p className="text-sm text-info-strong">{t("asbuiltCat.hint.manageTranslations")}</p>
              {canViewTranslations && (
                <Button
                  asChild
                  type="button"
                  variant="outline"
                  size="sm"
                  className="shrink-0 bg-background"
                >
                  <Link to="/admin/translations?tab=entity&type=AsBuiltDocumentCategory">
                    {t("asbuiltCat.action.openTranslations")}
                  </Link>
                </Button>
              )}
            </div>

            <div className="grid gap-3 sm:grid-cols-2">
              <div className="flex items-start justify-between gap-4 rounded-lg border p-4">
                <div>
                  <Label htmlFor="isRequired">{t("asbuiltCat.field.isRequired")}</Label>
                  <p className="mt-1 text-xs text-muted-foreground">
                    {t("asbuiltCat.hint.isRequired")}
                  </p>
                </div>
                <Switch
                  id="isRequired"
                  checked={form.isRequired}
                  onCheckedChange={(v) => setForm({ ...form, isRequired: v })}
                />
              </div>
              <div className="flex items-start justify-between gap-4 rounded-lg border p-4">
                <div>
                  <Label htmlFor="isActive">{t("asbuiltCat.field.isActive")}</Label>
                  <p className="mt-1 text-xs text-muted-foreground">
                    {t("asbuiltCat.hint.isActive")}
                  </p>
                </div>
                <Switch
                  id="isActive"
                  checked={form.isActive}
                  onCheckedChange={(v) => setForm({ ...form, isActive: v })}
                />
              </div>
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={closeDialog} disabled={submitting}>
                {t("common.cancel")}
              </Button>
              <Button type="submit" disabled={submitting}>
                {submitting ? t("common.saving") : t("common.save")}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <AlertDialog open={!!pendingDelete} onOpenChange={(open) => !open && setPendingDelete(null)}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t("asbuiltCat.delete.title")}</AlertDialogTitle>
            <AlertDialogDescription>
              {t("asbuiltCat.delete.confirm").replace(
                "{name}",
                pendingDelete?.nameVi || pendingDelete?.name || "",
              )}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t("common.cancel")}</AlertDialogCancel>
            <AlertDialogAction
              onClick={handleDelete}
              className="bg-destructive text-destructive-foreground hover:bg-destructive/90"
            >
              {t("common.delete")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </AdminLayout>
  );
}
