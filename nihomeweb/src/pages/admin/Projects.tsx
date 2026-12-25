import { useEffect, useMemo, useState } from "react";
import { StatusPill } from "@/components/admin/StatusPill";
import { Link, Outlet } from "react-router-dom";
import { Plus, Edit, Trash2, Eye, Search } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { ListPanelFrame, ListTabs, PageHeader } from "@/components/admin/ListLayout";
import { RecordName, RegisterTable } from "@/components/admin/RegisterTable";
import { useI18n } from "@/lib/i18n";
import { useConfirm } from "@/components/ui/confirmation";
import { useToast } from "@/hooks/use-toast";
import { useProjects, useProjectCategories } from "@/hooks/useContentApi";
import { useBulkSelection } from "@/hooks/useBulkSelection";
import { adminApi } from "@/services/adminApi";
import type { ProjectResponse } from "@/services/contentApi";
import { PageEmpty, PageLoading, PageError } from "@/components/PageState";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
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

const AdminProjects = () => {
  const { t, lang } = useI18n();
  const confirmAction = useConfirm();
  const { toast } = useToast();
  const [tab, setTab] = useState<"all" | "ongoing" | "completed">("all");
  const [catId, setCatId] = useState<number | "all">("all");
  const [q, setQ] = useState("");
  const { data: items, loading, error, refetch } = useProjects();
  const { data: categoryMaster } = useProjectCategories(true);

  const list = useMemo(() => items ?? [], [items]);
  const categoriesById = useMemo(
    () => new Map((categoryMaster ?? []).map((c) => [c.id, c])),
    [categoryMaster],
  );
  const categoryOptions = useMemo(() => {
    const ids = new Set<number>();
    (categoryMaster ?? []).forEach((c) => ids.add(c.id));
    list.forEach((p) => {
      if (p.categoryId != null) ids.add(p.categoryId);
    });
    return Array.from(ids)
      .map((id) => ({ id, label: resolveCategoryLabel(id, undefined, categoriesById, lang) }))
      .filter((opt) => opt.label)
      .sort((a, b) => a.label.localeCompare(b.label, lang));
  }, [categoryMaster, list, categoriesById, lang]);
  const matching = useMemo(() => {
    return list.filter((p) => {
      if (catId !== "all" && p.categoryId !== catId) return false;
      if (!q.trim()) return true;
      return (
        matchesSearch(p.name, q) ||
        matchesSearch(p.slug, q) ||
        matchesSearch(p.location, q) ||
        matchesSearch(p.client, q) ||
        matchesSearch(p.category, q)
      );
    });
  }, [list, catId, q]);
  const filtered = useMemo(
    () => (tab === "all" ? matching : matching.filter((p) => p.status === tab)),
    [matching, tab],
  );

  const handleDelete = async (p: ProjectResponse) => {
    if (!(await confirmAction(t("form.confirmDelete")))) return;
    try {
      await adminApi.deleteProject(p.id);
      toast({ title: t("form.deleted"), description: p.name });
      refetch();
    } catch {
      toast({ title: t("common.error"), variant: "destructive" });
    }
  };

  const visibleIds = useMemo(() => filtered.map((p) => p.id), [filtered]);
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
    deleteOne: (id) => adminApi.deleteProject(id),
    onAfter: async () => {
      refetch();
    },
  });
  useEffect(() => {
    clearSelection();
  }, [tab, catId, q, clearSelection]);

  const handleExport = () => {
    downloadCsv({
      filename: createCsvFilename("admin-projects"),
      columns: [
        { header: "ID", value: "id" },
        { header: "Slug", value: "slug" },
        { header: t("proj.field.name"), value: "name" },
        { header: "Client", value: "client" },
        { header: "Location", value: "location" },
        { header: t("proj.scale"), value: "scale" },
        { header: "Scope", value: "scope" },
        {
          header: t("common.status"),
          value: (row) => (row.status === "ongoing" ? t("proj.ongoing") : t("proj.completed")),
        },
        { header: "Year", value: (row) => row.year ?? "" },
        {
          header: "Category",
          value: (row) => resolveCategoryLabel(row.categoryId, row.category, categoriesById, lang),
        },
        { header: "Description", value: (row) => row.description ?? "" },
        { header: "Challenges", value: (row) => row.challenges ?? [] },
        { header: "Solutions", value: (row) => row.solutions ?? [] },
        {
          header: "Highlights",
          value: (row) =>
            row.highlights?.map((item) => `${item.label}: ${item.value}`).join("; ") ?? "",
        },
        { header: "Image URL", value: "imageUrl" },
        { header: "Gallery", value: (row) => row.gallery ?? [] },
      ],
      rows: filtered,
    });
  };

  return (
    <AdminLayout>
      <div className="space-y-4">
        <PageHeader
          title={t("nav.websiteProjects")}
          count={filtered.length}
          actions={
            <>
              <AdminExportButton
                onClick={handleExport}
                disabled={loading || filtered.length === 0}
              />
              <Button asChild>
                <Link to="/admin/projects/new">
                  <Plus className="mr-1.5 h-4 w-4" /> {t("proj.add")}
                </Link>
              </Button>
            </>
          }
        />

        {loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} onRetry={refetch} />
        ) : (
          <ListPanelFrame
            views={
              <ListTabs<typeof tab>
                label={t("common.status")}
                value={tab}
                onChange={setTab}
                tabs={(["all", "ongoing", "completed"] as const).map((value) => ({
                  value,
                  label: t(value === "all" ? "common.all" : `proj.${value}`),
                  count:
                    value === "all"
                      ? matching.length
                      : matching.filter((p) => p.status === value).length,
                }))}
              />
            }
            toolbar={
              <>
                <div className="relative min-w-0 flex-1 basis-56 sm:max-w-md">
                  <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                  <Input
                    id="projects-search"
                    aria-label={t("common.search")}
                    value={q}
                    onChange={(e) => setQ(e.target.value)}
                    placeholder={t("proj.searchPlaceholder")}
                    className="h-9 pl-9"
                  />
                </div>
                <Select
                  value={catId === "all" ? "all" : String(catId)}
                  onValueChange={(v) => setCatId(v === "all" ? "all" : Number(v))}
                >
                  <SelectTrigger
                    id="projects-category"
                    aria-label={t("activities.col.category")}
                    className="h-9 w-full bg-card sm:w-56"
                  >
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">{t("activities.allCategories")}</SelectItem>
                    {categoryOptions.map((opt) => (
                      <SelectItem key={opt.id} value={String(opt.id)}>
                        {opt.label}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </>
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
            {filtered.length === 0 ? (
              <div className="p-3">
                <PageEmpty
                  message={t("common.noData")}
                  action={
                    <Button asChild size="sm" variant="outline">
                      <Link to="/admin/projects/new">
                        <Plus className="mr-1.5 h-4 w-4" /> {t("proj.add")}
                      </Link>
                    </Button>
                  }
                />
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
                  label={t("nav.websiteProjects")}
                  rows={filtered}
                  emptyMessage={t("common.noData")}
                  columns={[
                    {
                      header: t("proj.field.name"),
                      cell: (p) => (
                        <div className="flex items-start gap-3">
                          <Checkbox
                            className="mt-1 shrink-0"
                            checked={selectedIds.has(p.id)}
                            onCheckedChange={(v) => toggleOne(p.id, v === true)}
                            aria-label={`${t("common.selectItem")} · ${p.name}`}
                          />
                          <img
                            loading="lazy"
                            decoding="async"
                            src={p.imageUrl}
                            alt=""
                            className="h-14 w-20 shrink-0 rounded-lg border border-border/60 object-cover"
                          />
                          <div className="min-w-0">
                            <RecordName
                              title={
                                <Link
                                  to={`/admin/projects/${p.slug}`}
                                  className="hover:text-primary"
                                >
                                  {p.name}
                                </Link>
                              }
                              meta={[
                                resolveCategoryLabel(
                                  p.categoryId,
                                  p.category,
                                  categoriesById,
                                  lang,
                                ),
                                p.location,
                                p.scale ? `${t("proj.scale")}: ${p.scale}` : null,
                              ]}
                            />
                          </div>
                        </div>
                      ),
                    },
                    {
                      header: t("common.status"),
                      className: "w-44",
                      cell: (p) => (
                        <StatusPill tone={p.status === "ongoing" ? "warning" : "success"}>
                          {t(`proj.${p.status}`)}
                        </StatusPill>
                      ),
                    },
                    {
                      header: t("common.actions"),
                      className: "w-36 text-right",
                      cell: (p) => (
                        <div className="flex items-center gap-0.5 md:justify-end">
                          <Button asChild variant="ghost" size="icon" title={t("common.view")}>
                            <Link
                              to={`/admin/projects/${p.slug}`}
                              aria-label={`${t("common.view")} · ${p.name}`}
                            >
                              <Eye className="h-4 w-4" />
                            </Link>
                          </Button>
                          <Button asChild variant="ghost" size="icon" title={t("common.edit")}>
                            <Link
                              to={`/admin/projects/${p.slug}/edit`}
                              aria-label={`${t("common.edit")} · ${p.name}`}
                            >
                              <Edit className="h-4 w-4" />
                            </Link>
                          </Button>
                          <Button
                            variant="ghost"
                            size="icon"
                            onClick={() => handleDelete(p)}
                            title={t("common.delete")}
                            aria-label={`${t("common.delete")} · ${p.name}`}
                            className="text-destructive hover:text-destructive"
                          >
                            <Trash2 className="h-4 w-4" />
                          </Button>
                        </div>
                      ),
                    },
                  ]}
                />
              </>
            )}
          </ListPanelFrame>
        )}
      </div>
      <Outlet context={{ onSaved: refetch }} />
    </AdminLayout>
  );
};

export default AdminProjects;
