import { Link } from "react-router-dom";
import { useI18n } from "@/lib/i18n";
import { formatNumber } from "@/lib/displaySettings";
import { cn } from "@/lib/utils";
import type { ProjectConstructionKind } from "@/services/admin/types/operationalProjects";

export interface ProjectSite {
  siteAddress?: string | null;
  constructionKind?: ProjectConstructionKind | null;
  businessSectorCode?: string | null;
  /** The sector's name in the reader's language, sent with the project. */
  businessSectorName?: string | null;
  siteAreaM2?: number | null;
}

/**
 * Where and what NICON builds (feedback rows 25 and 27): address, new build or renovation,
 * business sector and area, read from the project. Says which details are still missing and,
 * when given, links to the project to add them.
 */
export function ProjectSiteDetails({
  site,
  projectHref,
  openInNewTab = false,
  className,
  compact = false,
  testId = "project-site",
}: {
  site: ProjectSite;
  projectHref?: string;
  /** Inside an unsaved form: the project opens in a new tab so the draft is kept. */
  openInNewTab?: boolean;
  className?: string;
  /** Two columns at most, for narrow places such as a dialog. */
  compact?: boolean;
  testId?: string;
}) {
  const { t } = useI18n();
  // The server names the sector in the reader's language by the same rule as every
  // master-data list, so the card agrees with the pickers.
  const sector = site.businessSectorCode ? site.businessSectorName || site.businessSectorCode : "";
  const fields = [
    { key: "siteAddress", value: site.siteAddress ?? "" },
    {
      key: "constructionKind",
      value: site.constructionKind
        ? t(`operationalProjects.constructionKind.${site.constructionKind}`)
        : "",
    },
    { key: "businessSector", value: sector },
    {
      key: "siteArea",
      value: site.siteAreaM2 != null ? `${formatNumber(site.siteAreaM2)} m²` : "",
    },
  ];
  const missing = fields
    .filter((field) => !field.value)
    .map((field) => t(`operationalProjects.field.${field.key}`))
    .join(", ");
  return (
    <section
      className={cn("erp-surface rounded-xl border bg-card p-5", className)}
      data-testid={testId}
    >
      <h2 className="mb-3 text-xs font-semibold uppercase tracking-[0.06em] text-muted-foreground">
        {t("operationalProjects.site.title")}
      </h2>
      <dl className={cn("grid gap-2.5 text-sm sm:grid-cols-2", !compact && "lg:grid-cols-4")}>
        {fields.map((field) => (
          <div
            key={field.key}
            className="min-w-0 rounded-lg border border-border/60 bg-workspace/40 px-3 py-2"
          >
            <dt className="text-[11px] font-medium uppercase tracking-[0.04em] text-muted-foreground">
              {t(`operationalProjects.field.${field.key}`)}
            </dt>
            <dd
              className={cn(
                "mt-0.5 break-words font-medium text-foreground",
                field.key === "siteArea" && field.value && "font-mono tabular-nums",
              )}
            >
              {field.value || "—"}
            </dd>
          </div>
        ))}
      </dl>
      {missing && (
        <p className="mt-3 rounded-lg border border-warning/35 bg-warning-soft/70 px-3 py-2 text-xs font-medium text-warning-strong">
          {projectHref ? (
            <>
              {t("operationalProjects.site.missingElsewhere", { fields: missing })}{" "}
              <Link
                className="font-semibold underline underline-offset-4"
                to={projectHref}
                {...(openInNewTab ? { target: "_blank", rel: "noopener noreferrer" } : {})}
              >
                {t("operationalProjects.site.openProject")}
              </Link>
            </>
          ) : (
            t("operationalProjects.site.missing", { fields: missing })
          )}
        </p>
      )}
    </section>
  );
}
