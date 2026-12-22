import { formatContentDate } from "@/lib/contentDate";
import ProjectCard from "@/components/ProjectCard";
import { Link, useNavigate } from "react-router-dom";
import { useEffect, useMemo, useState } from "react";
import { ArrowRight, ArrowUpRight, Search, ChevronLeft, ChevronRight } from "lucide-react";
import { resolveCategoryLabel } from "@/lib/category";
import Layout from "@/components/layout/Layout";
import { useI18n } from "@/lib/i18n";
import {
  useActivities,
  useProjects,
  useProjectCategories,
  useSlideshow,
} from "@/hooks/useContentApi";

const isVideoUrl = (url: string) => /\.(mp4|webm|mov|m4v)(\?|#|$)/i.test(url);

const Index = () => {
  const { t, lang } = useI18n();
  const navigate = useNavigate();
  const [projectSearch, setProjectSearch] = useState({ category: "", scale: "", location: "" });
  const { data: categoryList } = useProjectCategories();
  const [slide, setSlide] = useState(0);
  const { data: projectsData } = useProjects();
  const { data: activitiesData } = useActivities();
  const { data: slideshowData } = useSlideshow();

  const projects = useMemo(() => projectsData ?? [], [projectsData]);
  const activities = useMemo(() => activitiesData ?? [], [activitiesData]);
  const slides = useMemo(() => slideshowData ?? [], [slideshowData]);

  const heroSlides = useMemo(() => {
    if (slides.length > 0) return slides;
    // Fallback: derive from projects/activities if no slideshow data
    const projectImages = projects.slice(0, 4).map((p) => ({
      imageUrl: p.imageUrl,
      title: p.name,
      subtitle: p.description || p.location,
      linkUrl: `/projects/${p.slug}`,
      linkText: undefined as string | undefined,
    }));
    const activityImages = activities.slice(0, 2).map((a) => ({
      imageUrl: a.imageUrl,
      title: a.title,
      subtitle: a.excerpt,
      linkUrl: `/activities/${a.slug}`,
      linkText: undefined as string | undefined,
    }));
    const merged = [...projectImages, ...activityImages].filter((s) => s.imageUrl);
    return merged.length > 0
      ? merged
      : [
          {
            imageUrl: "/images/projects/project-bma.jpg",
            title: "",
            subtitle: undefined,
            linkUrl: undefined,
            linkText: undefined,
          },
        ];
  }, [slides, projects, activities]);

  const slideCount = heroSlides.length;

  const goTo = (i: number) => setSlide((i + slideCount) % slideCount);
  const next = () => goTo(slide + 1);
  const prev = () => goTo(slide - 1);

  useEffect(() => {
    if (slide >= slideCount) setSlide(0);
  }, [slide, slideCount]);

  const ongoingProjects = projects.filter((p) => p.status === "ongoing").slice(0, 4);
  const completedProjects = projects.filter((p) => p.status === "completed").slice(0, 4);
  const recentActivities = useMemo(
    () =>
      activities.slice(0, 2).map((a) => ({
        slug: a.slug,
        img: a.imageUrl,
        date: a.date,
        cat: a.category,
        title: a.title,
        desc: a.excerpt,
      })),
    [activities],
  );

  const ctaBgImage =
    (recentActivities[0]?.img && !isVideoUrl(recentActivities[0].img)
      ? recentActivities[0].img
      : undefined) ||
    heroSlides.find((s) => !isVideoUrl(s.imageUrl))?.imageUrl ||
    "/images/projects/project-bma.jpg";

  const currentSlide = heroSlides[slide] ?? heroSlides[0];

  return (
    <Layout>
      {/* HERO */}
      <section className="relative bg-surface-dark w-full overflow-hidden">
        {isVideoUrl(currentSlide.imageUrl) ? (
          <video
            key={currentSlide.imageUrl}
            src={currentSlide.imageUrl}
            muted
            playsInline
            controls
            preload="metadata"
            className="absolute inset-0 h-full w-full object-cover"
          />
        ) : (
          <img
            src={currentSlide.imageUrl}
            alt=""
            className="absolute inset-0 h-full w-full object-cover"
          />
        )}
        <div className="pointer-events-none absolute inset-0 bg-gradient-to-r from-surface-dark/95 via-surface-dark/75 to-surface-dark/40" />

        <div className="relative z-10 pointer-events-none [&_button]:pointer-events-auto [&_a]:pointer-events-auto [&_form]:pointer-events-auto min-h-[85svh] flex flex-col justify-center pt-32 pb-16">
          <div className="container-custom w-full">
            <div className="max-w-4xl">
              {slideCount > 1 && (
                <div className="mb-6 flex items-center gap-2 text-white">
                  <button
                    onClick={prev}
                    aria-label={t("home.hero.prevAlt")}
                    className="grid size-11 place-items-center rounded-lg border border-white/50 hover:bg-white/20"
                  >
                    <ChevronLeft />
                  </button>
                  <span
                    className="min-w-16 text-center font-mono text-sm tabular-nums"
                    aria-live="polite"
                  >
                    {slide + 1} / {slideCount}
                  </span>
                  <button
                    onClick={next}
                    aria-label={t("home.hero.nextAlt")}
                    className="grid size-11 place-items-center rounded-lg border border-white/50 hover:bg-white/20"
                  >
                    <ChevronRight />
                  </button>
                </div>
              )}
              {currentSlide?.title ? (
                <>
                  <h1 className="font-display text-4xl md:text-6xl lg:text-7xl font-extrabold text-white leading-tight tracking-tight text-balance">
                    {currentSlide.title}
                  </h1>
                  {currentSlide.subtitle && (
                    <p className="mt-8 text-lg md:text-xl text-white max-w-2xl leading-relaxed">
                      {currentSlide.subtitle}
                    </p>
                  )}
                  <div className="mt-6 md:mt-10 flex flex-wrap gap-3">
                    {currentSlide.linkUrl ? (
                      <Link
                        to={currentSlide.linkUrl}
                        className="btn-pill btn-gradient text-white px-4 md:px-8 py-3 text-sm"
                      >
                        {currentSlide.linkText || t("home.hero.cta1")}
                        <ArrowRight className="w-4 h-4" />
                      </Link>
                    ) : (
                      <Link
                        to="/projects"
                        className="btn-pill btn-gradient text-white px-4 md:px-8 py-3 text-sm"
                      >
                        {t("home.hero.cta1")}
                        <ArrowRight className="w-4 h-4" />
                      </Link>
                    )}
                    <Link
                      to="/contact"
                      className="btn-pill bg-transparent border border-white/25 text-white px-4 md:px-8 py-3 text-sm hover:bg-card hover:text-foreground transition-all"
                    >
                      {t("home.hero.cta2")}
                    </Link>
                  </div>
                </>
              ) : (
                <>
                  <h1 className="font-display text-4xl md:text-6xl lg:text-7xl font-extrabold text-white leading-tight tracking-tight text-balance">
                    {t("home.hero.title1")}
                    <br />
                    <span className="text-inherit">{t("home.hero.title2")}</span>
                    <br />
                    {t("home.hero.title3")}
                  </h1>
                  <p className="mt-8 text-lg md:text-xl text-white max-w-2xl leading-relaxed">
                    {t("home.hero.desc")}
                  </p>
                  <div className="mt-6 md:mt-10 flex flex-wrap gap-3">
                    <Link
                      to="/projects"
                      className="btn-pill btn-gradient text-white px-4 md:px-8 py-3 text-sm"
                    >
                      {t("home.hero.cta1")}
                      <ArrowRight className="w-4 h-4" />
                    </Link>
                    <Link
                      to="/contact"
                      className="btn-pill bg-transparent border border-white/25 text-white px-4 md:px-8 py-3 text-sm hover:bg-card hover:text-foreground transition-all"
                    >
                      {t("home.hero.cta2")}
                    </Link>
                  </div>
                </>
              )}
            </div>

            <div className="mt-8 md:mt-12 max-w-5xl">
              <form
                onSubmit={(event) => {
                  event.preventDefault();
                  const params = new URLSearchParams();
                  Object.entries(projectSearch).forEach(([key, value]) => {
                    if (value) params.set(key, value);
                  });
                  navigate("/projects?" + params.toString());
                }}
                className="bg-card rounded-xl p-3 grid gap-2 md:divide-x divide-border md:grid-cols-[1fr_1fr_1fr_auto]"
              >
                <label className="min-w-0 px-3 py-2 text-xs font-bold text-foreground">
                  <span>{t("home.search.type")}</span>
                  <select
                    className="mt-1 w-full bg-transparent text-sm font-normal"
                    value={projectSearch.category}
                    onChange={(event) =>
                      setProjectSearch((current) => ({ ...current, category: event.target.value }))
                    }
                  >
                    <option value="">{t("home.search.typeAll")}</option>
                    {(categoryList ?? []).map((category) => (
                      <option key={category.id} value={category.id}>
                        {resolveCategoryLabel(
                          category.id,
                          category.name,
                          new Map((categoryList ?? []).map((c) => [c.id, c])),
                          lang,
                        )}
                      </option>
                    ))}
                  </select>
                </label>
                <label className="min-w-0 px-3 py-2 text-xs font-bold text-foreground">
                  <span>{t("home.search.scale")}</span>
                  <select
                    className="mt-1 w-full bg-transparent text-sm font-normal"
                    value={projectSearch.scale}
                    onChange={(event) =>
                      setProjectSearch((current) => ({ ...current, scale: event.target.value }))
                    }
                  >
                    <option value="">{t("home.search.scaleAll")}</option>
                    {Array.from(new Set(projects.map((p) => p.scale).filter(Boolean))).map(
                      (value) => (
                        <option key={value} value={value}>
                          {value}
                        </option>
                      ),
                    )}
                  </select>
                </label>
                <label className="min-w-0 px-3 py-2 text-xs font-bold text-foreground">
                  <span>{t("home.search.location")}</span>
                  <select
                    className="mt-1 w-full bg-transparent text-sm font-normal"
                    value={projectSearch.location}
                    onChange={(event) =>
                      setProjectSearch((current) => ({ ...current, location: event.target.value }))
                    }
                  >
                    <option value="">{t("home.search.locationAll")}</option>
                    {Array.from(new Set(projects.map((p) => p.location).filter(Boolean))).map(
                      (value) => (
                        <option key={value} value={value}>
                          {value}
                        </option>
                      ),
                    )}
                  </select>
                </label>
                <button
                  type="submit"
                  aria-label={t("home.search.button")}
                  className="btn-gradient text-white h-12 px-5 rounded-lg self-center flex items-center justify-center gap-2"
                >
                  <Search className="w-5 h-5" />
                  <span className="font-medium text-sm">{t("home.search.button")}</span>
                </button>
              </form>
            </div>
          </div>
        </div>
      </section>

      {/* INTRO */}
      <section className="py-20 lg:py-28 bg-surface">
        <div className="container-custom">
          <div className="grid grid-cols-1 lg:grid-cols-12 gap-12 lg:gap-20 items-start">
            <div className="lg:col-span-5">
              <p className="eyebrow text-primary mb-6">{t("home.intro.eyebrow")}</p>
              <h2 className="font-display text-4xl md:text-5xl lg:text-6xl font-extrabold leading-[1.05] tracking-tight text-balance">
                {t("home.intro.titleA")}{" "}
                <span className="text-inherit">{t("home.intro.titleB")}</span>.
              </h2>
            </div>
            <div className="lg:col-span-7 lg:pt-4">
              <p className="text-lg lg:text-xl text-foreground/85 leading-relaxed mb-6 font-medium">
                {t("home.intro.p1")}
              </p>
              <p className="text-base text-muted-foreground leading-relaxed mb-10">
                {t("home.intro.p2")}
              </p>
              <Link to="/profile" className="btn-pill btn-gradient text-white px-7 py-3.5 text-sm">
                {t("home.intro.cta")}
                <ArrowUpRight className="w-4 h-4" />
              </Link>
            </div>
          </div>
        </div>
      </section>

      {/* ONGOING PROJECTS */}
      {ongoingProjects.length > 0 && (
        <section className="py-20 lg:py-28 bg-background">
          <div className="container-custom">
            <div className="flex flex-col md:flex-row md:items-end justify-between gap-8 mb-14">
              <div className="max-w-2xl">
                <p className="eyebrow text-primary mb-6">{t("home.ongoing.eyebrow")}</p>
                <h2 className="font-display text-4xl md:text-5xl lg:text-6xl font-extrabold leading-[1.05] tracking-tight text-balance">
                  {t("home.ongoing.titleA")}
                  <br />
                  {t("home.ongoing.titleB")}{" "}
                  <span className="text-inherit">{t("home.ongoing.titleC")}</span>
                  {t("home.ongoing.titleEnd")}
                </h2>
              </div>
              <Link
                to="/projects?status=ongoing"
                className="btn-pill bg-secondary hover:bg-foreground hover:text-background border border-border px-6 py-3 text-xs uppercase tracking-wider self-start md:self-end"
              >
                {t("common.viewAll")}
                <ArrowUpRight className="w-4 h-4" />
              </Link>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-2 gap-6 lg:gap-8">
              {ongoingProjects.map((p) => (
                <ProjectCard key={p.id} project={p} category={p.category} />
              ))}
            </div>
          </div>
        </section>
      )}

      {/* COMPLETED PROJECTS */}
      {completedProjects.length > 0 && (
        <section className="py-20 lg:py-28 bg-surface">
          <div className="container-custom">
            <div className="flex flex-col md:flex-row md:items-end justify-between gap-8 mb-14">
              <div className="max-w-2xl">
                <p className="eyebrow text-primary mb-6">{t("home.completed.eyebrow")}</p>
                <h2 className="font-display text-4xl md:text-5xl lg:text-6xl font-extrabold leading-[1.05] tracking-tight text-balance">
                  {t("home.completed.titleA")}
                  <br />
                  <span className="text-inherit">{t("home.completed.titleB")}</span>.
                </h2>
              </div>
              <Link
                to="/projects?status=completed"
                className="btn-pill bg-card hover:bg-foreground hover:text-background border border-border px-6 py-3 text-xs uppercase tracking-wider self-start md:self-end"
              >
                {t("common.viewAll")}
                <ArrowUpRight className="w-4 h-4" />
              </Link>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-5 lg:gap-6">
              {completedProjects.map((p) => (
                <ProjectCard key={p.id} project={p} category={p.category} />
              ))}
            </div>
          </div>
        </section>
      )}

      {/* SERVICE BIG CTA */}
      <section className="relative py-24 lg:py-36 bg-surface-dark text-surface-dark-foreground overflow-hidden">
        <div className="absolute inset-0 opacity-25">
          <img src={ctaBgImage} alt="" className="w-full h-full object-cover" loading="lazy" />
          <div className="absolute inset-0 bg-gradient-to-r from-surface-dark via-surface-dark/95 to-surface-dark/40" />
        </div>

        <div className="relative container-custom">
          <div className="max-w-3xl">
            <p className="eyebrow text-primary-glow mb-6">{t("home.cta.eyebrow")}</p>
            <h2 className="font-display text-4xl md:text-5xl lg:text-6xl font-extrabold leading-[1.05] mb-8 text-balance">
              {t("home.cta.titleA")}
              <br />
              <span className="text-inherit">{t("home.cta.titleB")}</span>
            </h2>
            <p className="text-lg text-white/75 leading-relaxed max-w-2xl mb-10">
              {t("home.cta.body")}
            </p>
            <Link
              to="/services"
              className="btn-pill btn-gradient text-white px-4 md:px-8 py-3 text-sm"
            >
              {t("home.cta.button")}
              <ArrowRight className="w-4 h-4" />
            </Link>
          </div>
        </div>
      </section>

      {/* ACTIVITIES */}
      {recentActivities.length > 0 && (
        <section className="py-20 lg:py-28 bg-background">
          <div className="container-custom">
            <div className="flex flex-col md:flex-row md:items-end justify-between gap-8 mb-14">
              <div className="max-w-2xl">
                <p className="eyebrow text-primary mb-6">{t("home.activities.eyebrow")}</p>
                <h2 className="font-display text-4xl md:text-5xl font-extrabold leading-[1.05] text-balance">
                  {t("home.activities.titleA")}
                  <br />
                  <span className="text-inherit">{t("home.activities.titleB")}</span>.
                </h2>
              </div>
              <Link
                to="/activities"
                className="btn-pill bg-secondary hover:bg-foreground hover:text-background border border-border px-6 py-3 text-xs uppercase tracking-wider self-start md:self-end"
              >
                {t("home.activities.viewAll")}
                <ArrowUpRight className="w-4 h-4" />
              </Link>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-2 gap-6 lg:gap-8">
              {recentActivities.map((it) => (
                <Link
                  to={`/activities/${it.slug}`}
                  key={it.slug}
                  className="group cursor-pointer card-hover bg-card rounded-xl overflow-hidden border border-border"
                >
                  <div className="image-zoom relative aspect-[4/3] overflow-hidden bg-muted">
                    <img
                      src={it.img}
                      alt=""
                      loading="lazy"
                      className="w-full h-full object-cover"
                    />
                    <div className="absolute top-5 left-5 chip chip-orange bg-card/95 backdrop-blur">
                      {it.cat}
                    </div>
                  </div>
                  <div className="p-7">
                    <p className="text-xs uppercase tracking-wider text-muted-foreground font-bold mb-3">
                      {formatContentDate(it.date ?? "")}
                    </p>
                    <h3 className="font-display text-xl lg:text-2xl font-extrabold mb-3 group-hover:text-primary transition-colors text-balance leading-tight">
                      {it.title}
                    </h3>
                    <p className="text-muted-foreground line-clamp-2">{it.desc}</p>
                  </div>
                </Link>
              ))}
            </div>
          </div>
        </section>
      )}

      {/* PARTNER STRIP */}
      <section className="py-16 bg-surface">
        <div className="container-custom">
          <div className="grid grid-cols-1 md:grid-cols-3 gap-10 items-center text-center md:text-left">
            <div>
              <p className="eyebrow text-primary mb-3 justify-center md:justify-start">
                {t("home.partner.strategicEyebrow")}
              </p>
              <h3 className="font-display text-2xl font-extrabold">
                {t("home.partner.strategicName")}
              </h3>
              <p className="text-sm text-muted-foreground mt-2">
                {t("home.partner.strategicDesc")}
              </p>
            </div>
            <div className="text-center">
              <div className="inline-flex flex-col items-center px-8 py-6 rounded-xl bg-card shadow-soft border border-border">
                <div className="font-display text-2xl font-extrabold tracking-tight">
                  QUACERT × JAS-ANZ
                </div>
                <p className="text-xs uppercase tracking-[0.2em] text-muted-foreground mt-2 font-bold">
                  ISO 9001 : 2015
                </p>
              </div>
            </div>
            <div className="md:text-right">
              <p className="eyebrow text-primary mb-3 justify-center md:justify-end">
                {t("home.partner.brandEyebrow")}
              </p>
              <h3 className="font-display text-2xl font-extrabold">
                {t("home.partner.brandName")}
              </h3>
              <p className="text-sm text-muted-foreground mt-2">{t("home.partner.brandDesc")}</p>
            </div>
          </div>
        </div>
      </section>
    </Layout>
  );
};

export default Index;
