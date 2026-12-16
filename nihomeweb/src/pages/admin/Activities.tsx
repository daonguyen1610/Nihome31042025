import { useEffect, useMemo, useState } from "react";
import { Link, Outlet } from "react-router-dom";
import { Plus, Search, Edit, Trash2, Eye } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { useI18n } from "@/lib/i18n";
import { useConfirm } from "@/components/ui/confirmation";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { useActivities, useActivityCategories } from "@/hooks/useContentApi";
import { useBulkSelection } from "@/hooks/useBulkSelection";
import { adminApi } from "@/services/adminApi";
import type { ActivityResponse } from "@/services/contentApi";
import { PageLoading, PageError } from "@/components/PageState";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { createCsvFilename, downloadCsv } from "@/lib/exportCsv";
import { matchesSearch } from "@/lib/utils";
import { resolveCategoryLabel } from "@/lib/category";
import { groupNumber } from "@/lib/numberFormat";

const AdminActivities = () => {
  const { t, lang } = useI18n();
  const confirmAction = useConfirm();
  const { toast } = useToast();
  const [q, setQ] = useState("");
  const [catId, setCatId] = useState<number | "all">("all");
  const { data: items, loading, error, refetch } = useActivities();
  const { data: categoryMaster } = useActivityCategories(true);

  const list = useMemo(() => items ?? [], [items]);
  const categoriesById = useMemo(
    () => new Map((categoryMaster ?? []).map((c) => [c.id, c])),
    [categoryMaster],
  );
  const filterOptions = useMemo(() => {
    const ids = new Set<number>();
    (categoryMaster ?? []).forEach((c) => ids.add(c.id));
    list.forEach((a) => {
      if (a.categoryId != null) ids.add(a.categoryId);
    });
    return Array.from(ids)
      .map((id) => ({ id, label: resolveCategoryLabel(id, undefined, categoriesById, lang) }))
      .filter((opt) => opt.label)
      .sort((a, b) => a.label.localeCompare(b.label, lang));
  }, [categoryMaster, list, categoriesById, lang]);
  const filtered = useMemo(
    () =>
      list.filter((a) => {
        const matchCat = catId === "all" || a.categoryId === catId;
        if (!matchCat) return false;
        if (!q.trim()) return true;
        return (
          matchesSearch(a.title, q) || matchesSearch(a.category, q) || matchesSearch(a.slug, q)
        );
      }),
    [list, catId, q],
  );

  const handleDelete = async (a: ActivityResponse) => {
    if (!(await confirmAction(t("form.confirmDelete")))) return;
    try {
      await adminApi.deleteActivity(a.id);
      toast({ title: t("form.deleted"), description: a.title });
      refetch();
    } catch {
      toast({ title: t("common.error"), variant: "destructive" });
    }
  };

  const visibleIds = useMemo(() => filtered.map((a) => a.id), [filtered]);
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
    deleteOne: (id) => adminApi.deleteActivity(id),
    onAfter: async () => {
      refetch();
    },
  });
  useEffect(() => {
    clearSelection();
  }, [catId, q, clearSelection]);

  const handleExport = () => {
    downloadCsv({
      filename: createCsvFilename("admin-activities"),
      columns: [
        { header: "ID", value: "id" },
        { header: "Slug", value: "slug" },
        { header: t("activities.col.post"), value: "title" },
        {
          header: t("activities.col.category"),
          value: (row) => resolveCategoryLabel(row.categoryId, row.category, categoriesById, lang),
        },
        { header: t("activities.col.author"), value: (row) => row.author ?? "" },
        { header: t("common.date"), value: "date" },
        { header: "Excerpt", value: "excerpt" },
        {
          header: "Content",
          value: (row) =>
            row.content
              .map((item) => (typeof item === "string" ? item : JSON.stringify(item)))
              .join("\n\n"),
        },
        { header: "Image URL", value: "imageUrl" },
      ],
      rows: filtered,
    });
  };

  return (
    <AdminLayout>
      <div className="space-y-4">
        <header className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <h1 className="text-2xl font-semibold">{t("activities.title")}</h1>
            <p className="text-xs italic text-muted-foreground">
              {groupNumber(filtered.length)} {t("common.showing")}
            </p>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <AdminExportButton onClick={handleExport} disabled={loading || filtered.length === 0} />
            <Button asChild>
              <Link to="/admin/activities/new">
                <Plus className="mr-1.5 h-4 w-4" /> {t("activities.create")}
              </Link>
            </Button>
          </div>
        </header>

        {loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} onRetry={refetch} />
        ) : (
          <>
            <section className="erp-surface flex flex-wrap items-end gap-3 rounded-xl p-3.5">
              <div className="min-w-[220px] flex-1">
                <Label className="text-xs" htmlFor="activities-search">
                  {t("common.search")}
                </Label>
                <div className="relative mt-1">
                  <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                  <Input
                    id="activities-search"
                    value={q}
                    onChange={(e) => setQ(e.target.value)}
                    placeholder={t("activities.searchPlaceholder")}
                    className="h-9 pl-9"
                  />
                </div>
              </div>
              <div className="w-full sm:w-[200px]">
                <Label className="text-xs" htmlFor="activities-category">
                  {t("activities.col.category")}
                </Label>
                <Select
                  value={catId === "all" ? "all" : String(catId)}
                  onValueChange={(v) => setCatId(v === "all" ? "all" : Number(v))}
                >
                  <SelectTrigger id="activities-category" className="mt-1 h-9">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">{t("activities.allCategories")}</SelectItem>
                    {filterOptions.map((opt) => (
                      <SelectItem key={opt.id} value={String(opt.id)}>
                        {opt.label}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
            </section>

            {filtered.length === 0 ? (
              <div className="flex flex-col items-center gap-3 rounded-xl border border-dashed bg-blueprint-grid p-10 text-center text-sm text-muted-foreground">
                <div className="rounded-full bg-card p-3 shadow-xs ring-1 ring-border/70">
                  <Search className="h-5 w-5 text-primary/70" aria-hidden />
                </div>
                <p>{t("activities.empty")}</p>
                <Button asChild size="sm">
                  <Link to="/admin/activities/new">
                    <Plus className="mr-1.5 h-4 w-4" /> {t("activities.create")}
                  </Link>
                </Button>
              </div>
            ) : (
              <div className="space-y-2.5">
                <BulkActionBar
                  selectedCount={selectedIds.size}
                  bulkDeleting={bulkDeleting}
                  onClear={clearSelection}
                  onBulkDelete={() => void handleBulkDelete()}
                />

                {/* Mobile / tablet card view (<lg) */}
                <ul className="grid gap-3 xl:hidden">
                  {filtered.map((a) => {
                    const label = resolveCategoryLabel(
                      a.categoryId,
                      a.category,
                      categoriesById,
                      lang,
                    );
                    return (
                      <li key={a.id} className="erp-surface rounded-xl p-3.5">
                        <div className="flex items-start gap-2">
                          <span onClick={(e) => e.stopPropagation()} className="pt-0.5">
                            <Checkbox
                              checked={selectedIds.has(a.id)}
                              onCheckedChange={(v) => toggleOne(a.id, v === true)}
                              aria-label={`${t("common.selectItem")} · ${a.title}`}
                            />
                          </span>
                          <Link
                            to={`/admin/activities/${a.slug}`}
                            className="flex min-w-0 flex-1 items-start gap-2 hover:opacity-80 transition"
                          >
                            <img
                              loading="lazy"
                              decoding="async"
                              src={a.imageUrl}
                              alt=""
                              className="h-12 w-12 shrink-0 rounded-lg object-cover"
                            />
                            <div className="min-w-0">
                              <h3 className="line-clamp-2 break-words text-sm font-semibold leading-tight">
                                {a.title}
                              </h3>
                              {label && (
                                <Badge
                                  variant="outline"
                                  className="mt-1 whitespace-normal border-border bg-muted font-medium text-foreground"
                                >
                                  {label}
                                </Badge>
                              )}
                            </div>
                          </Link>
                        </div>
                        <dl className="mt-2 grid grid-cols-2 gap-x-3 gap-y-1 text-xs">
                          <dt className="text-muted-foreground">{t("activities.col.author")}</dt>
                          <dd className="font-medium">{a.author ?? "—"}</dd>
                          <dt className="text-muted-foreground">{t("common.date")}</dt>
                          <dd className="font-medium">{a.date}</dd>
                        </dl>
                        <div className="mt-3 flex items-center justify-end gap-1 border-t pt-2">
                          <Button
                            asChild
                            variant="ghost"
                            size="icon"
                            title={t("common.view")}
                            aria-label={t("common.view")}
                          >
                            <Link to={`/admin/activities/${a.slug}`}>
                              <Eye className="h-4 w-4" />
                            </Link>
                          </Button>
                          <Button
                            asChild
                            variant="ghost"
                            size="icon"
                            title={t("common.edit")}
                            aria-label={t("common.edit")}
                          >
                            <Link to={`/admin/activities/${a.slug}/edit`}>
                              <Edit className="h-4 w-4" />
                            </Link>
                          </Button>
                          <Button
                            variant="ghost"
                            size="icon"
                            onClick={() => handleDelete(a)}
                            title={t("common.delete")}
                            aria-label={t("common.delete")}
                            className="text-destructive hover:text-destructive"
                          >
                            <Trash2 className="h-4 w-4" />
                          </Button>
                        </div>
                      </li>
                    );
                  })}
                </ul>

                {/* Desktop table (lg+) */}
                <div
                  role="region"
                  tabIndex={0}
                  aria-label={t("nav.activities")}
                  className="erp-surface hidden overflow-x-auto rounded-xl xl:block"
                >
                  <table className="min-w-[800px] w-full divide-y text-sm">
                    <thead className="border-b bg-slate-50/90 text-[11px] font-semibold uppercase tracking-[0.04em] text-muted-foreground">
                      <tr>
                        <th scope="col" className="w-10 px-3 py-2.5 text-left">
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
                        <th scope="col" className="px-3 py-2.5 text-left">
                          {t("activities.col.post")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-3 py-2.5 text-left">
                          {t("activities.col.category")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-3 py-2.5 text-left">
                          {t("activities.col.author")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-3 py-2.5 text-left">
                          {t("common.date")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-3 py-2.5 text-right">
                          {t("common.actions")}
                        </th>
                      </tr>
                    </thead>
                    <tbody className="divide-y">
                      {filtered.map((a) => (
                        <tr key={a.id} className="group transition-colors hover:bg-muted/40">
                          <td className="px-3 py-3" onClick={(e) => e.stopPropagation()}>
                            <Checkbox
                              checked={selectedIds.has(a.id)}
                              onCheckedChange={(v) => toggleOne(a.id, v === true)}
                              aria-label={`${t("common.selectItem")} · ${a.title}`}
                            />
                          </td>
                          <td className="px-3 py-3">
                            <Link
                              to={`/admin/activities/${a.slug}`}
                              className="flex items-center gap-3 transition hover:text-primary"
                            >
                              <img
                                loading="lazy"
                                decoding="async"
                                src={a.imageUrl}
                                alt=""
                                className="h-12 w-12 shrink-0 rounded-lg border border-border/60 object-cover"
                              />
                              <p className="max-w-md line-clamp-2 font-medium">{a.title}</p>
                            </Link>
                          </td>
                          <td className="whitespace-nowrap px-3 py-3">
                            {(() => {
                              const label = resolveCategoryLabel(
                                a.categoryId,
                                a.category,
                                categoriesById,
                                lang,
                              );
                              return label ? (
                                <Badge
                                  variant="outline"
                                  className="whitespace-nowrap border-teal-500/25 bg-teal-500/8 font-medium text-teal-700"
                                >
                                  {label}
                                </Badge>
                              ) : (
                                <span className="text-xs text-muted-foreground">—</span>
                              );
                            })()}
                          </td>
                          <td className="whitespace-nowrap px-3 py-3 text-xs text-muted-foreground">
                            {a.author ?? "—"}
                          </td>
                          <td className="whitespace-nowrap px-3 py-3 font-mono text-xs tabular-nums text-muted-foreground">
                            {a.date}
                          </td>
                          <td className="whitespace-nowrap px-3 py-3 text-right">
                            <div className="row-actions-reveal inline-flex items-center gap-0.5">
                              <Button
                                asChild
                                variant="ghost"
                                size="icon"
                                title={t("common.view")}
                                aria-label={t("common.view")}
                              >
                                <Link to={`/admin/activities/${a.slug}`}>
                                  <Eye className="h-4 w-4" />
                                </Link>
                              </Button>
                              <Button
                                asChild
                                variant="ghost"
                                size="icon"
                                title={t("common.edit")}
                                aria-label={t("common.edit")}
                              >
                                <Link to={`/admin/activities/${a.slug}/edit`}>
                                  <Edit className="h-4 w-4" />
                                </Link>
                              </Button>
                              <Button
                                variant="ghost"
                                size="icon"
                                onClick={() => handleDelete(a)}
                                title={t("common.delete")}
                                aria-label={t("common.delete")}
                                className="text-destructive hover:text-destructive"
                              >
                                <Trash2 className="h-4 w-4" />
                              </Button>
                            </div>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>
            )}
          </>
        )}
      </div>
      <Outlet context={{ onSaved: refetch }} />
    </AdminLayout>
  );
};

export default AdminActivities;
