import ProjectCard from "@/components/ProjectCard";
import { useEffect, useMemo, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Search } from "lucide-react";
import Layout from "@/components/layout/Layout";
import PageHeader from "@/components/PageHeader";
import { cn } from "@/lib/utils";
import { useI18n } from "@/lib/i18n";
import { useProjects, useProjectCategories } from "@/hooks/useContentApi";
import { resolveCategoryLabel } from "@/lib/category";
import { PageLoading, PageError, PageEmpty, PageNoMatches } from "@/components/PageState";

const filterIds = ["all", "ongoing", "completed"] as const;
type FilterId = (typeof filterIds)[number];

const Projects = () => {
  const { t, lang } = useI18n();
  const { data: projects, loading, error, refetch } = useProjects();
  const { data: categoryList } = useProjectCategories();
  const categoriesById = useMemo(
    () => new Map((categoryList ?? []).map((c) => [c.id, c])),
    [categoryList],
  );
  const [searchParams, setSearchParams] = useSearchParams();
  const initial = (searchParams.get("status") as FilterId) || "all";
  const [filter, setFilter] = useState<FilterId>(filterIds.includes(initial) ? initial : "all");
  const [q, setQ] = useState("");

  const filters: { id: FilterId; label: string }[] = [
    { id: "all", label: t("projectsPage.filter.all") },
    { id: "ongoing", label: t("projectsPage.filter.ongoing") },
    { id: "completed", label: t("projectsPage.filter.completed") },
  ];

  useEffect(() => {
    const param = searchParams.get("status") as FilterId | null;
    setFilter(param && filterIds.includes(param) ? param : "all");
  }, [searchParams]);

  const updateFilter = (id: FilterId) => {
    setFilter(id);
    if (id === "all") {
      searchParams.delete("status");
    } else {
      searchParams.set("status", id);
    }
    setSearchParams(searchParams, { replace: true });
  };

  const filtered = useMemo(
    () =>
      (projects ?? []).filter((p) => {
        const matchStatus = filter === "all" || p.status === filter;
        const matchQ =
          !q ||
          p.name.toLowerCase().includes(q.toLowerCase()) ||
          p.client?.toLowerCase().includes(q.toLowerCase()) ||
          p.location?.toLowerCase().includes(q.toLowerCase());
        const category = searchParams.get("category");
        const scale = searchParams.get("scale");
        const location = searchParams.get("location");
        return (
          matchStatus &&
          matchQ &&
          (!category || String(p.categoryId) === category) &&
          (!scale || p.scale === scale) &&
          (!location || p.location === location)
        );
      }),
    [projects, filter, q, searchParams],
  );

  return (
    <Layout>
      <PageHeader title={t("projectsPage.title")} description={t("projectsPage.desc")} />

      {/* Filter bar */}
      <section className="py-5 bg-background border-b border-border">
        <div className="container-custom">
          <div className="mb-4 flex flex-wrap gap-2 empty:hidden">
            {["category", "scale", "location"]
              .filter((key) => searchParams.has(key))
              .map((key) => (
                <button
                  key={key}
                  className="rounded-full border px-3 py-2 text-sm"
                  onClick={() => {
                    const next = new URLSearchParams(searchParams);
                    next.delete(key);
                    setSearchParams(next);
                  }}
                >
                  {key === "category"
                    ? resolveCategoryLabel(Number(searchParams.get(key)), "", categoriesById, lang)
                    : searchParams.get(key)}{" "}
                  <span className="sr-only">{t("common.clearSearch")}</span>
                  <span aria-hidden="true">×</span>
                </button>
              ))}
          </div>
          <div className="flex flex-col lg:flex-row lg:items-center justify-between gap-5">
            <div className="flex flex-wrap gap-2">
              {filters.map((f) => (
                <button
                  key={f.id}
                  aria-pressed={filter === f.id}
                  onClick={() => updateFilter(f.id)}
                  className={cn(
                    "public-filter",
                    filter === f.id
                      ? "border-primary text-primary bg-brand-soft"
                      : "border-transparent text-muted-foreground hover:text-foreground hover:bg-muted",
                  )}
                >
                  {f.label}
                </button>
              ))}
            </div>
            <div className="flex items-center gap-2 bg-card rounded-lg px-3 min-h-11 w-full lg:w-80 shrink-0 border border-input focus-within:ring-2 focus-within:ring-ring">
              <Search className="w-4 h-4 text-muted-foreground shrink-0" />
              <input
                aria-label={t("projectsPage.searchPh")}
                type="search"
                value={q}
                onChange={(e) => setQ(e.target.value)}
                placeholder={t("projectsPage.searchPh")}
                className="min-w-0 bg-transparent text-base md:text-sm focus:outline-none flex-1 placeholder:text-muted-foreground"
              />
            </div>
          </div>
        </div>
      </section>

      {/* Grid */}
      <section className="py-8 lg:py-12 bg-background">
        <div className="container-custom">
          {loading ? (
            <PageLoading />
          ) : error ? (
            <PageError message={error} onRetry={refetch} />
          ) : filtered.length === 0 &&
            (q ||
              filter !== "all" ||
              ["category", "location", "scale"].some((key) => searchParams.has(key))) ? (
            <PageNoMatches
              onClear={() => {
                setQ("");
                const next = new URLSearchParams(searchParams);
                for (const key of ["category", "location", "scale", "status"]) next.delete(key);
                setSearchParams(next, { replace: true });
              }}
            />
          ) : filtered.length === 0 ? (
            <PageEmpty message={t("projectsPage.empty")} />
          ) : (
            <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-6 lg:gap-8">
              {filtered.map((p) => (
                <ProjectCard
                  key={p.id}
                  project={p}
                  showStatus
                  category={resolveCategoryLabel(p.categoryId, p.category, categoriesById, lang)}
                />
              ))}
            </div>
          )}
        </div>
      </section>
    </Layout>
  );
};

export default Projects;
