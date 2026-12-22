import ProjectImage from "./ProjectImage";
import { Link } from "react-router-dom";
import { ArrowUpRight } from "lucide-react";
import { useI18n } from "@/lib/i18n";
import type { ProjectResponse } from "@/services/contentApi";

export default function ProjectCard({
  project,
  category,
  showStatus = false,
}: {
  project: ProjectResponse;
  category?: string;
  showStatus?: boolean;
}) {
  const { t } = useI18n();
  const status =
    project.status === "ongoing"
      ? t("projectsPage.filter.ongoing")
      : project.status === "completed"
        ? t("projectsPage.filter.completed")
        : undefined;
  const facts = [project.location, project.scale].filter(Boolean).join(" · ");
  const meta = [category, project.year].filter(Boolean).join(" · ");
  return (
    <Link
      to={`/projects/${project.slug}`}
      className="group min-w-0 rounded-xl focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-4"
    >
      <div className="relative grid aspect-[4/3] place-items-center overflow-hidden rounded-xl bg-muted">
        <ProjectImage project={project} />
        {showStatus && status && (
          <span className="absolute left-3 top-3 rounded-md bg-card px-3 py-1 text-xs font-medium">
            {status}
          </span>
        )}
      </div>
      <div className="mt-4 flex items-start justify-between gap-3">
        <div className="min-w-0 space-y-1 break-words">
          {meta && <p className="text-xs font-medium text-muted-foreground">{meta}</p>}
          <h3 className="font-display text-xl font-bold leading-tight group-hover:text-primary group-focus-visible:text-primary">
            {project.name}
          </h3>
          {facts && <p className="text-sm text-muted-foreground">{facts}</p>}
          {showStatus && project.scope && <p className="text-sm">{project.scope}</p>}
        </div>
        <ArrowUpRight
          aria-hidden
          className="size-5 shrink-0 text-muted-foreground group-hover:text-primary"
        />
      </div>
    </Link>
  );
}
