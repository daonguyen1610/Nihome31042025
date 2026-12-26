import { useConfirm } from "@/components/ui/confirmation";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { Plus, Search as SearchIcon, Pencil, Trash2 } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { extractApiError } from "@/lib/apiError";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import {
  adminApi,
  type MasterDataCategory,
  type MasterDataOption,
  type UpsertMasterDataOptionRequest,
} from "@/services/adminApi";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import { useBulkSelection } from "@/hooks/useBulkSelection";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import { Textarea } from "@/components/ui/textarea";
import {
  ListSkeleton,
  PageEmpty,
  PageError,
  PageLoading,
  PageNoMatches,
} from "@/components/PageState";
import { PageHeader } from "@/components/admin/ListLayout";
import { statusToneClass } from "@/pages/admin/construction/constructionStatus";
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
import { groupNumber } from "@/lib/numberFormat";

// Mirror the backend regex: code is lowercase, digits, dash/underscore.
const VIETNAM_HOLIDAYS = "vietnam_public_holiday";
const CODE_RE = /^[a-z0-9][a-z0-9_-]{0,79}$/;

type FormData = {
  code: string;
  name: string;
  description: string;
  isActive: boolean;
  sortOrder: number;
};

const emptyForm: FormData = {
  code: "",
  name: "",
  description: "",
  isActive: true,
  sortOrder: 0,
};

const getErrorMessage = (error: unknown): string | undefined => {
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

const categoryLabel = (t: (key: string) => string, category: string): string => {
  // Reuse the existing seed convention: masterData.category.<category>.title
  const key = `masterData.category.${category}.title`;
  const translated = t(key);
  // Fallback to the raw category if no translation exists yet.
  return translated === key ? category : translated;
};

const MasterData = () => {
  const confirmAction = useConfirm();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.masterDataManage);

  const [searchParams, setSearchParams] = useSearchParams();

  const [categories, setCategories] = useState<MasterDataCategory[]>([]);
  const [loadingCategories, setLoadingCategories] = useState(true);
  const [categoriesError, setCategoriesError] = useState<string | null>(null);

  const [activeCategory, setActiveCategory] = useState<string>("");
  const isHoliday = activeCategory === VIETNAM_HOLIDAYS;
  const canDelete = canManage && !isHoliday;
  const [options, setOptions] = useState<MasterDataOption[]>([]);
  const [loadingOptions, setLoadingOptions] = useState(false);
  const [optionsError, setOptionsError] = useState<string | null>(null);

  const [query, setQuery] = useState("");

  const loadCategories = useCallback(async () => {
    setLoadingCategories(true);
    setCategoriesError(null);
    try {
      const { data } = await adminApi.listMasterDataCategories();
      const sorted = data.toSorted((a, b) => a.category.localeCompare(b.category));
      setCategories(sorted);
      // If no category selected yet, prefer the ?category= param or the first one.
      const wanted = searchParams.get("category");
      const initial =
        wanted && sorted.some((c) => c.category === wanted) ? wanted : (sorted[0]?.category ?? "");
      setActiveCategory((current) => current || initial);
    } catch (err) {
      setCategoriesError(getErrorMessage(err) ?? t("common.error"));
    } finally {
      setLoadingCategories(false);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [t]);

  const loadOptions = useCallback(
    async (category: string) => {
      if (!category) return;
      setLoadingOptions(true);
      setOptionsError(null);
      try {
        // include inactive so admins can see and re-enable them
        const { data } = await adminApi.listMasterDataByCategory(category, true);
        const sorted = data.toSorted((a, b) => {
          if (category !== VIETNAM_HOLIDAYS && a.sortOrder !== b.sortOrder)
            return a.sortOrder - b.sortOrder;
          return a.code.localeCompare(b.code);
        });
        setOptions(sorted);
      } catch (err) {
        setOptionsError(getErrorMessage(err) ?? t("common.error"));
      } finally {
        setLoadingOptions(false);
      }
    },
    [t],
  );

  useEffect(() => {
    void loadCategories();
  }, [loadCategories]);

  useEffect(() => {
    void loadOptions(activeCategory);
  }, [activeCategory, loadOptions]);

  const onChangeCategory = (next: string) => {
    setActiveCategory(next);
    setQuery("");
    setSearchParams((prev) => {
      const clone = new URLSearchParams(prev);
      clone.set("category", next);
      return clone;
    });
  };

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return options;
    return options.filter(
      (o) => o.code.toLowerCase().includes(q) || o.name.toLowerCase().includes(q),
    );
  }, [options, query]);

  const visibleIds = useMemo(() => filtered.map((o) => o.id), [filtered]);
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
    deleteOne: (id) => adminApi.deleteMasterDataOption(id),
    onAfter: async () => {
      await loadOptions(activeCategory);
      await loadCategories();
    },
  });
  useEffect(() => {
    clearSelection();
  }, [activeCategory, query, clearSelection]);

  // -------- form / dialog --------
  const [dialogOpen, setDialogOpen] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [form, setForm] = useState<FormData>(emptyForm);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  const formDialog = useRef<HTMLDivElement>(null);
  const [showFieldErrors, setShowFieldErrors] = useState(false);
  const codeError = showFieldErrors
    ? !form.code.trim()
      ? t("form.required")
      : !CODE_RE.test(form.code.trim())
        ? t("masterData.codeInvalid")
        : null
    : null;
  const nameError = showFieldErrors && !form.name.trim() ? t("form.required") : null;

  const openCreate = () => {
    setEditingId(null);
    setForm({ ...emptyForm, sortOrder: options.length });
    setFormError(null);
    setShowFieldErrors(false);
    setDialogOpen(true);
  };
  const openEdit = (option: MasterDataOption) => {
    setEditingId(option.id);
    setForm({
      code: option.code,
      name: option.name,
      description: option.description ?? "",
      isActive: option.isActive,
      sortOrder: option.sortOrder,
    });
    setFormError(null);
    setShowFieldErrors(false);
    setDialogOpen(true);
  };

  const submit = async () => {
    if (saving) return;
    setFormError(null);
    const code = form.code.trim();
    const name = form.name.trim();
    if (!code || !name || !CODE_RE.test(code)) {
      setShowFieldErrors(true);
      requestAnimationFrame(() => {
        const dialog = formDialog.current;
        const field = dialog?.querySelector<HTMLElement>('[aria-invalid="true"]:not(:disabled)');
        if (field) field.focus();
        else dialog?.querySelector('[aria-invalid="true"]')?.scrollIntoView({ block: "nearest" });
      });
      return;
    }
    const payload: UpsertMasterDataOptionRequest = {
      code,
      name,
      description: form.description.trim() || null,
      isActive: form.isActive,
      sortOrder: Number.isFinite(form.sortOrder) ? Math.max(0, form.sortOrder) : 0,
    };
    setSaving(true);
    try {
      if (editingId != null) {
        await adminApi.updateMasterDataOption(editingId, payload);
        toast({ title: t("form.updated") });
      } else {
        await adminApi.createMasterDataOption(activeCategory, payload);
        toast({ title: t("form.created") });
      }
      setDialogOpen(false);
      await loadOptions(activeCategory);
      await loadCategories();
    } catch (err) {
      setFormError(extractApiError(err, t("common.error"), t));
    } finally {
      setSaving(false);
    }
  };

  const remove = async (option: MasterDataOption) => {
    if (!(await confirmAction(t("form.confirmDelete")))) return;
    try {
      await adminApi.deleteMasterDataOption(option.id);
      toast({ title: t("form.deleted") });
      await loadOptions(activeCategory);
      await loadCategories();
    } catch (err) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(err),
        variant: "destructive",
      });
    }
  };

  if (loadingCategories) {
    return (
      <AdminLayout>
        <div className="p-4 sm:p-6">
          <PageLoading />
        </div>
      </AdminLayout>
    );
  }
  if (categoriesError) {
    return (
      <AdminLayout>
        <div className="p-4 sm:p-6">
          <PageError message={categoriesError} onRetry={() => void loadCategories()} />
        </div>
      </AdminLayout>
    );
  }

  const activeMeta = categories.find((c) => c.category === activeCategory);

  const statusPill = (o: MasterDataOption) => (
    <span className={statusToneClass(o.isActive ? "success" : "muted")}>
      {o.isActive ? t("common.on") : t("common.off")}
    </span>
  );

  const displayCode = (o: MasterDataOption) =>
    isHoliday ? formatDate(o.code, lang, { timeZone: "UTC" }) : o.code;

  const rowActions = (o: MasterDataOption) =>
    canManage && (
      <div className="flex justify-end gap-1">
        <Button
          variant="ghost"
          size="icon"
          onClick={() => openEdit(o)}
          aria-label={`${t("common.edit")} · ${o.name}`}
          title={t("common.edit")}
        >
          <Pencil className="h-4 w-4" />
        </Button>
        {canDelete && (
          <Button
            variant="ghost"
            size="icon"
            onClick={() => remove(o)}
            className="text-destructive hover:text-destructive"
            aria-label={`${t("common.delete")} · ${o.name}`}
            title={t("common.delete")}
          >
            <Trash2 className="h-4 w-4" />
          </Button>
        )}
      </div>
    );

  const selectBox = (o: MasterDataOption) =>
    canManage && (
      <Checkbox
        checked={selectedIds.has(o.id)}
        onCheckedChange={(v) => toggleOne(o.id, v === true)}
        aria-label={`${t("common.selectItem")} · ${o.name}`}
      />
    );

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("masterData.title")}
          count={activeMeta?.totalCount}
          description={t("masterData.intro")}
          actions={
            <>
              {has("content.entity-translations.view") && (
                <Button asChild type="button" variant="outline">
                  <Link to="/admin/translations?tab=entity&type=MasterDataOption">
                    {t("translations.action.openContent")}
                  </Link>
                </Button>
              )}
              {canManage && activeCategory && (
                <Button onClick={openCreate}>
                  <Plus className="mr-1.5 h-4 w-4" /> {t("masterData.newOption")}
                </Button>
              )}
            </>
          }
        />

        {canDelete && (
          <BulkActionBar
            selectedCount={selectedIds.size}
            bulkDeleting={bulkDeleting}
            onClear={clearSelection}
            onBulkDelete={() => void handleBulkDelete()}
          />
        )}

        <section className="overflow-hidden rounded-xl border border-border/80 bg-card erp-surface">
          {/* The category decides which list is shown, so it leads the toolbar. */}
          <div className="flex flex-wrap items-center gap-2.5 border-b border-border/80 bg-workspace/40 p-3.5">
            <Label htmlFor="md-category" className="text-sm">
              {t("masterData.category")}
            </Label>
            <Select value={activeCategory} onValueChange={onChangeCategory}>
              <SelectTrigger id="md-category" className="w-full sm:w-72">
                <SelectValue />
              </SelectTrigger>
              <SelectContent className="max-h-72">
                {categories.map((c) => (
                  <SelectItem key={c.category} value={c.category}>
                    {categoryLabel(t, c.category)}
                    <span className="ml-2 text-xs text-muted-foreground">
                      ({groupNumber(c.activeCount)}/{groupNumber(c.totalCount)})
                    </span>
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            <div className="relative min-w-0 flex-1 basis-56 sm:max-w-sm">
              <SearchIcon className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                aria-label={t("common.search")}
                value={query}
                onChange={(e) => setQuery(e.target.value)}
                placeholder={t("masterData.searchPlaceholder")}
                className="pl-9"
              />
            </div>
            {activeMeta && (
              <p className="text-sm text-muted-foreground sm:ml-auto">
                {t("masterData.activeCount", {
                  active: activeMeta.activeCount,
                  total: activeMeta.totalCount,
                })}
              </p>
            )}
          </div>

          {loadingOptions ? (
            <div className="p-3">
              <ListSkeleton />
            </div>
          ) : optionsError ? (
            <div className="p-3">
              <PageError message={optionsError} onRetry={() => void loadOptions(activeCategory)} />
            </div>
          ) : filtered.length === 0 ? (
            <div className="p-3">
              {options.length === 0 ? (
                <PageEmpty
                  message={t("masterData.empty")}
                  action={
                    canManage && (
                      <Button size="sm" onClick={openCreate}>
                        <Plus className="mr-1.5 h-4 w-4" /> {t("masterData.newOption")}
                      </Button>
                    )
                  }
                />
              ) : (
                <PageNoMatches onClear={() => setQuery("")} />
              )}
            </div>
          ) : (
            <>
              <ul className="divide-y xl:hidden">
                {filtered.map((o) => (
                  <li key={o.id} className="flex items-start gap-3 p-4">
                    {canDelete && <div className="pt-0.5">{selectBox(o)}</div>}
                    <div className="min-w-0 flex-1 space-y-1">
                      <p className="break-words font-medium">{o.name}</p>
                      <p className="break-all text-xs text-muted-foreground">
                        {displayCode(o)}
                        {!isHoliday &&
                          ` · ${t("masterData.field.sortOrder")} ${groupNumber(o.sortOrder)}`}
                      </p>
                      {o.description && (
                        <p className="break-words text-sm text-muted-foreground">{o.description}</p>
                      )}
                      <div className="pt-1">{statusPill(o)}</div>
                    </div>
                    {rowActions(o)}
                  </li>
                ))}
              </ul>

              <div className="hidden overflow-x-auto xl:block">
                <table className="w-full text-sm">
                  <thead className="border-b border-border/80 bg-workspace/90 text-left text-xs font-medium text-muted-foreground">
                    <tr>
                      {canDelete && (
                        <th className="w-10 px-4 py-2.5">
                          <Checkbox
                            checked={
                              allVisibleSelected
                                ? true
                                : someVisibleSelected
                                  ? "indeterminate"
                                  : false
                            }
                            onCheckedChange={(v) => toggleAllVisible(v === true)}
                            aria-label={t("common.selectAll")}
                          />
                        </th>
                      )}
                      <th className="px-4 py-2.5 font-medium">{t("masterData.field.name")}</th>
                      <th className="px-4 py-2.5 font-medium">
                        {t("masterData.field.description")}
                      </th>
                      <th className="whitespace-nowrap px-4 py-2.5 text-right font-medium">
                        {t("masterData.field.sortOrder")}
                      </th>
                      <th className="whitespace-nowrap px-4 py-2.5 font-medium">
                        {t("masterData.field.isActive")}
                      </th>
                      {canManage && (
                        <th className="w-24 px-4 py-2.5">
                          <span className="sr-only">{t("common.actions")}</span>
                        </th>
                      )}
                    </tr>
                  </thead>
                  <tbody className="divide-y">
                    {filtered.map((o) => (
                      <tr key={o.id} className="transition-colors hover:bg-workspace/70">
                        {canDelete && <td className="px-4 py-3">{selectBox(o)}</td>}
                        <td className="max-w-md px-4 py-3">
                          <p className="font-medium text-foreground">{o.name}</p>
                          <span className="mt-1 inline-flex break-all rounded bg-muted/90 px-1.5 py-0.5 font-mono text-[11px] font-medium text-muted-foreground ring-1 ring-inset ring-border">
                            {displayCode(o)}
                          </span>
                        </td>
                        <td className="max-w-md px-4 py-3 text-muted-foreground">
                          {o.description ?? "—"}
                        </td>
                        <td className="px-4 py-3 text-right tabular-nums">
                          {groupNumber(o.sortOrder)}
                        </td>
                        <td className="px-4 py-3">{statusPill(o)}</td>
                        {canManage && <td className="px-4 py-2">{rowActions(o)}</td>}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </section>
      </div>

      {/* Create / edit dialog */}
      <Dialog
        open={dialogOpen}
        onOpenChange={(open) => {
          if (saving) return;
          setDialogOpen(open);
          if (!open) {
            setEditingId(null);
            setFormError(null);
          }
        }}
      >
        <DialogContent
          ref={formDialog}
          className="max-h-[calc(100dvh-2rem)] grid-rows-[auto_minmax(0,1fr)_auto] overflow-hidden sm:max-w-xl"
        >
          <DialogHeader>
            <DialogTitle>
              {editingId != null
                ? t("masterData.editModalTitle")
                : t("masterData.createModalTitle")}
            </DialogTitle>
            <DialogDescription>{categoryLabel(t, activeCategory)}</DialogDescription>
          </DialogHeader>

          <div className="min-h-0 overflow-y-auto overscroll-contain pr-1 space-y-3">
            <div className="space-y-1.5">
              <Label htmlFor="md-code" className="text-xs">
                {t(isHoliday ? "masterData.holidayDate" : "masterData.field.code")} *
              </Label>
              <Input
                id="md-code"
                required
                aria-invalid={Boolean(codeError)}
                aria-describedby={codeError ? "md-code-error" : undefined}
                type={isHoliday ? "date" : "text"}
                value={form.code}
                onChange={(e) => setForm({ ...form, code: e.target.value.toLowerCase() })}
                placeholder={isHoliday ? undefined : "lowercase-slug"}
                className="h-9 font-mono"
                disabled={!isHoliday && editingId != null}
              />
              {codeError && (
                <p id="md-code-error" role="alert" className="text-xs text-destructive">
                  {codeError}
                </p>
              )}
              {!isHoliday && (
                <p className="text-xs text-muted-foreground">{t("masterData.codeHint")}</p>
              )}
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="md-name" className="text-xs">
                {t("masterData.field.name")} *
              </Label>
              <Input
                id="md-name"
                required
                aria-invalid={Boolean(nameError)}
                aria-describedby={nameError ? "md-name-error" : undefined}
                value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })}
                className="h-9"
              />
              {nameError && (
                <p id="md-name-error" role="alert" className="text-xs text-destructive">
                  {nameError}
                </p>
              )}
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="md-description" className="text-xs">
                {t("masterData.field.description")}
              </Label>
              <Textarea
                id="md-description"
                value={form.description}
                onChange={(e) => setForm({ ...form, description: e.target.value })}
                rows={2}
              />
            </div>

            <div className="grid gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="md-sortOrder" className="text-xs">
                  {t("masterData.field.sortOrder")}
                </Label>
                <Input
                  id="md-sortOrder"
                  type="number"
                  min={0}
                  value={form.sortOrder}
                  onChange={(e) => setForm({ ...form, sortOrder: Number(e.target.value) || 0 })}
                  className="h-9"
                />
              </div>
              <div className="flex items-end gap-2">
                <Switch
                  id="md-active"
                  checked={form.isActive}
                  onCheckedChange={(checked) => setForm({ ...form, isActive: checked })}
                  aria-label={t("masterData.field.isActive")}
                />
                <Label htmlFor="md-active" className="mb-2 text-sm font-medium">
                  {t("masterData.field.isActive")}
                </Label>
              </div>
            </div>
          </div>

          <DialogFooter className="block">
            {formError && (
              <p role="alert" className="text-sm text-destructive">
                {formError}
              </p>
            )}
            <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
              <Button variant="outline" onClick={() => setDialogOpen(false)} disabled={saving}>
                {t("common.cancel")}
              </Button>
              <Button onClick={() => void submit()} disabled={saving}>
                {saving ? t("common.saving") : t("common.save")}
              </Button>
            </div>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

export default MasterData;
