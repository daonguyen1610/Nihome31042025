import { useUiError } from "@/hooks/useUiError";
import { cn } from "@/lib/utils";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { getUiError } from "@/lib/apiError";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import {
  CheckCircle2,
  CircleOff,
  FileCheck2,
  Files,
  Pencil,
  Plus,
  RefreshCcw,
  Search as SearchIcon,
  Trash2,
  X,
} from "lucide-react";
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
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { PageHeader } from "@/components/admin/ListLayout";
import { Badge } from "@/components/ui/badge";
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

  const summary = useMemo(
    () => ({
      total: items.length,
      active: items.filter((item) => item.isActive).length,
      required: items.filter((item) => item.isActive && item.isRequired).length,
      inUse: items.filter((item) => item.documentCount > 0).length,
    }),
    [items],
  );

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

        <section
          className="grid grid-cols-2 gap-3 lg:grid-cols-4"
          aria-label={t("asbuiltCat.summary.label")}
        >
          {[
            {
              key: "total",
              value: summary.total,
              icon: Files,
              label: t("asbuiltCat.summary.total"),
              accent: "border-t-info",
              chip: "bg-info-soft text-info-strong ring-info/30",
            },
            {
              key: "active",
              value: summary.active,
              icon: CheckCircle2,
              label: t("asbuiltCat.summary.active"),
              accent: "border-t-success/50",
              chip: "bg-success-soft text-success-strong ring-success/30",
            },
            {
              key: "required",
              value: summary.required,
              icon: FileCheck2,
              label: t("asbuiltCat.summary.required"),
              accent: "border-t-warning/50",
              chip: "bg-warning-soft text-warning-strong ring-warning/30",
            },
            {
              key: "inUse",
              value: summary.inUse,
              icon: CircleOff,
              label: t("asbuiltCat.summary.inUse"),
              accent: "border-t-info/50",
              chip: "bg-info-soft text-info-strong ring-info/30",
            },
          ].map((stat) => {
            const Icon = stat.icon;
            return (
              <div
                key={stat.key}
                className={`erp-surface erp-surface-interactive rounded-xl border border-t-[3px] ${stat.accent} bg-card p-4`}
              >
                <div className="flex items-center justify-between gap-3">
                  <div>
                    <p className="text-[11px] font-semibold text-muted-foreground">{stat.label}</p>
                    <p className="mt-1 font-mono text-2xl font-semibold tabular-nums text-foreground">
                      {groupNumber(stat.value)}
                    </p>
                  </div>
                  <div className={`rounded-lg p-2.5 ring-1 ${stat.chip}`}>
                    <Icon className="h-5 w-5" aria-hidden="true" />
                  </div>
                </div>
              </div>
            );
          })}
        </section>

        <section className="erp-surface rounded-xl border bg-card p-4">
          <div className="flex flex-col gap-3 lg:flex-row lg:items-end lg:justify-between">
            <div className="w-full lg:max-w-md">
              <Label className="text-xs" htmlFor="asbuilt-category-search">
                {t("common.search")}
              </Label>
              <div className="relative mt-1.5">
                <SearchIcon className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                <Input
                  id="asbuilt-category-search"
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
            </div>
            <div
              className="flex w-full rounded-lg bg-muted p-1 sm:w-auto"
              role="group"
              aria-label={t("asbuiltCat.filter.status")}
            >
              {(["all", "active", "inactive"] as const).map((filter) => (
                <Button
                  key={filter}
                  type="button"
                  variant={statusFilter === filter ? "secondary" : "ghost"}
                  size="sm"
                  className="flex-1 shadow-none sm:flex-none"
                  onClick={() => setStatusFilter(filter)}
                  aria-pressed={statusFilter === filter}
                >
                  {t(`asbuiltCat.filter.${filter}`)}
                </Button>
              ))}
            </div>
          </div>
          <p className="mt-3 text-xs text-muted-foreground">
            {t("asbuiltCat.resultCount")
              .replace("{shown}", groupNumber(filtered.length))
              .replace("{total}", groupNumber(items.length))}
          </p>
        </section>

        {loadError ? (
          <PageError message={loadError} onRetry={() => void loadData()} />
        ) : loading ? (
          <PageLoading />
        ) : filtered.length === 0 ? (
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
        ) : (
          <>
            <ul className="grid gap-3 lg:hidden">
              {filtered.map((item) => (
                <li key={item.id} className="rounded-xl border bg-card p-4">
                  <div className="flex items-start justify-between gap-3">
                    <div className="min-w-0">
                      <div className="flex flex-wrap items-center gap-2">
                        <h2 className="break-words text-sm font-semibold">
                          {localizedName(item, lang)}
                        </h2>
                        <Badge variant="outline" className="font-mono font-normal">
                          {item.code}
                        </Badge>
                      </div>
                      <p className="mt-1 text-xs text-muted-foreground">
                        {t("asbuiltCat.documentCount").replace(
                          "{count}",
                          groupNumber(item.documentCount),
                        )}
                      </p>
                    </div>
                    <Badge
                      variant="outline"
                      className={cn(
                        "shrink-0",
                        STATUS_TONE_CLASSES[item.isActive ? "success" : "muted"],
                      )}
                    >
                      {item.isActive ? t("common.active") : t("common.inactive")}
                    </Badge>
                  </div>
                  <dl className="mt-4 grid grid-cols-2 gap-3 rounded-lg bg-muted/50 p-3 text-xs">
                    <div>
                      <dt className="text-muted-foreground">{t("asbuiltCat.field.isRequired")}</dt>
                      <dd className="mt-1 font-medium">
                        {item.isRequired ? t("common.yes") : t("common.no")}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-muted-foreground">{t("asbuiltCat.field.sortOrder")}</dt>
                      <dd className="mt-1 font-medium tabular-nums">
                        {groupNumber(item.sortOrder)}
                      </dd>
                    </div>
                  </dl>
                  {canManage && (
                    <div className="mt-3 flex items-center justify-end gap-2 border-t pt-3">
                      <Button variant="ghost" size="sm" onClick={() => openEdit(item)}>
                        <Pencil className="mr-1.5 h-4 w-4" />
                        {t("common.edit")}
                      </Button>
                      <Button
                        variant="ghost"
                        size="sm"
                        className="text-destructive hover:text-destructive aria-disabled:cursor-not-allowed aria-disabled:opacity-50"
                        onClick={() => item.documentCount === 0 && setPendingDelete(item)}
                        aria-disabled={item.documentCount > 0}
                        title={
                          item.documentCount > 0
                            ? t("asbuiltCat.delete.inUseHint")
                            : t("common.delete")
                        }
                      >
                        <Trash2 className="mr-1.5 h-4 w-4" />
                        {t("common.delete")}
                      </Button>
                    </div>
                  )}
                  {canManage && item.documentCount > 0 && (
                    <p className="mt-2 text-right text-xs text-muted-foreground">
                      {t("asbuiltCat.delete.inUseHint")}
                    </p>
                  )}
                </li>
              ))}
            </ul>

            <div className="erp-surface hidden overflow-x-auto rounded-xl border bg-card lg:block">
              <Table>
                <TableHeader className="bg-workspace/90">
                  <TableRow>
                    <TableHead className="w-44 text-[11px] font-semibold">
                      {t("asbuiltCat.field.code")}
                    </TableHead>
                    <TableHead className="text-[11px] font-semibold">
                      {t("asbuiltCat.field.name")}
                    </TableHead>
                    <TableHead className="w-32 text-center text-[11px] font-semibold">
                      {t("asbuiltCat.field.documentCount")}
                    </TableHead>
                    <TableHead className="w-28 text-center text-[11px] font-semibold">
                      {t("asbuiltCat.field.isRequired")}
                    </TableHead>
                    <TableHead className="w-28 text-center text-[11px] font-semibold">
                      {t("asbuiltCat.field.isActive")}
                    </TableHead>
                    <TableHead className="w-20 text-center text-[11px] font-semibold">
                      {t("asbuiltCat.field.sortOrder")}
                    </TableHead>
                    {canManage && (
                      <TableHead className="w-28 text-right text-[11px] font-semibold">
                        {t("common.actions")}
                      </TableHead>
                    )}
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {filtered.map((item) => (
                    <TableRow
                      key={item.id}
                      className={`group transition-colors hover:bg-info-soft ${!item.isActive ? "bg-muted/20" : ""}`}
                    >
                      <TableCell>
                        <Badge
                          variant="outline"
                          className="rounded-md px-2 border-warning/30 bg-warning-soft font-mono text-[11px] font-semibold text-warning-strong"
                        >
                          {item.code}
                        </Badge>
                      </TableCell>
                      <TableCell className="font-semibold text-foreground">
                        {localizedName(item, lang)}
                      </TableCell>
                      <TableCell className="text-center font-mono text-xs font-semibold tabular-nums">
                        {groupNumber(item.documentCount)}
                      </TableCell>
                      <TableCell className="text-center">
                        {item.isRequired ? (
                          <ConstructionStatusBadge tone="warning">
                            {t("common.yes")}
                          </ConstructionStatusBadge>
                        ) : (
                          <span className="text-sm text-muted-foreground">{t("common.no")}</span>
                        )}
                      </TableCell>
                      <TableCell className="text-center">
                        {item.isActive ? (
                          <ConstructionStatusBadge tone="success">
                            {t("common.active")}
                          </ConstructionStatusBadge>
                        ) : (
                          <ConstructionStatusBadge tone="muted">
                            {t("common.inactive")}
                          </ConstructionStatusBadge>
                        )}
                      </TableCell>
                      <TableCell className="text-center font-mono text-xs tabular-nums text-muted-foreground">
                        {groupNumber(item.sortOrder)}
                      </TableCell>
                      {canManage && (
                        <TableCell>
                          <div className="row-actions-reveal flex items-center justify-end gap-1">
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
                        </TableCell>
                      )}
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </div>
          </>
        )}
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
